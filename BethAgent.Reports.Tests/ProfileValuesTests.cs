// profile --subrecords X --values (GAPS S118): the distinct raw values of a subrecord, by where it stands. Held against a
// plugin written here byte by byte (texts and the forms C63 tested: a leading space, lower case, no closing zero; a
// subrecord in a component and the same at the record's level; long values told apart by their last byte; a value sized
// by XXXX; a compressed record), against profile --subrecords' holder census (the same subrecords counted), and against
// C63's census of the component kinds (every BFCB text is exactly a member of Mutagen's ComponentType; over all 370
// plugins 64 of the 66 occur, never BGSOrbitalDataComponent_Component or LightAnimFormComponent).
using System.Text;
using BethAgent.Reports;

namespace BethAgent.Reports.Tests;

static class ProfileValuesTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);
    static string N(long n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The two component kinds C63 found in no plugin of Data.</summary>
    static readonly string[] NeverInData = { "BGSOrbitalDataComponent_Component", "LightAnimFormComponent" };

    public static string Values(Ctx ctx)
    {
        // A short value may be a number as well as a text: both are shown (GAPS S273)
        Check(SubrecordValuesReport.Show(new byte[] { 0xFF, 0xFF, 0x4B, 0 }).Shown == "\"ÿÿK\" (FF FF 4B 00)" && SubrecordValuesReport.Show(new byte[] { 0x4B, 0 }).Shown == "\"K\" (4B 00)" && SubrecordValuesReport.Show("BGSScannable\0"u8).Shown == "\"BGSScannable\"", "a short value shows its bytes too");
        var parts = new List<string> { Made(ctx), Official(ctx) };
        try { new SubrecordValuesReport(ctx.Session).Values(new SubrecordsOptions { Signatures = "*", In = "sfta01.esm" }); throw new TestFailed("--values took *"); }
        catch (ReportException e) { Check(e.Message.Contains("--values counts the values of the subrecords named", StringComparison.Ordinal), e.Line); }
        parts.Add("* refused");
        // GAPS S238: past the 200 the JSON keeps, --detail lists every value, each with its sample, and the text pages
        {
            var obnd = new SubrecordValuesReport(ctx.Session).Values(new SubrecordsOptions { Signatures = "OBND", Type = "STAT", In = "Starfield.esm" });
            var g = obnd.Groups.Single(x => x.Run.Length == 0);
            string all = obnd.ToText(new ReportTextOptions { Detail = true, MaxChars = int.MaxValue });
            int rows = all.Split('\n').Count(l => l.StartsWith("| OBND | the record | ", StringComparison.Ordinal));
            string last = g.Sorted[^1].Shown;
            Check(g.Values.Count > SubrecordValuesAnswer.Kept && rows == g.Values.Count && all.Contains($"| {last} |", StringComparison.Ordinal) && !all.Contains("more value", StringComparison.Ordinal)
                && g.Sorted.All(v => v.Sample != null), $"OBND of Starfield.esm's STAT: {N(g.Values.Count)} distinct values, {N(rows)} rows under --detail");
            var page1 = obnd.ToText(new ReportTextOptions { Detail = true, MaxChars = 20000 }, out int next);
            var page2 = obnd.ToText(new ReportTextOptions { Detail = true, MaxChars = 20000, Cursor = next }, out _);
            Check(next > 0 && page2 != page1, $"--detail in pages: the second page starts at {next}");
            var shortText = obnd.ToText(new ReportTextOptions());
            Check(shortText.Contains("(--detail lists every one, in pages)", StringComparison.Ordinal), "without --detail: " + shortText[^Math.Min(800, shortText.Length)..]);
            parts.Add($"OBND of Starfield.esm's STAT: all {N(g.Values.Count)} values under --detail, in pages");
        }
        if (ctx.CanRunToday)
        {
            string text = ctx.Today("profile__values", "profile", "--subrecords", "BFCB", "--values", "--type", "STAT", "--in", "sfta01.esm")!;
            Check(text.Contains("| BFCB | the record | \"", StringComparison.Ordinal), "the verb's text: " + text[..Math.Min(1500, text.Length)]);
            string alone = ctx.Today("profile__values__alone", "profile", "--values", "--type", "KYWD")!;
            Check(alone.Contains("no --subrecords was given", StringComparison.Ordinal), "--values alone: " + alone);
            parts.Add("the verb's text; --values alone refused");
        }
        return string.Join("; ", parts);
    }

    static (string, byte[]) Z(string sig, string text) => (sig, Encoding.ASCII.GetBytes(text + "\0"));
    static (string, byte[]) B(string sig, params byte[] bytes) => (sig, bytes);

    /// <summary>
    /// One plugin: WEAP 000800 a keyword component (KWDA 01080000 02080000) and BGSScannable; ARMO 000801 (compressed) the
    /// same keyword component, " BGSScannable" and a KWDA of its own (03080000); MISC 000802 "bgsscannable", BGSScannable
    /// without its closing zero, BGSScannable twice, two 100-byte DATA that differ in their last byte and a 70,000-byte DATA
    /// (sized by XXXX).
    /// </summary>
    static string Made(Ctx ctx)
    {
        string data = ctx.Folder("values-data");
        const string plugin = "j106_values.esm";
        var kwda = B("KWDA", 1, 8, 0, 0, 2, 8, 0, 0);
        (string, byte[]) Bfce = ("BFCE", Array.Empty<byte>());
        var d1 = Enumerable.Repeat((byte)1, 100).ToArray(); var d2 = (byte[])d1.Clone(); d2[99] = 2;
        var big = new byte[70000]; big[0] = 9;
        var weap = ProfileOrderTests.Record("WEAP", 0x800, false, new[] { Z("EDID", "j106W"), Z("BFCB", "BGSKeywordForm_Component"), kwda, Bfce, Z("BFCB", "BGSScannable"), Bfce });
        var armo = ProfileOrderTests.Record("ARMO", 0x801, true, new[] { Z("EDID", "j106A"), Z("BFCB", "BGSKeywordForm_Component"), kwda, Bfce, Z("BFCB", " BGSScannable"), Bfce, B("KWDA", 3, 8, 0, 0) });
        var misc = ProfileOrderTests.Record("MISC", 0x802, false, new[] { Z("EDID", "j106M"), Z("BFCB", "bgsscannable"), Bfce, ("BFCB", Encoding.ASCII.GetBytes("BGSScannable")), Bfce,
            Z("BFCB", "BGSScannable"), Bfce, Z("BFCB", "BGSScannable"), Bfce, ("DATA", d1), ("DATA", d2), ("DATA", big) });
        ProfileFormIdsTests.WritePlugin(ctx, data, plugin, ProfileFormIdsTests.Tes4(0x1),
            ProfileOrderTests.Group("WEAP", new() { weap }), ProfileOrderTests.Group("ARMO", new() { armo }), ProfileOrderTests.Group("MISC", new() { misc }));
        using var session = new ReportSession(data, Path.Combine(ctx.Work, "scratch-values"), ctx.Schema, "bethreport-tests");
        var a = new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "bfcb,KWDA,DATA,XNAM", In = plugin });
        ctx.WriteReport("profile-values-made.txt", a.ToText(new ReportTextOptions { Detail = true }));
        string Group(ValueGroup g) => $"{g.Subrecord} [{g.Run}] {g.Uses}/{g.Records}: " + string.Join(" | ", g.Sorted.Select(v => $"{v.Shown} {v.Uses}/{v.Records} {string.Join(",", v.RecordTypes.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}{x.Value}"))} {v.Sample}"));
        var got = a.Groups.Select(Group).ToList();
        var want = new[]
        {
            $"BFCB [] 8/3: \"BGSScannable\" 3/2 MISC1,WEAP1 j106W (000800:{plugin}) | \"BGSKeywordForm_Component\" 2/2 ARMO1,WEAP1 j106W (000800:{plugin}) | \" BGSScannable\" 1/1 ARMO1 j106A (000801:{plugin}) | \"bgsscannable\" 1/1 MISC1 j106M (000802:{plugin}) | 42 47 53 53 63 61 6E 6E 61 62 6C 65 1/1 MISC1 j106M (000802:{plugin})",
            $"KWDA [] 1/1: 03 08 00 00 1/1 ARMO1 j106A (000801:{plugin})",
            $"KWDA [\"BGSKeywordForm_Component\"] 2/2: 01 08 00 00 02 08 00 00 2/2 ARMO1,WEAP1 j106W (000800:{plugin})",
            $"DATA [] 3/1: 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 … (100 bytes) 1/1 MISC1 j106M (000802:{plugin}) | 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 01 … (100 bytes) 1/1 MISC1 j106M (000802:{plugin}) | 09 {string.Join(" ", Enumerable.Repeat("00", 47))} … (70000 bytes) 1/1 MISC1 j106M (000802:{plugin})",
        };
        Check(got.SequenceEqual(want), $"made:\n{string.Join("\n", got)}\nwritten:\n{string.Join("\n", want)}");
        Check(a.Records == 3 && a.Inflated == 1 && a.ToText().Contains("XNAM: no record in", StringComparison.Ordinal), $"made: {a.Records} records, {a.Inflated} inflated; XNAM said");
        // GAPS S236: only some bytes of each subrecord; one that ends before them is counted by its length
        string Vals(SubrecordValuesAnswer x, string sub) => string.Join(" | ", x.Groups.Where(g => g.Subrecord == sub).Select(g => $"[{g.Run}] " + string.Join("; ", g.Sorted.Select(v => $"{v.Shown} {v.Uses}"))));
        var r98 = new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "DATA", In = plugin, Bytes = "98-99" });
        var r99 = new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "DATA,KWDA", In = plugin, Bytes = "99-150" });
        var k4 = new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "KWDA", In = plugin, Bytes = "4" });
        string got98 = Vals(r98, "DATA"), got99 = Vals(r99, "DATA"), gotK = Vals(r99, "KWDA"), got4 = Vals(k4, "KWDA");
        Check(got98 == "[] 00 00 1; 01 01 1; 01 02 1"
            && got99 == "[] (the subrecord is 100 bytes long: it ends before byte 150) 2; " + string.Join(" ", Enumerable.Repeat("00", 48)) + " … (52 bytes) 1"
            && gotK == "[] (the subrecord is 4 bytes long: it ends before byte 150) 1 | [\"BGSKeywordForm_Component\"] (the subrecord is 8 bytes long: it ends before byte 150) 2"
            && got4 == "[] (the subrecord is 4 bytes long: it ends before byte 4) 1 | [\"BGSKeywordForm_Component\"] 02 2"
            && r98.ToText().Contains("The values of bytes 98-99 of DATA in", StringComparison.Ordinal) && k4.ToText().Contains("The values of byte 4 of KWDA", StringComparison.Ordinal),
            $"--bytes: 98-99 {got98}; 99-150 {got99}; KWDA {gotK}; KWDA byte 4 {got4}");
        // GAPS S274: one place of each entry of a packed list; a last entry cut short is counted by the subrecord's length
        SubrecordValuesAnswer Each(string bytes, int? every) => new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "KWDA", In = plugin, Bytes = bytes, Every = every });
        string e1 = Vals(Each("0", 4), "KWDA"), e2 = Vals(Each("4", 4), "KWDA"), e3 = Vals(Each("0-3", 5), "KWDA");
        Check(e1 == "[] 03 1 | [\"BGSKeywordForm_Component\"] 01 2; 02 2"
            && e2 == "[] (the subrecord is 4 bytes long: it ends before byte 4) 1 | [\"BGSKeywordForm_Component\"] 02 2"
            && e3 == "[] 03 08 00 00 1 | [\"BGSKeywordForm_Component\"] (the subrecord is 8 bytes long: it ends before byte 8) 2; 01 08 00 00 2"
            && Each("0", 4).ToText().Contains("The values of byte 0 and every 4 bytes after, to the end, of KWDA", StringComparison.Ordinal), $"--every: {e1}; {e2}; {e3}");
        foreach (var (bytes, every) in new[] { ((string?)null, 4), ("0-3", 2) })
            try { Each(bytes!, every); throw new TestFailed($"--every {every} with --bytes {bytes} taken"); }
            catch (ReportException e) { Check(e.Message.Contains("--every", StringComparison.Ordinal), e.Line); }
        try { new SubrecordValuesReport(session).Values(new SubrecordsOptions { Signatures = "DATA", In = plugin, Bytes = "9-3" }); throw new TestFailed("--bytes 9-3 taken"); }
        catch (ReportException e) { Check(e.Message.Contains("--bytes takes the first and last byte", StringComparison.Ordinal), e.Line); }
        return "made plugin: BFCB's 5 texts and forms (a leading space, lower case, no closing zero), KWDA in a component and in the record, 3 long DATA told apart, a compressed record; --bytes (a range, one byte, subrecords that end before it, a wrong range)";
    }

    /// <summary>BFCB over the official plugins: every text exactly a ComponentType member (C63), the kinds a subset of
    /// C63's 64, and per record type as many BFCB as profile --subrecords BFCB counts.</summary>
    static string Official(Ctx ctx)
    {
        var (kinds, uses, records) = Census(ctx, "@official");
        return $"@official: {N(uses)} BFCB in {N(records)} records, {kinds} component kinds, each a ComponentType member, none of C63's two never seen";
    }

    static (int Kinds, long Uses, long Records) Census(Ctx ctx, string set)
    {
        var a = new SubrecordValuesReport(ctx.Session).Values(new SubrecordsOptions { Signatures = "BFCB", In = set });
        ctx.WriteReport($"profile-values-bfcb-{set.TrimStart('@')}.txt", a.ToText(new ReportTextOptions { Detail = true }));
        var members = ctx.Schema.Model.Enums[ctx.Schema.Model.Objects[BethAgent.SchemaGen.Selectors.Component].SelectorEnum!].Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        Check(members.Count == 66 && NeverInData.All(members.Contains), $"the schema's ComponentType has {members.Count} members (C63: 66)");
        var top = a.Groups.Where(g => g.Run.Length == 0).ToList();
        Check(top.Count == 1 && a.Groups.Count == 1, $"{set}: BFCB stands in {string.Join(", ", a.Groups.Select(g => g.RunText))} (only in the record expected: components aren't nested)");
        var g = top[0];
        var names = g.Sorted.Select(v => v.Shown).ToList();
        Check(g.Sorted.All(v => v.IsText && v.Shown.Length > 2 && members.Contains(v.Shown[1..^1])), $"{set}: a BFCB that isn't exactly a member: {string.Join(", ", g.Sorted.Where(v => !v.IsText || !members.Contains(v.Shown.Trim('"'))).Select(v => v.Shown))}");
        Check(!names.Any(n => NeverInData.Contains(n.Trim('"'))), $"{set}: one of C63's never-seen kinds is here");
        // The same subrecords as the holder census counts
        var holders = new SubrecordsReport(ctx.Session).Census(new SubrecordsOptions { Signatures = "BFCB", In = set });
        foreach (var h in holders.Holders)
            Check(g.RecordTypes.GetValueOrDefault(h.RecordSig) == h.Records, $"{set} {h.RecordSig}: --values has {g.RecordTypes.GetValueOrDefault(h.RecordSig)} records with a BFCB, the holder census {h.Records}");
        Check(holders.Holders.Sum(h => h.Times) == g.Uses && holders.Holders.Sum(h => h.Records) == g.Records && holders.Holders.Count == g.RecordTypes.Count, $"{set}: --values {g.Uses} BFCB in {g.Records} records, the holder census {holders.Holders.Sum(h => h.Times)} in {holders.Holders.Sum(h => h.Records)}");
        return (g.Values.Count, g.Uses, g.Records);
    }

    /// <summary>Over Data: C63's census of all 370 plugins: 64 of the 66 kinds, each exactly its name.</summary>
    public static string Data(Ctx ctx)
    {
        var (kinds, uses, records) = Census(ctx, "@all");
        Check(kinds == 64, $"@all: {kinds} component kinds (C63: 64 of 66)");
        return $"@all: {N(uses)} BFCB in {N(records)} records (C63: 549,798), 64 kinds, each exactly a ComponentType member; never {string.Join(" or ", NeverInData)}";
    }
}
