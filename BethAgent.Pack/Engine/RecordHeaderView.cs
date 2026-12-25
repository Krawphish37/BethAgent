using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mutagen.Bethesda.Strings;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Engine
{
    /// <summary>
    /// record with a plugin's name as the record (record darkstar.esm): the plugin header, TES4 (GAPS S88). The header has
    /// no FormID and no EditorID, so the plugin's own name is what names it: one word, no option, and no clash with a
    /// record's name (a FormKey has a colon, an EditorID no file extension). The views are the record views: the card, the
    /// fields, the JSON, the raw bytes and evidence (its flags and versions in the record header, HEDR's version, record
    /// count and next object ID, each master's MAST and DATA, the overridden forms), each from Mutagen's own object and the
    /// file's bytes. versions and verify have nothing to give for a header, and say why.
    /// </summary>
    public static class RecordHeaderView
    {
        /// <summary>True when the record asked for is a plugin's name or a plugin file's path: its header.</summary>
        public static bool Names(string record)
        {
            string text = record.Trim().Trim('"', '\'');
            bool pathLike = text.Contains('/') || text.Contains('\\');
            if (text.Contains(':') && !pathLike) return false; // a FormKey (0003C2:darkstar.esm)
            return text.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".esp", StringComparison.OrdinalIgnoreCase) || text.EndsWith(".esl", StringComparison.OrdinalIgnoreCase);
        }

        public static void Run(EngineIndex eng, string record, string? plugin, string view, List<string> fields, Language language, int offset, int maxChars, string question, EngineAnswer answer)
        {
            string text = record.Trim().Trim('"', '\'');
            var named = RecordPick.Plugin(eng, text, answer);
            if (named == null) return;
            var (ix, p, byPath) = named.Value;
            if (!string.IsNullOrWhiteSpace(plugin))
            {
                var other = RecordPick.Plugin(eng, plugin, answer);
                if (other == null) return;
                if (!ReferenceEquals(other.Value.Plugin, p))
                {
                    answer.Fail($"the record names {p.Name}'s plugin header, and plugin names {other.Value.Plugin.Name}", $"leave plugin out: the header is {p.Name}'s own (record {p.Name})", 2);
                    return;
                }
            }
            string shown = byPath ? p.Path : p.Name;
            if (view == "versions")
            {
                answer.Fail($"a plugin header has no versions: each plugin has its own, and no other plugin overrides it", $"the card view shows {p.Name}'s header; loadorder {p.Name} gives its place in the load order and its masters' sizes", 2);
                return;
            }
            if (view == "verify")
            {
                answer.Fail("the verify view doesn't take a plugin header: Mutagen writes a header from the whole plugin it writes (its record count, its masters, its overridden forms), so the header alone isn't written back and compared",
                    "the evidence view checks each of its fields against the file's bytes (fields \"Flags, Stats.NumRecords, MasterReferences[0].Master\")", 2);
                return;
            }
            // A master missing from Data, in Starfield: Mutagen reads a header's FormIDs (its overridden forms, its transient types)
            // with every master's size, and none is taken by guess. What needs no size is read from the header's own bytes (GAPS
            // S297). In the other games a master's place in the list is all a FormID needs, and Mutagen reads the header as always
            if (p.Problems.ReadError == null && p.Problems.MissingMasters.Count > 0 && PluginHeader.SeparatedMasters)
            {
                string masters = string.Join(", ", p.Problems.MissingMasters);
                if (view is "card" or "raw") { Plain(p, byPath, view, fields, offset, maxChars, question, answer); return; }
                answer.Fail($"{shown}'s plugin header isn't read: it lists {(p.Problems.MissingMasters.Count == 1 ? "a master that isn't" : "masters that aren't")} in Data ({masters}), and Mutagen reads the header's FormIDs with every master's size",
                    $"loadorder {shown} lists its masters in the header's order, the missing one marked; put {masters} in the Data folder to read the header. The card view gives what needs no master (flags, counts, author, masters), the raw view its bytes");
                return;
            }
            if (!ProblemNotes.Add(answer, new[] { (ix, p, byPath ? (string?)p.Path : null) }, required: true)) return;
            if (p.Problems.MissingMasters.Count > 0) answer.Note($"It lists {(p.Problems.MissingMasters.Count == 1 ? "a master that isn't" : "masters that aren't")} in Data: {string.Join(", ", p.Problems.MissingMasters)}. The game doesn't load it without {(p.Problems.MissingMasters.Count == 1 ? "it" : "them")}.");

            var engine = EngineRecords.For(eng, ix, language);
            var use = engine.Sessions.Use(p.Name);
            foreach (var n in use.Notes) answer.Note(n);
            var lines = new List<string>();
            int head;
            {
                var h = engine.LoadHeader(p.Name);
                string readFrom = $"Read from {p.Name}: {(byPath ? "the file you named, outside Data" : "the plugin you named")}.{(!byPath && !p.Order.Enabled ? $" {p.Name} isn't in the load order: the game doesn't load it." : "")}";
                if (view == "raw")
                {
                    // As the raw view of a record: the label, what the file holds, then where it was read from
                    lines.AddRange(Split(engine.HeaderRawText(h, 64, fields.Count > 0 ? fields : null)));
                    lines.Insert(Math.Min(2, lines.Count), readFrom);
                }
                else
                {
                    lines.Add(h.Label);
                    lines.Add($"TES4 {LoadedHeader.Type} of {shown}: the plugin header, at 0x0, {h.Raw.StoredSize.ToString("N0", CultureInfo.InvariantCulture)} bytes");
                    lines.Add(readFrom);
                }
                head = 3;
                switch (view)
                {
                    case "card":
                    {
                        var json = engine.HeaderJson(h);
                        var card = engine.HeaderCard(h, json, withDefaults: true);
                        lines.AddRange(Split(card.ToText(int.MaxValue, 64)).Skip(2));
                        break;
                    }
                    case "json":
                        lines.AddRange(Split(engine.HeaderJson(h).ToJsonString(Pretty)));
                        break;
                    case "fields":
                        foreach (var v in engine.HeaderFields(h, fields))
                            foreach (var l in Split(v.ToText())) lines.Add("  " + l);
                        break;
                    case "evidence":
                        foreach (var f in fields)
                            lines.AddRange(Split(engine.HeaderEvidence(h, f).ToText()));
                        break;
                }
                answer.Read($"the TES4 header of {p.Name}");
                // A plugin that changed while it was read makes the answer untrustworthy: the command fails
                engine.Sessions.Confirm(use);
            }
            if (offset > 0 && offset >= lines.Count - head)
            {
                answer.Fail($"the cursor points past the end ({lines.Count - head:N0} lines)", "leave the cursor out to start over", 2);
                return;
            }
            answer.Lines(lines, head, offset, maxChars, next => Cursors.Make(next, question));
            answer.Source(EngineIndex.Source(p, byPath ? p.Path : null));
        }

        /// <summary>The header of a Starfield plugin that lists a master Data doesn't have (GAPS S297): its bytes, or its plain parts
        /// as the header index read them from those bytes. The FormIDs in it are counted, not named.</summary>
        static void Plain(IndexedPlugin p, bool byPath, string view, List<string> fields, int offset, int maxChars, string question, EngineAnswer answer)
        {
            RawRecord raw;
            using (var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) raw = RawRecord.Read(file, 0);
            string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
            string readFrom = $"Read from {(byPath ? $"{p.Path}, the file you named, outside Data" : p.Name)}: its bytes, not through Mutagen.";
            var lines = new List<string>();
            if (view == "raw")
            {
                lines.AddRange(Split(RecordEngine.HeaderRawText(p.Name, raw, 64, fields.Count > 0 ? fields : null)));
                lines.Insert(Math.Min(2, lines.Count), readFrom);
            }
            else
            {
                var h = p.Header!;
                lines.Add(LoadedHeader.LabelOf(p.Name));
                lines.Add($"TES4 of {(byPath ? p.Path : p.Name)}: the plugin header, at 0x0, {N(raw.StoredSize)} bytes");
                lines.Add(readFrom);
                lines.Add($"  Record Flags: [{BethAgent.Query.QueryEngine.FlagNames(h.Flags)}]");
                lines.Add($"  Form Version: {h.FormVersion}");
                if (h.Version is { } version) lines.Add($"  Header (HEDR): version {version.ToString("0.###", CultureInfo.InvariantCulture)}, {N(h.NumRecords ?? 0)} records and groups, next object ID {h.NextObjectId:X}");
                if (h.Author != null) lines.Add($"  Author (CNAM): {h.Author}");
                if (h.Description != null) foreach (var (l, i) in Split(h.Description).Select((l, i) => (l, i))) lines.Add(i == 0 ? $"  Description (SNAM): {l}" : $"    {l}");
                lines.Add($"  Master Files: {h.Masters.Count}, in the header's order");
                for (int i = 0; i < h.Masters.Count; i++)
                    lines.Add($"    [{i}] {h.Masters[i]}{(p.Problems.MissingMasters.Contains(h.Masters[i], StringComparer.OrdinalIgnoreCase) ? " (not in Data)" : "")}");
                if (h.OverriddenForms > 0) lines.Add($"  Overridden Forms (ONAM): {N(h.OverriddenForms)}");
                if (h.InteriorCellCount is { } cells) lines.Add($"  Interior Cell Count (INCC): {N(cells)}");
                lines.Add($"  Subrecords: {string.Join(", ", h.Subrecords)}");
                if (p.Segment is { } seg) lines.Add($"  In the file: {N(seg.Count)} records in {N(seg.Groups)} groups");
            }
            bool one = p.Problems.MissingMasters.Count == 1;
            answer.Problem($"{(byPath ? p.Path : p.Name)} lists {(one ? "a master that isn't" : "masters that aren't")} in Data: {string.Join(", ", p.Problems.MissingMasters)}. Mutagen reads the FormIDs in a header with every master's size, so {(view == "raw" ? "its bytes are shown" : "only what needs no master is shown, and the FormIDs in it are counted, not named")}. record <FormID or EditorID> with this plugin and view raw shows a record's bytes.");
            answer.Read($"the TES4 header of {p.Name}");
            if (offset > 0 && offset >= lines.Count - 3) { answer.Fail($"the cursor points past the end ({N(lines.Count - 3)} lines)", "leave the cursor out to start over", 2); return; }
            answer.Lines(lines, 3, offset, maxChars, next => Cursors.Make(next, question));
            answer.Source(EngineIndex.Source(p, byPath ? p.Path : null));
        }

        static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        static IEnumerable<string> Split(string text) => text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
    }
}
