// GAPS S272: the working files on disk have a limit. The numbers of the limit; which files a trim drops (the ones used
// longest ago, with their side files; never one in use or kept); and queries that go on answering right while their own
// files are dropped after each of them, one after another and several at once.
using System.Collections.Concurrent;
using static BethAgent.Query.Tests.Ctx;

namespace BethAgent.Query.Tests;

static class ScratchLimitTests
{
    const long GB = 1L << 30;

    public static string Run(Ctx c)
    {
        // The limit itself: a quarter of the free space with these files counted as free, 4 to 32 GB; 10 GB stay free
        void Limit(int setting, long used, long free, double want) =>
            Check(ScratchLimit.Bytes(setting, used * GB, free * GB) == (long)(want * GB), $"limit for setting {setting}, {used} GB used, {free} GB free: {ScratchLimit.Gb(ScratchLimit.Bytes(setting, used * GB, free * GB))}, expected {want}");
        Limit(0, 20, 216, 32); Limit(0, 0, 40, 10); Limit(0, 0, 14, 4); Limit(0, 10, 8, 4.5); Limit(0, 3, 2, 1);
        Limit(15, 100, 90, 15); Limit(100, 50, 5, 45); Limit(100, 5, 500, 100);
        Check(ScratchLimit.Bytes(0, 0, -1) == 4 * GB, "a drive whose free space isn't known: the least");

        // Which files go
        string root = Path.Combine(c.Work, "limit-files"), query = Path.Combine(root, "query"), copies = Path.Combine(root, "roundtrip");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(query); Directory.CreateDirectory(Path.Combine(copies, "a-1"));
        string Db(string name, int hoursAgo)
        {
            string f = Path.Combine(query, name + ".db");
            File.WriteAllBytes(f, new byte[1 << 20]); File.WriteAllBytes(f + "-wal", new byte[1 << 10]);
            File.SetLastAccessTimeUtc(f, DateTime.UtcNow.AddHours(-hoursAgo));
            return f;
        }
        string old = Db("old", 9), held = Db("held", 8), kept = Db("kept", 7), mid = Db("mid", 5), now = Db("now", 0);
        File.WriteAllBytes(Path.Combine(copies, "a-1", "a.esm"), new byte[1 << 20]);
        Directory.SetLastWriteTimeUtc(Path.Combine(copies, "a-1"), DateTime.UtcNow.AddHours(-6));
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var t = ScratchLimit.Trim(new[] { root }, 0, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { kept }, (long)(3.5 * (1 << 20)));
            Check(!File.Exists(old) && !File.Exists(old + "-wal") && !File.Exists(mid) && !Directory.Exists(Path.Combine(copies, "a-1")) && File.Exists(held) && File.Exists(kept) && File.Exists(now) && t.Dropped == 3,
                $"dropped {t.Dropped}: left {string.Join(", ", Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).Select(Path.GetFileName))}");
            Check(ScratchLimit.Trim(new[] { root }, 0, null, 4L << 20).Dropped == 0, "a second trim under the limit drops nothing");
        }

        // Queries whose files go after each of them (a limit of nothing)
        string folder = Path.Combine(c.Work, "limit-queries"); if (Directory.Exists(folder)) Directory.Delete(folder, true);
        string scratch = Path.Combine(folder, "query");
        using var engine = new QueryEngine(c.Records, new QueryOptions { ScratchFolder = scratch, ScratchLimit = () => (new[] { folder }, 0), ScratchLimitBytes = 0 });
        int Files() => Directory.Exists(scratch) ? Directory.EnumerateFiles(scratch, "*.db").Count() : 0;
        QueryAnswer Ask(string sql, string plugin, int page = 1000, string? cursor = null) => Must(engine.Run(new QueryRequest { Sql = sql, Plugins = new[] { plugin }, PageRows = page, Cursor = cursor }), sql);
        const string names = "SELECT EditorID, Json ->> '$.EditorID' FROM Weapon ORDER BY 1";
        var first = Ask(names, "kgcdoom.esm");
        Check(first.Rows.Count > 1 && first.Rows.All(r => Equals(r[0], r[1])) && Files() == 0, $"{first.Rows.Count} rows, {Files()} files left after a query past the limit");
        // More pages: its file stays for them, and goes with a later command
        var page1 = Ask(names, "kgcdoom.esm", 1);
        Check(page1.Rows.Count == 1 && Files() == 1, $"an answer with more pages leaves {Files()} file(s)");
        var page2 = Ask(names, "kgcdoom.esm", 1, page1.CursorAt(1));
        Check(Equals(page2.Rows[0][0], first.Rows[1][0]), "the second page is the second row");
        Ask("SELECT count(*), max(Json) FROM Weapon", "atom74.esm");
        Check(Files() == 0, $"{Files()} file(s) left after another command");
        // Several at once over the same file, each dropping it as it ends
        var wrong = new ConcurrentQueue<string>();
        string want = string.Join("|", first.Rows.Select(r => r[1]));
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var a = engine.Run(new QueryRequest { Sql = names, Plugins = new[] { "kgcdoom.esm" }, PageRows = 1000 });
            if (a.Error != null || string.Join("|", a.Rows.Select(r => r[1])) != want) wrong.Enqueue(a.Error ?? "other rows");
        });
        Check(wrong.IsEmpty, $"{wrong.Count} of 40 queries at once went wrong: {string.Join("; ", wrong.Distinct().Take(3))}");
        return $"the limit's numbers; 3 of 6 working files dropped, by last use, not one in use or kept; {first.Rows.Count} weapons answered with every file dropped after its query, page by page, and by 40 queries four at a time";
    }
}
