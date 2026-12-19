// Each case is a made-up plugin, a copy of it with one thing changed, and what bethcopycheck has to say about that:
// the exact set of finding kinds and of left-out kinds. Runs in a few seconds; writes only under %TEMP%.
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;

string exe = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "bethcopycheck.exe");
string work = Path.Combine(Path.GetTempPath(), "bethcopycheck-tests", Environment.ProcessId.ToString());
int ok = 0, bad = 0;

// The plugin every case starts from: two masters, two weapons, a keyword, and a cell with a placed object
Node Wea(uint id = 0x02000801, uint flags = 0, params (string, byte[])[] subs) => R("WEAP", id, flags, subs.Length > 0 ? subs : new[] { ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5, 10)), ("ITEM", U(1)), ("ITEM", U(2)) });
Node Plain(Node? weapon = null, string[]? masters = null, uint headFlags = 0, Node? second = null) => File_(headFlags, masters ?? new[] { "A.esm", "B.esm" },
    G("KYWD", R("KYWD", 0x02000900, 0, ("EDID", Z("Key")))),
    G("WEAP", weapon ?? Wea(), second ?? R("WEAP", 0x01000805, 0, ("EDID", Z("Other")), ("NAME", U(0x01000805)))));

Case("the same file", Plain(), Plain(), "", "");
Case("a value changed", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5, 11)), ("ITEM", U(1)), ("ITEM", U(2)))), "SUBRECORD BYTES", "");
Case("a subrecord dropped", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("DATA", U(5, 10)), ("ITEM", U(1)), ("ITEM", U(2)))), "SUBRECORD MISSING IN COPY", "");
Case("one of two dropped", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5, 10)), ("ITEM", U(1)))), "FEWER SUBRECORDS IN COPY", "");
Case("a subrecord invented", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5, 10)), ("ITEM", U(1)), ("ITEM", U(2)), ("DESC", U(0)))), "SUBRECORD ONLY IN COPY", "");
Case("a subrecord cut short", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5)), ("ITEM", U(1)), ("ITEM", U(2)))), "SUBRECORD SIZE", "");
Case("repeated items swapped", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x02000900)), ("DATA", U(5, 10)), ("ITEM", U(2)), ("ITEM", U(1)))), "REPEATED ORDER", "");
Case("a record lost", Plain(), File_(0, new[] { "A.esm", "B.esm" }, G("KYWD", R("KYWD", 0x02000900, 0, ("EDID", Z("Key")))), G("WEAP", Wea())), "RECORD MISSING IN COPY", "");
Case("a flag lost", Plain(Wea(flags: 0x400)), Plain(), "RECORD FLAGS", "");
Case("groups in another order", Plain(), File_(0, new[] { "A.esm", "B.esm" }, G("WEAP", Wea(), R("WEAP", 0x01000805, 0, ("EDID", Z("Other")), ("NAME", U(0x01000805)))), G("KYWD", R("KYWD", 0x02000900, 0, ("EDID", Z("Key"))))), "GROUP ORDER", "");
Case("records in another order", Plain(), File_(0, new[] { "A.esm", "B.esm" }, G("KYWD", R("KYWD", 0x02000900, 0, ("EDID", Z("Key")))), G("WEAP", R("WEAP", 0x01000805, 0, ("EDID", Z("Other")), ("NAME", U(0x01000805))), Wea())), "RECORD ORDER", "");

// The kinds that are counted, not reported
Case("subrecords in another order", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("DATA", U(5, 10)), ("KWDA", U(0x02000900)), ("ITEM", U(1)), ("ITEM", U(2)))), "", "ORDER");
Case("  the same, --strict", Plain(), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("DATA", U(5, 10)), ("KWDA", U(0x02000900)), ("ITEM", U(1)), ("ITEM", U(2)))), "ORDER", "", "--strict");
Case("an empty group dropped", File_(0, new[] { "A.esm" }, G("WEAP", Wea(0x01000801)), G("ARMO")), File_(0, new[] { "A.esm" }, G("WEAP", Wea(0x01000801))), "", "EMPTY GROUP");
Case("a record unpacked", Plain(Wea(flags: 0x40000)), Plain(), "", "COMPRESSION");
Case("a deleted record emptied", Plain(Wea(flags: 0x20)), Plain(new Node("WEAP", 0x02000801, 0x20, Array.Empty<(string, byte[])>(), null)), "", "DELETED");
Case("own records under another top byte", Plain(Wea(0x05000801)), Plain(Wea(0x02000801)), "", "FORMID FORM");
Case("a value that only looks like that", Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("DATA", U(0x80000000)))), Plain(Wea(0x02000801, 0, ("EDID", Z("Gun")), ("DATA", U(0)))), "SUBRECORD BYTES", "");

// A master dropped: one finding, and the numbers that follow it are not findings
Case("a master dropped", Plain(second: R("WEAP", 0x01000805, 0, ("NAME", U(0x01000805)))),
    File_(0, new[] { "B.esm" }, G("KYWD", R("KYWD", 0x01000900, 0, ("EDID", Z("Key")))), G("WEAP", Wea(0x01000801, 0, ("EDID", Z("Gun")), ("KWDA", U(0x01000900)), ("DATA", U(5, 10)), ("ITEM", U(1)), ("ITEM", U(2))), R("WEAP", 0x00000805, 0, ("NAME", U(0x00000805))))), "MASTERS", "MASTER INDEX,ORDER");
// Starfield counts small masters (FE) and medium masters (FD) apart: only Big and Last take a top byte of their own
string sizes = Path.Combine(work, "sizes"); Directory.CreateDirectory(sizes);
foreach (var (m, f) in new[] { ("Big.esm", 0x1u), ("Small.esm", 0x101u), ("Small2.esm", 0x101u), ("Last.esm", 0x1u) }) File.WriteAllBytes(Path.Combine(sizes, m), File_(f, Array.Empty<string>()).Bytes());
Case("a small master dropped", File_(0, new[] { "Big.esm", "Small.esm", "Small2.esm", "Last.esm" }, G("WEAP", R("WEAP", 0x02000801, 0, ("NAME", U(0xFE001804))), R("WEAP", 0x01000805, 0, ("NAME", U(0x02000801))))),
    File_(0, new[] { "Big.esm", "Small2.esm", "Last.esm" }, G("WEAP", R("WEAP", 0x02000801, 0, ("NAME", U(0xFE000804))), R("WEAP", 0x01000805, 0, ("NAME", U(0x02000801))))), "MASTERS", "MASTER INDEX,ORDER", "--sizes", sizes);
Case("own records from the small form to the plain one", File_(0x101, new[] { "Big.esm" }, G("WEAP", R("WEAP", 0xFE000801, 0, ("NAME", U(0xFE000801))))),
    File_(0x101, new[] { "Big.esm" }, G("WEAP", R("WEAP", 0x01000801, 0, ("NAME", U(0x01000801))))), "", "FORMID FORM", "--sizes", sizes);

// Localized texts: numbers into strings files
string sa = Path.Combine(work, "sa"), sb = Path.Combine(work, "sb"), sc = Path.Combine(work, "sc"), sd = Path.Combine(work, "sd");
Strings(sa, (1, "Gun"), (2, "Cannon"), (3, "Old")); Strings(sb, (11, "Gun"), (12, "Cannon"), (13, "Old")); Strings(sc, (11, "Gun"), (12, "Wrong"), (13, "Old")); Strings(sd, (11, "Gun"), (12, "Cannon"), (14, "Gun"));
Node Loc(uint a, uint b) => File_(0x80, new[] { "A.esm" }, G("WEAP", R("WEAP", 0x01000801, 0, ("FULL", U(a))), R("WEAP", 0x01000802, 0, ("FULL", U(b)))));
Case("texts numbered anew", Loc(1, 2), Loc(11, 12), "STRINGS FILES", "STRING NUMBER", "--strings-a", sa, "--strings-b", sd);
Case("  with every text kept", Loc(1, 2), Loc(11, 12), "", "STRING NUMBER", "--strings-a", sa, "--strings-b", sb);
Case("a text changed", Loc(1, 2), Loc(11, 12), "STRINGS FILES,SUBRECORD BYTES", "STRING NUMBER", "--strings-a", sa, "--strings-b", sc);
Node Num(uint text, uint text2, uint number) => File_(0x80, new[] { "A.esm" }, G("WEAP", R("WEAP", 0x01000801, 0, ("FULL", U(text)), ("DESC", U(2))), R("WEAP", 0x01000802, 0, ("FULL", U(text2)))), G("SNDR", R("SNDR", 0x01000803, 0, ("FNAM", U(number)))));
Strings(Path.Combine(work, "se"), (11, "Gun"), (2, "Cannon"), (14, "Gun"), (13, "Old"));
// (the weapons' names are mostly numbers of their own, the sound's number is a name's too: the sound is the odd one)
Case("plain numbers read as texts", Num(1, 3, 1), Num(11, 13, 14), "TEXT NUMBER", "STRING NUMBER", "--strings-a", sa, "--strings-b", Path.Combine(work, "se"));

Console.WriteLine($"{(bad == 0 ? "PASS" : "FAIL")}: {ok} of {ok + bad} cases");
try { Directory.Delete(work, true); } catch (IOException) { }
return bad == 0 ? 0 : 1;

void Case(string what, Node original, Node copy, string findings, string leftOut, params string[] more)
{
    Directory.CreateDirectory(work);
    string a = Path.Combine(work, "Test.esm"), dir = Path.Combine(work, "copy"), tsv = Path.Combine(work, "out.tsv"); Directory.CreateDirectory(dir);
    string b = Path.Combine(dir, "Test.esm"); File.Delete(tsv);
    File.WriteAllBytes(a, original.Bytes()); File.WriteAllBytes(b, copy.Bytes());
    var start = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var x in new[] { a, b, "--tsv", tsv }.Concat(more)) start.ArgumentList.Add(x);
    using var p = Process.Start(start)!;
    var err = p.StandardError.ReadToEndAsync(); string text = p.StandardOutput.ReadToEnd(); p.WaitForExit();
    var rows = File.Exists(tsv) ? File.ReadAllLines(tsv).Skip(1).Select(l => l.Split('\t')).ToList() : new();
    string Kinds(string cls) => string.Join(",", rows.Where(r => r[1] == cls).Select(r => r[2]).Distinct().OrderBy(k => k, StringComparer.Ordinal));
    string f = Kinds("finding"), l = Kinds("left out");
    bool good = f == findings && l == leftOut && p.ExitCode == (findings == "" ? 0 : 1);
    if (good) { ok++; Console.WriteLine($"  ok    {what}"); return; }
    bad++;
    Console.WriteLine($"  WRONG {what}\n        expected findings [{findings}], left out [{leftOut}]\n        got      findings [{f}], left out [{l}], exit code {p.ExitCode}\n{text}{err.Result}");
    foreach (var r in rows) Console.WriteLine("        " + string.Join(" | ", r));
}

static Node R(string type, uint id, uint flags, params (string, byte[])[] subs) => new(type, id, flags, subs, null);
static Node G(string label, params Node[] inside) => new("GRUP", BinaryPrimitives.ReadUInt32LittleEndian(Encoding.Latin1.GetBytes(label)), 0, Array.Empty<(string, byte[])>(), inside);
static Node File_(uint flags, string[] masters, params Node[] groups) =>
    new("FILE", 0, 0, Array.Empty<(string, byte[])>(), new[] { R("TES4", 0, flags, new[] { ("HEDR", U(0x3F75C28F, 4, 0x900)) }.Concat(masters.SelectMany(m => new[] { ("MAST", Z(m)), ("DATA", U(0, 0)) })).ToArray()) }.Concat(groups).ToArray());
static byte[] Z(string s) => Encoding.Latin1.GetBytes(s + "\0");
static byte[] U(params uint[] v) { var b = new byte[4 * v.Length]; for (int i = 0; i < v.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4 * i), v[i]); return b; }
static void Strings(string folder, params (uint Id, string Text)[] texts)
{
    Directory.CreateDirectory(folder);
    var index = new MemoryStream(); var data = new MemoryStream();
    foreach (var (id, t) in texts) { index.Write(U(id, (uint)data.Length)); data.Write(Z(t)); }
    File.WriteAllBytes(Path.Combine(folder, "Test_en.strings"), U((uint)texts.Length, (uint)data.Length).Concat(index.ToArray()).Concat(data.ToArray()).ToArray());
}

/// <summary>A record, a group, or a whole file, and the bytes it makes (24-byte headers).</summary>
sealed record Node(string Type, uint Id, uint Flags, (string Type, byte[] Data)[] Subs, Node[]? Inside)
{
    static byte[] U(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); return b; }
    public byte[] Bytes()
    {
        var body = new MemoryStream();
        if (Inside != null) foreach (var n in Inside) body.Write(n.Bytes());
        foreach (var (t, d) in Subs) { body.Write(Encoding.Latin1.GetBytes(t)); body.Write(new[] { (byte)d.Length, (byte)(d.Length >> 8) }); body.Write(d); }
        var content = body.ToArray();
        if (Type == "FILE") return content;
        var o = new MemoryStream(); o.Write(Encoding.Latin1.GetBytes(Type));
        if (Type == "GRUP") { o.Write(U((uint)content.Length + 24)); o.Write(U(Id)); o.Write(new byte[12]); o.Write(content); return o.ToArray(); }
        if ((Flags & 0x40000) != 0)
        {
            var z = new MemoryStream(); z.Write(U((uint)content.Length));
            using (var c = new ZLibStream(z, CompressionLevel.Optimal, true)) c.Write(content);
            content = z.ToArray();
        }
        o.Write(U((uint)content.Length)); o.Write(U(Flags)); o.Write(U(Id)); o.Write(new byte[8]); o.Write(content);
        return o.ToArray();
    }
}
