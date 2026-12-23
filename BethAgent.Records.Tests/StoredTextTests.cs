// stored-text-encodings (B12): a stored text is read as UTF-8 when all of its bytes are that, else with code page 1252, by
// every route; verify reads it with the code page alone, so its bytes come back. Bytes made here, then a made plugin that
// holds one text both ways (no Starfield plugin in Data stores UTF-8; Fallout 4's SS2_XPAC_Chapter3.esm does).
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using Mutagen.Bethesda.Strings;
using BethAgent.Index;

namespace BethAgent.Records.Tests;

static class StoredTextTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);

    public static string Run(Ctx ctx)
    {
        var e = TextEncodings.NonTranslated;
        // The code page maps every byte to a character of its own and back: verify rests on it
        var every = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        using (TextEncodings.AsStored())
        {
            string all = e.GetString(every);
            var back = new byte[e.GetByteCount(all)];
            e.GetBytes(all, back);
            Check(all.Distinct().Count() == 256 && back.AsSpan().SequenceEqual(every), "code page 1252 doesn't give back all 256 bytes");
        }
        foreach (var (bytes, want) in new (byte[], string)[]
        {
            ("plain"u8.ToArray(), "plain"),
            (new byte[] { 0x49, 0xE2, 0x80, 0x99, 0x6D }, "I’m"),            // UTF-8 (SS2_XPAC_Chapter3.esm)
            (new byte[] { 0x49, 0x92, 0x6D }, "I’m"),                          // code page 1252
            ("Größe"u8.ToArray(), "Größe"), (new byte[] { 0x47, 0x72, 0xF6, 0xDF, 0x65 }, "Größe"),
            (new byte[] { 0xE2, 0x80 }, "â€"),                                 // UTF-8 cut short is no UTF-8
            (new byte[] { 0xC0, 0x80 }, "À€"), (new byte[] { 0xED, 0xA0, 0x80 }, "í\u00A0€"), // an overlong form, a surrogate
            (new byte[] { 0x92, 0xE2, 0x80, 0x99 }, "’â€™"),                   // one byte that isn't: all of it by the code page
        })
        {
            string got = e.GetString(bytes);
            Check(got == want, $"{Convert.ToHexString(bytes)} reads \"{got}\", not \"{want}\"");
            Check(TextEncodings.NonLocalized.GetString(bytes) == want, $"{Convert.ToHexString(bytes)} as a translated text: \"{TextEncodings.NonLocalized.GetString(bytes)}\"");
            // Written by the encoding, it reads back as the same text; and the stored bytes are one of its forms
            var written = new byte[e.GetByteCount(got)];
            e.GetBytes(got, written);
            Check(e.GetString(written) == got, $"\"{got}\" written as {Convert.ToHexString(written)} reads back \"{e.GetString(written)}\"");
            Check(TextEncodings.Forms(got, false).Any(f => f.AsSpan().SequenceEqual(bytes)), $"\"{got}\": {Convert.ToHexString(bytes)} isn't one of its forms");
        }

        // A made plugin: one name in the code page, one in UTF-8; an EditorID in UTF-8
        var made = new StarfieldMod(ModKey.FromFileName("beth_b12_text.esm"), StarfieldRelease.Starfield);
        var paged = made.MiscItems.AddNew("beth_b12_Page"); paged.Name = "I#1m";
        var utf = made.MiscItems.AddNew("beth_b12_Utf"); utf.Name = "I#23m";
        var id = made.MiscItems.AddNew("beth_b12_#4"); id.Name = "ascii";
        string path = Path.Combine(ctx.Folder("b12"), made.ModKey.FileName);
        made.WriteToBinary(path, new BinaryWriteParameters
        {
            ModKey = ModKeyOption.CorrectToPath,
            MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(new[] { new KeyedMasterStyle(made.ModKey, Mutagen.Bethesda.Plugins.MasterStyle.Full) }),
        });
        // The marks replaced by bytes of the same length: #1 by 92 and a space, #23 by E2 80 99, #4 by C3 A9
        byte[] file = File.ReadAllBytes(path);
        void Put(string mark, byte[] with) { int at = file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(mark)); Check(at >= 0 && with.Length == mark.Length, $"the made plugin doesn't hold {mark}"); with.CopyTo(file, at); }
        Put("#1", new byte[] { 0x92, 0x20 }); Put("#23", new byte[] { 0xE2, 0x80, 0x99 }); Put("#4", new byte[] { 0xC3, 0xA9 });
        File.WriteAllBytes(path, file);

        using var index = new HeaderIndex(PluginSource.FromFiles(new[] { path }), ctx.Options());
        index.Refresh();
        using var engine = new RecordEngine(index, ctx.Schema, Path.Combine(ctx.Work, "verify-b12"), ctx.Data);
        string plugin = made.ModKey.FileName;
        engine.Sessions.Use(plugin);
        foreach (var (rec, name, edid) in new[] { (paged, "I’ m", "beth_b12_Page"), (utf, "I’m", "beth_b12_Utf"), (id, "ascii", "beth_b12_é") })
        {
            var r = engine.Find(plugin, rec.FormKey.ID.ToString("X6"));
            var loaded = engine.Load(r);
            Check(((IMiscItemGetter)loaded.Record).Name?.String == name && loaded.Record.EditorID == edid, $"{edid} through Mutagen: \"{((IMiscItemGetter)loaded.Record).Name?.String}\", EditorID {loaded.Record.EditorID}");
            Check(RecordNames.Of(index.Plugin(plugin)!, r.Entry, ctx.Schema, Language.English, ctx.Data) == name, $"{edid}'s name from the bytes: {RecordNames.Of(index.Plugin(plugin)!, r.Entry, ctx.Schema, Language.English, ctx.Data)}");
            Check(RecordNames.Of(index.Plugin(plugin)!, r.Entry, ctx.Schema, Language.Japanese, ctx.Data) == name, $"{edid}'s name asked in Japanese: {RecordNames.Of(index.Plugin(plugin)!, r.Entry, ctx.Schema, Language.Japanese, ctx.Data)}");
            Check(index.Describe(r).EditorId == edid, $"the header index gives EditorID {index.Describe(r).EditorId}, not {edid}");
            var hits = new List<int>();
            index.Plugin(plugin)!.Segment!.FindEditorId(edid, hits);
            Check(hits.SequenceEqual(new[] { r.Entry }), $"looking {edid} up by its EditorID gives {hits.Count} records");
            var v = engine.Verify(new[] { r })[0];
            Check(v.Equal, $"{edid} written back: {v.ToText()}");
            // Verify's own reading is over: the next read gives the text again
            Check(((IMiscItemGetter)engine.Load(r).Record).Name?.String == name, $"{edid} after verify: \"{((IMiscItemGetter)engine.Load(r).Record).Name?.String}\"");
        }
        return "9 texts by the rule, each written and read back; a made plugin's name in code page 1252, name in UTF-8 and EditorID in UTF-8 the same through Mutagen, from the bytes, in Japanese and by look-up; verify equal, byte for byte";
    }
}
