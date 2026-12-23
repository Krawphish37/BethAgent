// heavy-packed (GAPS S66): a big list whose entries sit side by side inside one subrecord is read a page at a time.
//  - Real records, made heavy by a test limit: for each list of Starfield.esm's biggest locations that is stored so, the
//    json, card and verify views in parts are the whole record's (HeavyPart.Views), an entry far down is Mutagen's, and
//    its evidence is that entry's bytes in the record's own subrecord.
//  - A made location whose one subrecord is over 16 MB, with the real limit: no record in Data has one, and Mutagen
//    writes none, so the bytes are grown here. A page near its
//    end gives the entries written there, and a page of over 65,535 bytes is given its long form (XXXX).
using System.Globalization;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Noggog;
using BethAgent.Index;

namespace BethAgent.Records.Tests;

static class HeavyPacked
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);
    static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    public static string Run(Ctx ctx) => $"{Real(ctx)}. {Made(ctx)}.";

    static string Real(Ctx ctx)
    {
        var e = ctx.Engine;
        e.Sessions.Use("Starfield.esm");
        var sf = ctx.DataIndex.Plugin("Starfield.esm")!;
        var seg = sf.Segment!;
        var saved = (e.HeavyRecordBytes, e.HeavyPartFieldBytes);
        var best = new Dictionary<string, (RecordRef Ref, int Items)>(StringComparer.Ordinal);
        try
        {
            e.HeavyPartFieldBytes = 512;
            foreach (int i in Enumerable.Range(0, seg.Count).Where(i => seg.SignatureOf(seg[i]) == "LCTN").OrderByDescending(i => seg[i].Size).Take(60))
            {
                var r = new RecordRef(sf.Id, i);
                foreach (var f in e.Layout(r).Fields.Where(f => f.Packed != null && f.Items is >= 40 and <= 1500))
                    if (!best.TryGetValue(f.Name, out var had) || had.Items < f.Items) best[f.Name] = (r, f.Items);
            }
        }
        finally { (e.HeavyRecordBytes, e.HeavyPartFieldBytes) = saved; }
        Check(best.Count > 0, "none of Starfield.esm's 60 biggest locations has a big list packed in one subrecord");
        var said = new List<string>();
        foreach (var (field, (r, items)) in best.OrderByDescending(b => b.Value.Items).Take(3))
        {
            var want = (System.Text.Json.Nodes.JsonArray)e.Json(e.Load(r))[field]!;
            string whole = e.Card(e.Load(r), withDefaults: true).ToText(int.MaxValue, 64);
            long data = e.DataBytes(r);
            try
            {
                e.HeavyRecordBytes = data - 1; e.HeavyPartFieldBytes = 512;
                var layout = e.Layout(r);
                var f = layout.Field(field)!;
                Check(f.Items == want.Count, $"{field} of {layout.Info.Label}: {f.Items} entries by the bytes, {want.Count} by Mutagen");
                int k = f.Items - 3;
                var part = e.ReadPart(layout, new Dictionary<string, IReadOnlyCollection<int>?> { [field] = new[] { k, k + 2 } });
                var got = (System.Text.Json.Nodes.JsonArray)e.Json(part.Record)[field]!;
                Check(got.Count == 2 && System.Text.Json.Nodes.JsonNode.DeepEquals(got[0], want[k]) && System.Text.Json.Nodes.JsonNode.DeepEquals(got[1], want[k + 2]),
                    $"{field}[{k}] and [{k + 2}] read in part: {got.ToJsonString()}; Mutagen whole: {want[k]?.ToJsonString()}, {want[k + 2]?.ToJsonString()}");
                // The evidence of the entry: the bytes at its place in the record's own subrecord
                var card = e.PartCard(part);
                string name = want[k] is System.Text.Json.Nodes.JsonObject o ? $"{field}[{k}].{o.First().Key}" : $"{field}[{k}]";
                var ev = e.PartEvidence(part, card, name);
                var sub = layout.Raw.Subrecords[f.Packed!.Value.Subrecord];
                string entry = RawRecord.Hex(layout.Raw.Content(sub).Slice(k * f.Packed.Value.ItemBytes, f.Packed.Value.ItemBytes)).Replace(" ", "");
                Check(ev.Slices.Count == 1 && ev.Slices[0].SubrecordLength == sub.Length && ev.Offset / f.Packed.Value.ItemBytes == k && ev.Slices[0].FieldBytes is { Length: > 0 } fb && entry.Contains(fb.Replace(" ", ""), StringComparison.Ordinal),
                    $"evidence for {name}: at offset {ev.Offset}, {ev.Slices.Count} slice(s), a subrecord of {ev.Slices.FirstOrDefault()?.SubrecordLength} bytes (the record's: {sub.Length}), bytes {ev.Slices.FirstOrDefault()?.FieldBytes}; the entry's are {entry}");
            }
            finally { (e.HeavyRecordBytes, e.HeavyPartFieldBytes) = saved; }
            said.Add(HeavyPart.Views(ctx, r, field));
        }
        return string.Join(" ", said);
    }

    /// <summary>Makes the plugin's one ACID subrecord hold <paramref name="entries"/> links (0x1000 and up) in its long form,
    /// and corrects the sizes of the record and the group around it. Mutagen writes no list that long itself.</summary>
    static void Grow(string path, int entries)
    {
        byte[] file = File.ReadAllBytes(path);
        int At(string sig) { int i = file.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(sig)); Check(i >= 0 && file.AsSpan(i + 4).IndexOf(System.Text.Encoding.ASCII.GetBytes(sig)) is var again && (sig != "ACID" || again < 0), $"{sig} isn't once in the made plugin"); return i; }
        int acid = At("ACID"), group = At("GRUP");
        int record = group + 24;
        Check(System.Text.Encoding.ASCII.GetString(file, record, 4) == "LCTN", "the made plugin's first group doesn't start with the location");
        int length = BitConverter.ToUInt16(file, acid + 4);
        Check(length == 8, $"the ACID Mutagen wrote holds {length} bytes, not two links");
        uint own = BitConverter.ToUInt32(file, acid + 6) & 0xFF000000;   // the plugin's own index, as Mutagen wrote it
        var grown = new byte[10 + 6 + 4 * entries];
        "XXXX"u8.CopyTo(grown);
        BitConverter.TryWriteBytes(grown.AsSpan(4), (ushort)4);
        BitConverter.TryWriteBytes(grown.AsSpan(6), 4 * entries);
        "ACID"u8.CopyTo(grown.AsSpan(10));
        for (int i = 0; i < entries; i++) BitConverter.TryWriteBytes(grown.AsSpan(16 + 4 * i), own | (uint)(0x1000 + i));
        int more = grown.Length - (6 + length);
        BitConverter.TryWriteBytes(file.AsSpan(record + 4), BitConverter.ToUInt32(file, record + 4) + (uint)more);
        BitConverter.TryWriteBytes(file.AsSpan(group + 4), BitConverter.ToUInt32(file, group + 4) + (uint)more);
        using var to = File.Create(path);
        to.Write(file, 0, acid); to.Write(grown); to.Write(file, acid + 6 + length, file.Length - acid - 6 - length);
    }

    static string Made(Ctx ctx)
    {
        const int entries = 4_500_000; // 18 MB of links
        var made = new StarfieldMod(ModKey.FromFileName("beth_s66_packed.esm"), StarfieldRelease.Starfield);
        var loc = made.Locations.AddNew("beth_s66_Location");
        var list = new ExtendedList<IFormLinkGetter<IPlacedGetter>>(
            Enumerable.Range(0, 2).Select(i => (IFormLinkGetter<IPlacedGetter>)new FormLink<IPlacedGetter>(new FormKey(made.ModKey, (uint)(0x1000 + i)))));
        loc.AddedInitiallyDisabledReferences = list;
        string path = Path.Combine(ctx.Folder("s66"), made.ModKey.FileName);
        made.WriteToBinary(path, new BinaryWriteParameters
        {
            ModKey = ModKeyOption.CorrectToPath,
            MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(new[] { new KeyedMasterStyle(made.ModKey, Mutagen.Bethesda.Plugins.MasterStyle.Full) }),
        });
        Grow(path, entries);
        using var index = new HeaderIndex(PluginSource.FromFiles(new[] { path }), ctx.Options());
        index.Refresh();
        using var e = new RecordEngine(index, ctx.Schema, Path.Combine(ctx.Work, "verify-s66"), ctx.Data);
        e.Sessions.Use(made.ModKey.FileName);
        var r = e.Find(made.ModKey.FileName, loc.FormKey.ID.ToString("X6", CultureInfo.InvariantCulture));
        Check(e.IsHeavy(r), $"the made location isn't heavy ({N(e.DataBytes(r))} bytes)");
        var layout = e.Layout(r);
        var f = layout.Field("AddedInitiallyDisabledReferences");
        Check(f is { Big: true, Paged: true, Packed: not null } && f.Items == entries, $"the made list: big {f?.Big}, paged {f?.Paged} ({f?.NotPaged}), {f?.Items} entries");
        // 20,000 entries near the end: 80,000 bytes, past a subrecord's 16-bit size
        int from = entries - 30_000, count = 20_000;
        var part = e.ReadPart(layout, new Dictionary<string, IReadOnlyCollection<int>?> { [f!.Name] = Enumerable.Range(from, count).ToArray() });
        var got = ((ILocationGetter)part.Record.Record).AddedInitiallyDisabledReferences!;
        Check(got.Count == count && Enumerable.Range(0, count).All(i => got[i].FormKey.ID == 0x1000 + from + i), $"the page from [{from}]: {got.Count} entries, the first {got.FirstOrDefault()?.FormKey}");
        // The views: a page of the text, and the first call of verify
        var text = e.HeavyText(layout, "json");
        var page = e.HeavyTextPage(text, text.Parts / 2, 0, 4_000);
        Check(page.Lines.Count > 3 && page.Items.Count == 1 && page.ReadBytes < 8 << 20, $"a json page from the middle: {page.Lines.Count} lines, {N(page.ReadBytes)} bytes read");
        var v = e.VerifyParts(layout, 0);
        Check(v.AllEqual && v.Parts.Count > 0, $"verify's first parts: {string.Join("; ", v.Parts.Where(p => !p.Result.Equal).Select(p => p.What + " " + p.Result.ToText()))}");
        return $"A made location with {N(entries)} links in one {layout.Raw.Subrecords[f.Packed!.Value.Subrecord].Signature} of {N(layout.Raw.Subrecords[f.Packed.Value.Subrecord].Length)} bytes: "
            + $"[{N(from)}] to [{N(from + count - 1)}] read in part are the links written there, a json page from the middle read {N(page.ReadBytes)} bytes, verify's first {v.Parts.Count} part(s) equal";
    }
}
