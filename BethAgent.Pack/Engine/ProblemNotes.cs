using System;
using System.Collections.Generic;
using System.Linq;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Engine
{
    /// <summary>
    /// Problems lead the notes, always (design\agent-first\ARCHITECTURE.md section 11, traps 14 and 15).
    /// A tool hands over the plugins its answer was read from. Each one's problems, as the header index found them,
    /// go to the top of the answer's notes: a patch built for an older master (overrides whose type differs from their
    /// base), overrides of nothing, a repeated FormKey, a master that isn't loaded or loads late.
    /// A plugin whose FormIDs can't be read at all (a missing master, a file that can't be walked) is an error for an
    /// answer that needs it: nothing is mapped by guess.
    /// The index finds all of this in its own pass, before the first answer, so no other command has to run first.
    /// </summary>
    public static class ProblemNotes
    {
        /// <summary>Why a plugin's records can't be read, with what to do about it. Null when they can.</summary>
        public static (string What, string Fix)? Blocking(IndexedPlugin p, string? shownAs = null)
        {
            string name = shownAs ?? p.Name;
            var pr = p.Problems;
            if (pr.ReadError != null)
                return ($"{name} couldn't be read: {pr.ReadError.TrimEnd('.')}", $"check that the file is a whole {GameInfo.Name} plugin, then ask again");
            // Outside Starfield a missing master stops nothing: its name numbers its records (PluginHeader.SeparatedMasters)
            if (pr.MissingMasters.Count > 0 && (BethAgent.Index.PluginHeader.SeparatedMasters || pr.Unresolved > 0))
            {
                string masters = string.Join(", ", pr.MissingMasters);
                int total = p.Segment?.Count ?? 0;
                return ((pr.UnreadMasters.Count == 0 ? $"{name} lists {(pr.MissingMasters.Count == 1 ? "a master that isn't" : "masters that aren't")} in Data: {masters}. " : $"{name}: {pr.MissingText}. ")
                        // (none of its records' own FormIDs may be the missing master's: its size still decides what their links mean)
                        + (pr.Unresolved > 0
                            ? $"{pr.Unresolved:N0} of its {total:N0} records have FormIDs that can't be read without {(pr.MissingMasters.Count == 1 ? "it" : "them")}, and nothing is mapped by guess"
                            : $"What the FormIDs in its {total:N0} records mean depends on the size of every master, and nothing is mapped by guess"),
                    pr.UnreadMasters.Count > 0 ? $"see what is wrong with {string.Join(", ", pr.UnreadMasters)} (loadorder problems says it), then ask again" : $"put {masters} in the Data folder (or name the right master in the plugin's header), then ask again");
            }
            return null;
        }

        /// <summary>The older-master problem in a table cell, in the words of the note: "105 overrides of a different type than their base".</summary>
        public static string TypeMismatchCell(int count) => $"{count:N0} override{(count == 1 ? "" : "s")} of a different type than {(count == 1 ? "its" : "their")} base";

        /// <summary>One note for a plugin that has problems but can be read, or null when it has none.</summary>
        /// <param name="ix">The index that holds the plugin. Null: the note has no example record.</param>
        public static string? Line(HeaderIndex? ix, IndexedPlugin p, string? shownAs = null)
        {
            var pr = p.Problems;
            var parts = new List<string>();
            if (pr.TypeMismatches.Count > 0)
            {
                string example = "";
                if (ix != null) try
                {
                    var r = ix.Describe(new RecordRef(p.Id, pr.TypeMismatches[0]));
                    var v = ix.Versions(r.FormKey);
                    if (v != null)
                    {
                        var b = ix.Describe(v.Holders.First(h => ix.Plugins[h.Plugin].Name.Equals(PluginOf(r.FormKey), StringComparison.OrdinalIgnoreCase)));
                        example = $" Example: its {r.Signature} {Label(r)} overrides the {b.Signature} {Label(b)}.";
                    }
                }
                catch (InvalidOperationException) { }
                parts.Add($"{pr.TypeMismatches.Count:N0} override(s) have a different type than their base: it was built for an older version of a master, so its overrides may sit on the wrong records.{example}");
            }
            // Mutagen refuses a plugin that holds a FormKey twice (C204, fixes.17): its error names each pair
            if (pr.Refused != null) parts.Add($"Mutagen refuses it ({pr.Refused.TrimEnd('.')}). It is left out of queries and of the winners, as Mutagen's load order leaves it out: the version before each of its overrides wins. record (every view) and check still read it, with Mutagen's read for diagnosis (DuplicateFormKeys = KeepLater: of each pair, the later record).");
            else if (pr.Duplicates > 0) parts.Add($"{pr.Duplicates:N0} record(s) repeat a FormKey the plugin already holds (of two in one group, Mutagen reads the later one only).");
            if (pr.SameRecordTwice.Count > 0) parts.Add($"{pr.SameRecordTwice.Count:N0} override(s) are the same record of a light or Medium master as an earlier one of this plugin, written with another ID: the game reads both as one, and the later one is shown as this plugin's.");
            if (pr.MasterRefused != null) parts.Add($"its master {pr.MasterRefused} is refused by Mutagen, so it is left out of queries and of the winners too, as Mutagen's load order leaves it out.");
            if (pr.MasterUnreadable != null) parts.Add($"its master {pr.MasterUnreadable} can't be loaded (a master of it isn't in Data), so it can't be loaded either: it is left out of queries and of the winners.");
            if (pr.MastersNotLoaded.Count > 0) parts.Add($"master(s) not loaded: {string.Join(", ", pr.MastersNotLoaded)}.");
            if (pr.MastersLoadedAfter.Count > 0) parts.Add($"master(s) load after it: {string.Join(", ", pr.MastersLoadedAfter)}.");
            if (pr.BothSizeFlags) parts.Add("its header has both the Light (Small) and the Medium flag; it is read as Light.");
            return parts.Count == 0 ? null : $"{shownAs ?? p.Name}: {string.Join(" ", parts)}";
        }

        /// <summary>The same problems in a few words, for a table cell.</summary>
        public static string Short(IndexedPlugin p)
        {
            var pr = p.Problems;
            var parts = new List<string>();
            if (pr.ReadError != null) parts.Add("can't be read");
            if (pr.MissingMasters.Count > 0) parts.Add("missing master: " + string.Join(", ", pr.MissingMasters));
            if (pr.TypeMismatches.Count > 0) parts.Add(TypeMismatchCell(pr.TypeMismatches.Count));
            if (pr.OverridesOfNothing.Count > 0) parts.Add($"{pr.OverridesOfNothing.Count:N0} records under a master's IDs it doesn't hold (no fault by itself)");
            if (pr.Refused != null) parts.Add("refused by Mutagen");
            if (pr.Duplicates > 0) parts.Add($"{pr.Duplicates:N0} repeated FormKeys");
            if (pr.SameRecordTwice.Count > 0) parts.Add($"{pr.SameRecordTwice.Count:N0} overrides of one record written with two IDs");
            if (pr.MasterRefused != null) parts.Add($"master refused by Mutagen: {pr.MasterRefused}");
            if (pr.MasterUnreadable != null) parts.Add($"master can't be loaded: {pr.MasterUnreadable}");
            if (pr.MastersNotLoaded.Count > 0) parts.Add("master not loaded: " + string.Join(", ", pr.MastersNotLoaded));
            if (pr.MastersLoadedAfter.Count > 0) parts.Add("master loads later: " + string.Join(", ", pr.MastersLoadedAfter));
            if (pr.BothSizeFlags) parts.Add("both size flags");
            return string.Join("; ", parts);
        }

        /// <summary>
        /// Adds the problems of the plugins an answer was read from to the top of its notes. A plugin the answer needs
        /// (<paramref name="required"/>) whose FormIDs can't be read fails the answer: false is returned and the answer
        /// holds the error. Such a plugin among the others is left out, and a note says so (<paramref name="leftOut"/>
        /// false: the note only states the problem, for an answer that describes the plugin itself).
        /// </summary>
        /// <summary>
        /// The links of a plugin that its file writes with digits above a light or Medium owner's size (S219: 0029A4 for
        /// 0009A4), counted from the plugin's link index; nothing when it has no link index yet, or in a game whose
        /// files number each size of master by itself (no file can write such an ID there).
        /// </summary>
        public static (int Count, string? Example) LongLinks(HeaderIndex ix, IndexedPlugin p)
        {
            if (PluginHeader.SeparatedMasters || p.Segment is not { } seg || p.Header == null) return (0, null);
            bool any = HeaderIndex.IdMask(p) < 0xFFFFFF;
            for (int m = 0; !any && m < seg.Names.Count - 1; m++) any = ix.Plugin(seg.Names[m]) is { } mp && HeaderIndex.IdMask(mp) < 0xFFFFFF;
            if (!any || EngineLinks.For(p) is not { } file) return (0, null);
            int count = 0; string? example = null;
            var links = file.Links;
            for (int o = 0; o < seg.Names.Count; o++)
            {
                var origin = o == seg.Names.Count - 1 ? p : ix.Plugin(seg.Names[o]);
                if (origin == null) continue;
                uint mask = HeaderIndex.IdMask(origin);
                if (mask >= 0xFFFFFF) continue;
                ulong owner = (ulong)o << 24, last = owner | 0xFFFFFF;
                for (int i = file.Range(owner | (mask + 1)).From; i < links.Length && links[i].Target <= last; i++)
                {
                    uint id = (uint)links[i].Target & 0xFFFFFF, seen = HeaderIndex.SeenId(origin, id);
                    if (seen == id) continue;
                    count++;
                    example ??= $"{id:X6} for {seen:X6}:{origin.Name}";
                }
            }
            return (count, example);
        }

        /// <summary>
        /// For a query that holds one table's values against another's (a join, a nested SELECT): says when a plugin it
        /// reads writes links with digits the game drops, because a link column shows the ID as the file writes it and
        /// so doesn't equal the record's FormKey. Nothing for a query that already goes through formkey().
        /// </summary>
        public static void LongLinkNote(EngineAnswer answer, IEnumerable<(HeaderIndex Ix, IndexedPlugin Plugin, string? ShownAs)> readFrom, string sql)
        {
            if (PluginHeader.SeparatedMasters || sql.Contains("formkey(", StringComparison.OrdinalIgnoreCase)) return;
            int selects = 0;
            for (int at = sql.IndexOf("select", StringComparison.OrdinalIgnoreCase); at >= 0; at = sql.IndexOf("select", at + 6, StringComparison.OrdinalIgnoreCase)) selects++;
            if (selects < 2 && !sql.Contains("join", StringComparison.OrdinalIgnoreCase)) return;
            var seen = new HashSet<IndexedPlugin>();
            var named = new List<string>(); int total = 0, plugins = 0;
            foreach (var (ix, p, shownAs) in readFrom)
            {
                if (!seen.Add(p)) continue;
                var (count, example) = LongLinks(ix, p);
                if (count == 0) continue;
                total += count; plugins++;
                if (named.Count < 3) named.Add($"{shownAs ?? p.Name} ({count:N0}, such as {example})");
            }
            if (total == 0) return;
            answer.Note($"{total:N0} link(s) in {(plugins == 1 ? "1 plugin" : $"{plugins:N0} plugins")} read here are written with digits above a light master's size, which the game drops: {string.Join("; ", named)}{(plugins > named.Count ? "; …" : "")}. A link column shows such an ID as the file writes it, so it doesn't equal the record's FormKey: compare with formkey(column), which gives the ID the game reads, or use Links, whose ToKey is that ID.");
        }

        public static bool Add(EngineAnswer answer, IEnumerable<(HeaderIndex Ix, IndexedPlugin Plugin, string? ShownAs)> readFrom, bool required, bool leftOut = true, int most = 10)
        {
            var seen = new HashSet<IndexedPlugin>();
            int more = 0, lines = 0;
            foreach (var (ix, p, shownAs) in readFrom)
            {
                if (!seen.Add(p)) continue;
                if (Blocking(p, shownAs) is { } block)
                {
                    if (required) { answer.Fail(block.What, block.Fix); return false; }
                    answer.Problem(!leftOut ? $"{block.What}." : p.Segment == null ? $"{block.What}. It was left out of this answer." : $"{block.What}. Those records were left out of this answer.");
                    continue;
                }
                if (Line(ix, p, shownAs) is not { } line) continue;
                if (lines++ < most) answer.Problem(line); else more++;
            }
            if (more > 0) answer.Problem($"{more} more plugin(s) of this answer have problems: see loadorder, view \"problems\".");
            return true;
        }

        static string PluginOf(string formKey) => formKey[(formKey.IndexOf(':') + 1)..];

        // ---------------------------------------------------------------- For the libraries
        static readonly HashSet<string> _said = new(StringComparer.Ordinal);

        /// <summary>
        /// The note for a plugin that a library read (the comparisons, the reports): the same one line every tool of the
        /// engine gives, so one problem has one wording. A plugin whose FormIDs can't be read gets the line that says
        /// why. Null when the plugin has no problem. (CompareSession.ProblemNote is set to this.)
        /// </summary>
        public static string? ForLibrary(HeaderIndex? ix, IndexedPlugin p, string shownAs)
        {
            // A library that doesn't pass the index: the plugin is the main index's when that holds this very object
            if (ix == null)
            {
                try { var main = EngineIndex.Get().Index; if (ReferenceEquals(main.Plugin(p.Name), p)) ix = main; }
                catch (Exception e) when (e is System.IO.IOException or InvalidOperationException or UnauthorizedAccessException) { }
            }
            string? note = Blocking(p, shownAs) is { } block ? block.What.TrimEnd('.') + "." : Line(ix, p, shownAs);
            if (note != null) lock (_said) _said.Add(note);
            return note;
        }

        /// <summary>True for a note this class worded for a library: it leads the answer's notes.</summary>
        public static bool IsOurs(string note) { lock (_said) return _said.Contains(note); }

        /// <summary>EditorID (FormID:plugin), the way records are named to people.</summary>
        public static string Label(RecordInfo r) => $"{r.EditorId ?? "[no EditorID]"} ({r.FormKey})";

        /// <summary>The same of the record the game has: a winning partial form that holds no EditorID has that of the version under it (GAPS S286).</summary>
        public static string LabelInGame(HeaderIndex ix, RecordRef r) =>
            ix.Describe(r) is var d && d.EditorId != null ? Label(d) : $"{PartialForms.EditorIdOf(ix, EngineRecords.Schema, r) ?? "[no EditorID]"} ({d.FormKey})";
    }
}
