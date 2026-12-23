// profile --subrecords NVMI --fits (GAPS S241): each subrecord against its hand-read layout. Held against a plugin written
// here from a real NVMI of Starfield.esm's NAVI (at its own form version): the NVMI as it is (fits), cut short (ends
// early), with 4 zero bytes after it and with 3 other bytes after it (bytes left); then the census over the official
// plugins, which must add up: every NVMI checked fits, ends early, has bytes left or doesn't follow.
using System.Buffers.Binary;
using BethAgent.Index;
using BethAgent.Reports;

namespace BethAgent.Reports.Tests;

static class ProfileFitsTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);
    static string N(long n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static string Fits(Ctx ctx)
    {
        // A real NVMI, and its record's form version
        var sf = ctx.Session.Index.Plugin("Starfield.esm")!;
        var seg = sf.Segment!;
        var types = seg.Signatures.Select(s => s.Signature == "NAVI").ToArray();
        byte[]? nvmi = null; ushort form = 0;
        foreach (var x in RecordPipeline.Read<(byte[] Nvmi, ushort Form)>(new List<ReadSet> { new() { Plugin = sf, Signatures = types } }, (in PipelineRecord rec, List<(byte[], ushort)> output) =>
        {
            if (rec.Problem != PipelineProblem.None) return;
            var body = rec.Data; int p = 0;
            while (p + 6 <= body.Length)
            {
                uint sig = BinaryPrimitives.ReadUInt32LittleEndian(body[p..]); int n = BinaryPrimitives.ReadUInt16LittleEndian(body[(p + 4)..]); p += 6;
                if (sig == 0x494D564E /* NVMI */ && n > 40) { output.Add((body.Slice(p, n).ToArray(), BinaryPrimitives.ReadUInt16LittleEndian(rec.Head[20..]))); return; }
                p += n;
            }
        }))
        { (nvmi, form) = x; break; }
        Check(nvmi != null, "Starfield.esm's NAVI holds an NVMI longer than 40 bytes");

        string data = ctx.Folder("fits-data");
        const string plugin = "j111_fits.esm";
        byte[] Navi(uint id, byte[] content)
        {
            var r = ProfileOrderTests.Record("NAVI", id, false, new[] { ("NVMI", content) });
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(20), form);
            return r;
        }
        var records = new List<byte[]>
        {
            Navi(0x800, nvmi!),
            Navi(0x801, nvmi![..12]),
            Navi(0x802, nvmi!.Concat(new byte[4]).ToArray()),
            Navi(0x803, nvmi!.Concat(new byte[] { 1, 2, 3 }).ToArray()),
        };
        ProfileFormIdsTests.WritePlugin(ctx, data, plugin, ProfileFormIdsTests.Tes4(0x1), ProfileOrderTests.Group("NAVI", records));
        using var session = new ReportSession(data, Path.Combine(ctx.Work, "scratch-fits"), ctx.Schema, "bethreport-tests");
        var a = new SubrecordFitsReport(session).Fits(new SubrecordsOptions { Signatures = "NVMI,EDID", In = plugin });
        string text = a.ToText(new ReportTextOptions { Detail = true });
        ctx.WriteReport("profile-fits-made.txt", text);
        var f = a.Fits.SingleOrDefault(x => x.RecordSig == "NAVI" && x.Subrecord == "NVMI");
        string Got(SubrecordFit x) => $"{x.Checked} checked: {x.Fit} fit, {x.Early} early, {string.Join(",", x.Left.Select(l => $"{l.Key}:{l.Value.All}/{l.Value.Zero}"))} left, {x.Other} other";
        // NVMI closes with Unknown, Bytes to the end: the bytes after a real NVMI are Unknown's, so all three fit, and
        // Unknown's lengths tell them apart
        int r0 = f == null ? -1 : f.Rest.Keys.DefaultIfEmpty(-1).Min();
        Check(f != null && f.Checked == 4 && f.Fit == 3 && f.Early == 1 && f.LeftAll == 0 && f.Other == 0 && f.RestField == "Unknown"
            && f.Rest.Count == 3 && f.Rest[r0 + 4].All == 1 && f.Rest[r0 + 3] == (1, 0)
            && text.Contains($"000801:{plugin}) (stopped at byte", StringComparison.Ordinal) && text.Contains("the layout closes with Unknown", StringComparison.Ordinal)
            && a.Missing.SequenceEqual(new[] { "EDID" }), $"made: {(f == null ? "no NVMI row" : Got(f) + "; Unknown " + string.Join(",", f.Rest.Select(x => $"{x.Key}:{x.Value.All}/{x.Value.Zero}")))}; missing {string.Join(",", a.Missing)}\n{text}");

        // The official plugins: every NVMI accounted for
        var o = new SubrecordFitsReport(ctx.Session).Fits(new SubrecordsOptions { Signatures = "NVMI", In = "@official", Type = "NAVI" });
        ctx.WriteReport("profile-fits-official.txt", o.ToText(new ReportTextOptions { Detail = true }));
        var of = o.Fits.Single();
        Check(of.Checked > 50_000 && of.Fit + of.Early + of.LeftAll + of.Other == of.Checked, $"@official: {Got(of)}");
        return $"made NAVI: an NVMI of Starfield.esm fits, cut short ends early, 4 zero and 3 other bytes after it go to Unknown; @official: {N(of.Checked)} NVMI in {N(of.Records)} records: {N(of.Fit)} fit, {N(of.Early)} end early, {N(of.LeftAll)} with bytes left, {N(of.Other)} don't follow; Unknown took " + string.Join("; ", of.Rest.Select(x => $"{x.Key} bytes in {N(x.Value.All)} ({N(x.Value.Zero)} all zero)"));
    }
}
