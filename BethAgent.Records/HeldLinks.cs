// A condition parameter whose flags say it is an alias or package data index, and whose stored number is a FormID all the
// same (GAPS S264): 02018FBD on the alias condition of 036898:Dragonborn.esm, 146 of them in Skyrim's plugins. From
// 0.55.0-rebuild.3 Mutagen's EnumerateFormLinks gives such a one as a link and a write renumbers it with its master
// (FormLinkOrIndex.HoldsFormID), but the serializer writes the number. Here the JSON gives the link, so everything made
// from it (cards, SQL, refs, check, compare) says what Mutagen says. The JSON verify writes back from keeps the number.
//
// Mutagen's rule: a flag is set, the number's low 24 bits are 0x800 or more (no alias or package data index is), it isn't
// FFFFFFFF, and its first byte is a place in the master list (3F800000 is 1.0).
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;

namespace BethAgent.Records;

public static class HeldLinks
{
    /// <summary>Whether a flagged parameter's number can be a FormID, whatever the master list says of its first byte. Not
    /// one that starts with FF, which is past every master list (-2 is an alias of its own kind), nor in Starfield's Small
    /// or Medium form, whose object ID isn't the low 24 bits: but for the first master of each size (FE000xxx, FD00xxxx),
    /// where it is, and Mutagen holds the FormID.</summary>
    public static bool MayHold(uint number) => number >> 24 != 0xFF && (number & 0xFFFFFF) >= 0x800 && FormIdForms.FormOf(number) switch
    {
        StoredForm.Small => (number & 0xFFF000) == 0,
        StoredForm.Medium => (number & 0xFF0000) == 0,
        _ => true,
    };

    /// <summary>The names of the game's parameters that are a link or an index.</summary>
    static readonly HashSet<string> Names = typeof(GameMod).Assembly.GetTypes()
        .Where(t => t.IsInterface && t.Name.EndsWith("Getter", StringComparison.Ordinal))
        .SelectMany(t => t.GetProperties())
        .Where(p => p.PropertyType is { IsGenericType: true } g && g.GetGenericTypeDefinition() == typeof(IFormLinkOrIndexGetter<>))
        .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>The same by the kind of condition data that has them (GetIsIDConditionData.Object): a SecondParameter is a
    /// link or an index in one kind and a plain number in another.</summary>
    static readonly HashSet<(string Kind, string Name)> OfKind = typeof(GameMod).Assembly.GetTypes()
        .Where(t => t.IsInterface && t.Name.StartsWith('I') && t.Name.EndsWith("Getter", StringComparison.Ordinal))
        .SelectMany(t => t.GetInterfaces().Prepend(t).SelectMany(i => i.GetProperties())
            .Where(p => p.PropertyType is { IsGenericType: true } g && g.GetGenericTypeDefinition() == typeof(IFormLinkOrIndexGetter<>))
            .Select(p => (t.Name[1..^6], p.Name))).ToHashSet();

    sealed class Level
    {
        public string? Kind;
        public bool Flagged, Array, Record;
        public int Item = -1;
        public string? Name;
        public List<(int At, int Length, uint Number, string Path, string Place, string Name)>? Numbers;
    }

    /// <summary>The JSON of <paramref name="record"/> with each such number as the link it is: the same span when it has none.</summary>
    public static ReadOnlySpan<byte> Put(ReadOnlySpan<byte> json, object record)
    {
        if (Find(json, record, nested: true, paths: false, indexed: false) is not { Count: > 0 } put) return json;
        var result = new MemoryStream(json.Length + put.Count * 32);
        int from = 0;
        foreach (var (at, length, _, target) in put)
        {
            result.Write(json[from..at]);
            result.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(target.ToString(), Plain)));
            from = at + length;
        }
        result.Write(json[from..]);
        return result.GetBuffer().AsSpan(0, (int)result.Length);
    }

    static readonly ConcurrentDictionary<Type, bool> WithConditions = new();

    /// <summary>
    /// Where such links sit in a record, for a walk of its links that leaves them out (the serializer's own link collector):
    /// each one's path (<c>Conditions[0].Data.Object</c>, or <c>Conditions[*]</c>) and target. Not those of the records
    /// nested in it. <paramref name="found"/>: how many links that walk found; the JSON is made only when Mutagen lists more.
    /// </summary>
    public static IReadOnlyList<(string Path, FormKey Target)> Places(object record, int found, bool indexed)
    {
        if (Names.Count == 0 || record is not IFormLinkContainerGetter links || !WithConditions.GetOrAdd(record.GetType(), Reaches)) return Array.Empty<(string, FormKey)>();
        int listed = 0;
        foreach (var l in links.EnumerateFormLinks(iterateNestedRecords: false)) if (!l.FormKey.IsNull) listed++;
        if (listed <= found) return Array.Empty<(string, FormKey)>();
        return Find(RecordSerializer.ToUtf8Numbers(record), record, nested: false, paths: true, indexed)?.Select(x => (x.Path, x.Target)).ToList() ?? (IReadOnlyList<(string, FormKey)>)Array.Empty<(string, FormKey)>();
    }

    /// <summary>Whether a record of this class can hold a parameter that is a link or an index, by its properties' types.</summary>
    static bool Reaches(Type type)
    {
        var assembly = typeof(GameMod).Assembly;
        var seen = new HashSet<Type>(); var todo = new Stack<Type>(type.GetInterfaces().Where(i => i.Assembly == assembly));
        while (todo.TryPop(out var t))
        {
            if (!seen.Add(t)) continue;
            foreach (var p in t.GetProperties())
            {
                var types = new List<Type> { p.PropertyType };
                for (int i = 0; i < types.Count; i++) if (types[i].IsGenericType) types.AddRange(types[i].GetGenericArguments()); else if (types[i].IsArray) types.Add(types[i].GetElementType()!);
                foreach (var x in types)
                {
                    if (x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IFormLinkOrIndexGetter<>)) return true;
                    if (x.Assembly != assembly || !x.IsInterface || typeof(IMajorRecordGetter).IsAssignableFrom(x)) continue;
                    todo.Push(x);
                    // (the kinds of an abstract object: a condition's data)
                    foreach (var k in Kinds.Value[x]) todo.Push(k);
                }
            }
        }
        return false;
    }

    static readonly Lazy<ILookup<Type, Type>> Kinds = new(() => typeof(GameMod).Assembly.GetTypes().Where(t => t.IsInterface && t.Name.EndsWith("Getter", StringComparison.Ordinal))
        .SelectMany(t => t.GetInterfaces().Where(b => b.Assembly == t.Assembly).Select(b => (Base: b, Kind: t))).ToLookup(x => x.Base, x => x.Kind));

    static List<(int At, int Length, string Path, FormKey Target)>? Find(ReadOnlySpan<byte> json, object record, bool nested, bool paths, bool indexed)
    {
        if (Names.Count == 0 || json.IndexOf("\"UseAliases\": true"u8) < 0 && json.IndexOf("\"UsePackageData\": true"u8) < 0) return null;
        List<(int At, int Length, uint Number, string Path, string Place)>? held = null;
        var levels = new Stack<Level>();
        string PathTo(string name, bool indexed)
        {
            var sb = new StringBuilder();
            foreach (var l in levels.Reverse())
                if (l.Array) sb.Append('[').Append(indexed ? l.Item.ToString(System.Globalization.CultureInfo.InvariantCulture) : "*").Append(']');
                else if (l.Name != null && l != levels.Peek()) sb.Append(sb.Length > 0 ? "." : "").Append(l.Name);
            return sb.Append(sb.Length > 0 ? "." : "").Append(name).ToString();
        }
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 512 });
        while (reader.Read())
        {
            var top = levels.Count > 0 ? levels.Peek() : null;
            if (top is { Array: true } && reader.TokenType is not (JsonTokenType.EndArray or JsonTokenType.EndObject)) top.Item++;
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject: levels.Push(new Level { Record = top?.Record == true }); break;
                case JsonTokenType.StartArray: levels.Push(new Level { Array = true, Record = top?.Record == true }); break;
                case JsonTokenType.EndArray: levels.Pop(); break;
                case JsonTokenType.EndObject:
                    var level = levels.Pop();
                    if (level.Flagged && level.Numbers != null && (nested || !level.Record))
                        foreach (var x in level.Numbers) if (level.Kind == null || OfKind.Contains((level.Kind, x.Name))) (held ??= new()).Add((x.At, x.Length, x.Number, x.Path, x.Place));
                    break;
                case JsonTokenType.PropertyName:
                    top!.Name = reader.GetString();
                    // (a record nested in this one starts with its FormKey)
                    if (top.Name == "FormKey" && levels.Count > 1) top.Record = true;
                    break;
                case JsonTokenType.String when !top!.Array && top.Name == RecordSplit.TypeKey: top.Kind = reader.GetString(); break;
                case JsonTokenType.True when top!.Name is "UseAliases" or "UsePackageData": top.Flagged = true; break;
                case JsonTokenType.Number when !top!.Array && top.Name is { } name && Names.Contains(name) && reader.TryGetUInt32(out uint n) && MayHold(n):
                    (top.Numbers ??= new()).Add(((int)reader.TokenStartIndex, reader.ValueSpan.Length, n, paths ? PathTo(name, indexed) : "", PathTo(name, true), name));
                    break;
            }
        }
        if (held == null || record is not IFormLinkContainerGetter links) return null;
        // The link Mutagen gives has the number's own object ID (HoldsFormID asks for it)
        var ids = held.Select(h => h.Number & 0xFFFFFF).ToHashSet();
        var byId = new Dictionary<uint, FormKey?>();
        foreach (var l in links.EnumerateFormLinks())
            if (!l.FormKey.IsNull && ids.Contains(l.FormKey.ID))
                byId[l.FormKey.ID] = byId.TryGetValue(l.FormKey.ID, out var had) && had != l.FormKey ? null : l.FormKey;
        // The parameter's own link, from the object at its place: another link of the record may have the same object ID (a
        // number past the master list beside a real link to that ID; two plugins' records of one ID). Where the object isn't
        // found there, by the ID, when only one of the record's links has it
        var found = new List<(int At, int Length, string Path, FormKey Target)>();
        foreach (var h in held.OrderBy(h => h.At))
            if ((ParameterAt(record, h.Place) is { } own ? own.EnumerateFormLinks().Where(l => !l.FormKey.IsNull).Select(l => (FormKey?)l.FormKey).FirstOrDefault()
                : byId.GetValueOrDefault(h.Number & 0xFFFFFF)) is { } key) found.Add((h.At, h.Length, h.Path, key));
        return found.Count == 0 ? null : found;
    }

    static readonly ConcurrentDictionary<(Type, string), System.Reflection.PropertyInfo?> Properties = new();

    /// <summary>The parameter (a link or an index) at a place of the record's JSON (Conditions[0].Data.Faction): each name a
    /// property, each number an entry's place. Null when the object has none there.</summary>
    static IFormLinkContainerGetter? ParameterAt(object record, string place)
    {
        object? o = record;
        foreach (string part in place.Split('.'))
        {
            int b = part.IndexOf('[');
            string name = b < 0 ? part : part[..b];
            if (name.Length > 0) o = o == null ? null : Properties.GetOrAdd((o.GetType(), name), k => k.Item1.GetProperty(k.Item2, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))?.GetValue(o);
            for (; b >= 0 && o != null; b = part.IndexOf('[', b + 1))
                o = o is System.Collections.IEnumerable items && int.TryParse(part.AsSpan(b + 1, part.IndexOf(']', b) - b - 1), out int at) ? items.Cast<object?>().ElementAtOrDefault(at) : null;
            if (o == null) return null;
        }
        return o is IFormLinkContainerGetter link && o.GetType().GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IFormLinkOrIndexGetter<>)) ? link : null;
    }

    static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
