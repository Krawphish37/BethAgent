// The setting mo2 at work: which Mod Organizer 2 instance this game is read through, asked at every question (GameHooks gives
// it to Home.DataFolder). What MO2's files say and how they are merged: BethAgent.Index\Mo2.cs and DataView.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BethAgent.Index;
using BethAgent.Service;

namespace BethAgent
{
    static class Mo2Use
    {
        sealed record State(string Setting, Mo2Instance Instance, DateTime Ini, string Data, bool Inside);
        static State? _now;
        static readonly object _gate = new();

        /// <summary>Started from MO2: the disk itself shows the merged folder, so nothing is merged a second time.</summary>
        public static readonly Lazy<bool> Inside = new(() => MemoryInfo.UnderMo2);

        /// <summary>The Data folder of the instance the setting names, its mods laid over it from now on; null when no instance is named.</summary>
        public static string? DataFolder()
        {
            string? setting = ServiceConfig.Load(Home.EngineDir, makeFile: false).Mo2;
            lock (_gate)
            {
                if (string.IsNullOrWhiteSpace(setting))
                {
                    if (_now is { Inside: false } was) DataView.Use(was.Data, null);
                    _now = null;
                    return null;
                }
                // The instance's settings are read again when MO2 has written them (another profile chosen, another game folder)
                if (_now is { } n && n.Setting == setting && Stamp(n.Instance) == n.Ini) return n.Data;
                var (folder, _) = Parts(setting);
                var made = Mo2Instance.Named(folder, GameInfo.MainPlugin, GameInfo.Name);
                var ini = Stamp(made);
                if (!Directory.Exists(made.Data)) throw new Mo2Exception($"the Mod Organizer 2 instance {made.Folder} names a game folder without Data: {made.GamePath}", "start Mod Organizer 2 once with this instance, then ask again");
                if (_now is { Inside: false } before && !before.Data.Equals(made.Data, StringComparison.OrdinalIgnoreCase)) DataView.Use(before.Data, null);
                var next = new State(setting, made, ini, made.Data, Inside.Value);
                if (!next.Inside)
                {
                    // (the plan is made from the state in use when it is asked for, so the profile chosen in MO2 is followed)
                    var first = Plan(next);
                    DataView.Use(made.Data, new MergedData(made.Data, () => _now is { Inside: false } s && s.Data.Equals(made.Data, StringComparison.OrdinalIgnoreCase) ? Plan(s) : first));
                }
                _now = next;
                return made.Data;
            }
        }

        static DateTime Stamp(Mo2Instance i) => File.GetLastWriteTimeUtc(Path.Combine(i.Folder, Mo2Instance.IniName));

        static (string Folder, string? Profile) Parts(string setting) => setting.Split('|', 2) is { Length: 2 } two ? (Home.UserPath(two[0].Trim()), two[1].Trim()) : (Home.UserPath(setting.Trim()), null);

        static MergePlan Plan(State s)
        {
            return s.Instance.Plan(Parts(s.Setting).Profile, LoadOrder.DefaultPluginsTxt(s.Data), BethAgent.Records.StringFiles.PlayerInis(BethAgent.Records.StringFiles.ReleaseOf(s.Data)));
        }

        /// <summary>What is in use, in one sentence for a load order's or the status' answer; null without the setting.</summary>
        public static string? Said()
        {
            if (_now is not { } s) return null;
            if (s.Inside) return $"Started from Mod Organizer 2: the Data folder is the one it shows, and the setting mo2 ({s.Instance.Folder}) is left aside";
            var (_, named) = Parts(s.Setting);
            string profile = named ?? s.Instance.SelectedProfile;
            var layers = (DataView.Of(s.Data) as MergedData)?.Plan.Layers.Count ?? 1;
            return $"Read through Mod Organizer 2: {s.Instance.Folder}, profile {profile}{(named == null ? " (the one chosen in MO2)" : "")}, {layers - 1:N0} mod{(layers == 2 ? "" : "s")} over {s.Data}";
        }

        /// <summary>Vortex puts its mods into Data itself, and leaves a list of them there.</summary>
        static bool VortexFilled(string data)
        {
            try { return Directory.Exists(data) && Directory.EnumerateFiles(data, "vortex.deployment*.json").Any(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }

        /// <summary>The instances for this game that no setting names: offered, never used unasked. One with no mods on isn't offered: it would show
        /// a game without mods, and another load order (GAPS S320).</summary>
        public static string? Offer()
        {
            if (_now != null || Inside.Value) return null;
            var fit = Mo2Instance.Global().Concat(Mo2Instance.Portable()).DistinctBy(i => i.Folder, StringComparer.OrdinalIgnoreCase)
                .Where(i => { try { return i.Manages(GameInfo.MainPlugin); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } })
                .Select(i => (i.Folder, On: i.ModsOn(), i.Data)).Where(i => i.On > 0).OrderByDescending(i => i.On).ToList();
            return fit.Count == 0 ? null
                : $"Mod Organizer 2 has {(fit.Count == 1 ? "an instance" : fit.Count + " instances")} for {GameInfo.Name} ({string.Join("; ", fit.Select(i => $"{i.Folder}, {i.On:N0} mod{(i.On == 1 ? "" : "s")} on"))}), whose mods aren't in this answer. To read the game as MO2 shows it: beth.cmd --game {GameInfo.Pack} SetMO2 \"{fit[0].Folder}\""
                    + (VortexFilled(fit[0].Data) ? ". Vortex has put mods into this Data folder too: use it only if you play the game through Mod Organizer 2" : "");
        }

        /// <summary>For the proof that the merge is MO2's (build\mo2-check.py): every file of Data as BethAgent sees it, with its size and a hash
        /// of its bytes (of a big file: its first and last 64 KB), then the load order and the ini that count.</summary>
        public static void WriteDataFiles(List<string> args)
        {
            var data = DataView.Of(Path.GetFullPath(Home.DataFolder()));
            data.Refresh();
            using var to = new StreamWriter(args[0], false, new System.Text.UTF8Encoding(false));
            foreach (var (relative, full) in data.TopFiles().Select(f => (Path.GetFileName(f), f)).Concat(data.Loose()))
            {
                using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var bytes = new byte[Math.Min(fs.Length, 131072)];
                if (fs.Length <= 131072) fs.ReadExactly(bytes);
                else { fs.ReadExactly(bytes, 0, 65536); fs.Seek(-65536, SeekOrigin.End); fs.ReadExactly(bytes, 65536, 65536); }
                to.WriteLine($"{relative}\t{fs.Length}\t{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..24]}\t{data.ModOf(full)}");
            }
            File.WriteAllText(args[0] + ".plugins", File.ReadAllText(LoadOrder.PluginsTxtOf(data.Folder)));
            File.WriteAllLines(args[0] + ".inis", BethAgent.Reports.ArchiveOrder.IniFiles(data.Folder));
            if (Mutagen.Bethesda.Inis.Ini.TryGetTypicalPath(BethAgent.Records.StringFiles.ReleaseOf(data.Folder))?.Path is { } ini && File.Exists(data.InsteadOf(ini))) File.WriteAllText(args[0] + ".ini", File.ReadAllText(data.InsteadOf(ini)));
        }

        // ---------------------------------------------------------------- SetMO2
        public static void Command(List<string> args)
        {
            string usage = $"beth.cmd --game {GameInfo.Pack} SetMO2 \"<folder of the MO2 instance>\" [--profile <name>]   |   SetMO2 off   |   SetMO2 (shows what is set)";
            void Error(string what, string fix) { Console.Error.WriteLine($"Error: {what}. Fix: {fix}."); Environment.ExitCode = 2; }
            string? profile = null;
            int at = args.FindIndex(a => a.Equals("--profile", StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                if (at + 1 >= args.Count || args[at + 1].StartsWith("--", StringComparison.Ordinal)) { Error("--profile needs the profile's name", usage); return; }
                profile = args[at + 1].Trim().Trim('"');
                args = args.Where((_, i) => i != at && i != at + 1).ToList();
            }
            if (args.Count > 1) { Error($"SetMO2 takes one folder, and got {args.Count}: {string.Join(" | ", args)}", "put the folder in quotes: " + usage); return; }
            var env = ServiceConfig.Mo2Env(GameInfo.Pack);
            if (args.Count == 0 || args[0].Trim().Length == 0)
            {
                string? now = ServiceConfig.Load(Home.EngineDir).Mo2;
                if (now == null) Console.WriteLine($"No Mod Organizer 2 instance is set for {GameInfo.Name}: its Data folder is read as it is on disk.\n{Offer() ?? "Set one: " + usage}");
                else try { DataFolder(); Console.WriteLine(Said() + $".\nSet {(env.Value != null ? "by " + env.Name : "in " + ServiceConfig.PathFor(Home.EngineDir))}. Off: beth.cmd --game {GameInfo.Pack} SetMO2 off"); }
                    catch (Mo2Exception e) { Error(e.What, e.Fix); }
                return;
            }
            string warn = env.Value != null ? $"\n{env.Name} is set, and wins over bethagent.json as long as it is." : "";
            if (args[0].Trim().Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                if (ServiceConfig.SetMo2(Home.EngineDir, GameInfo.Pack, null, null) is { } bad) { Error(bad, "take the game out of \"mo2\" in that file by hand"); return; }
                Console.WriteLine($"{GameInfo.Name} is read from its Data folder as it is on disk again.{warn}");
                return;
            }
            try
            {
                string folder = Path.TrimEndingDirectorySeparator(Home.UserPath(args[0].Trim().Trim('"')));
                if (File.Exists(folder)) folder = Path.GetDirectoryName(folder)!;     // (ModOrganizer.exe or its ini was named)
                var instance = Mo2Instance.Named(folder, GameInfo.MainPlugin, GameInfo.Name);
                var plan = instance.Plan(profile, null, null);
                if (ServiceConfig.SetMo2(Home.EngineDir, GameInfo.Pack, instance.Folder, profile) is { } bad) { Error(bad, "write \"mo2\" in that file by hand, as its comments say"); return; }
                Console.WriteLine($"{GameInfo.Name} is read through Mod Organizer 2 from now on: {instance.Folder}, profile {profile ?? instance.SelectedProfile}{(profile == null ? " (followed when you choose another in MO2)" : "")}, {(plan.Layers.Count == 1 ? "no" : $"{plan.Layers.Count - 1:N0}")} mods that are on, over {instance.Data}.\n" +
                    (plan.Layers.Count == 1 ? $"So the answers go by this profile's load order alone. If your mods come from Vortex, take this back: beth.cmd --game {GameInfo.Pack} SetMO2 off\n" : "") +
                    $"Changes in MO2 are seen at the next question. MO2's files are only read. Off again: beth.cmd --game {GameInfo.Pack} SetMO2 off{warn}");
            }
            catch (Mo2Exception e) { Error(e.What, e.Fix); }
        }
    }
}
