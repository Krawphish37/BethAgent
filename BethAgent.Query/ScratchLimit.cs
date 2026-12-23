// How much disk BethAgent's working files may take (GAPS S272, 2026-12-22). A query reads records into a database file of
// its plugin (Scratch.cs) and leaves it there, so the next question over the same records is answered at once. Nothing
// limited them: the service empties the folder at a start only, and one that had run for two days held 112 GB of them, a
// single file of 28 GB. Now, after a command that wrote some, the ones used longest ago are dropped until all of them
// together fit the limit: the working files of every game of this home, and the copies a round trip leaves.
//   - The limit is scratchMaxGB in bethagent.json, or a quarter of what the drive has free (these files counted as free), at least
//     4 GB and at most 32 GB. A drive that is nearly full gets less, so that 10 GB of it stay free, but never under 1 GB:
//     a question needs some, and a small read doesn't look at the disk first.
//   - A file in use, by this command or another, is never dropped: each holds its files open (ScratchFile.Hold). So one
//     question may still take more than the limit while it runs (the disk is asked for that first: Session.Reads.cs);
//     its file goes when it is done, or, while the answer has more pages, when a later command is.
//   - A dropped file costs time, never an answer: the records are read again when they are asked for.
using System.Globalization;

namespace BethAgent.Query;

/// <summary>What a trim did: how many were dropped, their bytes, and what is left.</summary>
public readonly record struct ScratchTrimmed(int Dropped, long DroppedBytes, long LeftBytes, long LimitBytes);

public static class ScratchLimit
{
    const long GB = 1L << 30;
    /// <summary>The default limit's least and most, and what of a drive stays free.</summary>
    public const long LeastBytes = 4 * GB, MostBytes = 32 * GB, KeepFreeBytes = 10 * GB;

    /// <summary>The limit in bytes. <paramref name="settingGB"/>: scratchMaxGB, 0 for the default; <paramref name="used"/>:
    /// what the working files take now; <paramref name="free"/>: what their drive has free, below 0 when not known.</summary>
    public static long Bytes(int settingGB, long used, long free)
    {
        long limit = settingGB > 0 ? settingGB * GB : Math.Clamp((used + Math.Max(0, free)) / 4, LeastBytes, MostBytes);
        return free < 0 ? limit : Math.Min(limit, Math.Max(GB, used + free - KeepFreeBytes));
    }

    sealed record Item(string Path, bool Folder, long Bytes, DateTime Used);

    /// <summary>The bytes of a database file and the two SQLite keeps beside it.</summary>
    public static long SizeOf(string file) => new[] { file, file + "-wal", file + "-shm" }.Sum(f => { try { return new FileInfo(f) is { Exists: true } i ? i.Length : 0; } catch (IOException) { return 0; } });

    static List<Item> Items(IEnumerable<string> roots)
    {
        var items = new List<Item>();
        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string query = Path.Combine(root, "query"), copies = Path.Combine(root, "roundtrip");
            if (Directory.Exists(query))
                foreach (string f in Directory.EnumerateFiles(query, "*.db"))
                    items.Add(new Item(f, false, SizeOf(f), File.GetLastAccessTimeUtc(f)));
            if (Directory.Exists(copies))
                foreach (string d in Directory.EnumerateDirectories(copies))
                    items.Add(new Item(d, true, Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Sum(SizeOf1), Directory.GetLastWriteTimeUtc(d)));
        }
        return items;
        static long SizeOf1(string f) { try { return new FileInfo(f).Length; } catch (IOException) { return 0; } }
    }

    /// <summary>What the working files of these scratch folders take now, and their limit.</summary>
    public static (long Used, long Limit) Now(IReadOnlyCollection<string> roots, int settingGB)
    {
        long used = Items(roots).Sum(i => i.Bytes);
        return (used, Bytes(settingGB, used, Free(roots)));
    }

    static long Free(IReadOnlyCollection<string> roots)
    {
        try { return roots.Count == 0 ? -1 : new DriveInfo(Path.GetPathRoot(Path.GetFullPath(roots.First()))!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return -1; }
    }

    /// <summary>Drops the working files used longest ago until the rest fit the limit. Not one in <paramref name="keep"/>
    /// (an answer with more pages), nor one in use. Never throws: a file that can't be dropped stays.</summary>
    /// <param name="limitBytes">For the tests: this limit in place of the setting's.</param>
    public static ScratchTrimmed Trim(IReadOnlyCollection<string> roots, int settingGB, IReadOnlySet<string>? keep = null, long? limitBytes = null)
    {
        int dropped = 0; long bytes = 0, used = 0, limit = 0;
        try
        {
            var items = Items(roots);
            used = items.Sum(i => i.Bytes);
            limit = limitBytes ?? Bytes(settingGB, used, Free(roots));
            foreach (var i in items.OrderBy(i => i.Used))
            {
                if (used <= limit) break;
                if (keep != null && keep.Contains(i.Path) || !(i.Folder ? DropFolder(i.Path) : DropFile(i.Path))) continue;
                dropped++; bytes += i.Bytes; used -= i.Bytes;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new ScratchTrimmed(dropped, bytes, used, limit);
    }

    /// <summary>Drops one database file if nobody has it open: held alone, its side files go first (a write-ahead log left
    /// behind would be read into the next file of that name), then the file itself as the hold ends.</summary>
    internal static bool DropFile(string path)
    {
        try
        {
            using var alone = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            foreach (string side in new[] { path + "-wal", path + "-shm" }) if (File.Exists(side)) File.Delete(side);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Drops a round trip's folder if none of its files is open (a folder with an open file can't be renamed).</summary>
    static bool DropFolder(string path)
    {
        try { string gone = path + ".old-" + Guid.NewGuid().ToString("N")[..8]; Directory.Move(path, gone); Directory.Delete(gone, true); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static string Gb(long bytes) => (bytes / (double)GB).ToString(bytes < 10 * GB ? "0.#" : "N0", CultureInfo.InvariantCulture) + " GB";
}
