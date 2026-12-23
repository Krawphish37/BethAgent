// review-faults (S260-S263): what a review of 1.1 found in the reports, each held on made plugins.
//  - profile --subrecords on a plugin whose last record holds nothing (a mod of Fallout 4 ends in a 0-byte IDLE): read.
//  - One name in two encodings, code page 1252 in the master and UTF-8 in its override: the same value, and the answer says
//    that it is written another way and how.
//  - profile's --bytes shows bytes, not a text cut out of one; --lengths' JSON lists the most used lengths of a kind that
//    comes in many, and says how many it left out; what a file outside Data leaves out isn't counted.
using System.Text.Json.Nodes;
using BethAgent.Compare;
using BethAgent.Records;
using BethAgent.Reports;

namespace BethAgent.Reports.Tests;

static class ReviewTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);

    static (string, byte[]) Z(string sig, string text) => (sig, System.Text.Encoding.Latin1.GetBytes(text + "\0"));

    public static string Faults(Ctx ctx)
    {
        string data = ctx.Folder("review-data");
        const string master = "rev_master.esm", over = "rev_over.esm";
        // "Café" with E9 in the master, C3 A9 in the override
        var first = ProfileOrderTests.Record("MISC", 0x000800, false, new[] { Z("EDID", "revMisc"), ("FULL", new byte[] { 0x43, 0x61, 0x66, 0xE9, 0 }), ("DATA", new byte[8]) });
        // 20 records of 20 lengths, the first length twice; the plugin ends in a record that holds nothing
        var many = Enumerable.Range(0, 21).Select(i => ProfileOrderTests.Record("KYWD", 0x000900u + (uint)i, false, new[] { Z("EDID", "k" + new string('x', i % 20)) })).ToList();
        many.Add(ProfileOrderTests.Record("KYWD", 0x000990, false, Array.Empty<(string, byte[])>()));
        ProfileFormIdsTests.WritePlugin(ctx, data, master, ProfileFormIdsTests.Tes4(0x1), ProfileOrderTests.Group("MISC", new() { first }), ProfileOrderTests.Group("KYWD", many));
        var second = ProfileOrderTests.Record("MISC", 0x000800, false, new[] { Z("EDID", "revMisc"), ("FULL", new byte[] { 0x43, 0x61, 0x66, 0xC3, 0xA9, 0 }), ("DATA", new byte[8]) });
        ProfileFormIdsTests.WritePlugin(ctx, data, over, ProfileFormIdsTests.Tes4(0x1, master), ProfileOrderTests.Group("MISC", new() { second }));
        using var session = new ReportSession(data, Path.Combine(ctx.Work, "scratch-review"), ctx.Schema, "bethreport-tests");

        var census = new SubrecordsReport(session).Census(new SubrecordsOptions { Signatures = "EDID", In = master });
        Check(census.Holders.Single(h => h.RecordSig == "KYWD") is { Records: 21, Of: 22 } && census.Unreadable == 0, $"EDID in {master}: {string.Join("; ", census.Holders.Select(h => $"{h.RecordSig} {h.Records} of {h.Of}"))}");

        var lengths = new SubrecordLengthsReport(session).Lengths(new SubrecordsOptions { Signatures = "EDID", Type = "KYWD", In = master }).ToJson();
        var listed = lengths["byLength"]!["KYWD EDID"]!.AsArray();
        Check(listed.Count == 12 && lengths["lengthsNotListed"]!["KYWD EDID"]!.ToJsonString() == "8" && listed.Any(x => x![1]!.ToJsonString() == "2"), $"20 lengths in JSON: {listed.ToJsonString()}; not listed {lengths["lengthsNotListed"]?.ToJsonString()}");

        var bytes = new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "FULL", In = master, Bytes = "4" }).ToText(new ReportTextOptions());
        Check(bytes.Contains("00", StringComparison.Ordinal) && !bytes.Contains("\"\"", StringComparison.Ordinal), $"byte 4 of FULL: {bytes[..Math.Min(500, bytes.Length)]}");

        // The two encodings: identical in value, said to be written another way
        var check = new CheckReport(session).Check(over);
        var itm = check.Finding("itm").Rows.Single();
        Check(itm.Problem.Contains("the same value, written another way: FULL (UTF-8 vs code page 1252)", StringComparison.Ordinal), $"the ITM row: {itm.Problem}");
        // A plugin outside Data: nothing about other plugins, its own masters least of all
        string outside = Path.Combine(ctx.Folder("review-outside"), "rev_outside.esm");
        File.Copy(Path.Combine(data, over), outside, true);
        var alone = new SubrecordsReport(session).Census(new SubrecordsOptions { Signatures = "KWDA", In = outside });
        string text = alone.ToText(new ReportTextOptions());
        Check(!alone.Notes.Any(n => n.Contains("Not looked at", StringComparison.Ordinal)) && !text.Contains("not looked at", StringComparison.Ordinal), $"a file outside Data: {text[..Math.Min(400, text.Length)]} | {string.Join(" | ", alone.Notes)}");
        return $"an empty last record read ({census.Holders.Single(h => h.RecordSig == "KYWD").Of} KYWD); 12 of 20 lengths in JSON with 8 said left out; byte 4 of a text shown as 00; {itm.Problem}; a file outside Data says nothing of others";
    }
}
