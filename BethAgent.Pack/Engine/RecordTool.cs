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
using BethAgent.Service;

namespace BethAgent.Engine
{
    /// <summary>
    /// record (tool beth_record, command-line verb record): one record, read live through Mutagen by the record layer
    /// (BethAgent.Records). Seven views: the card (set fields, readable names, links labelled), named fields with their
    /// defaults, the JSON, the raw subrecords, every version in the load order, evidence for a field (the file's bytes
    /// beside the Mutagen field and the xEdit path), and the one-record verify. No database is read or built.
    /// (design\agent-first\ARCHITECTURE.md sections 5 to 7 and 10; milestone M5, second half.)
    /// </summary>
    public static class RecordTool
    {
        public const int DefaultChars = 24_000, LeastChars = 1_000, MostChars = 8_000_000;
        static readonly string[] Views = { "card", "full", "fields", "json", "raw", "versions", "game", "evidence", "verify" };

        public const string Help = """
            record <record> [--plugin <plugin>] [--view card|full|fields|json|raw|versions|game|evidence|verify] [--fields <name,...>]
                   [--max-chars N] [--cursor C] [--language <language>] [--allow-heavy | --allow-heavy=save-index]
              One record, read live from the plugin file through Mutagen. No database is read or built.

              record      a FormKey (0476C4:Starfield.esm), an EditorID (Eon), or a FormID with --plugin (0003C2).
                          A name that fits more than one record lists them all and picks none. Two records of one plugin
                          can share a FormKey, a fault of the plugin: the list gives the place of each in the file, and
                          that names it (0x33A with --plugin).
                          A plugin's name (darkstar.esm), or a plugin file's path, is its plugin header (TES4): its flags,
                          HEDR (version, record count, next object ID), masters, author and the rest. The card, fields,
                          json, raw and evidence views take it (evidence: Flags, Stats.NumRecords, MasterReferences[0].Master).
                          Starfield: with a master that isn't in Data, the card (its plain parts) and raw views do.
              --plugin    which plugin's version to read: a name in Data, or the path of a plugin file elsewhere.
                          Left out: the version the game uses (the last loaded plugin that holds the record). The answer says which.
              --view      card      (default) the fields that are set, with readable names; links as EditorID (FormID:plugin).
                                    An outline: a list or object of more than 12 lines is closed to one line with its count
                                    and how many lines it holds (--fields <its name> opens it)
                          full      the card with every list and object open
                          fields    the fields named with --fields: their values, with the default for a field the record leaves out
                                    (a name is a Mutagen path: AttackDamage, Keywords[0], Components[*].SpaceshipAIActor)
                          json      the record as Mutagen's JSON: every value, field names as SQL and paths use them
                          raw       the record as the file has it: its header and every subrecord's bytes (a subrecord of over 64 bytes is cut;
                                    --fields <signature,...> shows those subrecords alone and whole: --fields DATA)
                          versions  every plugin that holds the record, in load order, the winner marked
                          game      Fallout 4 and Starfield, for the records the game doesn't take whole from the last plugin:
                                    a location's lists added up over every plugin, the navmesh map by plugin, every record of
                                    a game setting's or default object's name, a topic's lines in order (Starfield)
                          evidence  for the fields named with --fields: the file's bytes beside the Mutagen field and the xEdit path
                          verify    the JSON turned back into a record, written by Mutagen, compared with the file's bytes
              --max-chars the answer is cut to about this many characters (default 24,000). The [more] line gives the cursor for the rest.
              --language  the language of translated text (default English)
              --allow-heavy  read a record of over 16 MB whole (its full card, json or verify), at once. Without it such a
                          record is read in parts: the card and json views give the whole card or JSON a part at a time
                          (each item of a big list is a part; the cursor goes on), verify checks it part by part, and the
                          fields and evidence views read only the fields named (a big list a page at a time).
              --allow-heavy=save-index  the same as --allow-heavy here: no saved index would make a big record faster,
                          and the answer says so. (MCP: allow_heavy "save_index")
              Exit code: 0 answered; 2 an error (one line, Error: ... Fix: ...); 7 not run: a heavy record that wasn't allowed;
              8 not enough memory free for a heavy record that was allowed.
            """;

        static readonly string[] Known = { "record", "plugin", "view", "fields", "max_chars", "cursor", "language", "allow_heavy" };
        /// <summary>Why no saved index makes one huge record's whole view faster (J33): its own data is the answer.</summary>
        const string RecordNoIndex = "it is one record's own data, which is never kept";

        sealed class Ask
        {
            public string Record = "";
            public string? Plugin, View, Fields, Cursor, Language;
            public int MaxChars = DefaultChars;
        }

        // ---------------------------------------------------------------- Entry points
        public static void Tool(IReadOnlyDictionary<string, JsonElement> args)
        {
            var a = new ToolArgs(args);
            var answer = new EngineAnswer { AsTool = true };
            if (a.Unknown(Known) is { Count: > 0 } wrong)
                answer.Fail($"record has no argument named {string.Join(", ", wrong.Select(w => "'" + w + "'"))}", $"its arguments are: {string.Join(", ", Known)}", 2);
            else
                Guarded(new Ask { Record = a.Text("record") ?? "", Plugin = a.Text("plugin"), View = a.Text("view"), Fields = a.Text("fields"), Cursor = a.Text("cursor"), Language = a.Text("language"), MaxChars = a.Int("max_chars") ?? DefaultChars }, answer);
            answer.Emit();
        }

        public static void Verb(List<string> args)
        {
            if (args.Count == 0 || args.Any(x => x is "--help" or "-h" or "/?")) { Console.WriteLine(Help); return; }
            var ask = new Ask
            {
                Plugin = CommandLine.TakeOption(args, "--plugin"), View = CommandLine.TakeOption(args, "--view"), Fields = CommandLine.TakeOption(args, "--fields"),
                Cursor = CommandLine.TakeOption(args, "--cursor"), Language = CommandLine.TakeOption(args, "--language") ?? CommandLine.TakeOption(args, "--lang"),
            };
            var answer = new EngineAnswer();
            string? max = CommandLine.TakeOption(args, "--max-chars");
            var stray = args.Where(x => x.StartsWith("--", StringComparison.Ordinal)).ToList();
            if (max != null && !int.TryParse(max, NumberStyles.Integer, CultureInfo.InvariantCulture, out ask.MaxChars))
                answer.Fail($"--max-chars takes a number, not '{max}'", "give the number of characters, e.g. --max-chars 60000", 2);
            else if (stray.Count > 0)
                answer.Fail($"record has no option {string.Join(", ", stray)}", "its options are --plugin, --view, --fields, --max-chars, --cursor, --language and --allow-heavy (record --help shows them)", 2);
            else
            {
                ask.Record = string.Join(" ", args);
                Guarded(ask, answer);
            }
            answer.Emit();
        }

        static void Guarded(Ask ask, EngineAnswer answer)
        {
            try { Run(ask, answer); }
            catch (RecordException e) { FailRecord(answer, e); }
            catch (FileNotFoundException e) { answer.NoData(e); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
            {
                answer.Fail($"the record couldn't be read ({e.Message.TrimEnd('.')})", "ask again; if it stays, run loadorder problems to see which plugin is at fault");
            }
            catch (Exception e) when (e is not OutOfMemoryException and not StackOverflowException and not System.Threading.ThreadAbortException)
            {
                // Mutagen's own reader gave up on the record (it wraps the cause in an exception of its own): one line, no stack trace
                RecordTool.FailMutagen(answer, e);
            }
            finally
            {
                if (EngineRecords.TrimIfLarge() is { } trimmed) answer.After(trimmed);
            }
        }

        /// <summary>An error out of Mutagen itself: the record's bytes are something its reader doesn't expect.</summary>
        internal static void FailMutagen(EngineAnswer answer, Exception e) =>
            answer.Fail($"Mutagen couldn't read the record: {Cause(e)}", "view raw shows the record's bytes as the file has them. The file writes something Mutagen's reader doesn't expect: it is a fault of the plugin or of Mutagen, worth telling the Mutagen session");

        /// <summary>A report that failed inside Mutagen (a plugin or an archive it read), said as the report's failure, not
        /// a record's: archive extract of a texture used to say "couldn't read the record … view raw" (found in the fixes.16 move).</summary>
        internal static void FailMutagenReport(EngineAnswer answer, Exception e) =>
            answer.Fail($"Mutagen couldn't read what the report needed: {Cause(e)}", "the file it was reading (a plugin or an archive) holds something Mutagen's reader doesn't expect: a fault of the file or of Mutagen, worth telling the Mutagen session; loadorder problems shows what is wrong with a plugin");

        /// <summary>The exception in one line: its type and first line, and its innermost cause's when that says more.</summary>
        static string Cause(Exception e)
        {
            var cause = e;
            while (cause.InnerException != null) cause = cause.InnerException;
            string first = e.Message.Split('\n')[0].Trim().TrimEnd('.');
            return ReferenceEquals(cause, e) || first.Contains(cause.Message.Split('\n')[0].Trim().TrimEnd('.'), StringComparison.Ordinal) ? $"{cause.GetType().Name}: {first}" : $"{first} ({cause.GetType().Name}: {cause.Message.Split('\n')[0].Trim().TrimEnd('.')})";
        }

        /// <summary>The record layer says what is wrong in one line; the fix depends on what it is.</summary>
        internal static void FailRecord(EngineAnswer answer, RecordException e)
        {
            string m = e.Message.Trim();
            if (m.Contains("changed during the read", StringComparison.Ordinal))
                answer.Fail(m[..m.IndexOf(':')], "run it again");
            else if (m.Contains("Did you mean", StringComparison.Ordinal) || m.Contains("has no field", StringComparison.Ordinal) || m.Contains("isn't a field name", StringComparison.Ordinal) || m.Contains("isn't a list", StringComparison.Ordinal) || m.Contains("there is no [", StringComparison.Ordinal) || m.Contains("is a plain value", StringComparison.Ordinal))
            {
                // A wrong field name is worded as describe and query word it: the nearest real names, chosen the same way
                var (what, fix) = EngineLibs.ErrorParts(m, m.Contains(" Did you mean", StringComparison.Ordinal) ? "the card view shows every field that is set, with its Mutagen name" : null,
                    "use a Mutagen field path, as the card and the json view show them (AttackDamage, Keywords[0])");
                answer.Fail(what, fix);
            }
            else if (m.Contains("master", StringComparison.OrdinalIgnoreCase) && m.Contains("isn't there", StringComparison.Ordinal))
                answer.Fail(m, "put the master in the Data folder, then ask again");
            else answer.Fail(m, "the raw view shows the record's bytes as the file has them; loadorder problems lists what is wrong with a plugin");
        }

        // ---------------------------------------------------------------- Run
        static void Run(Ask ask, EngineAnswer answer)
        {
            string view = (ask.View ?? (ask.Fields != null ? "fields" : "card")).Trim().ToLowerInvariant();
            if (!Views.Contains(view)) { answer.Fail($"record has no view '{ask.View}'", $"its views are: {string.Join(", ", Views)}", 2); return; }
            // The full view is the card with nothing closed (GAPS S192)
            bool full = view == "full";
            if (full) view = "card";
            var fields = (ask.Fields ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (view is "fields" or "evidence" && fields.Count == 0)
            {
                answer.Fail($"the {view} view needs the fields to show", "name them with fields, e.g. fields \"AttackDamage, Keywords[0]\" (the card view shows every field that is set, with its Mutagen name)", 2);
                return;
            }
            if (!EngineRecords.TryLanguage(ask.Language, out var language))
            {
                answer.Fail($"'{ask.Language}' isn't a language BethAgent knows", $"use one of the languages {GameInfo.Name} ships: {BethAgent.Query.TextLanguages.ShippedText}", 2);
                return;
            }
            int maxChars = ask.MaxChars <= 0 ? DefaultChars : Math.Clamp(ask.MaxChars, LeastChars, MostChars);
            string question = $"{ask.Record.Trim()}|{ask.Plugin?.Trim()}|{view}|{string.Join(",", fields)}|{language}".ToLowerInvariant();
            // A heavy record's json and card go a part at a time, and a part longer than a page goes on at a line of it:
            // that cursor is "part-line.mark" (HeavyRecordView)
            int line = 0;
            if (!HeavyRecordView.TryCursor(ask.Cursor, question, out int offset, out line) && !Cursors.TryRead(ask.Cursor, question, out offset))
            {
                answer.Fail($"the cursor \"{ask.Cursor}\" doesn't belong to this question", "ask again with the same record, plugin, view and fields as the answer that gave the cursor, or leave the cursor out to start over", 2);
                return;
            }

            var eng = EngineIndex.Get();
            var validity = eng.Check();
            answer.Checked(validity);

            // A plugin's name (or a plugin file's path) names its header, TES4 (GAPS S88)
            if (RecordHeaderView.Names(ask.Record))
            {
                RecordHeaderView.Run(eng, ask.Record, ask.Plugin, view, fields, language, offset, maxChars, question, answer);
                return;
            }
            if (ask.Record.Trim().Trim('"', '\'').Equals("TES4", StringComparison.OrdinalIgnoreCase) && eng.Index.FindEditorId("TES4").Count == 0)
            {
                string example = string.IsNullOrWhiteSpace(ask.Plugin) ? "darkstar.esm" : ask.Plugin.Trim();
                answer.Fail("no record has the EditorID \"TES4\": the plugin header (TES4) has no EditorID or FormID", $"name the header by its plugin's name: record {example}", 2);
                return;
            }

            // The bytes need no master: a plugin whose master isn't installed still shows them (GAPS S275)
            if (view == "raw" && RawWithoutMasters.Run(eng, ask.Record, ask.Plugin, fields, offset, maxChars, question, answer)) return;

            for (int attempt = 0; ; attempt++)
            {
                // A setting's name is what the game goes by: every record of it is shown, so none has to be picked (GAPS S292)
                if (view == "game" && ask.Plugin == null && GameHas.ByName(eng.Index, ask.Record.Trim().Trim('"', '\'')) is { } setting)
                {
                    GameView(eng, setting, answer, offset, maxChars, question);
                    answer.Source(eng.AllSource()); answer.Source(eng.LoadOrderSource());
                    return;
                }
                var pick = RecordPick.Resolve(eng, ask.Record, ask.Plugin, answer, "record", oneOfTwo: view is not ("versions" or "game"));
                if (pick == null) return;
                // Problems of the plugin the record is read from lead the notes; one that can't be read at all is an error
                if (!ProblemNotes.Add(answer, new[] { (pick.Ix, pick.Plugin, pick.ByPath ? (string?)pick.Plugin.Path : null) }, required: true)) return;
                var schema = SchemaTypes.Default;
                var info = pick.Info;

                if (view == "versions")
                {
                    VersionsView(eng, pick, answer, schema, offset, maxChars, question);
                    Sources(eng, pick, answer, withLoadOrder: true);
                    return;
                }

                if (view == "game")
                {
                    if (pick.ByPath) { answer.Fail("the game view shows what the loaded plugins give together, and the plugin named is outside Data", "leave the plugin out", 2); return; }
                    GameView(eng, pick.Ref, answer, offset, maxChars, question);
                    if (answer.Failed) return;
                    Sources(eng, pick, answer, withLoadOrder: true);
                    return;
                }

                var engine = EngineRecords.For(eng, pick.Ix, language);
                int opened = engine.Sessions.Opens;
                var use = engine.Sessions.Use(pick.Plugin.Name);
                foreach (var n in use.Notes) answer.Note(n);
                if (use.Refresh is { AnythingChanged: true } && attempt == 0)
                {
                    // A plugin changed between the check and the read: the index looked again, so the record is looked up again
                    answer.Checked(eng.Check());
                    continue;
                }
                bool justOpened = engine.Sessions.Opens > opened;

                // ---- A heavy record says its cost first, and runs only when the caller allows it, through the heavy lane
                long bytes = engine.DataBytes(pick.Ref);
                bool heavy = bytes > engine.HeavyRecordBytes && view != "raw";
                // A heavy record read in part (GAPS S7): the fields and evidence views always; the card, json and verify
                // views a part at a time unless the caller allowed the whole record at once. Only the subrecords of a
                // part go through Mutagen.
                if (heavy && (view is "fields" or "evidence" || view is "card" or "json" or "verify" && !JobContext.HeavyAllowed))
                {
                    HeavyRecordView.Run(engine, eng, pick, view, fields, offset, line, maxChars, question, answer, justOpened);
                    if (answer.Failed) return;
                    // A plugin that changed while it was read makes the answer untrustworthy: the command fails
                    engine.Sessions.Confirm(use);
                    Sources(eng, pick, answer, withLoadOrder: ask.Plugin == null);
                    return;
                }
                if (heavy)
                {
                    // Measured on Starfield.esm's 51.4 MB navigation mesh info map. Through this tool, in a service worker:
                    // json 4.6 GB, verify 4.3 GB. The card was measured by M3 alone (10.3 GB); the tool also holds its text
                    // as lines, so it is given more.
                    int perMB = view switch { "json" => 95, "verify" => 90, _ => 250 };
                    int estimateMB = (int)Math.Min(int.MaxValue / 2, Math.Max(ServiceConfig.Load(Home.EngineDir).HeavyMinMB, bytes / 1048576.0 * perMB));
                    string what = $"{ProblemNotes.Label(info)} is a {info.Signature} of {EngineIndex.Mb(bytes)}. Read through Mutagen, its {view} view";
                    if (!JobContext.RequireHeavy(estimateMB, what, RecordNoIndex))
                    {
                        answer.Refused();
                        answer.Note($"{ProblemNotes.Label(info)} can be read without that cost, a part at a time: leave allow_heavy out and the card, json and verify views go through the record a part at a time (with the cursor), the fields and evidence views read only the fields named, and the raw view gives its bytes.");
                        Sources(eng, pick, answer, withLoadOrder: ask.Plugin == null);
                        return;
                    }
                }

                if (heavy) IndexOffers.NothingToSave(answer, RecordNoIndex);
                var lines = new List<string>();
                var unders = new List<SessionUse>();
                int head;
                bool wasHeavy = engine.AllowHeavy;
                engine.AllowHeavy = heavy || wasHeavy;
                try
                {
                    string readFrom = ReadFrom(eng, pick);
                    if (view == "raw")
                    {
                        lines.AddRange(Split(engine.RawText(pick.Ref, 64, fields.Count > 0 ? fields : null)));
                        if (lines.Count > 0) lines[0] = ProblemNotes.Label(info);
                        lines.Insert(Math.Min(2, lines.Count), readFrom);
                        head = Math.Min(3, lines.Count);
                        answer.Read($"the bytes of 1 {info.Signature} of {pick.Plugin.Name}");
                        if (ChildrenGroup(pick.Plugin.Path, info.Offset) is { } group)
                            answer.Note($"The record is followed by its children group ({group.Type} {BethAgent.Reports.GroupsReport.TypeName(group.Type)}, {group.Size:N0} bytes{(group.Size == GameInfo.HeaderLength ? ": empty" : "")}, at 0x{group.At:X}). Its header (stamp, Unknown, size) and what it holds: profile --groups --in {(eng.Index.Plugin(pick.Plugin.Name) is { } inData && inData.Path.Equals(pick.Plugin.Path, StringComparison.OrdinalIgnoreCase) ? pick.Plugin.Name : "\"" + pick.Plugin.Path + "\"")} --group 0x{group.At:X}.");
                    }
                    else
                    {
                        // The version the game uses, with no plugin named: a partial form laid over the version under it
                        // (GAPS S286). A plugin named, the bytes and verify: as the plugin wrote it.
                        var chain = !pick.ByPath && pick.IsWinner ? engine.PartialWinner(pick.Ref) : null;
                        bool asGame = chain is { Why: null } && ask.Plugin == null && view is "card" or "json" or "fields";
                        if (asGame) foreach (var u in chain!.Under) unders.Add(engine.Sessions.Use(engine.Index.Plugins[u.Plugin].Name));
                        var rec = asGame ? engine.LoadAsGame(pick.Ref, chain) : engine.Load(pick.Ref);
                        if (rec.NotLaid != null) { chain = rec.NotLaid; asGame = false; }   // (as written, and the note says why)
                        string typeLine = $"{info.Signature} {rec.Type} in {info.Plugin}{(info.IsOverride ? " (an override)" : " (its own record)")}{(info.Parent == null ? "" : ", inside " + engine.Label(info.Parent))}, at 0x{info.Offset:X}, {info.Size.ToString("N0", CultureInfo.InvariantCulture)} bytes{((info.Flags & RawRecord.CompressedFlag) != 0 ? ", compressed" : "")}{StoredForm(engine, pick)}";
                        lines.Add(ProblemNotes.Label(info)); lines.Add(typeLine); lines.Add(readFrom);
                        head = 3;
                        if (asGame)
                        {
                            if (info.EditorId != rec.Record.EditorID && rec.Record.EditorID is { Length: > 0 } named) lines[0] = $"{named} ({info.FormKey})";   // (left to the version under it)
                            lines[2] += $" Shown laid together: {PartialForms.Say(engine.Index, chain!)}.";
                            answer.Note($"The version that wins is a partial form (header flag 0x4000): it holds only what {pick.Plugin.Name} changes. It is shown laid over the version before it in the load order. {PartialForms.GameTakes(info.Signature)} What {pick.Plugin.Name} holds itself: record {info.FormKey} --plugin \"{pick.Plugin.Name}\" (plugin: \"{pick.Plugin.Name}\").");
                        }
                        else if (Mutagen.Bethesda.Plugins.Records.PartialFormMixIn.IsPartialForm(rec.Record)) answer.Note(PartialNote(eng, pick, chain));
                        if (view is "card" or "json" or "fields") foreach (var n in GameHas.Notes(pick.Ix, pick.Ref, winner: !pick.ByPath && pick.IsWinner && ask.Plugin == null)) answer.Note(n);
                        switch (view)
                        {
                            case "card":
                                {
                                    var json = engine.Json(rec);
                                    var card = engine.Card(rec, json, withDefaults: true);
                                    foreach (var n in card.Notes) answer.Note(n);
                                    foreach (var n in engine.TextNotes(rec, new JsonNode?[] { json })) answer.Note(n);
                                    card.Notes.Clear();
                                    // The outline (GAPS S192): the record's own fields, and each list or object under them open
                                    // when it is short, closed to a line when it is long. The full view opens them all: every
                                    // item of every list, the answer cut by size, with a cursor, not by a count of items
                                    var closed = new List<string>();
                                    lines.AddRange(Split(card.ToText(int.MaxValue, 64, full ? int.MaxValue : Card.OutlineLines, closed)).Skip(2));
                                    if (closed.Count > 0)
                                        answer.Note($"The card is an outline: {(closed.Count == 1 ? "1 long list or object is" : $"{closed.Count:N0} long lists or objects are")} closed, each to a line that says how many lines it holds. The fields view opens one ({(answer.AsTool ? $"fields: \"{closed[0]}\"" : $"--fields {closed[0]}")}); the full view gives the whole card ({(answer.AsTool ? "view: \"full\"" : "--view full")}).");
                                    if (rec.Children > 0) answer.Note($"{rec.Children:N0} record(s) sit inside this one. Each is shown as \"→ EditorID (FormID:plugin)\" and is a record of its own: ask for it by its FormKey.");
                                    break;
                                }
                            case "json":
                                {
                                    var json = engine.Json(rec);
                                    // (a plugin that isn't localized but ships strings tables: what they hold, GAPS S190)
                                    engine.AddTables(rec, json);
                                    lines.AddRange(Split(json.ToJsonString(Pretty)));
                                    foreach (var n in engine.TextNotes(rec, new JsonNode?[] { json })) answer.Note(n);
                                    if (rec.Children > 0) answer.Note($"{rec.Children:N0} record(s) sit inside this one. Each is a {{\"$Child\": \"FormID:plugin\"}} marker here and a record of its own: ask for it by its FormKey.");
                                    break;
                                }
                            case "fields":
                                {
                                    var values = engine.Fields(rec, fields);
                                    foreach (var v in values)
                                        foreach (var l in Split(v.ToText())) lines.Add("  " + l);
                                    foreach (var n in engine.TextNotes(rec, values.Select(v => v.Json))) answer.Note(n);
                                    break;
                                }
                            case "evidence":
                                foreach (var f in fields)
                                    lines.AddRange(Split(engine.Evidence(rec, f).ToText()));
                                foreach (var n in engine.TextNotes(rec, engine.Fields(rec, fields).Select(v => v.Json))) answer.Note(n);
                                break;
                            case "verify":
                                {
                                    var v = engine.Verify(new[] { pick.Ref })[0];
                                    lines.AddRange(Split(v.ToText()).Select(l => "  " + l));
                                    if (!v.Equal) answer.Note("The record's JSON doesn't write back to the file's bytes: something of the record isn't in its JSON, or Mutagen writes it differently. The first difference is above.");
                                    break;
                                }
                        }
                        answer.Read($"1 {info.Signature} of {pick.Plugin.Name}{(rec.Route == ReadRoute.Direct ? justOpened ? $" (from its own bytes; {pick.Plugin.Name} was opened for it)" : " (from its own bytes)" : justOpened ? $" ({pick.Plugin.Name} was opened for it)" : "")}");
                    }
                    // A plugin that changed while it was read makes the answer untrustworthy: the command fails
                    engine.Sessions.Confirm(use);
                    foreach (var u in unders) engine.Sessions.Confirm(u);
                }
                finally { engine.AllowHeavy = wasHeavy; }

                if (offset > 0 && offset >= lines.Count - head)
                {
                    answer.Fail($"the cursor points past the end ({lines.Count - head:N0} lines)", "leave the cursor out to start over", 2);
                    return;
                }
                answer.Lines(lines, head, offset, maxChars, next => Cursors.Make(next, question));
                Sources(eng, pick, answer, withLoadOrder: ask.Plugin == null);
                return;
            }
        }

        static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>For the card's type line: how the record's own FormID is stored, where the form can vary (GAPS S39):
        /// an own record of a Small or Medium plugin (the full index or the size's form), or an own record of a Full plugin
        /// stored in the Small or Medium form. Nothing for an override or a Full plugin's full index.</summary>
        static string StoredForm(RecordEngine engine, Picked pick)
        {
            var info = pick.Info;
            if (info.IsOverride || info.Unresolved) return "";
            var style = pick.Plugin.Header?.Style ?? MasterStyle.Full;
            Span<byte> b = stackalloc byte[4];
            engine.Sessions.Get(info.Plugin).ReadAt(info.Offset + 12, b);
            uint raw = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b);
            var form = FormIdForms.FormOf(raw);
            if (style == MasterStyle.Full && form == BethAgent.Records.StoredForm.FullIndex) return "";
            return $", its FormID stored as {raw:X8} ({FormIdForms.Name(form)}{(FormIdForms.Allowed(form, style) ? "" : $", which a {style} plugin's header doesn't give")})";
        }

        /// <summary>The group right after a record whose label is the record's FormID (a cell's, world's or topic's
        /// children group, empty ones too; GAPS S237): its type, size and place in the file; null when there is none.</summary>
        static (int Type, uint Size, long At)? ChildrenGroup(string path, long offset)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                const int size = GameInfo.HeaderLength; // (a record's header and a group's are as long as each other: 20 bytes in Oblivion)
                Span<byte> head = stackalloc byte[size];
                fs.Position = offset;
                if (fs.Read(head) != size) return null;
                uint formId = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[12..]);
                long at = offset + size + System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
                fs.Position = at;
                if (fs.Read(head) != size || !head[..4].SequenceEqual("GRUP"u8)) return null;
                int type = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(head[12..]);
                if (type is not (1 or 6 or 7 or 10) || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[8..]) != formId) return null;
                return (type, System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[4..]), at);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static IEnumerable<string> Split(string text) => text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

        /// <summary>Which plugin's version was read, and why that one.</summary>
        internal static string ReadFrom(EngineIndex eng, Picked pick)
        {
            var main = eng.Index;
            string line = $"Read from {pick.Plugin.Name}: {pick.Why}.";
            if (pick.Versions is { } v && (v.Holders.Count > 1 || pick.ByPath))
            {
                line += $" Held by (winner first): {HeldBy(main, v)}.";
                if (!pick.ByPath && !pick.IsWinner && v.Winner >= 0) line += $" The game uses the version in {main.Plugins[v.Holders[v.Winner].Plugin].Name}.";
            }
            if (!pick.ByPath && !pick.Plugin.Order.Enabled) line += $" {pick.Plugin.Name} isn't in the load order: the game doesn't load it.";
            return line;
        }

        internal static string HeldBy(HeaderIndex main, RecordVersions v, int most = 8)
        {
            var order = new List<int>();
            if (v.Winner >= 0) order.Add(v.Winner);
            for (int i = v.Holders.Count - 1; i >= 0; i--) if (i != v.Winner && main.Plugins[v.Holders[i].Plugin].Order.Enabled) order.Add(i);
            for (int i = 0; i < v.Holders.Count; i++) if (!main.Plugins[v.Holders[i].Plugin].Order.Enabled) order.Add(i);
            var names = order.Take(most).Select(i => main.Plugins[v.Holders[i].Plugin] is var p && !p.Order.Enabled ? p.Name + " (not loaded)" : p.LeftOutShort != null ? p.Name + $" ({p.LeftOutShort}, left out)" : p.Name).ToList();
            if (order.Count > most) names.Add($"+{order.Count - most} more");
            return (v.Winner < 0 ? FindTool.NoWinner(main, v) : "") + string.Join(" > ", names);
        }

        static void Sources(EngineIndex eng, Picked pick, EngineAnswer answer, bool withLoadOrder)
        {
            answer.Source(EngineIndex.Source(pick.Plugin, pick.ByPath ? pick.Plugin.Path : null));
            if (withLoadOrder && !pick.ByPath) answer.Source(eng.LoadOrderSource());
        }

        /// <summary>What a partial form means where it is shown as its plugin wrote it, with the version under it (GAPS S279, S286).</summary>
        /// <param name="chain">Of the version that wins: what lies under it.</param>
        static string PartialNote(EngineIndex eng, Picked pick, PartialChain? chain)
        {
            string says = $"{pick.Plugin.Name}'s version is a partial form (header flag 0x4000): it holds only what that plugin changes, and every other field is that of the version before it. Shown as written: what it leaves out isn't there, or reads as a default.";
            if (chain is { Why: { } why }) return says + $" It can't be laid over anything here: {why}.";
            if (chain != null) return says + $" Laid together: {PartialForms.Say(eng.Index, chain)}. record {pick.Info.FormKey} with no plugin named shows that.";
            string? under = null;
            if (pick.Versions is { } v)
            {
                int rank = pick.ByPath || !pick.Plugin.Order.Enabled ? int.MaxValue : pick.Plugin.Order.Position;
                // (the last one that is a whole record: one under this may be a partial form too)
                under = v.Holders.Where(h => (eng.Index.Plugins[h.Plugin].Segment![h.Entry].Flags & PartialForms.Flag) == 0).Select(h => eng.Index.Plugins[h.Plugin]).Where(p => p.InPlay && p.Order.Position < rank && p.Name != pick.Plugin.Name).OrderBy(p => p.Order.Position).LastOrDefault()?.Name;
            }
            return says + (under == null ? "" : $" The last whole version before it is {under}'s: record {pick.Info.FormKey} --plugin \"{under}\" (plugin: \"{under}\").");
        }

        /// <summary>What the game has of a record it doesn't take whole from the last plugin (GAPS S292).</summary>
        static void GameView(EngineIndex eng, RecordRef r, EngineAnswer answer, int offset, int maxChars, string question)
        {
            var info = eng.Index.Describe(r);
            string type = $"{SchemaTypes.Default.Label(info.Signature)}";
            var view = GameHas.View(eng.Index, r, key => eng.Index.Versions(key) is { } v ? ProblemNotes.Label(eng.Index.Describe(v.Winner >= 0 ? v.Holders[v.Winner] : v.Holders[0])) : key);
            if (view is not { } has)
            {
                answer.Fail($"nothing is known that the game takes for a {type} from elsewhere than the version that wins", $"the card view shows that version (record {info.FormKey}); versions lists the plugins that hold it", 2);
                return;
            }
            var lines = new List<string> { ProblemNotes.Label(info) };
            lines.AddRange(has.Head);
            int head = lines.Count;
            lines.AddRange(has.Rows);
            if (offset > 0 && offset >= lines.Count - head) { answer.Fail($"the cursor points past the end ({lines.Count - head:N0} lines)", "leave the cursor out to start over", 2); return; }
            answer.Lines(lines, head, offset, maxChars, next => Cursors.Make(next, question));
        }

        // ---------------------------------------------------------------- Versions
        /// <summary>Every plugin that holds the record, in load order, the winner marked. From the header index: no record is read.</summary>
        static void VersionsView(EngineIndex eng, Picked pick, EngineAnswer answer, SchemaTypes schema, int offset, int maxChars, string question)
        {
            var main = eng.Index;
            var lines = new List<string>();
            var v = pick.Versions;
            string label = ProblemNotes.Label(pick.Versions is { } vv && !pick.ByPath ? main.Describe(vv.Winner >= 0 ? vv.Holders[vv.Winner] : vv.Holders[0]) : pick.Info);
            int holders = (v?.Holders.Count ?? 0) + (pick.ByPath ? 1 : 0);
            string winner = v == null ? "" : v.Winner >= 0 ? $" The game uses the version in {main.Plugins[v.Holders[v.Winner].Plugin].Name}." : " No loaded plugin holds it, so the game doesn't have it.";
            lines.Add($"{label} is held by {holders:N0} plugin{(holders == 1 ? "" : "s")}.{winner}");
            lines.Add("| Order | Plugin | Slot | Wins | EditorID there | Type | Bytes | Notes |");
            lines.Add("| :--- | :--- | :--- | :--- | :--- | :--- | ---: | :--- |");
            string? baseSig = null;
            void Row(HeaderIndex ix, RecordRef r, bool wins, bool byPath)
            {
                var p = ix.Plugins[r.Plugin];
                var d = ix.Describe(r);
                var notes = new List<string>();
                if (byPath) notes.Add("the file you named, outside Data: not part of the load order");
                else if (!p.Order.Enabled) notes.Add("not loaded");
                else if (p.LeftOutShort != null) notes.Add($"{p.LeftOutShort}: left out of queries and of the winners");
                notes.Add(d.IsOverride ? "an override" : "its own record");
                if (ix.WrittenId(r) is { } written) notes.Add($"written as {written:X6} in the file: the game reads {d.FormKey[..6]}, since a light or Medium master's IDs are cut to its size");
                if (baseSig != null && d.Signature != baseSig) notes.Add($"a different type than its base ({baseSig}): built for an older version of a master");
                if (!d.IsOverride) baseSig ??= d.Signature;
                if ((d.Flags & 0x20) != 0) notes.Add("marked deleted");
                lines.Add($"| {(byPath || p.Order.Position < 0 ? "" : p.Order.Position.ToString(CultureInfo.InvariantCulture))} | {p.Name} | {(byPath ? "" : p.Order.Enabled ? p.Order.Slot : "")} | {(wins ? "yes" : "")} | {d.EditorId ?? "[no EditorID]"} | {schema.Label(d.Signature)} | {d.Size.ToString("N0", CultureInfo.InvariantCulture)} | {string.Join("; ", notes)} |");
            }
            if (v != null)
            {
                // The base first, so that an override of another type can be told
                var own = v.Holders.FirstOrDefault(h => main.Plugins[h.Plugin].Name.Equals(pick.Owner, StringComparison.OrdinalIgnoreCase), new RecordRef(-1, -1));
                if (own.Plugin >= 0) baseSig = main.Describe(own).Signature;
                for (int i = 0; i < v.Holders.Count; i++) Row(main, v.Holders[i], i == v.Winner, false);
            }
            if (pick.ByPath) Row(pick.Ix, pick.Ref, false, true);
            answer.Lines(lines, 3, offset, maxChars, next => Cursors.Make(next, question), "rows");
            answer.Note("The rows are in load order: the first loads first, the last loaded wins. For what each version changes against the one before it, use compare with kind versions (beth_compare kind: \"versions\"); record with plugin reads one version.");
            answer.Read($"the header index of {main.Plugins.Count:N0} plugins (checked in {eng.Last.Ms:N0} ms)");
        }
    }
}
