// check, a master's tables of cell places (GAPS S295). A worldspace can hold OFST: for each place of its grid, from NAM0 to NAM9, row
// by row from the lowest X and Y, how far behind the worldspace's record that cell's record starts in this very file; 0 is a place
// without a cell. The games find an outdoor cell of a master by it without a second look (read in the code of New Vegas, Fallout 4
// and Starfield), so a table that a program copied while the cells moved sends the game to the wrong place. Only plugins the game
// reads as masters are judged; a worldspace without the table is searched through its groups, and that is right.
using System.Buffers.Binary;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

using static ReportAnswer;

public sealed partial class CheckReport
{
    /// <summary>What a cell measures in NAM0 and NAM9.</summary>
    static float UnitsPerCell => PluginHeader.SeparatedMasters ? 100f : 4096f;
    const uint PersistentCell = 0x400, PartialForm = 0x4000;

    internal static bool ReadAsMaster(IndexedPlugin p) => (p.Header!.Flags & PluginHeader.MasterFlag) != 0
        // (from Skyrim on the file's name makes a master too)
        || PluginHeader.LocalizedFlag != 0 && (p.Name.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || p.Name.EndsWith(".esl", StringComparison.OrdinalIgnoreCase));

    /// <summary>One worldspace's table held against the cells the file has.</summary>
    void CellPlaces(BethAgent.Compare.PluginSide side, CheckAnswer answer, Func<int, string, string?, string?, CheckRow> row)
    {
        var p = side.Plugin; var seg = p.Segment!;
        if (!ReadAsMaster(p) || !seg.Signatures.Any(s => s.Signature == "WRLD")) return;
        var find = Add(answer, "cell-places", "Its tables of cell places are right", CheckLevel.Error,
            "a worldspace's OFST says where each of its outdoor cells stands in this file, and the game finds a master's cells by it");
        find.Note = "The cells of such a worldspace moved in the file after the table was made. Save the plugin with a tool that makes the table anew or leaves it out: without one the game searches the groups, which works.";
        // The outdoor cells of each worldspace, by where they start (a worldspace's persistent cell is never in its table)
        var worlds = new Dictionary<ulong, int>();
        foreach (int i in seg.EntriesOf("WRLD")) worlds[seg[i].Key] = i;   // (of two with one FormKey the later one)
        var cells = new Dictionary<int, List<(long Offset, int Entry)>>();
        foreach (int i in seg.EntriesOf("CELL"))
        {
            var e = seg[i];
            if ((e.Flags & PersistentCell) == 0 && seg.TryGetParent(e, out int owner, out uint id) && worlds.TryGetValue((ulong)owner << 24 | id, out int w))
                (cells.TryGetValue(w, out var l) ? l : cells[w] = new()).Add((e.Offset, i));
        }
        int tables = 0; long places = 0;
        using var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        foreach (int w in worlds.Values.OrderBy(i => seg[i].Offset))
        {
            var world = seg[w];
            if (PartialForms.CanBe(_s.Schema, "WRLD") && (world.Flags & PartialForm) != 0) continue;   // (the game doesn't load a partial worldspace's table)
            RawRecord raw;
            try { raw = RawRecord.Read(file, world.Offset); } catch (RecordException) { continue; }
            if (raw.Subrecords.FirstOrDefault(s => s.Signature == "OFST") is not { Length: > 0 } ofst) continue;
            tables++;
            // (a Starfield worldspace can hold a NAM9 of 4 bytes before the corner's: 001065:sfta04.esm)
            (long X, long Y)? Corner(string name) => raw.Subrecords.FirstOrDefault(s => s.Signature == name && s.Length >= 8) is { Length: >= 8 } s
                ? (Bound(BinaryPrimitives.ReadSingleLittleEndian(raw.Content(s))), Bound(BinaryPrimitives.ReadSingleLittleEndian(raw.Content(s)[4..]))) : null;
            var mine = cells.GetValueOrDefault(w) ?? new();
            if (Corner("NAM0") is not { } from || Corner("NAM9") is not { } to || (to.X - from.X + 1) * (to.Y - from.Y + 1) * 4 != ofst.Length)
            {
                if (mine.Count > 0) find.Rows.Add(row(w, $"its table has {N(ofst.Length / 4)} places, which isn't what its corners (NAM0, NAM9) give", "OFST", null));
                continue;
            }
            long columns = to.X - from.X + 1;
            var at = new Dictionary<long, int>();
            foreach (var (offset, entry) in mine) at[offset] = entry;
            int wrong = 0, set = 0, absent = 0; string first = "";
            var table = raw.Content(ofst);
            var named = new HashSet<int>();
            for (int i = 0; i < table.Length / 4; i++)
            {
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(table[(i * 4)..]);
                if (value == 0) continue;
                set++;
                long x = from.X + i % columns, y = from.Y + i / columns;
                if (at.TryGetValue(world.Offset + value, out int cell) && Grid(cell) == ((int)x, (int)y)) { named.Add(cell); continue; }
                wrong++;
                if (first.Length == 0) first = $"the first at {x}, {y}, where 0x{world.Offset + value:X} is {(at.ContainsKey(world.Offset + value) ? "another cell" : "no cell of this worldspace")}";
            }
            places += set;
            foreach (var (_, entry) in mine) if (!named.Contains(entry)) { absent++; if (first.Length == 0) first = $"the first {side.Index.Describe(new RecordRef(p.Id, entry)).Label}"; }
            if (wrong + absent > 0)
                find.Rows.Add(row(w, $"{(wrong > 0 ? $"{N(wrong)} of the {N(set)} places its table gives {(wrong == 1 ? "isn't that cell's" : "aren't those cells'")}" : "")}{(wrong > 0 && absent > 0 ? ", and " : "")}{(absent > 0 ? $"{N(absent)} of its {Plural(mine.Count, "outdoor cell")} {(absent == 1 ? "isn't" : "aren't")} in the table at {(absent == 1 ? "its" : "their")} place" : "")}: {first}", "OFST", null));
        }
        find.What += tables == 0 ? ". None of its worldspaces has the table" : $". {Plural(tables, "table")} looked at, {Plural(places, "place")} set";

        // A cell's place in the grid; without one it counts as 0, 0 (30 cells of Oblivion.esm)
        (int X, int Y) Grid(int entry)
        {
            var raw = RawRecord.Read(file, seg[entry].Offset);
            return raw.Subrecords.FirstOrDefault(s => s.Signature == "XCLC") is { Length: >= 8 } s
                ? (BinaryPrimitives.ReadInt32LittleEndian(raw.Content(s)), BinaryPrimitives.ReadInt32LittleEndian(raw.Content(s)[4..])) : (0, 0);
        }
        // A corner that was never set is the largest or the smallest number, and counts as 0
        static long Bound(float units) => !float.IsFinite(units) || Math.Abs(units) == float.MaxValue ? 0 : (long)Math.Round(units / UnitsPerCell);
    }
}
