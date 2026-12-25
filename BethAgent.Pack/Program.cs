using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BethAgent
{
    /// <summary>
    /// The command line: finds the home, hands the command to the service when one runs, and routes a verb to the engine
    /// (Engine\EngineCommands.cs), a test hook (Extensions.cs) or the service's own commands. The older commands were removed
    /// in 2.0 (design\agent-first\notes\remove-old-commands.md); each old name answers with the verb to use instead.
    /// </summary>
    public class Program
    {
        internal static void Main(string[] args)
        {
            // Numbers are shown the same way whatever language the computer is set to (1.5, never 1,5).
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            // The shared code (BethAgent.Host) has no game in it: tell it this pack's
            GameHooks.Install();
            // The service runs as "service run <home>" from a copy of the program, and its workers as "service worker <home> <pipe>"
            bool host = !SessionServer.Active && args.Length >= 3 && args[0].Equals("service", StringComparison.OrdinalIgnoreCase)
                && (args[1].Equals("run", StringComparison.OrdinalIgnoreCase) || args[1].Equals("worker", StringComparison.OrdinalIgnoreCase));
            if (host) Environment.SetEnvironmentVariable("BETHAGENT_HOME", args[2]);
            Home.Pin();
            if (host && args[1].Equals("run", StringComparison.OrdinalIgnoreCase)) { Service.ServiceHost.Run(); return; }
            if (host && args.Length >= 4) { Service.ServiceWorker.Run(args[3]); return; }
            // While the service runs, every command goes to it
            if (!SessionServer.Active && args.Length > 0 && !args[0].Equals("service", StringComparison.OrdinalIgnoreCase) && SessionServer.IsRunning())
            {
                // BethAgent's service has a pack for each game: this program's commands are its own game's
                Environment.ExitCode = SessionServer.Client(args, GameInfo.Pack);
                return;
            }
            if (!SessionServer.Active) try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch (IOException) { } // answers use →, ×, …

            var argList = CommandLine.ParseGlobalOptions(args.ToList());
            if (argList.Count < 1) { PrintHelp(); return; }
            if (!SessionServer.Active && RunOnChosenCollector(args, argList[0])) return;
            // --allow-heavy: the caller's OK for a command that finds it needs a lot of memory (Service\JobContext.cs)
            if (CommandLine.TakeFlag(argList, "--allow-heavy")) Service.JobContext.AllowHeavyLocal = true;
            // --allow-heavy=save-index: the third answer (J33): yes, and save the index that makes this question fast
            if (argList.FirstOrDefault(Service.JobContext.IsSaveFlag) is { } saveIndex)
            {
                argList.Remove(saveIndex);
                Service.JobContext.AllowHeavyLocal = true;
                Service.JobContext.SaveIndexLocal = true;
            }
            string command = argList[0].ToLowerInvariant();
            var rest = argList.Skip(1).ToList();

            try
            {
                // Said once, with the first command that runs after this version is put in: the old databases are no longer used
                if (!command.StartsWith("__", StringComparison.Ordinal) && command is not ("service" or "version" or "--version" or "-v")) Home.OldDataNote();
                switch (command)
                {
                    case "version" or "--version" or "-v":
                        string asmPath = typeof(Program).Assembly.Location;
                        var built = File.Exists(asmPath) ? File.GetLastWriteTime(asmPath) : DateTime.MinValue;
                        string mutagen = (typeof(GameMod).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion.Split('+')[0] ?? "?";
                        Console.WriteLine($"{GameInfo.Pack} pack {Extensions.DisplayVersion} | Mutagen {mutagen} | Built: {built:yyyy-MM-dd HH:mm:ss} | Home: {Home.Dir}");
                        break;
                    case "help" or "--help" or "-h":
                        PrintHelp();
                        break;
                    case "service":
                        if (SessionServer.Active && !(rest.Count > 0 && rest[0].Equals("config", StringComparison.OrdinalIgnoreCase))) { Console.WriteLine("You're already in the service: this command is for starting and stopping it."); return; }
                        SessionServer.Command(rest);
                        break;
                    case "setdata":
                        if (rest.Count < 1) { Console.WriteLine($"Usage: beth --game {GameInfo.Pack} SetData <path to {GameInfo.Name}'s Data folder>"); return; }
                        Home.SetDataFolder(rest[0]);
                        break;
                    case "setmo2":
                        Mo2Use.Command(rest);
                        break;
                    default:
                        // The engine's verbs, then a retired name, then the tests' hook commands (Extensions.cs; none in a user's home)
                        if (Engine.EngineCommands.TryRun(command, rest))
                        {
                            // The caller answered "save_index" (J33): with no service to queue it, the index is made now, after the answer
                            if (!SessionServer.Active && Service.JobContext.IndexAfter == "world") Engine.LinksJob.WorldAfterAnswer();
                            break;
                        }
                        if (Retired.TryGetValue(command, out var instead)) { RetiredCommand(argList[0], instead); break; }
                        if (!Extensions.TryRun(command, rest)) UnknownCommand(argList[0]);
                        break;
                }
            }
            catch (FileNotFoundException ex)
            {
                // A plugin or file that isn't there: say so, no stack trace
                Console.WriteLine($"Error: {ex.Message}");
                Environment.ExitCode = 1;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException || !Service.ServiceWorker.Connected)
            {
                // A command that stopped on an exception nothing above expected: the error line and exit code 2, never 0
                // (in a service worker, running out of the heap's limit goes to the worker: the command's limit error, J57)
                // (S43: a crash inside an add-on's command exited 0)
                Crashed(ex, null);
            }
        }

        /// <summary>
        /// A command run without the service follows workerGarbageCollector as the service's workers do (J59, 2026-11-15):
        /// "auto" is server when one command may use 2.5 GB or more (workerMaxMB in effect: a PC of about 15 GB or more),
        /// else workstation; "server" and "workstation" pick it. .NET fixes the collector when a process starts, and this
        /// program starts on server (BethAgent.Pack.csproj). When the setting picks the other one, the command is run again in a
        /// new process with DOTNET_gcServer set (about 0.2 s), which inherits this console, its input and its output; this
        /// one waits and passes on its exit code. Ctrl+C reaches both: the new one stops its command, this one waits for it.
        /// A DOTNET_gcServer already set to the collector wanted isn't asked again (no loop). The service's own commands
        /// (start, stop, config), Version, help, SetData and Extensions read no plugin and run where they are.
        /// True when the command ran in the new process.
        /// </summary>
        static bool RunOnChosenCollector(string[] args, string command)
        {
            if (command.ToLowerInvariant() is "service" or "version" or "--version" or "-v" or "help" or "--help" or "-h" or "setdata" or "setmo2") return false;
            bool want = Service.ServiceConfig.Load(Home.EngineDir, makeFile: false).ServerGcPlain;
            if (System.Runtime.GCSettings.IsServerGC == want) return false;
            string value = want ? "1" : "0";
            if (Environment.GetEnvironmentVariable("DOTNET_gcServer") == value) return false;
            string? self = Environment.ProcessPath;
            // This program is the pack's own, or BethAgent.exe running this pack inside itself (PackStart)
            string selfName = self == null ? "" : Path.GetFileNameWithoutExtension(self);
            bool own = selfName.Equals("BethAgent.Pack", StringComparison.OrdinalIgnoreCase)
                || (PackStart.Prefix.Length > 0 && selfName.Equals("BethAgent", StringComparison.OrdinalIgnoreCase));
            if (self == null || !own) return false; // run through dotnet.exe: stay
            var psi = new System.Diagnostics.ProcessStartInfo(self) { UseShellExecute = false, WorkingDirectory = Home.CallerCwd };
            foreach (var a in PackStart.Prefix) psi.ArgumentList.Add(a);
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["DOTNET_gcServer"] = value;
            if (want) psi.Environment["DOTNET_GCDynamicAdaptationMode"] = "1"; else psi.Environment.Remove("DOTNET_GCDynamicAdaptationMode");
            ConsoleCancelEventHandler wait = (_, e) => e.Cancel = true;
            Console.CancelKeyPress += wait;
            try
            {
                using var p = System.Diagnostics.Process.Start(psi);
                if (p == null) return false;
                BethAgent.Service.ServiceHost.EndsWithThis(p);
                p.WaitForExit();
                Environment.ExitCode = p.ExitCode;
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // couldn't start it: run here, on the collector this process has
            finally { Console.CancelKeyPress -= wait; }
        }

        /// <summary>
        /// The answer of a command that stopped on an unexpected exception: "Error: … Fix: …" with the exception's own
        /// text, exit code 2 (an error, as for every verb), then the cause and where it happened.
        /// </summary>
        internal static void Crashed(Exception ex, string? addOnCommand)
        {
            string what = (addOnCommand != null ? $"the add-on command {addOnCommand} stopped: " : "") + ex.Message;
            Service.JobContext.Fail(what, "BethAgent didn't expect this error. Run the command again (a plugin written or removed while it was read can cause it); if it happens again, report it with the lines below", 2);
            // Mutagen's load-order import wraps the real cause (which plugin, what failed) several levels deep.
            var root = ex;
            while (root.InnerException != null) root = root.InnerException;
            if (root != ex) Console.WriteLine($"Cause: {root.GetType().Name}: {root.Message}");
            Console.WriteLine(ex.StackTrace);
            // Parallel.For's AggregateException keeps the place it was thrown in its inner exception only
            if (root != ex && root.StackTrace != null) Console.WriteLine("Thrown at:" + Environment.NewLine + root.StackTrace);
        }

        /// <summary>
        /// The older commands, removed in 2.0, each with what answers it now (the verb, and how to ask). An old script that
        /// still calls one gets one line, Error: ... Fix: use ..., and exit code 2, not "no such command". Twelve older
        /// names (Query, Check, Refs, LoadOrder, Leveled, Dialogue, Sources, Scripts, Changes, Archive, Materials, Assets)
        /// aren't here: they are verbs again since the 2 came off query2 and the rest (Engine\EngineCommands.cs).
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> Retired = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static void RetiredCommand(string name, string instead) =>
            Service.JobContext.Fail($"{name} was one of BethAgent's older commands, removed in 2.0",
                (instead.StartsWith("nothing:", StringComparison.Ordinal) ? "nothing replaces it" + instead["nothing".Length..] : "use " + instead) + ". 'beth --help' lists the verbs", 2);

        /// <summary>
        /// A name that is no verb, retired command or test hook command: one line, Error: ... Fix: ..., with the nearest names
        /// (verbs first), and exit code 2. Inside beth_run the tool words its own line (Engine\ServiceTools.cs RunTool), so
        /// there a plain line is printed for it to find.
        /// </summary>
        static void UnknownCommand(string name)
        {
            if (Engine.EngineAnswer.ToolMode) { Console.WriteLine($"Unknown command '{name.ToLowerInvariant()}'. Run 'beth --help' for usage."); return; }
            var verbs = Engine.EngineCommands.Verbs.Select(v => v.Verb).ToList();
            var others = new[] { "Service", "SetData", "SetMO2", "Version" };
            var near = BethAgent.SchemaGen.NearNames.Pick(name, verbs.Concat(others).Concat(Extensions.CommandNames()).Distinct(StringComparer.OrdinalIgnoreCase),
                v => new[] { v }, 4, always: false);
            near = near.OrderBy(v => verbs.Contains(v) ? 0 : 1).ToList();
            Service.JobContext.Fail($"there is no verb or command named '{name}'",
                (near.Count > 0 ? BethAgent.SchemaGen.NearNames.Fix(near) + ". " : "") + "'beth --help' lists the verbs", 2);
        }

        static void PrintHelp()
        {
            Console.WriteLine($"BethAgent, the {GameInfo.Name} pack - reads the game's plugins live from its Data folder. Nothing is stored, so nothing is stale.");
            Console.WriteLine(@"Another game: --game <name> before the command ('beth packs' lists the games that have a pack here).
Global flags: --json (a verb's answer as one JSON object) | --allow-heavy (run a command that said its cost first)
Service start | stop | restart | status | config   runs BethAgent as a service (settings: bethagent.json): many commands at once,
  from many agents (the agent server, 'BethAgent.exe mcp', is the main way in). While it runs, every command goes to it.
  Service config shows every setting in effect and where it came from; bethagent.json explains each one above its line.

The verbs. Each takes its options by name; <verb> --help shows them:");
            foreach (var v in Engine.EngineCommands.Verbs) Console.WriteLine($"  {v.Verb,-12} {char.ToUpperInvariant(v.What[0])}{v.What[1..]}");
            Console.WriteLine(@"
Other:
  SetData <path>     Remember where the game's Data folder is (needed only when it isn't found by itself;
                     the BETHAGENT_DATA_<GAME> environment variable, when set, wins over it)
  SetMO2 <folder>    Read the game as Mod Organizer 2 shows it: the instance's folder [--profile <name>]; SetMO2 off
  Version");
            foreach (var line in Extensions.HelpLines()) Console.WriteLine(line);
        }
    }
}
