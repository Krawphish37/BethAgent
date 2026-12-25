// bethlinkpos <Data> <plugin,plugin,...> [cap] [SIG,...]: link-positions for any game (GAPS S252).
// BethAgent.Records.Tests/LinkPositions.cs is the same check for Starfield's test plugins; this one builds for the game
// named with -p:Game=<Game> and runs on the plugins named, up to [cap] records a type (150).
// By place: every link the byte walk places must be a 4-byte value Mutagen read there under the same link field, and
// every non-null link Mutagen noted a place for must be one the walk found there.
// By value: the walk's non-null links of each record, as FormKeys, must be the links Mutagen's object holds
// (EnumerateFormLinks), counted: none only the walk has, none only Mutagen has.
// By field: each link field holds as many of them in the walk as in Mutagen's object.
// Prints PASS or FAIL and what differs; exit code 1 on FAIL. build/walk-check.sh runs it for each game's sample.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Mutagen.Bethesda.Plugins.Records;
using BethAgent.Index;
using BethAgent.Records;
string data = args[0]; var plugins = args[1].Split(','); int cap = args.Length > 2 ? int.Parse(args[2]) : 150;
var onlySigs = args.Length > 3 ? new HashSet<string>(args[3].Split(',')) : null;
string work = Path.Combine(Path.GetTempPath(), "bethlinkpos-" + Environment.ProcessId);
var schema = new RecordSchema(Path.Combine(AppContext.BaseDirectory, "schema.db"));
using var index = new HeaderIndex(PluginSource.Folder(data), new IndexOptions { ScratchFolder = Path.Combine(work, "index"), VersionText = "bethlinkpos", StringFiles = new StringFiles(data) });
index.Refresh();
using var e = new RecordEngine(index, schema, Path.Combine(work, "verify"), data);
var problems = new ConcurrentBag<string>();
long spelled = 0, unplaced = 0;
long fieldDiff = 0;
var fieldDiffs = new ConcurrentDictionary<string, (int N, string Eg)>(StringComparer.Ordinal);
long valLeft = 0, valWalk = 0, valMut = 0, valOnlyWalk = 0, valOnlyMut = 0;
var valDiff = new ConcurrentDictionary<string, (int N, string Eg)>(StringComparer.Ordinal);
long links = 0, held = 0, mutagenLinks = 0, records = 0, inside = 0, unread = 0;
var perType = new ConcurrentDictionary<string, (long Links, long Held, long Problems)>(StringComparer.Ordinal);
var walkProblems = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
var leftFields = new SortedDictionary<string, string>(StringComparer.Ordinal);
// The readers of the bulky subrecords switch off without a word when a layout names a field they don't know (a rename in
// Mutagen), and the records go through Mutagen, right and slowly (GAPS S264): each this game has must be on
string bulkyOn = string.Join(",", new[] { "XTV2", "NVNM", "FNAM", "NVMI" }.Where(s => WorldBytes.CanRead(schema.Model, s)));
#if GAME_FALLOUT4
string bulkyWant = "NVNM";
#elif GAME_SKYRIM || GAME_FALLOUT3 || GAME_OBLIVION
string bulkyWant = "";
#else
string bulkyWant = "XTV2,NVNM,FNAM,NVMI";
#endif
if (bulkyOn != bulkyWant) problems.Add($"the readers of bulky subrecords that are on: {bulkyOn}; this game's: {bulkyWant}");
var idx = new Regex(@"\[[^\]]*\]");
foreach (var plugin in plugins)
{
    var p = index.Plugin(plugin);
    if (p?.Segment is not { } seg) { problems.Add($"{plugin}: not in the index"); continue; }
    e.Sessions.Use(p.Name);
    var session = e.Sessions.Get(p.Name);
    // The record type of a record of this plugin a FormID names (what Mutagen's own reader knows when it picks a kind by it)
    string? SigOf(uint id) => p.FormIds.TryResolve(id, out string owner, out uint local) && seg.OwnerOf(owner) is >= 0 and var o && seg.Find(o, local) is >= 0 and var at ? seg.SignatureOf(seg[at]) : null;
    var inList = FormIdForms.InList(p.FormIds);
    foreach (var t in schema.Model.RecordTypes)
    {
        if (onlySigs != null && !onlySigs.Contains(t.Sig!)) continue;
        var fields = LinkByteWalker.FieldsOf(schema, t.Name);
        bool shared = schema.TypesOf(t.Sig!).Count > 1;
        // (a type with no link field is walked too: what Mutagen's object links to all the same would be missed by it)
        for (int i = 0; i < fields.Paths.Count; i++)
            if (fields.Left[i] is { } why) leftFields[$"{t.Sig} {fields.Paths[i]}"] = why;
        var leftPaths = Enumerable.Range(0, fields.Paths.Count).Where(i => fields.Left[i] != null).Select(i => fields.Paths[i]).ToList();
        var entries = seg.EntriesOf(t.Sig!).Take(cap).ToList();
        Parallel.ForEach(entries, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, () => new LinkByteWalker(schema), (entry, _, walker) =>
        {
            var raw = e.Raw(new RecordRef(p.Id, entry));
            if (raw.Data.Length > 16_000_000) return walker;
            // (a signature several types share: a record is checked as the type Mutagen reads it as)
            // (by the record's bytes where they say it, else by the object Mutagen makes: an Oblivion LVSP is a LeveledSpell,
            // never a SpellLeveled, a type no record is read as)
            if (shared)
            {
                string? cls = RecordClasses.For(schema, t.Sig!)?.Invoke(raw);
                if (cls == null) try { cls = RecordSerializer.TypeName(session.Positions(raw).Record); } catch (RecordException) { }
                if (cls != null && cls != t.Name) return walker;
            }
            walker.Problems.Clear(); walker.ProblemPaths.Clear();
            var found = walker.Walk(fields, raw, session.Localized, SigOf, inList);
            foreach (var x in walker.Problems) walkProblems.AddOrUpdate($"{t.Sig}: {x}", 1, (_, n) => n + 1);
            // (a part of this record the walk says it couldn't follow is left to Mutagen by its readers, as a field in Left:
            // said, not missed. A sample has none: the counts hold "problems" at what it was)
            bool Lost(string path) => walker.ProblemPaths.Any(l => LinkByteWalker.Unmarked(path) is var u && (u == l || u.StartsWith(l + ".", StringComparison.Ordinal) || u.StartsWith(l + "[", StringComparison.Ordinal)));
            var recordLeft = walker.ProblemPaths.Count == 0 ? leftPaths : leftPaths.Union(fields.Paths.Where(Lost)).ToList();
            RecordValuePositions pos;
            try { pos = session.Positions(raw); }
            catch (RecordException x) { Interlocked.Increment(ref unread); problems.Add($"{plugin} {t.Sig} {raw.FormId:X8}: {x.Message}"); return walker; }
            var byPlace = new Dictionary<(int, int), List<ValuePosition>>();
            foreach (var v in pos.Positions)
                if (v.Kind == ValuePositionKind.Value && v.SubrecordIndex >= 0)
                    (byPlace.TryGetValue((v.SubrecordIndex, v.Offset), out var l) ? l : byPlace[(v.SubrecordIndex, v.Offset)] = new()).Add(v);
            bool Same(string path, int field) => LinkByteWalker.Unmarked(fields.Paths[field]) == idx.Replace(path, "[*]");
            // Mutagen's position recorder spells some paths without a list's index or a region data's level (Fields.References.Reference,
            // Sounds[0].Sound, a bare [0] for Oblivion's DIAL Quests): the same place and the same link field, its name written another way
            static string Norm(string x) => Regex.Replace(Regex.Replace(x, @"\[[^\]]*\]|\{[^}]*\}", ""), @"\b(\w+)\.\1\b", "$1");
            bool Spelled(string path, int field)
            {
                string w = Norm(fields.Paths[field]), mu = Norm(path).TrimStart('.');
                if (w == mu || mu.Length == 0 || w.EndsWith("." + mu, StringComparison.Ordinal)) return true;
                // A condition's data field without Data, and at times without its list (Conditions[0].Keyword,
                // Phases[1].Scene): Mutagen's parts in the walk's, in order, ending with the same field
                var ws = w.Split('.'); var ms = mu.Split('.');
                // ObjectTemplates[0][12].Mod for ObjectTemplates[*].Includes[*].Mod, ObjectTemplates[1][0] for
                // ObjectTemplates[*].Keywords[*]: the recorder leaves out a list's name under an index
                bool element = path.TrimEnd().EndsWith(']');
                if (ws[0] != ms[0] && !ws.Contains("Data")) return false;
                if (ws[^1] != ms[^1] && !(element && ws.Length > ms.Length)) return false;
                int j = 0; foreach (var s in ws) if (j < ms.Length && s == ms[j]) j++;
                return j == ms.Length;
            }
            long l1 = 0, h1 = 0, p1 = 0;
            var walked = new HashSet<(int, int)>();
            foreach (var f in found)
            {
                if (f.Offset < 0 || f.Raw == 0) continue;
                l1++; walked.Add((f.Subrecord, f.Offset));
                if (byPlace.TryGetValue((f.Subrecord, f.Offset), out var at) && at.Any(v => v.Length == 4 && Same(v.Path, f.Field))) h1++;
                else if (at != null && at.Any(v => v.Length == 4 && Spelled(v.Path, f.Field))) { h1++; Interlocked.Increment(ref spelled); }
                // Mutagen's hand-written reader noted no place there (a condition's parameter record, a package's location):
                // only the check by value can hold it
                // (nothing noted at that place: a value its hand-written code read without noting it, as Fallout 3's
                // FillBinaryFirstParameterCustom; not a contradiction, which is another field or size noted there)
                else if (at == null && !fields.Paths[f.Field].EndsWith(".FormLinks[*]", StringComparison.Ordinal)) Interlocked.Increment(ref unplaced);
                else if (at == null && fields.Paths[f.Field].EndsWith(".FormLinks[*]", StringComparison.Ordinal)) { }
                else if (at == null && pos.Positions.Any(v => v.Kind == ValuePositionKind.Value && v.SubrecordIndex == f.Subrecord && v.Offset < f.Offset && f.Offset + 4 <= v.Offset + v.Length)) Interlocked.Increment(ref inside);
                else { p1++; problems.Add($"{plugin} {t.Sig} {raw.FormId:X8}: WALK {fields.Paths[f.Field]} at #{f.Subrecord + 1} {raw.Subrecords[f.Subrecord].Signature} +{f.Offset}; Mutagen there: {(at == null ? "nothing" : string.Join(", ", at.Select(v => $"{v.Path} ({v.Length} B)")))}"); }
            }
            // A part the record has twice (a region's weather area): the reader notes both places under one path, and the later one's value is
            // the record's. The first place is no missed link when the walk has the later one
            var last = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            foreach (var v in pos.Positions) if (v.Kind == ValuePositionKind.Value && v.SubrecordIndex >= 0) last[v.Path] = (v.SubrecordIndex, v.Offset);
            foreach (var v in pos.Positions)
            {
                if (v.Kind != ValuePositionKind.Value || v.SubrecordIndex < 0 || v.Length != 4 || v.Converted) continue;
                string plain = idx.Replace(v.Path, "[*]");
                int fi = Enumerable.Range(0, fields.Paths.Count).FirstOrDefault(i => LinkByteWalker.Unmarked(fields.Paths[i]) == plain, -1);
                if (fi < 0 || fields.Left[fi] != null || fields.Bulky != null && fields.By[fi]?.EndsWith("(WorldBytes)", StringComparison.Ordinal) == true) continue;
                if (!IsLink(pos.Record, v.Path)) continue;
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(raw.Content(raw.Subrecords[v.SubrecordIndex]).Slice(v.Offset, 4));
                if (value == 0) continue;
                Interlocked.Increment(ref mutagenLinks);
                if (!walked.Contains((v.SubrecordIndex, v.Offset)) && !(last[v.Path] != (v.SubrecordIndex, v.Offset) && walked.Contains(last[v.Path])) && !(IndexNotLink(v.Path, raw, v) && !(HeldLinks.MayHold(value) && inList(value))))
                { p1++; problems.Add($"{plugin} {t.Sig} {raw.FormId:X8}: MISSED {v.Path} ({value:X8}) at #{v.SubrecordIndex + 1} {v.Subrecord} +{v.Offset}"); }
            }
            // By field: how many non-null links each field holds, in the walk and in Mutagen's object. A link filed under
            // another field (a scene phase's condition under the scene's own Conditions, GAPS S255) has the right value at a
            // place Mutagen notes nothing for, so only this sees it. (A field the walk says it leaves to Mutagen may hold
            // fewer in the walk, never more; a reflection's FormLinks are the walk's own reading.)
            var perField = new Dictionary<int, int>();
            foreach (var f in found) if (f.Raw != 0) perField[f.Field] = perField.GetValueOrDefault(f.Field) + 1;
            for (int i = 0; i < fields.Paths.Count; i++)
            {
                if (fields.Paths[i].EndsWith(".FormLinks[*]", StringComparison.Ordinal)) continue;
                int w = perField.GetValueOrDefault(i), m = w == 0 && !mightHold(pos.Record, fields.Paths[i]) ? 0 : LinksAt(pos.Record, fields.Paths[i]).Count();
                if (w == m || (fields.Left[i] != null || Lost(fields.Paths[i])) && w < m) continue;
                Interlocked.Add(ref fieldDiff, Math.Abs(w - m));
                fieldDiffs.AddOrUpdate($"{t.Sig} {fields.Paths[i]}: {(w > m ? "more" : "fewer")} in the walk", (Math.Abs(w - m), $"{raw.FormId:X8} walk {w}, Mutagen {m}"), (_, o) => (o.N + Math.Abs(w - m), o.Eg));
            }
            // By value: the walk's non-null links (as FormKeys) against every link Mutagen's object holds, counted
            // (the engine's own reading of a stored FormID, so Starfield's FD and FE forms name their medium and light masters)
            string Key(uint r) => (p.FormIds.TryResolve(r, out string owner, out uint local) ? $"{local:X6}:{owner}" : $"{r:X8}:unresolved").ToLowerInvariant();
            var wv = found.Where(f => f.Raw != 0).GroupBy(f => Key(f.Raw)).ToDictionary(g => g.Key, g => g.Count());
            var wPath = found.Where(f => f.Raw != 0).GroupBy(f => Key(f.Raw)).ToDictionary(g => g.Key, g => fields.Paths[g.First().Field]);
            var mv = new Dictionary<string, int>();
            IEnumerable<Mutagen.Bethesda.Plugins.IFormLinkGetter> mls = Array.Empty<Mutagen.Bethesda.Plugins.IFormLinkGetter>();
            try { if (pos.Record is Mutagen.Bethesda.Plugins.Records.IFormLinkContainerGetter c) mls = c.EnumerateFormLinks().ToList(); }
            catch (Exception x) { valDiff.AddOrUpdate($"{t.Sig} MUTAGEN THREW {x.GetType().Name}: {x.Message.Split('\n')[0]}", (1, $"{raw.FormId:X8}"), (_, o) => (o.N + 1, o.Eg)); }
                foreach (var fl in mls)
                    if (!fl.IsNull) { string k = $"{fl.FormKey.ID:X6}:{fl.FormKey.ModKey.FileName}".ToLowerInvariant(); mv[k] = mv.GetValueOrDefault(k) + 1; }
            // A link Mutagen has and the walk doesn't, in a field the walk says it leaves to Mutagen (LinkFields.Left: its
            // readers ask Mutagen there), is not missed: counted apart. (Left is made from the schema ahead of any record and
            // is cautious: the walk may still read such a field, and what it reads is held like any other.)
            Dictionary<string, int>? inLeft = null;
            int Unsaid(string k, int d)
            {
                if (recordLeft.Count == 0) return d;
                inLeft ??= recordLeft.SelectMany(lp => LinksAt(pos.Record, lp)).GroupBy(fl => $"{fl.FormKey.ID:X6}:{fl.FormKey.ModKey.FileName}".ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Count());
                int said = Math.Min(d, inLeft.GetValueOrDefault(k));
                Interlocked.Add(ref valLeft, said);
                return d - said;
            }
            Interlocked.Add(ref valWalk, wv.Values.Sum()); Interlocked.Add(ref valMut, mv.Values.Sum());
            foreach (var (k, n) in wv) { int d = n - mv.GetValueOrDefault(k); if (d > 0) { Interlocked.Add(ref valOnlyWalk, d); valDiff.AddOrUpdate($"{t.Sig} WALK-ONLY {wPath[k]}", (d, $"{raw.FormId:X8} {k}"), (_, o) => (o.N + d, o.Eg)); } }
            foreach (var (k, n) in mv) { int d = n - wv.GetValueOrDefault(k); if (d > 0) d = Unsaid(k, d); if (d > 0) { Interlocked.Add(ref valOnlyMut, d); valDiff.AddOrUpdate($"{t.Sig} MUTAGEN-ONLY", (d, $"{raw.FormId:X8} {k}"), (_, o) => (o.N + d, o.Eg)); } }
            Interlocked.Add(ref links, l1); Interlocked.Add(ref held, h1); Interlocked.Increment(ref records);
            perType.AddOrUpdate(t.Sig!, (l1, h1, p1), (_, o) => (o.Links + l1, o.Held + h1, o.Problems + p1));
            return walker;
        }, _ => { });
    }
}
// (a record whose links Mutagen couldn't list, and a run that read no record, are no pass; a run that compares fewer links than it did fails by its COUNTS)
int threw = valDiff.Keys.Count(k => k.Contains(" MUTAGEN THREW "));
var misplaced = ConditionParameters.Misplaced(schema.Model).ToList();
var list = problems.OrderBy(x => x, StringComparer.Ordinal).ToList();
Console.WriteLine($"{(list.Count == 0 && valOnlyWalk == 0 && valOnlyMut == 0 && fieldDiff == 0 && threw == 0 && misplaced.Count == 0 && records > 0 ? "PASS" : "FAIL")} {string.Join(",", plugins)}: {records:N0} records of {perType.Count} types; {held:N0} of {links:N0} walk links where Mutagen read the same field; Mutagen non-null links {mutagenLinks:N0}; inside a whole value {inside:N0}; unread by Mutagen {unread:N0}; {list.Count:N0} differences");
foreach (var m in misplaced) Console.WriteLine($"  {m}");
foreach (var k in perType.Where(k => k.Value.Problems > 0).OrderByDescending(k => k.Value.Problems)) Console.WriteLine($"  {k.Key}: {k.Value.Problems} differences ({k.Value.Held} of {k.Value.Links} held)");
// one sample per kind of difference (type, WALK/MISSED, path)
foreach (var g in list.GroupBy(x => Regex.Replace(Regex.Replace(x, @"^\S+ (\S+) [0-9A-F]{8}: (\S+) (\S+).*$", "$1 $2 $3"), @"\[\d+\]", "[*]")).OrderByDescending(g => g.Count()).Take(60))
    Console.WriteLine($"  {g.Count(),6} × {g.Key}  e.g. {g.First()}");
Console.WriteLine($"  held by place with the path spelled otherwise by Mutagen's recorder: {spelled:N0}; at a place Mutagen's reader noted nothing at (checked by value only): {unplaced:N0}");
Console.WriteLine($"BY VALUE: walk {valWalk:N0} links, Mutagen's object {valMut:N0}; walk-only {valOnlyWalk:N0}, Mutagen-only {valOnlyMut:N0}; in fields the walk leaves to Mutagen, saying so: {valLeft:N0}");
Console.WriteLine($"BY FIELD: {fieldDiff:N0} links under another field than Mutagen's");
foreach (var v in fieldDiffs.OrderByDescending(k => k.Value.N).Take(40)) Console.WriteLine($"  {v.Value.N,6} x {v.Key}  e.g. {v.Value.Eg}");
foreach (var v in valDiff.OrderByDescending(k => k.Value.N).Take(40)) Console.WriteLine($"  {v.Value.N,6} x {v.Key}  e.g. {v.Value.Eg}");
foreach (var w in walkProblems.OrderByDescending(k => k.Value).Take(25)) Console.WriteLine($"  walk problem {w.Value} × {w.Key}");
Console.WriteLine($"link fields the walk leaves to Mutagen, saying so: {leftFields.Count}");
foreach (var (path, why) in leftFields.Take(40)) Console.WriteLine($"  left: {path}: {why}");
// (what the shell script holds against build/gate-baseline.tsv: a check that compares less than before must say so)
Console.WriteLine($"COUNTS records={records} types={perType.Count} walklinks={valWalk} mutagenlinks={valMut} left={valLeft + leftFields.Count} problems={walkProblems.Values.Sum()}");
string rep = Environment.GetEnvironmentVariable("LINKPOS_OUT") ?? "";
if (rep != "") File.WriteAllLines(rep, list);
try { Directory.Delete(work, true); } catch { }
return list.Count == 0 && valOnlyWalk == 0 && valOnlyMut == 0 && fieldDiff == 0 && threw == 0 && records > 0 ? 0 : 1;

// Whether the record's first field on the path is there at all (most aren't, and the whole path needn't be followed)
static bool mightHold(object root, string path)
{
    int end = path.IndexOfAny(new[] { '.', '[', '{' });
    object? o = root.GetType().GetProperty(end < 0 ? path : path[..end])?.GetValue(root);
    return o != null && (o is not System.Collections.ICollection c || c.Count > 0);
}

// The non-null links of an object at a schema path (Blocks[*], Components[*]{Kind}.Links[*].Target)
static IEnumerable<Mutagen.Bethesda.Plugins.IFormLinkGetter> LinksAt(object root, string path)
{
    IEnumerable<object?> at = new object?[] { root };
    foreach (Match m in Regex.Matches(path, @"(?<f>[^.\[\]{}]+)|(?<l>\[\*\])|\{(?<k>[^}]*)\}"))
    {
        if (m.Groups["k"].Success) { string kind = m.Groups["k"].Value; at = at.Where(o => o != null && Kinds(o.GetType()).Contains(kind)); }
        else if (m.Groups["l"].Success) at = at.OfType<System.Collections.IEnumerable>().SelectMany(l => l.Cast<object?>()).Select(Item);
        else { string field = m.Groups["f"].Value; at = at.Where(o => o != null).Select(o => o!.GetType().GetProperty(field)?.GetValue(o)); }
    }
    return at.Select(Link).OfType<Mutagen.Bethesda.Plugins.IFormLinkGetter>().Where(l => !l.IsNull).ToList();

    // (a condition's parameter that is a link or an alias's number: its link when Mutagen lists it as one)
    static object? Link(object? o) => o is Mutagen.Bethesda.Plugins.IFormLinkGetter ? o
        : o?.GetType() is { } t && t.GetInterfaces().Any(i => i.Name.StartsWith("IFormLinkOrIndex", StringComparison.Ordinal))
            ? ((IFormLinkContainerGetter)o).EnumerateFormLinks().FirstOrDefault() : o;

    // (a grid's entry comes with its place: its value)
    static object? Item(object? o) => o?.GetType() is { } t && (t.Name.StartsWith("KeyValue", StringComparison.Ordinal) || t.GetInterfaces().Any(i => i.Name == "IKeyValue`2")) ? t.GetProperty("Value")?.GetValue(o) : o;
    // (Mutagen's overlay classes: WeaponBinaryOverlay, IWeaponGetter)
    static IEnumerable<string> Kinds(Type t) => t.GetInterfaces().Select(i => i.Name.Split('`')[0]).Where(n => n.StartsWith('I') && n.EndsWith("Getter", StringComparison.Ordinal)).Select(n => n[1..^6]).Append(t.Name);
}

static bool IsLink(object root, string path)
{
    object? o = root;
    foreach (Match m in Regex.Matches(path, @"([^.\[\]]+)|\[([^\]]*)\]"))
    {
        if (o == null) return false;
        if (m.Groups[1].Success) { var prop = o.GetType().GetProperty(m.Groups[1].Value); if (prop == null) return false; o = prop.GetValue(o); }
        else
        {
            string key = m.Groups[2].Value;
            if (o is System.Collections.IDictionary d) { o = null; foreach (System.Collections.DictionaryEntry de in d) if (de.Key?.ToString() == key) { o = de.Value; break; } }
            else if (o is System.Collections.IEnumerable list && int.TryParse(key, out int k)) o = list.Cast<object?>().ElementAtOrDefault(k);
            else return false;
        }
    }
    return o is Mutagen.Bethesda.Plugins.IFormLinkGetter;
}

bool IndexNotLink(string path, RawRecord raw, ValuePosition v)
{
    if (!path.Contains(".Data.", StringComparison.Ordinal) || raw.Subrecords[v.SubrecordIndex].Signature != "CTDA") return false;
    byte flags = raw.Content(raw.Subrecords[v.SubrecordIndex])[0];
    var cd = schema.Model.Ancestry("ConditionData").SelectMany(o => o.Fields).ToList();
    int Bit(string name) => int.TryParse(cd.FirstOrDefault(f => f.Name == name)?.LayoutBits, out int b) ? b : -1;
    int aliases = Bit("UseAliases"), packageData = Bit("UsePackageData");
    return aliases >= 0 && (flags >> aliases & 1) != 0 || packageData >= 0 && (flags >> packageData & 1) != 0;
}
