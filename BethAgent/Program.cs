using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BethAgent.Service;

namespace BethAgent
{
    /// <summary>
    /// BethAgent's engine: the command line and the service. It reads no plugin and has nothing of Mutagen in it.
    /// Reading a game's plugins is a game pack's work (packs\&lt;game&gt;, BethAgent.Packs): the service starts a pack's
    /// program for each worker, and a command given while no service runs is run by the pack's program directly.
    /// </summary>
    public static class Program
    {
        static int Main(string[] args)
        {
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            // "--pack <folder> ...": this program as one game's reader (PackLoader); the rest is that game's command
            if (args.Length >= 2 && args[0] == "--pack") return PackLoader.Run(args[1], args.Skip(2).ToArray());
            // The agent server (MCP) as a mode of this program: "BethAgent.exe mcp [--home <folder>]". The same code is
            // also built as its own program, BethAgent.Mcp.exe.
            if (args.Length >= 1 && args[0] == "mcp") return BethAgent.Mcp.Program.Main(args.Skip(1).ToArray()).GetAwaiter().GetResult();
            // The service runs as "service run <home>" from a copy of this program
            bool host = args.Length >= 3 && args[0].Equals("service", StringComparison.OrdinalIgnoreCase) && args[1].Equals("run", StringComparison.OrdinalIgnoreCase);
            if (host) Environment.SetEnvironmentVariable("BETHAGENT_HOME", args[2]);
            Home.Pin();
            if (host)
            {
                // Its workers are the packs' programs, each started for the game a command names
                ServiceHost.UsePacks = true;
                ServiceHost.Run();
                return Environment.ExitCode;
            }

            // --game <name> (anywhere before the command's own words end): the game the command is for. Without it:
            // the only pack, else the one BETHAGENT_GAME names, else Starfield's.
            string? game = null;
            int g = Array.FindIndex(args, a => a.Equals("--game", StringComparison.OrdinalIgnoreCase));
            if (g >= 0)
            {
                if (g + 1 >= args.Length) { Console.WriteLine($"Error: --game needs a game's name. Fix: one of {GameNames()}."); return 2; }
                game = args[g + 1];
                args = args.Where((_, i) => i != g && i != g + 1).ToArray();
                if (Packs.Find(game) == null)
                {
                    bool json = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase));
                    if (json) Console.Write(Wire.RenderJson(Wire.Failed(Packs.NoPackLine(game)))); else Console.WriteLine(Packs.NoPackLine(game));
                    return 2;
                }
            }
            string command = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            switch (command)
            {
                case "service" or "session":
                    // Starting it needs a pack: its workers are the pack's program
                    string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "";
                    if (sub is "start" or "restart" && Packs.Default() == null) { Console.WriteLine(Packs.NoneLine()); return 2; }
                    SessionServer.Command(args.Skip(1).ToList());
                    return Environment.ExitCode;
                case "packs":
                    PrintPacks();
                    return 0;
                case "version" or "--version" or "-v":
                    PrintVersion();
                    return 0;
            }

            // While the service runs, every command goes to it
            if (args.Length > 0 && SessionServer.IsRunning()) return SessionServer.Client(args, game);

            // No service: the pack's program runs the command here, on this console
            var pack = game != null ? Packs.Find(game) : Packs.Default();
            if (pack == null) { Console.WriteLine(Packs.NoneLine()); return 2; }
            return RunPack(pack, args, capture: false).Code;
        }

        static string GameNames() => Packs.All().Count > 0 ? string.Join(", ", Packs.All().Select(p => p.Game)) : "(no pack was found)";

        /// <summary>Runs a pack's program with these arguments and this home, and waits. With capture its output is returned, not shown.</summary>
        static (int Code, string Out) RunPack(Packs.Pack pack, IEnumerable<string> args, bool capture)
        {
            var psi = new ProcessStartInfo(pack.Exe) { UseShellExecute = false, WorkingDirectory = Home.CallerCwd, RedirectStandardOutput = capture };
            foreach (var a in pack.Prefix) psi.ArgumentList.Add(a);
            foreach (var a in args) psi.ArgumentList.Add(a);
            if (pack.InProgram)
            {
                // This program's own start is the engine's (workstation collector): a reader starts on the collector the
                // settings pick, as a separate pack's program does by itself
                bool server = ServiceConfig.Load(Home.EngineDir, makeFile: false).ServerGcPlain;
                psi.Environment["DOTNET_gcServer"] = server ? "1" : "0";
                if (server) psi.Environment["DOTNET_GCDynamicAdaptationMode"] = "1"; else psi.Environment.Remove("DOTNET_GCDynamicAdaptationMode");
            }
            // The game's own folder is the pack's home; the settings and the service stay the engine's
            string home = Packs.GameHome(Home.Dir, pack.Game);
            Directory.CreateDirectory(home);
            psi.Environment["BETHAGENT_HOME"] = home;
            psi.Environment[Home.EngineHomeEnv] = Home.Dir;
            // Ctrl+C reaches both programs: the pack's stops its command, this one waits for it
            ConsoleCancelEventHandler wait = (_, e) => e.Cancel = true;
            Console.CancelKeyPress += wait;
            try
            {
                using var p = Process.Start(psi);
                if (p == null) return (2, "");
                ServiceHost.EndsWithThis(p); // killed from outside, this program takes the reader with it (GAPS S279)
                string text = capture ? p.StandardOutput.ReadToEnd() : "";
                p.WaitForExit();
                return (p.ExitCode, text);
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                Console.WriteLine($"Error: the {pack.Game} pack's program couldn't be started ({pack.Exe}: {e.Message}). Fix: put the pack's folder back as it was unpacked.");
                return (2, "");
            }
            finally { Console.CancelKeyPress -= wait; }
        }

        static string OwnVersion =>
            (typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion.Split('+')[0] ?? "?";

        static void PrintVersion()
        {
            Console.WriteLine($"BethAgent {OwnVersion} | Home: {Home.Dir}");
            foreach (var p in Packs.All())
            {
                string line = RunPack(p, new[] { "version" }, capture: true).Out.Trim();
                Console.WriteLine("  " + (line.Length > 0 ? line : $"{p.Game} pack: its program gave no version"));
            }
            foreach (var p in Packs.Refused()) Console.WriteLine("  " + Packs.RefusedLine(p));
            if (Packs.All().Count == 0 && Packs.Refused().Count == 0) Console.WriteLine("  " + Packs.NoneLine());
        }

        static void PrintPacks()
        {
            var all = Packs.All();
            if (all.Count == 0) { Console.WriteLine(Packs.NoneLine()); return; }
            Console.WriteLine($"Game packs in {Packs.Folder}: {all.Count}. Used when no game is named: {Packs.Default()!.Game}.");
            foreach (var p in all) Console.WriteLine($"  {p.Game,-12} {p.Version,-10} {p.Folder}   (its indexes and state: {Packs.GameHome(Home.Dir, p.Game)})");
            foreach (var p in Packs.Refused()) Console.WriteLine("  Not used: " + Packs.RefusedLine(p)["Error: ".Length..]);
            Console.WriteLine("Name the game with --game <name> before a command; an agent's tool takes game=<name>.");
        }
    }
}
