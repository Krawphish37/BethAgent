// The one-record verify: a record's JSON, back to a record, written by Mutagen, compared with the file's bytes for
// that record (uncompressed). It proves that the JSON an agent sees is the whole record. No database is involved:
// everything happens in memory, and the only file written is a small test plugin in the scratch folder.
//
// The JSON carries what a byte-exact write needs beside the fields as Mutagen.Bethesda.Serialization's round-trip notes
// (1.38.6-fixes.3/4: the subrecord order C211, a compressed record's original stream C213, the string IDs of translated
// texts C214, a cell's child-group layout C215), so the record is rebuilt from the JSON alone. One thing it still lacks
// is taken from the record as Mutagen read it: a package's data order (WORKAROUNDS W13, until the serializer carries it).
using System.Buffers.Binary;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
#if GAME_SKYRIM
using Mutagen.Bethesda.Skyrim;
#elif GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#elif GAME_FALLOUT3
using Mutagen.Bethesda.Fallout3;
#elif GAME_OBLIVION
using Mutagen.Bethesda.Oblivion;
#else
using Mutagen.Bethesda.Starfield;
#endif
using Mutagen.Bethesda.Strings;
using BethAgent.Index;

namespace BethAgent.Records;

public sealed class VerifyResult
{
    public required RecordRef Ref { get; init; }
    public required string Label { get; init; }
    public required string Signature { get; init; }
    public string Type { get; set; } = "";
    public bool Equal { get; set; }
    /// <summary>A short line that is the same for every record that fails the same way: results are grouped by it.</summary>
    public string? Cause { get; set; }
    /// <summary>The first difference: which subrecord, and both byte strings.</summary>
    public string? Detail { get; set; }
    public string? FileBytes { get; set; }
    public string? WrittenBytes { get; set; }
    /// <summary>Bytes compared: the record header and its uncompressed subrecords.</summary>
    public int Bytes { get; set; }
    /// <summary>Translated texts whose string number differs as written and whose text is the same: a string's number
    /// is its place in the plugin's strings files, which Mutagen numbers anew when it writes them. Not a field.</summary>
    public int StringNumbers { get; set; }
    /// <summary>FormIDs of the plugin's own records that the file stores in the plugin's size form (FE or FD first) and
    /// Mutagen writes with the full index. Starfield reads both as the same record; which form a file uses is not a
    /// field.</summary>
    public int OwnFormIdForms { get; set; }
    /// <summary>Bytes the file has more (or, below 0, fewer) with the same subrecords: XXXX, the size marker in front of a
    /// subrecord over 64 KB, which some tools write in front of a small one too. Not a field.</summary>
    public int SizeMarkers { get; set; }
    /// <summary>Decimals the file stores as minus zero (-0.0) and Mutagen, as official, writes as 0.0: the record's JSON has them as they are, and
    /// nothing that calculates with one tells it from the other. Over a million in Starfield.esm, most in placed objects' rotations.</summary>
    public int MinusZeros { get; set; }

    public string ToText() => Equal
        ? $"{Label} {Signature}: equal ({Bytes:N0} bytes: the {RawRecord.HeaderLength}-byte header and the subrecords, uncompressed"
            + (StringNumbers > 0 ? $"; {StringNumbers} translated text{(StringNumbers == 1 ? "" : "s")} compared as text: the strings files are numbered anew when written" : "")
            + (OwnFormIdForms > 0 ? $"; {OwnFormIdForms} FormID{(OwnFormIdForms == 1 ? "" : "s")} of the plugin's own records compared by record: the file stores the plugin's size form, Mutagen writes the full index, and both name the same record" : "")
            + (SizeMarkers != 0 ? $"; {Math.Abs(SizeMarkers):N0} bytes of size markers (XXXX) {(SizeMarkers > 0 ? "in the file aren't written, since the subrecord is small enough without" : "are written that the file doesn't have")}" : "")
            + (MinusZeros > 0 ? $"; {MinusZeros:N0} decimal{(MinusZeros == 1 ? " is" : "s are")} -0.0 in the file, which Mutagen writes as 0.0" : "") + ")"
        : $"{Label} {Signature}: NOT equal. {Cause}\n  {Detail}" + (FileBytes != null ? $"\n  file     {FileBytes}\n  written  {WrittenBytes}" : "");

    public JsonObject ToJson() => new()
    {
        ["record"] = Label, ["signature"] = Signature, ["type"] = Type, ["equal"] = Equal, ["bytes"] = Bytes,
        ["cause"] = Cause, ["detail"] = Detail, ["fileBytes"] = FileBytes, ["writtenBytes"] = WrittenBytes,
        ["stringNumbers"] = StringNumbers, ["ownFormIdForms"] = OwnFormIdForms, ["sizeMarkers"] = SizeMarkers, ["minusZeros"] = MinusZeros,
    };
}

public sealed partial class Verifier
{
    readonly RecordEngine _engine;
    /// <summary>The most records written into one test plugin. Each is still read, turned to JSON, turned back and
    /// compared on its own; only the write is shared.</summary>
    public int BatchSize { get; init; } = 2000;
    /// <summary>The most bytes of records (as stored in the file) written into one test plugin.</summary>
    public long BatchBytes { get; init; } = 4 << 20;
    /// <summary>The most bytes of a differing subrecord that a result quotes from each side.</summary>
    public int MaxBytes { get; init; } = 48;

    public Verifier(RecordEngine engine) { _engine = engine; }

    public VerifyResult Verify(RecordRef record) => Verify(new[] { record })[0];

    /// <summary>Verifies records of one plugin. The plugin's session must be current.</summary>
    public List<VerifyResult> Verify(IReadOnlyList<RecordRef> records)
    {
        // Texts as stored, by the code page alone: written with it, they come back byte for byte (TextEncodings.AsStored)
        using var stored = TextEncodings.AsStored();
        var results = new List<VerifyResult>(records.Count);
        var batch = new List<RecordRef>();
        long bytes = 0;
        foreach (var r in records)
        {
            batch.Add(r);
            bytes += _engine.Index.Plugins[r.Plugin].Segment![r.Entry].Size;
            if (batch.Count >= BatchSize || bytes >= BatchBytes) { results.AddRange(Batch(batch)); batch = new List<RecordRef>(); bytes = 0; }
        }
        if (batch.Count > 0) results.AddRange(Batch(batch));
        return results;
    }

    sealed class Item
    {
        public required RecordRef Ref; public required RecordInfo Info; public required VerifyResult Result;
        public IMajorRecord? Rebuilt; public uint RawFormId; public RawRecord? File;
        /// <summary>How many decimals of the record's JSON are minus zero.</summary>
        public int MinusZeros;
    }

    List<VerifyResult> Batch(List<RecordRef> records)
    {
        var index = _engine.Index;
        var items = new List<Item>(records.Count);
        PluginSession? session = null;
        foreach (var r in records)
        {
            var info = index.Describe(r);
            session ??= _engine.Sessions.Get(info.Plugin);
            if (!session.Name.Equals(info.Plugin, StringComparison.OrdinalIgnoreCase)) throw new RecordException("One verify call takes records of one plugin.");
            var item = new Item { Ref = r, Info = info, Result = new VerifyResult { Ref = r, Label = info.Label, Signature = info.Signature } };
            items.Add(item);
            if (_engine.HeavyNote(r) is { } heavy)
            {
                item.Result.Cause = $"{info.Signature}: a heavy record, not read";
                item.Result.Detail = heavy;
                continue;
            }
            try
            {
                // 1. The record as Mutagen reads it, and its JSON: the form an agent sees
                var loaded = _engine.Load(r);
                item.Result.Type = loaded.Type;
                var json = RecordSplit.WithoutChildren(_engine.JsonToRebuild(loaded));
                // 2. The JSON back to a record: everything a byte-exact write needs comes with the JSON, a package's
                // procedure tree data order too since serializer 1.38.6-fixes.5 (C59 W13; bethrecord-tests
                // verify-json-notes holds that)
                string text = json.ToJsonString();
                var rebuilt = (IMajorRecord)RecordSerializer.FromJson(text, loaded.Type);
                item.MinusZeros = MinusZero().Count(text);
                item.File = _engine.Raw(r);
                item.RawFormId = item.File.FormId;
                item.Rebuilt = rebuilt;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                var inner = e is System.Reflection.TargetInvocationException { InnerException: { } ie } ? ie : e;
                item.Result.Cause = $"{info.Signature}: the JSON couldn't be turned back into a record ({inner.GetType().Name})";
                item.Result.Detail = Short(inner.Message);
            }
        }
        if (session == null) return items.Select(i => i.Result).ToList();
        Write(session, items.Where(i => i.Rebuilt != null).ToList());
        return items.Select(i => i.Result).ToList();
    }

    static string Short(string s) => s.Length <= 300 ? s.ReplaceLineEndings(" ") : s[..300].ReplaceLineEndings(" ") + "…";

    // ------------------------------------------------------------------ Writing and comparing
    void Write(PluginSession session, List<Item> items)
    {
        if (items.Count == 0) return;
        var later = new List<Item>();
        WriteOnce(session, items, later);
        Write(session, later);
    }

    void WriteOnce(PluginSession session, List<Item> items, List<Item> later)
    {
        string folder = Path.Combine(_engine.ScratchFolder, Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, session.Name);
        try
        {
            var mod = new GameMod(session.ModKey, GameInfo.ModRelease);
            mod.ModHeader.DeepCopyIn(session.Mod.ModHeader);
            var placed = Place(mod, session, items, later);
            Directory.CreateDirectory(folder);
            try
            {
                mod.WriteToBinary(path, new BinaryWriteParameters
                {
                    // Master sizes as the header index has them; the header's own master list, kept as it is
                    MasterFlagsLookup = new LoadOrder<IModMasterStyledGetter>(session.MasterStyles),
                    ModKey = ModKeyOption.CorrectToPath,
                    MastersListContent = MastersListContentOption.NoCheck,
                    MastersListOrdering = new MastersListOrderingEnumOption { Option = MastersListOrderingOption.NoCheck },
                    RecordCount = RecordCountOption.NoCheck,
                    OverriddenFormsOption = OverriddenFormsOption.NoCheck, TransientTypesOption = TransientTypesOption.NoCheck,
                    NextFormID = NextFormIDOption.NoCheck,
                    FormIDUniqueness = FormIDUniquenessOption.NoCheck,
                    FormIDCompaction = FormIDCompactionOption.NoCheck,
                    // The size flags (and so the own FormIDs' form) as the plugin's header has them. Mutagen 0.55.0-fixes.13's
                    // default (Auto) would raise the size of this new mod when its records don't fit, and give it the
                    // Master flag for an .esm name: the test plugin must be the plugin as it is.
                    HeaderSizeFlags = HeaderSizeFlagsOption.NoCheck,
                    LowerRangeDisallowedHandler = new NoCheckIfLowerRangeDisallowed(),
                    CleanNulls = false,
                    // The encodings the plugin's texts were read with: without them a session in another language would write
                    // a letter outside ASCII otherwise than the file has it, and call the record different (S264)
                    Encodings = new Mutagen.Bethesda.Plugins.Binary.Streams.EncodingBundle(TextEncodings.NonTranslated, TextEncodings.NonLocalized),
                    // (a letter the encoding has no place for would be written as "?" and show as a difference; a write with no
                    // report is refused for it from 0.55.0-rebuild.4)
                    UnencodableTextReport = new Mutagen.Bethesda.Plugins.Binary.Translations.UnencodableTextReport(),
                    Parallel = new ParallelWriteParameters { MaxDegreeOfParallelism = 1 },
                });
            }
            catch (Exception e) when (e is not OutOfMemoryException && placed.Count > 1)
            {
                // One record Mutagen can't write stops the whole test plugin: halve until it is found
                Cleanup(folder);
                Write(session, placed.Take(placed.Count / 2).ToList());
                Write(session, placed.Skip(placed.Count / 2).ToList());
                return;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                var inner = e.InnerException ?? e;
                placed[0].Result.Cause = $"{placed[0].Info.Signature}: Mutagen couldn't write the rebuilt record ({inner.GetType().Name})";
                placed[0].Result.Detail = Short(inner.Message);
                return;
            }
            byte[] bytes = File.ReadAllBytes(path);
            var written = RecordsOf(bytes);
            // A localized plugin's texts: the strings files Mutagen wrote beside the test plugin, to compare a text
            // whose number differs by what it says
            IStringsFolderLookup? texts = null;
            if (session.Localized && session.StringsLookup != null)
                try { texts = StringsFolderLookupOverlay.TypicalFactory(GameInfo.Release, session.ModKey, folder, null); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            foreach (var item in placed) Compare(item, bytes, written, session, texts);
        }
        finally { Cleanup(folder); }
    }

    static void Cleanup(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Puts the rebuilt records into a new mod so Mutagen can write them. A record with a top-level group of its own
    /// goes there. A record that sits inside another in the file is put inside an empty stand-in of that kind of
    /// record: a record's own bytes don't depend on what holds it, and only its own bytes are compared.
    /// </summary>
    List<Item> Place(GameMod mod, PluginSession session, List<Item> items, List<Item> later)
    {
        var placed = new List<Item>(items.Count);
        var taken = new HashSet<FormKey>();
        // FormKeys for the stand-ins: the plugin's own, counted down from the top, past any record being verified
        var own = new HashSet<uint>(items.Select(i => i.Rebuilt!.FormKey).Where(k => k.ModKey == session.ModKey).Select(k => k.ID));
        uint next = 0xFFFFFE;
        FormKey StandInKey() { while (own.Contains(next)) next--; return new FormKey(session.ModKey, next--); }
        Cell? hostCell = null; Quest? hostQuest = null; DialogTopic? hostTopic = null; CellSubBlock? cells = null;
        CellSubBlock Cells()
        {
            if (cells != null) return cells;
            cells = new CellSubBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellSubBlock };
            var block = new CellBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellBlock };
            block.SubBlocks.Add(cells);
            mod.Cells.Records.Add(block);
            return cells;
        }
        Cell HostCell() { if (hostCell == null) { hostCell = new Cell(StandInKey(), GameInfo.ModRelease); Cells().Cells.Add(hostCell); } return hostCell; }
        Quest HostQuest() { if (hostQuest == null) { hostQuest = new Quest(StandInKey(), GameInfo.ModRelease); mod.Quests.Add(hostQuest); } return hostQuest; }
#if !GAME_STARFIELD && !GAME_FALLOUT4
        // Skyrim keeps dialog topics, scenes and branches (the older games: topics) in top-level groups of their own, not inside their quest
        DialogTopic HostTopic() { if (hostTopic == null) { hostTopic = new DialogTopic(StandInKey(), GameInfo.ModRelease); mod.DialogTopics.Add(hostTopic); } return hostTopic; }
        _ = (Func<Quest>)HostQuest;
#else
        DialogTopic HostTopic() { if (hostTopic == null) { hostTopic = new DialogTopic(StandInKey(), GameInfo.ModRelease); HostQuest().DialogTopics.Add(hostTopic); } return hostTopic; }
#endif

        foreach (var item in items)
        {
            var rec = item.Rebuilt!;
            // A plugin can hold a FormKey twice, a test plugin once: the second copy goes into a test plugin of its own
            if (!taken.Add(rec.FormKey)) { later.Add(item); continue; }
            try
            {
                switch (rec)
                {
                    case Cell c: Cells().Cells.Add(c); break;
#if GAME_OBLIVION
                    case Road r: mod.Worldspaces.Add(new Worldspace(StandInKey(), GameInfo.ModRelease) { Road = r }); break;
                    case PathGrid g: Cells().Cells.Add(new Cell(StandInKey(), GameInfo.ModRelease) { PathGrid = g }); break;
#else
                    case NavigationMesh n: HostCell().NavigationMeshes.Add(n); break;
#endif
#if !GAME_STARFIELD
                    case Landscape l:
                        // A cell holds one: each gets a stand-in cell of its own
                        var landCell = new Cell(StandInKey(), GameInfo.ModRelease) { Landscape = l };
                        Cells().Cells.Add(landCell);
                        break;
#endif
                    case IPlaced p: HostCell().Temporary.Add(p); break;
#if GAME_OBLIVION
                    case DialogItem d: HostTopic().Items.Add(d); break;
#else
                    case DialogResponses d: HostTopic().Responses.Add(d); break;
#endif
#if GAME_STARFIELD || GAME_FALLOUT4
                    case DialogTopic t: HostQuest().DialogTopics.Add(t); break;
                    case Scene s: HostQuest().Scenes.Add(s); break;
                    case DialogBranch b when item.Info.Parent != null: HostQuest().DialogBranches.Add(b); break;
#endif
                    default:
                        var group = mod.TryGetTopLevelGroup(rec.GetType()) ?? throw new RecordException($"Mutagen has no top-level group for a {rec.GetType().Name}.");
                        group.AddUntyped(rec);
                        break;
                }
                placed.Add(item);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                item.Result.Cause = $"{item.Info.Signature}: the rebuilt record couldn't be put into a test plugin ({e.GetType().Name})";
                item.Result.Detail = Short(e.Message);
            }
        }
        return placed;
    }

    /// <summary>Every record of a written plugin, by signature and FormID as written.</summary>
    static Dictionary<(string, uint), (int Start, int Length)> RecordsOf(byte[] file)
    {
        var found = new Dictionary<(string, uint), (int, int)>();
        int pos = RawRecord.HeaderLength + (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4));
        while (pos + RawRecord.HeaderLength <= file.Length)
        {
            uint sig = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos));
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos + 4));
            if (sig == 0x50555247) { pos += RawRecord.HeaderLength; continue; } // GRUP: step into it
            string s = System.Text.Encoding.ASCII.GetString(file, pos, 4);
            found.TryAdd((s, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pos + 12))), (pos, RawRecord.HeaderLength + size));
            pos += RawRecord.HeaderLength + size;
        }
        return found;
    }

    /// <summary>
    /// The two forms a Small or Medium Starfield plugin's own FormIDs take in a file: the size form (FE or FD, then the
    /// plugin's index among its masters of that size) and the full index (its place after the full masters). The game
    /// reads both as the plugin's own record. Official Mutagen writes the full index for every plugin outside a short
    /// built-in list; real files hold the size form too. Null for the other games (one master list) and a Full plugin.
    /// </summary>
    sealed class OwnForms
    {
        uint _full, _sized, _mask;
        public static OwnForms? Of(PluginSession s)
        {
            if (!PluginHeader.SeparatedMasters) return null;
            var self = s.MasterStyles.FirstOrDefault(m => m.ModKey == s.ModKey);
            if (self == null || self.MasterStyle == Mutagen.Bethesda.Plugins.MasterStyle.Full) return null;
            uint full = (uint)s.MasterStyles.Count(m => m.ModKey != s.ModKey && m.MasterStyle == Mutagen.Bethesda.Plugins.MasterStyle.Full);
            uint same = (uint)s.MasterStyles.Count(m => m.ModKey != s.ModKey && m.MasterStyle == self.MasterStyle);
            return self.MasterStyle == Mutagen.Bethesda.Plugins.MasterStyle.Medium
                ? new OwnForms { _full = full << 24, _sized = 0xFD000000 | (same << 16), _mask = 0xFFFF }
                : new OwnForms { _full = full << 24, _sized = 0xFE000000 | (same << 12), _mask = 0xFFF };
        }

        /// <summary>The full-index form of a FormID stored in the size form; null when it isn't one of the plugin's own.</summary>
        public uint? FullOf(uint stored) => (stored & ~_mask) == _sized ? _full | (stored & _mask) : null;

        /// <summary>The number of own FormIDs that differ only in their form, when that is all that differs; else null.</summary>
        public int? SameApartFromForm(ReadOnlySpan<byte> file, ReadOnlySpan<byte> written)
        {
            if (file.Length != written.Length) return null;
            int n = 0, p = 0, done = 0;
            while (p < file.Length)
            {
                if (file[p] == written[p]) { p++; continue; }
                bool found = false;
                for (int s = Math.Max(done, p - 3); s <= p && s + 4 <= file.Length; s++)
                {
                    if (FullOf(BinaryPrimitives.ReadUInt32LittleEndian(file[s..])) is not { } f || f != BinaryPrimitives.ReadUInt32LittleEndian(written[s..])) continue;
                    p = done = s + 4; n++; found = true; break;
                }
                if (!found) return null;
            }
            return n;
        }
    }

    /// <summary>How many decimals differ when all that differs is the sign of zeros: 00 00 00 80 in the file, 00 00 00 00 as written; else null.</summary>
    static int? MinusZerosOnly(ReadOnlySpan<byte> file, ReadOnlySpan<byte> written)
    {
        if (file.Length != written.Length) return null;
        int n = 0;
        for (int p = 0; p < file.Length; p++)
        {
            if (file[p] == written[p]) continue;
            if (p < 3 || file[p] != 0x80 || written[p] != 0 || file[(p - 3)..p].ContainsAnyExcept((byte)0)) return null;
            n++;
        }
        return n;
    }

    [GeneratedRegex(@"-0(\.0+)?(?![\d.])")] private static partial Regex MinusZero();

    /// <summary>Whether the file's string number and the written one name the same text, in the same strings table,
    /// in the language the plugin was read in.</summary>
    static bool SameText(PluginSession session, IStringsFolderLookup written, uint fileId, uint writtenId)
    {
        if (session.StringsLookup is not { } lookup || fileId == 0 || writtenId == 0) return false;
        foreach (var source in new[] { StringsSource.Normal, StringsSource.DL, StringsSource.IL })
            if (written.TryLookup(source, session.TargetLanguage, writtenId, out var w) && lookup.TryLookup(source, session.TargetLanguage, fileId, out var f))
                return string.Equals(w, f, StringComparison.Ordinal);
        return false;
    }

    /// <summary>The record as written against the record in the file: the header (the size aside when either is
    /// compressed), then subrecord by subrecord, uncompressed. The first difference is reported.</summary>
    void Compare(Item item, byte[] file, Dictionary<(string, uint), (int Start, int Length)> written, PluginSession session, IStringsFolderLookup? writtenTexts)
    {
        var res = item.Result; var orig = item.File!; string sig = item.Info.Signature;
        var own = OwnForms.Of(session);
        if (!written.TryGetValue((sig, item.RawFormId), out var at) && own?.FullOf(item.RawFormId) is { } asFull && written.TryGetValue((sig, asFull), out at))
            res.OwnFormIdForms++;
        else if (!written.ContainsKey((sig, item.RawFormId)))
        {
            var other = written.Keys.Where(k => k.Item1 == sig).Take(3).Select(k => k.Item2.ToString("X8")).ToList();
            res.Cause = $"{sig}: the written plugin has no {sig} with the file's FormID";
            res.Detail = $"The file writes the FormID as {item.RawFormId:X8}. {sig} records written: {(other.Count == 0 ? "none" : string.Join(", ", other))}.";
            return;
        }
        var wr = RawRecord.FromBytes(file.AsSpan(at.Start, at.Length));
        res.Bytes = RawRecord.HeaderLength + orig.Data.Length;
        if (orig.Flags != wr.Flags) { Header("flags", orig.Flags.ToString("X8"), wr.Flags.ToString("X8")); return; }
        if (orig.VersionControl != wr.VersionControl) { Header("version control", orig.VersionControl.ToString("X8"), wr.VersionControl.ToString("X8")); return; }
        if (orig.FormVersion != wr.FormVersion) { Header("form version", orig.FormVersion.ToString(), wr.FormVersion.ToString()); return; }
        if (orig.Version2 != wr.Version2) { Header("second version number", orig.Version2.ToString(), wr.Version2.ToString()); return; }

        var a = orig.Subrecords; var b = wr.Subrecords;
        for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            if (i >= b.Count || i >= a.Count || a[i].Signature != b[i].Signature)
            {
                // Which kind of difference: a subrecord missing, one too many, or the same subrecords in another order
                var fileSigs = a.GroupBy(s => s.Signature).ToDictionary(g => g.Key, g => g.Count());
                var writtenSigs = b.GroupBy(s => s.Signature).ToDictionary(g => g.Key, g => g.Count());
                string? missing = fileSigs.Keys.FirstOrDefault(k => writtenSigs.GetValueOrDefault(k) < fileSigs[k]);
                string? extra = writtenSigs.Keys.FirstOrDefault(k => fileSigs.GetValueOrDefault(k) < writtenSigs[k]);
                res.Cause = missing != null ? $"{sig}/{missing}: in the file, missing from the written record"
                    : extra != null ? $"{sig}/{extra}: written, but not in the file"
                    : $"{sig}: the same subrecords in another order";
                res.Detail = $"Subrecord {i + 1}: the file has {(i < a.Count ? a[i].Signature : "nothing more")}, the written record has {(i < b.Count ? b[i].Signature : "nothing more")}. File: {a.Count} subrecords, written: {b.Count}.";
                if (missing != null) { var m = a.First(s => s.Signature == missing); res.FileBytes = $"{missing} ({m.Length:N0} bytes) {RawRecord.Hex(orig.Content(m), MaxBytes)}"; res.WrittenBytes = "(none)"; }
                else if (extra != null) { var m = b.First(s => s.Signature == extra); res.FileBytes = "(none)"; res.WrittenBytes = $"{extra} ({m.Length:N0} bytes) {RawRecord.Hex(wr.Content(m), MaxBytes)}"; }
                else { res.FileBytes = string.Join(' ', a.Select(s => s.Signature).Take(40)); res.WrittenBytes = string.Join(' ', b.Select(s => s.Signature).Take(40)); }
                return;
            }
            var x = orig.Content(a[i]); var y = wr.Content(b[i]);
            if (x.SequenceEqual(y)) continue;
            // The plugin's own FormIDs in its size form in the file, with the full index as written
            if (own != null && own.SameApartFromForm(x, y) is int forms) { res.OwnFormIdForms += forms; continue; }
            // Only minus zeros, no more of them than the record's JSON holds (so a flag's lost top bit, 80000000 as well, isn't taken for one)
            if (MinusZerosOnly(x, y) is int zeros && res.MinusZeros + zeros <= item.MinusZeros) { res.MinusZeros += zeros; continue; }
            // A topic's count of its lines (TIFC): the topic is written without them here, so Mutagen counts 0
            if (sig == "DIAL" && a[i].Signature == "TIFC") continue;
            // A translated text: four bytes that number a text of the strings files. Mutagen numbers the texts anew
            // when it writes them, so the number is no field of the record: the two texts are compared
            if (x.Length == 4 && y.Length == 4 && writtenTexts != null && SameText(session, writtenTexts,
                    BinaryPrimitives.ReadUInt32LittleEndian(x), BinaryPrimitives.ReadUInt32LittleEndian(y))) { res.StringNumbers++; continue; }
            int at2 = 0; while (at2 < x.Length && at2 < y.Length && x[at2] == y[at2]) at2++;
            int from = Math.Max(0, at2 - 8);
            res.Cause = $"{sig}/{a[i].Signature}: bytes differ" + (x.Length != y.Length ? " (another length)" : "");
            res.Detail = $"Subrecord {i + 1} ({a[i].Signature}): {x.Length:N0} bytes in the file, {y.Length:N0} as written; the first difference is at byte {at2}. Shown from byte {from}.";
            res.FileBytes = RawRecord.Hex(x[Math.Min(from, x.Length)..], MaxBytes);
            res.WrittenBytes = RawRecord.Hex(y[Math.Min(from, y.Length)..], MaxBytes);
            return;
        }
        if (orig.Trailing != wr.Trailing) { res.Cause = $"{sig}: bytes after the last subrecord differ"; res.Detail = $"{orig.Trailing} in the file, {wr.Trailing} as written."; return; }
        res.SizeMarkers = orig.Data.Length - wr.Data.Length;
        res.Equal = true;

        void Header(string what, string fileValue, string writtenValue)
        {
            res.Cause = $"{sig}: the record header differs ({what})";
            res.Detail = $"The record header's {what}: {fileValue} in the file, {writtenValue} as written.";
            res.FileBytes = RawRecord.Hex(orig.Header); res.WrittenBytes = RawRecord.Hex(wr.Header);
        }
    }
}
