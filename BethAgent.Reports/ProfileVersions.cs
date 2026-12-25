// profile --versions (GAPS S295): the form versions of all record types across plugins at once. The version in a record's header says
// which layout the game reads its bytes by, so an old one is where a short form, a number in place of a link or another scale
// is found; SQL gives it one record type at a time. Read from the record headers alone (two bytes each, in the file's order):
// nothing is inflated and nothing goes through Mutagen.
using System.IO.MemoryMappedFiles;
using System.Text.Json.Nodes;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

/// <summary>One form version of one record type.</summary>
public sealed class VersionCount
{
    public required string RecordSig { get; init; }
    public required ushort Version { get; init; }
    public long Records;
    /// <summary>The records per plugin, in the set's order.</summary>
    public readonly Dictionary<string, long> Plugins = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The first record (set order, then file order).</summary>
    public string Sample { get; internal set; } = "";
}

public sealed class FormVersionsReport(ReportSession session)
{
    public (double Seconds, long MemoryMB, string What) Estimate(SubrecordsOptions o)
    {
        var (set, _, records) = SubrecordsReport.Size(session, o);
        return (0.3 + records * 1.5e-6, 200, $"The form versions read the headers of {ReportAnswer.N(records)} records of {set.Shown}");
    }

    public FormVersionsAnswer Versions(SubrecordsOptions o) => session.Run(scope =>
    {
        bool forms = LengthCount.HasForms;   // (Oblivion's have none; not the constant itself, or the rest is dead code there)
        if (!forms) throw new ReportException($"{GameInfo.Name}'s records have no form version", "a plugin's own version is in its header: query \"SELECT Plugin, Version FROM Plugins;\"");
        session.Index.Refresh();
        var set = PluginSet.Parse(session, o.In, "@all");
        string? onlyType = SubrecordsReport.TypeSig(session, o.Type);
        var answer = new FormVersionsAnswer { Set = set, Type = onlyType };
        var index = set.Index;
        var counts = new Dictionary<(string, ushort), VersionCount>();
        foreach (var p in set.Plugins)
        {
            if (p.Segment is not { } seg) { answer.Notes.Add($"{p.Name} can't be read ({p.Problems.ReadError ?? "it has no header index"}): left out."); continue; }
            ReportSession.AddSource(answer, p);
            answer.PluginsRead++;
            var places = new List<(long Offset, int Entry)>();
            for (int e = 0; e < seg.Count; e++)
                if ((onlyType == null || seg.SignatureOf(seg[e]) == onlyType) && (!set.WinnersOnly || index.IsWinner(new RecordRef(p.Id, e)))) places.Add((seg[e].Offset, e));
            if (places.Count == 0) continue;
            places.Sort();
            using var stream = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            using var file = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
            using var view = file.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
            foreach (var (offset, entry) in places)
            {
                if (offset + GameInfo.HeaderLength > length) { answer.Unreadable++; answer.CouldNotRead(index, new RecordRef(p.Id, entry)); continue; }
                ushort version = view.ReadUInt16(offset + 20);
                string sig = seg.SignatureOf(seg[entry]);
                if (!counts.TryGetValue((sig, version), out var c))
                    counts[(sig, version)] = c = new VersionCount { RecordSig = sig, Version = version, Sample = index.Describe(new RecordRef(p.Id, entry)).Label };
                c.Records++; answer.Records++;
                c.Plugins[p.Name] = c.Plugins.GetValueOrDefault(p.Name) + 1;
            }
        }
        answer.Counts.AddRange(counts.Values.OrderBy(c => c.RecordSig, StringComparer.Ordinal).ThenBy(c => c.Version));
        answer.Read.Add($"the headers of {ReportAnswer.N(answer.Records)} records of {ReportAnswer.Plural(answer.PluginsRead, "plugin")}");
        if (answer.Unreadable > 0) answer.Notes.Add(answer.UnreadLine(answer.Unreadable, answer.Unreadable == 1 ? "isn't counted" : "aren't counted"));
        if (set.WinnersOnly) answer.Notes.Add("@winners: each record counts once, in the version the game uses.");
        set.SayLeftOut(answer.Notes, onlyType);
        return answer;
    });
}

public sealed class FormVersionsAnswer : ReportAnswer
{
    public override string Kind => "profile";
    public required PluginSet Set { get; init; }
    public string? Type { get; init; }
    public long Records, Unreadable;
    public int PluginsRead;
    /// <summary>By record type, then version.</summary>
    public List<VersionCount> Counts { get; } = new();

    const int ShownVersions = 8;

    protected override void Render(ReportBody body, ReportTextOptions options)
    {
        var types = Counts.GroupBy(c => c.RecordSig).ToList();
        body.Head.Add($"The form versions of {(Type != null ? $"the {Type} records" : "the records")} of {Set.Shown}: {Plural(Records, "record")} of {Plural(types.Count, "type")} in {Plural(PluginsRead, "plugin")}, {Plural(Counts.Select(c => c.Version).Distinct().Count(), "version")}, from the record headers.");
        body.RowNoun = "rows";
        body.Empty = $"No record{(Type != null ? $" of type {Type}" : "")} in {Set.Shown}{Set.ButNot(Type)}.";
        if (types.Count == 0) return;
        body.Head.Add("");
        if (options.Detail)
        {
            body.Head.Add("| Record type | Form version | Records | Plugins | First record |");
            body.Head.Add("|---|---|---|---|---|");
            foreach (var c in Counts)
                body.Rows.Add($"| {c.RecordSig} | {c.Version} | {N(c.Records)} | {c.Plugins.Count}: {Cell(string.Join(", ", c.Plugins.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key} {N(x.Value)}")))}{(c.Plugins.Count > 6 ? ", …" : "")} | {Cell(c.Sample)} |");
            return;
        }
        body.Head.Add("| Record type | Records | Versions | The most used: records | The oldest: first record |");
        body.Head.Add("|---|---|---|---|---|");
        foreach (var t in types)
        {
            var top = t.OrderByDescending(c => c.Records).Take(ShownVersions).ToList();
            body.Rows.Add($"| {t.Key} | {N(t.Sum(c => c.Records))} | {t.Count()} | {string.Join("; ", top.Select(c => $"{c.Version}: {N(c.Records)}"))}{(t.Count() > top.Count ? "; …" : "")} | {t.First().Version}: {Cell(t.First().Sample)} |");
        }
        body.Rows.Add("--detail gives each version of each type with its plugins and first record.");
    }

    protected override void Fill(JsonObject json)
    {
        json["plugins"] = Set.Shown;
        json["type"] = Type;
        json["records"] = Records;
        json["pluginsRead"] = PluginsRead;
        json["unreadable"] = Unreadable;
        json["versions"] = JsonPart(json, Counts, "rows", c => new JsonObject
        {
            ["recordType"] = c.RecordSig, ["formVersion"] = c.Version, ["records"] = c.Records, ["plugins"] = c.Plugins.Count, ["sample"] = c.Sample,
            ["byPlugin"] = new JsonObject(c.Plugins.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
        });
    }
}
