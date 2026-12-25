// bethcolumns <Data> <plugin,plugin,...> [Type,...|-] [differences shown a column]
// Every column query reads from a record's own bytes (RawColumn, RawList), each ALONE, against the same column of the
// record's JSON as Mutagen gives it, for every record of the plugins, in the game this is built for (-p:Game=<Game>).
// Alone matters: one column of a statement that the bytes can't give sends the whole statement to Mutagen, so a
// comparison of whole views (build/columns-vs-mutagen.py) can hold Mutagen against itself (GAPS S261: Fallout 4's
// furniture marker rotations, in radians for degrees, passed it).
// Also each list view's places alone (what a count(*) reads).
// And as a question names them (GAPS S266: a fault in each of these passed the check when only single columns were read):
// the columns of a type by fours and all together, each list with all its columns, the same columns read straight from
// Mutagen's object (DirectColumn, DirectList: what a record the bytes leave is read by), and which type the bytes say a
// record is, where a signature has several. Exit code 1 when a value differs or a record wasn't read.
// COLUMNS_CAP: at most that many records a type and plugin. COLUMNS_LANG: the language texts are asked in (English).
using System.Collections.Concurrent;
using System.Text;
using Mutagen.Bethesda.Plugins.Records;
using BethAgent.Index;
using BethAgent.Query;
using BethAgent.Records;

if (args.Length > 4 && args[0] == "--narrowing") return Narrowing.Run(args[1..]);   // the made statements: Narrowing.cs
if (args.Length > 2 && args[0] == "--partial") return PartialWinners.Run(args[1..]);   // the winning partial forms: PartialWinners.cs
string Language = Environment.GetEnvironmentVariable("COLUMNS_LANG") is { Length: > 0 } lang ? lang : "English";
int cap = int.TryParse(Environment.GetEnvironmentVariable("COLUMNS_CAP"), out int most) ? most : int.MaxValue;
string data = args[0]; var plugins = args[1].Split(',');
var only = args.Length > 2 && args[2] != "-" ? new HashSet<string>(args[2].Split(',')) : null;
int show = args.Length > 3 ? int.Parse(args[3]) : 2;
string work = Path.Combine(Path.GetTempPath(), "bethcolumns-" + Environment.ProcessId);
var schema = new RecordSchema(Path.Combine(AppContext.BaseDirectory, "schema.db"));
var stats = new ConcurrentDictionary<string, Column>(StringComparer.Ordinal);
var unread = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
long records = 0, tooBig = 0;
int typedCols = 0, listCols = 0, listViews = 0, objectCols = 0, types = 0;
{
    using var index = new HeaderIndex(PluginSource.Folder(data), new IndexOptions { ScratchFolder = Path.Combine(work, "index"), VersionText = "bethcolumns", StringFiles = new StringFiles(data) });
    index.Refresh();
    using var e = new RecordEngine(index, schema, Path.Combine(work, "verify"), data);
    using var engine = new QueryEngine(e, new QueryOptions { ScratchFolder = Path.Combine(work, "sql") });
    foreach (var type in schema.Model.RecordTypes.Select(t => t.Name).Distinct().Where(t => only == null || only.Contains(t)))
    {
        var cat = engine.Views.Catalog(type);
        // In another language: only what is translated (the rest is the same, and was compared in English)
        bool Asked(ColumnSpec c) => Language == "English" || (c.Row ?? c.FirstRow)?.Def.Translated == true;
        var tCols = cat.Typed.Columns.Where(c => Asked(c) && RawColumn.For(cat.Typed, c, schema) != null).Select(c => c.Name).ToList();
        // Every column read straight from Mutagen's object, and every list's (DirectColumn, DirectList)
        var dCols = cat.Typed.Columns.Where(c => Asked(c) && DirectColumn.For(c, Language) != null).Select(c => c.Name).ToList();
        string dSql = JsonbMaker.ProjectSql(ViewBuilder.ProjectionExprs(cat.Typed, dCols, Language));
        var dRead = dCols.Select(n => DirectColumn.For(cat.Typed.ByName[n], Language)!).ToArray();
        var dLists = cat.Lists.Values.Select(v => (View: v, Cols: v.Columns.Where(c => Asked(c) && DirectColumn.ForEntry(c, Language) != null || Language == "English" && v.Lists[0].Kind == "Flags").Select(c => c.Name).ToList())).Where(x => x.Item2.Count > 0 || Language == "English")
            .Select(x => (x.View, x.Cols, Direct: DirectList.For(x.View, x.Cols, Language, RawList.StoredKeyed(x.View, schema)), Raw: x.Cols.Count > 1 ? RawList.For(x.View, x.Cols, schema, cat.Typed) : null,
                Sql: ViewBuilder.ListProjectSql(x.View, x.Cols, Language))).Where(x => x.Direct != null || x.Raw != null).ToList();
        var classOf = schema.TypesOf(schema.SignatureOf(type)!).Count > 1 ? RecordClasses.For(schema, schema.SignatureOf(type)!) : null;
        var lists = new List<(ViewSpec View, List<string> Cols, RawList?[] Raw, RawList? Places)>();
        foreach (var v in cat.Lists.Values)
        {
            var cols = new List<string>(); var raws = new List<RawList?>();
            foreach (var c in v.Columns.Where(Asked))
                if (RawList.For(v, new[] { c.Name }, schema, cat.Typed) is { } one) { cols.Add(c.Name); raws.Add(one); }
            var places = RawList.For(v, Array.Empty<string>(), schema, cat.Typed);
            if (cols.Count > 0 || places != null && Language == "English") lists.Add((v, cols, raws.ToArray(), places));
        }
        // COLUMNS_LIST=1: only which columns the bytes can give, one a line: two versions' lists side by side say what a new Mutagen or a change to the readers took or gave
        if (Environment.GetEnvironmentVariable("COLUMNS_LIST") is { Length: > 0 })
        {
            foreach (string n in tCols) Console.WriteLine($"{type}.{n}");
            foreach (var l in lists) { if (l.Places != null) Console.WriteLine($"{l.View.Name} (rows)"); foreach (string n in l.Cols) Console.WriteLine($"{l.View.Name}.{n}"); }
            foreach (string n in dCols) Console.WriteLine($"{type}.{n} (object)");
            continue;
        }
        bool counted = false;
        foreach (var plugin in plugins)
        {
            var p = index.Plugin(plugin);
            if (p?.Segment is not { } seg) { Console.WriteLine($"{plugin}: not in {data}"); return 2; }
            var entries = seg.EntriesOf(schema.SignatureOf(type)!).Take(cap).ToArray();
            if (entries.Length == 0 || tCols.Count == 0 && lists.Count == 0 && dCols.Count == 0 && dLists.Count == 0) continue;
            if (!counted) { counted = true; types++; objectCols += dCols.Count + dLists.Sum(l => l.Direct != null ? l.Cols.Count : 0); typedCols += tCols.Count; listCols += lists.Sum(l => l.Cols.Count); listViews += lists.Count; }
            var tRaw = tCols.Select(n => new RawRecordColumns(new[] { RawColumn.For(cat.Typed, cat.Typed.ByName[n], schema)! })).ToArray();
            // The columns as a query names them, several at once: neighbors by fours, and all
            var tAt = Enumerable.Range(0, (tCols.Count + 3) / 4).Select(g => Enumerable.Range(g * 4, Math.Min(4, tCols.Count - g * 4)).ToArray()).Append(Enumerable.Range(0, tCols.Count).ToArray()).Where(x => x.Length > 1).ToArray();
            var tMany = tAt.Select(at => new RawRecordColumns(at.Select(i => RawColumn.For(cat.Typed, cat.Typed.ByName[tCols[i]], schema)!).ToArray())).ToArray();
            string tSql = JsonbMaker.ProjectSql(ViewBuilder.ProjectionExprs(cat.Typed, tCols, Language));
            var lSql = lists.Select(l => ViewBuilder.ListProjectSql(l.View, l.Cols, Language)).ToArray();
            // (a list whose rows both parts below want the same: worked out from the JSON once a record)
            var both = dLists.Select(l => l.Sql).Intersect(lSql).ToHashSet(StringComparer.Ordinal);
            var rawPlugin = new RawPlugin(p, e.Sessions.Get(p.Name), Language);
            e.OpenForThreads(entries.Select(x => new RecordRef(p.Id, x)));
            var makers = new ConcurrentBag<JsonbMaker>();
            using var maker = new ThreadLocal<JsonbMaker>(() => { var m = new JsonbMaker(con => Functions.RegisterPure(con, Language)); m.KeepStatements(); makers.Add(m); return m; });
            Column Of(string name) => stats.GetOrAdd(name, _ => new Column());
            foreach (string problem in RecordPipeline.Read<string>(new[] { new ReadSet { Plugin = p, Entries = entries } }, (in PipelineRecord r, List<string> output) =>
            {
                LoadedRecord rec; byte[] utf8;
                string label = index.Describe(r.Ref).Label;
                // (a record too big to be read whole through Mutagen, Starfield's navmesh map of 51 MB: counted, not compared)
                if (e.HeavyNote(r.Ref) != null) { Interlocked.Increment(ref tooBig); return; }
                try
                {
                    rec = e.Load(r.Ref);
                    // (a signature several types share: a record belongs to the views of the type Mutagen reads it as)
                    if (rec.Type != type) return;
                    utf8 = schema.HoldsRecords(rec.Type) ? Encoding.UTF8.GetBytes(e.Json(rec).ToJsonString()) : PluginSpelling.Fix(RecordSerializer.ToUtf8(rec.Record)).ToArray();
                }
                catch (Exception x) { unread.TryAdd(label, $"{type}: {x.GetType().Name}: {x.Message}"); return; }
                Interlocked.Increment(ref records);
                if (r.Problem != PipelineProblem.None) { unread.TryAdd(label, $"{type}: its bytes weren't read: {r.Problem}"); return; }
                var m = maker.Value!; m.Hold(utf8);   // (this record, for every statement below)
                if (classOf != null && classOf(RawRecord.FromInflated(r.Head, r.Data)) is { } cls) Of($"{type} (its class)").Take(cls == type, show, () => $"{label}: the bytes say {cls}");
                DirectColumn.TextSession = rec.Session.Localized ? null : rec.Session;
                if (dCols.Count > 0)
                {
                    var want = m.Project(default, dSql, dCols.Count);
                    for (int i = 0; i < dCols.Count; i++)
                    {
                        object? v; int at = i; try { v = dRead[i].Read(rec.Record); } catch (NotStraightException) { Interlocked.Increment(ref Of($"{type}.{dCols[i]} (object)").Left); continue; }   // (the reader takes the JSON then)
                        Of($"{type}.{dCols[i]} (object)").Take(Same(v, want[i]), show, () => $"{label}: object {Show(v)}, JSON {Show(want[at])}");
                    }
                }
                // The columns' defaults: each value as the object holds it, defaults too
                if (dCols.Count > 0)
                {
                    var want = m.Project(default, dSql, dCols.Count);
                    DirectColumn.KeepDefaults = true;
                    try
                    {
                        for (int i = 0; i < dCols.Count; i++)
                        {
                            object? v; int at = i; try { v = dRead[i].Read(rec.Record); } catch (NotStraightException) { continue; }
                            Of($"{type}.{dCols[i]} (default)").Take(Same(v, want[i]), show, () => $"{label}: Mutagen holds {Show(v)}, the column gives {Show(want[at])}");
                        }
                    }
                    finally { DirectColumn.KeepDefaults = false; }
                }
                var rowsOf = new Dictionary<string, List<object?[]>>(StringComparer.Ordinal);
                foreach (var (v, cols, direct, rawAll, sql) in dLists)
                {
                    long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                    var want = m.ProjectRows(default, sql, v.Lists.Count + cols.Count + 1);
                    if (both.Contains(sql)) rowsOf[sql] = want;
                    Of(v.Name + " (JSON)").Time(v.Name + " (JSON)", t1);
                    foreach (string way in new[] { "object", "bytes", "default" })
                    {
                        bool bytes = way == "bytes"; if (way == "default" && direct == null) continue;
                        List<object?[]> got;
                        t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                        if (bytes) { if (rawAll == null) continue; got = new(); if (!rawAll.Read(r.Head, r.Data, rawPlugin, got)) { Interlocked.Increment(ref Of(v.Name + " (all bytes)").Left); continue; } }
                        else { if (direct == null) continue; DirectColumn.KeepDefaults = way == "default"; try { got = direct.Read(rec.Record); } catch (NotStraightException) { DirectColumn.KeepDefaults = false; Interlocked.Increment(ref Of(v.Name + $" (all {way})").Left); continue; } }
                        DirectColumn.KeepDefaults = false; var c = Of(v.Name + (bytes ? " (all bytes)" : $" (all {way})"));
                        c.Time(v.Name + (bytes ? " (all bytes)" : $" (all {way})"), t1);
                        c.Take(got.Count == want.Count, show, () => $"{label}: {got.Count} rows, {want.Count} by the JSON");
                        for (int row = 0; row < Math.Min(got.Count, want.Count); row++)
                            for (int i = 0; i < v.Lists.Count + cols.Count; i++)
                            { int R = row, I = i; c.Take(Same(got[row][i], want[row][i]), show, () => $"{label} row {R} {(I < v.Lists.Count ? "place" : cols[I - v.Lists.Count])}: {Show(got[R][I])}, JSON {Show(want[R][I])}"); }
                    }
                }
                if (tCols.Count > 0)
                {
                    var json = m.Project(default, tSql, tCols.Count);
                    var one = new object?[1];
                    for (int g = 0; g < tMany.Length; g++)
                    {
                        var many = new object?[tAt[g].Length];
                        var c = Of($"{type} ({(g == tMany.Length - 1 ? "all together" : "fours")})");
                        bool read;
                        try { read = tMany[g].Read(r.Head, r.Data, rawPlugin, many); }
                        catch (Exception x) { string why = $"{label}: {x.GetType().Name}"; c.Take(false, show, () => why); continue; }
                        if (!read) { Interlocked.Increment(ref c.Left); continue; }
                        for (int i = 0; i < many.Length; i++) { int I = i, G = g; c.Take(Same(many[i], json[tAt[g][i]]), show, () => $"{label} {tCols[tAt[G][I]]}{(tAt[G].Length < 5 ? $" (beside {string.Join(", ", tAt[G].Where(x => x != tAt[G][I]).Select(x => tCols[x]))})" : "")}: bytes {Show(many[I])}, Mutagen {Show(json[tAt[G][I]])}"); }
                    }
                    for (int i = 0; i < tCols.Count; i++)
                    {
                        var c = Of($"{type}.{tCols[i]}");
                        bool read;
                        try { read = tRaw[i].Read(r.Head, r.Data, rawPlugin, one); }
                        catch (Exception x) { string why = $"{label}: the bytes read failed: {x.GetType().Name}: {x.Message} {x.StackTrace?.Split((char)10)[0].Trim()}"; c.Take(false, show, () => why); continue; }
                        if (!read) { Interlocked.Increment(ref c.Left); continue; }
                        c.Take(Same(one[0], json[i]), show, () => $"{label}: bytes {Show(one[0])}, Mutagen {Show(json[i])}");
                    }
                }
                for (int l = 0; l < lists.Count; l++)
                {
                    var (v, cols, raws, places) = lists[l];
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (!rowsOf.Remove(lSql[l], out var want)) want = m.ProjectRows(default, lSql[l], v.Lists.Count + cols.Count + 1);
                    Of(v.Name + " (JSON)").Time(v.Name + " (JSON)", t0);
                    for (int k = -1; k < cols.Count; k++)
                    {
                        if ((k < 0 ? places : raws[k]) is not { } raw) continue;
                        var c = Of(v.Name + (k < 0 ? " (rows)" : "." + cols[k]));
                        var got = new List<object?[]>();
                        long from = System.Diagnostics.Stopwatch.GetTimestamp();
                        bool read = raw.Read(r.Head, r.Data, rawPlugin, got);
                        c.Time(v.Name + (k < 0 ? " (rows)" : "." + cols[k]), from);
                        if (!read) { Interlocked.Increment(ref c.Left); continue; }
                        if (got.Count != want.Count) { c.Take(false, show, () => $"{label}: {got.Count} rows from the bytes ({How(raw)}), {want.Count} by Mutagen"); continue; }
                        int lv = v.Lists.Count;
                        for (int row = 0; row < want.Count; row++)
                        {
                            bool same = true;
                            for (int i = 0; i < lv && same; i++) same = Same(got[row][i], want[row][i]);
                            int at = row;
                            if (!same) c.Take(false, show, () => $"{label} row {at}: its place differs");
                            else if (k < 0) c.Take(true, show, () => "");
                            else c.Take(Same(got[row][lv], want[row][lv + k]), show, () => $"{label} row {at}: bytes {Show(got[at][lv])}, Mutagen {Show(want[at][lv + k])}");
                        }
                    }
                }
            }, new PipelineOptions { Data = PipelineData.Plain, CostPerByte = PipelineOptions.MutagenCostPerByte, PieceRecords = Math.Clamp(entries.Length / 64, 1, 64), PieceBytes = 1 << 20, Ahead = 8 }))
                Console.WriteLine(problem);
            foreach (var m in makers) m.Dispose();
        }
    }
}
try { Directory.Delete(work, true); } catch (IOException) { }
if (Environment.GetEnvironmentVariable("COLUMNS_LIST") is { Length: > 0 }) return 0;
var bad = stats.Where(x => x.Value.Differ > 0).OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
long values = stats.Values.Sum(x => x.Same + x.Differ), differ = bad.Sum(x => x.Value.Differ);
Console.WriteLine($"{(bad.Count == 0 && values > 0 && unread.IsEmpty ? "PASS" : "FAIL")} {string.Join(",", plugins)}: {records:N0} records; {typedCols:N0} columns and {listCols:N0} columns of {listViews:N0} lists the bytes can give, each alone: "
    + $"{values:N0} values, {differ:N0} different in {bad.Count} columns; {stats.Values.Sum(x => x.Left):N0} reads the bytes left to Mutagen, saying so" + (tooBig == 0 ? "" : $"; {tooBig} records too big to read whole, not compared") + (unread.IsEmpty ? "" : $"; {unread.Count} records Mutagen couldn't read"));
foreach (var (name, c) in stats.Where(x => x.Value.Ticks > System.Diagnostics.Stopwatch.Frequency).OrderByDescending(x => x.Value.Ticks).Take(15)) Console.WriteLine($"  slow: {name}: {c.Ticks / System.Diagnostics.Stopwatch.Frequency:N0} s");
foreach (var (name, c) in bad) Console.WriteLine($"  {name}: {c.Differ:N0} of {c.Same + c.Differ:N0} differ | {string.Join(" | ", c.First)}");
foreach (var (label, why) in unread.Take(5)) Console.WriteLine($"  not read by Mutagen: {label}: {(why.Length > 200 ? why[..200] : why)}");
// COLUMNS_LEFT=1: which columns the bytes left to Mutagen, and how often
if (Environment.GetEnvironmentVariable("COLUMNS_LEFT") is { Length: > 0 }) foreach (var (name, c) in stats.Where(x => x.Value.Left > 0).OrderBy(x => x.Key, StringComparer.Ordinal)) Console.WriteLine($"LEFT {c.Left} {name}");
// (what the shell script holds against build/gate-baseline.tsv: a check that compares less than before must say so)
Console.WriteLine($"COUNTS records={records} types={types} columns={typedCols} listcolumns={listCols} lists={listViews} objectcolumns={objectCols} values={values} readers={stats.Values.Count(x => x.Same > 0)} left={stats.Values.Sum(x => x.Left)} toobig={tooBig}");
return bad.Count == 0 && values > 0 && unread.IsEmpty ? 0 : 1;

static bool Same(object? a, object? b) => (a, b) switch
{
    (null, null) => true,
    (long x, long y) => x == y,
    (double x, double y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y),
    (string x, string y) => string.Equals(x, y, StringComparison.Ordinal),
    (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
    _ => false,
};
// Which of RawList's readers reads the list (its shape)
static string? How(RawList l) => typeof(RawList).GetField("_shape", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(l)?.ToString();
static string Show(object? v) => v switch
{
    null => "NULL",
    double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
    byte[] b => Convert.ToHexString(b.AsSpan(0, Math.Min(b.Length, 24))),
    _ => v.ToString() is { Length: > 90 } s ? $"'{s[..90]}…'" : $"'{v}'",
};

sealed class Column
{
    public long Same, Differ, Left, Ticks;
    public readonly List<string> First = new();
    // How long a step took in all; COLUMNS_TRACE: a line at once for each over a second
    static readonly bool Trace = Environment.GetEnvironmentVariable("COLUMNS_TRACE") is { Length: > 0 };
    public void Time(string name, long from)
    {
        long d = System.Diagnostics.Stopwatch.GetTimestamp() - from;
        Interlocked.Add(ref Ticks, d);
        if (Trace && d > System.Diagnostics.Stopwatch.Frequency) Console.WriteLine($"  {name}: {d / (double)System.Diagnostics.Stopwatch.Frequency:F1} s");
    }
    public void Take(bool same, int show, Func<string> what)
    {
        if (same) { Interlocked.Increment(ref Same); return; }
        Interlocked.Increment(ref Differ);
        lock (First) if (First.Count < show) First.Add(what());
    }
}
