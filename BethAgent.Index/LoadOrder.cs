using System.IO.Hashing;

namespace BethAgent.Index;

/// <summary>One line of the load order: a plugin the game's lists name, or a plugin in Data that no list names.</summary>
public sealed class LoadOrderEntry
{
    public string Name { get; init; } = "";
    /// <summary>Place in the load order, from 0. -1 when no list names the plugin.</summary>
    public int Position { get; init; } = -1;
    /// <summary>Listed as enabled, and its file is there.</summary>
    public bool Enabled { get; internal set; }
    /// <summary>Listed as enabled, whether or not its file could be read.</summary>
    public bool Marked { get; init; }
    public bool InData { get; internal set; }
    public MasterStyle Size { get; internal set; }
    /// <summary>The runtime prefix of the plugin's own records: "0A", "FD:03", "FE:09A". Empty when it isn't loaded.</summary>
    public string Slot { get; internal set; } = "";
    public long Length { get; internal set; }
}

/// <summary>
/// The load order, with no Mutagen: the game's implicit plugins that are in Data, then the .ccc file's (those in Data),
/// then plugins.txt, each plugin once. For Starfield it is the running game's own order (its own plugins as its list of
/// files has them, and the blueprint plugins, header flag 0x800, after every other plugin, also one no list names when
/// Data holds it as BlueprintShips-&lt;a loaded plugin&gt;); for the other games it is the way Mutagen reads it.
/// A line of plugins.txt is enabled when it starts with '*'. Oblivion, Fallout 3, New Vegas and the original Skyrim have no
/// such mark: every plugin listed is enabled; and all but Skyrim load plugins by their files' dates, masters first.
/// </summary>
public static class LoadOrder
{
#if GAME_SKYRIM
    // The plugins Skyrim Special Edition loads without being told to, in order (Mutagen 0.55's list for the game, and
    // _ResourcePack.esl, which the game's 1.6.1130 update loads the same way); then the VR edition's own plugin
    const string AppFolder = "Skyrim Special Edition", CccName = "Skyrim.ccc";
    static readonly string[] _implicit =
    {
        "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm", "_ResourcePack.esl", "SkyrimVR.esm",
    };
    // The editions that are folders of their own: the program in the game folder, its name here, its folder in AppData
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { ("SkyrimVR.exe", "SkyrimVR", "Skyrim VR"), ("TESV.exe", "SkyrimLE", "Skyrim"),
        // (GOG's, known by GOG's own library beside the game, as LOOT and Vortex know it: its plugins.txt is in a folder of its own)
        ("Galaxy64.dll", "SkyrimSEGog", "Skyrim Special Edition GOG") };
    const bool ByDate = false;
#elif GAME_FALLOUT4
    const string AppFolder = "Fallout4", CccName = "Fallout4.ccc";
    static readonly string[] _implicit =
    {
        "Fallout4.esm", "DLCRobot.esm", "DLCworkshop01.esm", "DLCCoast.esm", "DLCworkshop02.esm",
        "DLCworkshop03.esm", "DLCNukaWorld.esm", "DLCUltraHighResolution.esm", "Fallout4_VR.esm",
    };
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { ("Fallout4VR.exe", "Fallout4VR", "Fallout4VR") };
    const bool ByDate = false;
#elif GAME_FALLOUTNV
    // These games have no Creation Club list: a name that is never there
    const string AppFolder = "FalloutNV", CccName = "FalloutNV.ccc";
    static readonly string[] _implicit = { "FalloutNV.esm" };
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { };
    const bool ByDate = true;
#elif GAME_FALLOUT3
    const string AppFolder = "Fallout3", CccName = "Fallout3.ccc";
    static readonly string[] _implicit = { "Fallout3.esm" };
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { };
    const bool ByDate = true;
#elif GAME_OBLIVION
    const string AppFolder = "Oblivion", CccName = "Oblivion.ccc";
    static readonly string[] _implicit = { "Oblivion.esm" };
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { };
    const bool ByDate = true;
#else
    // Starfield's own plugins in the order of the running game's own list of its files, read from its memory (SFSearch
    // GAPS S219; game 1.16.244, 2026-12-17): SFBGS00D and SFBGS050 before the other SFBGS plugins, the blueprint plugins
    // last (Build puts every blueprint plugin after the mods). Mutagen 0.55 lists them otherwise. An SFBGS plugin that
    // isn't here (sfbgs00b.esm, sfbgs021.esm) is a plugin of plugins.txt like any other.
    const string AppFolder = "Starfield", CccName = "Starfield.ccc";
    static readonly string[] _implicit =
    {
        "Starfield.esm", "Constellation.esm", "OldMars.esm", "ShatteredSpace.esm", "SFBGS00D.esm", "SFBGS050.esm",
        "SFBGS003.esm", "SFBGS004.esm", "SFBGS006.esm", "SFBGS007.esm", "SFBGS008.esm", "SFBGS047.esm",
        "BlueprintShips-Starfield.esm", "BlueprintShips-SFBGS050.esm",
    };
    static readonly (string Exe, string Edition, string AppFolder)[] Editions = { };
    const bool ByDate = false;
#endif

    /// <summary>The plugins the game loads without being told to, in order.</summary>
    public static IReadOnlyList<string> Implicit => _implicit;

    /// <summary>What a base plugin's blueprint plugin is named in Starfield: BlueprintShips-Starfield.esm for Starfield.esm.</summary>
    public const string BlueprintPrefix = "BlueprintShips-";

    /// <summary>The folder that holds Data.</summary>
    static string GameFolder(string dataFolder) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder))) ?? dataFolder;

    /// <summary>The edition a Data folder is of, where the game has several with folders of their own ("SkyrimVR", "SkyrimLE",
    /// "Fallout4VR"), known by the program beside Data. Empty for the usual one.</summary>
    public static string Edition(string? dataFolder) => EditionOf(dataFolder).Edition ?? "";

    static (string Exe, string Edition, string AppFolder) EditionOf(string? dataFolder) =>
        // (GOG's library with Steam's beside it is no GOG edition)
        string.IsNullOrEmpty(dataFolder) ? default : Editions.FirstOrDefault(e => File.Exists(Path.Combine(GameFolder(dataFolder), e.Exe))
            && (e.Exe != "Galaxy64.dll" || !File.Exists(Path.Combine(GameFolder(dataFolder), "steam_api64.dll"))));

    /// <summary>The game's own plugins.txt: %LOCALAPPDATA%\&lt;the game&gt;\Plugins.txt, of the edition the Data folder is of.</summary>
    public static string DefaultPluginsTxt(string? dataFolder) =>
        Path.Combine(Environment.GetEnvironmentVariable("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            EditionOf(dataFolder).AppFolder ?? AppFolder, "Plugins.txt");

    /// <summary>The plugins.txt in use for a Data folder: the game's own, or the MO2 profile's where the setting mo2 names an instance.</summary>
    public static string PluginsTxtOf(string? dataFolder) =>
        dataFolder == null ? DefaultPluginsTxt(null) : DataView.Of(dataFolder).InsteadOf(DefaultPluginsTxt(dataFolder));

    /// <summary>The game's .ccc file sits in the game folder, beside Data.</summary>
    public static string DefaultCcc(string dataFolder) => Path.Combine(GameFolder(dataFolder), CccName);

    /// <summary>The names plugins.txt lists, in order, with their enabled mark. Lines that name no plugin are returned in <paramref name="badLines"/>.</summary>
    public static List<(string Name, bool Enabled)> ParsePluginsTxt(IEnumerable<string> lines, List<string>? badLines = null, bool starred = true)
    {
        var list = new List<(string, bool)>();
        foreach (var raw in lines)
        {
            var line = TrimComment(raw).Trim();
            if (line.Length == 0) continue;
            bool enabled = line[0] == '*';
            if (enabled) line = line[1..];
            if (IsPluginFileName(line)) list.Add((line, enabled || !starred));
            else badLines?.Add(raw);
        }
        return list;
    }

    /// <summary>A '#' starts a comment, except inside the plugin's name (anything up to the last .esm, .esp or .esl).</summary>
    static string TrimComment(string s)
    {
        int from = 0;
        foreach (var ext in new[] { ".esp", ".esm", ".esl" })
        {
            int at = s.LastIndexOf(ext, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) from = Math.Max(from, at + 4);
        }
        int hash = s.IndexOf('#', from);
        return hash >= 0 ? s[..hash] : s;
    }

    static bool IsPluginFileName(string s) => s.Length > 4 && Files.IsPluginName(s) && s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    static int TypeRank(string name) => name.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) ? 0 : name.EndsWith(".esl", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    /// <summary>
    /// Every plugin: first the listed ones in load order (enabled or not, in Data or not), then the plugins in Data that
    /// no list names, by name. Slots are given to the enabled plugins that are in Data, counted per size.
    /// </summary>
    /// <param name="inData">Every plugin file that is there: its name, size style and length.</param>
    /// <param name="dataFolder">The Data folder, for its edition and (New Vegas) its .nam files.</param>
    /// <param name="dates">A plugin's master flag and file date, for the games that load by date.</param>
    /// <param name="unread">The plugin files that are there and whose header can't be read.</param>
    /// <param name="blueprint">Starfield: the plugins whose header has the Blueprint flag (<see cref="PluginHeader.BlueprintFlag"/>).</param>
    public static List<LoadOrderEntry> Build(IReadOnlyDictionary<string, (MasterStyle Size, long Length)> inData, IEnumerable<string>? pluginsTxtLines, IEnumerable<string>? cccLines, List<string>? badLines = null,
        string? dataFolder = null, Func<string, (bool Master, long Written)>? dates = null, IReadOnlySet<string>? blueprint = null, IReadOnlySet<string>? unread = null)
    {
        // A plugin the game loads without plugins.txt naming it (an official one, Creation Club, a .nam file's) that is there and
        // can't be read: in its place, marked, so that the answers name it (GAPS S282)
        bool There(string name) => inData.ContainsKey(name) || unread != null && unread.Contains(name);

        var plugins = pluginsTxtLines == null ? new List<(string Name, bool Enabled)>() : ParsePluginsTxt(pluginsTxtLines, badLines, starred: !ByDate && Edition(dataFolder) != "SkyrimLE");
        var listed = new List<(string Name, bool Enabled)>();
        foreach (var name in Implicit) if (There(name)) listed.Add((name, true));
        if (cccLines != null)
        {
            // Creation Club plugins that are in Data: in plugins.txt's order where it names them, masters first
            var ccc = cccLines.Select(l => l.Trim()).Where(l => IsPluginFileName(l) && There(l))
                .Select((l, i) => (Name: l, Index: plugins.FindIndex(p => p.Name.Equals(l, StringComparison.OrdinalIgnoreCase)), I: i))
                .OrderBy(x => TypeRank(x.Name)).ThenBy(x => x.Index).ThenBy(x => x.I);
            foreach (var c in ccc) listed.Add((c.Name, true));
        }
        foreach (var name in AlwaysOn(dataFolder)) if (There(name) && !plugins.Exists(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) plugins.Add((name, true));
        listed.AddRange(ByDate && dates != null
            ? plugins.Select(p => (Plugin: p, There: inData.ContainsKey(p.Name))).Select(p => (p.Plugin, p.There, File: p.There ? dates(p.Plugin.Name) : default))
                .OrderBy(p => p.There ? 0 : 1).ThenBy(p => p.File.Master ? 0 : 1).ThenBy(p => p.File.Written).Select(p => p.Plugin)
            : plugins);
        // A blueprint plugin no list names is loaded with the plugin it is named for (blueprintships-sfta03.esm with
        // sfta03.esm: the game's list has it after BlueprintShips-SFBGS050.esm, loaded), in that plugin's place
        // among the blueprint plugins
        if (blueprint is { Count: > 0 })
            foreach (var (name, enabled) in listed.ToList())
            {
                string ships = BlueprintPrefix + name;
                if (enabled && inData.ContainsKey(name) && blueprint.Contains(ships) && inData.ContainsKey(ships)
                    && !listed.Any(l => l.Name.Equals(ships, StringComparison.OrdinalIgnoreCase))) listed.Add((ships, true));
            }
        // The blueprint plugins after every other, each group in its own order (a stable sort)
        if (blueprint is { Count: > 0 }) listed = listed.OrderBy(l => blueprint.Contains(l.Name) ? 1 : 0).ToList();

        var result = new List<LoadOrderEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The name as the file spells it, when the file is there
        var spelled = inData.Keys.ToDictionary(k => k, k => k, StringComparer.OrdinalIgnoreCase);
        int pos = 0;
        foreach (var (name, enabled) in listed)
        {
            if (!seen.Add(name)) continue;
            result.Add(new LoadOrderEntry { Name = spelled.GetValueOrDefault(name, name), Position = pos++, Enabled = enabled, Marked = enabled });
        }
        foreach (var name in inData.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            if (seen.Add(name)) result.Add(new LoadOrderEntry { Name = name, Position = -1, Enabled = false });
        int full = 0, medium = 0, small = 0;
        foreach (var e in result)
        {
            if (!inData.TryGetValue(e.Name, out var file)) { e.Enabled = false; continue; }
            e.InData = true; e.Size = file.Size; e.Length = file.Length;
            if (!e.Enabled) continue;
            e.Slot = e.Size == MasterStyle.Small ? $"FE:{small++:X3}" : e.Size == MasterStyle.Medium ? $"FD:{medium++:X2}" : $"{full++:X2}";
        }
        return result;
    }

    /// <summary>New Vegas loads every plugin that has a .nam file of its name beside it (its own add-ons come with one).</summary>
    static IEnumerable<string> AlwaysOn(string? dataFolder)
    {
#if GAME_FALLOUTNV
        if (dataFolder != null && Directory.Exists(dataFolder))
            return DataView.Of(dataFolder).TopFiles("*.nam").Select(f => Path.GetFileNameWithoutExtension(f)).SelectMany(n => new[] { n + ".esm", n + ".esp" });
#endif
        return Array.Empty<string>();
    }

    /// <summary>The lines of a list file, or null when it isn't there. Read with sharing, so a mod manager writing it isn't blocked.</summary>
    public static string[]? ReadLines(string? path, out ulong stamp)
    {
        stamp = 0;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        byte[] bytes;
        using (var fs = Files.OpenShared(path)) { bytes = new byte[fs.Length]; fs.ReadExactly(bytes); }
        stamp = XxHash3.HashToUInt64(bytes) | 1;
        using var reader = new StreamReader(new MemoryStream(bytes));
        var lines = new List<string>();
        while (reader.ReadLine() is string l) lines.Add(l);
        return lines.ToArray();
    }
}
