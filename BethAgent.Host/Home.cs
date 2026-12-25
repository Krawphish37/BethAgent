using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BethAgent
{
    /// <summary>
    /// Where BethAgent's files are: its home folder (or BETHAGENT_HOME), the caller's working folder, the game's Data folder,
    /// the scratch folder, the kept folder and the small state files. Every tool, the service and the add-on API take these
    /// from here (moved out of the older commands' code when those were removed, design\agent-first\notes\remove-old-commands.md).
    /// </summary>
    public static class Home
    {
        // ---------------------------------------------------------------- The game (set by a game pack's program)
        /// <summary>The game's name as people say it. A game pack's program sets these three when it starts (GameHooks);
        /// the engine, which reads no plugin, leaves them as they are.</summary>
        public static string GameName { get; set; } = "the game";
        /// <summary>The game's short name, as its pack is named (Starfield, Skyrim). "" in the engine.</summary>
        public static string GameShort
        {
            get => _gameShort;
            set { _gameShort = value ?? ""; Service.ServiceConfig.Game = _gameShort; }
        }
        static string _gameShort = "";

        /// <summary>
        /// The environment variable that names the game's Data folder, and its value: BETHAGENT_DATA_&lt;GAME&gt;
        /// (BETHAGENT_DATA_SKYRIM), else BETHAGENT_DATA, which is any game's (one game at a time: a test, one pack).
        /// </summary>
        static (string Name, string? Value) DataEnv() => DataEnv(GameShort);

        static (string Name, string? Value) DataEnv(string game)
        {
            string own = game.Length > 0 ? "BETHAGENT_DATA_" + game.ToUpperInvariant() : "BETHAGENT_DATA";
            if (Environment.GetEnvironmentVariable(own) is { } v && !string.IsNullOrWhiteSpace(v)) return (own, v);
            return Environment.GetEnvironmentVariable("BETHAGENT_DATA") is { } any && !string.IsNullOrWhiteSpace(any) ? ("BETHAGENT_DATA", any) : (own, null);
        }
        /// <summary>The game's main plugin (Starfield.esm): SetData looks for it to warn about a wrong folder.</summary>
        public static string MainPlugin { get; set; } = "";
        /// <summary>Looks for the game's Data folder on this PC (Mutagen's search: registry, Steam, Xbox). Null when it isn't found.</summary>
        public static Func<string?>? LocateDataFolder { get; set; }

        // ---------------------------------------------------------------- The home and the caller's folder
        /// <summary>The caller's working folder, taken before the program's own is set to the home.</summary>
        public static string CallerCwd { get; private set; } = Directory.GetCurrentDirectory();

        /// <summary>BethAgent's home: BETHAGENT_HOME, else the folder above the program with BethAgent.Pack.csproj (built from source)
        /// or with bethagent.home (a download).</summary>
        public static string Dir { get; private set; } = Directory.GetCurrentDirectory();

        /// <summary>The file that marks a download's home folder (the folder above bin\). A download has no source, so the
        /// program is never rebuilt there.</summary>
        public const string HomeMarker = "bethagent.home";

        /// <summary>True when this is a download: the home has bethagent.home and no BethAgent.Pack.csproj.</summary>
        public static bool IsDownload => File.Exists(Path.Combine(Dir, HomeMarker)) && !File.Exists(Path.Combine(Dir, "BethAgent.Pack.csproj"));

        /// <summary>The environment variable BethAgent's engine gives a game pack's program: the engine's home.</summary>
        public const string EngineHomeEnv = "BETHAGENT_ENGINE_HOME";

        /// <summary>
        /// The engine's home: where the settings (bethagent.json) and the service's own files are. In BethAgent's engine it
        /// is <see cref="Dir"/>. A game pack's program started by the engine has the game's own folder as its home
        /// (indexes, state, kept), and is told the engine's home through <see cref="EngineHomeEnv"/>.
        /// </summary>
        public static string EngineDir =>
            Environment.GetEnvironmentVariable(EngineHomeEnv) is { Length: > 0 } e && Directory.Exists(e) ? e : Dir;

        /// <summary>Finds the home and makes it the program's working folder, so relative files of BethAgent's own resolve the same from anywhere.</summary>
        public static void Pin()
        {
            CallerCwd = Directory.GetCurrentDirectory();
            string? home = Environment.GetEnvironmentVariable("BETHAGENT_HOME");
            // A home that isn't there was passed over without a word, and the settings, indexes and working files went somewhere else,
            // in the end into the folder the call was made from (GAPS S279)
            if (!string.IsNullOrWhiteSpace(home) && !Directory.Exists(home))
                Stop($"BETHAGENT_HOME names a folder that isn't there: {home}", "make that folder, put the right one in the variable, or take the variable out (BethAgent then uses its own folder)");
            if (string.IsNullOrWhiteSpace(home))
            {
                home = null;
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "BethAgent.Pack.csproj")) || File.Exists(Path.Combine(dir.FullName, HomeMarker))) { home = dir.FullName; break; }
                    dir = dir.Parent;
                }
            }
            if (home == null) Stop($"BethAgent's own folder wasn't found: no folder above {AppContext.BaseDirectory.TrimEnd('\\')} holds the file {HomeMarker}", "unpack BethAgent's download again, whole, or name a folder for its settings and indexes in the BETHAGENT_HOME variable");
            Dir = home!;
            Directory.SetCurrentDirectory(Dir);
        }

        static void Stop(string what, string fix)
        {
            Console.Error.WriteLine($"Error: {what}. Fix: {fix}.");
            Environment.Exit(2);
        }

        /// <summary>A path the user typed, relative to the folder they ran BethAgent from.</summary>
        public static string UserPath(string path) =>
            Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(CallerCwd, path));

        // ---------------------------------------------------------------- The Data folder
        static string? _data, _dataHome;

        /// <summary>The Data folder of the Mod Organizer 2 instance the setting mo2 names for this game, whose mods are then laid over it; null when
        /// none is named (GameHooks sets it: the engine reads no game).</summary>
        public static Func<string?>? Mo2DataFolder { get; set; }
        /// <summary>Whether a Data folder has a file of this name, with the mods laid over it (GameHooks sets it).</summary>
        public static Func<string, string, bool>? InData { get; set; }

        /// <summary>
        /// Where the game's Data folder is. In order: the Mod Organizer 2 instance the setting mo2 names, the BETHAGENT_DATA_&lt;GAME&gt; environment variable, the path remembered by SetData or
        /// an earlier run (state\DataPath.txt; Cache\DataPath.txt of an earlier version is read when state\ has none), then
        /// Mutagen's search for the game (registry, Steam, Xbox).
        /// </summary>
        public static string DataFolder()
        {
            if (Mo2DataFolder?.Invoke() is { } managed) return managed;
            if (_data != null && _dataHome == Dir) return _data;
            string? remembered = ReadState("DataPath.txt")?.Trim();
            var (envName, fromEnv) = DataEnv();
            string found;
            if (!string.IsNullOrWhiteSpace(fromEnv))
            {
                if (!Directory.Exists(fromEnv.Trim())) throw new FileNotFoundException($"{envName} points at a folder that doesn't exist: {fromEnv}");
                found = fromEnv.Trim();
            }
            else if (!string.IsNullOrEmpty(remembered) && Directory.Exists(remembered)) found = remembered;
            else
            {
                if (!string.IsNullOrEmpty(remembered)) Console.Error.WriteLine($"The remembered Data folder is gone ({remembered}). Looking for {GameName} again...");
                string? located = LocateDataFolder?.Invoke();
                if (located == null || !Directory.Exists(located))
                    throw new FileNotFoundException($"Couldn't find {GameName}'s Data folder. Tell BethAgent where it is, once:\n" +
                        $"  beth{(GameShort.Length > 0 ? " --game " + GameShort : "")} SetData \"C:\\Path\\To\\{GameName}\\Data\"\n(or set the {envName} environment variable to that folder).");
                found = located;
                WriteState("DataPath.txt", found);
            }
            _dataHome = Dir;
            return _data = found;
        }

        /// <summary>
        /// For `Service config` (J43): the settings that live outside bethagent.json, each with its value now and where it came
        /// from: the home (BETHAGENT_HOME), the Data folder (BETHAGENT_DATA, SetData, or found by itself) and the name this
        /// command line's commands carry in the service's status (BETHAGENT_AGENT). Nothing is looked for here: a Data folder
        /// not found yet says so.
        /// </summary>
        public static List<(string Setting, string InEffect, string From)> SettingsOutsideFile()
        {
            var rows = new List<(string, string, string)>();
            rows.Add(HomeRow(Environment.GetEnvironmentVariable("BETHAGENT_HOME")));
            void Data(string game, string home, string label)
            {
                var (dataName, dataEnv) = DataEnv(game);
                string? remembered = ReadState("DataPath.txt", home)?.Trim();
                rows.Add(($"{(label.Length > 0 ? label : dataName)} (the Data folder)",
                    !string.IsNullOrWhiteSpace(dataEnv) ? dataEnv.Trim() : !string.IsNullOrEmpty(remembered) ? remembered : "(not looked for yet)",
                    !string.IsNullOrWhiteSpace(dataEnv) ? "set by " + dataName
                    : !string.IsNullOrEmpty(remembered) ? "the default: remembered in state/DataPath.txt (by SetData, or found by itself the first time)"
                    : "the default: found by itself (Steam, Xbox, the registry) by the first command that needs it"));
            }
            if (GameShort.Length > 0 || Packs.All().Count == 0) Data(GameShort, Dir, "");
            else
            {
                // The engine reads no game: a row for each game that has a pack, and one for the variable that is any game's
                // (GAPS S279: only that one was shown, so a folder set for one game wasn't in the table)
                if (DataEnv("").Value != null) Data("", Dir, "");
                foreach (var p in Packs.All())
                {
                    Data(p.Game, Packs.GameHome(Dir, p.Game), "BETHAGENT_DATA_" + p.Game.ToUpperInvariant());
                    string order = "BETHAGENT_PLUGINS_TXT_" + p.Game.ToUpperInvariant();
                    if (Environment.GetEnvironmentVariable(order) is { Length: > 0 } txt) rows.Add(($"{order} (the load order)", txt.Trim(), "set by " + order));
                    if (BethAgent.Service.ServiceConfig.Mo2Env(p.Game) is { Value: { } mo2 } named) rows.Add(($"{named.Name} (Mod Organizer 2)", mo2.Replace("|", ", profile "), "set by " + named.Name));
                }
            }
            string? agent = Environment.GetEnvironmentVariable("BETHAGENT_AGENT");
            rows.Add(("BETHAGENT_AGENT", string.IsNullOrEmpty(agent) ? "cli" : agent, string.IsNullOrEmpty(agent) ? "the default: cli" : "set by BETHAGENT_AGENT"));
            return rows;
        }

        /// <summary>The home's row of that table. <paramref name="named"/>: BETHAGENT_HOME where the question was asked. The service sets
        /// that variable for itself, so its own says nothing of who named the home (GAPS S282).</summary>
        public static (string Setting, string InEffect, string From) HomeRow(string? named) =>
            ("BETHAGENT_HOME (the home)", Dir, !string.IsNullOrWhiteSpace(named) && Directory.Exists(named) ? "set by BETHAGENT_HOME" : "the default: the folder above the program that holds bethagent.home");

        /// <summary>The SetData command: remember the Data folder in state\DataPath.txt.</summary>
        public static void SetDataFolder(string path)
        {
            string full = UserPath(path.Trim().Trim('"'));
            if (!Directory.Exists(full)) { Console.Error.WriteLine($"That folder doesn't exist: {full}"); Environment.ExitCode = 2; return; }
            if (MainPlugin.Length > 0 && !File.Exists(Path.Combine(full, MainPlugin)))
                Console.Error.WriteLine($"Warning: no {MainPlugin} in {full}. Saved anyway; check this is the game's Data folder.");
            WriteState("DataPath.txt", full);
            _data = full; _dataHome = Dir;
            Console.WriteLine($"Data folder set to: {full}. If the BethAgent service is running, restart it: beth Service restart");
        }

        /// <summary>
        /// Splits "a.esm,b.esm" into plugins, keeping a comma that is part of a file's name or folder: pieces that join up into
        /// an existing file (a path, or a name in Data) stay one entry, longest match first.
        /// </summary>
        public static List<string> SplitPluginList(string input)
        {
            var pieces = input.Split(',');
            var result = new List<string>();
            string dataPath = DataFolder();
            for (int i = 0; i < pieces.Length; i++)
            {
                int end = i;
                for (int j = pieces.Length - 1; j > i; j--)
                {
                    string joined = string.Join(",", pieces[i..(j + 1)]).Trim();
                    if (File.Exists(UserPath(joined)) || (InData?.Invoke(dataPath, joined) ?? File.Exists(Path.Combine(dataPath, joined)))) { end = j; break; }
                }
                string entry = string.Join(",", pieces[i..(end + 1)]).Trim();
                if (entry.Length > 0) result.Add(entry);
                i = end;
            }
            return result;
        }

        // ---------------------------------------------------------------- Scratch and kept folders
        static string? _marked;

        /// <summary>The service's scratch folder for a home: emptied by the coordinator at every start.</summary>
        public static string ScratchFolder(string home) => Path.Combine(home, "scratch");

        /// <summary>
        /// The service's scratch folder: working files that are only good while this service runs. The coordinator empties
        /// it at every start. Null outside a service worker.
        /// </summary>
        public static string? JobScratch =>
            SessionServer.Active && Environment.GetEnvironmentVariable("BETHAGENT_SCRATCH") is { Length: > 0 } s ? s : null;

        /// <summary>
        /// The home's scratch folder: working files that are only good until the service starts again (SQL tables,
        /// round-trip copies, verify files). The kept indexes are in <see cref="Indexes"/>. In a service worker the coordinator made it and emptied it at start. A
        /// plain run makes it itself, with the marker that tells the service the folder is BethAgent's own.
        /// </summary>
        public static string Scratch
        {
            get
            {
                string? root = JobScratch;
                if (root != null) return root;
                root = ScratchFolder(Dir);
                if (_marked == root && Directory.Exists(root)) return root;
                try
                {
                    Directory.CreateDirectory(root);
                    string marker = Path.Combine(root, Service.ServiceHost.ScratchMarker);
                    if (!File.Exists(marker) && !Directory.EnumerateFileSystemEntries(root).Any())
                        File.WriteAllText(marker, "BethAgent's scratch folder. The service empties it every time it starts: don't keep anything here.\n");
                    _marked = root;
                    SweepOld(root, marker);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return root;
            }
        }

        /// <summary>How long a plain run leaves a scratch file that nothing has written since.</summary>
        const int ScratchDays = 3;

        /// <summary>
        /// The service empties the scratch folder when it starts; where commands only ever run without it, nothing did,
        /// and the folder grew with every plugin and every build asked about. A plain run therefore removes, once, the
        /// files nothing has written for <see cref="ScratchDays"/> days: only in a folder with BethAgent's marker, and
        /// not while a service runs on this home (its workers know their files by name).
        /// </summary>
        static void SweepOld(string root, string marker)
        {
            try
            {
                if (!File.Exists(marker) || SessionServer.IsRunning()) return;
                var before = DateTime.UtcNow.AddDays(-ScratchDays);
                foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    if (f.Equals(marker, StringComparison.OrdinalIgnoreCase)) continue;
                    try { if (File.GetLastWriteTimeUtc(f) < before) File.Delete(f); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>kept\ under the home: what outlives a service start (the reports' history and decompiled scripts).</summary>
        public static string Kept => Path.Combine(Dir, "kept");

        /// <summary>The marker file that says the indexes folder is BethAgent's own: only then does anything delete in it.</summary>
        public const string IndexesMarker = ".bethagent-indexes";
        public const string IndexesMarkerText = "BethAgent's kept indexes (header\\, links\\): made from the plugin files and kept between service starts. 'indexes' shows them; 'indexes drop all' deletes them. Don't keep anything else here.\n";
        static string? _indexesMarked;

        /// <summary>
        /// indexes\ under the home (J31, 2026-11-15): the indexes BethAgent builds from the plugin files, kept between
        /// service starts and brought up to date plugin by plugin: header\ (the header index's segments) and links\ (the
        /// link index). Each part is named by its plugin's reading key, so a part of a changed plugin is never read. Only
        /// indexes are kept here, never record data. With keepStartupIndexes false in bethagent.json the service empties
        /// header\ and links\ at every start. Made here with its marker, like the scratch folder.
        /// </summary>
        public static string Indexes
        {
            get
            {
                string root = Path.Combine(Dir, "indexes");
                if (_indexesMarked == root && Directory.Exists(root)) return root;
                try
                {
                    Directory.CreateDirectory(root);
                    string marker = Path.Combine(root, IndexesMarker);
                    if (!File.Exists(marker) && !Directory.EnumerateFileSystemEntries(root).Any()) File.WriteAllText(marker, IndexesMarkerText);
                    _indexesMarked = root;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return root;
            }
        }

        // ---------------------------------------------------------------- Small state files
        /// <summary>A small state file: state\name under the home.</summary>
        public static string StatePath(string name) => Path.Combine(Dir, "state", name);

        /// <summary>A state file's text: from state\, else from Cache\ where earlier versions kept it (read only, so the user's settings carry over). Null when neither is there.</summary>
        public static string? ReadState(string name) => ReadState(name, Dir);

        /// <summary>The same for another home: a game's own folder, read by the engine.</summary>
        public static string? ReadState(string name, string home)
        {
            foreach (var path in new[] { Path.Combine(home, "state", name), Path.Combine(OldCacheFolder(home), name) })
            {
                try { if (File.Exists(path)) return File.ReadAllText(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        public static void WriteState(string name, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath(name))!);
            File.WriteAllText(StatePath(name), text);
        }

        // ---------------------------------------------------------------- What earlier versions left behind
        /// <summary>The two folders 1.x kept databases in. Never read, written or deleted.</summary>
        public static string OldCacheFolder(string home) => Path.Combine(home, "Cache");
        public static string OldServiceData(string home) => Path.Combine(home, "Service", "data");

        /// <summary>How much the two old database folders hold: bytes and files. Sizes only: no file is opened.</summary>
        public static (long Bytes, int Files) OldData(string home)
        {
            long bytes = 0; int files = 0;
            foreach (var (dir, pattern) in new[] { (OldCacheFolder(home), "*.db*"), (OldServiceData(home), "*") })
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in new DirectoryInfo(dir).EnumerateFiles(pattern)) { bytes += f.Length; files++; }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return (bytes, files);
        }

        /// <summary>One line about the old databases, or null when there are none.</summary>
        public static string? OldDataLine(string home)
        {
            var (bytes, files) = OldData(home);
            if (files == 0) return null;
            string size = bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{Math.Max(1, bytes >> 20)} MB";
            return $"Old databases: {OldCacheFolder(home)} and {OldServiceData(home)} hold {size} in {files:N0} file(s) from earlier versions. BethAgent no longer reads or writes them, and never deletes them. What it still needs from Cache (the Data folder's path) is copied out by the first command, so both folders can be deleted when you like.";
        }

        static readonly object _notesGate = new();
        static HashSet<string>? _said;
        static string? _saidHome;

        /// <summary>True while a one-time note hasn't been said on this home. state\notes.txt remembers the ones that were;
        /// it is read again while a note is still open, since another worker may have said it meanwhile.</summary>
        static bool NotSaid(string note)
        {
            if (_said == null || _saidHome != Dir) { _said = new HashSet<string>(StringComparer.Ordinal); _saidHome = Dir; }
            if (_said.Contains(note)) return false;
            try
            {
                string file = StatePath("notes.txt");
                if (File.Exists(file)) foreach (var l in File.ReadAllLines(file)) _said.Add(l.Split('|')[0]);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return !_said.Contains(note);
        }

        static void Said(string note)
        {
            _said!.Add(note);
            try
            {
                string file = StatePath("notes.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.AppendAllText(file, $"{note}|{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Once per home, with the first command's answer after this version is put in: the Data folder's path is copied out
        /// of Cache\ (when state\ has none), and one line says how much the old database folders hold and that they are no
        /// longer used. Nothing is said, and nothing remembered, while neither folder is there.
        /// </summary>
        public static void OldDataNote()
        {
            lock (_notesGate)
            {
                if (_said != null && _saidHome == Dir && _said.Contains("old-databases") && _said.Contains("carried")) return;
                if (!Directory.Exists(OldCacheFolder(Dir)) && !Directory.Exists(OldServiceData(Dir))) return;
                if (NotSaid("carried"))
                {
                    try
                    {
                        string old = Path.Combine(OldCacheFolder(Dir), "DataPath.txt");
                        if (!File.Exists(StatePath("DataPath.txt")) && File.Exists(old)) WriteState("DataPath.txt", File.ReadAllText(old));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    Said("carried");
                }
                if (!NotSaid("old-databases") || OldDataLine(Dir) is not { } line) return;
                Said("old-databases");
                Console.Error.WriteLine("[beth] " + line + " (Said once; 'Service status' shows it too.)");
            }
        }
    }
}
