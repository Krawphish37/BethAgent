using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

/// <summary>Which number a FormID gives each master: full ones by place, small ones under FE, medium ones under FD.</summary>
sealed class Numbering
{
    public List<string> Full = new(), Medium = new(), Small = new();
    public bool Sized;
    public static Numbering Of(List<string> masters, string? folder, out string? missing)
    {
        missing = null; var r = new Numbering();
        if (folder != null)
        {
            r.Sized = true;
            foreach (var m in masters)
            {
                string path = Path.Combine(folder, m);
                if (!File.Exists(path)) { missing = m; break; }
                var h = new byte[12]; using (var f = File.OpenRead(path)) f.ReadExactly(h);
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(8));
                ((flags & 0x100) != 0 ? r.Small : (flags & 0x400) != 0 ? r.Medium : r.Full).Add(m);
            }
            if (missing == null) return r;
            r = new Numbering();
        }
        r.Full.AddRange(masters); return r;
    }
    /// <summary>The part of a FormID that numbers the record inside its plugin.</summary>
    public static uint Obj(uint id) => (id >> 24) == 0xFE ? id & 0xFFF : (id >> 24) == 0xFD ? id & 0xFFFF : id & 0xFFFFFF;
    public bool Own(uint id)
    {
        uint t = id >> 24;
        if (Sized && t == 0xFE) return ((id >> 12) & 0xFFF) >= Small.Count;
        if (Sized && t == 0xFD) return ((id >> 16) & 0xFF) >= Medium.Count;
        return t >= Full.Count;
    }
    static int Carry(List<string> a, List<string> b, int i) => i < a.Count ? b.FindIndex(m => m.Equals(a[i], StringComparison.OrdinalIgnoreCase)) : i - a.Count + b.Count;
    /// <summary>The same record's number under the other master list; unchanged when the list no longer has its master.</summary>
    public uint To(Numbering o, uint id)
    {
        uint t = id >> 24;
        if (Sized && o.Sized && t == 0xFE) { int k = Carry(Small, o.Small, (int)((id >> 12) & 0xFFF)); return k is < 0 or > 0xFFF ? id : 0xFE000000 | ((uint)k << 12) | (id & 0xFFF); }
        if (Sized && o.Sized && t == 0xFD) { int k = Carry(Medium, o.Medium, (int)((id >> 16) & 0xFF)); return k is < 0 or > 0xFF ? id : 0xFD000000 | ((uint)k << 16) | (id & 0xFFFF); }
        int u = Carry(Full, o.Full, (int)t); return u is < 0 or > 255 ? id : ((uint)u << 24) | (id & 0xFFFFFF);
    }
}
