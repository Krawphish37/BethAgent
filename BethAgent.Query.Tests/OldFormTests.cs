// old-forms: the byte readers' decodings for old form versions, which no plugin in Data has (every record there is of a
// current form). Mutagen writes records of Starfield.esm again at old form versions into a plugin made here, its writers
// laying each value out as that version stores it (a leveled list's chance as one byte below 510, an attack's angles and
// action points below 372 and 281, an effect's area as a whole number up to 221, a model's MOLM as permutations below
// 259, a biome's terrain settings below 458 and 385, the fields only older forms have: an ingestible's, an aim optical
// sight's, a blueprint's). The typed columns and the list views read from the bytes of that plugin are held against
// Mutagen's reading of the same bytes, value for value, as typed-all and lists-all hold Data's plugins.
using System.Buffers.Binary;
using System.Globalization;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using static BethAgent.Query.Tests.Ctx;

namespace BethAgent.Query.Tests;

static class OldFormTests
{
    /// <summary>The record types copied, with the form versions each is written at: just below each break its readers
    /// have, and the current form for comparison.</summary>
    static readonly (string Type, ushort[] Versions, string? Must)[] Types =
    {
        // (a contact shadow component's FLCS: four bytes before MaxDistance up to 415, the records that have one)
        ("Static", new ushort[] { 415 }, "ContactShadow"),
        ("MoveableStatic", new ushort[] { 415 }, "ContactShadow"),
        ("Activator", new ushort[] { 415 }, "ContactShadow"),
        ("Furniture", new ushort[] { 415 }, "ContactShadow"),
        ("GenericBaseForm", new ushort[] { 415 }, "ContactShadow"),
        ("LeveledItem", new ushort[] { 509, 300 }, null),
        ("LeveledNpc", new ushort[] { 509 }, null),
        ("LeveledPackIn", new ushort[] { 509 }, null),
        ("LeveledBaseForm", new ushort[] { 509 }, null),
        ("LeveledSpaceCell", new ushort[] { 509 }, null),
        ("Race", new ushort[] { 371, 280 }, null),
        ("Npc", new ushort[] { 371, 280 }, null),
        ("Spell", new ushort[] { 221, 222 }, null),
        ("ObjectEffect", new ushort[] { 221, 222 }, null),
        ("Ingestible", new ushort[] { 221, 295 }, null),
        ("Static", new ushort[] { 258, 279, 348 }, null),
        ("MoveableStatic", new ushort[] { 258 }, null),
        ("Activator", new ushort[] { 258 }, null),
        ("ArmorAddon", new ushort[] { 258 }, null),
        ("Armor", new ushort[] { 258 }, null),
        ("Biome", new ushort[] { 457, 384 }, null),
        ("AimOpticalSightMarker", new ushort[] { 526 }, null),
        ("GenericBaseForm", new ushort[] { 342, 379 }, null),
    };

    const int PerType = 24;

    public static string Run(Ctx c)
    {
        var source = c.Mod("Starfield.esm");
        var modKey = ModKey.FromFileName("OldForms.esm");
        var made = new StarfieldMod(modKey, StarfieldRelease.Starfield);
        uint next = 0x800;
        var counts = new List<string>();
        // Up to 4,000 records of each type, in one pass over Starfield.esm
        var wanted = Types.Select(t => t.Type).ToHashSet(StringComparer.Ordinal);
        var byType = new Dictionary<string, List<IMajorRecordGetter>>(StringComparer.Ordinal);
        foreach (var r in source.EnumerateMajorRecords())
        {
            string t = Ctx.Type(r);
            if (!wanted.Contains(t)) continue;
            var l = byType.TryGetValue(t, out var have) ? have : byType[t] = new();
            if (l.Count < 4000) l.Add(r);
        }
        int shadows = 0;
        foreach (var (type, versions, must) in Types)
        {
            // Records with something the old forms store differently first: the ones whose JSON is longest hold most
            // (with must: those whose JSON holds it)
            var picked = byType.GetValueOrDefault(type, new()).Select(r => (R: r, Json: System.Text.Encoding.UTF8.GetString(BethAgent.Records.RecordSerializer.ToUtf8(r))))
                .Where(x => must == null || x.Json.Contains(must, StringComparison.Ordinal)).OrderByDescending(x => x.Json.Length).Take(PerType).Select(x => x.R).ToList();
            if (must != null) { shadows += picked.Count; if (picked.Count == 0) continue; }
            Check(picked.Count > 0, $"{type}: no record in Starfield.esm");
            int n = 0;
            foreach (ushort version in versions)
                foreach (var r in picked)
                {
                    var copy = (StarfieldMajorRecord)r.Duplicate(new FormKey(modKey, next++));
                    copy.FormVersion = version;
                    // Every link into the plugin itself (no master, so nothing else need be loaded): a link is a number here
                    var mapping = copy.EnumerateFormLinks().Select(l => l.FormKey).Where(k => !k.IsNull && k.ModKey != modKey).Distinct()
                        .ToDictionary(k => k, k => new FormKey(modKey, k.ID));
                    copy.RemapLinks(mapping);
                    (made.TryGetTopLevelGroup(copy.GetType()) ?? throw new TestFailed($"{type}: no group in the made plugin")).AddUntyped(copy);
                    n++;
                }
            counts.Add($"{type}{(must != null ? " with " + must : "")} {n} ({string.Join("/", versions)})");
        }
        Check(shadows > 0, "no record with a contact shadow among the types looked at");
        string folder = Path.Combine(c.Work, "old-forms", "data");
        Directory.CreateDirectory(folder);
        foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
        string path = Path.Combine(folder, modKey.FileName);
        Write(made, path);

        using var old = new Ctx(folder, Path.Combine(c.Work, "old-forms", "work"), c.Report, heavy: true);
        var said = new List<string>();
        long typedLeft = 0, listsLeft = 0;
        foreach (var type in Types.Select(t => t.Type).Distinct())
        {
            // Each holds every value it reads from the bytes against Mutagen's and fails on a difference
            string typed = GSqlTests.RawAgainstMutagen(old, modKey.FileName, type);
            string lists = WorldReadTests.ListsAgainstMutagen(old, modKey.FileName, type);
            if (!typed.Contains("none left to Mutagen", StringComparison.Ordinal)) typedLeft++;
            if (!lists.Contains("none left to Mutagen", StringComparison.Ordinal) && !lists.Contains("no list view", StringComparison.Ordinal)) listsLeft++;
            said.Add(typed);
            said.Add(lists);
        }
        c.Save("old-forms.txt", said);
        return $"{string.Join(", ", counts)} records of Starfield.esm written again by Mutagen at old form versions ({new FileInfo(path).Length:N0} bytes): "
            + $"every typed column and list view read from the bytes equal to Mutagen's reading of them; {typedLeft} types left a typed column to Mutagen for some record, {listsLeft} a list view; "
            + "(old-forms.txt)";
    }

    static void Write(StarfieldMod mod, string path) => mod.WriteToBinary(path, new BinaryWriteParameters
    {
        ModKey = ModKeyOption.CorrectToPath,
        MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(new[] { new KeyedMasterStyle(mod.ModKey, MasterStyle.Full) }),
    });
}
