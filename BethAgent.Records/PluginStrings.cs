// The strings files of one localized plugin, asked the way every reading of it asks (GAPS S279).
//  - Mutagen's own lookup (StringsFolderLookupOverlay) stands behind it: which file a text comes from is its rule alone.
//  - A strings file or an archive that can't be read ends the texts it holds, not the question: the lookup says "no
//    text", keeps why (Fault, naming the file), and the answer says it. With an archive no archive can be listed from,
//    the loose files of the Strings folder are still read.
//  - A text ID that no strings file of the language holds counts, on the thread that reads (MissedHere): the reader of a
//    record asks the count before and after it, and so knows that this record has a text that reads as empty.
using System.Diagnostics.CodeAnalysis;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives.Exceptions;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Strings;

namespace BethAgent.Records;

/// <summary>The texts of one localized plugin, by table, language and ID; a broken file ends its own texts only.</summary>
public sealed class PluginStrings : IStringsFolderLookup
{
    readonly ModKey _plugin;
    readonly Language _language;
    readonly StringsReadParameters _read;
    readonly GameRelease _release;
    readonly string _folder;
    readonly System.IO.Abstractions.IFileSystem? _files;
    // A file another program holds is free again in a moment, and nothing of it has changed: it is asked again after this long
    const long AgainMs = 2000;
    long _heldAt;
    volatile IStringsFolderLookup _lookup;
    volatile bool _looseOnly;
    readonly object _lock = new();

    public PluginStrings(string pluginPath, string pluginName, StringsReadParameters read)
    {
        _plugin = ModKey.FromFileName(pluginName); _read = read; _language = read.TargetLanguage ?? Language.English;
        _folder = Path.GetDirectoryName(pluginPath)!; _release = StringFiles.ReleaseOf(read.BsaFolderOverride?.Path ?? _folder);
        _files = StringFiles.FileSystemOf(read.BsaFolderOverride?.Path);
        _lookup = StringsFolderLookupOverlay.TypicalFactory(_release, _plugin, _folder, read, _files);
    }

    /// <summary>The first file that couldn't be read, and why; null when none was met.</summary>
    public string? Fault { get; private set; }
    /// <summary>The fault is a file that another program holds: what was read under it isn't kept (GAPS S282).</summary>
    public bool Held { get; private set; }

    static bool IsHeld(Exception e)
    {
        for (var x = (Exception?)e; x != null; x = x.InnerException) if (x is UnauthorizedAccessException || x is IOException && (x.HResult & 0xFFFF) is 32 or 33) return true;
        return false;
    }

    [ThreadStatic] static int _missed;
    /// <summary>How many texts this thread asked for by an ID that gave no text, since it started.</summary>
    public static int MissedHere => _missed;
    /// <summary>One text asked by its ID gave none.</summary>
    public static void Miss() => _missed++;

    /// <summary>What a strings file, or an archive that should hold one, throws when it can't be read. (Mutagen's own
    /// errors of a file cut short are of many kinds: a wrong index, a key held twice, an offset past the end.)</summary>
    public static bool IsFault(Exception e) => e is not (OutOfMemoryException or OperationCanceledException);

    /// <summary>An error of a strings file in words: the file it names, then what is wrong with it.</summary>
    public static string Why(Exception e)
    {
        string? file = null, last = null;
        for (var x = (Exception?)e; x != null; x = x.InnerException)
        {
            if (x is ArchiveException a) file ??= a.ArchiveFilePath?.Path is { } p ? Path.GetFileName(p) : null;
            if (x is not (ArchiveException or System.Reflection.TargetInvocationException)) last = x.Message;
        }
        last ??= e.Message;
        return file == null || last.Contains(file, StringComparison.OrdinalIgnoreCase) ? last : $"{file}: {last}";
    }

    T Ask<T>(Func<IStringsFolderLookup, T> ask, T none, Func<string>? file = null)
    {
        if (Held && Environment.TickCount64 - Interlocked.Read(ref _heldAt) > AgainMs)
            lock (_lock)
                if (Held)
                {
                    _lookup = StringsFolderLookupOverlay.TypicalFactory(_release, _plugin, _folder, _read, _files);
                    _looseOnly = false; Fault = null; Held = false;
                }
        var lookup = _lookup;
        try { return ask(lookup); }
        catch (Exception e) when (IsFault(e))
        {
            string why = Why(e);
            if (file?.Invoke() is { } name && !why.Contains(name, StringComparison.OrdinalIgnoreCase)) why = $"{name}: {why}";
            if (IsHeld(e)) { Interlocked.Exchange(ref _heldAt, Environment.TickCount64); Held = true; }
            Fault ??= why;
        }
        // An archive that can't be listed takes every table with it. The loose files are asked without archives then: the
        // Strings folder, which holds none, stands in for the folder they are looked for in
        lock (_lock)
        {
            if (!_looseOnly && ListsFail(_lookup))
            {
                _lookup = StringsFolderLookupOverlay.TypicalFactory(_release, _plugin, _folder, new StringsReadParameters
                {
                    TargetLanguage = _read.TargetLanguage, NonTranslatedEncodingOverride = _read.NonTranslatedEncodingOverride, NonLocalizedEncodingOverride = _read.NonLocalizedEncodingOverride,
                    EncodingProvider = _read.EncodingProvider, StringsFolderOverride = _read.StringsFolderOverride, BsaFolderOverride = _read.StringsFolderOverride,
                }, _files);
                _looseOnly = true;
            }
            if (ReferenceEquals(_lookup, lookup)) return none;
        }
        try { return ask(_lookup); }
        catch (Exception e) when (IsFault(e)) { return none; }
    }

    static bool ListsFail(IStringsFolderLookup lookup)
    {
        try { lookup.AvailableLanguages(StringsSource.Normal); return false; }
        catch (Exception e) when (IsFault(e)) { return true; }
    }

    static readonly IReadOnlyCollection<Language> None = Array.Empty<Language>();

    public IReadOnlyCollection<Language> AvailableLanguages(StringsSource source) => Ask(l => l.AvailableLanguages(source), None);

    public bool TryLookup(StringsSource source, Language language, uint key, [MaybeNullWhen(false)] out string str)
    {
        str = Ask(l => l.TryLookup(source, language, key, out var s) ? s : null, null,
            () => StringsUtility.GetFileName(Mutagen.Bethesda.Plugins.Meta.GameConstants.Get(GameInfo.Release).StringsLanguageFormat ?? StringsLanguageFormat.FullName, _plugin, language, source));
        return str != null;
    }

    public TranslatedString CreateString(StringsSource source, uint key, Language targetLanguage)
    {
        var text = TranslatedString.FromStringsKey(key, source, targetLanguage, this, _plugin);
        if (key != 0 && !text.Any(t => t.Value != null)) Miss();
        return text;
    }

    /// <summary>Why a text of this plugin has no text, in words: a file that can't be read, no strings files at all in
    /// the language, or an ID they don't hold.</summary>
    /// <param name="asked">The language asked for; null: the one Mutagen reads in.</param>
    public string WhyNone(Language? asked = null)
    {
        var language = asked ?? _language;
        if (Fault is { } f) return $"{f} (that file can't be read)";
        bool any = new[] { StringsSource.Normal, StringsSource.DL, StringsSource.IL }.Any(s => AvailableLanguages(s).Contains(language));
        var others = new[] { StringsSource.Normal, StringsSource.DL, StringsSource.IL }.SelectMany(AvailableLanguages).Distinct().OrderBy(l => l.ToString(), StringComparer.Ordinal).ToList();
        return any ? $"its {language} strings files don't hold the ID"
            : others.Count > 0 ? $"there are no {language} strings files for it, only {string.Join(", ", others)}" : $"there are no {language} strings files for it (looked in the Strings folder and in its archives)";
    }
}
