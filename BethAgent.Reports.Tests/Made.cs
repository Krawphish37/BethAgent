// Plugins made for the tests, written by Mutagen into the work folder (never into Data, never into the repo).
// Each is a new plugin with Starfield.esm as its only master and one known fault, or one known shape.
using System.Buffers.Binary;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using MutagenStyle = Mutagen.Bethesda.Plugins.MasterStyle;

namespace BethAgent.Reports.Tests;

static class Made
{
    public const string Game = "Starfield.esm";

    public static StarfieldMod New(string name) => new(ModKey.FromFileName(name), StarfieldRelease.Starfield);

    public static FormKey Key(string formKey) => FormKey.Factory(formKey);

    /// <summary>Writes a new plugin into the work folder. Its masters are worked out by Mutagen from its links.</summary>
    public static string Write(Ctx ctx, StarfieldMod mod, string folder, MutagenStyle self = MutagenStyle.Full, bool checkCompaction = false, string? extraMaster = null)
    {
        string path = Path.Combine(ctx.Folder(folder), mod.ModKey.FileName);
        ctx.MustBeInWork(path);
        var order = new List<KeyedMasterStyle> { new(ModKey.FromFileName(Game), MutagenStyle.Full) };
        if (extraMaster != null) order.Add(new KeyedMasterStyle(ModKey.FromFileName(extraMaster), MutagenStyle.Full));
        order.Add(new KeyedMasterStyle(mod.ModKey, self));
        var lookup = new LoadOrder<IModMasterStyledGetter>(order);
        mod.WriteToBinary(path, new BinaryWriteParameters
        {
            MasterFlagsLookup = lookup, ModKey = ModKeyOption.CorrectToPath,
            MastersListOrdering = new MastersListOrderingByLoadOrder(lookup),
            LowerRangeDisallowedHandler = new NoCheckIfLowerRangeDisallowed(),
            // The header's size flags as the test set them (Mutagen 0.55.0-fixes.13's default would raise a size the records don't fit, and add the Master flag)
            HeaderSizeFlags = HeaderSizeFlagsOption.NoCheck,
            FormIDCompaction = checkCompaction ? FormIDCompactionOption.Iterate : FormIDCompactionOption.NoCheck,
        });
        return path;
    }

    /// <summary>A plugin with the faults the header index sees, whatever mods are installed: Eon (a weapon) overridden by a keyword, a
    /// record under Starfield.esm's IDs that it doesn't hold, a list of <paramref name="links"/> links to records that aren't there;
    /// and, with <paramref name="twice"/>, two keywords of one FormKey (which Mutagen doesn't write: the second's number is set in the file).</summary>
    public static string Faulty(Ctx ctx, string name, int links, bool twice)
    {
        var mod = New(name);
        mod.Keywords.Add(new Keyword(Key("0476C4:Starfield.esm"), StarfieldRelease.Starfield) { EditorID = "m12_not_a_weapon" });
        mod.Keywords.Add(new Keyword(Key("FFFF00:Starfield.esm"), StarfieldRelease.Starfield) { EditorID = "m12_over_nothing" });
        var first = mod.Keywords.AddNew("m12_first"); mod.Keywords.AddNew("m12_second");
        var list = mod.FormLists.AddNew("m12_list");
        for (int i = 0; i < links; i++) list.Items.Add(new FormLink<IStarfieldMajorRecordGetter>(Key($"{0xFFF000 + i:X6}:Starfield.esm")));
        string path = Write(ctx, mod, "made-faulty");
        if (!twice) return path;
        var bytes = File.ReadAllBytes(path);
        int Header(string editorId) => bytes.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(editorId + "\0")) - 6 - 24;   // (EDID is the record's first subrecord)
        bytes.AsSpan(Header("m12_first") + 12, 4).CopyTo(bytes.AsSpan(Header("m12_second") + 12, 4));
        ctx.MustBeInWork(path);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>The flags of a plugin file's header (TES4), at byte 8.</summary>
    public static uint HeaderFlags(string path)
    {
        Span<byte> b = stackalloc byte[12];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.ReadExactly(b);
        return BinaryPrimitives.ReadUInt32LittleEndian(b[8..]);
    }

    /// <summary>Sets header flags in a plugin file the tests wrote into the work folder.</summary>
    public static void SetHeaderFlags(Ctx ctx, string path, uint flags)
    {
        ctx.MustBeInWork(path);
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, flags);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        fs.Position = 8;
        fs.Write(b);
    }
}
