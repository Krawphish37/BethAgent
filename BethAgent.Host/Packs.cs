using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BethAgent
{
    /// <summary>
    /// The game packs the engine found. A pack is a folder with pack.json and the program that reads one game's plugins
    /// (Mutagen's library for that game, the record code built for it, its schema). The engine itself reads no plugin:
    /// it starts a pack's program, as a service worker or for one command.
    /// Where packs are looked for, in order: the folder BETHAGENT_PACKS names, packs\ beside the engine's bin folder,
    /// packs\ under the home. Each folder in there with a pack.json is one pack.
    /// </summary>
    /// <summary>Set when this program runs as one game's reader ("--pack &lt;folder&gt;"): the game's folder, and the
    /// arguments the reader puts first when it starts this program again for itself.</summary>
    public static class PackStart
    {
        public static string? Folder;
        public static string[] Prefix = Array.Empty<string>();
    }

    public static class Packs
    {
        /// <summary>
        /// The number of the agreement between the engine and a pack's program: how the service starts a worker and
        /// what the two say to each other (Service\Protocol.cs), the environment variables a pack is started with,
        /// and the folders a pack is given. A pack's pack.json states the number it was built for; the engine uses a
        /// pack only when it is this number, and says which download brings the two together when it is not.
        /// Raise it with every version that goes out. A game's code runs inside BethAgent.exe with the engine's own
        /// BethAgent.Host, and .NET refuses an older one than that code was built with: with the same number, an update that
        /// left the old program in bin\ (an open agent session holds it) ended in a crash instead of this line.
        /// </summary>
        public const int Contract = 5;    // 2: 1.1.0; 3: 1.1.1; 4: 1.1.2; 5: 1.1.3

        /// <summary>One pack: the game it reads, its folder, and its program.</summary>
        public sealed record Pack(string Game, string Folder, string Program, string Version, int Contract = Packs.Contract)
        {
            /// <summary>True when the pack is a folder of code this program runs inside itself (one program for every game:
            /// pack.json names a .dll); false when it is a program of its own.</summary>
            public bool InProgram => Program.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            /// <summary>The program to start for this game: the pack's own, or this one (with <see cref="Prefix"/>).</summary>
            public string Exe => InProgram ? Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "BethAgent.exe") : Path.Combine(Folder, Program);
            /// <summary>The arguments that go before a command when this program is the game's reader.</summary>
            public IReadOnlyList<string> Prefix => InProgram ? new[] { "--pack", Folder } : Array.Empty<string>();
        }

        sealed class PackFile
        {
            public string? Game { get; set; }
            public string? Program { get; set; }
            public string? Version { get; set; }
            public int Contract { get; set; }
        }

        public const string EnvName = "BETHAGENT_PACKS";
        static List<Pack>? _all;
        static readonly List<Pack> _refused = new();
        static string? _folder;

        /// <summary>The folder the packs are in (the first of the three places that exists), or null.</summary>
        public static string? Folder
        {
            get
            {
                if (_folder != null) return _folder;
                var places = new List<string>();
                if (Environment.GetEnvironmentVariable(EnvName) is { Length: > 0 } env) places.Add(env.Trim());
                places.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "packs")));
                places.Add(Path.Combine(Home.Dir, "packs"));
                return _folder = places.FirstOrDefault(Directory.Exists);
            }
        }

        /// <summary>Every pack found, by game name.</summary>
        public static IReadOnlyList<Pack> All()
        {
            if (_all != null) return _all;
            var found = new List<Pack>();
            if (Folder is { } root)
            {
                foreach (var dir in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                {
                    string file = Path.Combine(dir, "pack.json");
                    if (!File.Exists(file)) continue;
                    try
                    {
                        var p = JsonSerializer.Deserialize<PackFile>(File.ReadAllText(file), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (p?.Game is not { Length: > 0 } game || p.Program is not { Length: > 0 } program) continue;
                        if (!File.Exists(Path.Combine(dir, program))) continue;
                        var pack = new Pack(game, dir, program, p.Version ?? "?", p.Contract);
                        if (pack.Contract == Contract) found.Add(pack); else _refused.Add(pack);
                    }
                    catch (JsonException) { }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return _all = found;
        }

        /// <summary>A game's own folder under the engine's home: its indexes, state and kept files. One per game, so two
        /// games' files never mix.</summary>
        public static string GameHome(string engineHome, string game) => Path.Combine(engineHome, "games", game.ToLowerInvariant());

        /// <summary>The pack for a game's name (any case), or null.</summary>
        public static Pack? Find(string game) => All().FirstOrDefault(p => p.Game.Equals(game, StringComparison.OrdinalIgnoreCase));

        /// <summary>The pack used when no game is named: the only one, else the one BETHAGENT_GAME names, else Starfield's, else the first.</summary>
        public static Pack? Default()
        {
            var all = All();
            if (all.Count <= 1) return all.FirstOrDefault();
            if (Environment.GetEnvironmentVariable("BETHAGENT_GAME") is { Length: > 0 } g && Find(g.Trim()) is { } named) return named;
            return Find("Starfield") ?? all[0];
        }

        /// <summary>The packs that are there but were built for another contract number: the engine doesn't use them.</summary>
        public static IReadOnlyList<Pack> Refused() { All(); return _refused; }

        static string EngineVersion => typeof(Packs).Assembly.GetName().Version?.ToString(3) ?? "?";

        /// <summary>Why a pack is not used, and the download that fixes it.</summary>
        public static string RefusedLine(Pack p) => p.Contract < Contract
            ? $"Error: the {p.Game} pack here (version {p.Version}, in {p.Folder}) was made for an older BethAgent than this one ({EngineVersion}). Fix: unpack BethAgent's download again over its folder, so that bin\\ and packs\\ are of one version."
            : $"Error: the {p.Game} pack here (version {p.Version}, in {p.Folder}) needs a newer BethAgent than this one ({EngineVersion}). Fix: unpack the download of BethAgent {p.Version} or newer over BethAgent's folder, so that bin\\ and packs\\ are of one version.";

        /// <summary>What to say when no pack is there.</summary>
        public static string NoneLine() => Refused().Count > 0 ? RefusedLine(Refused()[0]) :
            $"Error: no game pack was found ({(Folder is { } f ? "none in " + f : "there is no packs folder beside the program or in " + Home.Dir)}). Fix: unpack BethAgent's download again (its packs\\ folder holds each game's part), or set {EnvName} to the folder the packs are in.";

        /// <summary>What to say when the game that was named has no pack that can be used.</summary>
        public static string NoPackLine(string game) =>
            Refused().FirstOrDefault(p => p.Game.Equals(game, StringComparison.OrdinalIgnoreCase)) is { } refused ? RefusedLine(refused)
            : All().Count == 0 ? NoneLine()
            : $"Error: there is no game pack for '{game}'. Fix: name one of the games that have a pack here: {string.Join(", ", All().Select(p => p.Game))}.";
    }
}
