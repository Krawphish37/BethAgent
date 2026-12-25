using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace BethAgent
{
    /// <summary>
    /// One program for every game: BethAgent.exe runs a game's reading code inside itself. The libraries every game
    /// shares (Mutagen's core and game libraries, SQLite and the rest) are once beside BethAgent.exe; a game's folder
    /// (packs\&lt;game&gt;) holds only what is built for that game: BethAgent.Pack.dll and the record code beside it, the
    /// schema and the stored queries. "BethAgent.exe --pack &lt;folder&gt; &lt;command&gt;" loads that folder's code and hands it
    /// the command, as the game's own program (BethAgent.Pack.exe of a separate pack) is handed it.
    /// </summary>
    static class PackLoader
    {
        /// <summary>Loads a game's code from its folder first, then a shared library from beside BethAgent.exe. The
        /// engine's own libraries (BethAgent.Host) stay the ones this program already runs, so both sides share them.</summary>
        sealed class PackContext : AssemblyLoadContext
        {
            readonly string _pack, _shared;
            // What this program itself runs on (.NET's libraries and the engine's own): never loaded a second time. With
            // .NET inside BethAgent's folder its files lie beside the shared libraries, so the folder alone can't tell.
            readonly System.Collections.Generic.HashSet<string> _own = new(StringComparer.OrdinalIgnoreCase);
            public PackContext(string pack, string shared) : base("pack")
            {
                _pack = pack; _shared = shared;
                foreach (var file in ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                    _own.Add(Path.GetFileNameWithoutExtension(file));
            }

            // Mutagen's libraries for the games. At its start Mutagen asks for each of them by name and registers every record
            // type of those it gets. All lie in the shared folder, so a command for one game registered five games' types,
            // which was more than half of the time a short command took (GAPS S311): a pack gets the one it is built on.
            static readonly System.Collections.Generic.HashSet<string> GameLibraries = new(StringComparer.OrdinalIgnoreCase)
            {
                "Mutagen.Bethesda.Oblivion", "Mutagen.Bethesda.Fallout3", "Mutagen.Bethesda.FalloutNV", "Mutagen.Bethesda.Skyrim",
                "Mutagen.Bethesda.Fallout4", "Mutagen.Bethesda.Starfield",
            };
            Assembly? _entry;
            bool Wanted(string library) => _entry == null || Array.Exists(_entry.GetReferencedAssemblies(), r => library.Equals(r.Name, StringComparison.OrdinalIgnoreCase));
            /// <summary>The pack's program, whose references say which game's library it is built on.</summary>
            public Assembly Program(string dll) => _entry = LoadFromAssemblyPath(dll);

            protected override Assembly? Load(AssemblyName name)
            {
                if (name.Name is null or "BethAgent" or "BethAgent.Host") return null;
                if (GameLibraries.Contains(name.Name) && !Wanted(name.Name)) return null;
                string own = Path.Combine(_pack, name.Name + ".dll");
                if (File.Exists(own)) return LoadFromAssemblyPath(own);
                if (_own.Contains(name.Name)) return null; // .NET's own, or a library the engine already runs: shared
                string shared = Path.Combine(_shared, name.Name + ".dll");
                return File.Exists(shared) ? LoadFromAssemblyPath(shared) : null;
            }

            protected override IntPtr LoadUnmanagedDll(string name)
            {
                string rid = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
                string file = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
                foreach (var dir in new[] { Path.Combine(_shared, "runtimes", rid, "native"), _shared, _pack })
                {
                    string path = Path.Combine(dir, file);
                    if (File.Exists(path)) return LoadUnmanagedDllFromPath(path);
                }
                return IntPtr.Zero;
            }
        }

        public static int Run(string folder, string[] args)
        {
            folder = Path.GetFullPath(folder);
            string dll = Path.Combine(folder, "BethAgent.Pack.dll");
            if (!File.Exists(dll))
            {
                Console.WriteLine($"Error: {folder} holds no game pack (BethAgent.Pack.dll isn't there). Fix: put BethAgent's folder back as it was unpacked.");
                return 2;
            }
            // The game's code starts its own helpers (a command on another garbage collector, a service worker) through this program
            PackStart.Folder = folder;
            PackStart.Prefix = new[] { "--pack", folder };
            var context = new PackContext(folder, AppContext.BaseDirectory);
            var entry = context.Program(dll).EntryPoint;
            if (entry == null) { Console.WriteLine($"Error: {dll} has no start. Fix: put BethAgent's folder back as it was unpacked."); return 2; }
            try
            {
                object? result = entry.Invoke(null, entry.GetParameters().Length == 0 ? null : new object[] { args });
                return result is int code ? code : Environment.ExitCode;
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
        }
    }
}
