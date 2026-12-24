// profile --subrecords NVMI --fits (GAPS S241): does each of these subrecords fit its layout to the last byte, over every
// record of a set of plugins? The layout is Mutagen's hand-read one in the schema (Layouts/HandReadLayouts.xml), compiled
// into the fixed-step reader the list views and the world link index use (LayoutPlan); each subrecord is stepped through
// it from the files' bytes on all cores (inflated when compressed, at the record's form version) and counted as fitting
// (the layout ends on its last byte), ending early (it ends before a value or list the layout reads), having bytes left
// after the layout (how many, and whether they are all zero), or not following it (a value no Case takes). The rebuild's
// review asked it of NAVI's NVMI over 46 plugins and had to write Python. Nothing goes through Mutagen: the answer is
// about the layout this BethAgent's schema holds, the one its Mutagen reads.
using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

/// <summary>One subrecord of one record type, against its layout.</summary>
public sealed class SubrecordFit
{
    public required string RecordSig { get; init; }
    public required string Subrecord { get; init; }
    /// <summary>Where the layout comes from, in words.</summary>
    public required string Layout { get; init; }
    public long Checked, Fit, Early, Other, Records;
    /// <summary>Subrecords with bytes left after the layout, by how many bytes; and how many of them were all zero.</summary>
    public readonly SortedDictionary<int, (long All, long Zero)> Left = new();
    public long LeftAll => Left.Values.Sum(x => x.All);
    /// <summary>A layout that closes with Bytes to the end (NVMI's Unknown): that field, and in the subrecords that fit
    /// how many bytes it took, by length, with how many of them were all zero.</summary>
    public string? RestField { get; init; }
    public readonly SortedDictionary<int, (long All, long Zero)> Rest = new();
    /// <summary>Per plugin: the subrecords that don't fit (early, bytes left, other).</summary>
    public readonly Dictionary<string, long> PluginsOff = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The first records of each outcome that isn't a fit ("early", "left N", "other").</summary>
    internal readonly Dictionary<string, List<(RecordRef Ref, int At, int Length)>> First = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> Samples { get; } = new(StringComparer.Ordinal);
}

public sealed class SubrecordFitsReport(ReportSession session)
{
    public const int Kept = 3;

    public (double Seconds, long MemoryMB, string What) Estimate(SubrecordsOptions o)
    {
        var (set, bytes, records) = SubrecordsReport.Size(session, o);
        return (0.5 + bytes / 1048576.0 * 0.004, 600, $"The fit of {o.Signatures} to its layout steps through {ReportAnswer.N(records)} records ({Sizes.Text(bytes)}) of {set.Shown}");
    }

    /// <summary>The planned layout of each (record type, subrecord) asked for: the record type's own layout, or an
    /// AnyRecord one (a navmesh's NVNM in NAVM and GBFM).</summary>
    sealed record Planned(LayoutPlan Plan, string Layout);

    readonly record struct Outcome(int Sub, byte Kind, int At, int Length, bool Zero, int RestLength = -1);
    readonly record struct Stepped(int Set, int Entry, string RecordSig, List<Outcome>? Outcomes, bool Unreadable);

    public SubrecordFitsAnswer Fits(SubrecordsOptions o) => session.Run(scope =>
    {
        session.Index.Refresh();
        if (o.Signatures.Split(',', ' ').Any(s => s.Trim() is "*" || s.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)))
            throw new ReportException("--fits checks the subrecords named against their layout, and * (every subrecord) was given", "name them: --subrecords NVMI --fits --type NAVI");
        var sigs = SubrecordsReport.Signatures(o.Signatures);
        var set = PluginSet.Parse(session, o.In, "@all");
        string? onlyType = SubrecordsReport.TypeSig(session, o.Type);
        var answer = new SubrecordFitsAnswer { Set = set, Asked = sigs, Type = onlyType };
        var model = session.Schema.Model;
        var want = sigs.Select(s => BinaryPrimitives.ReadUInt32LittleEndian(Encoding.Latin1.GetBytes(s))).ToArray();

        // Each record type's plan for each subrecord asked (found once, on first use; null: none)
        var plans = new System.Collections.Concurrent.ConcurrentDictionary<(string Rec, int Sub), Planned?>();
        Planned? PlanOf(string rec, int sub) => plans.GetOrAdd((rec, sub), key =>
        {
            foreach (var h in model.HandLayouts.Where(x => x.Kind == "Record" && x.Sig == key.Rec).Concat(model.HandLayouts.Where(x => x.Kind == "AnyRecord")))
            {
                if (LayoutPlan.SubsOf(h) is not { } subs) continue;
                foreach (var s in subs)
                {
                    if (s.Sig != sigs[key.Sub]) continue;
                    var plan = LayoutPlan.Of(model, s.Sub, out string? why);
                    if (plan is { Partial: true }) plan = LayoutPlan.Of(model, s.Sub, out why, varying: true);
                    if (plan is { Partial: false })
                        return new Planned(plan, $"{(h.Kind == "AnyRecord" ? "any record's" : $"{key.Rec}'s")} {sigs[key.Sub]} in Mutagen's hand-read layouts");
                    lock (answer) answer.NotPlanned.Add($"{key.Rec} {sigs[key.Sub]}: its hand-read layout can't be stepped through to its end here ({why ?? "a list whose entries this reader can't size"}), so it isn't checked");
                    return null;
                }
            }
            return null;
        });

        var sets = new List<ReadSet>();
        var index = set.Index;
        foreach (var p in set.Plugins)
        {
            if (p.Segment is not { } seg) { answer.Notes.Add($"{p.Name} can't be read ({p.Problems.ReadError ?? "it has no header index"}): left out."); continue; }
            ReportSession.AddSource(answer, p);
            answer.PluginsRead++;
            var types = seg.Signatures.Select(s => onlyType == null || s.Signature == onlyType).ToArray();
            if (!types.Any(x => x)) continue;
            List<int>? entries = null;
            if (set.WinnersOnly)
            {
                entries = new List<int>();
                for (int e = 0; e < seg.Count; e++)
                    if (types[seg[e].Signature] && index.IsWinner(new RecordRef(p.Id, e))) entries.Add(e);
            }
            sets.Add(new ReadSet { Plugin = p, Signatures = types, Entries = entries });
        }
        var stats = new PipelineStats();
        var fits = new Dictionary<(string, int), SubrecordFit>();
        var noLayout = new HashSet<(string, int)>();
        foreach (var r in RecordPipeline.Read<Stepped>(sets, (in PipelineRecord rec, List<Stepped> output) =>
        {
            string rsig = rec.Plugin.Segment!.SignatureOf(rec.Header);
            if (rec.Problem != PipelineProblem.None) { output.Add(new Stepped(rec.Set, rec.EntryIndex, rsig, null, true)); return; }
            int form = rec.Head.Length >= 24 ? BinaryPrimitives.ReadUInt16LittleEndian(rec.Head[20..]) : 0;
            var outcomes = Step(rec.Data, want, rsig, form, PlanOf);
            if (outcomes != null) output.Add(new Stepped(rec.Set, rec.EntryIndex, rsig, outcomes, false));
        }, new PipelineOptions { Stats = stats }))
        {
            if (r.Unreadable) { answer.Unreadable++; answer.CouldNotRead(index, new RecordRef(sets[r.Set].Plugin.Id, r.Entry)); continue; }
            var p = sets[r.Set].Plugin;
            var rr = new RecordRef(p.Id, r.Entry);
            var counted = new HashSet<int>();
            foreach (var x in r.Outcomes!)
            {
                if (x.Kind == NoLayout) { noLayout.Add((r.RecordSig, x.Sub)); continue; }
                if (!fits.TryGetValue((r.RecordSig, x.Sub), out var f))
                    {
                    var planned = PlanOf(r.RecordSig, x.Sub)!;
                    fits[(r.RecordSig, x.Sub)] = f = new SubrecordFit { RecordSig = r.RecordSig, Subrecord = sigs[x.Sub], Layout = planned.Layout,
                        RestField = planned.Plan.RestSlot >= 0 ? planned.Plan.Slots[planned.Plan.RestSlot].Path : null };
                }
                f.Checked++;
                if (counted.Add(x.Sub)) f.Records++;
                string? kind = null;
                switch (x.Kind)
                {
                    case Fit:
                        f.Fit++;
                        if (x.RestLength >= 0) { var (ra, rz) = f.Rest.GetValueOrDefault(x.RestLength); f.Rest[x.RestLength] = (ra + 1, rz + (x.Zero ? 1 : 0)); }
                        break;
                    case Early: f.Early++; kind = "early"; break;
                    case Left:
                        int n = x.Length - x.At;
                        var (all, zero) = f.Left.GetValueOrDefault(n);
                        f.Left[n] = (all + 1, zero + (x.Zero ? 1 : 0));
                        kind = $"left {n}";
                        break;
                    default: f.Other++; kind = "other"; break;
                }
                if (kind == null) continue;
                f.PluginsOff[p.Name] = f.PluginsOff.GetValueOrDefault(p.Name) + 1;
                if (!f.First.TryGetValue(kind, out var firsts)) f.First[kind] = firsts = new();
                if (firsts.Count < Kept) firsts.Add((rr, x.At, x.Length));
            }
        }
        for (int s = 0; s < sets.Count; s++) { answer.Records += stats.Records[s]; answer.Bytes += stats.StoredBytes[s]; answer.Inflated += stats.Compressed[s]; }
        foreach (var f in fits.Values.OrderBy(f => sigs.IndexOf(f.Subrecord)).ThenBy(f => f.RecordSig, StringComparer.Ordinal))
        {
            foreach (var (kind, firsts) in f.First)
                f.Samples[kind] = firsts.Select(x => $"{index.Describe(x.Ref).Label} (stopped at byte {x.At} of {x.Length})").ToList();
            answer.Fits.Add(f);
        }
        foreach (var (rec, sub) in noLayout.Where(k => !fits.ContainsKey(k)).OrderBy(k => k.Item1, StringComparer.Ordinal))
            if (!answer.NotPlanned.Any(x => x.StartsWith($"{rec} {sigs[sub]}:", StringComparison.Ordinal)))
                answer.NotPlanned.Add($"{rec} {sigs[sub]}: {(model.HandLayouts.Any(h => h.Kind == "Record" && h.Sig == rec && h.Element.Descendants().Any(e => e.Attribute("sig")?.Value == sigs[sub])) ? "Mutagen's hand-read layout of it depends on the record's other subrecords, so it can't be stepped through alone here" : "no hand-read layout in the schema (its fields stand at fixed places: --lengths against describe's sizes checks it)")}");
        foreach (var s in sigs) if (!fits.Keys.Any(k => sigs[k.Item2] == s) && !noLayout.Any(k => sigs[k.Item2] == s)) answer.Missing.Add(s);
        answer.Read.Add($"the subrecords of {ReportAnswer.N(answer.Records)} records ({Sizes.Text(answer.Bytes)} as stored, {ReportAnswer.N(answer.Inflated)} inflated) of {ReportAnswer.Plural(answer.PluginsRead, "plugin")}, from the files' bytes, stepped through the schema's layouts");
        if (answer.Unreadable > 0) answer.Notes.Add(answer.UnreadLine(answer.Unreadable, answer.Unreadable == 1 ? "isn't counted" : "aren't counted"));
        if (set.WinnersOnly) answer.Notes.Add("@winners: each record counts once, in the version the game uses.");
        set.SayLeftOut(answer.Notes, onlyType);
        return answer;
    });

    const byte Fit = 0, Early = 1, Left = 2, OtherKind = 3, NoLayout = 4;

    /// <summary>Each subrecord asked for in one record, stepped through its layout. Null when the record holds none.</summary>
    static List<Outcome>? Step(ReadOnlySpan<byte> body, uint[] want, string rsig, int form, Func<string, int, Planned?> planOf)
    {
        List<Outcome>? outcomes = null;
        int p = 0; uint? big = null;
        while (p + 6 <= body.Length)
        {
            uint sig = BinaryPrimitives.ReadUInt32LittleEndian(body[p..]);
            int n = BinaryPrimitives.ReadUInt16LittleEndian(body[(p + 4)..]);
            p += 6;
            if (sig == 0x58585858 /* XXXX */ && n == 4 && p + 4 <= body.Length) { big = BinaryPrimitives.ReadUInt32LittleEndian(body[p..]); p += 4; continue; }
            long len = big ?? (uint)n; big = null;
            var data = body.Slice(p, (int)Math.Min(len, body.Length - p));
            p = (int)Math.Min(body.Length, p + len);
            int i = Array.IndexOf(want, sig);
            if (i < 0) continue;
            outcomes ??= new List<Outcome>();
            if (planOf(rsig, i) is not { } planned) { outcomes.Add(new Outcome(i, NoLayout, 0, data.Length, false)); continue; }
            var placed = planned.Plan.NewPlaced();
            bool ok = planned.Plan.Run(data, form, placed, out int end);
            if (ok)
            {
                // What the closing Bytes value took, and whether it was all zero
                int rest = planned.Plan.RestSlot >= 0 && placed.At[planned.Plan.RestSlot] is >= 0 and var at ? data.Length - at : -1;
                bool zero = true;
                if (rest > 0) foreach (byte b in data[^rest..]) if (b != 0) { zero = false; break; }
                outcomes.Add(new Outcome(i, Fit, end, data.Length, zero, rest));
            }
            else if (placed.PastEnd) outcomes.Add(new Outcome(i, Early, end, data.Length, false));
            else if (end < data.Length && Followed(planned.Plan, data, form, end))
            {
                bool zero = true;
                foreach (byte b in data[end..]) if (b != 0) { zero = false; break; }
                outcomes.Add(new Outcome(i, Left, end, data.Length, zero));
            }
            else outcomes.Add(new Outcome(i, OtherKind, end, data.Length, false));
        }
        return outcomes;
    }

    /// <summary>Whether the layout read its whole self in the first <paramref name="end"/> bytes: a run over only those
    /// bytes fits them (the bytes after are left over, not a value the layout failed on).</summary>
    static bool Followed(LayoutPlan plan, ReadOnlySpan<byte> data, int form, int end) => plan.Run(data[..end], form, plan.NewPlaced(), out _);
}

public sealed class SubrecordFitsAnswer : ReportAnswer
{
    public override string Kind => "profile";
    public required PluginSet Set { get; init; }
    public required List<string> Asked { get; init; }
    public string? Type { get; init; }
    public long Records, Bytes, Inflated, Unreadable;
    public int PluginsRead;
    public List<SubrecordFit> Fits { get; } = new();
    /// <summary>Kinds that hold a subrecord asked for but whose layout isn't checked, and why.</summary>
    public List<string> NotPlanned { get; } = new();
    public List<string> Missing { get; } = new();

    protected override void Render(ReportBody body, ReportTextOptions options)
    {
        body.Head.Add($"How {string.Join(", ", Asked)} in {(Type != null ? $"the {Type} records" : "the records")} of {Set.Shown} fit their layout: {Plural(Records, "record")} of {Plural(PluginsRead, "plugin")} stepped through, from the files' bytes, each subrecord through the layout this BethAgent's schema holds (the one its Mutagen reads), at the record's form version.");
        body.Head.Add("Fits: the layout ends on the subrecord's last byte. Ends early: the subrecord ends before a value or list the layout reads. Bytes left: the layout ends before the subrecord does. Doesn't follow: another reason (a value no Case takes).");
        body.RowNoun = "rows";
        if (Fits.Count > 0)
        {
            body.Head.Add("");
            body.Head.Add("| Record type | Subrecord | Checked (records) | Fit | End early | Bytes left (all zero) | Don't follow | Plugins with one that doesn't fit |");
            body.Head.Add("|---|---|---|---|---|---|---|---|");
        }
        foreach (var f in Fits)
        {
            var off = f.PluginsOff.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToList();
            int ps = options.Detail ? off.Count : 3;
            string pl = off.Count == 0 ? "" : $"{off.Count}: {string.Join(", ", off.Take(ps).Select(x => $"{x.Key} {N(x.Value)}"))}{(off.Count > ps ? ", …" : "")}";
            string left = f.LeftAll == 0 ? "0" : $"{N(f.LeftAll)} ({N(f.Left.Values.Sum(x => x.Zero))})";
            body.Rows.Add($"| {f.RecordSig} | {f.Subrecord} | {N(f.Checked)} ({N(f.Records)}) | {N(f.Fit)} | {N(f.Early)} | {left} | {N(f.Other)} | {Cell(pl)} |");
        }
        foreach (var f in Fits)
        {
            if (f.Left.Count > 0)
                body.Rows.Add($"{f.RecordSig} {f.Subrecord}, bytes left: " + string.Join("; ", f.Left.Select(x => $"{Plural(x.Key, "byte")} in {N(x.Value.All)} ({N(x.Value.Zero)} all zero)")));
            foreach (var (kind, samples) in f.Samples.OrderBy(x => x.Key, StringComparer.Ordinal))
                body.Rows.Add($"{f.RecordSig} {f.Subrecord}, {(kind == "early" ? "ends early" : kind == "other" ? "doesn't follow" : $"{kind[5..]} bytes left")}: {string.Join("; ", samples)}");
            if (f.RestField != null)
                body.Rows.Add($"{f.RecordSig} {f.Subrecord}: the layout closes with {f.RestField}, bytes to the subrecord's end; in the {N(f.Fit)} that fit it took "
                    + string.Join("; ", f.Rest.Select(x => $"{Plural(x.Key, "byte")} in {N(x.Value.All)} ({N(x.Value.Zero)} all zero)")) + ".");
            body.Rows.Add($"{f.RecordSig} {f.Subrecord}: the layout is {f.Layout}.");
        }
        foreach (var s in NotPlanned) body.Rows.Add(s);
        foreach (var s in Missing) body.Rows.Add($"{s}: no record in {Set.Shown}{(Type != null ? $" of type {Type}" : "")} holds it{Set.ButNot(Type)}.");
    }

    protected override void Fill(JsonObject json)
    {
        json["plugins"] = Set.Shown;
        json["subrecords"] = new JsonArray(Asked.Select(a => (JsonNode)a).ToArray());
        json["type"] = Type;
        json["records"] = Records;
        json["pluginsRead"] = PluginsRead;
        json["unreadable"] = Unreadable;
        json["fits"] = new JsonArray(Fits.Select(f => (JsonNode)new JsonObject
        {
            ["recordType"] = f.RecordSig, ["subrecord"] = f.Subrecord, ["layout"] = f.Layout, ["checked"] = f.Checked, ["records"] = f.Records,
            ["fit"] = f.Fit, ["early"] = f.Early, ["other"] = f.Other, ["restField"] = f.RestField,
            ["rest"] = new JsonObject(f.Rest.Select(x => KeyValuePair.Create(x.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), (JsonNode?)new JsonObject { ["subrecords"] = x.Value.All, ["allZero"] = x.Value.Zero }))),
            ["bytesLeft"] = new JsonObject(f.Left.Select(x => KeyValuePair.Create(x.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), (JsonNode?)new JsonObject { ["subrecords"] = x.Value.All, ["allZero"] = x.Value.Zero }))),
            ["byPlugin"] = new JsonObject(f.PluginsOff.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
            ["samples"] = new JsonObject(f.Samples.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(x.Value.Select(s => (JsonNode)s).ToArray())))),
        }).ToArray());
        json["notChecked"] = new JsonArray(NotPlanned.Select(s => (JsonNode)s).ToArray());
        json["missing"] = new JsonArray(Missing.Select(s => (JsonNode)s).ToArray());
    }
}
