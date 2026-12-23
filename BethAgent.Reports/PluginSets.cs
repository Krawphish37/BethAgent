// A set of plugins a report reads across, named as a caller names it (GAPS S40): one plugin, a list, @official (the
// game's own plugins and Bethesda's Creations), @loaded (every plugin the load order enables), @winners (the same
// plugins, each record only in the version the game uses), @all (every plugin in Data), or a name with * in it.
// The words are resolved by the one resolver every verb uses (BethAgent.Index.PluginSets, GAPS S117).
using BethAgent.Index;

namespace BethAgent.Reports;

public sealed class PluginSet
{
    /// <summary>The plugins, in load order (enabled ones first, then the rest by their place or name).</summary>
    public required List<IndexedPlugin> Plugins { get; init; }
    /// <summary>Only the version of each record the game uses counts (@winners).</summary>
    public bool WinnersOnly { get; init; }
    /// <summary>How the caller named the set, as the answer repeats it: "@official (33 plugins)".</summary>
    public required string Shown { get; init; }
    /// <summary>The index the plugins are in: the session's (Data), or, for a file outside Data (GAPS S239), an index of
    /// its own over the file and its masters from Data. Look records up here, never in the session's index.</summary>
    public required HeaderIndex Index { get; init; }
    /// <summary>The set is one file outside Data.</summary>
    public bool OutsideData { get; init; }
    /// <summary>The record layer over <see cref="Index"/>.</summary>
    public required BethAgent.Records.RecordEngine Engine { get; init; }

    /// <summary>The plugins in Data this set leaves out that hold records of the types asked (null: any type), and how many
    /// records those are, from the header index: no record is read (B25: an answer over @official that finds nothing was
    /// read as "no plugin holds it", where 2,169 records of mods did).</summary>
    public (int Plugins, long Records) LeftOut(IReadOnlyCollection<string>? signatures = null)
    {
        // (a file outside Data is read alone, on purpose: its index holds only its own masters)
        if (OutsideData || Index.Plugins.Count == Plugins.Count) return (0, 0);
        var mine = Plugins.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int plugins = 0; long records = 0;
        foreach (var p in Index.Plugins)
        {
            if (mine.Contains(p.Name)) continue;
            long n = Index.Stats(p.Name).Where(s => signatures == null || signatures.Contains(s.Signature)).Sum(s => (long)s.Count);
            if (n > 0) { plugins++; records += n; }
        }
        return (plugins, records);
    }

    /// <summary>Says what the set didn't look at, and how to: the other plugins in Data that hold such records, and with
    /// @winners the copies another plugin overrides. Nothing when it looked at everything, or at one file outside Data.</summary>
    public void SayLeftOut(List<string> notes, params string?[] signatures)
    {
        var asked = signatures.Where(s => s != null).Select(s => s!).Distinct().ToList();
        if (LeftOut(asked.Count == 0 ? null : asked) is { Plugins: > 0 } left)
        {
            string of = asked.Count == 0 ? "" : asked.Count <= 3 ? string.Join(", ", asked) + " " : "such ";
            notes.Add($"Not looked at: {ReportAnswer.N(left.Records)} {of}records in {left.Plugins:N0} other plugin{(left.Plugins == 1 ? "" : "s")} in Data. What isn't found here may be there: --in @all looks at every plugin.");
        }
        if (WinnersOnly) notes.Add("Copies of a record that another plugin overrides were not looked at either: --in @all counts every plugin's copy.");
    }

    /// <summary>What an answer that found nothing adds after the set's name: that other plugins weren't looked at.</summary>
    public string ButNot(string? signature = null) => LeftOut(signature == null ? null : new[] { signature }) is { Plugins: > 0 } left ? $" ({left.Plugins:N0} other plugin{(left.Plugins == 1 ? "" : "s")} in Data not looked at: --in @all)" : WinnersOnly ? " (overridden copies not looked at: --in @all)" : "";

    /// <inheritdoc cref="PluginSets.IsOfficial"/>
    public static bool IsOfficial(string name) => PluginSets.IsOfficial(name);

    /// <inheritdoc cref="PluginSets.Words"/>
    public const string Words = PluginSets.Words;

    /// <summary>
    /// The set a text names: items parted by commas; each a word (<see cref="Words"/>), a plugin's name, or a name with
    /// * (sfta*.esm). Null or empty gives <paramref name="fallback"/>.
    /// </summary>
    public static PluginSet Parse(ReportSession session, string? text, string fallback = "@winners")
    {
        // A plugin file outside Data, by its path (GAPS S239): read alone, with its masters from Data, as record --plugin does
        if (text != null && text.Trim().Trim('"') is var t && (t.IndexOfAny(new[] { '\\', '/' }) >= 0 || Path.IsPathRooted(t)))
        {
            if (t.Contains(',')) throw new ReportException($"a plugin file's path was given among other plugins: {t}", "name a file outside Data alone, by its full path; plugins in Data by their names");
            var side = session.Side(t);
            side.Index.Refresh();
            return new PluginSet { Plugins = new List<IndexedPlugin> { side.Plugin }, WinnersOnly = false, Shown = side.Shown, Index = side.Index, Engine = side.Engine, OutsideData = true };
        }
        return Parse(session.Index, session.Engine, text, fallback);
    }

    static PluginSet Parse(HeaderIndex index, BethAgent.Records.RecordEngine engine, string? text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) text = fallback;
        PluginNaming naming;
        try { naming = PluginSets.Resolve(index, PluginSets.Split(text)); }
        catch (PluginSetException e) { throw new ReportException(e.Message, e.Fix); }
        if (naming.Picks.FirstOrDefault(p => p.Kind == PluginPickKind.Other) is { } other)
            throw new ReportException($"there is no plugin named {other.Item} in the Data folder", "check the name; loadorder lists the plugins (a file outside Data: give its full path, alone)");
        var list = naming.Plugins.OrderBy(p => p.Order.Enabled ? 0 : 1).ThenBy(p => p.Order.Position < 0 ? int.MaxValue : p.Order.Position).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) throw new ReportException($"\"{text}\" names no plugin that is in Data", "loadorder lists the plugins");
        return new PluginSet { Plugins = list, WinnersOnly = naming.WinnersOnly, Shown = naming.Shown(list.Select(p => p.Name).ToList()), Index = index, Engine = engine };
    }

    /// <summary>
    /// The plugins a text names, for a report that reads each plugin by itself (scripts): set and pattern items become
    /// the names of their plugins in Data; any other item (a name, the path of a plugin file) stays as written for the
    /// report to open. Shown: how they were named, when a set is among them ("@official (33 plugins)"); else null.
    /// </summary>
    public static (List<string> Names, string? Shown) Names(HeaderIndex index, string text)
    {
        PluginNaming naming;
        try { naming = PluginSets.Resolve(index, PluginSets.Split(text), winnersAllowed: false, verb: "this report"); }
        catch (PluginSetException e) { throw new ReportException(e.Message, e.Fix); }
        var names = naming.Picks.Select(p => p.Kind is PluginPickKind.Set or PluginPickKind.Pattern ? p.Plugin!.Name : p.Item).ToList();
        return (names, naming.NamesASet ? naming.Shown(names) : null);
    }
}
