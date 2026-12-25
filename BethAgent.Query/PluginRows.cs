// The Plugins view: every plugin's header (TES4) in one table, read from each file's header bytes (PluginHeader), which
// the header index already holds. No record is read and Mutagen isn't asked: the header is the file's first record.
// (GAPS S91, fix J65.)
using System.Globalization;
using System.Text.Json;
#if GAME_SKYRIM
using Mutagen.Bethesda.Skyrim;
#elif GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#elif GAME_FALLOUT3
using Mutagen.Bethesda.Fallout3;
#elif GAME_OBLIVION
using Mutagen.Bethesda.Oblivion;
#else
using Mutagen.Bethesda.Starfield;
#endif
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Query;

public sealed partial class QueryEngine
{
    /// <summary>The Plugins view's columns, in order.</summary>
    internal static readonly string[] PluginColumns =
    {
        "Plugin", "LoadOrder", "Slot", "Size", "Flags", "FlagNames", "FormVersion", "Version", "NumRecords", "NextFormID",
        "MasterCount", "Masters", "Author", "Description", "OverriddenCount", "InteriorCellCount", "Subrecords", "HeaderSize", "FileSize", "Records", "Groups",
        "OverriddenForms", "TransientForms",
    };

    /// <summary>The last columns are read from the plugin's header only where a query names them (GAPS S295): Starfield.esm lists
    /// thousands of records there.</summary>
    const int PluginColumnsMade = 21;

    /// <summary>The records a header names, as JSON: ONAM's, each a FormKey; TNAM's, each with the number of its form type. A FormID
    /// no FormKey can be told for (a master of the plugin isn't in Data) stands as the file stores it, 8 digits. Null
    /// when the header has no such list.</summary>
    internal static string? HeaderForms(HeaderIndex index, string? plugin, bool transient)
    {
        if (plugin == null || index.Plugin(plugin) is not { Header: { } header } p || !header.Subrecords.Contains(transient ? "TNAM" : "ONAM")) return null;
        RawRecord raw;
        using (var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) raw = RawRecord.Read(file, 0);
        string Key(uint id) => id == 0 ? "Null" : p.FormIds.TryResolve(id, out string owner, out uint local) ? $"{local:X6}:{index.Plugin(owner)?.Name ?? owner}" : id.ToString("X8", CultureInfo.InvariantCulture);
        var list = new System.Text.Json.Nodes.JsonArray();
        foreach (var s in raw.Subrecords)
        {
            if (s.Signature != (transient ? "TNAM" : "ONAM")) continue;
            var ids = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(raw.Content(s)[..(s.Length / 4 * 4)]);
            for (int i = transient ? 1 : 0; i < ids.Length; i++)
                if (transient) list.Add(new System.Text.Json.Nodes.JsonObject { ["FormType"] = ids[0], ["Form"] = Key(ids[i]) });
                else list.Add((System.Text.Json.Nodes.JsonNode)Key(ids[i]));
        }
        return list.ToJsonString(MastersJson);
    }

    /// <summary>
    /// A header's flags by name: Mutagen's names for the bits it knows (StarfieldModHeader.HeaderFlag: Master,
    /// Localized, Light, Medium, Blueprint, ...; Blueprint and Optimized since fixes.18, C48), and any other bit as its number.
    /// </summary>
    public static string FlagNames(uint flags)
    {
        var names = new List<string>();
        uint left = flags;
        foreach (var f in Enum.GetValues<GameModHeader.HeaderFlag>())
        {
            uint bit = (uint)f;
            if (bit == 0 || (bit & (bit - 1)) != 0 || (flags & bit) == 0) continue;
            names.Add(f.ToString());
            left &= ~bit;
        }
        for (int b = 0; b < 32; b++)
            if ((left & (1u << b)) != 0) names.Add("0x" + (1u << b).ToString("X", CultureInfo.InvariantCulture));
        return string.Join(", ", names);
    }

    /// <summary>The masters as JSON with their names as they are: an accent or an ampersand isn't written as an escape.</summary>
    static readonly JsonSerializerOptions MastersJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    sealed partial class Session
    {
        bool _pluginRowsMade;

        /// <summary>The temporary table behind the Plugins view: one row for each plugin in Data, made once a query.</summary>
        void MakePluginRows()
        {
            if (_pluginRowsMade) return;
            _pluginRowsMade = true;
            ScratchFile.Exec(_con, "CREATE TEMP TABLE beth_plugins (Plugin TEXT COLLATE NOCASE, LoadOrder INTEGER, Slot TEXT, Size TEXT, Flags INTEGER, FlagNames TEXT, FormVersion INTEGER, "
                + "Version REAL, NumRecords INTEGER, NextFormID INTEGER, MasterCount INTEGER, Masters TEXT, Author TEXT, Description TEXT, OverriddenCount INTEGER, "
                + "InteriorCellCount INTEGER, Subrecords TEXT, HeaderSize INTEGER, FileSize INTEGER, Records INTEGER, Groups INTEGER)");
            using var ins = new BulkInsert(_con, $"INSERT INTO temp.beth_plugins VALUES ({string.Join(", ", PluginColumns.Take(PluginColumnsMade).Select((_, i) => "?" + (i + 1)))})");
            foreach (var p in Index.Plugins.OrderBy(p => p.Order.Enabled ? p.Order.Position : int.MaxValue).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                var h = p.Header;
                ins.Text(1, p.Name);
                ins.Int(2, p.Order.Enabled ? p.Order.Position : null);
                ins.Text(3, p.Order.Enabled && p.Order.Slot.Length > 0 ? p.Order.Slot : null);
                if (h == null)
                    for (int i = 4; i <= 18; i++) ins.Null(i);
                else
                {
                    ins.Text(4, h.Style switch { MasterStyle.Small => "Light", MasterStyle.Medium => "Medium", _ => "Full" });
                    ins.Int(5, h.Flags);
                    ins.Text(6, FlagNames(h.Flags));
                    ins.Int(7, h.FormVersion);
                    if (h.Version is float v) ins.Value(8, double.Parse(v.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)); else ins.Null(8);
                    ins.Int(9, h.NumRecords);
                    ins.Int(10, h.NextObjectId);
                    ins.Int(11, h.Masters.Count);
                    // Each as the file in Data is named, not as this header spells it: "m.value NOT IN (SELECT Plugin FROM
                    // Plugins)" compares letter by letter, and called starfield.esm missing (GAPS S278)
                    ins.Text(12, JsonSerializer.Serialize(h.Masters.Select(m => Index.Plugin(m)?.Name ?? m), MastersJson));
                    ins.Text(13, h.Author);
                    ins.Text(14, h.Description);
                    ins.Int(15, h.OverriddenForms);
                    ins.Int(16, h.InteriorCellCount);
                    ins.Text(17, string.Join(" ", h.Subrecords));
                    ins.Int(18, h.DataSize);
                }
                ins.Int(19, p.Stamp.Length);
                // What the header index counted in the file itself (GAPS S218): with them, which of the two ways a writer
                // counts HEDR's records (records + 1 for the header, or records + groups) is one query
                if (p.Segment is { } seg) { ins.Int(20, seg.Count); ins.Int(21, seg.Groups); } else { ins.Null(20); ins.Null(21); }
                ins.Step();
            }
        }
    }
}
