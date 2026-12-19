// scripts, for the games before Papyrus (Oblivion, Fallout 3, New Vegas): a script's source is text inside the plugin,
// in a Script record (SCPT) or in the record that runs it (a dialogue line, a quest stage, a package, a terminal).
// Read from the records' own bytes: every SCTX, and every SCRI, the link from a record to its script.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

using static ReportAnswer;

/// <summary>One script's source, and the record that holds it. A record can hold several (Place counts them from 1).</summary>
public sealed class RecordScript
{
    public required string Plugin { get; init; }
    public string Label { get; set; } = "";
    public required string FormKey { get; init; }
    public required string Signature { get; init; }
    public required string? EditorId { get; init; }
    public required int Place { get; init; }
    /// <summary>How many sources the record holds.</summary>
    public required int Of { get; init; }
    /// <summary>object, quest or magic effect; empty for a script inside another record.</summary>
    public required string Type { get; init; }
    public required string Source { get; init; }
    public List<string> AttachedBy { get; } = new();
    public string[] Lines => _lines ??= Source.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
    string[]? _lines;
    public bool Own => Signature == "SCPT";
    public string Name => Of > 1 ? $"{Label} {Signature}, script {Place} of {Of}" : $"{Label} {Signature}";

    public JsonObject ToJson(bool source)
    {
        var o = new JsonObject { ["record"] = Label, ["formKey"] = FormKey, ["signature"] = Signature, ["plugin"] = Plugin, ["lines"] = Lines.Length };
        if (Of > 1) { o["script"] = Place; o["scriptsInRecord"] = Of; }
        if (Type.Length > 0) o["type"] = Type;
        if (Own) o["attachedBy"] = new JsonArray(AttachedBy.Select(a => (JsonNode)a).ToArray());
        if (source) o["source"] = Source;
        return o;
    }
}

public sealed class RecordScriptsAnswer : ReportAnswer
{
    public override string Kind => "scripts";
    public required IReadOnlyList<string> Plugins { get; init; }
    public required string Mode { get; init; }
    public string? Find { get; init; }
    public List<RecordScript> Scripts { get; } = new();
    public List<(RecordScript Script, int Line, string Text)> Lines { get; } = new();
    public int Records { get; set; }

    protected override void Fill(JsonObject json)
    {
        json["plugins"] = new JsonArray(Plugins.Select(p => (JsonNode)p).ToArray()); json["mode"] = Mode;
        json["counts"] = new JsonObject { ["recordsRead"] = Records, ["scriptRecords"] = Scripts.Count(s => s.Own), ["inOtherRecords"] = Scripts.Count(s => !s.Own), ["lines"] = Scripts.Sum(s => (long)s.Lines.Length) };
        if (Mode == "find")
        {
            json["find"] = Find;
            json["found"] = new JsonArray(Lines.Select(l => (JsonNode)new JsonObject { ["record"] = l.Script.Label, ["signature"] = l.Script.Signature, ["script"] = l.Script.Place, ["line"] = l.Line, ["text"] = l.Text }).ToArray());
        }
        else json["scripts"] = new JsonArray(Scripts.Select(s => (JsonNode)s.ToJson(Mode == "show")).ToArray());
    }

    protected override void Render(ReportBody body, ReportTextOptions o)
    {
        string plugins = string.Join(", ", Plugins);
        if (Mode == "show")
        {
            body.RowNoun = "lines";
            foreach (var s in Scripts)
            {
                body.Rows.Add($"{s.Name}, in {s.Plugin}{(s.Type.Length > 0 ? $", {s.Type} script" : "")}, {Plural(s.Lines.Length, "line")}{(s.Own ? s.AttachedBy.Count == 0 ? ", attached to nothing" : $", attached by {string.Join(", ", s.AttachedBy.Take(o.Detail ? int.MaxValue : 8))}{(!o.Detail && s.AttachedBy.Count > 8 ? $" and {N(s.AttachedBy.Count - 8)} more" : "")}" : "")}:");
                foreach (var line in s.Lines) body.Rows.Add(line);
            }
            return;
        }
        if (Mode == "find")
        {
            body.RowNoun = "lines";
            body.Head.Add($"Lines with \"{Find}\" in the scripts of {plugins}: {N(Lines.Count)}, in {Plural(Lines.Select(l => l.Script).Distinct().Count(), "script")} of {N(Scripts.Count)}.");
            foreach (var group in Lines.GroupBy(l => l.Script))
            {
                body.Rows.Add($"{group.Key.Name}:");
                foreach (var (_, line, text) in group) body.Rows.Add($"  {line}: {text.Trim()}");
            }
            body.Empty = "No script holds that text.";
            return;
        }
        body.RowNoun = "scripts";
        var own = Scripts.Where(s => s.Own).ToList();
        body.Head.Add($"Scripts of {plugins}: {Plural(own.Count, "script record")}, {N(own.Sum(s => (long)s.Lines.Length))} lines; {N(own.Count(s => s.AttachedBy.Count == 0))} attached to nothing in {(Plugins.Count == 1 ? "the plugin" : "these plugins")}.");
        var others = Scripts.Where(s => !s.Own).GroupBy(s => s.Signature).OrderByDescending(g => g.Count()).ToList();
        if (others.Count > 0)
            body.Head.Add($"Script text inside other records: {string.Join(", ", others.Select(g => $"{g.Key} {N(g.Count())}"))}. --find searches it too; --show <record> prints one record's.");
        foreach (var s in own)
        {
            body.Rows.Add($"  {s.Label}{(Plugins.Count > 1 ? $" in {s.Plugin}" : "")}: {s.Type}, {Plural(s.Lines.Length, "line")}, " +
                (s.AttachedBy.Count == 0 ? "attached to nothing" : $"attached by {Plural(s.AttachedBy.Count, "record")}: {string.Join(", ", s.AttachedBy.Take(o.Detail ? int.MaxValue : 2))}{(!o.Detail && s.AttachedBy.Count > 2 ? ", ..." : "")}"));
        }
        body.Empty = "No Script record in it.";
    }
}

public sealed class RecordScriptsReport
{
    readonly ReportSession _s;
    public RecordScriptsReport(ReportSession session) { _s = session; }

    /// <summary>World records that hold no script: terrain, and the older games' path grids and navmeshes.</summary>
    static readonly HashSet<string> NoScripts = new(StringComparer.Ordinal) { "LAND", "PGRD", "NAVM", "NAVI", "ROAD" };

    public RecordScriptsAnswer Scripts(string plugins, string? find, string? show)
    {
        return _s.Run(scope =>
        {
            var names = File.Exists(plugins) ? new List<string> { plugins } : PluginSet.Names(_s.Index, plugins).Names;
            var sides = names.Select(_s.Side).ToList();
            var answer = new RecordScriptsAnswer { Plugins = sides.Select(s => s.Shown).ToList(), Mode = show != null ? "show" : find != null ? "find" : "list", Find = find };
            var attached = new ConcurrentDictionary<string, ConcurrentBag<(int Order, string Label)>>(StringComparer.OrdinalIgnoreCase);
            for (int n = 0; n < sides.Count; n++)
            {
                var side = sides[n];
                ReportSession.AddSource(answer, side);
                if (side.Plugin.Segment is not { } seg || side.Plugin.Problems.ReadError != null) { ReportSession.AddProblemNotes(answer, side.Plugin); continue; }
                scope.Touch(side.Engine, side.Name);
                var file = side.Engine.Sessions.Get(side.Name).File;
                var ids = side.Plugin.FormIds;
                var label = _s.Compare.Labeller(side);
                var found = new ConcurrentBag<(int Entry, List<RecordScript> Scripts)>();
                var wanted = Enumerable.Range(0, seg.Count).Where(i => !NoScripts.Contains(seg.SignatureOf(seg[i]))).ToList();
                int order = n, unreadable = 0;
                Parallel.ForEach(wanted, i =>
                {
                    RawRecord raw;
                    try { raw = RawRecord.Read(file, seg[i].Offset); }
                    catch (RecordException) { Interlocked.Increment(ref unreadable); return; }
                    List<RawSubrecord>? texts = null;
                    string? key = null;
                    string Key() => key ??= ReportSession.Canon($"{seg[i].LocalId:X6}:{seg.Names[seg[i].Owner]}");
                    int type = -1;
                    foreach (var sub in raw.Subrecords)
                    {
                        if (sub.Signature == "SCTX") (texts ??= new()).Add(sub);
                        // The type is the two bytes at 16, of either form of the script's numbers
                        else if (sub.Signature is "SCHR" or "SCHD" && sub.Length >= 18 && type < 0) type = BinaryPrimitives.ReadUInt16LittleEndian(raw.Content(sub)[16..]);
                        else if (sub.Signature == "SCRI" && sub.Length == 4 && ids.TryResolve(BinaryPrimitives.ReadUInt32LittleEndian(raw.Content(sub)), out string owner, out uint id) && id != 0)
                            attached.GetOrAdd($"{id:X6}:{owner}", _ => new()).Add((order * 10_000_000 + i, Key()));
                    }
                    if (texts == null) return;
                    string sig = raw.Signature;
                    found.Add((i, texts.Select((t, k) => new RecordScript
                    {
                        Plugin = side.Shown, FormKey = Key(), Signature = sig, EditorId = seg.EditorId(i), Place = k + 1, Of = texts.Count,
                        Type = sig != "SCPT" ? "" : type switch { 0 => "object", 1 => "quest", 0x100 => "magic effect", _ => $"type {type}" },
                        Source = Text(raw.Content(t)),
                    }).ToList()));
                });
                if (unreadable > 0) answer.Notes.Add($"{side.Name}: {Plural(unreadable, "record")} couldn't be read from the bytes.");
                answer.Records += wanted.Count;
                foreach (var f in found.OrderBy(f => f.Entry))
                {
                    string text = label(f.Scripts[0].FormKey);
                    foreach (var s in f.Scripts) s.Label = text;
                    answer.Scripts.AddRange(f.Scripts);
                }
            }
            Func<string, string> name = key => _s.Engine.Label(key);
            foreach (var s in answer.Scripts.Where(s => s.Own))
                if (attached.TryGetValue(s.FormKey, out var by)) s.AttachedBy.AddRange(by.OrderBy(x => x.Order).Select(x => name(x.Label)).Distinct());
            answer.Read.Add($"{Plural(answer.Records, "record")} from {(sides.Count == 1 ? "its" : "their")} own bytes");

            if (show != null)
            {
                string want = show.Trim();
                string? asKey = HeaderIndex.TryParseFormKey(want, out _, out _) ? ReportSession.Canon(want) : null;
                var hits = answer.Scripts.Where(s => asKey != null ? s.FormKey.Equals(asKey, StringComparison.OrdinalIgnoreCase) : want.Equals(s.EditorId, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hits.Count == 0)
                {
                    var near = answer.Scripts.Where(s => s.EditorId?.Contains(want, StringComparison.OrdinalIgnoreCase) == true).Select(s => s.EditorId!).Distinct().Take(6).ToList();
                    throw new ReportException($"{string.Join(", ", answer.Plugins)} {(sides.Count == 1 ? "has" : "have")} no script in a record \"{want}\"",
                        near.Count > 0 ? $"did you mean {string.Join(", ", near)}" : "list the scripts first, and give an EditorID or FormKey as shown there");
                }
                answer.Scripts.Clear(); answer.Scripts.AddRange(hits);
            }
            else if (find != null)
                foreach (var s in answer.Scripts)
                    for (int i = 0; i < s.Lines.Length; i++)
                        if (s.Lines[i].Contains(find, StringComparison.OrdinalIgnoreCase)) answer.Lines.Add((s, i + 1, s.Lines[i]));
            return answer;
        });
    }

    static string Text(ReadOnlySpan<byte> bytes)
    {
        string t = Mutagen.Bethesda.Plugins.Meta.GameConstants.Get(GameInfo.Release).Encodings.NonTranslated.GetString(bytes);
        int end = t.IndexOf('\0');
        return end < 0 ? t : t[..end];
    }
}
