// A gendered text's absent half in a record's JSON (GAPS S254). The serializer writes a text that isn't there as an empty
// object where it writes each value whatever it is (a list's items, a gendered item's halves): in a list that keeps the
// other items' places, but a gendered item's halves have names, and "Female": {} read as a text of "{}" (an Oblivion
// faction rank with no FNAM, Faction 000CEA:Knights.esp). Here the half is left out, as every other absent field is;
// the reader gives an absent half as none (GenderedItem<string>(null, null)), so the record rebuilt from the JSON is the
// same. Only for the fields whose halves are texts, by Mutagen's own types: a half that is an object may be {} rightly.
// The same for a link's absent half, which the serializer writes as "" (a Skyrim armor addon's TextureSwapList, the hands'
// 000D6C with no NAM3: the column was an empty text where every other absent link is nothing; GAPS S270). A half that
// holds an empty link is "Null", and an empty text half of a text field stays.
using System.Reflection;
using System.Text;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Strings;

namespace BethAgent.Records;

public static class AbsentHalves
{
    /// <summary>The names of the game's gendered fields whose halves are texts (Rank's Name or Title, AssociationType's
    /// Title and ParentTitle, a Starfield armor addon's AltSkeleton).</summary>
    public static IReadOnlySet<string> TextFields { get; } = Fields(text: true);
    /// <summary>The names of those whose halves are anything else.</summary>
    public static IReadOnlySet<string> OtherFields { get; } = Fields(text: false);

    /// <summary>The names of the gendered fields whose halves are links.</summary>
    static readonly HashSet<string> LinkFields = typeof(GameMod).Assembly.GetTypes().Where(t => t.IsInterface && t.Name.EndsWith("Getter", StringComparison.Ordinal))
        .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        .Where(p => p.PropertyType is { IsGenericType: true } g && g.GetGenericTypeDefinition() == typeof(IGenderedItemGetter<>)
            && typeof(Mutagen.Bethesda.Plugins.IFormLinkGetter).IsAssignableFrom(g.GetGenericArguments()[0]))
        .Select(p => p.Name).Where(n => !TextFields.Contains(n)).ToHashSet(StringComparer.Ordinal);

    static HashSet<string> Fields(bool text) =>
        typeof(GameMod).Assembly.GetTypes().Where(t => t.IsInterface && t.Name.EndsWith("Getter", StringComparison.Ordinal))
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p.PropertyType is { IsGenericType: true } g && g.GetGenericTypeDefinition() == typeof(IGenderedItemGetter<>)
                && (g.GetGenericArguments()[0] == typeof(string) || typeof(ITranslatedStringGetter).IsAssignableFrom(g.GetGenericArguments()[0])) == text)
            .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

    static readonly byte[][] Halves = { "\"Male\": {}"u8.ToArray(), "\"Female\": {}"u8.ToArray() };
    static readonly byte[][] LinkHalves = { "\"Male\": \"\""u8.ToArray(), "\"Female\": \"\""u8.ToArray() };
    static readonly byte[][] Openers = TextFields.Select(n => Encoding.UTF8.GetBytes($"\"{n}\": {{")).ToArray();
    static readonly byte[][] LinkOpeners = LinkFields.Select(n => Encoding.UTF8.GetBytes($"\"{n}\": {{")).ToArray();
    static readonly (byte[] Half, byte[][] Openers)[] Cuts = Halves.Select(h => (h, Openers)).Concat(LinkOpeners.Length == 0 ? Array.Empty<(byte[], byte[][])>() : LinkHalves.Select(h => (h, LinkOpeners))).ToArray();

    /// <summary>The JSON with those halves left out: the same span when it has none. The serializer writes one field a
    /// line and escapes a text's quotes and line ends, so a line that is <c>"Female": {}</c> is that field.</summary>
    public static ReadOnlySpan<byte> Cut(ReadOnlySpan<byte> json)
    {
        List<(int From, int To)>? cuts = null;
        foreach (var (half, openers) in Cuts)
            for (int at = 0; ;)
            {
                int hit = json[at..].IndexOf(half);
                if (hit < 0) break;
                hit += at; at = hit + half.Length;
                int line = LineStart(json, hit), indent = hit - line;
                if (!Blank(json[line..hit])) continue;
                // The line that opens the field: the nearest one above that is indented less (a translated text's other
                // half takes several lines, all indented as much or more)
                int above = line;
                while (above > 0)
                {
                    above = LineStart(json, above - 1);
                    int own = json[above..].IndexOfAnyExcept((byte)' ');
                    if (own >= 0 && own < indent) break;
                }
                var opener = json[above..].TrimStart((byte)' ');
                bool text = false;
                foreach (byte[] o in openers) if (opener.StartsWith(o)) text = true;
                if (!text) continue;
                // With the comma that ties it to the other half: the one after it, or the one that ends the line above
                if (at < json.Length && json[at] == (byte)',') (cuts ??= new()).Add((hit, at + 1));
                else
                {
                    int end = line; while (end > 0 && json[end - 1] is (byte)'\n' or (byte)'\r') end--;
                    if (end > 0 && json[end - 1] == (byte)',') (cuts ??= new()).Add((end - 1, end));
                    (cuts ??= new()).Add((hit, at));
                }
            }
        if (cuts == null) return json;
        // (a comma both halves would take is one place: cut once)
        var result = new byte[json.Length];
        int n = 0, from = 0;
        foreach (var (f, t) in cuts.Distinct().OrderBy(c => c.From))
        {
            if (f < from) continue;
            json[from..f].CopyTo(result.AsSpan(n)); n += f - from; from = t;
        }
        json[from..].CopyTo(result.AsSpan(n)); n += json.Length - from;
        return result.AsSpan(0, n);
    }

    static int LineStart(ReadOnlySpan<byte> json, int at) => json[..at].LastIndexOf((byte)'\n') + 1;
    static bool Blank(ReadOnlySpan<byte> s) => s.IndexOfAnyExcept((byte)' ', (byte)'\r') < 0;
}
