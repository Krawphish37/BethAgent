using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

readonly record struct Rec(uint Type, uint FormId, uint Flags, ulong Tail, int HeaderOffset, int DataOffset, int DataSize, int Occurrence, string Path)
{
    public ulong Key => FormId | ((ulong)Occurrence << 32) ;
}
readonly record struct Sub(uint Type, int Off, int Len);

sealed class PluginFile
{
    public readonly List<Rec> Records = new();
    public int Groups, EmptyGroups, MasterCount; public string? ParseError;
    public List<string> Masters = new(), TopGroups = new(); public List<int> RecsIn = new();
    public Dictionary<string, (int Pos, int Index)> GroupHeads = new();
    const uint GRUP = 0x50555247, XXXX = 0x58585858, MAST = 0x5453414D;

    public static string Sig(uint t)
    {
        Span<char> c = stackalloc char[4];
        for (int i = 0; i < 4; i++) { byte b = (byte)(t >> (8 * i)); c[i] = b >= 32 && b < 127 ? (char)b : '?'; }
        return new string(c);
    }

    public static PluginFile Parse(byte[] d, int headerLen)
    {
        var f = new PluginFile();
        var ends = new Stack<(long End, int Index, string Path)>();
        var holds = new List<int>(); // per group: how many records and groups it holds directly
        var recsIn = new List<int>(); // per group: how many records it holds at any depth
        var topIdx = new List<(string Label, int Index)>();
        var occ = new Dictionary<uint, int>();
        long pos = 0, n = d.Length; string path = "";
        try
        {
            while (pos + headerLen <= n)
            {
                while (ends.Count > 0 && pos >= ends.Peek().End) { ends.Pop(); path = ends.Count > 0 ? ends.Peek().Path : ""; }
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos));
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos + 4));
                if (type == GRUP)
                {
                    if (size < headerLen || pos + size > n) { f.ParseError = $"a group at {pos} has size {size}"; break; }
                    uint label = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos + 8));
                    int gtype = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan((int)pos + 12));
                    if (ends.Count > 0) holds[ends.Peek().Index]++;
                    f.Groups++; holds.Add(0); recsIn.Add(0);
                    // Type 0: the label is a record type. Other types: a FormID, a block number or a grid position
                    path = (ends.Count > 0 ? ends.Peek().Path + "/" : "") + (gtype == 0 ? Sig(label) : $"{gtype}:{label:X8}");
                    if (ends.Count == 0) topIdx.Add((path, holds.Count - 1));
                    f.GroupHeads.TryAdd(path, ((int)pos, holds.Count - 1));
                    ends.Push((pos + size, holds.Count - 1, path));
                    pos += headerLen;
                }
                else
                {
                    if (pos + headerLen + size > n) { f.ParseError = $"a {Sig(type)} record at {pos} has size {size}, past the end of the file"; break; }
                    uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos + 8));
                    uint formId = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos + 12));
                    ulong tail = headerLen >= 24 ? BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan((int)pos + 16)) : BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan((int)pos + 16));
                    occ.TryGetValue(formId, out int k); occ[formId] = k + 1;
                    if (ends.Count > 0) holds[ends.Peek().Index]++;
                    foreach (var e in ends) recsIn[e.Index]++;
                    f.Records.Add(new Rec(type, formId, flags, tail, (int)pos, (int)pos + headerLen, (int)size, k, path));
                    pos += headerLen + size;
                }
            }
            if (f.ParseError == null && pos != n) f.ParseError = $"{n - pos} bytes after the last record";
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { f.ParseError = $"the walk stopped at {pos}: {e.Message}"; }
        // A group is empty when no record sits in it at any depth (a group that holds only empty groups is empty too)
        f.EmptyGroups = recsIn.Count(h => h == 0); f.RecsIn = recsIn;
        f.TopGroups = topIdx.Where(t => recsIn[t.Index] > 0).Select(t => t.Label).ToList();
        if (f.Records.Count > 0)
        {
            var head = f.Records[0];
            var content = Content(d, head, out _);
            if (content != null)
            {
                bool comp = (head.Flags & 0x00040000) != 0;
                foreach (var s in Subs(content, comp ? 0 : head.DataOffset, comp ? content.Length : head.DataOffset + head.DataSize))
                    if (s.Type == MAST)
                    {
                        f.MasterCount++; int e = s.Off; while (e < s.Off + s.Len && content[e] != 0) e++;
                        f.Masters.Add(Encoding.Latin1.GetString(content, s.Off, e - s.Off));
                    }
            }
        }
        return f;
    }

    /// <summary>The bytes that hold the record's content: the file itself, or the unpacked content of a compressed record.</summary>
    public static byte[]? Content(byte[] d, Rec r, out string? error)
    {
        error = null;
        if ((r.Flags & 0x00040000) == 0) return d;
        if (r.DataSize < 4) { error = "compressed record shorter than 4 bytes"; return null; }
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(r.DataOffset));
        try
        {
            var result = new byte[size];
            using var z = new ZLibStream(new MemoryStream(d, r.DataOffset + 4, r.DataSize - 4, false), CompressionMode.Decompress);
            int got = 0;
            while (got < result.Length) { int k = z.Read(result, got, result.Length - got); if (k <= 0) break; got += k; }
            if (got != result.Length) { error = $"unpacked {got} of {size} bytes"; return null; }
            return result;
        }
        catch (Exception e) when (e is InvalidDataException or OverflowException or OutOfMemoryException) { error = e.Message; return null; }
    }

    public static List<Sub> Subs(byte[] d, int start, int end)
    {
        var list = new List<Sub>(); int pos = start; long big = -1;
        while (pos + 6 <= end)
        {
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos));
            int size = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(pos + 4));
            if (type == XXXX && size == 4 && pos + 10 <= end) { big = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos + 6)); pos += 10; continue; }
            long len = big >= 0 ? big : size; big = -1;
            if (pos + 6 + len > end) { list.Add(new Sub(0x3F3F3F3F, pos, end - pos)); return list; }
            list.Add(new Sub(type, pos + 6, (int)len)); pos += 6 + (int)len;
        }
        if (pos != end) list.Add(new Sub(0x3F3F3F3F, pos, end - pos));
        return list;
    }

    public static Dictionary<uint, List<Sub>> ByType(List<Sub> subs)
    {
        var map = new Dictionary<uint, List<Sub>>();
        foreach (var s in subs) { if (!map.TryGetValue(s.Type, out var l)) map[s.Type] = l = new List<Sub>(); l.Add(s); }
        return map;
    }

    public static byte[] Joined(byte[] d, List<Sub> subs)
    {
        var all = new byte[subs.Sum(s => (long)s.Len)]; int at = 0;
        foreach (var s in subs) { d.AsSpan(s.Off, s.Len).CopyTo(all.AsSpan(at)); at += s.Len; }
        return all;
    }

    public static bool SameOrder(List<Sub> a, List<Sub> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i].Type != b[i].Type) return false;
        return true;
    }

    public static string OrderText(List<Sub> a, List<Sub> b)
    {
        int i = 0; while (i < a.Count && i < b.Count && a[i].Type == b[i].Type) i++;
        string Part(List<Sub> l) => string.Join(" ", l.Skip(Math.Max(0, i - 1)).Take(6).Select(s => Sig(s.Type)));
        return $"from subrecord {i + 1}: {Part(a)} | {Part(b)}";
    }

    public static int FirstDiff(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) { int i = a.CommonPrefixLength(b); return i; }
    public static int DiffCount(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) { int n = 0; for (int i = 0; i < a.Length && i < b.Length; i++) if (a[i] != b[i]) n++; return n; }

    /// <summary>Two group paths that differ only in the top byte of a FormID label, both past the master count.</summary>
    public static int PathSameButForm(string a, string b, Func<uint, uint, int> sameForm)
    {
        var pa = a.Split('/'); var pb = b.Split('/');
        if (pa.Length != pb.Length) return 0;
        int kind = 0;
        for (int i = 0; i < pa.Length; i++)
        {
            if (pa[i] == pb[i]) continue;
            int ca = pa[i].IndexOf(':'), cb = pb[i].IndexOf(':');
            if (ca < 0 || cb < 0 || pa[i][..ca] != pb[i][..cb]) return 0;
            string la = pa[i][(ca + 1)..], lb = pb[i][(cb + 1)..];
            if (la.Length != 8 || lb.Length != 8) return 0;
            int how = sameForm(Convert.ToUInt32(la, 16), Convert.ToUInt32(lb, 16));
            if (how == 0) return 0;
            kind = Math.Max(kind, how == 3 ? 1 : how);
        }
        return kind;
    }

    /// <summary>Whether every difference between two subrecords is a FormID written another way. A difference is
    /// first tried as a record known under exactly these two numbers (at any byte position), then as a 4-byte value at
    /// a 4-byte step from the start. 0: no; 1: own record, other form; 2: a master's number changed with the list.</summary>
    public static int FormCompare(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, Func<uint, uint, int> sameForm, Dictionary<uint, uint> pairs, out int looseAt)
    {
        int kind = 0, i = 0, n = a.Length; looseAt = -1;
        while (i < n)
        {
            if (a[i] == b[i]) { i++; continue; }
            bool ok = false;
            if (pairs.Count > 0)
                for (int s = Math.Max(0, i - 3); s <= i && s + 4 <= n; s++)
                    if (pairs.TryGetValue(BinaryPrimitives.ReadUInt32LittleEndian(a[s..]), out uint v) && v == BinaryPrimitives.ReadUInt32LittleEndian(b[s..]))
                    { kind = Math.Max(kind, 1); i = s + 4; ok = true; break; }
            if (ok) continue;
            int w = i & ~3;
            int how = w + 4 <= n ? sameForm(BinaryPrimitives.ReadUInt32LittleEndian(a[w..]), BinaryPrimitives.ReadUInt32LittleEndian(b[w..])) : 0;
            // A changed master list renumbers FormIDs wherever they sit (script properties, texture lists): the
            // differing byte is then the top byte of a value that need not start at a 4-byte step
            // (or, for a small or medium master, one of the bytes below it)
            if (how == 0)
            {
                int at = -1;
                for (int s = Math.Max(0, i - 3); s <= i && s + 4 <= n && at < 0; s++)
                    if (sameForm(BinaryPrimitives.ReadUInt32LittleEndian(a[s..]), BinaryPrimitives.ReadUInt32LittleEndian(b[s..])) is 1 or 2) at = s;
                if (at >= 0) { kind = Math.Max(kind, sameForm(BinaryPrimitives.ReadUInt32LittleEndian(a[at..]), BinaryPrimitives.ReadUInt32LittleEndian(b[at..]))); i = at + 4; continue; }
            }
            if (how == 0) return 0;
            if (how == 3) { how = 1; if (looseAt < 0) looseAt = w; }
            kind = Math.Max(kind, how); i = w + 4;
        }
        return kind;
    }

    public static string Hex(ReadOnlySpan<byte> s, int around)
    {
        int from = Math.Max(0, Math.Min(around - 4, s.Length - 16)); int len = Math.Min(16, s.Length - from);
        return (from > 0 ? $"@{from} " : "") + Convert.ToHexString(s.Slice(from, len)) + (from + len < s.Length ? "…" : "");
    }
}
