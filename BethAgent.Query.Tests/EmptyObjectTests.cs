// empty-objects (GAPS S189): an object a component always has, with nothing in it to write. Where the serializer leaves
// such an object out of the JSON (its HasSerializationItems), a list view gives NULL for its fields; a byte reader that
// takes the object as there because its subrecord is would give the fields' defaults. The only such columns read by the
// component reader (RawLists.cs, ComponentFields) are a vehicle's ten Wwise sounds (VehicleConfigComponent), and those are
// never left out: a sound's Condition and EventMapping are link objects, never null, and HasSerializationItems takes a link
// that isn't null as something to write, also one that points nowhere. The JSON of an empty sound is {}, and both routes
// give the defaults. This test holds that: the Rev8 (SFBGS004.esm) and the MoonJumper (SFBGS047.esm) are copied into a
// plugin made here with those sounds emptied (Mutagen's Clear), written by Mutagen, and each of their columns is read alone
// (from the bytes) and with the entry's Json (through Mutagen), value for value. It fails when the serializer's rule
// changes, and when the schema gets another such object, which it would not have emptied.
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using static BethAgent.Query.Tests.Ctx;

namespace BethAgent.Query.Tests;

static class EmptyObjectTests
{
    static readonly string[] Sources = { "SFBGS004.esm", "SFBGS047.esm" };
    const int PerObject = 3;

    public static string Run(Ctx c)
    {
        // The columns the view guards by an object the component always has: per record type, by (component kind, object)
        var guarded = new Dictionary<string, List<ColumnSpec>>(StringComparer.Ordinal);
        foreach (string type in c.Schema.Model.RecordTypes.Select(t => t.Name).Distinct(StringComparer.Ordinal))
            foreach (var v in c.Engine.Views.Catalog(type).AllViews.Where(v => v.IsList && v.Lists.Count == 1 && v.Lists[0].Path == "Components"))
            {
                var cols = v.Columns.Where(x => x.GuardOmittable && x.NullGuard != null && !x.Nullable && x.DefaultSql != null).ToList();
                if (cols.Count > 0) guarded[type] = cols;
            }
        Check(guarded.Count > 0, "no component column is guarded by an object the component always has");

        var modKey = ModKey.FromFileName("EmptyObjects.esm");
        var made = new StarfieldMod(modKey, StarfieldRelease.Starfield);
        uint next = 0x800;
        var emptied = new Dictionary<(string Type, string Kind, string Path), int>();
        foreach (string source in Sources)
        {
            if (c.Index.Plugin(source) == null) continue;
            foreach (var r in c.Mod(source).EnumerateMajorRecords())
            {
                string type = Ctx.Type(r);
                if (!guarded.TryGetValue(type, out var cols)) continue;
                var wanted = new List<(object Component, string Kind, string Path)>();
                if (Components(r) is not { } there || !there.Any(k => Paths(cols, Kind(k)).Any(p => emptied.GetValueOrDefault((type, Kind(k), p)) < PerObject))) continue;
                var copy = (StarfieldMajorRecord)r.Duplicate(new FormKey(modKey, next++));
                foreach (object component in Components(copy)!)
                    foreach (string path in Paths(cols, Kind(component)))
                        if (Empty(component, path)) wanted.Add((component, Kind(component), path));
                if (wanted.Count == 0) continue;
                if (made.TryGetTopLevelGroup(copy.GetType()) is not { } group) continue;    // (a type inside another's group)
                var mapping = copy.EnumerateFormLinks().Select(l => l.FormKey).Where(k => !k.IsNull && k.ModKey != modKey).Distinct().ToDictionary(k => k, k => new FormKey(modKey, k.ID));
                copy.RemapLinks(mapping);
                group.AddUntyped(copy);
                foreach (var (_, kind, path) in wanted) emptied[(type, kind, path)] = emptied.GetValueOrDefault((type, kind, path)) + 1;
            }
        }
        // Every such object the schema has, in any record type, was emptied in some record
        var known = guarded.Values.SelectMany(l => l).SelectMany(x => x.VariantGuards.Where(g => g.ObjPath.Length == 0).SelectMany(g => g.Variants).Select(k => (Kind: k, Path: x.NullGuard!))).ToHashSet();
        var missing = known.Where(k => !emptied.Keys.Any(e => e.Kind == k.Kind && e.Path == k.Path)).Select(k => $"{k.Kind}.{k.Path}").Order().ToList();
        Check(missing.Count == 0, $"{missing.Count} always-present objects of components are in no record of {string.Join(", ", Sources)}, so they weren't tested: {string.Join(", ", missing.Take(6))}");
        string folder = Path.Combine(c.Work, "empty-objects", "data");
        Directory.CreateDirectory(folder);
        foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
        string file = Path.Combine(folder, modKey.FileName);
        made.WriteToBinary(file, new BinaryWriteParameters
        {
            ModKey = ModKeyOption.CorrectToPath,
            MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(new[] { new KeyedMasterStyle(modKey, MasterStyle.Full) }),
        });

        using var own = new Ctx(folder, Path.Combine(c.Work, "empty-objects", "work"), c.Report, heavy: true);
        var wrong = new List<string>();
        long values = 0, held = 0, nulls = 0;
        foreach (string type in emptied.Keys.Select(k => k.Type).Distinct())
        {
            string view = own.Engine.Views.Catalog(type).AllViews.First(v => v.IsList && v.Lists.Count == 1 && v.Lists[0].Path == "Components").Name;
            var names = guarded[type].Where(x => emptied.Keys.Any(k => k.Type == type && Applies(x, k.Kind) && k.Path == x.NullGuard)).Select(x => x.Name).ToList();
            // The entries with an emptied object: the components of those kinds
            string kinds = string.Join(", ", emptied.Keys.Where(k => k.Type == type).Select(k => $"'{k.Kind}'").Distinct());
            var vehicles = own.Ok($"SELECT FormKey, Idx FROM {view} WHERE ObjectType IN ({kinds})", modKey.FileName).Rows.Select(x => (x[0], x[1])).ToHashSet();
            foreach (string name in names)
            {
                // The column alone (the bytes where a reader can), then with the entry's Json (Mutagen)
                string file1 = modKey.FileName;
                var fast = own.Ok($"SELECT FormKey, Idx, {name} FROM {view} ORDER BY FormKey, Idx", file1);
                var slow = own.Ok($"SELECT FormKey, Idx, {name}, length(Json) FROM {view} ORDER BY FormKey, Idx", file1);
                Check(fast.Rows.Count == slow.Rows.Count, $"{view}.{name}: {fast.Rows.Count} rows alone, {slow.Rows.Count} with Json");
                for (int i = 0; i < fast.Rows.Count; i++)
                {
                    values++;
                    if (vehicles.Contains((fast.Rows[i][0], fast.Rows[i][1]))) { held++; if (slow.Rows[i][2] == null) nulls++; }
                    if (!Equals(fast.Rows[i][2], slow.Rows[i][2])) wrong.Add($"{view}.{name} of {fast.Rows[i][0]} [{fast.Rows[i][1]}]: {fast.Rows[i][2] ?? "NULL"} read alone, {slow.Rows[i][2] ?? "NULL"} by the JSON");
                }
            }
        }
        c.Save("empty-objects.txt", emptied.Select(k => $"{k.Key.Type} {k.Key.Kind}.{k.Key.Path}: {k.Value} emptied").Concat(wrong));
        Check(wrong.Count == 0, $"{wrong.Count:N0} of {values:N0} values differ: {string.Join("; ", wrong.Take(4))}");
        Check(held > 0, "no value of an emptied object was read");
        return $"{emptied.Values.Sum():N0} always-present objects emptied ({emptied.Count} kinds of them, {emptied.Keys.Select(k => k.Type).Distinct().Count()} record types); {held:N0} values of theirs the same read alone and by the JSON ({nulls:N0} NULL: {(nulls == 0 ? "the serializer leaves none of them out" : "left out by the serializer")}), and {values - held:N0} of the components beside them";
    }

    static List<object>? Components(object record) =>
        (record.GetType().GetProperty("Components")?.GetValue(record) as System.Collections.IEnumerable)?.Cast<object>().ToList();

    /// <summary>A component's kind as the schema names it (Mutagen's overlay class of it, or the class itself).</summary>
    static string Kind(object component)
    {
        string n = component.GetType().Name;
        return n.EndsWith("BinaryOverlay", StringComparison.Ordinal) ? n[..^"BinaryOverlay".Length] : n;
    }

    static bool Applies(ColumnSpec c, string kind) => c.FromBase || c.VariantGuards.Any(g => g.ObjPath.Length == 0 && g.Variants.Contains(kind));

    static IEnumerable<string> Paths(List<ColumnSpec> cols, string kind) => cols.Where(x => Applies(x, kind)).Select(x => x.NullGuard!).Distinct();

    /// <summary>Empties the object at a path of a component (its own Clear); false when it isn't there.</summary>
    static bool Empty(object component, string path)
    {
        object? at = component;
        foreach (string name in path.Split('.')) at = at?.GetType().GetProperty(name)?.GetValue(at);
        // (Mutagen's classes have it through their interface only)
        if (at?.GetType().GetInterfaces().Select(i => i.GetMethod("Clear", System.Type.EmptyTypes)).FirstOrDefault(m => m != null) is not { } clear) return false;
        clear.Invoke(at, null);
        return true;
    }
}
