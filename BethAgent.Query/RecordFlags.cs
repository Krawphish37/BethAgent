// The Forms view's FlagNames: a record header's flags (bytes 8-11) by Mutagen's names (GAPS S108, fix J86). Each record
// type has its own enum of header flags in Mutagen (Weapon.MajorFlag, Keyword.MajorFlag, AObjectModification.MajorFlag
// for every OMOD type), and Mutagen says which by the record's signature (StarfieldMajorFlagRegistry, fixes.20, C61:
// the trap types' APlacedTrap.MajorFlag included), so the names follow the Mutagen package BethAgent is built on. Since
// fixes.20 no enum gives one bit two names (C56 moved Container's NavMeshIgnoreErosion to 0x20000000; Mutagen's test
// holds it). Mutagen reads two bits on every record (IsCompressed, IsDeleted); those two are named from its
// StarfieldMajorRecordFlag. Any other bit is written as its number (0x40000000), as the Plugins view does.
using System.Collections.Concurrent;
using System.Globalization;
#if GAME_SKYRIM
using Mutagen.Bethesda.Skyrim;
#elif GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#elif GAME_FALLOUT3
using Mutagen.Bethesda.Fallout3;
#elif GAME_OBLIVION
using Mutagen.Bethesda.Oblivion;
#else
using Mutagen.Bethesda.Starfield;
#endif
using BethAgent.Records;

namespace BethAgent.Query;

/// <summary>A record header's flags by name, for one signature.</summary>
public sealed class RecordFlags
{
    readonly RecordSchema _schema;
    readonly ConcurrentDictionary<string, IReadOnlyDictionary<uint, string>> _bySig = new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<(string, uint), string> _text = new();

    RecordFlags(RecordSchema schema) => _schema = schema;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RecordSchema, RecordFlags> Made = new();

    /// <summary>The names of a schema's record types (one for each schema, its lookups kept while it lives).</summary>
    public static RecordFlags For(RecordSchema schema) => Made.GetValue(schema, s => new RecordFlags(s));

    /// <summary>The bits every record has by Mutagen's name: the two it reads on every record (IsCompressed, IsDeleted).</summary>
    static readonly (uint Bit, string Name)[] Common =
    {
#if GAME_SKYRIM
        ((uint)SkyrimMajorRecord.SkyrimMajorRecordFlag.Deleted, nameof(SkyrimMajorRecord.SkyrimMajorRecordFlag.Deleted)),
        ((uint)SkyrimMajorRecord.SkyrimMajorRecordFlag.Compressed, nameof(SkyrimMajorRecord.SkyrimMajorRecordFlag.Compressed)),
#elif GAME_FALLOUT4
        ((uint)Fallout4MajorRecord.Fallout4MajorRecordFlag.Deleted, nameof(Fallout4MajorRecord.Fallout4MajorRecordFlag.Deleted)),
        ((uint)Fallout4MajorRecord.Fallout4MajorRecordFlag.Compressed, nameof(Fallout4MajorRecord.Fallout4MajorRecordFlag.Compressed)),
#elif GAME_FALLOUT3
        ((uint)Fallout3MajorRecord.Fallout3MajorRecordFlag.Deleted, nameof(Fallout3MajorRecord.Fallout3MajorRecordFlag.Deleted)),
        ((uint)Fallout3MajorRecord.Fallout3MajorRecordFlag.Compressed, nameof(Fallout3MajorRecord.Fallout3MajorRecordFlag.Compressed)),
#elif GAME_OBLIVION
        ((uint)OblivionMajorRecord.OblivionMajorRecordFlag.Deleted, nameof(OblivionMajorRecord.OblivionMajorRecordFlag.Deleted)),
        ((uint)OblivionMajorRecord.OblivionMajorRecordFlag.Compressed, nameof(OblivionMajorRecord.OblivionMajorRecordFlag.Compressed)),
#else
        ((uint)StarfieldMajorRecord.StarfieldMajorRecordFlag.Deleted, nameof(StarfieldMajorRecord.StarfieldMajorRecordFlag.Deleted)),
        ((uint)StarfieldMajorRecord.StarfieldMajorRecordFlag.Compressed, nameof(StarfieldMajorRecord.StarfieldMajorRecordFlag.Compressed)),
#endif
    };

    /// <summary>
    /// The flags as names: the bits with a name (the record type's MajorFlag enum, Compressed, Deleted), lowest first,
    /// then every bit with no name as its number. "" for no flags; null for no signature.
    /// </summary>
    public string? Names(string? signature, uint flags)
    {
        if (signature == null) return null;
        if (flags == 0) return "";
        return _text.GetOrAdd((signature, flags), k =>
        {
            var names = Of(k.Item1);
            var named = new List<string>();
            var numbers = new List<string>();
            for (int b = 0; b < 32; b++)
            {
                uint bit = 1u << b;
                if ((k.Item2 & bit) == 0) continue;
                if (names.TryGetValue(bit, out var n)) named.Add(n);
                else numbers.Add("0x" + bit.ToString("X", CultureInfo.InvariantCulture));
            }
            return string.Join(", ", named.Concat(numbers));
        });
    }

    /// <summary>The names of one signature's bits: its MajorFlag enum as Mutagen's registry gives it, then Compressed and
    /// Deleted for bits it doesn't name.</summary>
    public IReadOnlyDictionary<uint, string> Of(string signature) => _bySig.GetOrAdd(signature, sig =>
    {
        var names = new Dictionary<uint, string>();
        if (MajorFlagEnum(sig) is { } e)
            foreach (var value in Enum.GetValues(e))
            {
                uint bit = unchecked((uint)Convert.ToInt64(value, CultureInfo.InvariantCulture));
                if (bit == 0 || (bit & (bit - 1)) != 0) continue;
                names.TryAdd(bit, Enum.GetName(e, value)!);
            }
        foreach (var (bit, name) in Common) names.TryAdd(bit, name);
        return names;
    });

    /// <summary>The header-flag enum of a record signature (Mutagen's StarfieldMajorFlagRegistry, C61: WEAP's
    /// Weapon.MajorFlag, every OMOD's AObjectModification.MajorFlag). Null when the type names none of its bits.</summary>
#if !GAME_STARFIELD
    // Mutagen has that registry for Starfield only. Here it is read from the compiled classes once: a record class's
    // nested MajorFlag enum, by the class's own signature (its GrupRecordType).
    public static Type? MajorFlagEnum(string signature) => BySignature.Value.TryGetValue(signature, out var e) ? e : null;

    static readonly Lazy<Dictionary<string, Type>> BySignature = new(() =>
    {
        var map = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var t in typeof(GameMod).Assembly.GetTypes())
        {
            if (!t.IsClass || t.IsAbstract || t.Namespace != GameInfo.Namespace.TrimEnd('.') || t.GetNestedType("MajorFlag") is not { IsEnum: true } flags) continue;
            if (t.GetField("GrupRecordType", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null) is Mutagen.Bethesda.Plugins.RecordType sig)
                map.TryAdd(sig.Type, flags);
        }
        return map;
    });
#else
    public static Type? MajorFlagEnum(string signature)
        => signature.Length == 4 && StarfieldMajorFlagRegistry.TryGetEnumType(new Mutagen.Bethesda.Plugins.RecordType(signature), out var e) ? e : null;
#endif
}
