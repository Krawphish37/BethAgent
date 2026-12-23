// GAPS S247: a link is written with its plugin's name as the file in Data spells it. A plugin's header may spell a master
// in other letter case (SFBGS00D.esm and SFBGS050.esm name "starfield.esm"), and Mutagen keys the links it reads with
// the header's spelling. Compared to a FormKey in SQL with no letter-case rule on its side (a json_each value, a
// column of a table the query makes), such a link missed its record: SQLite takes the left side's rule. Every route
// that writes a link as text (the serializer's JSON, the reads straight from Mutagen's object, the reads from the
// bytes) spells it as the Data folder's file through this map. Only a spelling that differs in letter case alone is
// put right, so a fixed name has the same length in UTF-8 and JSON is mended in place of its bytes.
using System.Text;

namespace BethAgent.Index;

public static class PluginSpelling
{
    sealed record Map(Dictionary<string, string> Names, byte[][] Bad, byte[][] Good);

    static volatile Map _map = new(new(StringComparer.Ordinal), Array.Empty<byte[]>(), Array.Empty<byte[]>());

    /// <summary>Each header index's spellings: a process may hold several (a side index of plugins outside Data,
    /// compare's), and the map is all of them.</summary>
    static readonly Dictionary<object, Dictionary<string, string>> _byOwner = new(ReferenceEqualityComparer.Instance);

    /// <summary>Learns the spellings that differ from the files': each plugin's masters as its header writes them,
    /// against the names of the plugins the index holds.</summary>
    public static void Learn(object owner, IEnumerable<IndexedPlugin> plugins, IReadOnlyDictionary<string, IndexedPlugin> byName)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in plugins)
            foreach (string m in p.Header?.Masters ?? Array.Empty<string>())
                if (byName.TryGetValue(m, out var file) && !file.Name.Equals(m, StringComparison.Ordinal)
                    && Encoding.UTF8.GetByteCount(m) == Encoding.UTF8.GetByteCount(file.Name))
                    names[m] = file.Name;
        lock (_byOwner) { _byOwner[owner] = names; Remake(); }
    }

    /// <summary>An index that is gone: its spellings leave the map.</summary>
    public static void Forget(object owner)
    {
        lock (_byOwner) if (_byOwner.Remove(owner)) Remake();
    }

    static void Remake()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var one in _byOwner.Values)
            foreach (var (k, v) in one) names[k] = v;
        var bad = names.Keys.Select(k => Encoding.UTF8.GetBytes(":" + k + "\"")).ToArray();
        var good = names.Keys.Select(k => Encoding.UTF8.GetBytes(":" + names[k] + "\"")).ToArray();
        _map = new Map(names, bad, good);
    }

    /// <summary>A plugin's name as the file in Data spells it.</summary>
    public static string Name(string name) => _map.Names.TryGetValue(name, out var file) ? file : name;

    /// <summary>A FormKey's text (<c>03AF7F:starfield.esm</c>) with its plugin spelled as the file in Data.</summary>
    public static string Key(string formKey)
    {
        var names = _map.Names;
        if (names.Count == 0) return formKey;
        int colon = formKey.IndexOf(':');
        return colon >= 0 && names.TryGetValue(formKey[(colon + 1)..], out var file) ? formKey[..(colon + 1)] + file : formKey;
    }

    /// <summary>JSON with each link's plugin spelled as the file in Data: the same bytes when none needs it.</summary>
    public static ReadOnlySpan<byte> Fix(ReadOnlySpan<byte> utf8)
    {
        var map = _map;
        byte[]? copy = null;
        for (int k = 0; k < map.Bad.Length; k++)
        {
            byte[] bad = map.Bad[k], good = map.Good[k];
            ReadOnlySpan<byte> rest = copy ?? utf8;
            for (int at = 0; ;)
            {
                int i = rest[at..].IndexOf(bad);
                if (i < 0) break;
                int s = at + i;
                // Only a whole link: a quote, six hex digits, the colon (a text that ends so is left as it is)
                if (IsLink(rest, s))
                {
                    copy ??= utf8.ToArray();
                    good.CopyTo(copy.AsSpan(s));
                    rest = copy;
                }
                at = s + bad.Length;
            }
        }
        return copy ?? utf8;
    }

    static bool IsLink(ReadOnlySpan<byte> json, int colon)
    {
        if (colon < 7 || json[colon - 7] != (byte)'"') return false;
        for (int j = colon - 6; j < colon; j++)
            if (!char.IsAsciiHexDigitUpper((char)json[j]) && !char.IsAsciiDigit((char)json[j])) return false;
        return true;
    }
}
