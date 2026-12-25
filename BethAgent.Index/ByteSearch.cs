using System.Buffers.Binary;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

// Moved here from BethAgent\Engine (fix g-sql, 2026-11-13) so the SQL layer can search bytes too: a query over Links
// WHERE ToKey = '…' for plugins that have no link file yet (GAPS S3). Since J29 (2026-11-15) it reads through the shared
// record pipeline (RecordPipeline.cs), many plugins at once, and can rule out hits by the schema's subrecords.
namespace BethAgent.Index
{
    /// <summary>
    /// The byte search (design\agent-first\ARCHITECTURE.md section 5, "Links", way 2): which records of a plugin hold
    /// the four bytes of a FormID as that plugin's file writes it. Compressed records are inflated first. It reads the
    /// file through the header index's entries, so no record header is parsed again. A hit only says "the bytes are
    /// there": the caller confirms each one by reading that record through Mutagen.
    /// </summary>
    /// <summary>
    /// The bytes a plugin's file can write for one record's FormID: Mutagen's stored forms of it
    /// (<c>SeparatedMasterPackage.EnumerateStoredForms</c> with the indexes past the list, C58 W8, through
    /// <see cref="FormIdResolver.StoredForms"/>). A master's record has one form. The plugin's own record has many: any
    /// index at or past the masters of a numbering reads as the plugin's own, in each of the three numberings its local ID
    /// fits. atom74.esm writes its own records as FE00083A, a plugin made as Full and marked Small later as 0100083A; both
    /// are the same record. The matcher below is the search's speed code: it finds those forms as ranges (an index at or
    /// past Mutagen's own index of each numbering) instead of looking up each of them; bethindex-tests formid-forms holds
    /// it equal to Mutagen's list.
    /// </summary>
    public sealed class FormIdPattern
    {
        readonly uint? _exact;
        readonly uint _local;
        readonly int _full, _medium, _small;

        FormIdPattern(uint? exact, uint local, int full, int medium, int small) { _exact = exact; _local = local; _full = full; _medium = medium; _small = small; }

        /// <summary>Null when the plugin can't write that FormID at all (the owner isn't one of its masters, or the local ID doesn't fit the owner's size).</summary>
        public static FormIdPattern? For(IndexedPlugin plugin, int owner, uint localId)
        {
            var ids = plugin.FormIds;
            var pattern = For(ids, owner, localId);
            // Where a file numbers every master by the top byte, it can write a light or Medium owner's record with bits
            // above the owner's size (0044EA for 0004EA): the game drops them, so those forms are the record too (S219)
            if (pattern == null || PluginHeader.SeparatedMasters) return pattern;
            bool own = owner == ids.SelfOwner;
            var masters = plugin.Header?.Masters;
            if (!own && (masters == null || owner >= masters.Count || owner >= plugin.MasterStyles.Count)) return pattern;
            uint mask = own ? HeaderIndex.IdMask(plugin) : HeaderIndex.IdMask(masters![owner], plugin.MasterStyles[owner]);
            if (mask >= 0xFFFFFF || localId > mask) return pattern;
            if (own) return new FormIdPattern(pattern._exact, localId, pattern._full, pattern._medium, pattern._small) { _wideMask = mask, _wideTop = -1 };
            return pattern._exact is { } raw && raw >> 24 < 0xFD ? new FormIdPattern(raw, localId, 0, 0, 0) { _wideMask = mask, _wideTop = (int)(raw >> 24) } : pattern;
        }

        // The wide forms (S219): the same low bits (_wideMask), something above them, and the owner's top byte
        // (_wideTop; -1: the plugin's own, the index right after its masters: the looser "any index past them" would
        // match one in 4,096 of all four bytes with such a top byte). 0: none.
        uint _wideMask; int _wideTop;

        /// <summary>True when the pattern also matches IDs written with bits above a light or Medium owner's size.</summary>
        public bool IsWide => _wideMask != 0;
        /// <summary>The bits the game keeps (0xFFF, 0xFFFF; 0: not wide), and the owner's top byte (-1: the plugin's own).</summary>
        public uint WideMask => _wideMask;
        public int WideTop => _wideTop;

        /// <summary>The same for a plugin's resolver.</summary>
        public static FormIdPattern? For(FormIdResolver ids, int owner, uint localId)
        {
            if (owner == ids.SelfOwner) return new FormIdPattern(null, localId, ids.FullMasters, ids.MediumMasters, ids.SmallMasters);
            return ids.StoredForms(owner, localId, false).FirstOrDefault() is var raw && raw != 0 ? new FormIdPattern(raw, localId, 0, 0, 0) : null;
        }

        public bool IsOwn => _exact == null;

        public bool Matches(ReadOnlySpan<byte> data) => Next(data, 0) >= 0;

        /// <summary>The ID as the number of a Fallout 4 cell's previs file (RVIS), where another plugin's highest byte may stand before it: the
        /// game takes the low three bytes, and the plugin that made the cell (seven installed cells: 000BE6:DLCCoast.esm in Wasteland
        /// Illumination.esp). What it finds may be a cell of another plugin's: the record is read, as for any match.</summary>
        public bool InPrevis(ReadOnlySpan<byte> data)
        {
            ReadOnlySpan<byte> n = stackalloc byte[] { (byte)'R', (byte)'V', (byte)'I', (byte)'S', 4, 0, (byte)_local, (byte)(_local >> 8), (byte)(_local >> 16) };
            return data.IndexOf(n) >= 0;
        }

        /// <summary>The ID as the number an actor value had in the older games, which a Fallout 4 record below form version 78 holds in its place:
        /// an actor value condition's first parameter, an equip slot's ANAM (Mutagen's ActorValueNumbers.cs; 000370 LeftMobilityCondition is
        /// B4 in 04A7DB:Fallout4.esm). What it finds may be another thing: the record is read, as for any match.</summary>
        public bool InOldActorValue(ReadOnlySpan<byte> data)
        {
            if (_local is < 0x2BC or >= 0x2BC + 206) return false;
            uint n = (uint)_local - 0x2BC;
            for (int at = 0; data[at..].IndexOf("CTDA"u8) is >= 0 and var i; at += i + 4)
                if (at + i + 22 <= data.Length && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[(at + i + 18)..]) == n) return true;
            ReadOnlySpan<byte> anam = stackalloc byte[] { (byte)'A', (byte)'N', (byte)'A', (byte)'M', 4, 0, (byte)n, 0, 0, 0 };
            return data.IndexOf(anam) >= 0;
        }

        /// <summary>Where the first match at or after <paramref name="from"/> starts: the first of its four bytes. -1: none.</summary>
        public int Next(ReadOnlySpan<byte> data, int from)
        {
            if (from < 0) from = 0;
            int best = NextPlain(data, from);
            if (_wideMask == 0) return best;
            // Before the plain match (or to the end): the ID's low byte first, which the whole of a wide form shares
            int stop = Math.Min(best >= 0 ? best : data.Length - 3, data.Length - 3);
            byte low = (byte)_local;
            for (int at = from; at < stop;)
            {
                int i = data[at..stop].IndexOf(low);
                if (i < 0) break;
                at += i;
                uint v = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
                uint id = v & 0xFFFFFF;
                if ((v & _wideMask) == _local && id > _wideMask && id != 0xFFFFFF && v >> 24 == (uint)(_wideTop >= 0 ? _wideTop : _full)) return at;
                at++;
            }
            return best;
        }

        int NextPlain(ReadOnlySpan<byte> data, int from)
        {
            Span<byte> n = stackalloc byte[4];
            if (_exact is { } exact)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(n, exact);
                if (from > data.Length - 4) return -1;
                int i = data[from..].IndexOf(n);
                return i < 0 ? -1 : from + i;
            }
            int best = -1;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(n, _local);
            // By the top byte: the local ID's three bytes, then an index at or past the Full masters (FD and FE are the other two numberings)
            var three = n[..3];
            for (int f = from; f + 4 <= data.Length;)
            {
                int i = data[f..].IndexOf(three);
                if (i < 0) break;
                int at = f + i;
                if (at + 3 < data.Length && data[at + 3] >= _full && data[at + 3] < 0xFD) { best = at; break; }
                f = at + 1;
            }
            // FD xx yyyy: the low two bytes, an index at or past the Medium masters, then FD
            if (_local <= 0xFFFF)
            {
                var two = n[..2];
                for (int f = from; f + 4 <= data.Length && (best < 0 || f < best);)
                {
                    int i = data[f..].IndexOf(two);
                    if (i < 0) break;
                    int at = f + i;
                    if (best >= 0 && at >= best) break;
                    if (at + 3 < data.Length && data[at + 3] == 0xFD && data[at + 2] >= _medium) { best = at; break; }
                    f = at + 1;
                }
            }
            // FE xxx yyy: twelve bits of local ID, twelve of index at or past the Small masters, then FE
            if (_local <= 0xFFF)
            {
                byte low = (byte)_local, high = (byte)(_local >> 8);
                for (int f = Math.Max(3, from + 3); f < data.Length;)
                {
                    int i = data[f..].IndexOf((byte)0xFE);
                    if (i < 0) break;
                    int at = f + i;
                    if (best >= 0 && at - 3 >= best) break;
                    if (data[at - 3] == low && (data[at - 2] & 0x0F) == high && ((data[at - 2] >> 4) | (data[at - 1] << 4)) >= _small) { best = at - 3; break; }
                    f = at + 1;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Which subrecords of each record type can't hold a link, by the schema (BethAgent.Records\LinkSubrecords.cs): a
    /// byte hit that sits only in such subrecords is not a link, and needs no read through Mutagen to say so. Two lists
    /// per type: the record's own subrecords, and those inside a component (between BFCB and BFCE), where the same
    /// signature is another field (a placed object's DATA is its position; a component's DATA can hold a worldspace).
    /// </summary>
    public sealed class NoLinkSubrecords
    {
        /// <summary>One record type's lists, each the subrecords' four bytes read little-endian. Null: none is ruled out there.</summary>
        public sealed record Sets(uint[]? Outer, uint[]? InComponent);

        readonly Func<string, (uint[]? Outer, uint[]? InComponent)> _of;
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, Sets?> _bySignature = new(StringComparer.Ordinal);

        /// <param name="of">A signature's two lists (null: none ruled out there); asked once per signature.</param>
        public NoLinkSubrecords(Func<string, (uint[]? Outer, uint[]? InComponent)> of) { _of = of; }

        /// <summary>For each signature of the segment (by its place) that <paramref name="only"/> marks (null: all): its
        /// lists, or null when every subrecord must be read.</summary>
        public Sets?[] For(Segment seg, bool[]? only = null)
        {
            var r = new Sets?[seg.Signatures.Count];
            for (int i = 0; i < r.Length; i++)
                if (only == null || only[i])
                    r[i] = _bySignature.GetOrAdd(seg.Signatures[i].Signature, sig => _of(sig) is var (o, c) && (o != null || c != null) ? new Sets(o, c) : null);
            return r;
        }

        public static uint Sig(string s) => (uint)(s[0] | s[1] << 8 | s[2] << 16 | s[3] << 24);
        const uint Xxxx = 0x58585858, Bfcb = 0x42434642, Bfce = 0x45434642;

        /// <summary>
        /// True when a match of <paramref name="pattern"/> in a record's data can be a link: it lies inside a subrecord that
        /// isn't ruled out in its context. A match across a subrecord's header lies in no field. When the subrecords can't
        /// be walked to the end (a cut record), the answer is true: Mutagen decides.
        /// </summary>
        public static bool AnyMayLink(ReadOnlySpan<byte> data, FormIdPattern pattern, Sets sets)
        {
            int at = pattern.Next(data, 0);
            if (at < 0) return false;
            int pos = 0; long longForm = -1; bool inComponent = false;
            while (at >= 0)
            {
                // The subrecord the match starts in, walking on from the last one
                while (true)
                {
                    if (pos + 6 > data.Length) return true;
                    uint sig = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
                    long len = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 4)..]);
                    if (longForm >= 0) { len = longForm; longForm = -1; }
                    else if (sig == Xxxx && len == 4 && pos + 10 <= data.Length) { longForm = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 6)..]); pos += 10; continue; }
                    long start = pos + 6, end = start + len;
                    if (end > data.Length) return true;
                    if (sig == Bfcb) inComponent = true;
                    if (at < end)
                    {
                        var noLink = inComponent ? sets.InComponent : sets.Outer;
                        if (at >= start && at + 4 <= end && (noLink == null || Array.IndexOf(noLink, sig) < 0)) return true;
                        break;
                    }
                    if (sig == Bfce) inComponent = false;
                    pos = (int)end;
                }
                at = pattern.Next(data, at + 1);
            }
            return false;
        }
    }

    public static class ByteSearch
    {
        public sealed class Result
        {
            /// <summary>Entries of the plugin's segment whose data holds the bytes, in entry order.</summary>
            public List<int> Hits = new();
            /// <summary>Entries that are compressed and couldn't be inflated: they weren't searched.</summary>
            public List<int> NotInflated = new();
            /// <summary>Entries whose data holds the bytes only in subrecords that hold no link field (by the schema's
            /// <see cref="NoLinkSubrecords"/>): not links, told without Mutagen. Empty when no such list was given.</summary>
            public List<int> NoLinkField = new();
            public long Records, Bytes, Compressed;
            public double Ms;
        }

        /// <summary>One plugin's part of a search of many.</summary>
        /// <param name="Pattern">The FormID as the plugin's file can write it (its own master numbering).</param>
        /// <param name="Signatures">Which record types to search, by their place in the segment's signature table. Null: all.</param>
        /// <param name="Only">Search these entries only (sorted). Null: every entry of the chosen types.</param>
        /// <param name="NoLink">For each signature of the segment: the subrecords that hold no link field (<see cref="NoLinkSubrecords.For"/>). Null: none is ruled out.</param>
        public sealed record Job(IndexedPlugin Plugin, FormIdPattern Pattern, bool[]? Signatures = null, IReadOnlyList<int>? Only = null, NoLinkSubrecords.Sets?[]? NoLink = null);

        /// <param name="pattern">The FormID as the plugin's file can write it (its own master numbering).</param>
        /// <param name="signatures">Which record types to search, by their place in the segment's signature table. Null: all.</param>
        /// <param name="only">Search these entries only (sorted). Null: every entry of the chosen types.</param>
        public static Result Search(IndexedPlugin plugin, FormIdPattern pattern, bool[]? signatures = null, IReadOnlyList<int>? only = null, int threads = 0)
        {
            if (plugin.Segment == null) throw new InvalidOperationException($"{plugin.Name} has no header index.");
            return SearchMany(new[] { new Job(plugin, pattern, signatures, only) }, threads, out _)[0];
        }

        enum Found : byte { Hit, NotInflated, NoLinkField }

        /// <summary>A record that names actor values by their old numbers: Fallout 4's below form version 78.</summary>
        static bool HoldsNumbers(ReadOnlySpan<byte> head)
        {
#if GAME_FALLOUT4
            return head.Length >= 24 && BinaryPrimitives.ReadUInt16LittleEndian(head[20..]) < 78;
#else
            return false;
#endif
        }

        /// <summary>
        /// Whether a number written in decimal digits in one of the record's activity texts (ATAV: a Starfield perk's or
        /// challenge's activity, whose "Stream" lists the FormIDs it watches as "147489") is the FormID searched for. The
        /// four bytes stand nowhere in such a record, and refs said nothing pointed at the target (GAPS S270).
        /// </summary>
        static bool InActivityText(ReadOnlySpan<byte> data, FormIdPattern pattern)
        {
            Span<byte> four = stackalloc byte[4];
            for (int pos = 0; pos + 6 <= data.Length;)
            {
                int len = BinaryPrimitives.ReadUInt16LittleEndian(data[(pos + 4)..]);
                bool text = data[pos..].StartsWith("ATAV"u8);
                pos += 6;
                if (pos + len > data.Length) return true;   // (not followed: Mutagen says)
                if (data[(pos - 6)..].StartsWith("XXXX"u8) && len == 4)
                {
                    // the next subrecord's length is here
                    long big = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
                    text = data[(pos + 4)..].StartsWith("ATAV"u8); pos += 4 + 6;
                    if (pos + big > data.Length) return true;
                    len = (int)big;
                }
                if (text)
                {
                    var c = data.Slice(pos, len);
                    for (int i = 0; i < c.Length;)
                    {
                        if (c[i] is < (byte)'0' or > (byte)'9') { i++; continue; }
                        ulong n = 0; int from = i;
                        for (; i < c.Length && c[i] is >= (byte)'0' and <= (byte)'9'; i++) if (i - from < 11) n = n * 10 + (ulong)(c[i] - '0');
                        if (i - from > 10 || n > uint.MaxValue) continue;
                        BinaryPrimitives.WriteUInt32LittleEndian(four, (uint)n);
                        if (pattern.Matches(four)) return true;
                    }
                }
                pos += len;
            }
            return false;
        }

        /// <summary>
        /// Many plugins searched at once: their records go through one <see cref="RecordPipeline"/> on all its threads, so
        /// a small plugin doesn't wait for a big one and a big one is split in pieces. Each job's result is the one
        /// <see cref="Search"/> gives for it alone. <paramref name="ms"/>: the time of the whole search.
        /// </summary>
        public static Result[] SearchMany(IReadOnlyList<Job> jobs, int threads, out double ms, CancellationToken cancel = default)
        {
            var clock = Stopwatch.StartNew();
            var results = new Result[jobs.Count];
            for (int j = 0; j < jobs.Count; j++) results[j] = new Result();
            var sets = new List<ReadSet>(jobs.Count);
            var jobOf = new List<int>(jobs.Count);
            for (int j = 0; j < jobs.Count; j++)
            {
                var p = jobs[j].Plugin;
                if (p.Segment == null) throw new InvalidOperationException($"{p.Name} has no header index.");
                if (p.Segment.Count == 0 || p.Stamp.Length == 0) continue;
                sets.Add(new ReadSet { Plugin = p, Signatures = jobs[j].Signatures, Entries = jobs[j].Only });
                jobOf.Add(j);
            }
            var stats = new PipelineStats();
            var options = new PipelineOptions { Threads = threads <= 0 ? PipelineOptions.DefaultThreads : threads, Data = PipelineData.Plain, Cancel = cancel, Stats = stats };
            foreach (var (set, entry, found) in RecordPipeline.Read<(int Set, int Entry, Found Found)>(sets, (in PipelineRecord r, List<(int, int, Found)> output) =>
            {
                if (r.Problem == PipelineProblem.NotInflated) { output.Add((r.Set, r.EntryIndex, Found.NotInflated)); return; }
                if (r.Problem != PipelineProblem.None || r.Data.Length < 4) return;
                var job = jobs[jobOf[r.Set]];
                if (!job.Pattern.Matches(r.Data))
                {
                    // (a link of a perk activity's text, written in decimal digits: read through Mutagen like any hit)
                    if (PluginHeader.SeparatedMasters && r.Data.IndexOf("ATAV"u8) >= 0 && InActivityText(r.Data, job.Pattern)) output.Add((r.Set, r.EntryIndex, Found.Hit));
                    else if (!PluginHeader.SeparatedMasters && (job.Pattern.InPrevis(r.Data) || HoldsNumbers(r.Head) && job.Pattern.InOldActorValue(r.Data))) output.Add((r.Set, r.EntryIndex, Found.Hit));
                    return;
                }
                var noLink = job.NoLink?[r.Header.Signature];
                output.Add((r.Set, r.EntryIndex, noLink == null || NoLinkSubrecords.AnyMayLink(r.Data, job.Pattern, noLink)
                    || PluginHeader.SeparatedMasters && r.Data.IndexOf("ATAV"u8) >= 0 && InActivityText(r.Data, job.Pattern) ? Found.Hit : Found.NoLinkField));
            }, options))
            {
                var res = results[jobOf[set]];
                (found == Found.Hit ? res.Hits : found == Found.NotInflated ? res.NotInflated : res.NoLinkField).Add(entry);
            }
            ms = clock.Elapsed.TotalMilliseconds;
            for (int s = 0; s < sets.Count; s++)
            {
                var res = results[jobOf[s]];
                res.Hits.Sort(); res.NotInflated.Sort(); res.NoLinkField.Sort();
                res.Records = stats.Records[s]; res.Bytes = stats.StoredBytes[s]; res.Compressed = stats.Compressed[s];
                res.Ms = ms;
            }
            return results;
        }
    }
}
