// What the game has where it takes more, or something else, than the winning record (GAPS S292). An override replaces the
// record in nearly every type, and then the winner is the answer. Where it isn't, the code of Fallout 4 and Starfield was read
// (nobody watched it in a running game; the older games' rules aren't told here):
//  - a location's special references, unique NPCs and (Starfield) unique base forms add up over every plugin that holds it;
//  - the navmesh map (NAVI) is put together from the entries of every plugin;
//  - a game setting, and a default object, is found by its name: of two records with one name the one read last counts;
//  - a topic's subtype and category go by its four letters (SNAM), not by the numbers in DATA;
//  - Starfield: the order of a topic's lines is the list (TIFL) of the last plugin that holds the topic;
//  - a leveled list counts its entries in one byte: at the 256th it is empty again.
// Everything is read from the records' bytes: a few records of each plugin, none through Mutagen.
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethAgent.Index;

namespace BethAgent.Records;

public static class GameHas
{
#if GAME_FALLOUT4
    static readonly bool Known = true, LinesListed = false; const int SpecialSize = 16;
#elif GAME_SKYRIM || GAME_FALLOUT3 || GAME_OBLIVION
    static readonly bool Known = false, LinesListed = false; const int SpecialSize = 16;
#else
    static readonly bool Known = true, LinesListed = true; const int SpecialSize = 20;
#endif
    const uint Deleted = 0x20;

    /// <summary>A location's lists that add up: what one is called, the subrecords that add to it (whole entries), the one that
    /// takes out, an entry's size, and which of its links name it: 0 the first alone, 1 the first two.</summary>
    static readonly (string Name, string[] Adds, string Takes, int Size, int KeyLinks)[] Lists =
    {
        ("special reference", new[] { "ACSR", "LCSR" }, "RCSR", SpecialSize, 2), ("unique NPC", new[] { "ACUN", "LCUN" }, "RCUN", 12, 1), ("unique base form", new[] { "ACUR", "LCUR" }, "RCUR", 12, 1),
    };
    static readonly HashSet<string> Leveled = new(StringComparer.Ordinal) { "LVLI", "LVLN", "LVSP", "LVLP", "LVLB", "LVSC" };

    /// <summary>The types the view "game" has something for.</summary>
    public static bool HasView(string signature) => Known && (signature is "LCTN" or "GMST" or "DFOB" or "NAVI" || LinesListed && signature == "DIAL");

    /// <summary>The fields of a type whose winning record isn't all the game has, for a note on a question that reads them.</summary>
    public static readonly HashSet<string> AddedFields = Known ? new(StringComparer.OrdinalIgnoreCase)
    {
        "LocationRefTypeReferencesAdded", "LocationRefTypeReferencesStatic", "LocationRefTypeReferencesRemoved", "UniqueActorReferencesAdded", "UniqueActorReferencesStatic", "UniqueActorReferencesRemoved",
        "AddedSpecialReferences", "MasterSpecialReferences", "RemovedSpecialReferences", "AddedUniqueNpcs", "MasterUniqueNpcs", "RemovedUniqueNpcs", "AddedUniqueBaseForms", "LocationCellUniqueReferences", "RemovedUniqueBaseForms",
    } : new();

    /// <summary>One plugin's version of a record, from its bytes, with what reads its FormIDs.</summary>
    sealed record Version(IndexedPlugin Plugin, RecordRef Ref, RawRecord Raw)
    {
        public string Key(HeaderIndex index, uint id) => id == 0 ? "Null" : Plugin.FormIds.TryResolve(id, out string owner, out uint local) ? $"{local:X6}:{index.Plugin(owner)?.Name ?? owner}" : id.ToString("X8", CultureInfo.InvariantCulture);
        public IEnumerable<byte[]> All(string signature) => Raw.Subrecords.Where(s => s.Signature == signature).Select(s => Raw.Content(s).ToArray());
    }

    static Version Read(HeaderIndex index, RecordRef r)
    {
        var p = index.Plugins[r.Plugin];
        using var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new(p, r, RawRecord.Read(file, p.Segment![r.Entry].Offset));
    }

    /// <summary>The versions the game reads, in load order.</summary>
    static List<RecordRef> Loaded(HeaderIndex index, RecordRef r) => (index.Versions(index.FormKeyOf(r))?.Holders ?? Array.Empty<RecordRef>()).Where(h => index.Plugins[h.Plugin].InPlay).ToList();
    static bool IsDeleted(HeaderIndex index, RecordRef r) => (index.Plugins[r.Plugin].Segment![r.Entry].Flags & Deleted) != 0;

    /// <summary>One entry of a location's list as the game has it: its links, and the plugin whose entry it is.</summary>
    public sealed record Entry(string List, string First, string Second, string Plugin);

    /// <summary>A location's lists as the game adds them up, and how many entries each version has.</summary>
    static (List<Entry> Have, List<(string Plugin, int[] Entries)> Versions) Location(HeaderIndex index, List<RecordRef> versions)
    {
        var have = Lists.Select(_ => new List<Entry>()).ToArray(); var counts = new List<(string, int[])>();
        foreach (var r in versions)
        {
            if (IsDeleted(index, r)) continue;
            var v = Read(index, r); var mine = Lists.Select(_ => new HashSet<(string, string)>()).ToArray();   // (each once: a version can name one twice)
            foreach (var s in v.Raw.Subrecords)
                for (int l = 0; l < Lists.Length; l++)
                {
                    var (name, adds, takes, size, links) = Lists[l];
                    var bytes = v.Raw.Content(s);
                    if (adds.Contains(s.Signature))
                        for (int at = 0; at + size <= bytes.Length; at += size)
                        {
                            var e = new Entry(name, v.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..])), v.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..])), v.Plugin.Name);
                            mine[l].Add((e.First, links == 1 ? "" : e.Second));
                            int same = have[l].FindIndex(x => x.First == e.First && (links == 1 || x.Second == e.Second));
                            if (same >= 0) have[l][same] = e; else have[l].Add(e);
                        }
                    else if (s.Signature == takes)
                        for (int at = 0; at + 4 <= bytes.Length; at += 4)
                        {
                            string gone = v.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]));
                            int same = have[l].FindIndex(x => (links == 1 ? x.First : x.Second) == gone);
                            if (same >= 0) have[l].RemoveAt(same);
                        }
                }
            counts.Add((v.Plugin.Name, mine.Select(m => m.Count).ToArray()));
        }
        return (have.SelectMany(x => x).ToList(), counts);
    }

    static string Counted(Func<int, int> of) => string.Join(", ", Enumerable.Range(0, Lists.Length).Where(l => of(l) > 0).Select(l => $"{of(l):N0} {Lists[l].Name}{(of(l) == 1 ? "" : "s")}"));

    /// <summary>Every loaded record of the type with this name, in the order the game reads them.</summary>
    static List<RecordRef> Named(HeaderIndex index, string signature, string name) => index.FindEditorId(name)
        .Where(x => index.Plugins[x.Plugin] is { InPlay: true, Segment: { } seg } && seg.SignatureOf(seg[x.Entry]) == signature)
        .OrderBy(x => index.Plugins[x.Plugin].Order.Position).ThenBy(x => index.Plugins[x.Plugin].Segment![x.Entry].Offset).ToList();

    /// <summary>The setting or default object of this name that counts in the game, when that is the only kind of record with it.</summary>
    public static RecordRef? ByName(HeaderIndex index, string name)
    {
        if (!Known) return null;
        var all = index.FindEditorId(name).Where(x => index.Plugins[x.Plugin] is { InPlay: true, Segment: not null }).Select(x => index.Plugins[x.Plugin].Segment!.SignatureOf(index.Plugins[x.Plugin].Segment![x.Entry])).Distinct().ToList();
        return all.Count == 1 && all[0] is "GMST" or "DFOB" && Named(index, all[0], name) is { Count: > 0 } named ? named[^1] : null;
    }

    /// <summary>A setting's value as its bytes have it: what it is follows from its name's first letter.</summary>
    static string Value(HeaderIndex index, RecordRef r, string signature, string name)
    {
        var v = Read(index, r);
        if (v.All("DATA").FirstOrDefault() is not { Length: >= 1 } d) return "no DATA";
        if (signature == "DFOB") return d.Length < 4 ? "?" : v.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(d));
        char kind = char.ToLowerInvariant(name[0]);
        if (kind == 's') return v.Plugin.Header!.Localized && d.Length == 4 ? $"text {BinaryPrimitives.ReadUInt32LittleEndian(d):X8} of its strings files" : $"\"{TextEncodings.NonTranslated.GetString(d.AsSpan(0, d.Length - (d[^1] == 0 ? 1 : 0)))}\"";
        if (d.Length < 4) return RawRecord.Hex(d);
        return kind switch
        {
            'f' => BinaryPrimitives.ReadSingleLittleEndian(d).ToString("R", CultureInfo.InvariantCulture),
            'b' => BinaryPrimitives.ReadInt32LittleEndian(d) != 0 ? "true" : "false",
            'u' => BinaryPrimitives.ReadUInt32LittleEndian(d).ToString(CultureInfo.InvariantCulture),
            _ => BinaryPrimitives.ReadInt32LittleEndian(d).ToString(CultureInfo.InvariantCulture),
        };
    }

    static string LabelOf(HeaderIndex index, RecordRef r) => index.Describe(r).Label;

    /// <summary>A topic's lines in the game's order: those the last plugin's list names, then the ones it doesn't.</summary>
    static (List<string> Listed, List<string> Behind, string Last)? Lines(HeaderIndex index, RecordRef topic, List<RecordRef> versions)
    {
        if (versions.Count == 0) return null;
        var last = Read(index, versions[^1]);
        string key = index.FormKeyOf(topic);
        var lines = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // (a line stands below its topic in every plugin that holds it, and each of those holds the topic too)
        foreach (var v in versions)
        {
            var seg = index.Plugins[v.Plugin].Segment!;
            ulong mine = seg[v.Entry].Key;
            foreach (int i in seg.EntriesOf("INFO"))
                if (seg.TryGetParent(seg[i], out int owner, out uint id) && ((ulong)owner << 24 | id) == mine)
                {
                    string line = index.FormKeyOf(new RecordRef(v.Plugin, i));
                    if (seen.Add(line)) lines.Add(line);
                }
        }
        var named = last.All("TIFL").SelectMany(b => Enumerable.Range(0, b.Length / 4).Select(i => last.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i * 4))))).ToList();
        var listed = named.Where(seen.Contains).ToList();
        return (listed, lines.Except(listed, StringComparer.OrdinalIgnoreCase).ToList(), last.Plugin.Name);
    }

    const string Code = "read in the game's code";

    /// <summary>What to tell beside a record, each a line, only where it matters for this one. <paramref name="winner"/>: it was asked
    /// for with no plugin named, so it stands for what the game has.</summary>
    public static List<string> Notes(HeaderIndex index, RecordRef r, bool winner)
    {
        var notes = new List<string>();
        if (!Known) return notes;
        var seg = index.Plugins[r.Plugin].Segment!;
        string sig = seg.SignatureOf(seg[r.Entry]);
        if (Leveled.Contains(sig))
        {
            int n = Read(index, r).Raw.Subrecords.Count(s => s.Signature == "LVLO");
            if (n > 255) notes.Add($"It has {n:N0} entries. The game counts them in one byte and starts again with an empty list at the 256th, so only the last {n % 256:N0} are left there ({Code}).");
        }
        else if (sig == "DIAL")
        {
            var raw = Read(index, r);
            if (raw.All("SNAM").FirstOrDefault() is { Length: 4 } letters && raw.All("DATA").FirstOrDefault() is { Length: >= 4 } data
                && TopicSubtypes.Of(Encoding.Latin1.GetString(letters)) is { } means && (means.Number != BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2)) || means.Category != data[1]))
                notes.Add($"The game takes a topic's subtype and category from its four letters ({Encoding.Latin1.GetString(letters)}: {means.Name}, {means.CategoryName}), not from the numbers in DATA that Subtype and Category show here ({Code}).");
            if (winner && LinesListed && Loaded(index, r) is { Count: > 1 } versions && Lines(index, r, versions) is { Behind.Count: > 0 } order)
                notes.Add($"{order.Behind.Count:N0} of its {order.Listed.Count + order.Behind.Count:N0} lines {(order.Behind.Count == 1 ? "isn't" : "aren't")} in the list of {order.Last}, the last plugin that holds the topic, which gives their order in the game: {(order.Behind.Count == 1 ? "it goes" : "they go")} behind the others ({Code}). The view game shows the order.");
        }
        else if (!winner) return notes;
        else if (sig == "LCTN")
        {
            var versions = Loaded(index, r);
            if (versions.Count < 2) return notes;
            var (have, by) = Location(index, versions);
            int[] sum = Lists.Select(l => have.Count(e => e.List == l.Name)).ToArray();
            var mine = by.Count == 0 ? new int[Lists.Length] : by[^1].Entries;
            if (Enumerable.Range(0, sum.Length).All(l => sum[l] == mine[l])) return notes;
            string own = Counted(l => mine[l]);
            notes.Add($"The game adds these lists of a location up over every plugin that holds it ({Code}): {Counted(l => sum[l])} from {by.Count:N0} plugins, where {index.Plugins[r.Plugin].Name}'s version, the last, has {(own.Length == 0 ? "none" : own)}. The view game lists them.");
        }
        else if (sig == "NAVI")
        {
            int n = Loaded(index, r).Count;
            if (n > 1) notes.Add($"The game puts one navmesh map together from the entries of every plugin that has one ({Code}): {n:N0} plugins do, and this version holds only {index.Plugins[r.Plugin].Name}'s. The view game counts them.");
        }
        else if (sig is "GMST" or "DFOB" && index.Describe(r).EditorId is { Length: > 0 } name)
        {
            var all = Named(index, sig, name);
            int records = all.Select(index.FormKeyOf).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (records > 1)
            {
                var last = all[^1];
                notes.Add($"The game finds {(sig == "GMST" ? "a setting" : "a default object")} by its name, not by its FormID ({Code}): {records:N0} records are called {name}, and the one loaded last counts, {(last == r ? "this one" : $"{index.Describe(last).FormKey} in {index.Plugins[last.Plugin].Name}, {Value(index, last, sig, name)}")}. The view game lists them.");
            }
        }
        return notes;
    }

    /// <summary>The view "game": what the game has of a record it doesn't take whole from the last plugin. Head lines, then rows.
    /// Null when the type has none.</summary>
    /// <param name="label">A FormKey as EditorID (FormID:plugin).</param>
    public static (List<string> Head, List<string> Rows)? View(HeaderIndex index, RecordRef r, Func<string, string> label)
    {
        var seg = index.Plugins[r.Plugin].Segment!;
        string sig = seg.SignatureOf(seg[r.Entry]);
        if (!HasView(sig)) return null;
        var head = new List<string>(); var rows = new List<string>();
        var versions = Loaded(index, r);
        string L(string key) => key == "Null" ? "Null" : label(key);
        if (sig == "LCTN")
        {
            var (have, by) = Location(index, versions);
            head.Add($"What the game has of its lists, added up over the {by.Count:N0} loaded plugin{(by.Count == 1 ? "" : "s")} that hold{(by.Count == 1 ? "s" : "")} it ({Code}): {(have.Count == 0 ? "nothing" : Counted(l => have.Count(e => e.List == Lists[l].Name)))}.");
            head.Add("In each version: " + string.Join("; ", by.Select(v => $"{v.Plugin} {(Counted(l => v.Entries[l]) is { Length: > 0 } c ? c : "none")}")) + ".");
            head.Add("Every other field is the last version's (the card view). An entry counts once here; the game may drop some again, when the object doesn't carry the reference type any more.");
            head.Add("| List | What | Reference | From |"); head.Add("| :--- | :--- | :--- | :--- |");
            foreach (var e in have) rows.Add($"| {e.List} | {L(e.First)} | {L(e.Second)} | {e.Plugin} |");
        }
        else if (sig == "NAVI")
        {
            var place = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); long all = 0; var by = new List<(string Plugin, int Entries)>();
            foreach (var x in versions)
            {
                var v = Read(index, x); int n = 0;
                foreach (var s in v.Raw.Subrecords)
                {
                    if (s.Signature != "NVMI" || s.Length < 4) continue;
                    place[v.Key(index, BinaryPrimitives.ReadUInt32LittleEndian(v.Raw.Content(s)))] = v.Plugin.Name; n++;
                }
                by.Add((v.Plugin.Name, n)); all += n;
            }
            var stay = place.Values.GroupBy(x => x, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            head.Add($"The navmesh map the game puts together from {by.Count:N0} plugin{(by.Count == 1 ? "" : "s")} ({Code}): {place.Count:N0} navmeshes, from {all:N0} entries; a later plugin's entry takes the place of an earlier one for the same navmesh.");
            head.Add("| Plugin | Entries | In the game |"); head.Add("| :--- | ---: | ---: |");
            foreach (var (plugin, n) in by) rows.Add($"| {plugin} | {n:N0} | {stay.GetValueOrDefault(plugin):N0} |");
        }
        else if (sig == "DIAL")
        {
            if (Lines(index, r, versions) is not { } order) return null;
            head.Add($"Its lines in the order the game asks them ({Code}): the list of {order.Last}, the last loaded plugin that holds the topic, then the lines that list doesn't name.");
            head.Add("| # | Line | In the list |"); head.Add("| ---: | :--- | :--- |");
            foreach (var x in order.Listed) rows.Add($"| {rows.Count + 1} | {L(x)} | yes |");
            foreach (var x in order.Behind) rows.Add($"| {rows.Count + 1} | {L(x)} | no: goes behind |");
        }
        else
        {
            if (index.Describe(r).EditorId is not { Length: > 0 } name) return null;
            var all = Named(index, sig, name);
            head.Add($"The game finds {(sig == "GMST" ? "a setting" : "a default object")} by its name, not by its FormID ({Code}): each loaded record called {name}, in load order. The last one counts.");
            head.Add("| Record | Plugin | Value | Counts |"); head.Add("| :--- | :--- | :--- | :--- |");
            foreach (var x in all) rows.Add($"| {LabelOf(index, x)} | {index.Plugins[x.Plugin].Name} | {(sig == "DFOB" ? L(Value(index, x, sig, name)) : Value(index, x, sig, name))} | {(x == all[^1] ? "yes" : "no")} |");
        }
        return (head, rows);
    }
}
