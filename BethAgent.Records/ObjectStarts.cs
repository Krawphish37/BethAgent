// Which subrecords begin an object, as Mutagen's generated reader says it: each object's TriggerSpecs, which Mutagen keeps
// internal. An object it reads takes other subrecords too, but only once it has begun: a Fallout 4 model has flags (MODF),
// and flags with no model before them are a loose subrecord that no field holds (an armor addon's MO2F with no MOD2, GAPS
// S277). What the schema says of an object doesn't tell the two apart.
using System.Collections.Concurrent;
using System.Reflection;
using Mutagen.Bethesda.Plugins;

namespace BethAgent.Records;

public static class ObjectStarts
{
    static readonly ConcurrentDictionary<string, IReadOnlySet<string>?> Known = new(StringComparer.Ordinal);

    /// <summary>The signatures that begin the object, by its own names (a gendered half's are mapped: MODL is MOD2 there).
    /// Null where Mutagen gives no such list (a struct, an object read by its own code).</summary>
    public static IReadOnlySet<string>? Of(string obj) => Known.GetOrAdd(obj, o =>
    {
        const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        object? specs = typeof(GameMod).Assembly.GetType($"{GameInfo.Namespace}{o}_Registration")?.GetProperty("TriggerSpecs", any)?.GetValue(null);
        return specs?.GetType().GetProperty("TriggeringRecordTypes", any)?.GetValue(specs) is IEnumerable<RecordType> begin && begin.Any()
            ? begin.Select(t => t.Type).ToHashSet(StringComparer.Ordinal) : null;
    });
}
