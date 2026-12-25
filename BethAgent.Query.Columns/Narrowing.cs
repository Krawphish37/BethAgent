// bethcolumns --narrowing <Data> <plugins.txt|-> <seed> <statements> [<statement number>]
// What a query reads before it runs is only what its statement can need (Session.AutoReads, Narrow, Keyed, Filter, ListReads).
// Four looks by reading each found a shape of statement that lost rows without a word (GAPS S278, S282, S283), so the program
// looks itself: statements made from parts with a fixed seed, over a small Data folder, each asked
//   - as the first question of a fresh engine, with nothing read,
//   - as the second one, after another statement read some of it,
//   - of an engine that has read every record of every type whole: there nothing is narrowed,
//   - of plain tables, each filled with the rows one view gives when it is asked for alone: SQLite itself answers there, with none
//     of the program's work on a statement (its views, joins and sorts). This answer is the right one.
// Any difference is a fault. The parts: the typed views, their lists, Records, Forms, Links and Conditions; inner, left, comma and
// cross joins, USING, joins in brackets, subqueries; EXISTS, NOT EXISTS, IN, NOT IN; WITH names (a type's own name too), views and
// tables of the query's own; UNION, EXCEPT, INTERSECT; AND, OR, NOT, CASE, BETWEEN; literals on either side.
// And how it is asked: one plugin or several, the winners, every version; types counted as slow, so that the reads by key, by
// filter and by list are taken; with a link index, with a world link index, or with none.
using System.Diagnostics;
using System.Text;
using BethAgent;
using BethAgent.Index;
using BethAgent.Query;
using BethAgent.Records;
using Microsoft.Data.Sqlite;
using Mutagen.Bethesda.Plugins.Records;

static class Narrowing
{
    sealed record Source(string Name, string Alias, string[] Keys, string[] Other, string? Type);
    enum Links { None, Index, World }
    /// <summary>Statements that lost rows once, asked where the folder has the view they need: of every plugin, the winners or the versions, after another question and first.</summary>
    static readonly (string View, ScopeKind Scope, string First, string Sql)[] Kept =
    {
        // A list joined to its records over plugins: the version without the list in a later plugin wasn't read (GAPS S288)
        ("Location_Keywords", ScopeKind.Plugins, "SELECT count(Music), count(IsDeleted), count(Name) FROM Location;", "SELECT t2.Name AS g, count(*) AS n, count(t2.FormKey) AS k FROM Location_Keywords t1 JOIN Location t2 USING (FormKey) GROUP BY 1;"),
        // Joined to links held by their target or by a type: the conditions of the types the target's links come from weren't read (GAPS S289)
        ("Quest_Stages", ScopeKind.Plugins, "SELECT count(*) AS n FROM Records x WHERE x.Type = 'DialogTopic';", "SELECT count(*) AS n, max(t2.Path) AS m FROM Conditions t1 JOIN Links t2 ON t1.FormKey = t2.FromKey WHERE t2.ToKey = '000910:Base.esp' OR t2.FromType = 'DialogTopic';"),
        ("Quest_Stages", ScopeKind.Plugins, "SELECT count(*) AS n FROM Records x WHERE x.Type = 'DialogTopic';", "SELECT count(*) AS n, max(x.Path) AS m FROM Links x WHERE (x.ToKey = '000910:Base.esp' OR x.FromType = 'DialogTopic') AND x.FromKey IN (SELECT c.FormKey FROM Conditions c);"),
    };
    sealed record Way(ScopeKind Scope, string[] Plugins, bool Slow, bool Set, Links Links);

    static readonly HashSet<string> World = new(StringComparer.Ordinal) { "CELL", "WRLD", "REFR", "ACHR", "ACRE", "NAVM", "LAND", "PGRD", "PHZD", "PGRE", "PMIS", "PARW", "PBAR", "PBEA", "PCON", "PFLA" };

    public static int Run(string[] args)
    {
        string data = args[0]; string? txt = args[1] == "-" ? null : args[1];
        int seed = int.Parse(args[2]), count = int.Parse(args[3]); int? alone = args.Length > 4 ? int.Parse(args[4]) : null;
        string work = Path.Combine(Path.GetTempPath(), "bethnarrow-" + Environment.ProcessId);
        var clock = Stopwatch.StartNew();
        var schema = new RecordSchema(Path.Combine(AppContext.BaseDirectory, "schema.db"));
        int faults = 0, refused = 0, empty = 0, slow = 0, asked = 0, keys = 0, keysNot = 0, keysOr = 0, keysMixed = 0, keysNull = 0, partials = 0, aboutPartial = 0;
        try
        {
            using var index = new HeaderIndex(PluginSource.Folder(data), new IndexOptions { ScratchFolder = Path.Combine(work, "index"), VersionText = "bethnarrow", StringFiles = new StringFiles(data), PluginsTxt = txt });
            index.Refresh();
            var names = index.Plugins.Where(p => p.Segment is { Count: > 0 } && p.Order.Enabled).OrderBy(p => p.Order.Position).Select(p => p.Name).ToArray();
            if (names.Length == 0) { Console.WriteLine($"FAIL  {data}: no plugin there is loaded"); return 1; }
            using var records = new RecordEngine(index, schema, Path.Combine(work, "verify"), data);
            int made = 0;
            // (heavy: a type is read by its named columns whatever they are, the ones not read yet into a table of their own. Not where Records,
            // Links or Conditions are asked: they leave a heavy type out, and say so)
            QueryEngine Engine(Way w, bool heavy = false) => new(records, new QueryOptions
            {
                ScratchFolder = Path.Combine(work, "sql", (++made).ToString()), PluginsTxt = txt, Threads = 2, SlowSeconds = w.Slow ? 0 : 1, HeavySeconds = heavy ? 0 : 10, MaxAttached = w.Set ? 0 : 8,
            });
            QueryAnswer Ask(QueryEngine e, Way w, string sql, int seconds = 20)
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
                try { return e.Run(new QueryRequest { Sql = sql, Scope = w.Scope, Plugins = w.Scope == ScopeKind.Plugins ? w.Plugins : Array.Empty<string>(), AllowHeavy = true, PageRows = 100000, Cancel = stop.Token }); }
                catch (OperationCanceledException) { return new QueryAnswer { Error = "(stopped: too slow)" }; }
            }

            // The right answers: an engine for each scope that has read everything
            var whole = new Dictionary<string, QueryEngine>();
            QueryEngine Whole(Way w)
            {
                string key = w.Scope + "|" + (w.Scope == ScopeKind.Plugins ? string.Join(",", w.Plugins) : "");
                if (whole.TryGetValue(key, out var e)) return e;
                e = Engine(w with { Slow = false, Set = false });
                foreach (string all in new[] { "SELECT Type, count(*) FROM Records GROUP BY 1;", "SELECT count(*) FROM Forms;", "SELECT count(*) FROM Links;", "SELECT count(*) FROM Conditions;" })
                    if (Ask(e, w, all, 600) is { Error: { } why }) throw new InvalidOperationException($"{key}: {all}: {why}");
                return whole[key] = e;
            }
            // Which records of a plugin link to one record, as the program's own link files say it
            var plain = new Way(ScopeKind.Plugins, names, false, false, Links.None);
            var linkRows = Ask(Whole(plain), plain, "SELECT DISTINCT FromKey, FromType, ToKey, Plugin FROM Links;", 600).Rows.Select(r => (From: (string)r[0]!, Type: (string)r[1]!, To: (string)r[2]!, Plugin: (string)r[3]!)).ToList();
            var byTarget = linkRows.ToLookup(r => r.Plugin + "|" + r.To, StringComparer.OrdinalIgnoreCase);
            LinkHolders? Holders(IndexedPlugin p, string key, bool world)
            {
                var sigs = new HashSet<string>(StringComparer.Ordinal); var entries = new List<int>();
                var its = p.Segment!.Signatures.Select(s => s.Signature).Where(World.Contains).ToList();
                foreach (var r in byTarget[p.Name + "|" + key])
                {
                    string sig = schema.SignatureOf(r.Type)!;
                    if (!World.Contains(sig)) sigs.Add(sig);
                    else foreach (var h in index.Versions(r.From)!.Holders) if (index.Plugins[h.Plugin] == p) entries.Add(h.Entry);
                }
                return world ? new LinkHolders(sigs, Array.Empty<string>(), entries.Distinct().ToList(), its) : new LinkHolders(sigs, its, null, its);
            }

            // The same rows as plain tables
            var tables = new Dictionary<string, SqliteConnection>();
            SqliteConnection Tables(Way w, Parts p)
            {
                string scope = w.Scope + "|" + (w.Scope == ScopeKind.Plugins ? string.Join(",", w.Plugins) : "");
                if (tables.TryGetValue(scope, out var con)) return con;
                con = new SqliteConnection("Data Source=:memory:;Pooling=False"); con.Open();
                SqliteWin32.KeepUnusedColumns(con.Handle!);
                foreach (var (name, columns) in p.Views.Concat(p.Lists).Select(v => (v.Name, v.Keys.Concat(v.Other))).Concat(Three.Select(x => (x.Name, x.Keys.Concat(x.Other)))))
                {
                    var cols = columns.Distinct().ToList();
                    var rows = Ask(Whole(w), w, $"SELECT {string.Join(", ", cols.Select(SqlText.Name))} FROM {name};", 600);
                    if (rows.Error != null) throw new InvalidOperationException($"{scope}: {name}: {rows.Error}");
                    using var tr = con.BeginTransaction(); using var c = con.CreateCommand(); c.Transaction = tr;
                    c.CommandText = $"CREATE TABLE {SqlText.Name(name)}({string.Join(", ", cols.Select(x => SqlText.Name(x) + (x is "FormKey" or "FromKey" or "ToKey" or "EditorID" ? " COLLATE NOCASE" : "")))})"; c.ExecuteNonQuery();
                    c.CommandText = $"INSERT INTO {SqlText.Name(name)} VALUES ({string.Join(", ", cols.Select((_, i) => "$v" + i))})";
                    for (int i = 0; i < cols.Count; i++) c.Parameters.Add(new SqliteParameter("$v" + i, null));
                    foreach (var row in rows.Rows) { for (int i = 0; i < cols.Count; i++) c.Parameters[i].Value = row[i] ?? DBNull.Value; c.ExecuteNonQuery(); }
                    tr.Commit();
                }
                if (w.Scope == ScopeKind.Winners) AsTheGameHasThem(con, p);
                return tables[scope] = con;
            }
            // Over the load order a winning partial form is laid over the version under it (GAPS S286). Its rows are made here anew, from
            // the record Mutagen's MergeOnto gives, not taken from the views: which version is under it, which fields it holds and what
            // the merged record says are worked out apart from the query engine
            int laid = 0;
            void AsTheGameHasThem(SqliteConnection con, Parts p)
            {
                using var maker = new JsonbMaker(c => Functions.RegisterPure(c, "English"));
                laid = 0;
                foreach (var top in PartialWinners.Flagged(index))
                    {
                        if (PartialWinners.Merged(index, records, top, out var down, out int whole) is not { } merged) continue;
                        string fk = index.FormKeyOf(top);
                        laid++;
                        string type = down[0].Type, json = records.Json(merged, type).ToJsonString();
                        var utf8 = Encoding.UTF8.GetBytes(json);
                        void Put(string table, string key, List<object?[]> rows)
                        {
                            using var c = con.CreateCommand(); c.CommandText = $"DELETE FROM {SqlText.Name(table)} WHERE {key} = $k"; c.Parameters.AddWithValue("$k", fk); c.ExecuteNonQuery();
                            foreach (var row in rows)
                            {
                                using var add = con.CreateCommand(); add.CommandText = $"INSERT INTO {SqlText.Name(table)} VALUES ({string.Join(", ", row.Select((_, i) => "$v" + i))})";
                                for (int i = 0; i < row.Length; i++) add.Parameters.AddWithValue("$v" + i, row[i] ?? DBNull.Value);
                                add.ExecuteNonQuery();
                            }
                        }
                        foreach (var v in p.Views.Where(v => v.Type == type))
                        {
                            var spec = Whole(plain).Views.Find(v.Name)!;
                            var cols = v.Keys.Concat(v.Other).Distinct().ToList(); var own = cols.Where(c => c is not ("FormKey" or "EditorID")).ToList();
                            var got = own.Count == 0 ? Array.Empty<object?>() : maker.Project(utf8, JsonbMaker.ProjectSql(ViewBuilder.ProjectionExprs(spec, own, "English")), own.Count);
                            Put(v.Name, "FormKey", new() { cols.Select(c => c == "FormKey" ? fk : c == "EditorID" ? merged.EditorID : got[own.IndexOf(c)]).ToArray() });
                        }
                        foreach (var v in p.Lists.Where(v => v.Type == type))
                        {
                            var spec = Whole(plain).Views.Find(v.Name)!;
                            var cols = v.Keys.Concat(v.Other).Distinct().ToList(); var own = cols.Where(c => c is not ("FormKey" or "Idx")).ToList();
                            var got = maker.ProjectRows(utf8, ViewBuilder.ListProjectSql(spec, own, "English"), own.Count + 2);
                            Put(v.Name, "FormKey", got.Select(g => cols.Select(c => c == "FormKey" ? fk : c == "Idx" ? g[0] : g[1 + own.IndexOf(c)]).ToArray()).ToList());
                        }
                        var links = LinkWalker.Walk(utf8, out _) is { } lines ? LinkWalker.Lines(lines).ToList() : new();
                        var ls = Three.First(x => x.Name == "Links"); var linkCols = ls.Keys.Concat(ls.Other).ToList();
                        Put("Links", "FromKey", links.Select(x => linkCols.Select(c => (object?)(c switch { "FromKey" => fk, "ToKey" => index.SeenKeyOrSame(x.ToKey), "FromType" => type, "Field" => x.Field, _ => x.Path })).ToArray()).ToList());
                        // Conditions: the full version's, as it is written. Of the types a partial form changes in the game (worldspaces, locations) none
                        // has conditions, and a partial quest changes nothing (GAPS S291)
                        var cs = Three.First(x => x.Name == "Conditions"); var condCols = cs.Keys.Concat(cs.Other).ToList();
                        var conds = new List<object?[]>(); var taken = new HashSet<string>(StringComparer.Ordinal);
                        for (int i = whole; i <= whole; i++)
                        {
                            if (!down[i].Record.TryGetPresentFields(out var held)) throw new InvalidOperationException($"{fk}: which fields {down[i].Info.Plugin}'s version holds isn't known");
                            var fields = held.Select(n => Enum.ToObject(down[i].Record.GetType().Assembly.GetType(down[i].Record.Registration.ClassType.FullName + "_FieldIndex")!, n).ToString()!).Where(n => !taken.Contains(n)).ToHashSet(StringComparer.Ordinal);
                            var written = Ask(Whole(plain), plain, $"SELECT {string.Join(", ", condCols)}, Path FROM Conditions WHERE FormKey = '{fk}' AND Plugin = '{down[i].Info.Plugin.Replace("'", "''")}';");
                            if (written.Error != null) throw new InvalidOperationException(written.Error);
                            conds.AddRange(written.Rows.Where(c => fields.Contains(((string)c[^1]!).Split('.', '[')[0])).Select(c => c[..^1]));
                            taken.UnionWith(fields);
                        }
                        foreach (string t in new[] { "Records", "Forms" })
                        {
                            using var name = con.CreateCommand(); name.CommandText = $"UPDATE {t} SET EditorID = $e WHERE FormKey = $k"; name.Parameters.AddWithValue("$e", (object?)merged.EditorID ?? DBNull.Value); name.Parameters.AddWithValue("$k", fk); name.ExecuteNonQuery();
                        }
                        int editor = condCols.IndexOf("EditorID");
                        foreach (var c in conds) if (editor >= 0) c[editor] = merged.EditorID;
                        Put("Conditions", "FormKey", conds);
                    }
            }
            static QueryAnswer Plain(SqliteConnection con, string sql)
            {
                var a = new QueryAnswer(); using var tr = con.BeginTransaction(); using var c = con.CreateCommand(); c.Transaction = tr; c.CommandText = sql;
                using var stop = new Timer(_ => { try { SQLitePCL.raw.sqlite3_interrupt(con.Handle!); } catch (ObjectDisposedException) { } }, null, 20000, Timeout.Infinite);
                try { using var read = c.ExecuteReader(); do while (read.Read()) a.Rows.Add(Enumerable.Range(0, read.FieldCount).Select(i => read.IsDBNull(i) ? null : read.GetValue(i)).ToArray()); while (read.NextResult()); }
                catch (SqliteException e) { a.Error = e.SqliteErrorCode == 9 ? "(stopped: too slow)" : e.Message; }
                tr.Rollback();
                return a;
            }
            static string Show(QueryAnswer a) => a.Error is { } why ? "error: " + why.Split('\n')[0]
                : string.Join("\n", a.Rows.Select(r => string.Join(" | ", r.Select(v => v switch { null => "NULL", byte[] b => Convert.ToHexString(b), double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString() }))).OrderBy(x => x, StringComparer.Ordinal));
            var parts = new Parts(schema, Ask(Whole(plain), plain, "SELECT DISTINCT Type FROM Records;").Rows.Select(r => (string)r[0]!).ToList(), Whole(plain).Views,
                Ask(Whole(plain), plain, "SELECT FormKey, EditorID, Type FROM Records;").Rows.Select(r => ((string)r[0]!, r[1] as string, (string)r[2]!)).ToList(),
                linkRows.Select(r => (r.From, r.To)).Distinct().ToList(), Ask(Whole(plain), plain, "SELECT DISTINCT FormKey FROM Conditions;").Rows.Select(r => (string)r[0]!).ToList(), v => Ask(Whole(plain), plain, $"SELECT count(*) FROM {v};") is { Error: null, Rows: { Count: 1 } n } && Convert.ToInt64(n[0][0]) > 0);
            var partial = PartialWinners.Flagged(index).Where(index.IsWinner).Select(index.FormKeyOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
            parts.OfPartial = parts.Links.Where(l => partial.Contains(l.From) || partial.Contains(l.To)).ToList();
            // Statements that once gave a wrong answer are asked each time, by a number below 1, whatever the seed
            var kept = Kept.Where(k => parts.Lists.Any(l => l.Name == k.View) && (!k.Sql.Contains("Base.esp") || names.Contains("Base.esp"))).ToList();
            for (int n = 1 - kept.Count; n <= count; n++)
            {
                if (alone != null && n != alone) continue;
                // Each statement from its own seed: one can be made again by its number. One that gives nothing is made anew, twice at most
                // (some stay: a statement that should give nothing and gives rows is a fault too)
                string sql = "", first = "", want = ""; Way way = plain; QueryAnswer right = new(); bool nothing = false; Maker maker = null!;
                if (n < 1)
                {
                    var k = kept[-n]; maker = new Maker(parts, new Random(n)); sql = k.Sql; first = k.First;
                    way = new Way(k.Scope, names, true, false, Links.None);
                    right = Plain(Tables(way, parts), sql); want = Show(right);
                }
                else for (int attempt = 0; attempt < 3; attempt++)
                {
                    var rnd = new Random(unchecked((seed * 7919 + n) * 31 + attempt));
                    maker = new Maker(parts, rnd); sql = maker.Statement();
                    // The question before it: another one, or, of a type's view it uses, some of the columns, so that the rest come from a second read
                    var before = new Random(unchecked(seed * 104729 + n));
                    first = maker.Typed.Count > 0 && before.Next(100) < 40 && maker.Typed[before.Next(maker.Typed.Count)] is var used
                        ? $"SELECT {string.Join(", ", used.Keys.Concat(used.Other).OrderBy(_ => before.Next()).Take(1 + before.Next(3)).Select(c => $"count({c})"))} FROM {used.Name};" : new Maker(parts, before).Statement();
                    way = new Way(rnd.Next(6) switch { 0 or 1 => ScopeKind.Winners, 2 => ScopeKind.Versions, _ => ScopeKind.Plugins }, rnd.Next(3) == 0 ? new[] { names[rnd.Next(names.Length)] } : names, rnd.Next(2) == 0, rnd.Next(3) == 0, (Links)rnd.Next(3));
                    right = Plain(Tables(way, parts), sql); want = Show(right);
                    nothing = right.Error == null && (right.Rows.Count == 0 || right.Rows.All(r => r.All(v => v is null or 0L)));
                    if (!nothing) break;
                }
                asked++;
                if (maker.AboutPartial && way.Scope == ScopeKind.Winners) aboutPartial++;
                if (maker.Keys)
                {
                    keys++; if (maker.KeysNot) keysNot++; if (maker.KeysOr) keysOr++; if (maker.KeysNull) keysNull++;
                    if (maker.KeysMixed && (way.Scope != ScopeKind.Plugins || way.Plugins.Length > 1)) keysMixed++;
                }
                if (want.StartsWith("error: (stopped", StringComparison.Ordinal)) { slow++; continue; }
                if (right.Error != null) { refused++; if (refused <= 3) Console.WriteLine($"  not SQL that runs, {n}: {sql}\n    {want}"); } else if (nothing) empty++;
                bool said = false;
                foreach (int turn in new[] { 0, 1, 2 })
                {
                    // Everything read; the first question; the second question
                    bool all = turn == 0, second = turn == 2;
                    using var fresh = all ? null : Engine(way, way.Slow && !Three.Where(x => x.Name != "Forms").Any(x => sql.Contains(x.Name + " ", StringComparison.OrdinalIgnoreCase) || first.Contains(x.Name + " ", StringComparison.OrdinalIgnoreCase)));
                    var e = fresh ?? Whole(way);
                    if (!all && way.Links != Links.None) e.LinkIndex = (p, key) => Holders(p, key, way.Links == Links.World);
                    if (second) Ask(e, way, first);
                    var a = Ask(e, way, sql); string got = Show(a);
                    // (a statement the program refuses with a reason, everything read: it says so, and then each time)
                    if (all && a.Error != null && right.Error == null && !got.StartsWith("error: (stopped", StringComparison.Ordinal)) { said = true; refused++; if (refused <= 3) Console.WriteLine($"  refused, {n}: {sql}\n    {got}"); }
                    if (said && a.Error != null) continue;
                    if (got == want || right.Error != null && a.Error != null) continue;
                    if (got.StartsWith("error: (stopped", StringComparison.Ordinal)) { slow++; continue; }
                    faults++;
                    if (faults <= 12 || alone != null)
                        Console.WriteLine($"FAULT {n} ({(all ? "everything read" : second ? "second question" : "first question")}; {way.Scope}{(way.Scope == ScopeKind.Plugins ? " " + string.Join(",", way.Plugins) : "")}{(way.Slow ? ", slow types" : "")}{(way.Set ? ", one file" : "")}, link index: {way.Links})\n"
                            + (second ? $"  after  {first}\n" : "") + $"  {sql}\n    gives  {Cut(got)}\n    right  {Cut(want)}\n    notes  {Cut(string.Join(" / ", a.Notes), 700)}");
                }
                try { Directory.Delete(Path.Combine(work, "sql", made.ToString()), true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            foreach (var e in whole.Values) e.Dispose();
            foreach (var c in tables.Values) c.Dispose();
            partials = laid;
        }
        finally { try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // A run of statements that are refused or give nothing shows nothing
        bool thin = alone == null && asked >= 100 && (refused > asked / 5 || empty > asked / 2);
        Console.WriteLine($"{(faults == 0 && !thin ? "PASS" : "FAIL")}  {GameInfo.Pack}: {asked:N0} made statements (seed {seed}), each as the first question, as the second one and with everything read: {faults} answers differ from SQLite's over plain tables; "
            + $"{keys} ask for keys a subquery gives ({keysNot} NOT IN, {keysOr} beside an OR, {keysMixed} about a record of two types, {keysNull} with a NULL possible); "
            + (partials > 0 ? $"{partials} winning partial forms, laid over the version under them by Mutagen for the judge, {aboutPartial} statements about one of them over the load order; " : "")
            + $"{refused} aren't SQL that runs, {empty} give nothing, {slow} were too slow to compare{(thin ? "; too few of them say anything" : "")}; {clock.Elapsed.TotalSeconds:N0} s");
        return faults == 0 && !thin ? 0 : 1;
    }

    static string Cut(string s, int most = 500) => s.Length <= most ? s.Replace("\n", " ⏎ ") : s[..most].Replace("\n", " ⏎ ") + " …";

    /// <summary>The views over every type, with the columns the statements use.</summary>
    static readonly (string Name, string[] Keys, string[] Other)[] Three =
    {
        ("Links", new[] { "FromKey", "ToKey" }, new[] { "FromType", "Field", "Path" }), ("Records", new[] { "FormKey" }, new[] { "Type", "Sig", "EditorID", "IsOverride" }),
        ("Conditions", new[] { "FormKey" }, new[] { "Type", "EditorID", "FunctionName", "Field" }), ("Forms", new[] { "FormKey" }, new[] { "Type", "Sig", "EditorID", "IsOverride" }),
    };

    /// <summary>What a folder has to make statements of: types with records, lists with rows, IDs, EditorIDs, what links point at.</summary>
    sealed class Parts
    {
        public readonly List<string> Types;
        public readonly List<(string Name, string[] Keys, string[] Other, string Type)> Views = new(), Lists = new();
        public readonly List<string> Sigs, Keys, EditorIds, Conditioned;
        /// <summary>Each link between two records there are: a statement is made around one of them, so that most of them give rows.</summary>
        public readonly List<(string From, string To)> Links;
        /// <summary>Those from or to a record of which a partial form wins (GAPS S286).</summary>
        public List<(string From, string To)> OfPartial = new();
        /// <summary>The versions of the records that are of one type in one plugin and of another in the next.</summary>
        public readonly List<(string Key, string? EditorId, string Type)> Mixed;
        /// <summary>Of a record: its type, its signature and its EditorID.</summary>
        public readonly Dictionary<string, (string Type, string Sig, string? EditorId)> Of = new(StringComparer.OrdinalIgnoreCase);
        public Parts(RecordSchema schema, List<string> types, ViewBuilder views, List<(string Key, string? EditorId, string Type)> records, List<(string From, string To)> links, List<string> conditioned, Func<string, bool> holds)
        {
            Types = types; Conditioned = conditioned;
            foreach (var (key, name, type) in records) Of[key] = (type, schema.SignatureOf(type)!, name);
            Links = links.Where(l => Of.ContainsKey(l.From) && Of.ContainsKey(l.To)).ToList();
            Mixed = records.GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(r => r.Type).Distinct().Count() > 1).SelectMany(g => g).Distinct().ToList();
            Sigs = types.Select(t => schema.SignatureOf(t)!).Distinct().ToList();
            Keys = records.Select(r => r.Key).Distinct().ToList(); EditorIds = records.Select(r => r.EditorId).OfType<string>().Distinct().ToList();
            // (a column whose name is a word of SQL must be written in quotes: the program says so)
            static bool Plain(string name) => name is not ("Index" or "Order" or "Group" or "Default" or "Key" or "Values" or "From" or "To" or "Set" or "Limit" or "References" or "Trigger" or "Check" or "Action");
            foreach (string t in types)
            {
                if (views.Find(t) is not { IsList: false } v) continue;
                var cat = views.Catalog(v.Root);
                Views.Add((v.Name, v.Columns.Where(c => c.IsLink && Plain(c.Name)).Select(c => c.Name).Take(6).Prepend("FormKey").ToArray(), v.Columns.Where(c => !c.IsLink && c.Kind != "Json" && Plain(c.Name) && !c.Name.EndsWith("Raw", StringComparison.Ordinal)).Select(c => c.Name).Take(12).Prepend("EditorID").ToArray(), t));
                foreach (var l in cat.Lists.Values.Where(l => l.Lists.Count == 1).OrderBy(l => l.Name, StringComparer.Ordinal))
                    if (holds(l.Name)) Lists.Add((l.Name, l.Columns.Where(c => c.IsLink && Plain(c.Name)).Select(c => c.Name).Take(4).Prepend("FormKey").ToArray(), l.Columns.Where(c => !c.IsLink && c.Kind != "Json" && Plain(c.Name)).Select(c => c.Name).Take(5).Prepend("Idx").ToArray(), t));
            }
        }
    }

    /// <summary>One statement, made from its own random numbers.</summary>
    sealed class Maker(Parts p, Random r)
    {
        int _alias;
        Source? _last;
        /// <summary>The types' own views it uses.</summary>
        public readonly List<(string Name, string[] Keys, string[] Other, string Type)> Typed = new();
        /// <summary>The two records the statement is about, the first of which links to the second.</summary>
        readonly (string From, string To) _about = p.OfPartial.Count > 0 && r.Next(100) < 30 ? p.OfPartial[r.Next(p.OfPartial.Count)] : p.Links[r.Next(p.Links.Count)];
        /// <summary>It is about a record of which a partial form wins.</summary>
        public bool AboutPartial => p.OfPartial.Contains(_about);
        string About => Chance(60) ? _about.From : _about.To;
        T Pick<T>(IReadOnlyList<T> from) => from[r.Next(from.Count)];
        bool Chance(int percent) => r.Next(100) < percent;
        static string Text(string s) => "'" + s.Replace("'", "''") + "'";

        Source Any(int three = 65)
        {
            string a = "t" + ++_alias;
            // (now and then the same table once more: a table joined to itself)
            if (_last != null && Chance(25)) return _last = _last with { Alias = a };
            if (Chance(three)) { var x = Three[r.Next(8) switch { < 3 => 0, < 5 => 1, < 7 => 2, _ => 3 }]; return _last = new(x.Name, a, x.Keys, x.Other, null); }
            var from = p.Lists.Count > 0 && Chance(35) ? p.Lists : p.Views;
            string its = p.Of[About].Type;
            var near = from.Where(x => x.Type == its).ToList();
            var v = near.Count > 0 && Chance(75) ? Pick(near) : Pick(from);
            if (from == p.Views || p.Views.Contains(v)) Typed.Add(v);
            return _last = new(v.Name, a, v.Keys, v.Other, v.Type);
        }

        string Col(Source s, string c, bool bare) => bare ? c : s.Alias + "." + c;
        string Key(Source s) => Chance(s.Name == "Links" ? 55 : 80) ? s.Keys[0] : Pick(s.Keys);

        string Literal(Source s, string column)
        {
            bool about = Chance(80);
            string key = about ? s.Name == "Links" && column == "FromType" ? _about.From : About : s.Name == "Conditions" && p.Conditioned.Count > 0 ? Pick(p.Conditioned) : Pick(p.Keys);
            return Text(column switch
            {
                "ToKey" => about ? _about.To : Pick(p.Links).To, "FromKey" => about ? _about.From : Pick(p.Links).From,
                "EditorID" => p.Of[key].EditorId ?? Pick(p.EditorIds), "Type" or "FromType" => p.Of[key].Type, "Sig" => p.Of[key].Sig,
                _ => Chance(95) ? key : "FFFFF0:Nowhere.esp",
            });
        }

        string Equal(string left, string right) => Chance(75) ? $"{left} = {right}" : $"{right} = {left}";

        string Atom(List<Source> here, int depth, bool bare)
        {
            var s = Pick(here);
            string key = Key(s);
            switch (r.Next(depth > 0 ? 17 : 11))
            {
                case 0 or 1: return Equal(Col(s, key, bare), Literal(s, key));
                case 2: return $"{Col(s, key, bare)} IN ({Literal(s, key)}, {Literal(s, key)})";
                case 3 or 4 or 5:
                    {
                        string? t = s.Other.FirstOrDefault(c => c is "Type" or "FromType" or "Sig");
                        if (t == null) return $"{Col(s, s.Other[0], bare)} IS NOT NULL";
                        if (Chance(20) && s.Other.Contains("Sig")) t = "Sig";
                        return r.Next(6) switch { 0 => $"{Col(s, t, bare)} IN ({Literal(s, t)}, {Literal(s, t)})", 1 => $"{Col(s, t, bare)} <> {Literal(s, t)}", 2 => $"{Col(s, t, bare)} LIKE {Literal(s, t)}", _ => Equal(Col(s, t, bare), Literal(s, t)) + (Chance(10) ? " COLLATE NOCASE" : "") };
                    }
                case 6 when s.Other.Contains("EditorID"): return Chance(60) ? Equal(Col(s, "EditorID", bare), Literal(s, "EditorID")) : $"{Col(s, "EditorID", bare)} {(Chance(50) ? "LIKE 'made%'" : "IS NOT NULL")}";
                case 7 when s.Other.Contains("IsOverride"): return Chance(50) ? $"{Col(s, "IsOverride", bare)} = {r.Next(2)}" : $"{Col(s, "IsOverride", bare)} BETWEEN 0 AND {r.Next(2)}";
                case 8 when here.Count > 1: { var o = Pick(here.Where(x => x != s).ToList()); return $"{Col(s, key, bare)} = {Col(o, Key(o), bare)}"; }
                case 9: return $"{Col(s, Pick(s.Other), bare)} IS {(Chance(60) ? "NOT " : "")}NULL";
                case 10: return $"CASE WHEN {Atom(here, 0, bare)} THEN 1 ELSE 0 END = {r.Next(2)}";
                case 11 or 12:
                    {
                        // The keys a subquery gives: of one table, of several joined (a LEFT JOIN's empty side gives NULL), or the highest alone
                        string asked = $"{Col(s, key, bare)} {(Chance(30) ? "NOT " : "")}IN ";
                        if (Chance(35)) return $"{asked}({Body(0, "k")})";
                        var b = Any(); string gives = $"{b.Alias}.{Key(b)}";
                        return $"{asked}(SELECT {(Chance(10) ? $"max({gives})" : Chance(15) ? "DISTINCT " + gives : gives)} FROM {b.Name} {b.Alias}{Where(new() { b }, depth - 1, 70)})";
                    }
                case 13 or 14 or 15:
                    {
                        // The rows of another table that go with this one's
                        var b = Any();
                        var both = new List<Source> { b };
                        return $"{(Chance(45) ? "NOT " : "")}EXISTS (SELECT 1 FROM {b.Name} {b.Alias} WHERE {Equal(b.Alias + "." + Key(b), Col(s, key, false))}{(Chance(50) ? " AND " + Tree(both, depth - 1, false) : "")})";
                    }
                case 16: return $"NOT ({Tree(here, depth - 1, bare)})";
                default: return Equal(Col(s, key, bare), Literal(s, key));
            }
        }

        string Tree(List<Source> here, int depth, bool bare)
        {
            int n = r.Next(6) switch { < 3 => 1, < 5 => 2, _ => 3 };
            if (n == 1) return Atom(here, depth, bare);
            string word = Chance(60) ? " AND " : " OR ";
            return string.Join(word, Enumerable.Range(0, n).Select(_ => depth > 0 && Chance(35) ? "(" + Tree(here, depth - 1, bare) + ")" : Atom(here, depth, bare)).Select(x => word == " AND " && x.Contains(" OR ", StringComparison.Ordinal) ? "(" + x + ")" : x));
        }

        string Where(List<Source> here, int depth, int chance) => Chance(chance) ? " WHERE " + Tree(here, Math.Max(0, depth), here.Count == 1 && here[0].Name.Length > 0 && Chance(30) && here[0].Type != "" && !_bareOff) : "";
        bool _bareOff;

        /// <summary>Tables joined, and what must stand in the WHERE for those that are only listed.</summary>
        (string From, List<Source> Here, List<string> Must) From(int depth)
        {
            var here = new List<Source> { Any() }; var must = new List<string>();
            var sb = new StringBuilder(here[0].Name + " " + here[0].Alias);
            int more = r.Next(10) switch { < 3 => 0, < 8 => 1, _ => 2 };
            for (int i = 0; i < more; i++)
            {
                var a = Pick(here); var b = Any();
                string on = $"{b.Alias}.{Key(b)} = {a.Alias}.{Key(a)}";
                if (Chance(35)) on = $"{a.Alias}.{Key(a)} = {b.Alias}.{Key(b)}";
                if (Chance(10)) on += $" OR {b.Alias}.{Key(b)} = {a.Alias}.{Key(a)}";
                else if (Chance(25)) on += " AND " + Atom(new() { b }, 0, false);
                switch (r.Next(12))
                {
                    case 0 or 1 or 2 or 3: sb.Append($" JOIN {b.Name} {b.Alias} ON {on}"); break;
                    case 4 or 5 or 6: sb.Append($" LEFT JOIN {b.Name} {b.Alias} ON {on}"); break;
                    case 7: sb.Append($", {b.Name} {b.Alias}"); must.Add("(" + on + ")"); break;
                    case 8: sb.Append($" CROSS JOIN {b.Name} {b.Alias}"); must.Add("(" + on + ")"); break;
                    case 9 when a.Keys.Contains("FormKey") && b.Keys.Contains("FormKey") && here.Count == 1: sb.Append($" JOIN {b.Name} {b.Alias} USING (FormKey)"); break;
                    case 10:
                        {
                            // A join in brackets
                            var c = Any();
                            sb.Append($" JOIN ({b.Name} {b.Alias} {(Chance(70) ? "" : "LEFT ")}JOIN {c.Name} {c.Alias} ON {c.Alias}.{Key(c)} = {b.Alias}.{Key(b)}) ON {on}");
                            here.Add(c); break;
                        }
                    case 11:
                        {
                            // A subquery in a table's place
                            string s = "s" + ++_alias, key = Key(b);
                            string sub = $"(SELECT {b.Alias}.{key} AS k, {b.Alias}.{b.Other[0]} AS o FROM {b.Name} {b.Alias}{Where(new() { b }, 0, 60)}) {s}";
                            if (Chance(50)) sb.Append($" JOIN {sub} ON {s}.k = {a.Alias}.{Key(a)}"); else { sb.Append($", {sub}"); must.Add($"{s}.k = {a.Alias}.{Key(a)}"); }
                            b = new Source("", s, new[] { "k" }, new[] { "o" }, ""); break;
                        }
                    default: sb.Append($" JOIN {b.Name} {b.Alias} ON {on}"); break;
                }
                here.Add(b);
            }
            if (Chance(6))
            {
                string j = "j" + ++_alias; var a = Pick(here); string key = Key(a);
                string each = $"json_each('[{string.Join(",", Enumerable.Range(0, 2).Select(_ => "\"" + Literal(a, key).Trim('\'') + "\""))}]') {j}";
                sb = Chance(50) ? new StringBuilder(each + ", " + sb) : sb.Append(", " + each);
                must.Add($"{a.Alias}.{key} = {j}.value");
            }
            return (sb.ToString(), here, must);
        }

        string Body(int depth, string? asKey = null)
        {
            var (from, here, must) = From(depth);
            bool bare = here.Count == 1 && must.Count == 0 && Chance(30) && here[0].Name.Length > 0;
            string where = Chance(must.Count > 0 ? 55 : 80) ? Tree(here, depth, bare) : "";
            if (must.Count > 0) where = string.Join(" AND ", must) + (where.Length > 0 ? $" AND ({where})" : "");
            string tail = $" FROM {from}{(where.Length > 0 ? " WHERE " + where : "")}";
            if (asKey != null) { var s = Pick(here); return $"SELECT {s.Alias}.{Key(s)} AS {asKey}" + tail; }
            var a = Pick(here); var b = Pick(here);
            string inner = "";
            if (depth > 0 && Chance(22))
            {
                // A count of another table's rows for each row
                var c = Any(); var o = Pick(here);
                inner = $", sum((SELECT count(*) FROM {c.Name} {c.Alias} WHERE {Equal(c.Alias + "." + Key(c), o.Alias + "." + Key(o))}{(Chance(40) ? " AND " + Atom(new() { c }, 0, false) : "")})) AS c";
            }
            return Chance(60) || inner.Length > 0
                ? $"SELECT count(*) AS n, count(DISTINCT {a.Alias}.{Key(a)}) AS k, max({b.Alias}.{Pick(b.Other)}) AS m, count({b.Alias}.{Pick(b.Other)}) AS f{inner}{tail}"
                : $"SELECT {a.Alias}.{Pick(a.Other)} AS g, count(*) AS n, count({b.Alias}.{Key(b)}) AS k{tail} GROUP BY 1";
        }

        /// <summary>What <see cref="KeyList"/> made, for the count: a key list; with NOT IN; beside an OR; about a record of two types; with a NULL among the keys or outside.</summary>
        public bool Keys, KeysNot, KeysOr, KeysMixed, KeysNull;

        /// <summary>x.FormKey [NOT] IN (a subquery that gives keys of Records, Links or Conditions): what it reads follows from x (GAPS S285).</summary>
        string KeyList()
        {
            Keys = true; KeysNot = Chance(45); KeysOr = Chance(40);
            var about = p.Mixed.Count > 0 && Chance(45) ? Pick(p.Mixed) : default;
            KeysMixed = about.Key != null;
            // The table outside: one type's view, or Records held to a type
            var views = KeysMixed ? p.Views.Where(v => p.Mixed.Any(m => m.Key == about.Key && m.Type == v.Type)).ToList() : p.Views;
            var view = Pick(views.Count > 0 ? views : p.Views);
            bool held = Chance(20), filled = Chance(20);
            string outside = held ? "Records" : view.Name, first = filled ? $"Forms f LEFT JOIN {outside} x ON x.FormKey = f.FormKey" : outside + " x";
            // The keys: of one table, or of the side a LEFT JOIN fills up
            var given = Three[r.Next(6) switch { < 3 => 1, < 5 => 0, _ => 2 }]; string key = given.Keys[0], from = $"{given.Name} k";
            bool empty = Chance(25);
            if (empty) { given = Three[1]; key = "FormKey"; from = "Links l LEFT JOIN Records k ON k.FormKey = l.ToKey"; }
            KeysNull = empty || filled;
            var s = new Source(given.Name, "k", given.Keys, given.Other, null);
            string cond = KeysMixed && given.Name is "Records" && Chance(75)
                ? r.Next(3) switch { 0 when about.EditorId != null => $"k.EditorID = {Text(about.EditorId)}", 1 => $"k.FormKey = {Text(about.Key!)} AND k.Type = {Text(about.Type)}", _ => $"k.Type LIKE {Text(about.Type)}" }
                : empty && Chance(60) ? $"l.ToKey = {Text(Pick(p.Links).To)}" : Atom(new() { s }, 0, false);
            string list = $"x.FormKey {(KeysNot ? "NOT " : "")}IN (SELECT {(Chance(20) ? "DISTINCT " : "")}k.{key}{(Chance(20) ? " AS n" : "")} FROM {from}{(Chance(90) ? " WHERE " + cond : "")})";
            string test = r.Next(5) switch { 0 => $"({list}) IS NULL", 1 => $"NOT ({list})", _ => list };
            if (KeysOr) test = Chance(50) ? $"({test} OR x.EditorID = {Text(Pick(p.EditorIds))})" : $"(x.EditorID LIKE 'changes%' OR {test})";
            string type = held ? $"x.Type = {Text(view.Type)}" : "";
            return Chance(70) ? $"SELECT count(*) AS n, count(DISTINCT x.FormKey) AS k, max(x.EditorID) AS m FROM {first} WHERE {test}{(held && !filled ? " AND " + type : "")};"
                : $"SELECT {test} AS g, count(*) AS n FROM {first}{(held && !filled ? " WHERE " + type : "")} GROUP BY 1;";
        }

        public string Statement()
        {
            if (Chance(20)) return KeyList();
            int depth = r.Next(3);
            switch (r.Next(20))
            {
                case 0 or 1 or 2:
                    {
                        // A WITH part, sometimes by a type's own name
                        var t = Pick(p.Views); string w = r.Next(3) switch { 0 => t.Name.ToLowerInvariant(), 1 => "part", _ => "w" };
                        var b = Any();
                        if (b.Name.Equals(w, StringComparison.OrdinalIgnoreCase) || b.Name.StartsWith(t.Name + "_", StringComparison.OrdinalIgnoreCase)) w = "part";
                        string body = Body(0, "k");
                        if (body.Contains(" " + w + " ", StringComparison.OrdinalIgnoreCase)) w = "part";
                        return $"WITH {w} AS ({body}) SELECT count(*) AS n, count(DISTINCT q.k) AS k, max(b.{Pick(b.Other)}) AS m FROM {b.Name} b {(Chance(70) ? "" : "LEFT ")}JOIN {w} q ON q.k = b.{Key(b)}{(Chance(50) ? " WHERE " + Atom(new() { b with { Alias = "b" } }, depth, false) : "")};";
                    }
                case 3 or 4:
                    {
                        // A view or a table of the query's own
                        var b = Any();
                        string mine = Chance(60) ? "CREATE TEMP VIEW mine AS " : "CREATE TEMP TABLE mine AS ";
                        return $"{mine}{Body(0, "k")}; SELECT count(*) AS n, count(DISTINCT q.k) AS k, (SELECT count(*) FROM mine) AS a FROM {b.Name} b {(Chance(60) ? "" : "LEFT ")}JOIN mine q ON q.k = b.{Key(b)}{(Chance(50) ? " WHERE " + Atom(new() { b with { Alias = "b" } }, depth, false) : "")};";
                    }
                case 5 or 6 or 7:
                    return $"SELECT count(*) AS n, count(DISTINCT k) AS k, max(k) AS m FROM ({Body(depth, "k")} {Pick(new[] { "UNION", "UNION ALL", "EXCEPT", "INTERSECT" })} {Body(depth, "k")});";
                case 8: return $"SELECT 'a' AS w, x.* FROM ({Body(depth, "k")}) x UNION ALL SELECT 'b', y.* FROM ({Body(depth, "k")}) y;";
                default: return Body(depth) + ";";
            }
        }
    }
}
