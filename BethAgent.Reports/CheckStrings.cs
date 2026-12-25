// check, the strings files of a localized plugin (GAPS S294): its texts stand in .strings, .dlstrings and .ilstrings files, one of
// each for a language, and its records hold only their numbers.
//  - strings-order: the list of numbers at the start of a .dlstrings or .ilstrings file must rise. Fallout 4 and Starfield search
//    it by halving it (read in the code of both; Skyrim has the same files), so a text whose number stands out of order may not be
//    found and shows as "LOOKUP FAILED!". Mutagen, and so BethAgent, finds it all the same. A .strings file isn't searched that way.
//  - strings-texts: a number in a record that no strings file of the plugin has, in any language.
// Which files are read, loose or in an archive, is Mutagen's rule (StringFiles.cs): the one BethAgent reads the texts by.
using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Strings;
using BethAgent.Compare;
using BethAgent.Records;

namespace BethAgent.Reports;

using static ReportAnswer;

public sealed partial class CheckReport
{
    /// <summary>The number of texts a search by halving misses in a list of numbers, and the first one that doesn't rise.</summary>
    internal static (int Missed, int OutOfOrder, int First) Halving(ReadOnlySpan<uint> ids)
    {
        int outOfOrder = 0, first = -1, missed = 0;
        for (int i = 1; i < ids.Length; i++) if (ids[i] <= ids[i - 1]) { outOfOrder++; if (first < 0) first = i; }
        if (outOfOrder == 0) return (0, 0, -1);
        foreach (uint id in ids)
        {
            int lo = 0, hi = ids.Length - 1; bool found = false;
            while (lo <= hi && !found)
            {
                int mid = lo + (hi - lo) / 2;
                if (ids[mid] == id) found = true; else if (ids[mid] < id) lo = mid + 1; else hi = mid - 1;
            }
            if (!found) missed++;
        }
        return (missed, outOfOrder, first);
    }

    /// <summary>The strings files' own checks. Gives the finding the records' texts go to, or null when that isn't judged.</summary>
    CheckFinding? StringsFiles(PluginSide side, CheckAnswer answer)
    {
        var p = side.Plugin;
        if (p.Header is not { Localized: true }) return null;
        var fOrder = Add(answer, "strings-order", "The numbers in its strings files rise", CheckLevel.Error,
            "a .dlstrings or .ilstrings file starts with the list of its texts' numbers. The game finds a text by halving that list, so one that stands out of order may show as \"LOOKUP FAILED!\"; here and in Mutagen it reads all the same");
        fOrder.Note = "Save the plugin with a tool that writes the numbers in order (the Creation Kit does), or sort the list. That the game searches so was read in the code of Fallout 4 and Starfield, not watched in a running game.";
        var fTexts = Add(answer, "strings-texts", "Its texts are in its strings files", CheckLevel.Error, "a localized plugin holds only the number of each text; one that no strings file has shows no text in the game");

        List<StringsTableSource> tables;
        try
        {
            tables = StringFiles.Lookup(p.Path, p.Name, _s.DataFolder, StringFiles.ReadParameters(p.Path, p.Name, _s.DataFolder, _s.Compare.Language)).EnumerateTables().ToList();
        }
        catch (Exception e) when (PluginStrings.IsFault(e))
        {
            fOrder.NotRun = fTexts.NotRun = $"its strings files couldn't be listed: {PluginStrings.Why(e)}";
            return null;
        }
        if (tables.Count == 0)
        {
            fOrder.NotRun = "no strings file of it was found";
            fTexts.Rows.Add(new CheckRow { Problem = $"it is localized and has no strings files: none named {Path.GetFileNameWithoutExtension(p.Name)}_<language> in {StringFiles.LooseFolder(p.Path, p.Name, _s.DataFolder)} or in its archives" });
            return null;
        }
        int read = 0;
        foreach (var t in tables.OrderBy(t => t.Language).ThenBy(t => t.Source))
        {
            string name = Path.GetFileName((t.ArchiveEntryPath ?? t.SourcePath).Replace('/', '\\')) + (t.ArchivePath == null ? "" : $" in {Path.GetFileName(t.ArchivePath)}");
            uint[] ids;
            try { ids = Numbers(t); read++; }
            catch (Exception e) when (PluginStrings.IsFault(e)) { fTexts.Rows.Add(new CheckRow { Problem = $"{name} couldn't be read: {PluginStrings.Why(e)}" }); continue; }
            if (t.Source == StringsSource.Normal || Halving(ids) is not { OutOfOrder: > 0 } bad) continue;
            fOrder.Rows.Add(new CheckRow { Problem = $"{name}: {Plural(bad.OutOfOrder, "number")} of {N(ids.Length)} not above the one before, the first {ids[bad.First]:X8} after {ids[bad.First - 1]:X8}; a search by halving misses {Plural(bad.Missed, "text")}" });
        }
        fOrder.What += $". {Plural(read, "strings file")} looked at ({string.Join(", ", tables.Select(t => t.Language).Distinct().OrderBy(l => l))})";
        return fTexts;
    }

    /// <summary>The numbers at the start of a strings file, in the file's order: a count, the size of the texts, then a number and a
    /// place for each.</summary>
    uint[] Numbers(StringsTableSource t)
    {
        ReadOnlySpan<byte> b;
        if (t.ArchivePath == null) b = File.ReadAllBytes(t.SourcePath);
        else
        {
            var archive = _s.Archives.Open(t.ArchivePath);
            string want = t.ArchiveEntryPath!.Replace('/', '\\');
            var file = archive.Files.FirstOrDefault(f => f.Path.Equals(want, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException(archive.Error ?? $"{want} isn't in the archive any more");
            b = file.Bytes();
        }
        long count = b.Length < 8 ? -1 : BinaryPrimitives.ReadUInt32LittleEndian(b);
        if (count < 0 || 8 + count * 8 > b.Length) throw new InvalidDataException($"it ends inside its list of numbers ({N(b.Length)} bytes)");
        var ids = new uint[count];
        for (int i = 0; i < ids.Length; i++) ids[i] = BinaryPrimitives.ReadUInt32LittleEndian(b[(8 + i * 8)..]);
        return ids;
    }

    /// <summary>The texts of one record that have a number and no text in any language.</summary>
    static void TextsWithout(JsonNode? node, string path, Action<string, uint> found)
    {
        switch (node)
        {
            case JsonObject o when SerializerNotes.IsText(o):
                if (TextCensus.HasNoText(o) is { } id) found(path, id);
                break;
            case JsonObject o:
                foreach (var (name, v) in o) if (v is JsonObject or JsonArray) TextsWithout(v, path.Length == 0 ? name : $"{path}.{name}", found);
                break;
            case JsonArray a:
                for (int i = 0; i < a.Count; i++) if (a[i] is JsonObject or JsonArray) TextsWithout(a[i], $"{path}[{i}]", found);
                break;
        }
    }
}
