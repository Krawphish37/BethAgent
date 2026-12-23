using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;

namespace BethAgent.ServiceTest;

public static partial class T
{
    /// <summary>
    /// A small version of the soak test in service_test.md. Clients ask at random, all at once: some through the command
    /// line (the verbs), some through MCP servers (the 12 tools). Meanwhile workers are killed, an MCP server is killed, junk
    /// is sent to the service's pipe, and a plugin copy's date is changed. Every answer is compared with a baseline
    /// taken first, one command at a time. It passes when no answer is wrong and nothing hangs.
    /// </summary>
    static async Task Soak(int seconds, int cliClients, int adapters, int perAdapter, string? touch, string? games = null)
    {
        if (!File.Exists(Exe) || !File.Exists(Mcp)) { Console.WriteLine("soak needs --exe and --mcp"); _fail++; return; }
        // --games: the mixed-game soak (MixedGames.cs). Every client picks any game's question, so games mix at the same moment
        var Cases = games != null ? MixedCases(games) : T.Cases;
        var NewCases = games != null ? Cases : T.NewCases;
        if (Cases.Length == 0) { Console.WriteLine($"soak: no game matches --games {games}"); _fail++; return; }
        var perGame = new ConcurrentDictionary<string, long[]>(); // total, wrong, slowest ms, clear errors
        // Baseline: twice, so first reads are done; the second is kept. The command lines, and the 12 tools through an MCP server.
        var baseCli = new Dictionary<string, string>();
        var baseNew = new Dictionary<string, string>();
        await using (var one = await StartMcp(Mcp))
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var c in Cases)
                {
                    var (o, _, code) = await RunExe(Exe, c.Cli);
                    baseCli[c.Name] = $"exit {code}\n{NormalNew(o)}";
                }
                foreach (var c in NewCases)
                {
                    var (text, isError) = await ToolCollected(one, c.Tool, c.Args);
                    baseNew[c.Name] = $"isError {isError}\n{NormalNew(text)}";
                }
            }
        Say($"baseline: {Cases.Length} command lines and {NewCases.Length} tool calls, one at a time");
        long totalNew = 0, sameNew = 0;

        var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        long total = 0, same = 0, wrong = 0, clearError = 0, hangs = 0, lostToAdapterKill = 0;
        int workersKilled = 0, adaptersKilled = 0, junk = 0, touched = 0;
        var wrongs = new ConcurrentBag<string>();
        var times = new ConcurrentBag<long>();

        // A killed worker's command is run again once. Killed on both tries, it ends with one of these clear errors.
        static bool ClearError(string text) =>
            text.Contains("crashed on this command twice") || text.Contains("the command was stopped") || text.Contains("couldn't be reached") || text.Contains("The service is busy");

        void Judge(string route, Case c, string got, string expected, long ms)
        {
            var pg = perGame.GetOrAdd(GameOf(c), _ => new long[4]);
            lock (pg) { pg[0]++; if (ms > pg[2]) pg[2] = ms; if (got != expected) { if (ClearError(got)) pg[3]++; else pg[1]++; } }
            Interlocked.Increment(ref total);
            if (route == "new") { Interlocked.Increment(ref totalNew); if (got == expected) Interlocked.Increment(ref sameNew); }
            times.Add(ms);
            if (ms > 120000) Interlocked.Increment(ref hangs);
            if (got == expected) { Interlocked.Increment(ref same); return; }
            if (ClearError(got)) { Interlocked.Increment(ref clearError); return; }
            Interlocked.Increment(ref wrong);
            if (wrongs.Count < 12) wrongs.Add($"{route} {c.Name} at {DateTime.Now:HH:mm:ss.fff}:\n{FirstDifference(expected, got)}\n--- expected, whole\n{expected}\n--- got, whole\n{got}\n--- end");
        }

        // Where two answers part: the first line that differs, with the line before it and the three after, from each.
        // (The first 200 characters of each, as before, showed nothing when the difference came later.)
        static string FirstDifference(string expected, string got)
        {
            var a = expected.Split('\n'); var b = got.Split('\n');
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            string Around(string[] lines) => string.Join("\n", lines.Skip(Math.Max(0, i - 1)).Take(5).Select(l => "    " + (l.Length > 600 ? l[..600] + "…" : l)));
            return $"the first line that differs is line {i + 1} (expected has {a.Length} lines, got has {b.Length})\n--- expected, from line {Math.Max(1, i)}\n{Around(a)}\n--- got, from line {Math.Max(1, i)}\n{Around(b)}";
        }

        var tasks = new List<Task>();
        for (int i = 0; i < cliClients; i++)
        {
            var rnd = new Random(1000 + i);
            tasks.Add(Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var c = Cases[rnd.Next(Cases.Length)];
                    var sw = Stopwatch.StartNew();
                    var (o, e, code) = await RunExe(Exe, c.Cli, 150000);
                    string got = code == -99 ? e : $"exit {code}\n{NormalNew(o)}";
                    if (got != baseCli[c.Name] && ClearError(e)) got = e; // the error line is on stderr
                    Judge("cli", c, got, baseCli[c.Name], sw.ElapsedMilliseconds);
                }
            }));
        }
        // Every MCP server lists the 12 tools (the 25 older ones went with the older commands in 2.0)
        int servers = adapters;
        var clients = new McpClient?[servers];
        var clientLocks = Enumerable.Range(0, servers).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
        for (int a = 0; a < servers; a++) clients[a] = await StartMcp(Mcp);
        for (int a = 0; a < servers; a++)
            for (int k = 0; k < perAdapter; k++)
            {
                int slot = a;
                var rnd = new Random(2000 + a * 100 + k);
                tasks.Add(Task.Run(async () =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        var c = NewCases[rnd.Next(NewCases.Length)];
                        var sw = Stopwatch.StartNew();
                        var client = clients[slot];
                        try
                        {
                            if (client == null) throw new IOException("no adapter");
                            using var limit = new CancellationTokenSource(150000);
                            var (text, isError) = await ToolCollected(client, c.Tool, c.Args, limit.Token);
                            Judge("new", c, $"isError {isError}\n{NormalNew(text)}", baseNew[c.Name], sw.ElapsedMilliseconds);
                        }
                        catch (OperationCanceledException) { Interlocked.Increment(ref total); Interlocked.Increment(ref hangs); }
                        catch (Exception)
                        {
                            // The test killed this MCP server: its calls are lost. Start another and go on.
                            Interlocked.Increment(ref lostToAdapterKill);
                            await clientLocks[slot].WaitAsync();
                            try { if (ReferenceEquals(clients[slot], client)) clients[slot] = await StartMcp(Mcp); }
                            finally { clientLocks[slot].Release(); }
                        }
                    }
                }));
            }

        // Chaos
        var chaos = Task.Run(async () =>
        {
            var rnd = new Random(7);
            var mcpPidsAtStart = Process.GetProcessesByName("BethAgent.Mcp").Select(p => p.Id).ToHashSet();
            while (!stop.IsCancellationRequested)
            {
                try { await Task.Delay(rnd.Next(3000, 7000), stop.Token); } catch (OperationCanceledException) { break; }
                try
                {
                    switch (rnd.Next(10))
                    {
                        case < 6:
                            {
                                var ws = await Workers();
                                if (ws.Count == 0) break;
                                var victim = ws[rnd.Next(ws.Count)];
                                try { Process.GetProcessById(victim.Pid).Kill(); workersKilled++; } catch (Exception) { }
                                break;
                            }
                        case 6:
                            {
                                // One of this test's own MCP servers (found by its command line's --home; the release's is BethAgent.exe mcp)
                                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Mcp)))
                                {
                                    try
                                    {
                                        if (!string.Equals(Path.GetFullPath(p.MainModule!.FileName), Path.GetFullPath(Mcp), StringComparison.OrdinalIgnoreCase)) continue;
                                        if (!Mine(p.Id, Path.GetFileName(Mcp).Equals(Path.GetFileName(Exe), StringComparison.OrdinalIgnoreCase) ? " mcp" : null)) continue;
                                        p.Kill(); adaptersKilled++;
                                        break;
                                    }
                                    catch (Exception) { }
                                }
                                break;
                            }
                        case 7:
                        case 8:
                            foreach (var bad in new[] { "{not json", "{\"op\":\"nonsense\"}", "{\"op\":\"run\"}", "{\"op\":\"job\",\"job\":\"j0-1\"}", "", "{\"op\":\"run\",\"cursor\":\"x@y\"}" })
                            {
                                try { await RawCall(bad); } catch (Exception) { }
                                junk++;
                            }
                            break;
                        default:
                            if (touch != null && File.Exists(touch)) { File.SetLastWriteTime(touch, DateTime.Now); touched++; }
                            break;
                    }
                }
                catch (Exception e) { Say("chaos: " + e.Message); }
            }
        });

        await Task.WhenAll(tasks);
        await chaos;
        foreach (var c in clients) if (c != null) try { await c.DisposeAsync(); } catch (Exception) { }

        string status = await Status();
        var sorted = times.OrderBy(t => t).ToArray();
        long P(double q) => sorted.Length == 0 ? 0 : sorted[(int)Math.Min(sorted.Length - 1, q * sorted.Length)];
        Say($"clients: {cliClients} through the command line, {adapters * perAdapter} through {adapters} MCP servers with the 12 tools ({cliClients + servers * perAdapter} in all), for {seconds} s");
        Say($"tools: {totalNew} calls of {NewCases.Length} kinds, {sameNew} the same as the baseline");
        Say($"chaos: {workersKilled} workers killed, {adaptersKilled} MCP servers killed, {junk} junk requests, the plugin copy's date changed {touched} time(s)");
        Say($"commands: {total}; same as the baseline: {same}; clear error (a command whose two tries were both killed): {clearError}; wrong: {wrong}; hung (over 120 s): {hangs}; calls lost with a killed MCP server and asked again: {lostToAdapterKill}");
        Say($"time per command, asking to answer: median {P(0.5)} ms, 90% under {P(0.9)} ms, slowest {P(1)} ms");
        Say("service: " + status.Split('\n')[0].Trim());
        foreach (var (g, pg) in perGame.OrderBy(x => x.Key))
            Say($"game {g}: {pg[0]} answers, {pg[1]} wrong, {pg[3]} clear errors, slowest {pg[2]} ms");
        foreach (var wr in wrongs) Console.WriteLine("WRONG " + wr);
        if (games != null)
        {
            // Afterwards: each game's first question once more, through the command line, the same as its baseline
            foreach (var c in Cases.GroupBy(GameOf).Select(x => x.First()))
            {
                var (o, _, code) = await RunExe(Exe, c.Cli);
                Check($"soak: {GameOf(c)} still answers afterwards", $"exit {code}\n{NormalNew(o)}" == baseCli[c.Name], c.Name);
            }
            Check("soak: no wrong answer", wrong == 0 && total > 0, $"{same} of {total} the same as the baseline, {clearError} clear errors");
            Check("soak: no hang", hangs == 0, $"slowest answer {P(1)} ms");
            return;
        }
        var after = await Call(Cmd("find", "000808", "--in", "atom74.esm"));
        Check("soak: no wrong answer", wrong == 0 && total > 0, $"{same} of {total} the same as the baseline, {clearError} clear errors");
        Check("soak: no hang", hangs == 0, $"slowest answer {P(1)} ms");
        Check("soak: the service still answers afterwards", after.Code == 0 && after.Out.Contains("mod_ccAtom74_Barrel_Standard"));
    }

    /// <summary>
    /// A tool call as an agent makes it: a call that comes back "still working" with a job number (one that takes longer
    /// than the MCP server waits) is collected with beth_job, as the answer says to.
    /// </summary>
    static async Task<(string Text, bool IsError)> ToolCollected(McpClient client, string tool, Dictionary<string, object?> args, CancellationToken ct = default)
    {
        var (text, isError) = await Tool(client, tool, args, ct);
        while (!isError && text.StartsWith("Still working on it (job ", StringComparison.Ordinal))
        {
            string job = text["Still working on it (job ".Length..].Split(':')[0];
            (text, isError) = await Tool(client, "beth_job", new() { ["job"] = job, ["wait_seconds"] = 45 }, ct);
        }
        return (text, isError);
    }

    /// <summary>
    /// True when that process was started by this test: one of its descendants (the MCP client library starts each server
    /// through cmd.exe). The user's own MCP servers are never touched. (It was the test home in the server's command line;
    /// the home is now given by BETHAGENT_HOME, see StartMcp.) With the release's one program, its command line must also
    /// hold <paramref name="holds"/> (" mcp"): the command-line clients are the same program, and the test's children too.
    /// </summary>
    static bool Mine(int pid, string? holds = null)
    {
        if (holds != null)
        {
            try
            {
                var q = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                q.ArgumentList.Add("-NoProfile"); q.ArgumentList.Add("-Command");
                q.ArgumentList.Add($"(Get-CimInstance Win32_Process -Filter 'ProcessId={pid}').CommandLine");
                using var qp = Process.Start(q)!;
                string cmd = qp.StandardOutput.ReadToEnd();
                qp.WaitForExit(10000);
                if (!cmd.TrimEnd().EndsWith(holds, StringComparison.OrdinalIgnoreCase)) return false;
            }
            catch (Exception) { return false; }
        }
        try
        {
            var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("-NoProfile"); psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add("Get-CimInstance Win32_Process | ForEach-Object { \"$($_.ProcessId) $($_.ParentProcessId)\" }");
            using var p = Process.Start(psi)!;
            var parent = new Dictionary<int, int>();
            foreach (var line in p.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (line.Split(' ') is [var a, var b] && int.TryParse(a, out int id) && int.TryParse(b, out int up)) parent[id] = up;
            p.WaitForExit(10000);
            int me = Environment.ProcessId;
            for (int i = 0, cur = pid; i < 16 && parent.TryGetValue(cur, out int up); i++, cur = up)
                if (up == me) return true;
            return false;
        }
        catch (Exception) { return false; }
    }
}
