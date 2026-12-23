// bethcolumns --partial <Data> <plugins.txt|->
// Every winning partial form of the load order (GAPS S286), as the winners scope shows it, against the record Mutagen's MergeOnto gives:
// each column of its type's view, each of its lists' rows, its JSON and its links. Asked by key, by named columns read from every record's
// bytes, by columns read in two parts, and with the type read whole. Which version lies under it is worked out here, not taken from
// the program. Exit code 1 when a value differs.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using BethAgent;
using BethAgent.Index;
using BethAgent.Query;
using BethAgent.Records;
using Mutagen.Bethesda.Plugins.Records;

static class PartialWinners
{
    /// <summary>A winning partial form laid over the versions before it in the load order, down to the first whole one. Null: it is none,
    /// or one of them is deleted or of another type, or none is whole.</summary>
    /// <param name="down">The versions, the winner first, and which of them is the whole one.</param>
    public static IMajorRecordGetter? Merged(HeaderIndex index, RecordEngine records, RecordRef top, out List<LoadedRecord> down, out int whole)
    {
        down = new(); whole = -1;
        var all = index.Versions(index.FormKeyOf(top))!;
        if (all.Winner < 0 || all.Holders[all.Winner] != top) return null;
        down = all.Holders.Take(all.Winner + 1).Reverse().Where(h => index.Plugins[h.Plugin].InPlay).Select(h => records.Load(h)).ToList();
        if (!down[0].Record.IsPartialForm()) return null;
        whole = down.FindIndex(d => !d.Record.IsPartialForm());
        if (whole < 0) return null;
        string type = down[0].Type;
        if (down.Take(whole + 1).Any(d => d.Type != type || d.Record.IsDeleted)) return null;
        IMajorRecordGetter merged = down[whole].Record;
        for (int i = whole - 1; i >= 0; i--) merged = down[i].Record.MergeOnto(merged);
        return merged;
    }

    public static IEnumerable<RecordRef> Flagged(HeaderIndex index) =>
        from p in index.Plugins where p.Segment != null && p.InPlay from at in Enumerable.Range(0, p.Segment!.Count) where (p.Segment[at].Flags & 0x4000) != 0 select new RecordRef(p.Id, at);

    public static string Text(object? v) => v switch { null => "NULL", byte[] b => Convert.ToHexString(b), double d => d.ToString("R", CultureInfo.InvariantCulture), _ => v.ToString()! };

    public static int Run(string[] args)
    {
        string data = args[0]; string? txt = args[1] == "-" ? null : args[1];
        string work = Path.Combine(Path.GetTempPath(), "bethpartial-" + Environment.ProcessId); var clock = Stopwatch.StartNew();
        var schema = new RecordSchema(Path.Combine(AppContext.BaseDirectory, "schema.db"));
        int faults = 0, laid = 0, not = 0, shown = 0; long values = 0, rows = 0; var types = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Fault(string what) { if (++faults <= 20) Console.WriteLine("FAULT " + (what.Length > 700 ? what[..700] + " …" : what)); }
        try
        {
            using var index = new HeaderIndex(PluginSource.Folder(data), new IndexOptions { ScratchFolder = Path.Combine(work, "index"), VersionText = "bethpartial", StringFiles = new StringFiles(data), PluginsTxt = txt, Refusals = new MutagenRefusals() });
            index.Refresh();
            using var records = new RecordEngine(index, schema, Path.Combine(work, "verify"), data);
            using var maker = new JsonbMaker(c => Functions.RegisterPure(c, "English"));
            int made = 0;
            QueryEngine Engine(bool slow) => new(records, new QueryOptions { ScratchFolder = Path.Combine(work, "sql", (++made).ToString()), PluginsTxt = txt, SlowSeconds = slow ? 0 : 1, HeavySeconds = slow ? 0 : 10 });   // (a heavy type is read by its named columns)
            QueryAnswer Ask(QueryEngine e, string sql)
            {
                var a = e.Run(new QueryRequest { Sql = sql, Scope = ScopeKind.Winners, AllowHeavy = true, PageRows = 10_000_000, MaxChars = int.MaxValue });
                return a.Error == null ? a : throw new InvalidOperationException($"{a.Error}: {sql[..Math.Min(300, sql.Length)]}");
            }
            var byType = new SortedDictionary<string, List<(string Key, IMajorRecordGetter Merged, byte[] Json)>>(StringComparer.Ordinal);
            foreach (var top in Flagged(index).ToList())
            {
                foreach (var h in index.Versions(index.FormKeyOf(top))!.Holders) if (index.Plugins[h.Plugin].InPlay) records.Sessions.Get(index.Plugins[h.Plugin].Name);
                if (Merged(index, records, top, out var down, out _) is not { } merged) { if (down.Count > 0 && down[0].Record.IsPartialForm()) not++; continue; }
                laid++; string type = down[0].Type; types[type] = types.GetValueOrDefault(type) + 1;
                if (!byType.TryGetValue(type, out var list)) byType[type] = list = new();
                list.Add((index.FormKeyOf(top), merged, Encoding.UTF8.GetBytes(records.Json(merged, type).ToJsonString())));
            }
            foreach (var (type, list) in byType)
            {
                // (a type read whole by its JSON for each of its lists takes minutes over tens of thousands of big records: Starfield's cells)
                int all = index.Plugins.Where(p => p.InPlay && p.Segment != null).Sum(p => p.Segment!.EntriesOf(schema.SignatureOf(type)!).Count());
                bool big = all > 20_000;
                Console.WriteLine($"{type}: {list.Count} of {all:N0} records{(big ? ": by key and by named columns, not read whole" : "")}, {clock.Elapsed.TotalSeconds:N0} s");
                using var by = Engine(false); using var slow = Engine(true); using var whole = Engine(false);
                var cat = by.Views.Catalog(type); string keys = string.Join(", ", list.Select(x => $"'{x.Key}'"));
                // (written so that it isn't read by key: every record of the type is)
                string those = $" WHERE FormKey || '' IN ({keys})";
                // The type's own view: every column, in four ways
                var cols = cat.Typed.Columns.Where(c => c.Kind != "Json").Select(c => c.Name).ToList();
                string select = $"SELECT FormKey, EditorID, {string.Join(", ", cols.Select(SqlText.Name))} FROM {type}", sql = JsonbMaker.ProjectSql(ViewBuilder.ProjectionExprs(cat.Typed, cols, "English"));
                var want = list.ToDictionary(x => x.Key, x => new object?[] { x.Merged.EditorID }.Concat(maker.Project(x.Json, sql, cols.Count)).ToArray(), StringComparer.OrdinalIgnoreCase);
                void Same(string how, QueryAnswer a)
                {
                    var got = a.Rows.Where(r => want.ContainsKey((string)r[0]!)).GroupBy(r => (string)r[0]!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
                    foreach (var (key, w) in want)
                    {
                        if (!got.TryGetValue(key, out var r) || r.Count != 1) { Fault($"{type} {key}, {how}: {(r?.Count ?? 0)} rows"); continue; }
                        for (int i = 0; i < w.Length; i++, values++) if (Text(r[0][i + 1]) != Text(w[i])) Fault($"{type} {key}, {how}: {(i == 0 ? "EditorID" : cols[i - 1])} is {Text(r[0][i + 1])}, right {Text(w[i])}");
                    }
                }
                Same("by key", Ask(by, $"{select} WHERE FormKey IN ({keys});"));
                Ask(slow, $"SELECT {string.Join(", ", cols.Where((_, i) => i % 3 == 0).Take(20).Select(c => $"count({SqlText.Name(c)})"))} FROM {type};");
                Same("its columns read in two parts", Ask(slow, select + those + ";"));
                var json = Ask(big ? by : whole, $"SELECT FormKey, Json FROM {type}{(big ? $" WHERE FormKey IN ({keys})" : those)};").Rows.ToLookup(r => (string)r[0]!, r => (string)r[1]!, StringComparer.OrdinalIgnoreCase);
                if (!big) Same("read whole", Ask(whole, select + those + ";"));
                foreach (var x in list)
                {
                    values++;
                    if (json[x.Key].Count() != 1 || !JsonNode.DeepEquals(JsonNode.Parse(json[x.Key].First()), JsonNode.Parse(x.Json))) Fault($"{type} {x.Key}: its Json isn't the merged record's");
                }
                // Each list
                foreach (var v in cat.Lists.Values)
                {
                    var own = v.Columns.Where(c => c.Kind != "Json").Select(c => c.Name).ToList(); int k = v.Lists.Count;
                    string listSql = ViewBuilder.ListProjectSql(v, own, "English"), ask = $"SELECT FormKey, {string.Join(", ", Enumerable.Range(1, k).Select(i => i == 1 ? "Idx" : "Idx" + i).Concat(own.Select(SqlText.Name)))} FROM {v.Name}";
                    var right = list.ToDictionary(x => x.Key, x => maker.ProjectRows(x.Json, listSql, own.Count + k + 1).Select(r => string.Join(" | ", r.Take(k + own.Count).Select(Text))).Order(StringComparer.Ordinal).ToList(), StringComparer.OrdinalIgnoreCase);
                    foreach (var (how, e, where) in new[] { ("by key", by, $" WHERE FormKey IN ({keys})"), ("by its subrecords", slow, those), ("read whole", whole, those) })
                    {
                        if (big && how != "by key") continue;
                        var got = Ask(e, ask + where + ";").Rows.ToLookup(r => (string)r[0]!, r => string.Join(" | ", r.Skip(1).Select(Text)), StringComparer.OrdinalIgnoreCase);
                        foreach (var (key, w) in right)
                        {
                            var g = got[key].Order(StringComparer.Ordinal).ToList(); rows += w.Count;
                            if (!g.SequenceEqual(w)) Fault($"{v.Name} {key}, {how}: {g.Count} rows, right {w.Count}: {g.Except(w).FirstOrDefault() ?? "(none more)"} / {w.Except(g).FirstOrDefault() ?? "(none missing)"}");
                        }
                    }
                }
                // Its links (the type named: one too big to be read among others is read when it is)
                var links = Ask(by, $"SELECT FromKey, ToKey, Path FROM Links WHERE FromType = '{type}' AND FromKey IN ({keys});").Rows.ToLookup(r => (string)r[0]!, r => r[1] + " " + r[2], StringComparer.OrdinalIgnoreCase);
                foreach (var x in list)
                {
                    var w = (LinkWalker.Walk(x.Json, out _) is { } lines ? LinkWalker.Lines(lines).Select(l => index.SeenKeyOrSame(l.ToKey) + " " + l.Path) : Array.Empty<string>()).Order(StringComparer.Ordinal).ToList(); rows += w.Count;
                    if (!links[x.Key].Order(StringComparer.Ordinal).SequenceEqual(w)) Fault($"Links from {type} {x.Key}: {links[x.Key].Count()}, right {w.Count}");
                }
                shown += list.Count;
            }
        }
        finally { try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        Console.WriteLine($"{(faults == 0 ? "PASS" : "FAIL")}  {GameInfo.Pack}: {laid} winning partial forms ({string.Join(", ", types.Select(t => $"{t.Key} {t.Value}"))}) as the winners scope shows them, against Mutagen's MergeOnto: {values:N0} values and {rows:N0} rows of lists and links, {faults} differ"
            + $"{(not > 0 ? $"; {not} have nothing they can be laid over" : "")}; {clock.Elapsed.TotalSeconds:N0} s");
        return faults == 0 ? 0 : 1;
    }
}
