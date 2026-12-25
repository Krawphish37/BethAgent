// Names a field or a choice had in an earlier BethAgent, each with its name now (renamed-names.tsv, one table for every game). A
// saved query, a script or a note written for the older version asks by the old name: the error then says the new one,
// and a query that looks for the old name of a choice in a text gets a note, since it would find nothing without a word.
// A line counts only where the schema has the new name and not the old one, so the table may be ahead of the library.
// (build/check-renamed.py holds the table against two versions' schemas: every name that was lost has a line, or is known to be gone.)
using System.Reflection;

namespace BethAgent.SchemaGen;

public static class RenamedNames
{
    /// <summary>One name that changed.</summary>
    /// <param name="On">The objects the field is of, or the enums the choice is of.</param>
    /// <param name="Also">What else changed about it, or null.</param>
    public sealed record Rename(string Since, string[] On, bool Member, string Old, string New, string? Also)
    {
        public string Say => $"{Old} is called {New} since BethAgent {Since}{(Also == null ? "" : $" ({Also})")}";
    }

    static readonly Lazy<List<Rename>> Table = new(() =>
    {
        var list = new List<Rename>();
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("renamed-names.tsv")!;
        using var r = new StreamReader(s);
        while (r.ReadLine() is { } line)
        {
            var c = line.Split('\t');
            if (line.StartsWith('#') || c.Length < 6 || !c[1].Split(',').Contains(GameInfo.Pack, StringComparer.OrdinalIgnoreCase)) continue;
            list.Add(new Rename(c[0], c[2].Split(','), c[3] == "member", c[4], c[5], c.Length > 6 && c[6].Length > 0 ? c[6] : null));
        }
        return list;
    });

    /// <summary>The names that changed in this pack's game.</summary>
    public static IReadOnlyList<Rename> Here => Table.Value;

    /// <summary>A name as SQL joins a path's parts with "_" (Bounding_RotationQ4): the same with the part that was renamed under its
    /// name now, when one of <paramref name="real"/> is that name or lies below it. Null when none is.</summary>
    public static (Rename Rename, string Name)? InPath(string asked, IReadOnlyCollection<string> real)
    {
        var parts = asked.Split('_');
        foreach (var r in Here)
        {
            if (r.Member) continue;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!parts[i].Equals(r.Old, StringComparison.OrdinalIgnoreCase)) continue;
                string now = string.Join('_', parts.Select((p, n) => n == i ? r.New : p));
                if (real.FirstOrDefault(x => x.Equals(now, StringComparison.OrdinalIgnoreCase) || x.StartsWith(now + "_", StringComparison.OrdinalIgnoreCase)) is { } name) return (r, name);
            }
        }
        return null;
    }

    /// <summary>What a field of these objects that was asked for by an old name is called now; null when the name isn't one.</summary>
    public static Rename? Field(SchemaModel m, IEnumerable<string> objects, string asked)
    {
        var old = Here.Where(r => !r.Member && r.Old.Equals(asked, StringComparison.OrdinalIgnoreCase)).ToList();
        if (old.Count == 0) return null;
        var names = objects.Where(m.Objects.ContainsKey).SelectMany(o => m.Expand(o)).Where(r => r.Depth == 0).Select(r => r.Def.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return old.FirstOrDefault(r => names.Contains(r.New));
    }

    /// <summary>The fields an old name stood for anywhere, for a name asked for without its record type.</summary>
    public static IEnumerable<Rename> Anywhere(SchemaModel m, string asked) => Here.Where(r => !r.Member && r.Old.Equals(asked, StringComparison.OrdinalIgnoreCase))
        .Where(r => r.On.Any(o => m.Objects.TryGetValue(o, out var x) && x.Fields.Any(f => f.Name.Equals(r.New, StringComparison.OrdinalIgnoreCase))));

    /// <summary>What a choice asked for by an old name is called now, in an enum these record types use; null when the text isn't one.</summary>
    public static Rename? Choice(SchemaModel m, IEnumerable<string> types, string asked)
    {
        var old = Here.Where(r => r.Member && r.Old.Equals(asked, StringComparison.OrdinalIgnoreCase)).ToList();
        if (old.Count == 0) return null;
        var enums = types.Where(m.Objects.ContainsKey).SelectMany(t => m.Expand(t)).Select(r => r.Enum).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return old.FirstOrDefault(r => r.On.Any(e => enums.Contains(e) && m.Enums.TryGetValue(e, out var members)
            && members.Any(x => x.Name.Equals(r.New, StringComparison.Ordinal)) && !members.Any(x => x.Name.Equals(r.Old, StringComparison.OrdinalIgnoreCase))));
    }
}
