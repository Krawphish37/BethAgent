// Reads one plugin with the game's Mutagen and writes it back, as a patcher would. bethcopycheck compares the copy.
//   bethroundtrip <overlay|mutable>[-plain][-defaults] <plugin> <data folder> <out file>
//   bethroundtrip strings-all <data folder> <out folder>
// overlay: the read-only view. mutable: the whole plugin read into changeable records (what a patcher's copies are).
// -plain: every record is written from its fields, not with the bytes it was read with (builds with that switch only).
// -defaults: Mutagen's own write steps stay on (record count, next object number, master list worked out from use).
// -edit (mutable only): three records get a letter added to their editor ID before the write, and are named on "EDITED"
// lines. build\edit-check.py then shows that only those records differ from the file.
// BETH_STRINGS: a folder of loose strings files to read texts from. BETH_TRACE=1: the whole error of a failure.
using System.Diagnostics;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Records;
#if GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#elif GAME_SKYRIM
using Mutagen.Bethesda.Skyrim;
#elif GAME_FALLOUT3
using Mutagen.Bethesda.Fallout3;
#elif GAME_OBLIVION
using Mutagen.Bethesda.Oblivion;
#else
using Mutagen.Bethesda.Starfield;
#endif

if (args.Length == 3 && args[0] == "strings-all")
{
    // bethroundtrip strings-all <data folder> <out folder>: every English strings file of the game, from its archives and its
    // loose Strings folder, written out as loose files (the checker reads them to compare texts by number)
    string dataFolder = args[1], outFolder = args[2];
    Directory.CreateDirectory(outFolder);
    var pattern = new System.Text.RegularExpressions.Regex(@"_(en|english)\.(strings|dlstrings|ilstrings)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    int n = 0;
#if GAME_FALLOUT4
    var archiveRelease = GameRelease.Fallout4; string ext = "*.ba2";
#elif GAME_SKYRIM
    var archiveRelease = GameRelease.SkyrimSE; string ext = "*.bsa";
#elif GAME_FALLOUT3 || GAME_OBLIVION
    // These games have no strings files: the plugins hold their texts
    var archiveRelease = GameRelease.Fallout3; string ext = "*.none";
#else
    var archiveRelease = GameRelease.Starfield; string ext = "*.ba2";
#endif
    foreach (var archive in Directory.EnumerateFiles(dataFolder, ext).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
    {
        try
        {
            var reader = Mutagen.Bethesda.Archives.Archive.CreateReader(archiveRelease, archive);
            foreach (var f in reader.Files)
            {
                string path = f.Path.ToString();
                if (!pattern.IsMatch(path)) continue;
                File.WriteAllBytes(Path.Combine(outFolder, Path.GetFileName(path)), f.GetBytes());
                n++;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"archive not read: {Path.GetFileName(archive)}: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
    }
    string loose = Path.Combine(dataFolder, "Strings");
    if (Directory.Exists(loose))
        foreach (var f in Directory.EnumerateFiles(loose).Where(x => pattern.IsMatch(x))) { File.Copy(f, Path.Combine(outFolder, Path.GetFileName(f)), true); n++; }
    Console.WriteLine($"OK {n} strings files written to {outFolder}");
    return 0;
}
// BETH_STRINGS: a folder of loose strings files to read texts from (the games keep theirs inside archives)
string? strings = Environment.GetEnvironmentVariable("BETH_STRINGS") is { Length: > 0 } rs ? rs : null;
if (args.Length < 4) { Console.Error.WriteLine("usage: bethroundtrip <overlay|mutable>[-plain] <plugin> <data folder> <out file>"); return 64; }
string mode = args[0], plugin = args[1], data = args[2], outPath = args[3];
// -defaults: Mutagen's own write steps stay on (record count, next object number, master list worked out from use)
bool mutable = mode.StartsWith("mutable"), plain = mode.Contains("-plain"), defaults = mode.Contains("-defaults");
var clock = Stopwatch.StartNew();
try
{
    if (plain)
    {
        var rule = Type.GetType("Mutagen.Bethesda.Plugins.Binary.Translations.UnchangedRecordBytes, Mutagen.Bethesda.Core")?.GetProperty("Enabled");
        if (rule == null) { Console.Error.WriteLine("this Mutagen has no UnchangedRecordBytes switch: it always writes from the fields"); }
        else rule.SetValue(null, false);
    }
    // -nogroups: the file's own arrangement of groups is not put back either, so group headers, empty groups and
    // the order of groups all come from what the mod object holds
    if (mode.Contains("-nogroups"))
    {
        var groups = Type.GetType("Mutagen.Bethesda.Plugins.Binary.Translations.UnchangedRecordBytes, Mutagen.Bethesda.Core")?.GetProperty("KeepGroupLayout");
        if (groups == null) { Console.Error.WriteLine("this Mutagen has no KeepGroupLayout switch"); }
        else groups.SetValue(null, false);
    }
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    if (File.Exists(outPath)) File.Delete(outPath);
#if GAME_FALLOUT4
    IFallout4ModGetter mod = mutable
        ? (strings == null ? Fallout4Mod.Create(Fallout4Release.Fallout4).FromPath(plugin).Mutable().Construct()
            : Fallout4Mod.Create(Fallout4Release.Fallout4).FromPath(plugin).WithStringsFolder(strings).Mutable().Construct())
        : (strings == null ? Fallout4Mod.Create(Fallout4Release.Fallout4).FromPath(plugin).Construct()
            : Fallout4Mod.Create(Fallout4Release.Fallout4).FromPath(plugin).WithStringsFolder(strings).Construct());
#elif GAME_SKYRIM
    ISkyrimModGetter mod = mutable
        ? (strings == null ? SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(plugin).Mutable().Construct()
            : SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(plugin).WithStringsFolder(strings).Mutable().Construct())
        : (strings == null ? SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(plugin).Construct()
            : SkyrimMod.Create(SkyrimRelease.SkyrimSE).FromPath(plugin).WithStringsFolder(strings).Construct());
#elif GAME_FALLOUT3
#if GAME_FALLOUTNV
    const Fallout3Release release = Fallout3Release.FalloutNV;
#else
    const Fallout3Release release = Fallout3Release.Fallout3;
#endif
    _ = strings;
    IFallout3ModGetter mod = mutable ? Fallout3Mod.Create(release).FromPath(plugin).Mutable().Construct() : Fallout3Mod.Create(release).FromPath(plugin).Construct();
#elif GAME_OBLIVION
    _ = strings;
    IOblivionModGetter mod = mutable ? OblivionMod.Create(OblivionRelease.Oblivion).FromPath(plugin).Mutable().Construct() : OblivionMod.Create(OblivionRelease.Oblivion).FromPath(plugin).Construct();
#endif
#if !GAME_STARFIELD
    using var closer = mod as IDisposable;
    if (mutable && mode.Contains("-edit")) Edit((IMod)mod);
    if (defaults) mod.BeginWrite.ToPath(outPath).WithLoadOrderFromHeaderMasters().WithDataFolder(data).WriteAsync().GetAwaiter().GetResult();
    else mod.BeginWrite.ToPath(outPath).WithLoadOrderFromHeaderMasters().WithDataFolder(data)
        .WithExtraIncludedMasters(mod.ModHeader.MasterReferences.Select(m => m.Master))
        .WithRecordCount(RecordCountOption.NoCheck)
        .WithOverriddenFormsOption(OverriddenFormsOption.NoCheck).WithTransientTypesOption(TransientTypesOption.NoCheck)
        .NoNextFormIDProcessing()
#if GAME_FALLOUT3 || GAME_OBLIVION
        // These games' main plugins hold records under 0x800 and have no master: Mutagen's own check refuses such a plugin
        .NoFormIDCompactnessCheck()
#endif
        .WriteAsync().GetAwaiter().GetResult();
#else
    IStarfieldModGetter mod = mutable
        ? (strings == null ? StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(plugin).WithLoadOrderFromHeaderMasters().WithDataFolder(data).Mutable().Construct()
            : StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(plugin).WithLoadOrderFromHeaderMasters().WithDataFolder(data).WithStringsFolder(strings).Mutable().Construct())
        : (strings == null ? StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(plugin).WithLoadOrderFromHeaderMasters().WithDataFolder(data).Construct()
            : StarfieldMod.Create(StarfieldRelease.Starfield).FromPath(plugin).WithLoadOrderFromHeaderMasters().WithDataFolder(data).WithStringsFolder(strings).Construct());
    using var closer = mod as IDisposable;
    if (mutable && mode.Contains("-edit")) Edit((IMod)mod);
    if (defaults) mod.BeginWrite.ToPath(outPath).WithLoadOrderFromHeaderMasters().WithDataFolder(data).WriteAsync().GetAwaiter().GetResult();
    else mod.BeginWrite.ToPath(outPath).WithLoadOrderFromHeaderMasters().WithDataFolder(data)
        .WithRecordCount(RecordCountOption.NoCheck)
        .WithOverriddenFormsOption(OverriddenFormsOption.NoCheck).WithTransientTypesOption(TransientTypesOption.NoCheck)
        .NoNextFormIDProcessing()
        .WriteAsync().GetAwaiter().GetResult();
#endif
    Console.WriteLine($"OK {Path.GetFileName(plugin)} {mode} {new FileInfo(plugin).Length} -> {new FileInfo(outPath).Length} bytes, {clock.Elapsed.TotalSeconds:F1} s, peak {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MB");
    return 0;
}
catch (Exception e) when (e is not OutOfMemoryException)
{
    var cause = e; var chain = new List<string>();
    while (cause != null) { chain.Add($"{cause.GetType().Name}: {cause.Message.Split('\n')[0].Trim()}"); cause = cause.InnerException; }
    Console.WriteLine($"FAILED {Path.GetFileName(plugin)} {mode}: {string.Join(" <- ", chain)}");
    if (Environment.GetEnvironmentVariable("BETH_TRACE") == "1") Console.WriteLine(e.ToString());
    return 2;
}

// -edit: three records (the first, the middle and the last with an editor ID) get a letter added to it
static void Edit(IMod mod)
{
    var named = mod.EnumerateMajorRecords().Where(r => r.EditorID is { Length: > 0 } && !r.IsDeleted).ToList();
    foreach (var at in new[] { 0, named.Count / 2, named.Count - 1 }.Distinct())
    {
        if (at < 0 || at >= named.Count) continue;
        named[at].EditorID += "X";
        Console.WriteLine($"EDITED {named[at].Registration.ClassType.Name} {named[at].FormKey.ID:X8}");
    }
}
