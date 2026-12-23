// What the shared code needs to know about the game this build reads (see build\GameAliases.cs).
using Mutagen.Bethesda;

namespace BethAgent;

public static class GameInfo
{
    // Name: the game's name as people write it. Pack: the pack's name (--game, games\<pack>). Short: Mutagen's short name of
    // the game, the last part of its namespace and the first part of its mod types (New Vegas is read by Fallout 3's library).
    // HumanRace: the race most armor is made for (none in the games whose armor names no race). MainPlugin: the game's own main plugin. MainArchives: what the game's own archives start with ("Fallout - Meshes.bsa").
#if GAME_SKYRIM
    public const string Name = "Skyrim Special Edition", Pack = "Skyrim", Short = "Skyrim", MainPlugin = "Skyrim.esm", MainArchives = "Skyrim", ArchiveExtension = ".bsa", HumanRace = "000019:Skyrim.esm";
    public const GameRelease Release = GameRelease.SkyrimSE;
    public const GameCategory Category = GameCategory.Skyrim;
    public const GameModRelease ModRelease = GameModRelease.SkyrimSE;
#elif GAME_FALLOUT4
    public const string Name = "Fallout 4", Pack = "Fallout4", Short = "Fallout4", MainPlugin = "Fallout4.esm", MainArchives = "Fallout4", ArchiveExtension = ".ba2", HumanRace = "013746:Fallout4.esm";
    public const GameRelease Release = GameRelease.Fallout4;
    public const GameCategory Category = GameCategory.Fallout4;
    public const GameModRelease ModRelease = GameModRelease.Fallout4;
#elif GAME_FALLOUTNV
    public const string Name = "Fallout: New Vegas", Pack = "FalloutNV", Short = "Fallout3", MainPlugin = "FalloutNV.esm", MainArchives = "Fallout", ArchiveExtension = ".bsa", HumanRace = "";
    public const GameRelease Release = GameRelease.FalloutNV;
    public const GameCategory Category = GameCategory.Fallout3;
    public const GameModRelease ModRelease = GameModRelease.FalloutNV;
#elif GAME_FALLOUT3
    public const string Name = "Fallout 3", Pack = "Fallout3", Short = "Fallout3", MainPlugin = "Fallout3.esm", MainArchives = "Fallout", ArchiveExtension = ".bsa", HumanRace = "";
    public const GameRelease Release = GameRelease.Fallout3;
    public const GameCategory Category = GameCategory.Fallout3;
    public const GameModRelease ModRelease = GameModRelease.Fallout3;
#elif GAME_OBLIVION
    public const string Name = "Oblivion", Pack = "Oblivion", Short = "Oblivion", MainPlugin = "Oblivion.esm", MainArchives = "Oblivion", ArchiveExtension = ".bsa", HumanRace = "";
    public const GameRelease Release = GameRelease.Oblivion;
    public const GameCategory Category = GameCategory.Oblivion;
    public const GameModRelease ModRelease = GameModRelease.Oblivion;
#else
    public const string Name = "Starfield", Pack = "Starfield", Short = "Starfield", MainPlugin = "Starfield.esm", MainArchives = "Starfield", ArchiveExtension = ".ba2", HumanRace = "00347D:Starfield.esm";
    public const GameRelease Release = GameRelease.Starfield;
    public const GameCategory Category = GameCategory.Starfield;
    public const GameModRelease ModRelease = GameModRelease.Starfield;
#endif
    /// <summary>True in the Starfield build: the parts only that game has (materials, reflection data, sound events).</summary>
    public const bool IsStarfield = Pack == "Starfield";
    /// <summary>False for the games whose scripts are in the records (SCPT, SCTX), with no Papyrus and no .pex files.</summary>
    public const bool HasPapyrus = Pack != "FalloutNV" && Pack != "Fallout3" && Pack != "Oblivion";
    // What Mutagen calls the enums of a condition in this game
#if GAME_FALLOUT3
    public const string FunctionEnum = "Condition.FunctionEnum", RunOnEnum = "Condition.RunOn", CompareEnum = "Condition.CompareOperatorEnum";
#elif GAME_OBLIVION
    public const string FunctionEnum = "Function", RunOnEnum = "", CompareEnum = "CompareOperator";
#else
    public const string FunctionEnum = "Condition.Function", RunOnEnum = "Condition.RunOnType", CompareEnum = "CompareOperator";
#endif
    /// <summary>False for the games that have no strings files: their plugins hold their text themselves.</summary>
    public static bool HasStringsFiles => HasPapyrus;
    /// <summary>True for the games whose Mutagen writes a plugin back byte for byte; the others' packs are on the newer way,
    /// where a copy may have its parts in another order (DEVELOPING.md, "The one check of a game's Mutagen").</summary>
    public static bool ExactCopies => Pack == "Starfield" || Pack == "Skyrim";
    /// <summary>The bytes of a record's header and of a group's: 20 in Oblivion (no form version), 24 since.</summary>
    public const int HeaderLength = Pack == "Oblivion" ? 20 : 24;
    /// <summary>The form version a record's header states; 0 where the game's headers hold none.</summary>
    public static ushort FormVersion(ReadOnlySpan<byte> head) => head.Length < 22 ? (ushort)0 : (ushort)(head[20] | head[21] << 8);

    /// <summary>The game's archives are .bsa files: named after the plugin alone too ("ccBGSSSE001-Fish.bsa").</summary>
    const bool Bsa = ArchiveExtension == ".bsa";
    /// <summary>How the archive format is written in text.</summary>
    public const string ArchiveKind = Bsa ? "BSA" : "BA2";
    /// <summary>
    /// How a plugin's own archives are named, for text: Starfield and Fallout 4 load "&lt;plugin name&gt; - &lt;part&gt;.ba2"
    /// with a plugin, the others "&lt;plugin name&gt;.bsa" and "&lt;plugin name&gt; - Textures.bsa" (the game's own are
    /// "Skyrim - &lt;part&gt;.bsa", in Fallout 3 and New Vegas "Fallout - &lt;part&gt;.bsa").
    /// </summary>
    public const string ArchiveNamePattern = Bsa ? "<plugin name>.bsa or <plugin name> - <part>.bsa" : "<plugin name> - <part>.ba2";

    static string MainStem => MainPlugin[..^4];
    /// <summary>New Vegas and Fallout 3 look for "Data\&lt;plugin name&gt;*.bsa": any ending goes with the plugin.</summary>
    static bool AnyEnding => Category == GameCategory.Fallout3;

    /// <summary>
    /// The plugin name an archive's file name carries ("Starfield - Misc.ba2": Starfield; Skyrim's
    /// "ccBGSSSE001-Fish.bsa": ccBGSSSE001-Fish; "Fallout - Misc.bsa": Fallout3), or "" when it carries none.
    /// </summary>
    public static string ArchiveStem(string archiveFileName)
    {
        int at = archiveFileName.IndexOf(" - ", System.StringComparison.Ordinal);
        string stem = at > 0 ? archiveFileName[..at]
            : Bsa && archiveFileName.EndsWith(ArchiveExtension, System.StringComparison.OrdinalIgnoreCase) ? archiveFileName[..^ArchiveExtension.Length] : "";
        // SkyrimVR.esm's archive is "Skyrim_VR - Main.bsa"
        if (Pack == "Skyrim" && stem.Equals("Skyrim_VR", System.StringComparison.OrdinalIgnoreCase)) return "SkyrimVR";
        return stem.Equals(MainArchives, System.StringComparison.OrdinalIgnoreCase) ? MainStem : stem;
    }

    /// <summary>
    /// Every plugin name an archive's file name may carry, the longest first: a plugin may have " - " in its own name
    /// ("The House - eXoPatch - Main.ba2" is The House - eXoPatch.esp's, not The House.esp's; GAPS S278). The archive is the
    /// first's of these that is a plugin. New Vegas and Fallout 3 load "&lt;plugin name&gt;*.bsa", so there every start of the name
    /// may be one ("MyModExtra.bsa" is MyMod.esp's; GAPS S283).
    /// </summary>
    public static IEnumerable<string> ArchiveStems(string archiveFileName)
    {
        if (AnyEnding)
        {
            for (int length = archiveFileName.Length - ArchiveExtension.Length; length > 0; length--)
                yield return archiveFileName[..length].Equals(MainArchives, System.StringComparison.OrdinalIgnoreCase) && archiveFileName[length..].StartsWith(" - ", System.StringComparison.Ordinal) ? MainStem : archiveFileName[..length];
            yield break;
        }
        if (Bsa && archiveFileName.EndsWith(ArchiveExtension, System.StringComparison.OrdinalIgnoreCase)) yield return archiveFileName[..^ArchiveExtension.Length];
        for (int at = archiveFileName.LastIndexOf(" - ", System.StringComparison.Ordinal); at > 0; at = archiveFileName.LastIndexOf(" - ", at - 1, System.StringComparison.Ordinal))
        {
            string stem = archiveFileName[..at];
            yield return Pack == "Skyrim" && stem.Equals("Skyrim_VR", System.StringComparison.OrdinalIgnoreCase) ? "SkyrimVR"
                : stem.Equals(MainArchives, System.StringComparison.OrdinalIgnoreCase) ? MainStem : stem;
        }
    }

    /// <summary>True when the archive is one the game loads with the plugin, by its name.</summary>
    public static bool ArchiveIsOf(string archiveFileName, string pluginStem)
    {
        if (pluginStem.Equals(MainStem, System.StringComparison.OrdinalIgnoreCase)) pluginStem = MainArchives;
        else if (Pack == "Skyrim" && pluginStem.Equals("SkyrimVR", System.StringComparison.OrdinalIgnoreCase)) pluginStem = "Skyrim_VR";
        if (AnyEnding && archiveFileName.EndsWith(ArchiveExtension, System.StringComparison.OrdinalIgnoreCase)
            && archiveFileName.StartsWith(pluginStem == MainArchives ? MainStem : pluginStem, System.StringComparison.OrdinalIgnoreCase)) return true;
        return archiveFileName.StartsWith(pluginStem + " - ", System.StringComparison.OrdinalIgnoreCase)
            || Bsa && archiveFileName.Equals(pluginStem + ArchiveExtension, System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A hint written with Starfield's names as its examples ("give a FormKey (0476C4:Starfield.esm)"), with this game's.</summary>
    public static string Say(string text) =>
        IsStarfield ? text : ArchiveWords(text.Replace("Starfield.esm", MainPlugin).Replace("Starfield - ", MainArchives + " - "));

    /// <summary>A text written for Starfield's archives, in this game's words.</summary>
    public static string ArchiveWords(string text) =>
        Bsa ? text.Replace("<plugin name> - <part>.ba2", ArchiveNamePattern).Replace(".ba2", ArchiveExtension).Replace("BA2", ArchiveKind) : text;

    /// <summary>The namespace of the game's Mutagen types, with its closing dot ("Mutagen.Bethesda.Starfield.").</summary>
    /// <summary>The games before Papyrus: a script's source is text in the plugin's own records.</summary>
    public static readonly bool ScriptsInRecords =
#if GAME_OBLIVION || GAME_FALLOUT3
        true;
#else
        false;
#endif
    public const string Namespace = "Mutagen.Bethesda." + Short + ".";
    /// <summary>Mutagen's package of the game, in the lower case NuGet's folders use.</summary>
    public const string PackageId = "mutagen.bethesda." +
        (Short == "Skyrim" ? "skyrim" : Short == "Fallout4" ? "fallout4" : Short == "Fallout3" ? "fallout3" : Short == "Oblivion" ? "oblivion" : "starfield");
    /// <summary>The name of the plugin header's type ("StarfieldModHeader").</summary>
    public const string HeaderType = Short + "ModHeader";
    /// <summary>The names Mutagen's definitions give "any record of the game".</summary>
    public const string MajorRecordType = Short + "MajorRecord", MajorRecordInterface = "I" + Short + "MajorRecord";
}
