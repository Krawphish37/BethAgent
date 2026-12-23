using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using BethAgent.Service;

namespace BethAgent
{
    /// <summary>
    /// The command-line side of the BethAgent service (Service\ServiceHost.cs). `Service start` (or `Session start`) opens it;
    /// while it runs, every beth.cmd command goes to it. Agents normally reach it through the MCP adapter (BethAgent.Mcp),
    /// which starts it by itself. It has no idle shutdown: `Service stop` closes it.
    /// </summary>
    public static class SessionServer
    {
        /// <summary>True inside a service worker.</summary>
        public static bool Active;

        public static bool IsRunning() => !Active && Wire.RunningService(Home.EngineDir) != null;

        public static void Command(List<string> args)
        {
            string sub = args.Count > 0 ? args[0].ToLowerInvariant() : "";
            switch (sub)
            {
                case "start": Start(); break;
                case "restart":
                    if (Wire.RunningService(Home.EngineDir) != null) Stop(quiet: true);
                    Start();
                    break;
                case "stop": Stop(quiet: false); break;
                case "status":
                    if (Wire.RunningService(Home.EngineDir) == null) { Console.WriteLine("The service isn't running. Commands still run: each reads what it needs from the plugin files."); if (Home.OldDataLine(Home.EngineDir) is { } oldData) Console.WriteLine(oldData); return; }
                    Console.Write(Call(new Request { Op = "status" }).Out);
                    break;
                case "config":
                    // While the service runs, its own values: its environment is not this command's (GAPS S279)
                    if (Wire.RunningService(Home.EngineDir) != null)
                    {
                        var now = Call(new Request { Op = "config" });
                        if (now.Error == null && now.Out.Length > 0) { Console.Write(now.Out); break; }
                        Console.WriteLine("The running service didn't give its values (it may be of an older version): these are this command's own. 'Service restart' starts it with them.");
                    }
                    Console.WriteLine(ServiceConfig.Describe(Home.EngineDir, Home.SettingsOutsideFile()));
                    break;
                default:
                    Console.WriteLine("Usage: BethAgent Service start | stop | restart | status | config   (Session is the same command. For agents: while the service runs, every command goes to it. Settings: bethagent.json; 'Service config' shows every setting in effect and where it came from)");
                    break;
            }
        }

        static void Stop(bool quiet)
        {
            var p = Wire.RunningService(Home.EngineDir);
            if (p == null) { if (!quiet) Console.WriteLine("The service isn't running."); return; }
            var r = Call(new Request { Op = "stop" });
            if (!p.WaitForExit(30000)) { try { p.Kill(true); } catch (Exception) { } } // it lets running commands finish first (up to 15 s)
            if (!quiet) Console.Write(r.Error ?? r.Out);
        }

        public static void Start()
        {
            // Several agents may start it at the same moment: one at a time; the others find it running.
            using var gate = new Mutex(false, @"Local\bethagent_start_" + Wire.Hash(Home.EngineDir));
            try { gate.WaitOne(TimeSpan.FromSeconds(90)); } catch (AbandonedMutexException) { }
            try { StartLocked(); }
            finally { try { gate.ReleaseMutex(); } catch (ApplicationException) { } }
        }

        static void StartLocked()
        {
            if (Wire.RunningService(Home.EngineDir) is { } p) { Console.WriteLine($"The service is already running (process {p.Id}). Every command goes to it until 'Service stop'."); return; }
            // Run from a copy of the program, so beth.cmd can still rebuild BethAgent while the service runs. A download is
            // never rebuilt (and its folder carries .NET itself), so it runs in place.
            string bin = AppContext.BaseDirectory;
            string exeName = Path.GetFileName(Environment.ProcessPath ?? "BethAgent.Pack.exe");
            if (Home.IsDownload) { StartService(Environment.ProcessPath ?? Path.Combine(bin, exeName)); return; }
            // A folder of this program's own: never the one another program's service copies live in (BethAgent's is bethagent_service_bin)
            string root = Path.Combine(Path.GetTempPath(), Path.GetFileNameWithoutExtension(exeName).ToLowerInvariant() + "_service_bin");
            string copy = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + Environment.ProcessId);
            Directory.CreateDirectory(copy);
            foreach (var f in Directory.GetFiles(bin, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(bin, f);
                if (rel.StartsWith("Cache", StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(copy, rel))!);
                File.Copy(f, Path.Combine(copy, rel), true);
            }
            // Old copies go, but never one a running service (or its workers) uses: deleting part of it would leave its
            // workers without their files. A copy is in use while its exe can't be opened exclusively.
            foreach (var old in Directory.GetDirectories(root).Where(d => d != copy))
            {
                try
                {
                    if (DateTime.Now - Directory.GetLastWriteTime(old) < TimeSpan.FromMinutes(10)) continue; // another starter's, just made
                    string oldExe = Path.Combine(old, exeName);
                    if (!File.Exists(oldExe)) continue; // not a copy of this program: left alone
                    using (new FileStream(oldExe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    Directory.Delete(old, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            StartService(Path.Combine(copy, exeName));
        }

        /// <summary>
        /// Starts a program with no window and none of this process's handles. Process.Start without the shell hands its
        /// handles on: the service would then hold the pipes of whoever started this command (the MCP adapter reads this
        /// command's output to its end), so that caller would wait for as long as the service runs.
        /// </summary>
        static void StartDetached(string exe, string arguments)
        {
            var si = new STARTUPINFOW { cb = System.Runtime.InteropServices.Marshal.SizeOf<STARTUPINFOW>() };
            var commandLine = new System.Text.StringBuilder($"\"{exe}\" {arguments}");
            const uint CREATE_NO_WINDOW = 0x08000000;
            if (!CreateProcessW(exe, commandLine, IntPtr.Zero, IntPtr.Zero, false, CREATE_NO_WINDOW, IntPtr.Zero, null, ref si, out var pi))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(), $"The service couldn't be started from {exe}");
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct STARTUPINFOW
        {
            public int cb;
            public string? lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool CreateProcessW(string? applicationName, System.Text.StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            bool inheritHandles, uint creationFlags, IntPtr environment, string? currentDirectory, ref STARTUPINFOW startupInfo, out PROCESS_INFORMATION processInformation);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr handle);

        /// <summary>Starts the service from this program file and waits for it to answer.</summary>
        static void StartService(string exe)
        {
            // A hidden window of its own, so it never holds the caller's console open. The service itself runs .NET's
            // workstation garbage collector (J59): the program starts on server for a command run without the service
            // (BethAgent.Pack.csproj), and the service only hands out work. A shell start takes this process's environment.
            string? gcWas = Environment.GetEnvironmentVariable("DOTNET_gcServer"), datasWas = Environment.GetEnvironmentVariable("DOTNET_GCDynamicAdaptationMode");
            Environment.SetEnvironmentVariable("DOTNET_gcServer", "0");
            Environment.SetEnvironmentVariable("DOTNET_GCDynamicAdaptationMode", null);
            // The service may run from a copy of the engine's folder: it is told where the game packs are
            string? packsWas = Environment.GetEnvironmentVariable(Packs.EnvName);
            if (Packs.All().Count > 0) Environment.SetEnvironmentVariable(Packs.EnvName, Packs.Folder);
            try
            {
                // A download: Windows marks downloaded files, and a start through the shell then stops on its "Open File -
                // Security Warning" window, here for a hidden service at the moment an agent's first call waits for it.
                // The program is already running, so it starts its second copy as a child process of its own.
                if (Home.IsDownload) StartDetached(exe, $"service run \"{Home.EngineDir}\"");
                else Process.Start(new ProcessStartInfo(exe, $"service run \"{Home.EngineDir}\"") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
            }
            finally
            {
                Environment.SetEnvironmentVariable("DOTNET_gcServer", gcWas);
                Environment.SetEnvironmentVariable(Packs.EnvName, packsWas);
                Environment.SetEnvironmentVariable("DOTNET_GCDynamicAdaptationMode", datasWas);
            }
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 30)
            {
                if (Wire.RunningService(Home.EngineDir) is { } started)
                {
                    try
                    {
                        // The service itself says which scratch folder is meant and what became of the files in it (GAPS S279)
                        var ping = Wire.CallAsync(Home.EngineDir, new Request { Op = "ping" }, 2000, CancellationToken.None).GetAwaiter().GetResult();
                        Console.WriteLine($"Service started (process {started.Id}). Every BethAgent command now goes to it until 'Service stop'. Plugins are read live. Working files are in the scratch folder: {ping.State ?? Home.ScratchFolder(Home.EngineDir)}.");
                        return;
                    }
                    catch (Exception e) when (e is IOException or TimeoutException) { }
                }
                Thread.Sleep(200);
            }
            Console.WriteLine("Error: the service didn't start within 30 s. Its log is in Service\\logs.");
            Environment.ExitCode = 1;
        }

        static Reply Call(Request req)
        {
            req.Cwd ??= Home.CallerCwd;
            req.Agent ??= Environment.GetEnvironmentVariable("BETHAGENT_AGENT") ?? "cli";
            if (req.Op is "run" or "config") req.Env ??= Wire.CallerEnv();
            try { return Wire.CallAsync(Home.EngineDir, req, 30000, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
            {
                return new Reply { Done = true, Code = 2, Error = $"Error: the service couldn't be reached ({e.Message}). 'BethAgent Service status' tells whether it runs; 'Service stop' then 'Service start' restarts it." };
            }
        }

        /// <summary>Runs a command in the service and prints its answer here.</summary>
        public static int Client(string[] args, string? game = null)
        {
            var list = args.ToList();
            bool json = list.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase));
            // job <number> --cancel goes to the service itself, not through a worker: all of them may be busy, with what is to
            // be canceled among it (GAPS S279)
            if (!json && list[0].Equals("job", StringComparison.OrdinalIgnoreCase) && list.Any(a => a.Equals("--cancel", StringComparison.OrdinalIgnoreCase))
                && list.FirstOrDefault(a => System.Text.RegularExpressions.Regex.IsMatch(a, @"^j[0-9a-f]+-\d+$")) is { } number)
            {
                var c = Call(new Request { Op = "cancel", Job = number });
                Console.WriteLine(c.Error == null ? c.Out.TrimEnd()
                    : c.Error.StartsWith("No job", StringComparison.Ordinal) ? $"Error: there is no job {number}. Fix: 'Service status' lists the commands that run and wait, with their job numbers." : c.Error);
                return c.Error == null ? 0 : 2;
            }
            // --stdin: the service can't read this console, so the text goes in a file
            int si = list.FindIndex(a => a.Equals("--stdin", StringComparison.OrdinalIgnoreCase));
            string? tmp = null;
            if (si >= 0)
            {
                string dir = Path.Combine(Home.EngineDir, "Service", "tmp");
                Directory.CreateDirectory(dir);
                tmp = Path.Combine(dir, $"stdin_{Environment.ProcessId}_{DateTime.Now.Ticks}.sql");
                File.WriteAllText(tmp, Console.In.ReadToEnd());
                list[si] = "--file";
                list.Insert(si + 1, tmp);
            }
            // Ctrl+C here stops the command in the service too (by the call's key: the job number isn't known yet)
            string key = Wire.NewKey();
            ConsoleCancelEventHandler onBreak = (_, _) =>
            {
                try { Wire.CallAsync(Home.EngineDir, new Request { Op = "cancel", Key = key }, 2000, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
            };
            Console.CancelKeyPress += onBreak;
            try
            {
                var r = Call(new Request { Op = "run", Args = list.ToArray(), WaitMs = -1, Key = key, Game = game });
                // Commands only read: one cut off by a service restart is sent again once, when the service is back
                if (r.Err.Contains("the service stopped before this command finished") || (r.Error != null && r.Error.Contains("couldn't be reached")))
                {
                    for (int i = 0; i < 60 && Wire.RunningService(Home.EngineDir) == null; i++) Thread.Sleep(500);
                    if (Wire.RunningService(Home.EngineDir) != null) r = Call(new Request { Op = "run", Args = list.ToArray(), WaitMs = -1, Key = key, Game = game });
                }
                try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
                if (r.Error != null)
                {
                    // Asked for as JSON, it is one JSON object too (GAPS S279)
                    if (json) Console.Out.Write(Wire.RenderJson(Wire.Failed(r.Error))); else Console.Error.WriteLine(r.Error);
                    return r.Code == 0 ? 2 : r.Code;
                }
                Console.Out.Write(r.Out);
                Console.Error.Write(r.Err);
                return r.Code;
            }
            finally
            {
                Console.CancelKeyPress -= onBreak;
                if (tmp != null) try { File.Delete(tmp); } catch (IOException) { }
            }
        }
    }
}
