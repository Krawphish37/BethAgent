// GAPS S276: profile --groups says what a group's records are, in file order, and which cells, topics and quests in it have
// no group of their own. One made plugin: three quests, the second with no group and the third with an empty one; a cell with
// a temporary group whose records change type five times, and a cell with none.
using System.Buffers.Binary;
using System.Text;
using BethAgent.Reports;

namespace BethAgent.Reports.Tests;

static class ProfileGroupsMadeTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);

    /// <summary>A group inside another: its type, and what it is labeled with (a record's FormID, a block number).</summary>
    static byte[] Inner(int type, uint label, params byte[][] parts)
    {
        var g = ProfileOrderTests.Group("    ", parts.ToList());
        BinaryPrimitives.WriteUInt32LittleEndian(g.AsSpan(8), label);
        BinaryPrimitives.WriteInt32LittleEndian(g.AsSpan(12), type);
        return g;
    }

    public static string Made(Ctx ctx)
    {
        string data = ctx.Folder("groups-made");
        const string plugin = "s276_groups.esm";
        byte[] Rec(string sig, uint id, string? edid = null) => ProfileOrderTests.Record(sig, id, false, edid == null ? Array.Empty<(string, byte[])>() : new[] { ("EDID", Encoding.ASCII.GetBytes(edid + "\0")) });
        var quests = ProfileOrderTests.Group("QUST", new()
        {
            Rec("QUST", 0x800, "s276Full"), Inner(10, 0x800, Rec("DIAL", 0x801, "s276Topic"), Inner(7, 0x801, Rec("INFO", 0x802)), Rec("DIAL", 0x803, "s276Alone")),
            Rec("QUST", 0x804, "s276None"),
            Rec("QUST", 0x805, "s276Empty"), Inner(10, 0x805),
        });
        var cells = ProfileOrderTests.Group("CELL", new()
        {
            Inner(2, 0, Inner(3, 0,
                Rec("CELL", 0x810, "s276Cell"), Inner(6, 0x810, Inner(9, 0x810, Rec("NAVM", 0x811), Rec("NAVM", 0x812), Rec("REFR", 0x813), Rec("REFR", 0x814), Rec("REFR", 0x815), Rec("NAVM", 0x816), Rec("ACHR", 0x817), Rec("REFR", 0x818))),
                Rec("CELL", 0x819, "s276Bare"))),
        });
        ProfileFormIdsTests.WritePlugin(ctx, data, plugin, ProfileFormIdsTests.Tes4(0x1), cells, quests);
        using var session = new ReportSession(data, Path.Combine(ctx.Work, "scratch-groups"), ctx.Schema, "bethreport-tests");
        var a = new GroupsReport(session).Groups(new GroupsOptions { In = plugin });
        string text = a.ToText(new ReportTextOptions { Detail = true });
        ctx.WriteReport("profile-groups-made.txt", text);
        string Show(GroupRow r) => $"{r.GroupType} {string.Join(" ", r.Inside.Select(x => $"{x.Sig}{x.N}"))} | {string.Join(" ", r.CanHave.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}{c.Value}"))} | {string.Join(" ", r.AloneNames)}";
        var got = a.Rows.Select(Show).ToList();
        var want = new[]
        {
            "0  |  | ", "2  |  | ", $"3 CELL2 | CELL2 | s276Bare (000819:{plugin}) CELL", "6  |  | ", "9 NAVM2 REFR3 NAVM1 ACHR1 REFR1 |  | ",
            $"0 QUST3 | QUST3 | s276None (000804:{plugin}) QUST", $"10 DIAL2 | DIAL2 | s276Alone (000803:{plugin}) DIAL", "7 INFO1 |  | ", "10  |  | ",
        };
        Check(got.SequenceEqual(want), $"groups:\n{string.Join("\n", got)}\nwritten:\n{string.Join("\n", want)}");
        Check(text.Contains("| NAVM ×2, REFR ×3, NAVM, ACHR, REFR |", StringComparison.Ordinal) && text.Contains($"| 1 of 3 QUST: s276None (000804:{plugin}) QUST |", StringComparison.Ordinal), "the text:\n" + text);
        return "made plugin: a cell's temporary group as NAVM ×2, REFR ×3, NAVM, ACHR, REFR; the quest, the topic and the cell with no group of their own named, a quest with an empty group not";
    }
}
