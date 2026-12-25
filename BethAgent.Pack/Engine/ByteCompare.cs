// compare plugins <a> <b> --bytes (GAPS S290): two plugin files held against each other byte by byte, record by record. The other
// comparisons go by field, so they don't show how a FormID is stored (FE001002 or 02000002), how tightly a record is packed, or -0.0
// beside 0.0; and in Starfield they need every master. This one needs none and reads nothing through Mutagen. A record is found in the
// other file by whose record it is and its number; where a missing master hides that, by the FormID as the file stores it.
using BethAgent.Index;
using BethAgent.Records;
using Microsoft.Win32.SafeHandles;

namespace BethAgent.Engine
{
    static class ByteCompare
    {
        const int Shown = 16;

        sealed class Side(IndexedPlugin p, bool byPath) : IDisposable
        {
            public readonly IndexedPlugin Plugin = p;
            public readonly Segment Seg = p.Segment!;
            public readonly string Name = byPath ? p.Path : p.Name;
            public readonly SafeFileHandle File = System.IO.File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            public readonly long Length = new FileInfo(p.Path).Length;
            /// <summary>Whose record an entry is, and its number: the plugin itself has no name here, so that a renamed copy pairs.</summary>
            public string Key(in Entry e) => e.IsUnresolved ? $"stored {e.RawFormId:X8}" : $"{(e.Owner == Seg.SelfOwner ? "" : Seg.Names[e.Owner].ToLowerInvariant())}:{e.LocalId:X6}";
            public string Parent(in Entry e) => Seg.TryGetParent(e, out int owner, out uint id) ? $"{id:X6}:{(owner < Seg.Names.Count ? owner == Seg.SelfOwner ? "itself" : Seg.Names[owner] : "?")}" : "no record";
            public string Label(HeaderIndex ix, int entry)
            {
                var d = ix.Describe(new RecordRef(Plugin.Id, entry));
                return ProblemNotes.Label(d);
            }
            public byte[] Stored(in Entry e)
            {
                var b = new byte[RawRecord.HeaderLength + e.Size];
                int done = 0;
                while (done < b.Length)
                {
                    int n = RandomAccess.Read(File, b.AsSpan(done), e.Offset + done);
                    if (n <= 0) throw new InvalidDataException($"{Name} ends inside the record at 0x{e.Offset:X}");
                    done += n;
                }
                return b;
            }
            public void Dispose() => File.Dispose();
        }

        public static void Run(EngineIndex eng, string textA, string textB, bool detail, int start, int maxChars, string question, bool allowHeavy, EngineAnswer answer)
        {
            var na = RecordPick.Plugin(eng, textA, answer); if (na == null) return;
            var nb = RecordPick.Plugin(eng, textB, answer); if (nb == null) return;
            foreach (var n in new[] { na.Value, nb.Value })
                if (n.Plugin.Segment == null) { answer.Fail($"{n.Plugin.Name} couldn't be read: {n.Plugin.Problems.ReadError ?? "it has no record index"}", "check that the file is a whole plugin"); return; }
            using var a = new Side(na.Value.Plugin, na.Value.ByPath); using var b = new Side(nb.Value.Plugin, nb.Value.ByPath);
            double mb = (a.Length + b.Length) / 1048576.0;
            if (!EngineLibs.Heavy(answer, allowHeavy, 0.3 + mb * 0.004, 400, $"Comparing {a.Name} and {b.Name} byte by byte reads {mb:N0} MB", noIndex: "the comparison is of the files' own bytes")) return;

            // The records of b, by what they are; of several with one key the first that isn't taken yet
            var there = new Dictionary<(string Sig, string Key), Queue<int>>();
            foreach (int i in InFile(b.Seg))
            {
                var e = b.Seg[i];
                var k = (b.Seg.SignatureOf(e), b.Key(e));
                (there.TryGetValue(k, out var q) ? q : there[k] = new()).Enqueue(i);
            }
            var rows = new List<string>(); var onlyA = new List<string>();
            int same = 0, differ = 0, packed = 0, moved = 0; int lastAt = -1; int outOfOrder = 0;
            var place = new Dictionary<int, int>(); int nth = 0;
            foreach (int i in InFile(b.Seg)) place[i] = nth++;
            Header(a, b, rows, detail);
            bool headers = rows.Count > 0;
            foreach (int i in InFile(a.Seg))
            {
                var ea = a.Seg[i];
                string sig = a.Seg.SignatureOf(ea);
                if (!there.TryGetValue((sig, a.Key(ea)), out var q) || q.Count == 0) { onlyA.Add($"| {a.Label(na.Value.Ix, i)} | {sig} | the record | | {ea.Size:N0} bytes | isn't there |"); continue; }
                int j = q.Dequeue();
                var eb = b.Seg[j];
                if (place[j] < lastAt) outOfOrder++; else lastAt = place[j];
                var found = new List<string>();
                byte[] sa = a.Stored(ea), sb = b.Stored(eb);
                string pa = a.Parent(ea), pb = b.Parent(eb);
                if (!pa.Equals(pb, StringComparison.OrdinalIgnoreCase)) { moved++; found.Add($"the record it stands inside | | {pa} | {pb} |"); }
                if (!sa.AsSpan().SequenceEqual(sb))
                {
                    int before = found.Count;
                    Differences(sa, sb, ea.Offset, eb.Offset, found, detail, out bool onlyPacked);
                    if (onlyPacked) packed++;
                    if (found.Count == before) found.Add("the record's bytes | | differ | in a way not told apart |");
                }
                if (found.Count == 0) { same++; continue; }
                differ++;
                string head = $"| {a.Label(na.Value.Ix, i)} | {sig} | ";
                rows.AddRange(found.Select(f => head + f));
            }
            rows.AddRange(onlyA);
            int onlyB = 0;
            foreach (int j in there.Values.SelectMany(q => q).OrderBy(x => b.Seg[x].Offset)) { onlyB++; rows.Add($"| {b.Label(nb.Value.Ix, j)} | {b.Seg.SignatureOf(b.Seg[j])} | the record | | isn't there | {b.Seg[j].Size:N0} bytes |"); }

            var lines = new List<string>
            {
                $"{a.Name} (a, {a.Seg.Count:N0} records, {a.Length:N0} bytes) and {b.Name} (b, {b.Seg.Count:N0} records, {b.Length:N0} bytes), byte by byte: {(same == 1 ? "1 record is" : $"{same:N0} records are")} the same to the last byte, {differ:N0} differ{(packed > 0 ? $" ({packed:N0} of them only in how their data is compressed)" : "")}, only in a: {onlyA.Count:N0}, only in b: {onlyB:N0}{(moved > 0 ? $"; {moved:N0} stand inside another record" : "")}{(outOfOrder > 0 ? $"; {outOfOrder:N0} come in another order in the file" : "")}. The headers (TES4) {(headers ? "differ" : "are the same")}.",
            };
            if (rows.Count > 0) { lines.Add("| Record | Type | Part | At | a | b |"); lines.Add("| :--- | :--- | :--- | :--- | :--- | :--- |"); }
            int headLines = lines.Count;
            lines.AddRange(rows);
            if (rows.Count > 0) answer.Note($"At is the first byte that differs, counted in the part (from 0); {(detail ? "every byte from there on is shown" : $"up to {Shown} bytes from there on are shown, --detail shows them all")}. The groups' own headers aren't compared (profile --groups --list shows them).");
            if (start > 0 && start >= lines.Count - headLines) { answer.Fail($"the cursor points past the end ({lines.Count - headLines:N0} lines)", "leave the cursor out to start over", 2); return; }
            answer.Lines(lines, headLines, start, maxChars, next => Cursors.Make(next, question));
            answer.Read($"the bytes of {a.Seg.Count + b.Seg.Count:N0} records of two files");
            answer.Source(EngineIndex.Source(a.Plugin, na.Value.ByPath ? a.Plugin.Path : null));
            answer.Source(EngineIndex.Source(b.Plugin, nb.Value.ByPath ? b.Plugin.Path : null));
        }

        static IEnumerable<int> InFile(Segment s) => Enumerable.Range(0, s.Count).OrderBy(i => s[i].Offset);

        static void Header(Side a, Side b, List<string> rows, bool detail)
        {
            var found = new List<string>();
            var ra = RawRecord.Read(a.File, 0); var rb = RawRecord.Read(b.File, 0);
            Head(ra, rb, found); Parts(ra, rb, found, detail);
            rows.AddRange(found.Select(f => "| the plugin header | TES4 | " + f));
        }

        static void Differences(byte[] sa, byte[] sb, long atA, long atB, List<string> found, bool detail, out bool onlyPacked)
        {
            var ra = RawRecord.FromBytes(sa, atA); var rb = RawRecord.FromBytes(sb, atB);
            Head(ra, rb, found);
            int before = found.Count;
            Parts(ra, rb, found, detail);
            // (the same data inflated, and the packed bytes differ)
            bool data = ra.Data.AsSpan().SequenceEqual(rb.Data);
            onlyPacked = data && before == 0 && (ra.Compressed || rb.Compressed);
            if (data && (ra.Compressed || rb.Compressed) && !sa.AsSpan(RawRecord.HeaderLength).SequenceEqual(sb.AsSpan(RawRecord.HeaderLength)))
                found.Add($"how the data is stored | | {Packing(ra)} | {Packing(rb)} |");
        }

        static string Packing(RawRecord r) => r.Compressed ? $"{r.Data.Length:N0} bytes compressed to {r.StoredSize:N0}" : $"{r.StoredSize:N0} bytes, not compressed";

        static void Head(RawRecord a, RawRecord b, List<string> found)
        {
            void One(string what, string x, string y) { if (x != y) found.Add($"header: {what} | | {x} | {y} |"); }
            One("flags", $"{a.Flags:X8}", $"{b.Flags:X8}"); One("FormID as stored", $"{a.FormId:X8}", $"{b.FormId:X8}");
            One("version control", $"{a.VersionControl:X8}", $"{b.VersionControl:X8}");
#if !GAME_OBLIVION   // (its headers end before these)
            One("form version", $"{a.FormVersion}", $"{b.FormVersion}"); One("second version number", $"{a.Version2}", $"{b.Version2}");
#endif
        }

        /// <summary>The nth subrecord of a signature against the other's nth, in the order of a.</summary>
        static void Parts(RawRecord a, RawRecord b, List<string> found, bool detail)
        {
            var other = b.Subrecords.GroupBy(s => s.Signature).ToDictionary(g => g.Key, g => new Queue<RawSubrecord>(g), StringComparer.Ordinal);
            var many = a.Subrecords.Concat(b.Subrecords).GroupBy(s => s.Signature).Where(g => g.Count() > 2).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            var count = new Dictionary<string, int>(StringComparer.Ordinal);
            string Named(string sig, int n) => many.Contains(sig) ? $"{sig} #{n}" : sig;
            foreach (var s in a.Subrecords)
            {
                int n = count[s.Signature] = count.GetValueOrDefault(s.Signature) + 1;
                var x = a.Content(s);
                if (!other.TryGetValue(s.Signature, out var q) || q.Count == 0) { found.Add($"{Named(s.Signature, n)} | | {Size(x.Length)}{Hex(x, 0, detail)} | isn't there |"); continue; }
                var y = b.Content(q.Dequeue());
                if (x.SequenceEqual(y)) continue;
                int at = x.CommonPrefixLength(y);
                found.Add($"{Named(s.Signature, n)} | {at:N0} | {(x.Length == y.Length ? "" : Size(x.Length))}{Hex(x, at, detail)} | {(x.Length == y.Length ? "" : Size(y.Length))}{Hex(y, at, detail)} |");
            }
            foreach (var (sig, q) in other)
                foreach (var s in q) found.Add($"{Named(sig, count[sig] = count.GetValueOrDefault(sig) + 1)} | | isn't there | {Size(s.Length)}{Hex(b.Content(s), 0, detail)} |");
            if (found.Count == 0 && !a.Subrecords.Select(s => s.Signature).SequenceEqual(b.Subrecords.Select(s => s.Signature)))
                found.Add($"the subrecords' order | | {string.Join(" ", a.Subrecords.Take(24).Select(s => s.Signature))}{(a.Subrecords.Count > 24 ? " …" : "")} | {string.Join(" ", b.Subrecords.Take(24).Select(s => s.Signature))}{(b.Subrecords.Count > 24 ? " …" : "")} |");
            if (a.Trailing != b.Trailing) found.Add($"bytes after the last subrecord | | {a.Trailing:N0} | {b.Trailing:N0} |");
        }

        static string Size(int n) => $"{n:N0} byte{(n == 1 ? "" : "s")}{(n == 0 ? "" : ": ")}";
        static string Hex(ReadOnlySpan<byte> b, int from, bool all) => from >= b.Length ? b.Length == 0 ? "" : "ends before" : RawRecord.Hex(b[from..], all ? int.MaxValue : Shown);
    }
}
