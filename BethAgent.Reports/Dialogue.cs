// dialogue: what do this quest's (or one topic's) characters say? Topics and their lines with the speaker, the text
// in the chosen language, the conditions, and what a line starts: a scene, a quest stage, a speech challenge.
// Topics and lines are found through the header index (a topic's parent is its quest, a line's parent its topic),
// in every loaded plugin, each read from the version that wins in the load order; or in one plugin when asked.
// Not every game's topics sit in their quest: Skyrim's stand in a group of their own and name it (QNAM), and in the older
// games each line names its quest (QSTI).
using System.Text.Json.Nodes;
using BethAgent.Compare;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

using static ReportAnswer;

public sealed class DialogueOptions
{
    /// <summary>Read the dialogue from this plugin only (a name in Data, or a file's path).</summary>
    public string? In { get; init; }
    /// <summary>The language of the texts. Null: the session's.</summary>
    public string? Language { get; init; }
}

public sealed class DialogueLine
{
    public required string FormKey { get; init; }
    public required string Label { get; init; }
    /// <summary>The plugin this version of the line was read from.</summary>
    public required string Plugin { get; init; }
    /// <summary>Who says it (EditorID (FormID:plugin)), and where that comes from: "Speaker" (the line's own field),
    /// "GetIsID" or "GetIsVoiceType" (a condition of the line that must be true of the one who speaks), or "its group" (the
    /// line it is grouped under). Several joined with "or" where the conditions allow several (GAPS S279).</summary>
    public string? Speaker { get; set; }
    /// <summary>The speaker's FormKey (the first, of several).</summary>
    public string? SpeakerKey { get; set; }
    public string? SpeakerFrom { get; set; }
    /// <summary>Every speaker the line names, as EditorID (FormID:plugin).</summary>
    public List<string> Speakers { get; } = new();
    /// <summary>The conditions the speaker was taken from: a whole run of OR.</summary>
    public List<ConditionInfo> SpeakerConditions { get; } = new();
    /// <summary>The line's responses, in order, in the chosen language. Empty texts are left out.</summary>
    public List<string> Texts { get; } = new();
    /// <summary>The line whose responses this line shares (SharedDialog; Skyrim's ResponseData), as a label and as a FormKey.</summary>
    public string? SharedFrom { get; set; }
    public string? SharedKey { get; set; }
    /// <summary>True when the texts are the shared line's (this line has none of its own).</summary>
    public bool TextsShared { get; set; }
    /// <summary>The line this one is grouped under (DialogGroup): its speaker and conditions hold for this line too.</summary>
    public string? GroupKey { get; set; }
    /// <summary>The text the player picks, when the line has one.</summary>
    public string? Prompt { get; set; }
    public List<ConditionInfo> Conditions { get; set; } = new();
    public string? StartsScene { get; set; }
    public string? StartsSceneKey { get; set; }
    public string? ScenePhase { get; set; }
    /// <summary>The quest stage the line sets when it begins and when it ends. Null: none.</summary>
    public int? StageOnBegin { get; set; }
    public int? StageOnEnd { get; set; }
    public string? SpeechChallenge { get; set; }
    public string? SpeechChallengeKey { get; set; }
    /// <summary>Set when the topic's list names the line but no plugin read holds it.</summary>
    public bool Missing { get; init; }

    /// <summary>The conditions that aren't the ones the speaker was taken from: a GetIsID that says who doesn't speak, or that
    /// runs on another than the subject, is one of these (GAPS S279).</summary>
    public IEnumerable<ConditionInfo> ShownConditions => Conditions.Where(c => !SpeakerConditions.Contains(c));

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["record"] = Label, ["formKey"] = FormKey, ["readFrom"] = Plugin };
        if (Missing) { o["missing"] = true; return o; }
        if (Speaker != null) { o["speaker"] = Speaker; o["speakerFrom"] = SpeakerFrom; }
        if (Speakers.Count > 1) o["speakers"] = new JsonArray(Speakers.Select(s => (JsonNode)s).ToArray());
        if (GroupKey != null) o["group"] = GroupKey;
        if (TextsShared) o["textsAreTheSharedLines"] = true;
        if (Prompt != null) o["prompt"] = Prompt;
        o["texts"] = new JsonArray(Texts.Select(t => (JsonNode)t).ToArray());
        if (SharedFrom != null) o["sharesLinesOf"] = SharedFrom;
        if (Conditions.Count > 0) o["conditions"] = new JsonArray(Conditions.Select(c => (JsonNode)c.ToJson()).ToArray());
        if (StartsScene != null) o["startsScene"] = StartsScene;
        if (ScenePhase != null) o["scenePhase"] = ScenePhase;
        if (StageOnBegin != null) o["setsQuestStageOnBegin"] = StageOnBegin;
        if (StageOnEnd != null) o["setsQuestStageOnEnd"] = StageOnEnd;
        if (SpeechChallenge != null) o["speechChallenge"] = SpeechChallenge;
        return o;
    }

    public string Line()
    {
        string key = $"[{FormKey}]";
        if (Missing) return $"  - {key}: the topic's list names it, but no plugin read holds it";
        var parts = new List<string>();
        string said = Texts.Count == 0 ? "(no text)" : string.Join(" ", Texts.Select(t => $"\"{t}\""));
        parts.Add((Speaker != null ? Speaker + ": " : "") + (Prompt != null ? $"[player: \"{Prompt}\"] " : "") + said);
        if (SharedFrom != null) parts.Add($"shares the lines of {SharedFrom}");
        var conds = ShownConditions.ToList();
        if (conds.Count > 0) parts.Add("if " + ConditionReader.Text(conds));
        if (StartsScene != null) parts.Add($"starts scene {StartsScene}{(ScenePhase != null ? $" at phase \"{ScenePhase}\"" : "")}");
        if (StageOnBegin != null) parts.Add($"sets quest stage {StageOnBegin} when it begins");
        if (StageOnEnd != null) parts.Add($"sets quest stage {StageOnEnd}");
        if (SpeechChallenge != null) parts.Add($"speech challenge {SpeechChallenge}");
        return $"  - {string.Join("; ", parts)}   {key}";
    }
}

public sealed class DialogueTopic
{
    public required string FormKey { get; init; }
    public required string Label { get; init; }
    public required string Plugin { get; init; }
    public string Category { get; init; } = "";
    public string Subtype { get; init; } = "";
    public double Priority { get; init; } = 50;
    public string? Quest { get; init; }
    /// <summary>True when the version read is a partial form: it holds some of its fields only, and the rest read as their defaults here.</summary>
    public bool Partial { get; init; }
    /// <summary>The version that wins is a partial form, and the topic is shown as the game has it: "A.esp's partial form over B.esm's version" (GAPS S286).</summary>
    public string? Merged { get; init; }
    /// <summary>The version that wins is a partial form that couldn't be laid over the version under it: says so, and why.</summary>
    public string? NotLaid { get; init; }
    /// <summary>The plugin with the version under a partial form, whose values the game keeps for the fields it leaves out.</summary>
    public string? Under { get; init; }
    public List<DialogueLine> Lines { get; } = new();
    public string Group => Subtype.Length == 0 && GameInfo.ScriptsInRecords ? Category : $"{Category} / {Subtype}";

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["record"] = Label, ["formKey"] = FormKey, ["readFrom"] = Plugin, ["category"] = Category, ["subtype"] = Subtype, ["priority"] = Priority };
        if (Partial) { o["partialForm"] = true; o["versionUnderIt"] = Under; }
        if (Merged != null) o["asTheGameHasIt"] = Merged;
        if (NotLaid != null) o["notLaid"] = NotLaid;
        o["lines"] = new JsonArray(Lines.Select(l => (JsonNode)l.ToJson()).ToArray());
        return o;
    }
}

public sealed class DialogueAnswer : ReportAnswer
{
    public override string Kind => "dialogue";
    /// <summary>The quest or topic asked for.</summary>
    public required string Target { get; init; }
    public required string TargetFormKey { get; init; }
    public required string TargetSignature { get; init; }
    public string? In { get; init; }
    public string Language { get; init; } = "English";
    /// <summary>The plugins that were looked through for topics and lines.</summary>
    public List<string> Searched { get; } = new();
    public List<DialogueTopic> Topics { get; } = new();
    public int LineCount => Topics.Sum(t => t.Lines.Count(l => !l.Missing));
    public int Missing => Topics.Sum(t => t.Lines.Count(l => l.Missing));

    protected override void Fill(JsonObject json)
    {
        json["target"] = Target; json["formKey"] = TargetFormKey; json["signature"] = TargetSignature; json["language"] = Language;
        if (In != null) json["in"] = In;
        json["searched"] = new JsonArray(Searched.Select(s => (JsonNode)s).ToArray());
        json["counts"] = new JsonObject { ["topics"] = Topics.Count, ["lines"] = LineCount, ["linesNotFound"] = Missing };
        json["topics"] = new JsonArray(Topics.Select(t => (JsonNode)t.ToJson()).ToArray());
    }

    protected override void Render(ReportBody body, ReportTextOptions o)
    {
        body.RowNoun = "lines";
        body.Head.Add($"Dialogue of {Target} {TargetSignature}, {(In != null ? $"as {In} holds it" : "each topic and line from the version that wins in the load order")}, texts in {Language}:");
        body.Head.Add($"{Plural(Topics.Count, "topic")}, {Plural(LineCount, "line")}" + (Missing > 0 ? $", {N(Missing)} named by a topic but not found" : "") + ".");
        foreach (var group in Topics.GroupBy(t => t.Group).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            body.Rows.Add($"{group.Key} ({Plural(group.Count(), "topic")}):");
            foreach (var t in group)
            {
                body.Rows.Add($" {t.Label}{(t.Priority != 50 ? $" (priority {t.Priority:0.##})" : "")}{((t.Merged ?? t.NotLaid) is { } said ? $" ({said})" : t.Partial ? $" (a partial form of {t.Plugin}{(t.Under != null ? $" over {t.Under}" : "")}: see the notes)" : "")}{(t.Lines.Count == 0 ? ": no lines" : ":")}");
                foreach (var l in t.Lines) body.Rows.Add(l.Line());
            }
        }
        if (Topics.Count == 0)
            body.Empty = TargetSignature == "QUST"
                ? $"No dialogue topic belongs to this quest in {(In ?? $"the {N(Searched.Count)} loaded plugins that hold dialogue and know the quest's plugin")}." + (In != null ? " Another plugin may hold them: leave the plugin out, or name another." : "")
                : "The topic wasn't read.";
    }
}

public sealed class DialogueReport
{
    readonly ReportSession _s;

    /// <summary>The games whose topics stand in groups of their own and belong to quests only by their lines.</summary>
    static readonly bool TopicsStandAlone = GameInfo.Short == "Fallout3" || GameInfo.Short == "Oblivion";
    /// <summary>Skyrim: its topics stand in a group of their own too, and each names its quest (QNAM).</summary>
    static readonly bool TopicsNameTheirQuest = GameInfo.Short == "Skyrim";
    static readonly string TopicKind = GameInfo.Short == "Fallout3" ? "Type" : GameInfo.Short == "Oblivion" ? "DialogType" : "Category";

    public DialogueReport(ReportSession session) { _s = session; }

    /// <summary>The DIAL and INFO records of one plugin, by the record they sit in.</summary>
    sealed class Children
    {
        public required Hit Plugin;
        public Dictionary<string, List<int>> ByParent = new(StringComparer.OrdinalIgnoreCase);
    }

    static string Key(Segment seg, int owner, uint id) => $"{id:X6}:{seg.Names[owner]}";

    static bool HoldsDialogue(IndexedPlugin p) => p.Segment!.Signatures.Any(x => x.Signature is "DIAL" or "INFO" && x.Count > 0);

    static Children ChildrenOf(RecordEngine engine, IndexedPlugin p)
    {
        var c = new Children { Plugin = new Hit(engine, new RecordRef(p.Id, 0)) };
        var seg = p.Segment!;
        foreach (string sig in new[] { "DIAL", "INFO" })
            foreach (int i in seg.EntriesOf(sig))
            {
                if (!seg.TryGetParent(seg[i], out int po, out uint pl)) continue;
                string parent = Key(seg, po, pl);
                (c.ByParent.TryGetValue(parent, out var l) ? l : c.ByParent[parent] = new()).Add(i);
            }
        return c;
    }

    /// <summary>The topics of one plugin that name this quest (QNAM), as the file writes them, by their FormKeys.</summary>
    IEnumerable<string> TopicsNaming(ReadScope scope, IndexedPlugin p, string quest)
    {
        var seg = p.Segment!;
        var ids = p.FormIds;
        scope.TouchBytes(p);
        using var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        foreach (int i in seg.EntriesOf("DIAL"))
        {
            if (i >= seg.FirstUnresolved) continue;
            var raw = RawRecord.Read(file, seg[i].Offset);
            var sub = raw.Subrecords.FirstOrDefault(s => s.Signature == "QNAM" && s.Length == 4);
            if (sub.Signature == null || !ids.TryResolve(BitConverter.ToUInt32(raw.Content(sub)), out string qp, out uint qid)) continue;
            if (_s.Seen($"{qid:X6}:{qp}").Equals(quest, StringComparison.OrdinalIgnoreCase)) yield return Key(seg, seg[i].Owner, seg[i].LocalId);
        }
    }

    /// <summary>What a line says of who speaks it: the names, where they come from, and the conditions that named them.</summary>
    sealed record Who(List<string> Keys, string From, List<ConditionInfo> By);

    public DialogueAnswer Dialogue(string questOrTopic, DialogueOptions? options = null)
    {
        options ??= new DialogueOptions();
        string language = options.Language ?? _s.Language;
        return _s.Run(scope =>
        {
            PluginSide? side = options.In == null ? null : _s.Side(options.In);
            var target = _s.Resolve(questOrTopic, side, "quest or dialogue topic");
            var info = target.Info;
            if (info.Signature is not ("QUST" or "DIAL"))
                throw new ReportException($"{info.Label} is a {info.Signature}", "give a quest (QUST) or a dialogue topic (DIAL)");
            var label = side == null ? _s.Engine.Label : _s.Compare.Labeller(side);
            var conditions = new ConditionReader(_s, label);
            string targetKey = ReportSession.Canon(info.FormKey);
            HeaderIndex.TryParseFormKey(targetKey, out var targetOwner, out _);
            var answer = new DialogueAnswer { Target = info.Label, TargetFormKey = targetKey, TargetSignature = info.Signature, In = side?.Shown, Language = language };
            var used = new List<IndexedPlugin> { target.Plugin };

            // ---- the plugins to look through, and their topics and lines by parent
            var plugins = new List<(RecordEngine Engine, IndexedPlugin Plugin)>();
            if (side != null) plugins.Add((side.Engine, side.Plugin));
            else
                foreach (var p in _s.Index.Plugins.Where(p => p.InPlay && p.Segment != null).OrderBy(p => p.Order.Position))
                    if (p.Segment!.OwnerOf(targetOwner) >= 0 && HoldsDialogue(p)) plugins.Add((_s.Engine, p));
            // A record no loaded plugin holds: look where it is
            if (plugins.Count == 0) plugins.Add((target.Engine, target.Plugin));
            var children = new List<Children>();
            List<string>? questTopics = null;
            foreach (var (engine, p) in plugins)
            {
                answer.Searched.Add(p.Name);
                children.Add(ChildrenOf(engine, p));
            }

            Hit? Version(string formKey)
            {
                if (!HeaderIndex.TryParseFormKey(formKey, out var owner, out var id)) return null;
                if (side != null) return ReportSession.In(side.Engine, side.Name, owner, id);
                return _s.Winner(owner, id);
            }

            RecordView? Read(string formKey, out Hit hit)
            {
                hit = default;
                if (Version(formKey) is not { } h) return null;
                hit = h;
                if (!used.Contains(h.Plugin)) used.Add(h.Plugin);
                return _s.View(scope, h);
            }

            // The version under a partial form: the one before it in the load order; with one plugin asked for, the last of
            // its masters that holds the record (GAPS S279)
            string? Under(Hit h, string formKey)
            {
                if (!HeaderIndex.TryParseFormKey(formKey, out var owner, out var id)) return null;
                if (side != null) return _s.Seen(side, owner, id, mastersOnly: true)?.Plugin.Name;
                string? under = null;
                foreach (var r in _s.Index.Versions(owner, id)?.Holders ?? Array.Empty<RecordRef>())
                {
                    if (r == h.Ref) break;
                    if (_s.Index.Plugins[r.Plugin] is { InPlay: true } before) under = before.Name;
                }
                return under;
            }

            // The older games' topics stand on their own, and each line names its quest (QSTI): a topic holds lines of many
            // quests. The lines of the quest asked for, by their own bytes; null where the topics sit in their quest.
            HashSet<string>? ofQuest = null;
            if (TopicsStandAlone && info.Signature == "QUST")
            {
                ofQuest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var parents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in children)
                {
                    var seg = c.Plugin.Plugin.Segment!;
                    var file = c.Plugin.Engine.Sessions.Get(c.Plugin.Plugin.Name).File;
                    var ids = c.Plugin.Plugin.FormIds;
                    foreach (var (parent, list) in c.ByParent)
                        foreach (int i in list)
                        {
                            if (seg.SignatureOf(seg[i]) != "INFO") continue;
                            var raw = RawRecord.Read(file, seg[i].Offset);
                            var sub = raw.Subrecords.FirstOrDefault(s => s.Signature == "QSTI" && s.Length == 4);
                            if (sub.Signature == null || !ids.TryResolve(BitConverter.ToUInt32(raw.Content(sub)), out string qp, out uint qid)) continue;
                            if (!$"{qid:X6}:{qp}".Equals(targetKey, StringComparison.OrdinalIgnoreCase)) continue;
                            ofQuest.Add(Key(seg, seg[i].Owner, seg[i].LocalId)); parents.Add(parent);
                        }
                }
                questTopics = parents.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            }

            // Skyrim's topics name their quest themselves (GAPS S279). Every plugin's version that names it is a candidate; the
            // version read below decides, since a later plugin may have given the topic to another quest. A plugin that adds lines
            // to such a topic needn't know the quest's plugin: it is looked through as well.
            bool byLink = TopicsNameTheirQuest && info.Signature == "QUST";
            if (byLink)
            {
                var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in children) foreach (string key in TopicsNaming(scope, c.Plugin.Plugin, targetKey)) found.Add(key);
                questTopics = found.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                if (side == null && questTopics.Count > 0)
                {
                    var owners = questTopics.Select(k => k[(k.IndexOf(':') + 1)..]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    foreach (var p in _s.Index.Plugins.Where(p => p.InPlay && p.Segment != null).OrderBy(p => p.Order.Position))
                        if (!plugins.Any(x => x.Plugin == p) && owners.Any(o => p.Segment!.OwnerOf(o) >= 0) && HoldsDialogue(p))
                        {
                            plugins.Add((_s.Engine, p)); answer.Searched.Add(p.Name); children.Add(ChildrenOf(_s.Engine, p));
                        }
                }
            }

            // ---- the topics
            var topicKeys = new List<string>();
            if (info.Signature == "DIAL") topicKeys.Add(targetKey);
            else if (questTopics != null) topicKeys.AddRange(questTopics);
            else
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in children)
                    if (c.ByParent.TryGetValue(targetKey, out var list))
                        foreach (int i in list)
                        {
                            var seg = c.Plugin.Plugin.Segment!;
                            if (seg.SignatureOf(seg[i]) != "DIAL") continue;
                            string key = Key(seg, seg[i].Owner, seg[i].LocalId);
                            if (seen.Add(key)) topicKeys.Add(key);
                        }
                topicKeys.Sort(StringComparer.OrdinalIgnoreCase);
            }

            foreach (string topicKey in topicKeys)
            {
                var view = Read(topicKey, out var topicHit);
                if (view == null) continue;
                var json = view.Json;
                if (byLink && !(ReportSession.IsLink(json["Quest"], out var named) && _s.Seen(ReportSession.Canon(named)).Equals(targetKey, StringComparison.OrdinalIgnoreCase))) continue;
                bool partial = CompareSession.IsPartial(view);
                var topic = new DialogueTopic
                {
                    FormKey = ReportSession.Canon(topicKey), Label = label(ReportSession.Canon(topicKey)), Plugin = topicHit.Plugin.Name,
                    Category = ReportSession.Str(_s.Value(json, view.Type, TopicKind)) ?? "", Subtype = ReportSession.Str(_s.Value(json, view.Type, "Subtype")) ?? "",
                    Priority = _s.Value(json, view.Type, "Priority") is JsonValue pv && pv.TryGetValue<double>(out var pr) ? pr : 50,
                    Quest = ReportSession.IsLink(json["Quest"], out var qk) ? ReportSession.Canon(qk) : null,
                    Partial = partial, Under = partial ? Under(topicHit, topicKey) : null, Merged = view.Merged, NotLaid = view.NotLaid,
                };
                answer.Topics.Add(topic);

                // The lines: the topic's own list gives the order; lines the list doesn't name follow in file order
                var order = new List<string>(); var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in children)
                    if (c.ByParent.TryGetValue(topicKey, out var list))
                    {
                        var seg = c.Plugin.Plugin.Segment!;
                        foreach (int i in list) if (seg.SignatureOf(seg[i]) == "INFO") held.Add(Key(seg, seg[i].Owner, seg[i].LocalId));
                    }
                if (json["TopicInfoList"] is JsonArray infoList)
                    foreach (var x in infoList)
                        if (ReportSession.IsLink(x, out var ik) && have.Add(ik)) order.Add(ReportSession.Canon(ik));
                if ((json["Responses"] ?? json["Items"]) is JsonArray nested)
                    foreach (var x in nested)
                        if (RecordSplit.ChildOf(x) is string ck && have.Add(ck)) order.Add(ReportSession.Canon(ck));
                foreach (string k in held.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) if (have.Add(k)) order.Add(ReportSession.Canon(k));

                foreach (string lineKey in order)
                {
                    if (ofQuest != null && !ofQuest.Contains(lineKey)) continue;
                    // With one plugin asked for, a line that plugin doesn't hold isn't part of the answer's dialogue
                    var lv = (held.Contains(lineKey) || side == null) ? Read(lineKey, out _) : null;
                    if (lv == null || lv.Info.Signature != "INFO")
                    {
                        topic.Lines.Add(new DialogueLine { FormKey = lineKey, Label = label(lineKey), Plugin = "", Missing = true });
                        continue;
                    }
                    // (a line the winning version gives to another quest is that quest's)
                    if (ofQuest != null && !(ReportSession.IsLink(lv.Json["Quest"], out var lq) && _s.Seen(ReportSession.Canon(lq)).Equals(targetKey, StringComparison.OrdinalIgnoreCase))) continue;
                    topic.Lines.Add(Line(lv, lineKey, Version(lineKey)!.Value.Plugin.Name));
                }
            }

            DialogueLine Line(RecordView lv, string key, string plugin)
            {
                var d = lv.Json;
                var line = new DialogueLine { FormKey = key, Label = label(key), Plugin = plugin, Conditions = conditions.Read(d["Conditions"]) };
                Texts(d, line.Texts);
                if (ReportSession.Text(d["Prompt"], language) is { Length: > 0 } prompt) line.Prompt = prompt.Trim();
                if (ReportSession.IsLink(d["SharedDialog"] ?? d["ResponseData"], out var shared))
                {
                    string sk = ReportSession.Canon(shared);
                    line.SharedFrom = label(sk); line.SharedKey = sk;
                    // The shared line's texts are this line's texts
                    if (line.Texts.Count == 0 && Read(sk, out _) is { } sv) { Texts(sv.Json, line.Texts); line.TextsShared = line.Texts.Count > 0; }
                }
                var who = SpeakerOf(d, line.Conditions);
                if (ReportSession.IsLink(d["DialogGroup"], out var group))
                {
                    line.GroupKey = ReportSession.Canon(group);
                    // A line in a group with no speaker of its own is said by the group's speaker
                    if (who == null && Read(line.GroupKey, out _) is { } gv && SpeakerOf(gv.Json, conditions.Read(gv.Json["Conditions"])) is { } fromGroup)
                        who = new Who(fromGroup.Keys, "its group", new List<ConditionInfo>());
                }
                if (who != null)
                {
                    line.Speakers.AddRange(who.Keys.Select(label));
                    line.SpeakerKey = who.Keys[0]; line.Speaker = string.Join(" or ", line.Speakers); line.SpeakerFrom = who.From;
                    line.SpeakerConditions.AddRange(who.By);
                }
                if (ReportSession.IsLink(d["StartScene"], out var scene)) { line.StartsSceneKey = ReportSession.Canon(scene); line.StartsScene = label(line.StartsSceneKey); }
                if (ReportSession.Str(d["StartScenePhase"]) is { Length: > 0 } phase) line.ScenePhase = phase;
                if (d["SetParentQuestStage"] is JsonObject stage)
                {
                    // None is all bits set: -1 in Fallout 4, 65535 in Starfield, whose stages go past 32767 (GAPS S279)
                    if (stage["OnBegin"] is JsonValue b && b.TryGetValue<int>(out int onBegin) && onBegin is not (-1 or 65535)) line.StageOnBegin = onBegin;
                    if (stage["OnEnd"] is JsonValue e && e.TryGetValue<int>(out int onEnd) && onEnd is not (-1 or 65535)) line.StageOnEnd = onEnd;
                    // Left out is the default, 0: the stage the record names
                    if (!stage.ContainsKey("OnBegin")) line.StageOnBegin = 0;
                    if (!stage.ContainsKey("OnEnd")) line.StageOnEnd = 0;
                }
                if (ReportSession.IsLink(d["SpeechChallenge"], out var challenge)) { line.SpeechChallengeKey = ReportSession.Canon(challenge); line.SpeechChallenge = label(line.SpeechChallengeKey); }
                return line;
            }

            // Who says a line: its Speaker field, or the records its conditions ask the subject to be. Only a run of conditions that
            // must hold and that nothing but a GetIsID or GetIsVoiceType can make hold tells it: = 1 on the subject, each of the
            // run's when they are joined with OR. "= 0", another run-on or another function beside it in the run says something
            // else, and stays among the conditions shown (GAPS S279). An actor says more than a voice type.
            Who? SpeakerOf(JsonObject d, List<ConditionInfo> conds)
            {
                if (ReportSession.IsLink(d["Speaker"], out var speaker)) return new Who(new List<string> { ReportSession.Canon(speaker) }, "Speaker", new List<ConditionInfo>());
                var runs = ConditionReader.Runs(conds).Where(r => r.All(c => c.Function is "GetIsID" or "GetIsVoiceType" && c.OnSubject && c.AsksForYes && c.Parameters.Any(p => p.FormKey != null))).ToList();
                var by = runs.FirstOrDefault(r => r.All(c => c.Function == "GetIsID")) ?? runs.FirstOrDefault();
                return by == null ? null : new Who(by.Select(c => c.Parameters.First(p => p.FormKey != null).FormKey!).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), by[0].Function, by);
            }

            void Texts(JsonObject d, List<string> into)
            {
                if (d["Responses"] is not JsonArray responses) return;
                // A response's text is ResponseText in Starfield and the older games' Mutagen, Text in Skyrim's and Fallout 4's (GAPS S279)
                foreach (var r in responses.OfType<JsonObject>())
                    if (ReportSession.Text(r["ResponseText"] ?? r["Text"], language) is { } t && t.Trim().Length > 0) into.Add(t.Trim());
            }

            foreach (var p in used)
            {
                ReportSession.AddSource(answer, p, side != null && p == side.Plugin && !side.InData ? side.Path : null);
                ReportSession.AddProblemNotes(answer, p);
            }
            if (side == null) answer.Sources.Add(_s.Compare.LoadOrderLine());
            if (answer.Topics.Count(t => t.Merged != null) is > 0 and var merged)
                answer.Notes.Add($"{Plural(merged, "topic")} {(merged == 1 ? "is" : "are")} shown as the game has {(merged == 1 ? "it" : "them")}: the version that wins is a partial form (record flag 0x4000), which holds only what its plugin changes, laid over the version before it in the load order. The row says which; dialogue <topic> --in <plugin> shows one as its plugin wrote it.");
            var partials = answer.Topics.Where(t => t.Partial).ToList();
            if (partials.Count > 0)
                answer.Notes.Add($"{Plural(partials.Count, "topic")} {(partials.Count == 1 ? "was" : "were")} read from a partial form (record flag 0x4000): it holds only some of the topic's fields, and the game keeps the others from the version under it. " +
                    $"{(side != null ? $"This is {side.Name}'s version as it is written" : partials.Any(t => t.NotLaid != null) ? "They couldn't be laid over the version under them (the row says why)" : "Nothing was found that they could be laid over")}: the category, subtype and priority such a topic leaves out are shown as their defaults. The versions under them: " +
                    string.Join("; ", partials.Take(8).Select(t => $"{t.Label} of {t.Plugin} over {t.Under ?? "no other version"}")) + (partials.Count > 8 ? $"; and {N(partials.Count - 8)} more (each topic's own row says it)" : "") +
                    $". dialogue <topic> --in <plugin> reads that version.");
            if (answer.Missing > 0)
                answer.Notes.Add($"{Plural(answer.Missing, "line")} named by a topic's list {(side != null ? $"aren't in {side.Name}" : "aren't in any loaded plugin")}." + (side != null ? " Another plugin may hold them." : ""));
            answer.Read.Add($"{Plural(answer.Topics.Count, "topic")} and {Plural(answer.LineCount, "line")} from {Plural(used.Count, "plugin")} ({Plural(plugins.Count, "plugin")} looked through for topics)");
            return answer;
        });
    }
}
