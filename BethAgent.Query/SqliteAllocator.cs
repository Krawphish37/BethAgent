// SQLite's big allocations, checked before they are made (GAPS S111). The statement's watch (Session.Memory.cs) looks at
// the process's memory between SQLite's steps, so one allocation that leaps (a group_concat string of hundreds of MB,
// which SQLite grows by doubling) could pass the command's allowance before the watch saw it. SQLite takes an allocator
// from its host (SQLITE_CONFIG_MALLOC): this one is SQLite's own, with a look before each allocation of 16 MB or more
// that the running statement's thread asks for. One that would take the process past the statement's line is refused; the
// statement then ends with SQLITE_NOMEM, which gives the error that says what to do. Smaller allocations go straight to
// SQLite's own allocator. SQLite's own limit (sqlite3_hard_heap_limit64) needs its memory statistics, which put every
// allocation of every thread behind one lock (notes\M6.md, item 14); this needs no lock.
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BethAgent.Query;

static unsafe class SqliteAllocator
{
    /// <summary>The smallest allocation looked at. The watch sees what smaller ones add up to.</summary>
    const int Big = 16 << 20;
    const int ConfigMalloc = 4, ConfigGetMalloc = 5;

    /// <summary>sqlite3_mem_methods.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct MemMethods
    {
        public delegate* unmanaged[Cdecl]<int, nint> Malloc;
        public nint Free;
        public delegate* unmanaged[Cdecl]<nint, int, nint> Realloc;
        public delegate* unmanaged[Cdecl]<nint, int> Size;
        public nint Roundup, Init, Shutdown, AppData;
    }

    static MemMethods _own;

    /// <summary>The line the statement running on this thread may not pass (MB; 0: none).</summary>
    [ThreadStatic] static long _lineMB;
    /// <summary>What the refused allocation would have taken the process to (MB; 0: none was refused).</summary>
    [ThreadStatic] static long _refusedAtMB;
    /// <summary>.NET's garbage was collected once for this statement.</summary>
    [ThreadStatic] static bool _collected;

    /// <summary>Whether SQLite took this allocator.</summary>
    public static bool InUse { get; private set; }

    /// <summary>Starts looking at the allocations of the statement about to run on this thread.</summary>
    public static void Watch(long lineMB) { _lineMB = lineMB; _refusedAtMB = 0; _collected = false; }

    /// <summary>Ends it; gives what a refused allocation would have taken the process to (MB), or 0.</summary>
    public static long Done() { long r = _refusedAtMB; _lineMB = 0; _refusedAtMB = 0; return r; }

    /// <summary>Gives SQLite this allocator. Only before SQLite's first use in the process: false means it was too late
    /// (or the library wasn't found), and SQLite keeps its own.</summary>
    public static bool Install()
    {
        if (InUse) return true;
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) return false; // (sqlite3_config takes its arguments as a C "..." does)
        nint library = GetModuleHandleW("e_sqlite3.dll");
        if (library == 0 || !NativeLibrary.TryGetExport(library, "sqlite3_config", out nint at)) return false;
        var config = (delegate* unmanaged[Cdecl]<int, MemMethods*, int>)at;
        MemMethods own;
        if (config(ConfigGetMalloc, &own) != 0 || own.Malloc == null || own.Realloc == null || own.Size == null) return false;
        _own = own;
        var checkedOnes = own;
        checkedOnes.Malloc = &Malloc;
        checkedOnes.Realloc = &Realloc;
        return InUse = config(ConfigMalloc, &checkedOnes) == 0;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static nint Malloc(int size) => size >= Big && Refused(size) ? 0 : _own.Malloc(size);

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static nint Realloc(nint old, int size) =>
        // (one that shrinks is never refused; one that grows may hold the old and the new at once)
        size >= Big && size > _own.Size(old) && Refused(size) ? 0 : _own.Realloc(old, size);

    /// <summary>Whether an allocation of this size would pass the statement's line. No exception may leave here.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static bool Refused(int size)
    {
        try
        {
            if (_lineMB <= 0) return false;
            long after = MemoryNow.PrivateMB() + (size >> 20);
            if (after > _lineMB && !_collected)
            {
                // Garbage .NET hasn't collected isn't the statement's (as in the watch's own look)
                _collected = true;
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                after = MemoryNow.PrivateMB() + (size >> 20);
            }
            if (after <= _lineMB) return false;
            _refusedAtMB = after;
            return true;
        }
        catch { return false; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint GetModuleHandleW(string name);
}
