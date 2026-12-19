// The tolerant comparison: a plugin against a copy that some Mutagen wrote, from the files' bytes alone. There is no
// Mutagen and no record definition in here, so it is the same program for every game and every Mutagen.
//   bethcopycheck <original> <copy> [--tsv <file>] [--name <plugin name>] [--header 24|20] [--strict]
//                 [--strings-a <folder>] [--strings-b <folder>] [--sizes <folder with the masters>]
// Exit code: 0 nothing to report, 1 findings, 64 wrong arguments.
// Records are matched by FormID, a record's subrecords by type (each type's own order kept). Every subrecord's bytes
// are compared. Six kinds of difference are counted but are not findings (the author's list, 2026-12-16):
//   ORDER          the subrecords of a record stand in another order, each type's own content the same
//   EMPTY GROUP    a group that holds nothing is in one file and not in the other
//   COMPRESSION    a record is compressed in one file and not in the other, or compressed to other bytes
//   FORMID FORM    a FormID is stored in another form that names the same record
//   DELETED        the leftover content of a record flagged deleted, and the texts only that content pointed at
//   STRING NUMBER  a localized text has another number, and the copy's strings files hold the same text under it
//                  (needs both sides' strings files). One number used by two fields is a finding, TEXT NUMBER: plain
//                  numbers read as texts look like that.
// A changed master list is one finding, MASTERS; the numbers that follow it are counted as MASTER INDEX.
// Everything else is a finding. --strict turns what is left out into findings too.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;

if (args.Length < 2) { Console.Error.WriteLine("usage: bethcopycheck <original> <copy> [--tsv <file>] [--name <name>] [--header 24|20] [--strict]"); return 64; }
string origPath = args[0], copyPath = args[1];
string? tsv = null; string name = Path.GetFileName(origPath); int headerLen = 24; bool strict = false;
string? stringsA = null, stringsB = null, sizes = null;
for (int i = 2; i < args.Length; i++)
{
    if (args[i] == "--tsv") tsv = args[++i];
    else if (args[i] == "--name") name = args[++i];
    else if (args[i] == "--header") headerLen = int.Parse(args[++i]);
    else if (args[i] == "--strict") strict = true;
    else if (args[i] == "--strings-a") stringsA = args[++i];
    else if (args[i] == "--strings-b") stringsB = args[++i];
    else if (args[i] == "--sizes") sizes = args[++i];
}
var clock = System.Diagnostics.Stopwatch.StartNew();
byte[] A = File.ReadAllBytes(origPath), B = File.ReadAllBytes(copyPath);
var fa = PluginFile.Parse(A, headerLen);
var fb = PluginFile.Parse(B, headerLen);
// How FormIDs count the masters. In most games: by place in the list. In a game with size classes (Starfield) the
// small and medium masters are counted apart, under FE and FD; --sizes <folder with the masters> reads each one's class.
var na = Numbering.Of(fa.Masters, sizes, out string? sizesMissing); var nb = Numbering.Of(fb.Masters, sizes, out string? missingB);
sizesMissing ??= missingB;
int masters = na.Full.Count, mastersB = nb.Full.Count;
var ownIds = new HashSet<uint>();
foreach (var r in fa.Records) if (na.Own(r.FormId)) ownIds.Add(r.FormId & 0xFFFFFF);
var ownObj = new HashSet<uint>();
foreach (var r in fa.Records) if (na.Own(r.FormId)) ownObj.Add(Numbering.Obj(r.FormId));
// The copy's master list can differ (a master nothing points at dropped): every number is carried over by master name
bool mastersSame = fa.Masters.SequenceEqual(fb.Masters, StringComparer.OrdinalIgnoreCase);
uint TrA(uint id) => na.To(nb, id);
// Records matched under two forms of their own FormID: original form -> copy form. A link written x in the original
// and y in the copy is the same link when a record of this plugin is known under exactly those two numbers.
var formPairs = new Dictionary<uint, uint>();
// 0: not the same FormID; 1: this plugin's own record numbered another way; 2: a master's number, changed with the list
int SameForm(uint x, uint y)
{
    if (formPairs.TryGetValue(x, out uint v) && v == y) return 1;
    uint low = x & 0xFFFFFF;
    if (low == 0) return 0;
    if (!mastersSame && TrA(x) == y) return 2;
    // A link to one of this plugin's own records, in the small or medium form on one side and the plain form on the
    // other, also when the record itself stands under the other form: all four bytes have to agree with that
    if (na.Sized && nb.Sized && ((x >> 24) is 0xFD or 0xFE) != ((y >> 24) is 0xFD or 0xFE) && na.Own(x) && nb.Own(y)
        && ((x >> 24) is 0xFD or 0xFE || (x >> 24) == masters) && ((y >> 24) is 0xFD or 0xFE || (y >> 24) == mastersB)
        && Numbering.Obj(x) == Numbering.Obj(y) && ownObj.Contains(Numbering.Obj(x))) return 1;
    if (low != (y & 0xFFFFFF)) return 0;
    uint tx = x >> 24, ty = y >> 24;
    // Without a matched record to go by: both past the masters, one of them the plain form, and the number is a
    // record this plugin holds, 000800 or higher (lower numbers are the game's built-in forms, and small values in
    // front of a padding byte look just like them)
    if (na.Own(x) && nb.Own(y) && (tx == masters || ty == mastersB) && low >= 0x800 && ownIds.Contains(low)) return 3;
    return 0;
}
// Differences passed by that last, looser rule wait here per field (record type, subrecord type, offset). A field
// where the same kind of difference also fails the rule is not a FormID field (padding after small numbers looks
// like one now and then): all of that field's differences are then findings.
// Every "same text, new number" that was left out: field, original number, copy number -> lowest FormID seen
// (a number belongs to one of the three strings files: Kind)
var renumbered = new ConcurrentDictionary<(string Rec, string Sub, int Kind, uint X, uint Y), uint>();
var deletedTexts = new ConcurrentDictionary<string, byte>();
var pendingForm = new ConcurrentDictionary<(string Rec, string Sub, int At), Tally>();
var failedAt = new ConcurrentDictionary<(string Rec, string Sub, int At), int>();
// A localized plugin's texts are numbers into its strings files. A Mutagen that numbers them anew writes new files
// beside its copy: with both sides' files (--strings-a, --strings-b) a number that changed is followed to its text.
bool localized = fa.Records.Count > 0 && (fa.Records[0].Flags & 0x80) != 0;
StringsTables? textA = localized && stringsA != null ? StringsTables.Load(stringsA, name) : null;
StringsTables? textB = localized && stringsB != null ? StringsTables.Load(stringsB, name) : null;
bool texts = textA != null && textB != null && textA.Files > 0;

var findings = new ConcurrentDictionary<(string Kind, string Rec, string Sub), Tally>();
var ignored = new ConcurrentDictionary<(string Kind, string Rec, string Sub), Tally>();
void Note(bool isIgnored, string kind, string rec, string sub, uint formId, string detail)
{
    var bag = isIgnored && !strict ? ignored : findings;
    bag.GetOrAdd((kind, rec, sub), _ => new Tally()).Add(formId, detail);
}

if (fa.ParseError != null) Note(false, "ORIGINAL NOT READABLE", "", "", 0, fa.ParseError);
if (fb.ParseError != null) Note(false, "COPY NOT READABLE", "", "", 0, fb.ParseError);
if (!mastersSame) Note(false, "MASTERS", "", "", 0, $"the master list changed | {string.Join(", ", fa.Masters)} | {string.Join(", ", fb.Masters)}");

if (!mastersSame && sizesMissing != null) Console.WriteLine($"  note: {sizesMissing} is not in the --sizes folder, so every master is counted by its place in the list");

// ---- Match the records by FormID (the n-th record of a FormID with the n-th), then by the FormID's other form
var byKey = new Dictionary<ulong, int>(fb.Records.Count);
for (int i = 0; i < fb.Records.Count; i++) byKey[fb.Records[i].Key] = i;
var matchOf = new int[fa.Records.Count];
var taken = new bool[fb.Records.Count];
var unmatchedA = new List<int>();
for (int i = 0; i < fa.Records.Count; i++)
{
    ulong keyA = mastersSame ? fa.Records[i].Key : TrA(fa.Records[i].FormId) | ((ulong)fa.Records[i].Occurrence << 32);
    if (byKey.TryGetValue(keyA, out int j)) { matchOf[i] = j; taken[j] = true; }
    else { matchOf[i] = -1; unmatchedA.Add(i); }
}
if (unmatchedA.Count > 0)
{
    // A record whose own FormID was written in another form: the same low three bytes, both top bytes past the masters
    var loose = new Dictionary<(uint Low, uint Type, int Occ), int>();
    var occ = new Dictionary<(uint, uint), int>();
    for (int j = 0; j < fb.Records.Count; j++)
    {
        if (taken[j]) continue;
        var r = fb.Records[j];
        if (!nb.Own(r.FormId)) continue;
        var k = (r.FormId & 0xFFFFFF, r.Type);
        occ.TryGetValue(k, out int n); occ[k] = n + 1;
        loose[(k.Item1, k.Type, n)] = j;
    }
    occ.Clear();
    foreach (int i in unmatchedA)
    {
        var r = fa.Records[i];
        if (!na.Own(r.FormId)) continue;
        var k = (r.FormId & 0xFFFFFF, r.Type);
        occ.TryGetValue(k, out int n); occ[k] = n + 1;
        if (loose.TryGetValue((k.Item1, k.Type, n), out int j) && !taken[j])
        {
            matchOf[i] = j; taken[j] = true; formPairs[r.FormId] = fb.Records[j].FormId;
            Note(true, "FORMID FORM", PluginFile.Sig(r.Type), "(record's own FormID)", r.FormId, $"stored {r.FormId:X8}, written {fb.Records[j].FormId:X8}");
        }
    }
    // The same record under a small or medium plugin's own form (FE xxx yyy, FD xx yyyy) on one side and the plain
    // form on the other: the part that numbers the record is the same
    Func<uint, uint> obj = id => (id >> 24) == 0xFE ? id & 0xFFF : (id >> 24) == 0xFD ? id & 0xFFFF : id & 0xFFFFFF;
    var loose2 = new Dictionary<(uint, uint, int), int>(); occ.Clear();
    for (int j = 0; j < fb.Records.Count; j++)
    {
        if (taken[j]) continue;
        var r = fb.Records[j]; var k = (obj(r.FormId), r.Type);
        occ.TryGetValue(k, out int n); occ[k] = n + 1; loose2[(k.Item1, k.Item2, n)] = j;
    }
    occ.Clear();
    foreach (int i in unmatchedA)
    {
        if (matchOf[i] >= 0) continue;
        var r = fa.Records[i]; var k = (obj(r.FormId), r.Type);
        occ.TryGetValue(k, out int n); occ[k] = n + 1;
        if (!loose2.TryGetValue((k.Item1, k.Item2, n), out int j) || taken[j]) continue;
        uint ta = r.FormId >> 24, tb = fb.Records[j].FormId >> 24;
        if ((ta is 0xFD or 0xFE) == (tb is 0xFD or 0xFE)) continue;
        matchOf[i] = j; taken[j] = true; formPairs[r.FormId] = fb.Records[j].FormId;
        Note(true, "FORMID FORM", PluginFile.Sig(r.Type), "(record's own FormID)", r.FormId, $"stored {r.FormId:X8}, written {fb.Records[j].FormId:X8} (a small plugin's form against the plain form)");
    }
}
for (int i = 0; i < fa.Records.Count; i++)
    if (matchOf[i] < 0) Note(false, "RECORD MISSING IN COPY", PluginFile.Sig(fa.Records[i].Type), "", fa.Records[i].FormId, $"{fa.Records[i].DataSize} bytes of content, in {fa.Records[i].Path}");
for (int j = 0; j < fb.Records.Count; j++)
    if (!taken[j]) Note(false, "RECORD ONLY IN COPY", PluginFile.Sig(fb.Records[j].Type), "", fb.Records[j].FormId, $"{fb.Records[j].DataSize} bytes of content, in {fb.Records[j].Path}");

// ---- The order of the top-level groups, and of the records inside each of them
{
    var common = new HashSet<string>(fa.TopGroups); common.IntersectWith(fb.TopGroups);
    var oa = fa.TopGroups.Where(common.Contains).Distinct().ToList(); var ob = fb.TopGroups.Where(common.Contains).Distinct().ToList();
    for (int k = 0; k < Math.Min(oa.Count, ob.Count); k++)
        if (oa[k] != ob[k])
        {
            Note(false, "GROUP ORDER", oa[k], "", 0, $"top-level group #{k + 1}: {oa[k]} in the original, {ob[k]} in the copy | {string.Join(' ', oa)} | {string.Join(' ', ob)}");
            break;
        }
    var last = new Dictionary<string, int>(); var moved = new Dictionary<string, (int N, uint First, string Type)>();
    for (int i = 0; i < fa.Records.Count; i++)
    {
        int j = matchOf[i];
        if (j < 0) continue;
        string p = fa.Records[i].Path; int cut = p.IndexOf('/'); string top = cut < 0 ? p : p[..cut];
        if (last.TryGetValue(top, out int l) && j < l)
        {
            moved.TryGetValue(top, out var m);
            moved[top] = m.N == 0 ? (1, fa.Records[i].FormId, PluginFile.Sig(fa.Records[i].Type)) : (m.N + 1, m.First, m.Type);
        }
        else last[top] = j;
    }
    foreach (var (top, m) in moved)
        Note(false, "RECORD ORDER", top, "", m.First, $"{m.N:N0} records of the {top} group stand before a record they followed in the original; the first is a {m.Type}");
}

// ---- Groups: how many hold a record, how many hold none, and the header of each that both files have
if (fa.Groups - fa.EmptyGroups != fb.Groups - fb.EmptyGroups)
    Note(false, "GROUPS", "", "", 0, $"groups that hold a record: {fa.Groups - fa.EmptyGroups:N0} in the original, {fb.Groups - fb.EmptyGroups:N0} in the copy");
if (fa.EmptyGroups != fb.EmptyGroups)
    Note(true, "EMPTY GROUP", "", "", 0, $"groups that hold no record: {fa.EmptyGroups:N0} in the original, {fb.EmptyGroups:N0} in the copy");
foreach (var (path, ga) in fa.GroupHeads)
{
    if (fa.RecsIn[ga.Index] == 0 || !fb.GroupHeads.TryGetValue(path, out var gb)) continue;
    var ha = A.AsSpan(ga.Pos + 16, headerLen - 16); var hb = B.AsSpan(gb.Pos + 16, headerLen - 16);
    if (ha.SequenceEqual(hb)) continue;
    int cut = path.IndexOf('/');
    Note(false, "GROUP HEADER", cut < 0 ? path : path[..cut], "", 0, $"{path}: stamp {Convert.ToHexString(ha)} in the original, {Convert.ToHexString(hb)} in the copy");
}

// ---- Record by record
long identical = 0, compared = 0;
Parallel.For(0, fa.Records.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount - 2) }, i =>
{
    int j = matchOf[i];
    if (j < 0) return;
    var ra = fa.Records[i]; var rb = fb.Records[j];
    Interlocked.Increment(ref compared);
    string rec = PluginFile.Sig(ra.Type);
    if (ra.Type != rb.Type) { Note(false, "RECORD TYPE", rec, "", ra.FormId, $"{rec} in the original, {PluginFile.Sig(rb.Type)} in the copy"); return; }
    var sa = A.AsSpan(ra.DataOffset, ra.DataSize); var sb = B.AsSpan(rb.DataOffset, rb.DataSize);
    bool headerSame = A.AsSpan(ra.HeaderOffset + 8, headerLen - 8).SequenceEqual(B.AsSpan(rb.HeaderOffset + 8, headerLen - 8));
    if (headerSame && sa.SequenceEqual(sb) && ra.Path == rb.Path) { Interlocked.Increment(ref identical); return; }

    const uint Compressed = 0x00040000, Deleted = 0x00000020;
    if (((ra.Flags ^ rb.Flags) & ~Compressed) != 0)
        Note(false, "RECORD FLAGS", rec, "", ra.FormId, $"flags {ra.Flags:X8} in the original, {rb.Flags:X8} in the copy (bits {(ra.Flags ^ rb.Flags) & ~Compressed:X8})");
    if (ra.Tail != rb.Tail)
        Note(false, "RECORD HEADER", rec, "", ra.FormId, $"version control and form version {ra.Tail:X16} in the original, {rb.Tail:X16} in the copy");
    if (ra.Path != rb.Path)
    {
        int how = PluginFile.PathSameButForm(ra.Path, rb.Path, SameForm);
        if (how > 0) Note(true, how == 2 ? "MASTER INDEX" : "FORMID FORM", rec, "(group label)", ra.FormId, $"{ra.Path} | {rb.Path}");
        else Note(false, "RECORD IN ANOTHER GROUP", rec, "", ra.FormId, $"{ra.Path} | {rb.Path}");
    }

    byte[]? ca = PluginFile.Content(A, ra, out string? ea), cb = PluginFile.Content(B, rb, out string? eb);
    if (ca == null) { Note(false, "ORIGINAL RECORD NOT READABLE", rec, "", ra.FormId, ea ?? ""); return; }
    if (cb == null) { Note(false, "COPY RECORD NOT READABLE", rec, "", ra.FormId, eb ?? ""); return; }
    bool compA = (ra.Flags & Compressed) != 0, compB = (rb.Flags & Compressed) != 0;
    int offA = compA ? 0 : ra.DataOffset, offB = compB ? 0 : rb.DataOffset;
    int lenA = compA ? ca.Length : ra.DataSize, lenB = compB ? cb.Length : rb.DataSize;
    var xa = ca.AsSpan(offA, lenA); var xb = cb.AsSpan(offB, lenB);
    bool contentSame = xa.SequenceEqual(xb);
    if (compA != compB) Note(true, "COMPRESSION", rec, "", ra.FormId, compA ? "compressed in the original, not in the copy" : "compressed in the copy, not in the original");
    else if (compA && contentSame && !sa.SequenceEqual(sb)) Note(true, "COMPRESSION", rec, "", ra.FormId, "same content, compressed to other bytes");
    if (contentSame) return;
    if ((ra.Flags & Deleted) != 0)
    {
        Note(true, "DELETED", rec, "", ra.FormId, $"deleted record: {lenA} bytes of leftover content in the original, {lenB} in the copy");
        // The texts that leftover content points at (4-byte subrecords holding a text number): a Mutagen that drops
        // the content has no use left for them, so their absence from the copy's strings files is the same fact
        if (texts)
            foreach (var s in PluginFile.Subs(ca, offA, offA + lenA))
                if (s.Len == 4)
                    foreach (var t in textA!.TextsOf(BinaryPrimitives.ReadUInt32LittleEndian(ca.AsSpan(s.Off)))) deletedTexts.TryAdd(t, 0);
        return;
    }

    var subsA = PluginFile.Subs(ca, offA, offA + lenA); var subsB = PluginFile.Subs(cb, offB, offB + lenB);
    var groupsA = PluginFile.ByType(subsA); var groupsB = PluginFile.ByType(subsB);
    bool any = false, leftOut = false;
    foreach (var (type, la) in groupsA)
    {
        string sub = PluginFile.Sig(type);
        // The header's own list of masters: a changed list is reported once, as MASTERS
        if (!mastersSame && rec == "TES4" && (sub == "MAST" || sub == "DATA")) { leftOut = true; continue; }
        groupsB.TryGetValue(type, out var lb);
        int nb = lb?.Count ?? 0;
        if (la.Count != nb)
        {
            any = true;
            Note(false, nb == 0 ? "SUBRECORD MISSING IN COPY" : nb < la.Count ? "FEWER SUBRECORDS IN COPY" : "MORE SUBRECORDS IN COPY", rec, sub, ra.FormId,
                $"{la.Count} in the original ({la.Sum(s => (long)s.Len)} bytes), {nb} in the copy ({lb?.Sum(s => (long)s.Len) ?? 0} bytes)");
            // Their content is compared too when the total bytes are the same (a list cut into pieces differently)
            if (nb == 0 || PluginFile.Joined(ca, la).AsSpan().SequenceEqual(PluginFile.Joined(cb, lb!))) continue;
        }
        if (la.Count == nb && nb > 1)
        {
            // The same subrecords of this type in another order (order among repeated items can carry meaning)
            int firstMoved = -1; var ha = new (int, int)[nb]; var hb = new (int, int)[nb];
            for (int k = 0; k < nb; k++)
            {
                var pa = ca.AsSpan(la[k].Off, la[k].Len); var pb = cb.AsSpan(lb![k].Off, lb[k].Len);
                if (firstMoved < 0 && !pa.SequenceEqual(pb)) firstMoved = k;
                var x = new HashCode(); x.AddBytes(pa); ha[k] = (pa.Length, x.ToHashCode());
                var y = new HashCode(); y.AddBytes(pb); hb[k] = (pb.Length, y.ToHashCode());
            }
            if (firstMoved >= 0)
            {
                Array.Sort(ha); Array.Sort(hb);
                if (ha.AsSpan().SequenceEqual(hb))
                {
                    any = true;
                    Note(false, "REPEATED ORDER", rec, sub, ra.FormId, $"the same {nb} {sub} subrecords in another order, from #{firstMoved + 1}");
                    continue;
                }
            }
        }
        for (int k = 0; k < Math.Min(la.Count, nb); k++)
        {
            var pa = ca.AsSpan(la[k].Off, la[k].Len); var pb = cb.AsSpan(lb![k].Off, lb[k].Len);
            if (pa.SequenceEqual(pb)) continue;
            if (pa.Length != pb.Length)
            {
                any = true;
                Note(false, "SUBRECORD SIZE", rec, sub, ra.FormId, $"#{k + 1}: {pa.Length} bytes in the original, {pb.Length} in the copy | {PluginFile.Hex(pa, 0)} | {PluginFile.Hex(pb, 0)}");
                continue;
            }
            string? textFault = null; var textPairs = texts ? new List<(uint, uint, int)>() : null;
            if (texts && StringsTables.OnlyRenumbered(pa, pb, textA!, textB!, out textFault, textPairs))
                { leftOut = true; foreach (var (x, y, kind) in textPairs!) renumbered.AddOrUpdate((rec, sub, kind, x, y), ra.FormId, (_, f) => Math.Min(f, ra.FormId)); Note(true, "STRING NUMBER", rec, sub, ra.FormId, $"#{k + 1}: the same text under another number | {PluginFile.Hex(pa, PluginFile.FirstDiff(pa, pb))} | {PluginFile.Hex(pb, PluginFile.FirstDiff(pa, pb))}"); }
            else if (PluginFile.FormCompare(pa, pb, SameForm, formPairs, out int looseAt) is int how && how > 0 && looseAt >= 0)
            {
                leftOut = true; int d = PluginFile.FirstDiff(pa, pb);
                pendingForm.GetOrAdd((rec, sub, looseAt), _ => new Tally()).Add(ra.FormId, $"#{k + 1}: a FormID's top byte differs at {looseAt + 3}; taken as this plugin's own record numbered another way | {PluginFile.Hex(pa, d)} | {PluginFile.Hex(pb, d)}");
            }
            else if (how > 0)
            {
                leftOut = true; int d = PluginFile.FirstDiff(pa, pb);
                Note(true, how == 2 ? "MASTER INDEX" : "FORMID FORM", rec, sub, ra.FormId, $"#{k + 1}: {(how == 2 ? "a master's number, changed with the master list" : "this plugin's own record, numbered another way")} | {PluginFile.Hex(pa, d)} | {PluginFile.Hex(pb, d)}");
            }
            else
            {
                any = true;
                int d = PluginFile.FirstDiff(pa, pb);
                failedAt.AddOrUpdate((rec, sub, d & ~3), 1, (_, c) => c + 1);
                // A number that is a text number on the original's side is not called a text: only the definitions know
                Note(false, "SUBRECORD BYTES", rec, sub, ra.FormId, $"#{k + 1}: {pa.Length} bytes, {PluginFile.DiffCount(pa, pb)} differ, first at {d} | {PluginFile.Hex(pa, d)} | {PluginFile.Hex(pb, d)}{(textFault != null ? " | if these are text numbers: " + textFault : "")}");
            }
        }
    }
    foreach (var (type, lb) in groupsB)
        if (!groupsA.ContainsKey(type))
        {
            any = true;
            Note(false, "SUBRECORD ONLY IN COPY", rec, PluginFile.Sig(type), ra.FormId, $"{lb.Count} in the copy ({lb.Sum(s => (long)s.Len)} bytes) | {PluginFile.Hex(cb.AsSpan(lb[0].Off, lb[0].Len), 0)}");
        }
    if (!any && !PluginFile.SameOrder(subsA, subsB)) Note(true, "ORDER", rec, "", ra.FormId, PluginFile.OrderText(subsA, subsB));
    // Nothing above explains it: the same subrecords in the same order with the same content, and other bytes all the
    // same (a subrecord's size written another way, bytes after the last subrecord)
    else if (!any && !leftOut) Note(false, "RECORD BYTES", rec, "", ra.FormId, $"{lenA} bytes of content in the original, {lenB} in the copy, the subrecords the same: the difference is in how they are framed");
});

// ---- The differences that waited for their field's verdict
foreach (var (key, tally) in pendingForm)
{
    bool notAFormId = failedAt.ContainsKey(key);
    var bag = notAFormId || strict ? findings : ignored;
    bag.GetOrAdd((notAFormId ? "SUBRECORD BYTES" : "FORMID FORM", key.Rec, key.Sub), _ => new Tally()).Merge(tally);
}

// ---- Text numbers. A Mutagen that renumbers gives every text field its own new number, and no two fields share a
// number in the original. A field of plain numbers that a Mutagen reads as texts breaks that: its few small numbers
// are also real text numbers of other fields. Such a field is a finding, not a left-out renumbering.
{
    var fieldsOf = renumbered.Keys.GroupBy(k => (k.Kind, k.X)).ToDictionary(g => g.Key, g => g.Select(k => (k.Rec, k.Sub)).Distinct().ToList());
    var byField = renumbered.Keys.GroupBy(k => (k.Rec, k.Sub)).ToDictionary(g => g.Key, g => g.ToList());
    double Share((string Rec, string Sub) f) { var xs = byField[f].Select(k => (k.Kind, k.X)).Distinct().ToList(); return xs.Count(x => fieldsOf[x].Count > 1) / (double)xs.Count; }
    foreach (var (f, list) in byField)
    {
        var shared = list.Select(k => (k.Kind, k.X)).Distinct().Where(x => fieldsOf[x].Count > 1).ToHashSet();
        if (shared.Count == 0) continue;
        double mine = Share(f);
        var others = shared.SelectMany(x => fieldsOf[x]).Where(o => o != f).Distinct().ToList();
        if (others.Any(o => Share(o) > mine)) continue;   // the other field is the odd one out
        var hits = list.Where(k => shared.Contains((k.Kind, k.X))).ToList();
        var t = findings.GetOrAdd(("TEXT NUMBER", f.Rec, f.Sub), _ => new Tally());
        foreach (var k in hits)
            t.Add(renumbered[k], $"{hits.Count:N0} values from {shared.Count:N0} numbers that {string.Join(", ", others.Select(o => o.Rec + " " + o.Sub).Take(4))} also use: either two fields share a text, or this field holds plain numbers that were read as texts | {k.X:X8} | {k.Y:X8}");
        if (mine == 1.0) ignored.TryRemove(("STRING NUMBER", f.Rec, f.Sub), out _);
    }
}

// ---- The strings files themselves, when the copy came with its own: every text of one side should be in the other
if (texts && textB!.Files > 0)
{
    var inA = textA!.AllTexts().ToHashSet(); var inB = textB.AllTexts().ToHashSet();
    void Side(HashSet<string> one, HashSet<string> other, string what)
    {
        var only = one.Where(x => !other.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (ReferenceEquals(one, inA))
        {
            var gone = only.Where(deletedTexts.ContainsKey).ToList();
            if (gone.Count > 0)
            {
                string first = gone[0].Length > 60 ? gone[0][..60] + "…" : gone[0];
                (strict ? findings : ignored).GetOrAdd(("DELETED", "", "(texts of deleted records)"), _ => new Tally { Count = gone.Count, Detail = $"{gone.Count:N0} texts that only deleted records' leftover content pointed at are not in the copy's strings files, e.g. \"{first.Replace('\n', ' ').Replace('\r', ' ')}\"" });
                only = only.Where(x => !deletedTexts.ContainsKey(x)).ToList();
            }
        }
        if (only.Count == 0) return;
        string sample = only[0].Length > 60 ? only[0][..60] + "…" : only[0];
        findings.GetOrAdd(("STRINGS FILES", "", what), _ => new Tally { Count = only.Count, Detail = $"{only.Count:N0} texts are {what} ({one.Count:N0} texts against {other.Count:N0}), e.g. \"{sample.Replace('\n', ' ').Replace('\r', ' ')}\"" });
    }
    Side(inA, inB, "only in the original's strings files");
    Side(inB, inA, "only in the copy's strings files");
}

// ---- The answer
long nf = findings.Values.Sum(t => t.Count), ni = ignored.Values.Sum(t => t.Count);
if (localized && !texts) Console.WriteLine($"  note: {name} is localized and {(textA == null || textA.Files == 0 ? "the original's" : "the copy's")} strings files were not given or not found: text numbers are compared as numbers");
Console.WriteLine($"{name}: {(nf == 0 ? "NOTHING TO REPORT" : $"{nf:N0} FINDINGS in {findings.Count:N0} kinds")}. {fa.Records.Count:N0} records in the original, {fb.Records.Count:N0} in the copy; {identical:N0} of {compared:N0} matched records are the same bytes. Left out by the rules: {ni:N0}. {clock.Elapsed.TotalSeconds:F1} s");
foreach (var g in ignored.GroupBy(k => k.Key.Kind).OrderBy(g => g.Key))
    Console.WriteLine($"  left out, {g.Key}: {g.Sum(x => x.Value.Count):N0}");
foreach (var g in findings.GroupBy(k => k.Key.Kind).OrderByDescending(g => g.Sum(x => x.Value.Count)))
    Console.WriteLine($"  finding, {g.Key}: {g.Sum(x => x.Value.Count):N0} in {g.Count():N0} record/subrecord types");
if (tsv != null)
{
    bool fresh = !File.Exists(tsv);
    using var w = new StreamWriter(tsv, append: true, new UTF8Encoding(false));
    if (fresh) w.WriteLine("Plugin\tClass\tKind\tRecord\tSubrecord\tCount\tExamples\tDetail");
    foreach (var (bag, cls) in new[] { (findings, "finding"), (ignored, "left out") })
        foreach (var kv in bag.OrderBy(k => k.Key.Kind).ThenBy(k => k.Key.Rec).ThenBy(k => k.Key.Sub))
            w.WriteLine($"{name}\t{cls}\t{kv.Key.Kind}\t{kv.Key.Rec}\t{kv.Key.Sub}\t{kv.Value.Count}\t{kv.Value.ExampleText()}\t{kv.Value.Detail.Replace('\t', ' ')}");
}
return nf == 0 ? 0 : 1;
