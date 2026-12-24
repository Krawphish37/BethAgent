using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace BethAgent.Service
{
    // Shared by BethAgent (the service, its workers, the command-line client) and BethAgent.Mcp (the MCP adapter).
    // Every message is one line of JSON over a named pipe.
    //
    // Two forms live side by side (2026-11-11, milestone M4 of design\agent-first):
    //   - The first form: a request holds Args (what beth.cmd would take) and the reply holds Out, Err and Code. A client
    //     that only knows this form gets exactly the replies it always got.
    //   - The structured form: a request that sets Structured, Tool, PageChars or Cursor gets the answer in parts:
    //     Answer (one page of it when PageChars is set), More (the cursor for the next page), Notes, Source, Cost, and
    //     Failure (an error with its fix). Out and Err are then left empty.
    // Every added field is left out of the JSON when it isn't set, so the first form is unchanged on the wire.

    /// <summary>A caller's request to the service.</summary>
    public sealed class Request
    {
        /// <summary>run | job | cancel | status | config | stop | ping | more</summary>
        public string Op { get; set; } = "run";
        public string[]? Args { get; set; }
        public string? Cwd { get; set; }
        /// <summary>The game the command is for (a game pack's name: Starfield, Skyrim). Null: the pack used when none is named.</summary>
        public string? Game { get; set; }
        /// <summary>Who is asking: each agent gets its own line in the queue, so one agent can't starve another.</summary>
        public string? Agent { get; set; }
        /// <summary>How long to wait for the answer. -1 waits until it's done; otherwise the reply may say "still running" with a job number.</summary>
        public int WaitMs { get; set; } = -1;
        public string? Job { get; set; }

        // ---- Added for the structured form. All optional.
        /// <summary>A tool by name, with Params, in place of Args. "run" takes {"args": [...]} and runs a command.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Tool { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, JsonElement>? Params { get; set; }
        /// <summary>Continue a long answer from here (the cursor a reply's More gave). With run, more or job.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Cursor { get; set; }
        /// <summary>Hand the answer back in pages of about this many characters, cut between lines. 0 = all of it at once.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int PageChars { get; set; }
        /// <summary>Ask for the reply in parts (Answer, Notes, Source, Cost, Failure) without paging.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Structured { get; set; }
        /// <summary>The caller accepts a heavy run. Without it a command that finds itself heavy answers with its estimate and doesn't run.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool AllowHeavy { get; set; }
        /// <summary>The caller already knows this is heavy: the estimate in MB. It goes through the heavy lane from the start.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int HeavyMB { get; set; }
        /// <summary>A name the caller picks for this call, so it can cancel it before it has been told the job number.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Key { get; set; }
        /// <summary>
        /// The caller's own BETHAGENT_ variables, names in capitals (<see cref="Wire.CallerEnv"/>; GAPS S279). The service
        /// keeps the ones it was started with: it says so in an answer when a call has another Data folder or load order,
        /// and takes from here only the game to use when the call names none (BETHAGENT_GAME).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, string>? Env { get; set; }

        [JsonIgnore] public bool WantsParts => Structured || Tool != null || PageChars > 0 || Cursor != null;
    }

    /// <summary>The service's answer.</summary>
    public sealed class Reply
    {
        public bool Done { get; set; }
        public string? Job { get; set; }
        [JsonConverter(typeof(LongText))] public string Out { get; set; } = "";
        [JsonConverter(typeof(LongText))] public string Err { get; set; } = "";
        public int Code { get; set; }
        public long Ms { get; set; }
        /// <summary>Set when the service couldn't run the request at all (busy, unknown job, stopped).</summary>
        public string? Error { get; set; }
        /// <summary>Jobs ahead of this one when it isn't done yet.</summary>
        public int Ahead { get; set; }
        public string? State { get; set; }

        // ---- The structured form's parts. Only in replies to requests that asked for them.
        /// <summary>The answer's text: all of it, or one page.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), JsonConverter(typeof(LongText))] public string? Answer { get; set; }
        /// <summary>Set when the answer has more than one page.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MoreInfo? More { get; set; }
        /// <summary>Warnings the agent must read (what a command wrote to stderr, and the service's own).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string[]? Notes { get; set; }
        /// <summary>Which copy of which plugins the answer was read from.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SourceInfo[]? Source { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CostInfo? Cost { get; set; }
        /// <summary>The error and what to do about it, when the command failed or the service couldn't run it.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public FailInfo? Failure { get; set; }
        /// <summary>Set when a heavy command wasn't run: the caller didn't allow it, or memory was short.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public HeavyInfo? Heavy { get; set; }
        /// <summary>Set when this page begins inside a table: that table's header line, which was on an earlier page. The
        /// text stays as it was cut; the JSON form needs it to give the rows their columns (GAPS S279).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? TableHead { get; set; }
    }

    public sealed class MoreInfo
    {
        /// <summary>The first row (or line) on this page, counting from 1.</summary>
        public int From { get; set; }
        /// <summary>Rows (or lines) on this page.</summary>
        public int Shown { get; set; }
        /// <summary>Rows (or lines) in the whole answer.</summary>
        public int Total { get; set; }
        /// <summary>"rows" when the answer is one table (its header is repeated on every page), else "lines".</summary>
        public string Unit { get; set; } = "lines";
        /// <summary>Send this back as Request.Cursor for the next page. Null on the last page.</summary>
        public string? Cursor { get; set; }
    }

    public sealed class SourceInfo
    {
        public string Plugin { get; set; } = "";
        public long Bytes { get; set; }
        /// <summary>The file's date (UTC, ISO 8601). Empty when the file wasn't found in Data.</summary>
        public string Modified { get; set; } = "";
        /// <summary>The key of that exact copy: it changes when the file's size or date does.</summary>
        public string Key { get; set; } = "";
        /// <summary>A localized plugin's string files (where its texts are read from): the first 8 digits of their stamp,
        /// "none" when it has none. It changes when a loose string file or the archive one is read from changes size or
        /// date. Null for a plugin that isn't localized.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Strings { get; set; }
        /// <summary>The source as the tool words it, when it isn't one plugin copy with a size and a key (a load order, the
        /// archives read, a file outside Data with its folder). Printed as it is. Added with milestone M8.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Text { get; set; }
    }

    public sealed class CostInfo
    {
        /// <summary>Time the command ran, in milliseconds.</summary>
        public long Ms { get; set; }
        /// <summary>Time it waited in the queue first.</summary>
        public long QueuedMs { get; set; }
        /// <summary>The worker's memory when the command ended.</summary>
        public long MemMB { get; set; }
        /// <summary>What had to be read from the plugins for this answer. Empty when everything was already read.</summary>
        public string[]? Read { get; set; }
    }

    public sealed class FailInfo
    {
        public string Message { get; set; } = "";
        public string? Fix { get; set; }
    }

    public sealed class HeavyInfo
    {
        public int EstimateMB { get; set; }
        public string? What { get; set; }
        /// <summary>not_allowed (call again with AllowHeavy) | no_memory (try later)</summary>
        public string Reason { get; set; } = "";
        /// <summary>What Windows had available when the service decided, in MB.</summary>
        public long AvailableMB { get; set; }
        /// <summary>not_allowed: the index that would make the question fast, offered as the third answer (J33:
        /// allow_heavy="save_index"), as the JSON answer's saveIndex; null when none would (the answer says why).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SaveIndexInfo? SaveIndex { get; set; }
    }

    /// <summary>An index offered as the third answer at a permission point (J33; BethAgent.Records.IndexOffer on the wire, made by Engine.IndexOffers.Info).</summary>
    public sealed class SaveIndexInfo
    {
        /// <summary>The index's name as the indexes verb names it: world.</summary>
        public string Index { get; set; } = "";
        public string What { get; set; } = "";
        public int Plugins { get; set; }
        public long SizeMB { get; set; }
        public double BuildSeconds { get; set; }
        /// <summary>About how long the same kind of question takes with the index.</summary>
        public double LaterSeconds { get; set; }
        /// <summary>About how much of the time now that saves.</summary>
        public double SavesSeconds { get; set; }
        /// <summary>The argument that takes this answer: allow_heavy="save_index", or world: "save_index" for refs.</summary>
        public string Answer { get; set; } = "";

        public System.Text.Json.Nodes.JsonObject ToJson() => new()
        {
            ["index"] = Index, ["what"] = What, ["plugins"] = Plugins, ["sizeMB"] = SizeMB, ["buildSeconds"] = BuildSeconds,
            ["laterSeconds"] = LaterSeconds, ["savesSeconds"] = SavesSeconds, ["answer"] = Answer,
        };
    }

    /// <summary>From the coordinator to a worker: run this command (or, mid-command: grant, deny, yield).</summary>
    public sealed class WorkOrder
    {
        /// <summary>run (default) | grant | deny | yield</summary>
        public string Kind { get; set; } = "run";
        public string Job { get; set; } = "";
        public string[] Args { get; set; } = Array.Empty<string>();
        public string? Cwd { get; set; }
        public string? Tool { get; set; }
        public Dictionary<string, JsonElement>? Params { get; set; }
        public bool AllowHeavy { get; set; }
        /// <summary>run: the estimate the coordinator already admitted. deny: the estimate that was refused.</summary>
        public int HeavyMB { get; set; }
        /// <summary>deny: not_allowed | no_memory</summary>
        public string? Reason { get; set; }
        public long AvailableMB { get; set; }
        /// <summary>deny, no_memory: what the job needed with the spare the service keeps free, in MB.</summary>
        public long NeedMB { get; set; }
        /// <summary>
        /// run and grant: what the coordinator lets this job hold before it stops it (MB: workerMaxMB, a heavy command's
        /// allowance, the indexer's). The worker holds .NET's heap under it (J57).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long LimitMB { get; set; }
    }

    /// <summary>From a worker to the coordinator.</summary>
    public sealed class WorkerEvent
    {
        /// <summary>ready | blocked | unblocked | done | heavy</summary>
        public string Evt { get; set; } = "";
        public string? Job { get; set; }
        [JsonConverter(typeof(LongText))] public string? Out { get; set; }
        [JsonConverter(typeof(LongText))] public string? Err { get; set; }
        public int Code { get; set; }
        public long Ms { get; set; }
        public long MemMB { get; set; }
        public string? On { get; set; }
        /// <summary>heavy: the estimate the command asks to be admitted with.</summary>
        public int EstimateMB { get; set; }
        public string? What { get; set; }
        // done: the structured parts the command gave
        public SourceInfo[]? Source { get; set; }
        public string[]? Read { get; set; }
        /// <summary>Lines at the top of Out that are a table's header, repeated on every page.</summary>
        public int HeaderLines { get; set; }
        public FailInfo? Failure { get; set; }
        public HeavyInfo? Heavy { get; set; }
        /// <summary>done: the tool cut its own answer and gives the cursor for its next rows.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MoreInfo? More { get; set; }
        /// <summary>An indexer job that stopped early to let an agent through: it is queued again.</summary>
        public bool Yielded { get; set; }
        /// <summary>done: the caller answered "save_index" (J33): the index to make in the indexer lane now that the answer
        /// is given ("world": the world link index of the plugins WorldLinks.Want recorded).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? IndexAfter { get; set; }
        /// <summary>
        /// done: the job didn't run its work here and asks to be run again on a worker with .NET's workstation garbage
        /// collector (J58, GAPS S85: the link walk of many plugins is faster there).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Workstation { get; set; }
        /// <summary>done: how many plugins this worker holds open as Mutagen overlays (the new tools' record layer).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int OpenPlugins { get; set; }
    }

    /// <summary>
    /// A text of any length as JSON, written a piece at a time. Written whole, .NET makes room for six times its length and keeps
    /// that buffer for the next one, for each thread that ever wrote: answers of some millions of characters left the service with
    /// gigabytes (GAPS S296).
    /// </summary>
    public sealed class LongText : JsonConverter<string>
    {
        const int Piece = 16 << 10;
        public override string? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetString();
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            if (value.Length <= Piece) { writer.WriteStringValue(value); return; }
            for (int at = 0; at < value.Length; at += Piece)
            {
                writer.WriteStringValueSegment(value.AsSpan(at, Math.Min(Piece, value.Length - at)), at + Piece >= value.Length);
                if (writer.BytesPending > 4 * Piece) writer.Flush();
            }
        }
    }

    public static class Wire
    {
        static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        static readonly UTF8Encoding Utf8 = new(false);

        public static string Hash(string text) => Convert.ToHexString(SHA1.HashData(Utf8.GetBytes(text.ToLowerInvariant())))[..12];

        /// <summary>The service's pipe for one BethAgent home folder.</summary>
        public static string PipeName(string home) => "bethagent_service_" + Hash(Path.GetFullPath(home).TrimEnd('\\', '/'));

        public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
        public static T? Deserialize<T>(string line) => JsonSerializer.Deserialize<T>(line, Options);

        /// <summary>An answer this long is sent with <see cref="Send"/>.</summary>
        public const int LongAnswer = 256 << 10;

        /// <summary>One line of JSON, written to the pipe as it is made: for a long answer, which would be a text of its own size in memory first.</summary>
        public static void Send<T>(Stream s, T value)
        {
            using (var w = new Utf8JsonWriter(s, new JsonWriterOptions { SkipValidation = true })) JsonSerializer.Serialize(w, value, Options);
            s.WriteByte((byte)'\n');
            s.Flush();
        }

        public static StreamReader Reader(Stream s) => new(s, Utf8, false, 1 << 16, leaveOpen: true);
        public static StreamWriter Writer(Stream s) => new(s, Utf8, 1 << 16, leaveOpen: true) { AutoFlush = false, NewLine = "\n" };

        /// <summary>Sends one request and waits for its reply. Throws IOException or TimeoutException when the service can't be reached.</summary>
        public static async Task<Reply> CallAsync(string home, Request request, int connectMs, CancellationToken ct)
        {
            using var pipe = new NamedPipeClientStream(".", PipeName(home), PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(connectMs, ct).ConfigureAwait(false);
            using var w = Writer(pipe);
            await w.WriteLineAsync(Serialize(request).AsMemory(), ct).ConfigureAwait(false);
            await w.FlushAsync(ct).ConfigureAwait(false);
            using var r = Reader(pipe);
            string? line = await r.ReadLineAsync(ct).ConfigureAwait(false);
            if (line == null) throw new IOException("The service closed the connection without answering.");
            return Deserialize<Reply>(line) ?? throw new IOException("The service sent an answer that couldn't be read.");
        }

        /// <summary>A short name for one call, for Request.Key.</summary>
        public static string NewKey() => Guid.NewGuid().ToString("N")[..16];

        /// <summary>This program's own BETHAGENT_ variables, for <see cref="Request.Env"/>; null when it has none.</summary>
        public static Dictionary<string, string>? CallerEnv()
        {
            var env = new Dictionary<string, string>();
            foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
                if (e.Key is string name && name.StartsWith("BETHAGENT_", StringComparison.OrdinalIgnoreCase) && e.Value is string { Length: > 0 } value) env[name.ToUpperInvariant()] = value;
            return env.Count > 0 ? env : null;
        }

        /// <summary>An error line ("Error: ... Fix: ...") in its parts. A line with no fix in it has none.</summary>
        public static FailInfo ParseFailure(string line)
        {
            line = line.Trim();
            int f = line.IndexOf(" Fix: ", StringComparison.Ordinal);
            return new FailInfo { Message = line, Fix = f >= 0 ? line[(f + 6)..].Trim() : null };
        }

        /// <summary>A reply that is an error of the caller's side (the agent server, the command line), in the parts every other one has.</summary>
        public static Reply Failed(string line) => new() { Done = true, Code = 2, Answer = line.TrimEnd() + "\n", Failure = ParseFailure(line) };

        /// <summary>
        /// A structured reply as the text of the output contract (design\agent-first\ARCHITECTURE.md section 7): the answer,
        /// then [more], [notes], [source] and [cost] lines for the parts that are set.
        /// </summary>
        public static string Render(Reply r)
        {
            var sb = new StringBuilder(r.Answer ?? r.Out);
            if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
            if (r.Failure != null && sb.Length == 0)
                sb.Append(r.Failure.Message).Append('\n');
            if (r.More is { } m)
            {
                // A last page whose tool gave no count says where it began, never "rows 125 to 124 of 124" (GAPS S279)
                string range = m.From <= 1 ? $"{m.Shown:N0} of {m.Total:N0} {m.Unit} shown" : Uncounted(m) ? $"{m.Unit} from {m.From:N0} on shown"
                    : $"{m.Unit} {m.From:N0} to {m.From + m.Shown - 1:N0} of {m.Total:N0} shown";
                sb.Append("[more] ").Append(range).Append(m.Cursor != null ? $". Next: cursor \"{m.Cursor}\".\n" : ". That is the end.\n");
            }
            foreach (var n in r.Notes ?? Array.Empty<string>()) sb.Append("[notes] ").Append(n).Append('\n');
            if (r.Source is { Length: > 0 } src)
            {
                sb.Append("[source] ");
                for (int i = 0; i < src.Length; i++)
                {
                    if (i > 0) sb.Append("; ");
                    if (src[i].Text != null) { sb.Append(src[i].Text); continue; }
                    sb.Append(src[i].Plugin).Append(' ').Append(Size(src[i].Bytes));
                    if (src[i].Key.Length > 0) sb.Append(", key ").Append(src[i].Key);
                    if (src[i].Strings != null) sb.Append(", strings ").Append(src[i].Strings);
                }
                sb.Append('\n');
            }
            if (r.Cost is { } c)
            {
                sb.Append("[cost] ").Append(c.Ms < 1000 ? $"{c.Ms} ms" : $"{c.Ms / 1000.0:0.##} s");
                if (c.Read is { Length: > 0 }) sb.Append("; read ").Append(string.Join(", ", c.Read));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>A page after the first with no rows counted on it: the tool didn't say how many it shows.</summary>
        static bool Uncounted(MoreInfo m) => m.From > 1 && m.Shown <= 0;

        static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>
        /// A structured reply as one JSON object (format "json", command line --json): the same parts as fields.
        /// "answer" is the answer's text. When that text holds a Markdown table, "table" has its columns and rows as
        /// lists (cells as text); with more than one, "table" is the first and "tables" has every one, each with the line
        /// over it as its title (GAPS S279). When the tool itself answered with a JSON object (beth_query, beth_saved, beth_compare
        /// and the reports, asked for json), that object is "data" and there is no "answer".
        /// </summary>
        public static string RenderJson(Reply r)
        {
            var o = new System.Text.Json.Nodes.JsonObject();
            string text = r.Answer ?? r.Out;
            System.Text.Json.Nodes.JsonNode? data = null;
            string t = text.TrimStart();
            if (t.StartsWith('{'))
                try { data = System.Text.Json.Nodes.JsonNode.Parse(t); } catch (JsonException) { }
            if (data != null) o["data"] = data;
            else
            {
                o["answer"] = text;
                var tables = TablesOf(text, r.TableHead);
                if (tables.Count > 0)
                {
                    var first = tables[0].DeepClone().AsObject();
                    first.Remove("title");
                    o["table"] = first;
                    if (tables.Count > 1) o["tables"] = new System.Text.Json.Nodes.JsonArray(tables.ToArray<System.Text.Json.Nodes.JsonNode?>());
                }
            }
            if (r.Failure != null) o["error"] = new System.Text.Json.Nodes.JsonObject { ["message"] = r.Failure.Message, ["fix"] = r.Failure.Fix };
            else if (r.Error != null && ParseFailure(r.Error) is var e) o["error"] = new System.Text.Json.Nodes.JsonObject { ["message"] = e.Message, ["fix"] = e.Fix };
            if (r.Heavy != null) o["heavy"] = new System.Text.Json.Nodes.JsonObject { ["estimateMB"] = r.Heavy.EstimateMB, ["what"] = r.Heavy.What, ["reason"] = r.Heavy.Reason, ["availableMB"] = r.Heavy.AvailableMB, ["saveIndex"] = r.Heavy.SaveIndex?.ToJson() };
            if (r.More is { } m) o["more"] = new System.Text.Json.Nodes.JsonObject { ["from"] = m.From, ["shown"] = Uncounted(m) ? null : (System.Text.Json.Nodes.JsonNode?)m.Shown, ["total"] = Uncounted(m) ? null : (System.Text.Json.Nodes.JsonNode?)m.Total, ["unit"] = m.Unit, ["cursor"] = m.Cursor };
            o["notes"] = new System.Text.Json.Nodes.JsonArray((r.Notes ?? Array.Empty<string>()).Select(n => (System.Text.Json.Nodes.JsonNode?)n).ToArray());
            o["source"] = new System.Text.Json.Nodes.JsonArray((r.Source ?? Array.Empty<SourceInfo>()).Select(x => (System.Text.Json.Nodes.JsonNode?)(x.Text != null && x.Bytes == 0 && x.Key.Length == 0
                ? new System.Text.Json.Nodes.JsonObject { ["text"] = x.Text }
                : new System.Text.Json.Nodes.JsonObject { ["plugin"] = x.Plugin, ["bytes"] = x.Bytes, ["key"] = x.Key, ["text"] = x.Text })).ToArray());
            if (r.Cost is { } c)
                o["cost"] = new System.Text.Json.Nodes.JsonObject { ["ms"] = c.Ms, ["queuedMs"] = c.QueuedMs, ["memMB"] = c.MemMB, ["read"] = new System.Text.Json.Nodes.JsonArray((c.Read ?? Array.Empty<string>()).Select(x => (System.Text.Json.Nodes.JsonNode?)x).ToArray()) };
            if (r.Job != null) o["job"] = r.Job;
            if (!r.Done && r.State != null) o["state"] = r.State; // still working: beth_job collects it
            o["exitCode"] = r.Code;
            return o.ToJsonString(Relaxed) + "\n";
        }

        /// <summary>
        /// Every Markdown table of a text (a header line, a |---| line, rows), in order, as columns and rows, with the line
        /// over it as its title. <paramref name="open"/>: the header of the table the text begins inside of
        /// (<see cref="Reply.TableHead"/>), whose rows then come first.
        /// </summary>
        static List<System.Text.Json.Nodes.JsonObject> TablesOf(string text, string? open)
        {
            var found = new List<System.Text.Json.Nodes.JsonObject>();
            var lines = text.Split('\n');
            int at = 0;
            if (open != null) at = Take(open, IsRule(lines[0].Trim()) ? 1 : 0, null);
            for (; at + 1 < lines.Length; at++)
            {
                string head = lines[at].Trim();
                if (head.Length < 2 || head[0] != '|' || !IsRule(lines[at + 1].Trim())) continue;
                int over = at - 1;
                while (over >= 0 && lines[over].Trim().Length == 0) over--;
                string? title = over >= 0 && lines[over].TrimStart()[0] != '|' ? lines[over].Trim() : null;
                at = Take(head, at + 2, title) - 1;
            }
            return found;

            // The rows from a line on, as a table with this header. Returns the line after the last of them
            int Take(string head, int row, string? title)
            {
                var rows = new System.Text.Json.Nodes.JsonArray();
                for (; row < lines.Length && lines[row].TrimStart().StartsWith('|'); row++)
                    rows.Add(new System.Text.Json.Nodes.JsonArray(Cells(lines[row]).Select(c => (System.Text.Json.Nodes.JsonNode?)c).ToArray()));
                var table = new System.Text.Json.Nodes.JsonObject();
                if (title != null) table["title"] = title;
                table["columns"] = new System.Text.Json.Nodes.JsonArray(Cells(head).Select(c => (System.Text.Json.Nodes.JsonNode?)c).ToArray());
                table["rows"] = rows;
                found.Add(table);
                return row;
            }

            static bool IsRule(string rule) => rule.Length >= 3 && rule[0] == '|' && rule.IndexOf('-') >= 0 && rule.AsSpan().IndexOfAnyExcept("|-: ") < 0;

            static List<string> Cells(string line)
            {
                var cells = new List<string>();
                var cur = new StringBuilder();
                string s = line.Trim();
                for (int k = 1; k < s.Length; k++)
                {
                    if (s[k] == '\\' && k + 1 < s.Length && s[k + 1] == '|') { cur.Append('|'); k++; }
                    else if (s[k] == '|') { cells.Add(cur.ToString().Trim()); cur.Clear(); }
                    else cur.Append(s[k]);
                }
                if (cur.ToString().Trim().Length > 0) cells.Add(cur.ToString().Trim());
                return cells;
            }
        }

        static string Size(long bytes) =>
            bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.##} GB" : bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";

        /// <summary>Where a running service leaves its marker: state\service.txt under the home.</summary>
        public static string MarkerPath(string home) => Path.Combine(home, "state", "service.txt");

        /// <summary>
        /// The service's marker file: process id | start time | program path. Null when no live service owns it.
        /// A service of an earlier version left its marker in Cache\service.txt: that one is read too (never written),
        /// so a service that was started before an update is still found.
        /// </summary>
        public static Process? RunningService(string home)
        {
            foreach (var marker in new[] { MarkerPath(home), Path.Combine(home, "Cache", "service.txt") })
            {
                try
                {
                    if (!File.Exists(marker)) continue;
                    var parts = File.ReadAllText(marker).Split('|');
                    if (int.TryParse(parts[0], out int pid))
                    {
                        try
                        {
                            var p = Process.GetProcessById(pid);
                            if (!p.HasExited && p.ProcessName.StartsWith("BethAgent", StringComparison.OrdinalIgnoreCase)) return p;
                        }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }
    }
}
