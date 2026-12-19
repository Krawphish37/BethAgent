using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

/// <summary>One plugin's strings files (.strings, .dlstrings, .ilstrings) of one language: number to text bytes.</summary>
sealed class StringsTables
{
    public int Files;
    readonly Dictionary<uint, byte[]>[] _tables = { new(), new(), new() };
    static readonly string[] Ext = { ".strings", ".dlstrings", ".ilstrings" };

    public static StringsTables Load(string folder, string plugin)
    {
        var t = new StringsTables();
        if (!Directory.Exists(folder)) return t;
        string stem = Path.GetFileNameWithoutExtension(plugin);
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            string fn = Path.GetFileName(file);
            int kind = Array.FindIndex(Ext, e => fn.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            if (kind < 0) continue;
            string bare = fn[..^Ext[kind].Length];
            if (!bare.Equals(stem + "_en", StringComparison.OrdinalIgnoreCase) && !bare.Equals(stem + "_english", StringComparison.OrdinalIgnoreCase)) continue;
            var d = File.ReadAllBytes(file);
            if (d.Length < 8) continue;
            t.Files++;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(d);
            long data = 8 + 8L * count;
            for (uint i = 0; i < count; i++)
            {
                uint id = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(8 + 8 * (int)i));
                long at = data + BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(12 + 8 * (int)i));
                if (at >= d.Length) continue;
                if (kind == 0) { int end = (int)at; while (end < d.Length && d[end] != 0) end++; t._tables[kind][id] = d[(int)at..end]; }
                else
                {
                    if (at + 4 > d.Length) continue;
                    long len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)at));
                    if (at + 4 + len > d.Length) continue;
                    var text = d.AsSpan((int)at + 4, (int)len);
                    while (text.Length > 0 && text[^1] == 0) text = text[..^1];
                    t._tables[kind][id] = text.ToArray();
                }
            }
        }
        return t;
    }

    bool SameText(uint a, StringsTables other, uint b, out bool known, out int kind)
    {
        known = false; kind = -1;
        for (int k = 0; k < 3; k++)
        {
            bool ha = _tables[k].TryGetValue(a, out var ta), hb = other._tables[k].TryGetValue(b, out var tb);
            if (ha || hb) known = true;
            if (ha && hb && ta.AsSpan().SequenceEqual(tb)) { kind = k; return true; }
        }
        // No text on either side under these numbers: an empty text can be written as 0
        return false;
    }

    public IEnumerable<string> TextsOf(uint id)
    {
        foreach (var t in _tables) if (t.TryGetValue(id, out var v) && v.Length > 0) yield return Encoding.Latin1.GetString(v);
    }
    public IEnumerable<string> AllTexts() => _tables.SelectMany(t => t.Values).Where(v => v.Length > 0).Select(v => Encoding.Latin1.GetString(v));
    bool Has(uint id) => _tables[0].ContainsKey(id) || _tables[1].ContainsKey(id) || _tables[2].ContainsKey(id);
    bool Empty(uint id) { for (int k = 0; k < 3; k++) if (_tables[k].TryGetValue(id, out var t)) return t.Length == 0; return id == 0; }

    /// <summary>True when every 4-byte value that differs (at 4-byte steps from the subrecord's start) is a text number
    /// on both sides and the two numbers hold the same text. fault: set when the values are text numbers and the
    /// texts differ or one is missing.</summary>
    public static bool OnlyRenumbered(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, StringsTables ta, StringsTables tb, out string? fault, List<(uint, uint, int)>? pairs = null)
    {
        fault = null;
        if (a.Length != b.Length || a.Length < 4) return false;
        bool anyText = false;
        for (int i = 0; i < a.Length; i += 4)
        {
            if (i + 4 > a.Length) { if (!a[i..].SequenceEqual(b[i..])) return false; break; }
            uint x = BinaryPrimitives.ReadUInt32LittleEndian(a[i..]), y = BinaryPrimitives.ReadUInt32LittleEndian(b[i..]);
            if (x == y) continue;
            if (ta.SameText(x, tb, y, out bool known, out int kind)) { anyText = true; pairs?.Add((x, y, kind)); continue; }
            if (ta.Empty(x) && tb.Empty(y) && (ta.Has(x) || tb.Has(y))) { anyText = true; continue; }
            if (known && ta.Has(x)) fault = $"text {x:X8} of the original is {(tb.Has(y) ? "another text" : "missing")} under {y:X8} in the copy";
            return false;
        }
        return anyText;
    }
}
