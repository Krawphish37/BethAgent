// Which of two archives that hold one path the game takes the file from, and which archives it loads without a plugin
// (GAPS S282). archive's extract and show choose by it, and FileFinder asks it about archives no plugin is named for.
//  - An archive is loaded with the plugin it is named for, so of two plugins' archives the later plugin's wins (in New Vegas and
//    Fallout 3 only against the main plugin's: of two mods' or DLCs' it isn't known).
//  - Of the game's own archives in Starfield, Fallout 4 and Skyrim: a patch archive ("Starfield - TerrainPatch.ba2"; the ini
//    doesn't list every one of them), then the one that comes later in the ini's lists.
//  - New Vegas and Fallout 3 put their "Fallout - ..." archives behind one another and take the first that holds a file, so of
//    those the first in the ini's SArchiveList wins. New Vegas loads Update.bsa by that name, with no plugin, before all of them.
//  - Fallout 3 keeps its archives in the order it opened them, those of the ini's list before any plugin's, and takes the first
//    that holds a file; but it asks the one it used last before that. So between archives of different plugins the answer says
//    that it isn't known, and takes the game's own copy (GAPS S283, read in the installed Fallout3.exe).
//  - New Vegas puts an archive with "Fallo" in its name behind its "Fallout - ..." ones, whatever plugin it is loaded with (S283).
//  - Everything else isn't known, and the answer says so: two archives of one mod, Oblivion's order, Update.bsa beside an
//    archive of a DLC.
using System.Text;
using System.Text.RegularExpressions;
using BethAgent.Index;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives;
using Mutagen.Bethesda.Inis;

namespace BethAgent.Reports;

public sealed partial class ArchiveOrder
{
    /// <summary>New Vegas and Fallout 3: one engine, with SArchiveList in its ini.</summary>
    static readonly bool Older = GameInfo.Category == GameCategory.Fallout3, Vegas = GameInfo.Pack == "FalloutNV", Fallout3 = GameInfo.Pack == "Fallout3";

    readonly HeaderIndex _index;
    readonly string _dataFolder;
    List<(string Ini, List<string> Names)>? _lists;
    readonly Dictionary<string, (string From, IReadOnlyList<(string Archive, string Why)> Others)> _chosen = new(StringComparer.OrdinalIgnoreCase);

    public ArchiveOrder(ReportSession s) { _index = s.Index; _dataFolder = s.DataFolder; }

    /// <summary>True for Update.bsa in New Vegas: the game's own archive, which it loads by that name (Fallout 3's program
    /// doesn't know the name). (Skyrim's Update.esm is a plugin, and an archive of its name is that plugin's.)</summary>
    public static bool IsGameUpdate(string archiveFileName) => Vegas && archiveFileName.Equals("Update.bsa", StringComparison.OrdinalIgnoreCase);

    /// <summary>The plugin name an archive's file name carries (<see cref="GameInfo.ArchiveStem"/>); Update.bsa is the game's own.</summary>
    public static string StemOf(string archiveFileName) =>
        IsGameUpdate(archiveFileName) ? Path.GetFileNameWithoutExtension(GameInfo.MainPlugin) : GameInfo.ArchiveStem(archiveFileName);

    /// <summary>True when the game loads the plugin, and its archives with it: it is enabled and its masters are there. A plugin
    /// that Mutagen refuses to read is loaded by the game all the same.</summary>
    public static bool Loads(IndexedPlugin p) => p.Order.Enabled && !p.CantLoad;

    /// <summary>True when the game's ini lists the archive: it is loaded whatever plugin there is.</summary>
    public bool InIni(string archiveFileName) => Lists.Any(l => l.Names.Contains(archiveFileName, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// The archive a path is taken from that several archives hold (their full paths), and why it isn't taken from each of the
    /// others: the one that none of the others beats, or the first of those where the order isn't known.
    /// </summary>
    /// <param name="inData">False for archives outside Data: the game doesn't load them, so no order is known.</param>
    public (string From, IReadOnlyList<(string Archive, string Why)> Others) Choose(IReadOnlyList<string> archives, bool inData)
    {
        string key = string.Join("|", archives);
        if (_chosen.TryGetValue(key, out var have)) return have;
        var names = archives.Select(a => Path.GetFileName(a)).ToList();
        int at = inData ? names.FindIndex(x => names.All(y => y == x || Beats(y, x, out _) <= 0)) : 0;
        // (Fallout 3: the game's own, which it opened first)
        if (Fallout3 && inData && names.FindIndex(x => Listed(x) && names.All(y => y == x || Beats(y, x, out _) <= 0)) is >= 0 and var own) at = own;
        if (at < 0) at = 0;
        var others = new List<(string Archive, string Why)>();
        for (int i = 0; i < names.Count; i++)
        {
            if (i == at) continue;
            string why = "";
            bool known = inData && Beats(names[at], names[i], out why) > 0;
            others.Add((names[i], known ? why : $"which of the two the game uses isn't known, so {names[at]} was chosen"
                + (Fallout3 && inData && Listed(names[at]) && !Listed(names[i]) ? ": Fallout 3 takes the first archive it opened that holds a file, and it opens its own first, but it asks the archive it used last before that" : "")));
        }
        return _chosen[key] = (archives[at], others);
    }

    /// <summary>Which of two archives of Data that hold one path the game loads it from: 1 the first, -1 the second, 0 when
    /// that isn't known.</summary>
    int Beats(string first, string second, out string why)
    {
        why = "";
        // The plugin each archive is loaded with, when the game has it
        IndexedPlugin? Loaded(string archive) => FileFinder.OwnerOf(_index, archive) is { } p && Loads(p) ? p : null;
        var a = Loaded(first); var b = Loaded(second);
        if (a == null || b == null)
        {
            if (a == null && b == null) return 0;
            string none = a == null ? first : second;
            if (InIni(none)) return 0; // loaded too, by the ini: its place beside a plugin's archive isn't known
            why = $"{none} belongs to no loaded plugin";
            return a == null ? -1 : 1;
        }
        if (GameInfo.Pack.Equals("Oblivion", StringComparison.Ordinal)) return 0;
        if (a.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase))
            return a.Name.Equals(GameInfo.MainPlugin, StringComparison.OrdinalIgnoreCase) ? OfTheGame(first, second, out why) : 0;
        if (a.Order.Position == b.Order.Position) return 0;
        if (Fallout3) return 0; // the archive used last is asked first, whichever that was
        // (two mods' archives in New Vegas: which stands in front depends on how the game was given their paths, by its code)
        if (Vegas && !a.Name.Equals(GameInfo.MainPlugin, StringComparison.OrdinalIgnoreCase) && !b.Name.Equals(GameInfo.MainPlugin, StringComparison.OrdinalIgnoreCase)) return 0;
        // (its own "Fallout - ..." archives stand in front of any other with "Fallo" in the name)
        if (Vegas && (Own(first) && Fallo(second) || Own(second) && Fallo(first)))
        {
            why = $"New Vegas puts an archive with \"Fallo\" in its name behind its own \"{GameInfo.MainArchives} - ...\" archives, so it uses the file of {(Own(first) ? first : second)}";
            return Own(first) ? 1 : -1;
        }
        if (IsGameUpdate(first) && PluginSets.IsOfficial(b.Name) || IsGameUpdate(second) && PluginSets.IsOfficial(a.Name)) return 0;
        bool later = a.Order.Position > b.Order.Position;
        why = $"{(later ? a.Name : b.Name)} loads after {(later ? b.Name : a.Name)}, so the game uses its file";
        return later ? 1 : -1;
    }

    /// <summary>The same for two archives of the game's main plugin.</summary>
    int OfTheGame(string first, string second, out string why)
    {
        why = "";
        if (IsGameUpdate(first) || IsGameUpdate(second))
        {
            why = $"the game takes Update.bsa's files before those of its \"{GameInfo.MainArchives} - ...\" archives";
            return IsGameUpdate(first) ? 1 : -1;
        }
        if (!Older && IsPatch(first) != IsPatch(second))
        {
            why = $"{(IsPatch(first) ? first : second)} is the game's own patch archive, so the game uses its file";
            return IsPatch(first) ? 1 : -1;
        }
        return ByLists(first, second, out why);
    }

    /// <summary>One of the "Fallout - ..." archives of the game itself.</summary>
    static bool Own(string archive) => archive.StartsWith(GameInfo.MainArchives + " - ", StringComparison.OrdinalIgnoreCase);
    static bool Fallo(string archive) => !Own(archive) && archive.Contains("Fallo", StringComparison.Ordinal);
    /// <summary>In the ini's list of archives; with no ini to read, the game's own archives by their names.</summary>
    bool Listed(string archive) => Lists.Count > 0 ? InIni(archive) : Own(archive);

    /// <summary>Two archives of the game by their places in an ini's list.</summary>
    int ByLists(string first, string second, out string why)
    {
        why = "";
        foreach (var (ini, names) in Lists)
        {
            int i = names.FindIndex(n => n.Equals(first, StringComparison.OrdinalIgnoreCase)), j = names.FindIndex(n => n.Equals(second, StringComparison.OrdinalIgnoreCase));
            if (i < 0 || j < 0) continue;
            bool one = Older ? i < j : i > j;
            why = $"{(one ? first : second)} comes {(Older ? "before" : "after")} {(one ? second : first)} in {ini}'s list of archives, so the game uses its file";
            return one ? 1 : -1;
        }
        return 0;
    }

    /// <summary>One of the game's own patch archives ("Fallout4 - TexturesPatch.ba2", "Skyrim - Patch.bsa").</summary>
    static bool IsPatch(string archive) =>
        archive.StartsWith(GameInfo.MainArchives + " - ", StringComparison.OrdinalIgnoreCase) && archive.IndexOf("Patch", GameInfo.MainArchives.Length + 3, StringComparison.OrdinalIgnoreCase) >= 0;

    // ------------------------------------------------------------------ The ini's lists
    List<(string Ini, List<string> Names)> Lists => _lists ??= ReadLists(_dataFolder);

    [GeneratedRegex(@"^[ \t]*SArchiveList[ \t]*=", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)] private static partial Regex OlderKey();

    static GameRelease ReleaseOf(string dataFolder) => BethAgent.Index.LoadOrder.Edition(dataFolder) is { Length: > 0 } edition && Enum.TryParse<GameRelease>(edition, out var of) ? of : GameInfo.Release;

    /// <summary>The ini files that may list archives, in the order they count.</summary>
    public static List<string> IniFiles(string dataFolder)
    {
        string? typical = null;
        try { typical = Ini.TryGetTypicalPath(ReleaseOf(dataFolder))?.Path; } catch (Exception e) when (e is not OutOfMemoryException) { }
        // Mutagen's name of the ini, and the one New Vegas and Fallout 3 give it (Fallout.ini)
        var names = new[] { Path.GetFileNameWithoutExtension(typical), GameInfo.MainArchives }.Where(n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var files = new List<string>();
        // (Starfield's own ini, and Fallout 4 VR's, lies in the game's folder alone: in My Games the player has the Custom.ini and the Prefs.ini)
        string? player = BethAgent.Records.StringFiles.PlayerInis(ReleaseOf(dataFolder));
        if (player != null) foreach (var n in names) { files.Add(Path.Combine(player, n + "Custom.ini")); if (player.Equals(Path.GetDirectoryName(typical), StringComparison.OrdinalIgnoreCase)) files.Add(Path.Combine(player, n + ".ini")); }
        if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder))) is { Length: > 0 } game) foreach (var n in names) { files.Add(Path.Combine(game, n + ".ini")); files.Add(Path.Combine(game, n + "_Default.ini")); }
        return files;
    }

    /// <summary>The archives the game's ini files list, in order, one list for each file that has any: the player's own in My
    /// Games first (Skyrim's Custom.ini before its Skyrim.ini), then the game folder's (Starfield.ini, Fallout_default.ini). They
    /// are read with Mutagen's <c>Archive.GetIniListings</c>.</summary>
    static List<(string Ini, List<string> Names)> ReadLists(string dataFolder)
    {
        var release = ReleaseOf(dataFolder);
        var lists = new List<(string Ini, List<string> Names)>();
        // (an MO2 profile may have ini files of its own, which stand in for those in My Games)
        var data = DataView.Of(dataFolder);
        foreach (var file in IniFiles(dataFolder).Select(data.InsteadOf).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(file)) continue;
                string text;
                using (var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.Latin1)) text = reader.ReadToEnd();
                // Mutagen looks for the newer games' key alone, sResourceArchiveList (and sResourceArchiveList2)
                if (Older) text = OlderKey().Replace(text, "sResourceArchiveList=");
                using var ini = new MemoryStream(Encoding.Latin1.GetBytes(text));
                var listed = Archive.GetIniListings(release, ini).Select(a => a.String).Where(a => a.Length > 0).ToList();
                if (listed.Count > 0) lists.Add((Path.GetFileName(file), listed));
            }
            catch (Exception e) when (e is not OutOfMemoryException) { } // an ini that can't be read says nothing about the order
        }
        return lists;
    }
}
