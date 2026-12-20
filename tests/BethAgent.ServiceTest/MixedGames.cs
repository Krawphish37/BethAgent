namespace BethAgent.ServiceTest;

public static partial class T
{
    /// <summary>
    /// One game's part of the mixed-game soak: a small plugin of its own (an expansion or a Creation of a few KB to a few
    /// MB) and one weapon in it. Every question names that plugin, so no answer reads a whole master.
    /// </summary>
    sealed record GamePlugin(string Game, string Plugin, string FormId, string Weapon);

    static readonly GamePlugin[] MixedPlugins =
    {
        new("Starfield", "kgcdoom.esm", "007751", "kgcDoom_WEAP_SuperShotgun"),
        new("Skyrim", "ccbgssse006-stendarshammer.esl", "000D62", "ccBGSSSE006StendarsHammer"),
        new("Fallout4", "ccBGSFO4116-HeavyFlamer.esl", "000809", "ccBGSFO4116_HeavyFlamer"),
        new("FalloutNV", "GunRunnersArsenal.esm", "000800", "WeapNVDLC00Faderator"),
        new("Fallout3", "Zeta.esm", "00083F", "DLC05WeapPistol"),
        new("Oblivion", "DLCMehrunesRazor.esp", "001AB0", "DL9MehrunesRazor01"),
    };

    /// <summary>
    /// The mixed-game soak's questions: for each game named (all six by default), the same eleven questions, each as a
    /// command line (--game before the verb) and as the tool call that means the same (with game). Named Game/question.
    /// </summary>
    static Case[] MixedCases(string games)
    {
        var want = games.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : games.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new List<Case>();
        foreach (var g in MixedPlugins.Where(g => want == null || want.Contains(g.Game)))
        {
            string p = g.Plugin, fk = $"{g.FormId}:{g.Plugin}";
            string[] Cli(params string[] a) => new[] { "--game", g.Game }.Concat(a).ToArray();
            Dictionary<string, object?> Args(params (string K, object? V)[] kv) => kv.Append(("game", g.Game)).ToDictionary(x => x.Item1, x => x.Item2);
            const string Sigs = "SELECT Sig, count(*) AS N FROM Forms GROUP BY 1 ORDER BY 1;";
            const string Weapons = "SELECT FormKey, EditorID FROM Weapon ORDER BY 1;";
            list.AddRange(new Case[]
            {
                new($"{g.Game}/find_id", Cli("find", g.FormId, "--in", p), "beth_find", Args(("query", g.FormId), ("in", p))),
                new($"{g.Game}/find_type", Cli("find", "--type", "WEAP", "--in", p), "beth_find", Args(("type", "WEAP"), ("in", p))),
                new($"{g.Game}/record", Cli("record", g.Weapon, "--plugin", p), "beth_record", Args(("record", g.Weapon), ("plugin", p))),
                new($"{g.Game}/record_raw", Cli("record", fk, "--plugin", p, "--view", "raw"), "beth_record", Args(("record", fk), ("plugin", p), ("view", "raw"))),
                new($"{g.Game}/describe", Cli("describe", "WEAP", "damage"), "beth_describe", Args(("what", "WEAP"), ("filter", "damage"))),
                new($"{g.Game}/query_sigs", Cli("query", p, Sigs), "beth_query", Args(("plugins", p), ("sql", Sigs))),
                new($"{g.Game}/query_weapons", Cli("query", p, Weapons), "beth_query", Args(("plugins", p), ("sql", Weapons))),
                new($"{g.Game}/query_bad", Cli("query", p, "SELECT Nope FROM Weapon;"), "beth_query", Args(("plugins", p), ("sql", "SELECT Nope FROM Weapon;"))),
                new($"{g.Game}/refs", Cli("refs", fk, "--in", p), "beth_refs", Args(("record", fk), ("in", p))),
                new($"{g.Game}/loadorder", Cli("loadorder", "plugin", p), "beth_loadorder", Args(("view", "plugin"), ("plugin", p))),
                new($"{g.Game}/check", Cli("check", p), "beth_check", Args(("plugin", p))),
            });
        }
        return list.ToArray();
    }

    static string GameOf(Case c) => c.Name.Contains('/') ? c.Name[..c.Name.IndexOf('/')] : "Starfield";
}
