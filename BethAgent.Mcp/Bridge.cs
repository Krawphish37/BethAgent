using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using BethAgent.Service;

namespace BethAgent.Mcp;

/// <summary>Passes tool calls to the BethAgent service and shapes the answers for an agent.</summary>
public static class Bridge
{
    public static string Home = "";
    /// <summary>What named the home: --home or BETHAGENT_HOME; empty when it is the folder this program is in.</summary>
    public static string HomeFrom = "";
    static readonly string Agent = $"mcp-{Environment.ProcessId}";
    static readonly SemaphoreSlim StartGate = new(1, 1);

    /// <summary>How long one tool call waits before handing back a job number.</summary>
    const int CallBudgetMs = 45000;

    const string StoppedMark = "the service stopped before this command finished";
    const string LostMark = "was lost. Ask again.";

    static bool LostToRestart(CallToolResult r) =>
        r.IsError == true && r.Content.OfType<TextContentBlock>().Any(t => t.Text.Contains(StoppedMark) || t.Text.Contains(LostMark) || t.Text.Contains("Error: No job "));

    // ---------------------------------------------------------------- The 12 tools: the service's structured form
    /// <summary>An answer comes back in pages of this many characters (about 6,000 tokens) unless the call's max_chars says more.</summary>
    const int PageChars = 24000;
    /// <summary>Room on top of a tool's own budget, so the service cuts only what a tool didn't already cut itself.</summary>
    const int PageSlack = 8000;
    static readonly System.Text.RegularExpressions.Regex ServiceCursor = new(@"^j[0-9a-f]+-\d+@\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A call as it was asked: its tool and named arguments.</summary>
    sealed record Asked(string Tool, Dictionary<string, object?> Pars, int? MaxChars, bool AllowHeavy)
    {
        /// <summary>The arguments as JSON, for a line that shows the call again.</summary>
        public Dictionary<string, JsonElement> Json(bool json)
        {
            var args = Pars.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value));
            if (json) args["format"] = JsonSerializer.SerializeToElement("json");
            return args;
        }
    }

    /// <summary>The calls that didn't have their answer at once, by job number: beth_job's cursor goes on with the same call.</summary>
    static readonly ConcurrentDictionary<string, Asked> Handed = new();

    static string? Clean(string? cursor) => string.IsNullOrWhiteSpace(cursor) ? null : cursor.Trim().Trim('"');

    /// <summary>beth_run's words without a --cursor among them. There is one cursor for the caller (GAPS S279): the
    /// argument, or this one when the argument wasn't given.</summary>
    static string[] TakeCursor(string[] words, ref string? cursor)
    {
        int at = Array.FindIndex(words, w => w.Equals("--cursor", StringComparison.OrdinalIgnoreCase));
        if (at < 0 || at + 1 >= words.Length) return words;
        cursor ??= Clean(words[at + 1]);
        return words.Where((_, i) => i != at && i != at + 1).ToArray();
    }

    /// <summary>
    /// One call of a new tool: its name and named arguments go to the service as they are, and the structured answer
    /// is rendered as the output contract's text (or, for format json, as one JSON object). There is one cursor for
    /// the caller: whether a [more] line's cursor is the service's (a page of a long answer it keeps) or the tool's
    /// own (the next rows), it is passed back the same way, and this method tells them apart. For beth_run a verb's own
    /// cursor goes to the verb as its --cursor.
    /// </summary>
    public static async Task<CallToolResult> Tool(string tool, Dictionary<string, object?> pars, string? cursor, string? format, int? maxChars, bool allowHeavy,
        IProgress<ProgressNotificationValue>? progress, CancellationToken ct)
    {
        if (!TryFormat(format, out bool json, out var bad)) return bad!;
        int page = Math.Max(maxChars ?? 0, PageChars) + PageSlack;
        var asked = new Asked(tool, new Dictionary<string, object?>(pars), maxChars, allowHeavy);
        cursor = Clean(cursor);
        if (tool == "beth_run" && pars.TryGetValue("args", out var line) && line is string[] words)
        {
            words = TakeCursor(words, ref cursor);
            // --json among its words asks for the same as format json: one JSON object
            json |= words.Any(w => w.Equals("--json", StringComparison.OrdinalIgnoreCase));
            asked.Pars["args"] = words;
            pars["args"] = cursor == null || ServiceCursor.IsMatch(cursor) ? words : words.Append("--cursor").Append(cursor).ToArray();
        }
        // game: which game pack's worker answers (BethAgent). It is the request's, not the tool's own argument.
        string? game = pars.Remove("game", out var named) ? named as string : null;
        var p = pars.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value));
        if (json) p["format"] = JsonSerializer.SerializeToElement("json");
        bool servicePage = cursor != null && ServiceCursor.IsMatch(cursor);
        if (cursor != null && !servicePage && tool != "beth_run") p["cursor"] = JsonSerializer.SerializeToElement(cursor);
        for (int attempt = 0; ; attempt++)
        {
            string key = Wire.NewKey();
            var request = servicePage
                ? new Request { Op = "run", Cursor = cursor, PageChars = page, Agent = Agent }
                : new Request { Op = "run", Tool = tool, Params = p, Structured = true, PageChars = page, AllowHeavy = allowHeavy, Cwd = Environment.CurrentDirectory, Agent = Agent, WaitMs = 4000, Key = key, Game = string.IsNullOrWhiteSpace(game) ? null : game!.Trim() };
            Reply first;
            try { first = await Call(request, ct); }
            catch (OperationCanceledException)
            {
                try { await Wire.CallAsync(Home, new Request { Op = "cancel", Key = key }, 2000, CancellationToken.None); }
                catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
                throw;
            }
            if (!first.Done && first.Job != null)
            {
                if (Handed.Count >= 500) Handed.Clear(); // a session's calls, never many
                Handed[first.Job] = asked;
            }
            var result = await FollowParts(first, json, page, asked, progress, ct);
            // A service restart loses a job; commands only read, so the call is sent again once
            if (attempt > 0 || servicePage || !LostToRestart(result)) return result;
            progress?.Report(new ProgressNotificationValue { Progress = 0, Message = "the service restarted; asking again" });
        }
    }

    static bool TryFormat(string? format, out bool json, out CallToolResult? bad)
    {
        json = string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
        bad = json || string.IsNullOrWhiteSpace(format) || string.Equals(format, "text", StringComparison.OrdinalIgnoreCase) ? null
            : Error($"Error: there is no format '{format}'. Fix: use text (the default) or json.", false);
        return bad == null;
    }

    /// <summary>beth_job for the new tools: collect a job's answer in the same parts, page by page with its cursor, or cancel it.</summary>
    public static async Task<CallToolResult> Job(string job, int waitSeconds, bool cancel, string? format, string? cursor, IProgress<ProgressNotificationValue>? progress, CancellationToken ct)
    {
        if (!TryFormat(format, out bool json, out var bad)) return bad!;
        job = job.Trim().Trim('"');
        cursor = Clean(cursor);
        Handed.TryGetValue(job, out var asked);
        // The tool's own cursor, for its next rows: the call this job came from is asked again with it
        if (!cancel && cursor != null && !ServiceCursor.IsMatch(cursor))
            return asked != null ? await Tool(asked.Tool, new Dictionary<string, object?>(asked.Pars), cursor, format, asked.MaxChars, asked.AllowHeavy, progress, ct)
                : Error($"Error: the cursor \"{cursor}\" belongs to the call job {job} came from, which this session didn't make. Fix: repeat that call with cursor set.", json);
        if (cancel)
        {
            var c = await Call(new Request { Op = "cancel", Job = job }, ct);
            if (c.Error != null) return Error($"Error: {c.Error.TrimEnd('.')}. Fix: check the job number (beth_status lists the commands that run and wait); answers are kept for up to an hour, and not across a service restart.", json);
            return Text(c.Out.Trim().Length > 0 ? c.Out : $"Job {job} was canceled.\n", json);
        }
        int budget = Math.Clamp(waitSeconds, 0, 45) * 1000;
        var first = await Call(cursor != null ? new Request { Op = "run", Cursor = cursor, PageChars = PageChars + PageSlack, Agent = Agent }
            : new Request { Op = "job", Job = job, WaitMs = Math.Min(budget, 4000), Structured = true, PageChars = PageChars + PageSlack }, ct);
        return await FollowParts(first, json, PageChars + PageSlack, asked, progress, ct, budget);
    }

    /// <summary>
    /// beth_status for the new tools. The detailed part (the indexes, the scratch folder, what is open) is made by a
    /// worker; when every worker is busy for 8 s, the service's own lines are the answer and say so.
    /// </summary>
    public static async Task<CallToolResult> StatusNew(string? format, CancellationToken ct)
    {
        if (!TryFormat(format, out bool json, out var bad)) return bad!;
        string key = Wire.NewKey();
        var p = new Dictionary<string, JsonElement>();
        if (json) p["format"] = JsonSerializer.SerializeToElement("json");
        var r = await Call(new Request { Op = "run", Tool = "beth_status", Params = p, Structured = true, Agent = Agent, WaitMs = 8000, Key = key }, ct);
        if (r.Done && r.Error == null) return Shape(r, json);
        if (!r.Done)
        {
            try { await Wire.CallAsync(Home, new Request { Op = "cancel", Key = key }, 2000, CancellationToken.None); }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
        }
        var s = await Call(new Request { Op = "status", Structured = true }, ct);
        if (s.Error != null) return Error(ErrorLine(s.Error), json);
        s.Notes = ["No worker was free within 8 s, so the indexes, the scratch folder's size and the open plugins aren't shown. Ask again."];
        return Shape(s, json);
    }

    /// <param name="asked">The call the reply answers, where this session made it.</param>
    static async Task<CallToolResult> FollowParts(Reply r, bool json, int page, Asked? asked, IProgress<ProgressNotificationValue>? progress, CancellationToken ct, int budgetMs = CallBudgetMs)
    {
        var clock = Stopwatch.StartNew();
        int tick = 0;
        while (!r.Done)
        {
            if (r.Error != null) return Error(ErrorLine(r.Error), json);
            progress?.Report(new ProgressNotificationValue { Progress = ++tick, Message = $"{r.State ?? "running"} ({clock.Elapsed.TotalSeconds:0} s)" });
            if (ct.IsCancellationRequested)
            {
                try { await Call(new Request { Op = "cancel", Job = r.Job }, CancellationToken.None); } catch (Exception) { }
                return Error($"Canceled (job {r.Job}).", json);
            }
            if (clock.ElapsedMilliseconds >= budgetMs)
            {
                r.Answer = $"Still working on it (job {r.Job}: {r.State ?? "running"}, {r.Ms / 1000} s so far). The service keeps going: call beth_job with job \"{r.Job}\" to collect the answer, or with cancel=true to stop it.\n";
                return Shape(r, json);
            }
            try { r = await Call(new Request { Op = "job", Job = r.Job, WaitMs = 4000, Structured = true, PageChars = page }, ct); }
            catch (OperationCanceledException) { continue; } // the loop sends the cancel
        }
        // The service couldn't run the request at all (no such job, busy, a cursor it no longer keeps): one line, with what to do
        if (r.Error != null) return Error(ErrorLine(r.Error), json);
        // An error that names an option this tool doesn't have, though its verb does: the beth_run call that takes it (GAPS S279)
        if (asked != null && r.Failure is { } failed && ToolCheck.WayThroughRun(asked.Tool, asked.Json(json), failed.Message) is { } way)
        {
            string line = $"{failed.Message.TrimEnd('.', ' ')}. {way}.";
            r.Answer = (r.Answer ?? r.Out).Replace(failed.Message, line, StringComparison.Ordinal);
            r.Failure = Wire.ParseFailure(line);
        }
        return Shape(r, json);
    }

    static string ErrorLine(string error) =>
        error.StartsWith("Error:", StringComparison.Ordinal) ? error
        : $"Error: {error.TrimEnd('.', ' ')}. Fix: {(error.StartsWith("No job", StringComparison.Ordinal) ? "check the job number: answers are kept for up to an hour, and not across a service restart" : error.Contains("busy", StringComparison.OrdinalIgnoreCase) ? "ask again in a moment" : "ask again; beth_status shows whether the service is well")}.";

    /// <summary>A structured reply as the tool's result: the contract's text, or one JSON object.</summary>
    static CallToolResult Shape(Reply r, bool json)
    {
        string text = json ? Wire.RenderJson(r) : Wire.Render(r);
        if (text.Trim().Length == 0) text = r.Code == 0 ? "(no output)\n" : $"(no output, exit code {r.Code})\n";
        // "Not run" (a heavy call that wasn't allowed) is an answer, not an error: it says the cost and how to allow it
        bool failed = r.Failure != null || r.Code != 0 && r.Heavy == null && (r.Answer ?? r.Out).Trim().Length == 0;
        return new CallToolResult { Content = [new TextContentBlock { Text = text }], IsError = failed };
    }

    // What the agent server says itself has the form the call asked for, as every other answer: text, or one JSON object (GAPS S279)
    static CallToolResult Text(string text, bool json) => new() { Content = [new TextContentBlock { Text = json ? Wire.RenderJson(new Reply { Done = true, Answer = text }) : text }] };
    internal static CallToolResult Error(string line, bool json) => new() { Content = [new TextContentBlock { Text = json ? Wire.RenderJson(Wire.Failed(line)) : line }], IsError = true };

    /// <summary>
    /// The answer to every call while the home folder isn't there, else null (GAPS S282). The service couldn't be started in
    /// it, which was told after the wait for a running one, in Windows' words and with "ask again" as the fix. Looked at for
    /// each call: a folder that is put back is used at once.
    /// </summary>
    internal static string? NoHome()
    {
        if (Directory.Exists(Home)) return null;
        string another = HomeFrom == "--home" ? ", or give the right one after --home in this server's entry in the agent's settings and start a new session"
            : HomeFrom.Length > 0 ? $", or put the right one in {HomeFrom} (or take the variable out: BethAgent then uses its own folder) and start a new session" : "";
        return $"Error: BethAgent's home folder isn't there: {Home}{(HomeFrom.Length > 0 ? $" ({HomeFrom} names it)" : "")}, so nothing was asked. Fix: put that folder back{another}.";
    }

    /// <summary>One request to the service, starting it first when it isn't running.</summary>
    static async Task<Reply> Call(Request req, CancellationToken ct)
    {
        // The service may have been started with another environment than this program's: it says so where that matters
        if (req.Op == "run") req.Env ??= Wire.CallerEnv();
        // A service that is stopping (it lets running commands finish, up to 15 s) or starting doesn't answer for a while:
        // keep trying for up to 90 s while its process is alive, and start one when none is.
        var deadline = DateTime.Now.AddSeconds(90);
        bool started = false;
        for (int attempt = 0; ; attempt++)
        {
            try { return await Wire.CallAsync(Home, req, 5000, ct); }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
            {
                if (DateTime.Now > deadline) return new Reply { Done = true, Code = 2, Error = $"The BethAgent service couldn't be reached ({e.Message}). Check 'beth.cmd Service status' and the log in {Path.Combine(Home, "Service", "logs")}." };
                if (Wire.RunningService(Home) != null || started) { await Task.Delay(500, ct); continue; }
                started = true;
                string? err = await EnsureService(ct);
                if (err != null) return new Reply { Done = true, Code = 2, Error = err };
                if (req.Op == "job") return new Reply { Done = true, Code = 2, Error = $"The service restarted, so job {req.Job} was lost. Ask again." };
            }
        }
    }

    /// <summary>Starts the service, through BethAgent.exe beside this adapter. Null when it runs.</summary>
    static async Task<string?> EnsureService(CancellationToken ct)
    {
        await StartGate.WaitAsync(ct);
        try
        {
            if (Wire.RunningService(Home) != null)
            {
                try { await Wire.CallAsync(Home, new Request { Op = "ping" }, 3000, ct); return null; }
                catch (Exception e) when (e is TimeoutException or IOException) { }
            }
            // The engine beside this adapter starts the service; its workers are the game packs' programs.
            string beside = Path.Combine(AppContext.BaseDirectory, "BethAgent.exe");
            string? script = null;
            if (!File.Exists(beside)) return $"BethAgent.exe wasn't found beside this adapter ({AppContext.BaseDirectory}). Start the service with 'beth Service start'.";
            var psi = new ProcessStartInfo(script != null ? "powershell.exe" : beside)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                WorkingDirectory = Home,
            };
            foreach (var a in script != null ? new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "Service", "start" } : new[] { "Service", "start" }) psi.ArgumentList.Add(a);
            psi.Environment["BETHAGENT_HOME"] = Home;
            using var p = Process.Start(psi)!;
            p.StandardInput.Close();
            var outTask = p.StandardOutput.ReadToEndAsync(ct);
            var errTask = p.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            try { await p.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (Exception) { } return "Starting the BethAgent service took longer than 5 minutes."; }
            string output = (await outTask) + (await errTask);
            if (p.ExitCode != 0) return $"The BethAgent service didn't start (exit code {p.ExitCode}): {output.Trim()}";
            for (int i = 0; i < 50; i++)
            {
                try { await Wire.CallAsync(Home, new Request { Op = "ping" }, 1000, ct); return null; }
                catch (Exception e) when (e is TimeoutException or IOException) { await Task.Delay(200, ct); }
            }
            return "The BethAgent service didn't start: " + output.Trim();
        }
        finally { StartGate.Release(); }
    }

}
