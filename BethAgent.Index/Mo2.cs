// Mod Organizer 2's own files, read and never written: which game an instance manages, which profile is chosen, which mods are
// on and in what order. The rules are those of MO2's source (profile.cpp: Profile::refreshModStatus) and of its settings:
//  - ModOrganizer.ini lies in the instance's folder: beside ModOrganizer.exe for a portable instance, else in
//    %LOCALAPPDATA%\ModOrganizer\<instance>. It is Qt's INI format (QtIni below).
//  - modlist.txt of the profile: "+" is on, "-" off, "*" lies in the game's Data already; a line without a sign is on. The FIRST
//    line has the highest priority. A name counts once, and one without a folder isn't there. Separators and backups are no mods.
//  - MO2's overwrite folder lies over every mod. The game's own Data lies under them.
//  - Files that end in .mohidden and folders named .git aren't shown; both lists can be changed in MO2 (skip_file_suffixes,
//    skip_directories), so they are read from its settings.
//  - The profile's plugins.txt is the load order; its ini files count when the profile has its own (LocalSettings).
// What these files can't tell: links that a plugin of MO2 adds itself when it starts a program (Root Builder and the like).
using System.Globalization;
using System.Text;

namespace BethAgent.Index;

/// <summary>Something is wrong with the MO2 instance the setting names: what, and what to do about it.</summary>
public sealed class Mo2Exception : FileNotFoundException
{
    public string What { get; }
    public string Fix { get; }
    public Mo2Exception(string what, string fix) : base($"{what}. Fix: {fix}.") { What = what; Fix = fix; }
}

/// <summary>One MO2 instance, as its ModOrganizer.ini describes it.</summary>
public sealed class Mo2Instance
{
    public const string IniName = "ModOrganizer.ini";

    /// <summary>The instance's folder: the one that holds ModOrganizer.ini.</summary>
    public required string Folder { get; init; }
    /// <summary>What MO2 calls the game ("Skyrim Special Edition").</summary>
    public string GameName { get; private init; } = "";
    /// <summary>The game's folder. MO2 takes it from here, so it names a "Stock Game" copy as well.</summary>
    public string GamePath { get; private init; } = "";
    /// <summary>The profile chosen in MO2.</summary>
    public string SelectedProfile { get; private init; } = "";
    public string Mods { get; private init; } = "";
    public string Profiles { get; private init; } = "";
    public string Overwrite { get; private init; } = "";
    public string Version { get; private init; } = "";
    public IReadOnlyList<string> SkipSuffixes { get; private init; } = Array.Empty<string>();
    public IReadOnlyList<string> SkipFolders { get; private init; } = Array.Empty<string>();
    bool LocalInis { get; init; }

    /// <summary>The game's Data folder.</summary>
    public string Data => GamePath.Length == 0 ? "" : Path.Combine(GamePath, "Data");

    /// <summary>Reads the instance in this folder. Null when the folder has no ModOrganizer.ini.</summary>
    public static Mo2Instance? Read(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string path = Path.Combine(folder, IniName);
        if (!File.Exists(path)) return null;
        var ini = QtIni.Read(path);
        string Text(string section, string key) => ini.GetValueOrDefault((section, key)) is { Count: > 0 } v ? string.Join(", ", v) : "";
        string baseDir = Text("Settings", "base_directory") is { Length: > 0 } b ? Native(b) : folder;
        string Dir(string key, string name) => Native((Text("Settings", key) is { Length: > 0 } d ? d : "%BASE_DIR%/" + name).Replace("%BASE_DIR%", baseDir, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<string> List(string key, string standard) => ini.TryGetValue(("Settings", key), out var v) ? v.Where(x => x.Length > 0).ToList() : new[] { standard };
        return new Mo2Instance
        {
            Folder = folder, GameName = Text("General", "gameName"), GamePath = Text("General", "gamePath") is { Length: > 0 } g ? Native(g) : "",
            SelectedProfile = Text("General", "selected_profile"), Version = Text("General", "version"),
            Mods = Dir("mod_directory", "mods"), Profiles = Dir("profiles_directory", "profiles"), Overwrite = Dir("overwrite_directory", "overwrite"),
            SkipSuffixes = List("skip_file_suffixes", ".mohidden"), SkipFolders = List("skip_directories", ".git"),
            LocalInis = Text("Settings", "profile_local_inis").Equals("true", StringComparison.OrdinalIgnoreCase),
        };
    }

    static string Native(string path) => Path.TrimEndingDirectorySeparator(path.Replace('/', '\\'));

    /// <summary>The instances that aren't portable: each a folder under %LOCALAPPDATA%\ModOrganizer.</summary>
    public static IEnumerable<Mo2Instance> Global()
    {
        string root = Path.Combine(Environment.GetEnvironmentVariable("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer");
        if (!Directory.Exists(root)) yield break;
        foreach (string d in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            Mo2Instance? i = null;
            try { i = Read(d); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (i != null) yield return i;
        }
    }

    /// <summary>The portable instances this PC knows of: a ModOrganizer.exe with its ModOrganizer.ini beside it, where MO2's own handler of
    /// Nexus downloads names it (%LOCALAPPDATA%\ModOrganizer\nxmhandler.ini), or where one is running (GAPS S322). A portable MO2 that is closed
    /// and handles no downloads leaves no trace.</summary>
    public static IEnumerable<Mo2Instance> Portable()
    {
        var folders = new List<string?>();
        string handlers = Path.Combine(Environment.GetEnvironmentVariable("LocalAppData") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer", "nxmhandler.ini");
        try
        {
            if (File.Exists(handlers))
                foreach (var ((_, key), value) in QtIni.Read(handlers))
                    if (key.EndsWith("executable", StringComparison.OrdinalIgnoreCase) && value.Count > 0 && Path.GetFileName(value[0]).Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase)) folders.Add(Path.GetDirectoryName(Native(value[0])));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("ModOrganizer"))
            using (p) try { folders.Add(Path.GetDirectoryName(p.MainModule?.FileName)); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        foreach (string? d in folders.Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Mo2Instance? i = null;
            try { i = Read(d!); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (i != null) yield return i;
        }
    }

    /// <summary>How many mods the profile chosen in MO2 has on; 0 when it can't be read.</summary>
    public int ModsOn()
    {
        try { return ActiveMods(ReadLines(Path.Combine(ProfileFolder(null), "modlist.txt"))).Count(m => Directory.Exists(Path.Combine(Mods, m))); }
        catch (Exception e) when (e is Mo2Exception or IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Whether this instance is one of the game whose main plugin this is: it lies in the instance's Data folder (or in a mod
    /// or the overwrite folder: a game whose own files were moved into MO2).</summary>
    public bool Manages(string mainPlugin) =>
        Data.Length > 0 && (File.Exists(Path.Combine(Data, mainPlugin)) || File.Exists(Path.Combine(Overwrite, mainPlugin))
            || Directory.Exists(Mods) && Directory.EnumerateDirectories(Mods).Any(m => File.Exists(Path.Combine(m, mainPlugin))));

    /// <summary>
    /// The instance a folder names: the folder with ModOrganizer.ini, or MO2's own program folder, whose instances lie in the user's
    /// AppData; then the one instance there that manages this game. Throws with what to do when there is none, or more than one.
    /// </summary>
    public static Mo2Instance Named(string folder, string mainPlugin, string game)
    {
        if (!Directory.Exists(folder)) throw new Mo2Exception($"the Mod Organizer 2 folder {folder} isn't there", $"name the folder that holds {IniName} (in MO2: the folder button, Open Instance folder)");
        if (Read(folder) is { } own)
        {
            if (own.GamePath.Length == 0) throw new Mo2Exception($"{Path.Combine(own.Folder, IniName)} names no game folder", $"start Mod Organizer 2 once with this instance, then ask again");
            if (!own.Manages(mainPlugin)) throw new Mo2Exception($"the Mod Organizer 2 instance {own.Folder} is for {(own.GameName.Length > 0 ? own.GameName : "another game")}: there is no {mainPlugin} in {own.Data}", $"name the instance you use for {game}");
            return own;
        }
        if (!File.Exists(Path.Combine(folder, "ModOrganizer.exe")))
            throw new Mo2Exception($"{folder} holds neither {IniName} nor ModOrganizer.exe, so it is no Mod Organizer 2 folder", $"name the folder that holds {IniName} (in MO2: the folder button, Open Instance folder)");
        var fit = Global().Where(i => i.Manages(mainPlugin)).ToList();
        if (fit.Count == 1) return fit[0];
        throw fit.Count == 0
            ? new Mo2Exception($"{folder} is Mod Organizer 2's program folder, and none of its instances is for {game}", $"name the instance's own folder, the one that holds {IniName}")
            : new Mo2Exception($"Mod Organizer 2 has {fit.Count} instances for {game}: {string.Join(", ", fit.Select(i => i.Folder))}", "name the one you mean");
    }

    /// <summary>The profile to read: the one named, else the one chosen in MO2 now.</summary>
    public string ProfileFolder(string? profile)
    {
        string name = string.IsNullOrWhiteSpace(profile) ? SelectedProfile : profile.Trim();
        string at = Path.Combine(Profiles, name);
        if (name.Length > 0 && File.Exists(Path.Combine(at, "modlist.txt"))) return at;
        var there = Directory.Exists(Profiles) ? Directory.EnumerateDirectories(Profiles).Where(d => File.Exists(Path.Combine(d, "modlist.txt"))).Select(d => Path.GetFileName(d)).ToList() : new List<string>();
        throw new Mo2Exception($"the Mod Organizer 2 instance {Folder} has no profile {(name.Length > 0 ? $"named {name}" : "chosen")}; its profiles: {(there.Count > 0 ? string.Join(", ", there) : "none")}",
            $"SetMO2 \"{Folder}\" --profile <one of them>, or without --profile to follow the one chosen in Mod Organizer 2");
    }

    /// <summary>The lines of a modlist.txt that are mods and on, the highest priority first.</summary>
    public static List<string> ActiveMods(IEnumerable<string> lines)
    {
        var on = new List<string>(); var read = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r', '\n');
            if (line.Length == 0 || line[0] == '#') continue;
            bool signed = line[0] is '+' or '-' or '*';
            string name = (signed ? line[1..] : line).Trim();
            // (a name counts once, whatever its sign: the later line is passed over)
            if (name.Length == 0 || !read.Add(name) || line[0] is '-' or '*' || IsNoMod(name)) continue;
            on.Add(name);
        }
        return on;
    }

    /// <summary>A separator of MO2's list, or a copy it kept of a mod ("SkyUI_backup", "SkyUI_backup2"): neither is ever shown to the game.</summary>
    static bool IsNoMod(string name) => name.EndsWith("_separator", StringComparison.OrdinalIgnoreCase)
        || name.TrimEnd("0123456789".ToCharArray()).EndsWith("backup", StringComparison.OrdinalIgnoreCase) || name.Equals("overwrite", StringComparison.OrdinalIgnoreCase);

    /// <summary>What to merge for a profile, read now.</summary>
    /// <param name="pluginsTxt">Where the game's own plugins.txt is.</param>
    /// <param name="iniFolder">Where the game's own ini files are; null: not known.</param>
    public MergePlan Plan(string? profile, string? pluginsTxt, string? iniFolder)
    {
        string at = ProfileFolder(profile);
        var layers = new List<DataLayer> { new(Overwrite, "MO2's overwrite folder") };
        foreach (string mod in ActiveMods(ReadLines(Path.Combine(at, "modlist.txt"))))
            if (Path.Combine(Mods, mod) is var folder && Directory.Exists(folder)) layers.Add(new DataLayer(folder, "MO2 mod " + mod));
        var instead = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(pluginsTxt)) instead[Path.GetFullPath(pluginsTxt)] = Path.Combine(at, "plugins.txt");
        bool local = LocalInis;
        string settings = Path.Combine(at, "settings.ini");
        if (File.Exists(settings) && QtIni.Read(settings).GetValueOrDefault(("General", "LocalSettings")) is { Count: > 0 } own) local = own[0].Equals("true", StringComparison.OrdinalIgnoreCase);
        if (local && iniFolder != null)
            foreach (string ini in Directory.EnumerateFiles(at, "*.ini"))
                if (!Path.GetFileName(ini).Equals("settings.ini", StringComparison.OrdinalIgnoreCase)) instead[Path.GetFullPath(Path.Combine(iniFolder, Path.GetFileName(ini)))] = ini;
        return new MergePlan(layers, SkipSuffixes, SkipFolders, instead);
    }

    static string[] ReadLines(string path)
    {
        using var fs = Files.OpenShared(path);
        using var r = new StreamReader(fs, new UTF8Encoding(false));
        return r.ReadToEnd().Split('\n');
    }
}

/// <summary>Qt's INI files (QSettings::IniFormat), as MO2 writes its settings: keys with %XX, values with backslash escapes, lists
/// with commas, and byte texts as @ByteArray(…).</summary>
public static class QtIni
{
    /// <summary>Every value by section and key; a list has several texts, anything else one.</summary>
    public static Dictionary<(string Section, string Key), List<string>> Read(string path)
    {
        var d = new Dictionary<(string, string), List<string>>(new BothIgnoringCase());
        using var fs = Files.OpenShared(path);
        using var r = new StreamReader(fs, new UTF8Encoding(false));
        string section = "General";
        while (r.ReadLine() is { } line)
        {
            string t = line.TrimStart();
            if (t.Length == 0 || t[0] is ';' or '#') continue;
            if (t[0] == '[') { int end = t.IndexOf(']'); section = Uri.UnescapeDataString(end > 0 ? t[1..end] : t[1..]); continue; }
            int eq = t.IndexOf('=');
            if (eq < 0) continue;
            d[(section, Uri.UnescapeDataString(t[..eq].Trim()).Replace('\\', '/'))] = Values(t[(eq + 1)..].Trim());
        }
        return d;
    }

    sealed class BothIgnoringCase : IEqualityComparer<(string, string)>
    {
        public bool Equals((string, string) a, (string, string) b) => a.Item1.Equals(b.Item1, StringComparison.OrdinalIgnoreCase) && a.Item2.Equals(b.Item2, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string, string) x) => HashCode.Combine(x.Item1.ToLowerInvariant(), x.Item2.ToLowerInvariant());
    }

    /// <summary>A value's texts: quotes taken off, escapes turned, cut at the commas outside quotes.</summary>
    internal static List<string> Values(string s)
    {
        var all = new List<string>(); var sb = new StringBuilder(); bool quoted = false;
        // (blanks around a text outside quotes don't belong to it)
        void End() { all.Add(Bytes(sb.ToString())); sb.Clear(); }
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') { quoted = !quoted; continue; }
            if (c == ',' && !quoted) { End(); while (i + 1 < s.Length && s[i + 1] == ' ') i++; continue; }
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            c = s[++i];
            if (c == 'x')
            {
                int from = i + 1, to = from;
                while (to < s.Length && to - from < 4 && Uri.IsHexDigit(s[to])) to++;
                if (to > from) { sb.Append((char)int.Parse(s.AsSpan(from, to - from), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i = to - 1; }
                continue;
            }
            if (c is >= '0' and <= '7')
            {
                int from = i, to = from;
                while (to < s.Length && to - from < 3 && s[to] is >= '0' and <= '7') to++;
                sb.Append((char)Convert.ToInt32(s[from..to], 8)); i = to - 1;
                continue;
            }
            sb.Append(c switch { 'a' => '\a', 'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', 'v' => '\v', _ => c });
        }
        End();
        return all;
    }

    /// <summary>@ByteArray(…): bytes written as characters of one byte each; MO2's are UTF-8.</summary>
    static string Bytes(string s)
    {
        const string open = "@ByteArray(";
        if (!s.StartsWith(open, StringComparison.Ordinal) || !s.EndsWith(')')) return s.StartsWith("@@", StringComparison.Ordinal) ? s[1..] : s;
        string inner = s[open.Length..^1];
        if (inner.All(c => c < 0x80) || inner.Any(c => c > 0xFF)) return inner;
        try { return new UTF8Encoding(false, true).GetString(Encoding.Latin1.GetBytes(inner)); }
        catch (DecoderFallbackException) { return inner; }
    }
}
