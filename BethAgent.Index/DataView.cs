// What lies in a game's Data folder, as the game sees it. For most people that is the folder itself. For someone who uses Mod
// Organizer 2 (MO2) it is more: MO2 leaves the game's folder alone, keeps every mod in a folder of its own, and shows the game
// the merged folder while it runs. With the setting mo2 (SetMO2) BethAgent merges the same folders by the same rules, read from
// MO2's own files at every question (Mo2.cs), so nothing has to be started from MO2. Every reader asks this class for the
// files of Data, and gets the place where each one really lies.
using System.Collections.Concurrent;

namespace BethAgent.Index;

/// <summary>The files of one Data folder.</summary>
public abstract class DataView
{
    static readonly ConcurrentDictionary<string, MergedData> Merged = new(StringComparer.OrdinalIgnoreCase);

    static string Key(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    /// <summary>The files of this Data folder: merged with an MO2 instance's mods where <see cref="Use"/> named one, else the folder as it is.</summary>
    public static DataView Of(string dataFolder) => Merged.TryGetValue(Key(dataFolder), out var m) ? m : new PlainData(Path.GetFullPath(dataFolder));

    /// <summary>From now on this Data folder is merged as <paramref name="view"/> says; null: the folder as it is again.</summary>
    public static void Use(string dataFolder, MergedData? view)
    {
        if (view == null) Merged.TryRemove(Key(dataFolder), out _); else Merged[Key(dataFolder)] = view;
    }

    /// <summary>The Data folder itself, full. A path under it names a file of the view, wherever that file lies.</summary>
    public abstract string Folder { get; }

    /// <summary>The files right in Data (plugins, archives), each where it really lies.</summary>
    public abstract IEnumerable<string> TopFiles(string pattern = "*");

    /// <summary>The files right in one folder of Data ("Strings"), each where it really lies.</summary>
    public abstract IEnumerable<string> FilesIn(string relativeFolder, string pattern = "*");

    /// <summary>Every file below Data's own folders: its path in Data, and where it really lies.</summary>
    public abstract IEnumerable<(string Relative, string Full)> Loose();

    /// <summary>Where the file of this path in Data really lies, or null when there is none.</summary>
    public abstract string? Find(string relative);

    /// <summary>The same; a file that isn't there is given its place in the Data folder.</summary>
    public string Place(string relative) => Find(relative) ?? Path.Combine(Folder, relative);

    /// <summary>True when Data has this folder.</summary>
    public abstract bool HasFolder(string relativeFolder);

    /// <summary>Whether this file is one of those right in Data (a plugin's own path).</summary>
    public abstract bool IsTop(string fullPath);

    /// <summary>The mod this file comes from ("MO2 mod SkyUI", "MO2's overwrite folder"); null: from the game's own Data folder.</summary>
    public virtual string? ModOf(string fullPath) => null;

    /// <summary>A file of the user's that stands in for the game's own (the profile's plugins.txt, its ini): the path to read, or the one given.</summary>
    public virtual string InsteadOf(string path) => path;

    /// <summary>Looks again: what was added, taken out or switched off since. Nothing to do for a plain folder.</summary>
    public virtual void Refresh() { }

    /// <summary>What Mutagen is given to read this Data folder with; null: the disk as it is.</summary>
    public virtual System.IO.Abstractions.IFileSystem? FileSystem => null;

    /// <summary>What a path under <see cref="Folder"/> is in the view: the real place of the file, or the path itself when it isn't one of Data's.</summary>
    public virtual string Real(string path) => path;
}

/// <summary>A Data folder with nothing merged into it.</summary>
sealed class PlainData : DataView
{
    public PlainData(string folder) { Folder = folder; }
    public override string Folder { get; }

    public override IEnumerable<string> TopFiles(string pattern) => Directory.Exists(Folder) ? Directory.EnumerateFiles(Folder, pattern) : Array.Empty<string>();

    public override IEnumerable<string> FilesIn(string relativeFolder, string pattern) =>
        Path.Combine(Folder, relativeFolder) is var f && Directory.Exists(f) ? Directory.EnumerateFiles(f, pattern) : Array.Empty<string>();

    public override bool HasFolder(string relativeFolder) => Directory.Exists(Path.Combine(Folder, relativeFolder));

    public override IEnumerable<(string, string)> Loose() => Directory.Exists(Folder) ? MergedData.Below(Folder, null) : Array.Empty<(string, string)>();

    public override string? Find(string relative) => Path.Combine(Folder, relative) is var p && File.Exists(p) ? p : null;

    public override bool IsTop(string fullPath) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(fullPath)) ?? ""), Path.TrimEndingDirectorySeparator(Folder), StringComparison.OrdinalIgnoreCase);
}

/// <summary>One folder of the merge: what to call it, and where it is.</summary>
public sealed record DataLayer(string Folder, string? Name);

/// <summary>What is merged: the folders, the first of which wins, and what is left out of them.</summary>
/// <param name="Layers">MO2's overwrite folder, then the mods that are on, the one highest in its list first. The game's own Data comes after them.</param>
/// <param name="SkipSuffixes">Endings of files that aren't shown (.mohidden).</param>
/// <param name="SkipFolders">Names of folders that aren't shown (.git).</param>
/// <param name="Instead">Files of the profile that stand in for the game's own, by the game's path.</param>
public sealed record MergePlan(IReadOnlyList<DataLayer> Layers, IReadOnlyList<string> SkipSuffixes, IReadOnlyList<string> SkipFolders, IReadOnlyDictionary<string, string> Instead);

/// <summary>A Data folder with the folders of a mod manager laid over it.</summary>
public sealed class MergedData : DataView
{
    readonly Func<MergePlan> _plan;
    volatile Snapshot _now;
    readonly MergedFileSystem _fs;

    /// <param name="folder">The game's Data folder.</param>
    /// <param name="plan">Reads the mod manager's files: asked at every <see cref="Refresh"/>.</param>
    public MergedData(string folder, Func<MergePlan> plan)
    {
        Folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); _plan = plan; _fs = new MergedFileSystem(this);
        _now = new Snapshot(this, plan());
    }

    public override string Folder { get; }
    public override System.IO.Abstractions.IFileSystem FileSystem => _fs;
    public MergePlan Plan => _now.Plan;

    /// <summary>MO2's files are read again, and which files lie right in each folder: some milliseconds for a hundred mods.</summary>
    public override void Refresh() => _now = new Snapshot(this, _plan());

    /// <summary>The state at one moment: one question sees one state, whatever MO2 does meanwhile.</summary>
    sealed class Snapshot
    {
        public readonly MergePlan Plan;
        /// <summary>Every folder of the merge in order, the game's own last.</summary>
        public readonly DataLayer[] Layers;
        /// <summary>The files right in Data, by name.</summary>
        public readonly Dictionary<string, (string Full, int Layer)> Top = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>The folders right in each layer, so that a file is looked for only where its first folder is.</summary>
        public readonly HashSet<string>[] Folders;

        public Snapshot(MergedData of, MergePlan plan)
        {
            Plan = plan;
            Layers = plan.Layers.Append(new DataLayer(of.Folder, null)).ToArray();
            Folders = new HashSet<string>[Layers.Length];
            var files = new List<string>[Layers.Length];
            Parallel.For(0, Layers.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) }, i =>
            {
                var here = files[i] = new List<string>();
                var dirs = Folders[i] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                // The game's own folder isn't filtered: MO2 leaves out what lies in its own folders
                bool own = Layers[i].Name == null;
                try
                {
                    foreach (var e in new DirectoryInfo(Layers[i].Folder).EnumerateFileSystemInfos())
                        if (e.Attributes.HasFlag(FileAttributes.Directory)) { if (own || !SkipsFolder(plan, e.Name)) dirs.Add(e.Name); }
                        else if (own || !SkipsFile(plan, e.Name)) here.Add(e.FullName);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            });
            for (int i = 0; i < Layers.Length; i++)
                foreach (string f in files[i]) Top.TryAdd(Path.GetFileName(f), (f, i));
        }
    }

    internal static bool SkipsFolder(MergePlan plan, string name) => plan.SkipFolders.Any(s => name.Equals(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>A file MO2 doesn't show: hidden by its ending. (A folder that ends so is shown, and a mod's meta.ini too: seen in MO2 2.5.2.)</summary>
    internal static bool SkipsFile(MergePlan plan, string name) => plan.SkipSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    static bool Fits(string name, string pattern) => pattern == "*" || System.IO.Enumeration.FileSystemName.MatchesWin32Expression(System.IO.Enumeration.FileSystemName.TranslateWin32Expression(pattern), name);

    public override IEnumerable<string> TopFiles(string pattern) => _now.Top.Where(t => Fits(t.Key, pattern)).Select(t => t.Value.Full);

    public override IEnumerable<string> FilesIn(string relativeFolder, string pattern) => Entries(relativeFolder, pattern).Select(e => e.Full);

    /// <summary>The files right in a folder of Data, by name; the first layer that has one wins.</summary>
    internal IEnumerable<(string Name, string Full)> Entries(string relativeFolder, string pattern)
    {
        var now = _now; string rel = relativeFolder.Trim('\\', '/');
        if (rel.Length == 0) { foreach (var t in now.Top) if (Fits(t.Key, pattern)) yield return (t.Key, t.Value.Full); yield break; }
        string first = rel.Split('\\', '/')[0];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < now.Layers.Length; i++)
        {
            if (!now.Folders[i].Contains(first)) continue;
            string folder = Path.Combine(now.Layers[i].Folder, rel);
            if (!Directory.Exists(folder)) continue;
            foreach (string f in Directory.EnumerateFiles(folder, pattern))
                if (Path.GetFileName(f) is var name && (now.Layers[i].Name == null || !SkipsFile(now.Plan, name)) && seen.Add(name)) yield return (name, f);
        }
    }

    public override bool HasFolder(string relativeFolder)
    {
        var now = _now; string rel = relativeFolder.Trim('\\', '/');
        if (rel.Length == 0) return true;
        string first = rel.Split('\\', '/')[0];
        return Enumerable.Range(0, now.Layers.Length).Any(i => now.Folders[i].Contains(first) && Directory.Exists(Path.Combine(now.Layers[i].Folder, rel)));
    }

    public override IEnumerable<(string Relative, string Full)> Loose()
    {
        var now = _now;
        var each = new List<(string, string)>[now.Layers.Length];
        Parallel.For(0, now.Layers.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) },
            i => each[i] = Below(now.Layers[i].Folder, now.Layers[i].Name == null ? null : now.Plan).ToList());
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in each) foreach (var (rel, full) in layer) if (seen.Add(rel)) yield return (rel, full);
    }

    /// <summary>Every file below a folder's own folders. <paramref name="plan"/>: what to leave out (null: nothing).</summary>
    internal static IEnumerable<(string Relative, string Full)> Below(string folder, MergePlan? plan)
    {
        var all = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        var found = new List<(string, string)>();
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                if (plan != null && SkipsFolder(plan, Path.GetFileName(dir))) continue;
                try
                {
                    var files = new System.IO.Enumeration.FileSystemEnumerable<string>(dir, (ref System.IO.Enumeration.FileSystemEntry e) => e.ToFullPath(), all)
                    {
                        ShouldIncludePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => !e.IsDirectory && (plan == null || !SkipsFile(plan, e.FileName.ToString())),
                        ShouldRecursePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => plan == null || !SkipsFolder(plan, e.FileName.ToString()),
                    };
                    foreach (string f in files) found.Add((Path.GetRelativePath(folder, f), f));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found;
    }

    public override string? Find(string relative)
    {
        var now = _now; string rel = relative.Replace('/', '\\').Trim('\\');
        int cut = rel.IndexOf('\\');
        if (cut < 0) return now.Top.TryGetValue(rel, out var t) ? t.Full : null;
        string first = rel[..cut];
        var parts = rel.Split('\\');
        for (int i = 0; i < now.Layers.Length; i++)
        {
            if (!now.Folders[i].Contains(first)) continue;
            if (now.Layers[i].Name != null && (SkipsFile(now.Plan, parts[^1]) || parts[..^1].Any(p => SkipsFolder(now.Plan, p)))) continue;
            string full = Path.Combine(now.Layers[i].Folder, rel);
            if (File.Exists(full)) return full;
        }
        return null;
    }

    public override bool IsTop(string fullPath) =>
        _now.Top.TryGetValue(Path.GetFileName(fullPath), out var t) && t.Full.Equals(Path.GetFullPath(fullPath), StringComparison.OrdinalIgnoreCase);

    public override string? ModOf(string fullPath)
    {
        string full = Path.GetFullPath(fullPath);
        foreach (var l in _now.Layers)
            if (l.Name != null && full.StartsWith(Path.TrimEndingDirectorySeparator(l.Folder) + "\\", StringComparison.OrdinalIgnoreCase)) return l.Name;
        return null;
    }

    public override string InsteadOf(string path) => _now.Plan.Instead.TryGetValue(Path.GetFullPath(path), out var p) ? p : path;

    /// <summary>The path in Data of a path under the Data folder, or null when it is somewhere else. "" is the folder itself.</summary>
    internal string? Relative(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return full.Equals(Folder, StringComparison.OrdinalIgnoreCase) ? "" : full.StartsWith(Folder + "\\", StringComparison.OrdinalIgnoreCase) ? full[(Folder.Length + 1)..] : null;
    }

    public override string Real(string path) => Relative(path) is { Length: > 0 } rel ? Find(rel) ?? path : InsteadOf(path);
}
