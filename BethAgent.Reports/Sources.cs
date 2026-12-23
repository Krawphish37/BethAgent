// sources: how does the player get each item a plugin adds? From every item the links are followed backwards,
// through leveled lists, form lists and outfits, until they reach something the player meets: a quest (a stage
// reward, an alias, a script property), a recipe with its conditions and workbench, a vendor or container, a placed
// copy in a cell, an NPC, a creature. For each item the answer says whether any path ends at something the player can reach.
// "What points at this" comes from an IBackLinks (BackLinks.cs).
// "Yes" takes a source that shows it (GAPS S279): a recipe that makes the item at a bench, a stage's reward, an alias that
// creates it, a script that says player.AddItem, a merchant's chest, a copy, a container or a carrier placed in a cell that
// isn't a test cell. A link that only names the item (a script's property, a quest's list) is "unclear", with its record named.
// An actor that takes its items (or its death item) from a template doesn't have its own: they are no source (GAPS S282).
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BethAgent.Compare;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

using static ReportAnswer;

public sealed class SourcesOptions
{
    /// <summary>The record types that count as items (signatures). Null: weapons and armor.</summary>
    public IReadOnlyList<string>? Signatures { get; init; }
    /// <summary>Only this item (an EditorID or a FormKey).</summary>
    public string? Item { get; init; }
    /// <summary>More plugins whose records are searched for sources.</summary>
    public IReadOnlyList<string> With { get; init; } = Array.Empty<string>();
    /// <summary>Also search every loaded plugin that has the plugin as a master (its patches). On by default.</summary>
    public bool Dependents { get; init; } = true;
    /// <summary>How many lists deep the walk goes.</summary>
    public int Depth { get; init; } = 6;
    /// <summary>What answers "what points at this". Null: a search of the searched plugins' bytes for each record asked about (<see cref="ByteBackLinks"/>).</summary>
    public Func<ReadScope, IReadOnlyList<(RecordEngine Engine, IndexedPlugin Plugin)>, IBackLinks>? BackLinks { get; init; }
}

/// <summary>Can the player get at a source? Yes, no, or it can't be told from the records.</summary>
public enum Reach { No, Unclear, Yes }

public sealed class ItemSource
{
    /// <summary>Recipe, Quest, Vendor, Injected, Container, Placed, NPC, Creature, Script, Unused list, Other.</summary>
    public required string Kind { get; init; }
    public required string Text { get; init; }
    /// <summary>A shorter text for the compact answer, when the full one is long (a script that adds to dozens of lists).</summary>
    public string? Compact { get; init; }
    /// <summary>The record the source is (the recipe, the quest, the container; for a placed copy, the cell), as a FormKey.</summary>
    public string? Record { get; init; }
    /// <summary>The lists between the item and the source, from the item outward (the shortest route found).</summary>
    public List<string> Via { get; init; } = new();
    public List<string> ViaLabels { get; init; } = new();
    /// <summary>How many routes through different lists reach the same source.</summary>
    public int Routes { get; set; } = 1;
    public Reach Reach { get; init; }
    /// <summary>For a recipe: its conditions and workbench.</summary>
    public List<ConditionInfo>? Conditions { get; init; }
    public string? Workbench { get; init; }
    /// <summary>For a script that adds the item to lists: those lists (FormKeys).</summary>
    public List<string>? Targets { get; init; }
    /// <summary>For a quest stage reward: the stage.</summary>
    public int? Stage { get; init; }
    /// <summary>For a placed copy or a container: how many copies, and the cells.</summary>
    public int Count { get; init; }
    /// <summary>For a vendor, how it was found: "faction" (a faction's merchant container is a placed copy of the
    /// container), "merchant" (the same by the placed merchant's own container, in the games whose factions have none) or
    /// "editorId" (only an EditorID with "Vendor" in it; nothing names a chest of it).</summary>
    public string? FoundBy { get; init; }
    /// <summary>For a vendor found by its faction or its placed merchant: those and their chests.</summary>
    public List<VendorChest>? Vendors { get; init; }
    /// <summary>For a script that adds the item to lists, how that was told (<see cref="ListTargets.FoundBy"/>): "code"
    /// (its compiled code calls AddForm on the list with the item), "struct" or "name" (the older rules, when the code
    /// can't be read or shows no such call).</summary>
    public string? InjectorFoundBy { get; init; }

    public bool Gated => Conditions != null && Conditions.Any(c => c.Function != "GetLevel");

    /// <summary>What gates a recipe, as text: its conditions but the player's level. A level joined to another condition with OR
    /// is part of what that one asks, so a run of OR is left out only as a whole (GAPS S279).</summary>
    public string Gate => Conditions == null ? "" : ConditionReader.Text(ConditionReader.Runs(Conditions).Where(r => r.Any(c => c.Function != "GetLevel")).SelectMany(r => r).ToList());

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["kind"] = Kind, ["text"] = Text, ["reachable"] = Reach.ToString().ToLowerInvariant() };
        if (Record != null) o["formKey"] = Record;
        if (ViaLabels.Count > 0) o["via"] = new JsonArray(ViaLabels.Select(v => (JsonNode)v).ToArray());
        if (Routes > 1) o["routes"] = Routes;
        if (Workbench != null) o["workbench"] = Workbench;
        if (Conditions != null) o["conditions"] = new JsonArray(Conditions.Select(c => (JsonNode)c.ToJson()).ToArray());
        if (Stage != null) o["stage"] = Stage;
        if (Targets != null) o["addsTo"] = new JsonArray(Targets.Select(t => (JsonNode)t).ToArray());
        if (FoundBy != null) o["foundBy"] = FoundBy;
        if (InjectorFoundBy != null) o["injectorFoundBy"] = InjectorFoundBy;
        if (Vendors != null) o["vendors"] = new JsonArray(Vendors.Select(v => (JsonNode)v.ToJson()).ToArray());
        return o;
    }
}

public sealed class SourcedItem
{
    public required string FormKey { get; init; }
    public required string Label { get; init; }
    public string EditorId { get; init; } = "";
    public string Name { get; init; } = "";
    public required string Signature { get; init; }
    public required string Type { get; init; }
    /// <summary>NonPlayable, CantDrop, EmbeddedWeapon (what the item's own flags say), "race X" (an armor for another race than the human one).</summary>
    public List<string> Flags { get; init; } = new();
    public List<ItemSource> Sources { get; } = new();
    /// <summary>Records that only test for the item in a condition: not sources.</summary>
    public List<string> CheckedBy { get; } = new();

    /// <summary>Whether any path ends at something the player can reach.</summary>
    public Reach Reach => Sources.Count == 0 ? Reach.No : Sources.Max(s => s.Reach);

    internal static readonly string[] KindOrder = { "Recipe", "Quest", "Vendor", "Injected", "Container", "Placed", "NPC", "Creature", "Script", "Unused list", "Other" };

    /// <summary>The item's sources in a few words: Craftable (gated), Quest, Vendor, World loot, …</summary>
    public string Verdict
    {
        get
        {
            var kinds = Sources.Select(s => s.Kind).Distinct().OrderBy(k => Array.IndexOf(KindOrder, k)).ToList();
            var words = new List<string>();
            if (Flags.Contains("NonPlayable")) words.Add("Unplayable");
            foreach (var k in kinds)
                switch (k)
                {
                    case "Recipe": words.Add(Sources.Any(s => s.Kind == "Recipe" && s.Gated) ? "Craftable (gated)" : "Craftable"); break;
                    case "Quest": words.Add("Quest"); break;
                    case "Vendor": words.Add("Vendor"); break;
                    case "Injected": words.Add("Injected into lists"); break;
                    case "Container": case "Placed": if (!words.Contains("World loot")) words.Add("World loot"); break;
                    case "NPC": words.Add(Sources.Where(s => s.Kind == "NPC").All(s => s.Reach == Reach.No) ? "NPC skin" : "On NPCs"); break;
                    case "Creature": words.Add("On creatures"); break;
                    case "Script": words.Add("Script"); break;
                }
            string? race = Flags.FirstOrDefault(f => f.StartsWith("race ", StringComparison.Ordinal));
            if (race != null) words.Add(race);
            if (words.Count == 0 || words.All(w => w.StartsWith("race ", StringComparison.Ordinal)))
                words.Insert(0, Sources.Any(s => s.Kind == "Other") ? "Used by other records" : Sources.Any(s => s.Kind == "Unused list") ? "Unused list only" : "No source found");
            return string.Join(", ", words);
        }
    }

    /// <summary>What gates the item's recipes: their conditions other than the player's level.</summary>
    public string Gate => string.Join(" | ", Sources.Where(s => s.Kind == "Recipe" && s.Gated).Select(s => s.Gate).Distinct());

    public string ReachText => Reach switch { Reach.Yes => "yes", Reach.Unclear => "unclear", _ => "no" };

    public JsonObject ToJson() => new()
    {
        ["record"] = Label, ["formKey"] = FormKey, ["name"] = Name, ["signature"] = Signature, ["type"] = Type,
        ["flags"] = new JsonArray(Flags.Select(f => (JsonNode)f).ToArray()), ["verdict"] = Verdict, ["gate"] = Gate, ["reachable"] = ReachText,
        ["sources"] = new JsonArray(Sources.Select(s => (JsonNode)s.ToJson()).ToArray()),
        ["checkedBy"] = new JsonArray(CheckedBy.Select(c => (JsonNode)c).ToArray()),
    };
}

public sealed class SourcesAnswer : ReportAnswer
{
    public override string Kind => "sources";
    public required string Plugin { get; init; }
    public List<string> Searched { get; } = new();
    public IReadOnlyList<string> Signatures { get; init; } = Array.Empty<string>();
    public int Depth { get; init; }
    public string? ItemFilter { get; init; }
    /// <summary>How many records of the item types the plugin adds, before any filter.</summary>
    public int ItemsInPlugin { get; set; }
    public List<SourcedItem> Items { get; } = new();

    protected override void Fill(JsonObject json)
    {
        json["plugin"] = Plugin; json["searched"] = new JsonArray(Searched.Select(s => (JsonNode)s).ToArray());
        json["itemTypes"] = new JsonArray(Signatures.Select(s => (JsonNode)s).ToArray()); json["depth"] = Depth;
        json["counts"] = new JsonObject
        {
            ["items"] = Items.Count, ["reachable"] = Items.Count(i => i.Reach == Reach.Yes), ["unclear"] = Items.Count(i => i.Reach == Reach.Unclear), ["notReachable"] = Items.Count(i => i.Reach == Reach.No),
        };
        json["items"] = new JsonArray(Items.Select(i => (JsonNode)i.ToJson()).ToArray());
    }

    /// <summary>
    /// How many items have each verdict. An item's Verdict cell can hold several ("Quest, World loot"): it counts
    /// under each of them, so the numbers are the ones the rows show. A race the item is for isn't a verdict.
    /// </summary>
    string VerdictCounts()
    {
        if (Items.Count == 0) return "By verdict: none.";
        var words = Items.Select(i => i.Verdict.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(w => !w.StartsWith("race ", StringComparison.Ordinal)).Distinct().ToList()).ToList();
        var counts = words.SelectMany(w => w).GroupBy(w => w).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {N(g.Count())}");
        bool several = words.Any(w => w.Count > 1);
        return $"By verdict{(several ? " (an item with several counts under each)" : "")}: {string.Join(", ", counts)}.";
    }

    protected override void Render(ReportBody body, ReportTextOptions o)
    {
        body.RowNoun = "lines";
        body.Head.Add($"Sources of the items {Plugin} adds ({string.Join(", ", Signatures)}){(ItemFilter != null ? $", item \"{ItemFilter}\"" : "")}. Searched: {string.Join(", ", Searched.Take(12))}{(Searched.Count > 12 ? $", … {N(Searched.Count)} plugins" : "")}. Lists followed to depth {Depth}.");
        body.Head.Add($"{Plural(Items.Count, "item")}: the player can get {N(Items.Count(i => i.Reach == Reach.Yes))}, unclear for {N(Items.Count(i => i.Reach == Reach.Unclear))}, no path found for {N(Items.Count(i => i.Reach == Reach.No))}. {VerdictCounts()}");
        if (Items.Count == 0)
        {
            body.Empty = ItemsInPlugin == 0
                ? $"{Plugin} adds no record of the types {string.Join(", ", Signatures)} (its overrides of other plugins' items aren't its own items)."
                : $"{Plugin} adds {Plural(ItemsInPlugin, "such record")}, and none is \"{ItemFilter}\".";
            return;
        }
        body.Head.Add("| Item | Name | Type | Player can get it | Verdict | Gate |");
        body.Head.Add("| :--- | :--- | :--- | :--- | :--- | :--- |");
        int table = o.Detail ? Items.Count : Math.Min(Items.Count, 40);
        foreach (var i in Items.Take(table)) body.Head.Add($"| {Cell(i.Label)} | {Cell(i.Name.Length == 0 ? "(no name)" : i.Name)} | {i.Signature} | {i.ReachText} | {Cell(i.Verdict)} | {Cell(i.Gate)} |");
        if (table < Items.Count) body.Head.Add($"| … {N(Items.Count - table)} more items | | | | (the lines below and detail list them) | |");
        foreach (var i in Items)
        {
            body.Rows.Add($"{i.Label} {i.Signature}{(i.Name.Length > 0 ? $" \"{i.Name}\"" : "")}{(i.Flags.Count > 0 ? " · " + string.Join(" · ", i.Flags) : "")}: {i.Verdict}; the player can get it: {i.ReachText}");
            if (i.Sources.Count == 0) body.Rows.Add("  - No source found in the searched plugins.");
            foreach (var group in i.Sources.GroupBy(s => s.Kind).OrderBy(g => Array.IndexOf(SourcedItem.KindOrder, g.Key)))
            {
                var list = group.OrderBy(s => s.Via.Count).ThenBy(s => s.Text, StringComparer.OrdinalIgnoreCase).ToList();
                // Loot spread through shared lists reaches hundreds of NPCs and cells: those kinds fold into one line
                if (!o.Detail && list.Count > 5 && group.Key is "NPC" or "Creature" or "Placed" or "Container")
                {
                    body.Rows.Add($"  - {group.Key}: {N(list.Count)} sources, e.g. {string.Join("; ", list.Take(3).Select(s => s.Text))}");
                    continue;
                }
                foreach (var s in list)
                    body.Rows.Add($"  - {s.Kind}: {(o.Detail ? s.Text : s.Compact ?? s.Text)}{(s.ViaLabels.Count > 0 ? " · via " + string.Join(" → ", s.ViaLabels) : "")}{(s.Routes > 1 ? $" (+{s.Routes - 1} other route{(s.Routes > 2 ? "s" : "")})" : "")}");
            }
            foreach (var c in i.CheckedBy.Distinct()) body.Rows.Add($"  - Checked by (not a source): {c}");
        }
    }
}

public sealed partial class SourcesReport
{
    readonly ReportSession _s;

    public SourcesReport(ReportSession session) { _s = session; }

    /// <summary>The human race: an armor made for another race is flagged.</summary>
    const string HumanRace = GameInfo.HumanRace;
    /// <summary>Records that only pass an item along: the walk goes through them to whatever uses them.</summary>
    static readonly HashSet<string> Hops = new(StringComparer.Ordinal) { "LVLI", "FLST", "OTFT" };
    static readonly HashSet<string> PlacedSignatures = new(StringComparer.Ordinal) { "REFR", "ACHR", "ACRE" };
    /// <summary>What PlacedIn says for a placed copy whose cell the header index doesn't know.</summary>
    const string NoCell = "(no cell)";
    /// <summary>False for the games before Papyrus: a script's source is in the record that runs it, and factions name no chests.</summary>
    static readonly bool Papyrus = GameInfo.HasPapyrus;
    /// <summary>How a vendor was found, said on each vendor source.</summary>
    static readonly string FoundByLink = GameInfo.HasPapyrus ? "faction" : "merchant";
    static readonly string ByFaction = GameInfo.HasPapyrus ? "found by the faction's merchant container" : "found by the placed merchant's own container";
    static readonly string ByEditorId = GameInfo.HasPapyrus ? "found by its EditorID only (no faction of the searched plugins or their masters names a chest of it)"
        : "found by its EditorID only (no placed merchant of the searched plugins or their masters names a chest of it)";
    /// <summary>Skyrim's benches that improve an item the player has: their recipes "create" the item they are given (GAPS S279).</summary>
    static readonly HashSet<string> ImprovingBenches = new(StringComparer.OrdinalIgnoreCase) { "CraftingSmithingArmorTable", "CraftingSmithingSharpeningWheel" };

    [GeneratedRegex(@"^Stages\[(\d+)\]\..*\.Rewards\[\d+\]")] private static partial Regex StageReward();
    [GeneratedRegex(@"^Stages\[\d+\]")] private static partial Regex AtStage();
    /// <summary>
    /// A cell the makers tried things in, by its EditorID (GAPS S282; <see cref="TestCellRule"/> says it to the user). A prefix may
    /// stand first: letters and a number (DLC02TestWeap) or anything up to an underscore (MyMod_testroom), but not the number of a
    /// place (Fallout 4's DN084, Starfield's LC043, Vault92), where a Test... is a part of that place. Then comes Test or QA as a
    /// word of its own, with up to four small letters before it (TestEnchanted, zTestCell); or the same in small letters
    /// (testPhilBombs, zz_test01: only a's or z's before it, so that Contest and Latest aren't taken); or Test at the start of a
    /// longer word (testcell, Testrootcave, testist3) that isn't an English one (Testament, Testimony, Testing, Tester, ...); or QA.
    /// Besides: TestCell anywhere, and Oblivion's own TestingHall.
    /// </summary>
    [GeneratedRegex(@"^(?:(?!(?:DN|LC|Vault)\d)(?:[A-Za-z]{0,6}\d{1,3}|\w*_))?(?:(?:_*[a-z]{0,4}_*(?:Test|TEST|QA)|(?:a+|z+)?_*(?:test|qa))(?![a-z])|(?:a+|z+)?_*(?:Test|TEST|test)(?!ament|at(?:e|or)|e[dr]|icl|if[iy]|imon|ing|oster|udo|y(?![a-z]))[a-z]|_*QA)|Test_?[Cc]ell|^TestingHall$")]
    private static partial Regex TestCell();
    const string TestCellRule = "A cell is told apart as a test cell by its EditorID: Test or QA at its start (testcell, zTestCell, QASmoke) or after a prefix such as DLC02 or MyMod_, or TestCell anywhere in it. A longer English word (Testing, Testament, Contest) isn't taken for one, but Oblivion's TestingHall is.";

    /// <summary>What a record's own flags say of taking the item: NonPlayable, CantDrop, EmbeddedWeapon (a weapon that is part of
    /// its carrier). Each game has them in another field, and under one of a few names; Starfield's weapons have the first two as
    /// yes or no fields of their own (NonPlayable, CannotDrop: GAPS S282).</summary>
    static HashSet<string> Marks(JsonObject record)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        void Look(JsonObject o)
        {
            foreach (var (name, x) in o)
            {
                if (name.Contains("Flag", StringComparison.Ordinal) && x is JsonArray or JsonValue)
                {
                    foreach (string? flag in x is JsonArray names ? names.Select(ReportSession.Str).ToArray() : new[] { ReportSession.Str(x) })
                        if (flag is "NonPlayable" or "NotPlayable") found.Add("NonPlayable");
                        else if (flag is "CantDrop" or "CannotDrop") found.Add("CantDrop");
                        else if (flag == "EmbeddedWeapon") found.Add("EmbeddedWeapon");
                }
                else if (name is "NonPlayable" or "CannotDrop") { if (x is JsonValue v && v.TryGetValue<bool>(out bool yes) && yes) found.Add(name == "CannotDrop" ? "CantDrop" : name); }
                else if (x is JsonObject inner) Look(inner);
            }
        }
        Look(record);
        return found;
    }

    /// <summary>The place a link's path names in a record's JSON ("Aliases[3]"). The record itself for "", null where there is none.</summary>
    static JsonNode? At(JsonNode? node, string path)
    {
        foreach (string step in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            int b = step.IndexOf('[');
            if (node is not JsonObject o) return null;
            node = o[b < 0 ? step : step[..b]];
            for (; b >= 0; b = step.IndexOf('[', b + 1))
            {
                if (node is not JsonArray a || !int.TryParse(step.AsSpan(b + 1, step.IndexOf(']', b) - b - 1), out int i) || i < 0 || i >= a.Count) return null;
                node = a[i];
            }
        }
        return node;
    }

    /// <summary>True for a quest alias that is the player: forced to the player's reference, or the player's actor (the same IDs in
    /// every game that has aliases).</summary>
    static bool IsPlayer(JsonObject? alias) => alias != null
        && (ReportSession.IsLink(alias["ForcedReference"], out var reference) && ReportSession.Canon(reference).Equals("000014:" + GameInfo.MainPlugin, StringComparison.OrdinalIgnoreCase)
            || ReportSession.IsLink(alias["UniqueActor"], out var actor) && ReportSession.Canon(actor).Equals("000007:" + GameInfo.MainPlugin, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The line of a script kept in a record that gives the item to the player (player.AddItem Sword 1), for a link the script
    /// holds (its References list, which only says that the script names the record). Null when no line does.
    /// </summary>
    static string? GivesToPlayer(RecordView? view, string path, string editorId)
    {
        int at = path.LastIndexOf("References[", StringComparison.Ordinal);
        if (view == null || at < 0 || At(view.Json, path[..at]) is not JsonObject script || ReportSession.Str(script["SourceCode"]) is not { } source) return null;
        var gives = new Regex($@"\bplayer(?:ref)?\s*\.\s*additem(?:healthpercent)?[\s,(""]+{Regex.Escape(editorId)}(?!\w)", RegexOptions.IgnoreCase);
        foreach (string raw in source.Split('\n', '\r'))
        {
            // (what follows a semicolon is a comment)
            string line = raw.Split(';')[0].Trim();
            if (gives.IsMatch(line)) return line;
        }
        return null;
    }

    /// <param name="plugin">A plugin's name in Data, or a file's path.</param>
    public SourcesAnswer Sources(string plugin, SourcesOptions? options = null)
    {
        options ??= new SourcesOptions();
        int depth = options.Depth > 0 ? options.Depth : 6;
        return _s.Run(scope =>
        {
            var side = _s.Side(plugin);
            var p = side.Plugin;
            if (p.Segment == null) throw new ReportException($"{side.Shown} can't be read: {p.Problems.ReadError ?? "it has no header index"}", "give a plugin file");
            if (p.Problems.MissingMasters.Count > 0) throw new ReportException($"{side.Shown} can't be read: its master {string.Join(", ", p.Problems.MissingMasters)} isn't there", "put the master back, then run the command again");
            var seg = p.Segment;
            var sigs = (options.Signatures is { Count: > 0 } given ? given : new[] { "WEAP", "ARMO" }).Select(Signature).Distinct(StringComparer.Ordinal).ToList();
            var answer = new SourcesAnswer { Plugin = side.Shown, Signatures = sigs, Depth = depth, ItemFilter = options.Item };
            var label = _s.Compare.Labeller(side);
            var conditions = new ConditionReader(_s, label);

            // ---- the plugins whose records count as sources: the plugin, the ones asked for, and its patches.
            // Its masters don't: a list of the game's that happens to hold a record of the same ID isn't a source of a mod's item.
            var searched = new List<(RecordEngine Engine, IndexedPlugin Plugin)> { (side.Engine, p) };
            void AddPlugin(RecordEngine engine, IndexedPlugin plugin)
            {
                if (!searched.Any(x => x.Plugin.Name.Equals(plugin.Name, StringComparison.OrdinalIgnoreCase))) searched.Add((engine, plugin));
            }
            foreach (var w in options.With) { var ws = _s.Side(w); AddPlugin(ws.Engine, ws.Plugin); }
            if (options.Dependents && side.InData)
                foreach (var d in _s.Index.Plugins.Where(d => d.InPlay && d.Header != null && d.Header.Masters.Any(m => m.Equals(p.Name, StringComparison.OrdinalIgnoreCase))).OrderBy(d => d.Order.Position))
                    AddPlugin(_s.Engine, d);
            answer.Searched.AddRange(searched.Select(x => x.Plugin.Name));
            var links = options.BackLinks?.Invoke(scope, searched) ?? new ByteBackLinks(_s, scope, searched);
            // Vendors as the game finds them: from the factions of the searched plugins and their masters, read when first needed
            var vendors = new VendorIndex(_s, scope, VendorIndex.PluginsFor(_s, searched)) { Depth = depth };
            // Where an actor that carries an item stands: in the same plugins, read when one is first met
            var testCells = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var actors = new ActorPlaces(vendors, IsTest);
            var searchedNames = new HashSet<string>(searched.Select(x => x.Plugin.Name), StringComparer.OrdinalIgnoreCase);
            // The compiled code of the scripts that hold an item in a property: does it add it to a list (an injector)?
            var code = new ScriptInjections(_s.Archives);
            var codeClock = new System.Diagnostics.Stopwatch();
            // A form list's entries as the game uses it, for an injector whose target lists are its entries: each read once
            var formLists = new Dictionary<string, ListEntries?>(StringComparer.OrdinalIgnoreCase);
            ListEntries? EntriesOf(string formKey) => formLists.TryGetValue(formKey, out var have) ? have : formLists[formKey] = _s.FormListEntries(scope, formKey);

            // ---- the items: the plugin's own records of the item types
            var items = new List<int>();
            for (int i = seg.FirstOwn; i < seg.FirstUnresolved; i++) if (sigs.Contains(seg.SignatureOf(seg[i]))) items.Add(i);
            answer.ItemsInPlugin = items.Count;
            if (options.Item != null)
            {
                string want = options.Item.Trim();
                string? wantKey = HeaderIndex.TryParseFormKey(want, out var wo, out var wi) ? $"{wi:X6}:{wo}" : null;
                items = items.Where(i => string.Equals(seg.EditorId(i), want, StringComparison.OrdinalIgnoreCase)
                    || (wantKey != null && side.Index.Describe(new RecordRef(p.Id, i)).FormKey.Equals(wantKey, StringComparison.OrdinalIgnoreCase))).ToList();
            }
            var views = new Dictionary<string, RecordView?>(StringComparer.OrdinalIgnoreCase);
            RecordView? ViewOf(Hit hit)
            {
                string key = hit.Plugin.Name + "|" + hit.Ref.Entry + (hit.Won ? "|won" : "");
                if (views.TryGetValue(key, out var have)) return have;
                try { return views[key] = _s.View(scope, hit); }
                catch (ReportException) { return views[key] = null; }
            }
            string? SignatureOf(string formKey) =>
                HeaderIndex.TryParseFormKey(formKey, out var o, out var id) ? (_s.Seen(side, o, id) ?? _s.Winner(o, id))?.Signature : null;
            string EditorIdOf(string formKey)
            {
                string l = label(formKey);
                int at = l.LastIndexOf(" (", StringComparison.Ordinal);
                return at > 0 ? l[..at] : l;
            }

            // The form list a form list adds its entries to through AddToList (ANAM), on the version the game uses (for a
            // plugin outside Data, its own version): an item in the one is in the other too. Each read once.
            var addsTo = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            string? AddsTo(string listKey)
            {
                if (addsTo.TryGetValue(listKey, out var have)) return have;
                string? to = null;
                Hit? at = HeaderIndex.TryParseFormKey(listKey, out var lo, out var lid) ? (side.InData ? null : ReportSession.In(side.Engine, side.Name, lo, lid)) ?? _s.Winner(lo, lid) : null;
                if (at is { Signature: "FLST" } atHit && ViewOf(atHit) is { } lv && ReportSession.IsLink(lv.Json["AddToList"], out var k)
                    && SignatureOf(ReportSession.Canon(k)) == "FLST") to = ReportSession.Canon(k);
                return addsTo[listKey] = to;
            }
            // The lists between an item and a source, labelled; a list reached through another's AddToList says so
            List<string> Labels(List<string> via) =>
                via.Select((k, i) => i > 0 && addsTo.TryGetValue(via[i - 1], out var t) && string.Equals(t, k, StringComparison.OrdinalIgnoreCase)
                    ? $"{label(k)} (by {EditorIdOf(via[i - 1])}'s AddToList)" : label(k)).ToList();

            // Every item's links are searched for together (a search of the files' bytes goes over each plugin once), and
            // then each level of lists every item's walk reaches, all items' together: the walk below asks about the same
            // records one item at a time and finds them searched, so a search of the bytes makes one pass a level, not one
            // a level for each item (GAPS S100: a whole plugin's items over Starfield.esm's placed references)
            var level = items.Select(i => ReportSession.Canon(side.Index.Describe(new RecordRef(p.Id, i)).FormKey)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            links.Prefetch(level);
            var reached = new HashSet<string>(level, StringComparer.OrdinalIgnoreCase);
            for (int d = 0; d <= depth && level.Count > 0; d++)
            {
                var inbound = level.SelectMany(k => links.Into(k)).ToList();
                // The containers that hold this level's records (for their placed copies), and, below the depth, the lists
                // that hold them or that they add to: the walk's own two prefetches of a level
                var next = d < depth
                    ? inbound.Where(l => Hops.Contains(l.Signature) && !(l.Signature == "FLST" && l.Path == "AddToList")).Select(l => l.FromKey)
                        .Concat(d == 0 ? Enumerable.Empty<string>() : level.Select(AddsTo).OfType<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    : new List<string>();
                links.Prefetch(inbound.Where(l => l.Signature == "CONT").Select(l => l.FromKey).Concat(next));
                level = next.Where(reached.Add).ToList();
            }
            foreach (int i in items)
            {
                var hit = new Hit(side.Engine, new RecordRef(p.Id, i));
                var info = hit.Info;
                var view = ViewOf(hit);
                var flags = new List<string>();
                var marks = view == null ? new HashSet<string>() : Marks(view.Json);
                if ((Papyrus && (seg[i].Flags & 0x4) != 0) || marks.Contains("NonPlayable")) flags.Add("NonPlayable");
                foreach (string mark in new[] { "CantDrop", "EmbeddedWeapon" }) if (marks.Contains(mark)) flags.Add(mark);
                if (info.Signature == "ARMO" && view != null && ReportSession.IsLink(view.Json["Race"], out var race) && !ReportSession.Canon(race).Equals(HumanRace, StringComparison.OrdinalIgnoreCase))
                    flags.Add($"race {EditorIdOf(ReportSession.Canon(race))}");
                var item = new SourcedItem
                {
                    FormKey = ReportSession.Canon(info.FormKey), Label = info.Label, EditorId = info.EditorId ?? "", Signature = info.Signature, Type = view?.Type ?? string.Join("/", _s.Schema.TypesOf(info.Signature)),
                    Name = view == null ? "" : (ReportSession.Text(view.Json["Name"], _s.Language) ?? "").Trim(), Flags = flags,
                };
                Walk(item);
                answer.Items.Add(item);
            }
            answer.Items.Sort((a, b) => a.Signature != b.Signature ? string.CompareOrdinal(a.Signature, b.Signature) : string.Compare(a.EditorId, b.EditorId, StringComparison.OrdinalIgnoreCase));

            // ---- the walk
            List<(string Cell, int Count)> PlacedIn(string formKey) =>
                links.Into(formKey).Where(l => PlacedSignatures.Contains(l.Signature) && l.Path == "Base")
                    .GroupBy(l => l.Parent ?? NoCell, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count())).ToList();

            // A cell is named as it is. One whose EditorID says that it is a test cell is told apart, and what stands there doesn't
            // count as something the player gets; whether any other cell can be entered isn't looked at (GAPS S279). Each cell is
            // looked at once a run
            bool IsTest(string cell) => cell.Length > 0 && cell != NoCell && (testCells.TryGetValue(cell, out bool test) ? test : testCells[cell] = TestCell().IsMatch(EditorIdOf(cell)));
            bool InWorld(string cell) => cell.Length > 0 && cell != NoCell && !IsTest(cell);
            string CellText(string cell) => cell.Length == 0 || cell == NoCell ? "a cell that isn't known" : label(cell) + (IsTest(cell) ? " [a test cell, by its EditorID]" : "");
            string CellsText(IEnumerable<(string Cell, int Count)> cells)
            {
                var list = cells.OrderBy(c => InWorld(c.Cell) ? 0 : 1).ToList();
                return string.Join(", ", list.Take(4).Select(c => CellText(c.Cell) + (c.Count > 1 ? $" ×{c.Count}" : ""))) + (list.Count > 4 ? $" (+{list.Count - 4} more)" : "");
            }

            void Walk(SourcedItem item)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { item.FormKey };
                var queue = new Queue<(string Key, List<string> Via)>();
                queue.Enqueue((item.FormKey, new List<string>()));

                void Add(ItemSource s)
                {
                    // The walk goes breadth first, so the first route to a source is the shortest; later ones are only counted
                    var same = item.Sources.FirstOrDefault(x => x.Kind == s.Kind && x.Text == s.Text);
                    if (same != null) { if (!same.Via.SequenceEqual(s.Via, StringComparer.OrdinalIgnoreCase)) same.Routes++; return; }
                    item.Sources.Add(s);
                }
                ItemSource Source(string kind, string text, List<string> via, Reach reach, string? record = null) =>
                    new() { Kind = kind, Text = text, Via = via, ViaLabels = Labels(via), Reach = reach, Record = record };

                int level = 0; // what is left of the list depth the queue is at: its keys are asked about together
                while (queue.Count > 0)
                {
                    if (level == 0)
                    {
                        level = queue.Count;
                        links.Prefetch(queue.Select(q => q.Key)); // nothing to do when the level before searched for them
                        // What is asked about next, searched for together: the containers that hold this level's records
                        // (for their placed copies) and the lists that hold them or that they add to (the next level)
                        links.Prefetch(queue.SelectMany(q => links.Into(q.Key))
                            .Where(l => l.Signature == "CONT" || (Hops.Contains(l.Signature) && !(l.Signature == "FLST" && l.Path == "AddToList"))).Select(l => l.FromKey)
                            .Concat(queue.Where(q => q.Via.Count > 0 && q.Key == q.Via[^1]).Select(q => AddsTo(q.Key)).OfType<string>()));
                    }
                    level--;
                    var (key, via) = queue.Dequeue();
                    var placed = PlacedIn(key);
                    foreach (var (cell, n) in placed)
                        Add(new ItemSource { Kind = "Placed", Text = $"placed in cell {(cell == NoCell ? cell : CellText(cell))}{(n > 1 ? $" ×{n}" : "")}", Via = via, ViaLabels = Labels(via), Reach = InWorld(cell) ? Reach.Yes : Reach.Unclear, Count = n, Record = cell == NoCell ? null : cell });

                    // (a form list whose AddToList names this one adds to it; it doesn't hold what this one holds)
                    var inbound = links.Into(key).Where(l => !(PlacedSignatures.Contains(l.Signature) && l.Path == "Base") && !(l.Signature == "FLST" && l.Path == "AddToList")).ToList();
                    // A form list's entries are added to the list its AddToList names: the item is in that list too
                    string? addedTo = via.Count > 0 && key == via[^1] ? AddsTo(key) : null;
                    if (inbound.Count == 0 && via.Count > 0 && key == via[^1] && placed.Count == 0 && addedTo == null)
                    {
                        // A master's list that nothing searched holds can still be a vendor's stock: its container is the master's
                        var held = HeldByVendors(key);
                        if (held.Count > 0)
                            Add(HeldSource(key, held, via));
                        else
                            Add(Source("Unused list", $"{Labels(via)[^1]} is used by nothing in the searched plugins", via.Take(via.Count - 1).ToList(), Reach.No, key));
                    }

                    foreach (var r in inbound)
                    {
                        if (r.Path.Contains("Conditions", StringComparison.Ordinal))
                        {
                            item.CheckedBy.Add($"{r.Signature} {label(r.FromKey)} ({ShortPath(r.Path)})");
                            continue;
                        }
                        if (PlacedSignatures.Contains(r.Signature)) continue;
                        if (Hops.Contains(r.Signature))
                        {
                            if (seen.Add(r.FromKey) && via.Count < depth) queue.Enqueue((r.FromKey, via.Append(r.FromKey).ToList()));
                            continue;
                        }
                        Add(Classify(r, via, key, item));
                    }
                    if (addedTo is { } to && seen.Add(to) && via.Count < depth)
                        queue.Enqueue((to, via.Append(to).ToList()));
                }
            }

            // One link into the item, or into the last list it is in (asked): what kind of source the record that holds it is
            ItemSource Classify(BackLink r, List<string> via, string asked, SourcedItem item)
            {
                string who = label(r.FromKey);
                string path = r.Path;
                bool vendor = (r.EditorId ?? "").Contains("Vendor", StringComparison.OrdinalIgnoreCase);
                bool script = path.StartsWith("VirtualMachineAdapter", StringComparison.Ordinal);
                // A script kept in the record itself (the games before Papyrus) names the item in its References
                bool recordScript = !Papyrus && path.Contains("References[", StringComparison.Ordinal);
                ItemSource Make(string kind, string text, Reach reach) =>
                    new() { Kind = kind, Text = text, Via = via, ViaLabels = Labels(via), Reach = reach, Record = r.FromKey };
                // What an actor carries is there to take where the actor stands, unless the item's own flags say that it can't be taken.
                // An actor that takes this part from a template (its items by the Inventory flag, its death item by Traits, in Starfield by Inventory) doesn't have
                // what its own record lists (GAPS S282)
                ItemSource Carried(string kind, string text, ActorPart part = ActorPart.Inventory)
                {
                    var (places, namedBy, takenFrom) = actors.Of(r.FromKey, part);
                    if (takenFrom != null)
                        return Make("Other", $"in the own {(part == ActorPart.DeathItem ? "death item" : path.Contains("Outfit", StringComparison.Ordinal) ? "outfit" : "inventory")} of {(kind == "NPC" ? kind : "creature")} {who}, which isn't used: it takes its {(part == ActorPart.DeathItem ? "traits, and the death item with them," : "inventory")} from its template {label(takenFrom)}", Reach.No);
                    // Each way to a placed actor with its own cells, the ways to the world first: the actor itself may stand in a test
                    // cell only, and one that takes its items from it in the world (GAPS S282)
                    var ways = places.GroupBy(p => string.Join("|", p.Through)).OrderBy(g => g.Any(p => InWorld(p.Cell)) ? 0 : 1).ToList();
                    string Way(IGrouping<string, ActorPlace> way, int at) =>
                        (way.Key.Length > 0 ? (at == 0 ? "placed " : "") + "through " + string.Join(" → ", way.First().Through.Select(label)) : at == 0 ? "placed" : "itself") + " in " + CellsText(way.Select(p => (p.Cell, p.Count)));
                    string where = places.Count > 0 ? string.Join("; ", ways.Take(3).Select(Way)) + (ways.Count > 3 ? $"; (+{ways.Count - 3} more ways to a placed one)" : "")
                        : namedBy != null ? $"not placed itself; {label(namedBy)} names it, and no placed actor of that was found in the searched plugins or their masters"
                        : "not placed in the searched plugins or their masters";
                    string kept = item.Flags.Contains("CantDrop") ? "; the item is marked as one that can't be dropped" : item.Flags.Contains("EmbeddedWeapon") ? "; the item is marked as a weapon built into its carrier"
                        : item.Flags.Contains("NonPlayable") ? "; the item is marked not playable" : "";
                    return Make(kind, $"{text}, {where}{kept}", kept.Length == 0 && places.Any(p => InWorld(p.Cell)) ? Reach.Yes : Reach.Unclear);
                }

                switch (r.Signature)
                {
                    case "QUST":
                    {
                        var view = ViewOf(r.From);
                        if (StageReward().Match(path) is { Success: true } stage)
                        {
                            int entry = int.Parse(stage.Groups[1].Value);
                            int? index = view?.Json["Stages"] is JsonArray stages && entry < stages.Count && stages[entry] is JsonObject so
                                ? (so["Index"] is JsonValue iv && iv.TryGetValue<int>(out int n) ? n : 0) : null;
                            return new ItemSource { Kind = "Quest", Text = $"{who} reward at stage {(index?.ToString() ?? $"entry {entry}")}", Via = via, ViaLabels = Labels(via), Reach = Reach.Yes, Record = r.FromKey, Stage = index };
                        }
                        // Scripts that add the item's list to other lists while the game runs (leveled-list injectors)
                        if (script && Injected(r, via, view, true) is { } injected) return injected;
                        if (path.StartsWith("Aliases[", StringComparison.Ordinal) && path.Contains("CreateReferenceToObject", StringComparison.Ordinal)) return Make("Quest", $"{who} alias creates it ({ShortPath(path)})", Reach.Yes);
                        int itemsAt = path.IndexOf(".Items[", StringComparison.Ordinal);
                        if (path.StartsWith("Aliases[", StringComparison.Ordinal) && itemsAt > 0)
                        {
                            bool player = IsPlayer(At(view?.Json, path[..itemsAt]) as JsonObject);
                            return Make("Quest", $"{who} alias inventory ({ShortPath(path)}), {(player ? "the player's" : "of an alias that isn't shown to be the player")}", player ? Reach.Yes : Reach.Unclear);
                        }
                        if (recordScript)
                        {
                            var at = AtStage().Match(path) is { Success: true } s ? At(view?.Json, s.Value) as JsonObject : null;
                            string stageText = at == null ? "" : $" at stage {ReportSession.Str(at["Index"] ?? at["Stage"]) ?? "0"}";
                            return GivesToPlayer(view, path, EditorIdOf(asked)) is { } gives ? Make("Quest", $"{who} gives it{stageText}: {gives}", Reach.Yes)
                                : Make("Quest", $"{who} names it in a script{stageText} ({ShortPath(path)}), with no line that gives it to the player", Reach.Unclear);
                        }
                        // A link alone doesn't say what the quest does with the item: it may take it away
                        return Make("Quest", script ? $"{who} script property ({ShortPath(path)})" : $"{who} ({ShortPath(path)})", Reach.Unclear);
                    }
                    case "DIAL" or "INFO" or "SCEN":
                    {
                        // Dialogue and scenes belong to a quest: a script property on one is the quest's
                        string quest = QuestOf(r);
                        string what = r.Signature == "SCEN" ? "scene" : "dialogue";
                        if (recordScript && GivesToPlayer(ViewOf(r.From), path, EditorIdOf(asked)) is { } gives) return Make("Quest", $"{label(quest)} {what} gives it: {gives} ({r.Signature} {who})", Reach.Yes);
                        return Make("Quest", $"{label(quest)} {what} {(script ? "script property" : recordScript ? "script, with no line that gives it to the player" : "link")} ({r.Signature} {who}, {ShortPath(path)})", Reach.Unclear);
                    }
                    case "COBJ":
                    {
                        var view = ViewOf(r.From);
                        string? benchKey = view != null && ReportSession.IsLink(view.Json["WorkbenchKeyword"], out var wb) ? ReportSession.Canon(wb) : null;
                        string? bench = benchKey == null ? null : label(benchKey);
                        // Fallout 4: a recipe in a scrap category takes the "created" object apart into its components
                        string? scrap = view == null ? null : ScrapCategory(view.Json, benchKey);
                        if (!path.StartsWith("CreatedObject", StringComparison.Ordinal))
                            return scrap != null && path.StartsWith("Components[", StringComparison.Ordinal) ? Make("Other", $"what scrap recipe {who} gives back ({ShortPath(path)})", Reach.Unclear)
                                : Make("Other", $"consumed by recipe {who} ({ShortPath(path)})", Reach.No);
                        if (scrap != null) return Make("Other", $"taken apart by scrap recipe {who} (category {label(scrap)}), which doesn't make it", Reach.No);
                        if (benchKey != null && ImprovingBenches.Contains(EditorIdOf(benchKey))) return Make("Other", $"improved by recipe {who} at {bench}, which needs the item and doesn't make one", Reach.No);
                        var conds = view == null ? new List<ConditionInfo>() : conditions.Read(view.Json["Conditions"]);
                        return new ItemSource
                        {
                            Kind = "Recipe", Text = $"made by {who} at {bench ?? "no bench"}; conditions: {(conds.Count == 0 ? "none" : ConditionReader.Text(conds))}",
                            // (a recipe that names no bench isn't shown to be at any)
                            Via = via, ViaLabels = Labels(via), Reach = bench == null ? Reach.Unclear : Reach.Yes, Record = r.FromKey, Conditions = conds, Workbench = bench,
                        };
                    }
                    case "RCPE":
                    {
                        // New Vegas's recipes: Outputs are made, Ingredients used up; the category is the menu that shows it
                        if (!path.StartsWith("Outputs[", StringComparison.Ordinal)) return Make("Other", $"consumed by recipe {who} ({ShortPath(path)})", Reach.No);
                        var view = ViewOf(r.From);
                        string? menu = view != null && ReportSession.IsLink(view.Json["Category"], out var ck) ? label(ReportSession.Canon(ck)) : null;
                        string skill = view != null && view.Json["Level"] is JsonValue lv && lv.TryGetValue<int>(out int level) && level > 0 ? $", needs {ReportSession.Str(_s.Value(view.Json, view.Type, "Skill")) ?? "a skill"} {level}" : "";
                        var conds = view == null ? new List<ConditionInfo>() : conditions.Read(view.Json["Conditions"]);
                        return new ItemSource
                        {
                            Kind = "Recipe", Text = $"made by {who} in {(menu == null ? "no recipe category" : "recipe category " + menu)}{skill}; conditions: {(conds.Count == 0 ? "none" : ConditionReader.Text(conds))}",
                            Via = via, ViaLabels = Labels(via), Reach = menu == null ? Reach.Unclear : Reach.Yes, Record = r.FromKey, Conditions = conds,
                        };
                    }
                    case "CONT":
                    {
                        // A vendor's chest is the placed container a faction (or a placed merchant) names as its merchant container
                        var sellers = vendors.OfContainer(r.FromKey);
                        if (sellers.Any(Sells)) return VendorSource(sellers.ToList(), r.FromKey, via);
                        var cells = PlacedIn(r.FromKey);
                        // (merchants that stand in test cells only sell the player nothing, but a copy of their chest in the world can be opened)
                        if (sellers.Count > 0 && !cells.Any(c => InWorld(c.Cell))) return VendorSource(sellers.ToList(), r.FromKey, via);
                        string where = cells.Count == 0 ? "not placed in the searched plugins" : "placed in " + CellsText(cells);
                        return new ItemSource
                        {
                            Kind = vendor ? "Vendor" : "Container", Text = $"in container {who}, {where}{(vendor ? "; " + ByEditorId : "")}", Via = via, ViaLabels = Labels(via),
                            Reach = cells.Any(c => InWorld(c.Cell)) ? Reach.Yes : Reach.Unclear, Record = r.FromKey, Count = cells.Sum(c => c.Count), FoundBy = vendor ? "editorId" : null,
                        };
                    }
                    case "NPC_":
                        if (path == "Skin") return Make("NPC", $"skin of NPC {who} (not lootable)", Reach.No);
                        if (path.StartsWith("DeathItem", StringComparison.Ordinal)) return Carried("NPC", $"death item of NPC {who}", ActorPart.DeathItem);
                        if (path.Contains("Outfit", StringComparison.Ordinal)) return Carried("NPC", $"worn by NPC {who} ({path})");
                        if (path.StartsWith("Items", StringComparison.Ordinal)) return Carried("NPC", $"carried by NPC {who}");
                        if (script) return Injected(r, via, ViewOf(r.From), false) ?? Make("Script", $"script property on NPC {who} ({ShortPath(path)})", Reach.Unclear);
                        return Make("NPC", $"NPC {who} ({ShortPath(path)})", Reach.Unclear);
                    case "CREA":
                        // The older games' creatures: what they carry (Items) and drop. The weapons in their melee list are what they
                        // fight with, not something they have on them
                        if (path.StartsWith("DeathItem", StringComparison.Ordinal)) return Carried("Creature", $"death item of creature {who}", ActorPart.DeathItem);
                        if (path.StartsWith("Items", StringComparison.Ordinal)) return Carried("Creature", $"carried by creature {who}");
                        if (path.StartsWith("MeleeWeaponList", StringComparison.Ordinal)) return Make("Other", $"in the list of weapons creature {who} fights with, not carried by it", Reach.No);
                        return Make("Other", $"CREA {who} ({ShortPath(path)})", Reach.Unclear);
                    case "RACE":
                        return Make("NPC", $"skin of race {who} (not lootable)", Reach.No);
                    case "LVLN":
                        return Make("NPC", $"leveled NPC {who} ({ShortPath(path)})", Reach.Unclear);
                    case "FACT":
                    {
                        // (the list of what a faction's vendors trade in: not what they have)
                        bool sells = vendor || path.Contains("Vendor", StringComparison.OrdinalIgnoreCase);
                        return Make(sells ? "Vendor" : "Other", $"faction {who} ({ShortPath(path)})", Reach.Unclear);
                    }
                    case "SCPT":
                        return Make("Script", GivesToPlayer(ViewOf(r.From), path, EditorIdOf(asked)) is { } line ? $"script {who} gives it to the player: {line} (where the script runs isn't looked at)"
                            : $"named in script {who}, with no line that gives it to the player", Reach.Unclear);
                }
                if (recordScript && GivesToPlayer(ViewOf(r.From), path, EditorIdOf(asked)) is { } given)
                    return Make("Script", $"script in {r.Signature} {who} gives it to the player: {given} (when it runs isn't looked at)", Reach.Unclear);
                if (script) return Injected(r, via, ViewOf(r.From), false) ?? Make("Script", $"script property on {r.Signature} {who} ({ShortPath(path)})", Reach.Unclear);
                if (vendor) return new ItemSource { Kind = "Vendor", Text = $"{r.Signature} {who} ({ShortPath(path)}); {ByEditorId}", Via = via, ViaLabels = Labels(via), Reach = Reach.Unclear, Record = r.FromKey, FoundBy = "editorId" };
                return Make("Other", $"{r.Signature} {who} ({ShortPath(path)})", Reach.Unclear);
            }

            // The category that makes a Fallout 4 recipe a scrap recipe: the game's two, or a mod's own (one with Scrap in its
            // name, on a recipe that names no bench: one that makes something has one). Told by the category, never by the
            // recipe's own name (GAPS S279)
            string? ScrapCategory(JsonObject recipe, string? bench)
            {
                foreach (var c in recipe["Categories"] as JsonArray ?? new JsonArray())
                {
                    if (!ReportSession.IsLink(c, out var category)) continue;
                    string id = EditorIdOf(ReportSession.Canon(category));
                    if (id is "ModRecipeFilterScrap" or "WorkshopRecipeFilterScrap" || (bench == null && id.Contains("Scrap", StringComparison.OrdinalIgnoreCase))) return ReportSession.Canon(category);
                }
                return null;
            }

            // A script on the record that adds the item (or the list it is in) to other lists while the game runs: told by
            // the script's compiled code (AddForm on a list held in a property); for a quest, when the code can't be read
            // or shows no such call, by the older rules (a struct that pairs the two, a script whose name says it injects).
            ItemSource? Injected(BackLink r, List<string> via, RecordView? view, bool olderRules)
            {
                if (view == null) return null;
                codeClock.Start();
                var lt = ScriptLinks.AddToListTargets(view.Json, r.Path, SignatureOf, name => code.Of(name, r.Plugin), entriesOf: EntriesOf);
                codeClock.Stop();
                var targets = lt.Targets;
                if (targets.Count == 0 || (!olderRules && lt.FoundBy != "code")) return null;
                string who = label(r.FromKey), scriptName = lt.Script, found = $" ({lt.How}{AddedWords(lt.AddedBy)})";
                // A target list a vendor's container holds makes it a vendor; else a target named "Vendor"
                var sold = targets.Select(t => (List: t, Vendors: HeldByVendors(t))).Where(t => t.Vendors.Count > 0).ToList();
                bool byName = sold.Count == 0 && targets.Any(t => EditorIdOf(t).Contains("Vendor", StringComparison.OrdinalIgnoreCase));
                string how = sold.Count > 0
                    ? "; " + string.Join("; ", sold.Select(t => $"{label(t.List)} is stock of {string.Join(", ", t.Vendors.Select(v => label(v.Vendor.Faction)).Distinct().Take(3))}{(t.Vendors.Select(v => v.Vendor.Faction).Distinct().Count() > 3 ? $" +{t.Vendors.Select(v => v.Vendor.Faction).Distinct().Count() - 3} more" : "")}")) + "; " + ByFaction
                    : byName ? "; " + ByEditorId : "";
                return new ItemSource
                {
                    Kind = sold.Count > 0 || byName ? "Vendor" : "Injected", Text = $"{who} script {scriptName} adds it to {string.Join(", ", targets.Select(label))}{found}{how}",
                    Compact = targets.Count <= 4 ? null : $"{who} script {scriptName} adds it to {string.Join(", ", targets.Take(4).Select(label))}, … {targets.Count - 4} more lists (detail names them){found}{how}",
                    Via = via, ViaLabels = Labels(via), Reach = Reach.Yes, Record = r.FromKey, Targets = targets,
                    FoundBy = sold.Count > 0 ? FoundByLink : byName ? "editorId" : null, InjectorFoundBy = lt.FoundBy,
                    Vendors = sold.Count > 0 ? sold.SelectMany(t => t.Vendors.Select(v => v.Vendor)).Distinct().ToList() : null,
                };
            }

            // The form lists that added entries to an injector's form lists through AddToList, named
            string AddedWords(IReadOnlyList<string>? by) => by is { Count: > 0 }
                ? $"; added through AddToList by {string.Join(", ", by.Take(4).Select(label))}{(by.Count > 4 ? $" and {by.Count - 4} more" : "")}" : "";

            // The vendors of a master's list. Only a master's list is looked up: a list of a searched plugin that
            // nothing searched holds is held by nothing (a master can't name it), so the vendors aren't read for it.
            IReadOnlyList<(VendorChest Vendor, List<string> Path)> HeldByVendors(string listKey) =>
                HeaderIndex.TryParseFormKey(listKey, out var owner, out _) && !searchedNames.Contains(owner)
                    ? vendors.Holding(listKey) : Array.Empty<(VendorChest, List<string>)>();

            // One vendor: "<faction> (<NPC>) via chest <chest> in <cell>"; a placed merchant: "<NPC> (placed as <actor>) via chest ..."
            string OneVendor(VendorChest v)
            {
                var npcs = vendors.Npcs(v);
                string chest = $" via chest {label(v.Chest)}{(v.Cell != null ? " in " + CellText(v.Cell) : "")}";
                // (a merchant's own cell where that isn't the chest's)
                if (v.Merchant != null) return $"{(npcs.Count == 0 ? "a merchant whose NPC isn't known" : label(npcs[0]))} (placed as {label(v.Merchant)}{(v.MerchantCell != null && !v.MerchantCell.Equals(v.Cell, StringComparison.OrdinalIgnoreCase) ? " in " + CellText(v.MerchantCell) : "")}){chest}";
                string who = npcs.Count == 0 ? "no NPC of the faction found" : label(npcs[0]) + (npcs.Count > 1 ? $" +{npcs.Count - 1} more" : "");
                return $"{label(v.Faction)} ({who}){chest}{(v.VendorFlag ? "" : " [the faction's Vendor flag is off]")}";
            }
            // Whether a vendor is one the player can meet (GAPS S282). A placed merchant: where it stands itself, however far from its
            // chest. A faction: its chest's cell shows it, but a chest in a test cell may still serve a vendor in the world, so then the
            // faction's NPCs are looked for (only then: it is rare)
            bool Sells(VendorChest v) => v.Merchant != null ? InWorld(v.MerchantCell ?? "")
                : InWorld(v.Cell ?? "") || vendors.Npcs(v).Any(n => actors.Of(n, ActorPart.Factions).Places.Any(p => InWorld(p.Cell)));
            ItemSource Sold(string text, string? compact, string record, List<VendorChest> sellers, List<string> via)
            {
                // (the chest itself is a container that stands in its cell)
                bool met = sellers.Any(v => InWorld(v.Cell ?? "") || Sells(v));
                string doubt = met ? "" : "; neither a seller nor a chest was found outside a test cell";
                return new()
                {
                    Kind = "Vendor", Text = text + doubt, Compact = compact == null ? null : compact + doubt, Via = via, ViaLabels = Labels(via), Reach = met ? Reach.Yes : Reach.Unclear,
                    Record = record, Count = sellers.Count, FoundBy = FoundByLink, Vendors = sellers,
                };
            }
            static List<T> Ordered<T>(IEnumerable<T> xs, Func<T, VendorChest> v, Func<string, string> label) =>
                xs.OrderBy(x => v(x).VendorFlag ? 0 : 1).ThenBy(x => label(v(x).Seller), StringComparer.OrdinalIgnoreCase).ThenBy(x => v(x).Chest, StringComparer.OrdinalIgnoreCase).ToList();

            // A container that vendors' chests are copies of: "Vendor: <faction> (<NPC>) via chest <chest> in <cell>; container <container>"
            ItemSource VendorSource(List<VendorChest> sellers, string container, List<string> via)
            {
                sellers = Ordered(sellers, v => v, label);
                string tail = $"; container {label(container)}; {ByFaction}";
                return Sold(string.Join("; ", sellers.Select(OneVendor)) + tail,
                    sellers.Count <= 3 ? null : string.Join("; ", sellers.Take(3).Select(OneVendor)) + $"; … {sellers.Count - 3} more vendors (detail names them){tail}",
                    container, sellers, via);
            }

            // A master's list that vendors' containers hold: one source for the list, every vendor named
            ItemSource HeldSource(string list, IReadOnlyList<(VendorChest Vendor, List<string> Path)> held, List<string> via)
            {
                var each = Ordered(held.GroupBy(h => h.Vendor).Select(g => g.OrderBy(h => h.Path.Count).First()), h => h.Vendor, label);
                string One((VendorChest Vendor, List<string> Path) h) =>
                    $"{OneVendor(h.Vendor)}, container {label(h.Vendor.Container)}{(h.Path.Count > 0 ? " (inside " + string.Join(" → ", h.Path.Select(label)) + ")" : "")}";
                string head = $"{label(list)} is in the stock of {(each.Count == 1 ? "1 vendor" : $"{each.Count:N0} vendors")}: ";
                return Sold(head + string.Join("; ", each.Select(One)) + $"; {ByFaction}",
                    each.Count <= 3 ? null : head + string.Join("; ", each.Take(3).Select(One)) + $"; … {each.Count - 3} more (detail names them); {ByFaction}",
                    list, each.Select(h => h.Vendor).ToList(), via);
            }

            // The quest a topic, a response or a scene belongs to: the one it names itself, else from the header index, else (Skyrim,
            // whose topics stand in a group of their own) the one its topic names
            string QuestOf(BackLink r)
            {
                if (ViewOf(r.From) is { } holder && ReportSession.IsLink(holder.Json["Quest"], out var own)) return ReportSession.Canon(own);
                string? parent = r.Parent;
                for (int guard = 0; parent != null && guard < 3; guard++)
                {
                    if (!HeaderIndex.TryParseFormKey(parent, out var o, out var id)) break;
                    if (ReportSession.In(r.From.Engine, r.Plugin, o, id) is not { } ph) break;
                    if (ph.Signature == "QUST") return parent;
                    if (ph.Info.Parent == null && ViewOf(ph) is { } topic && ReportSession.IsLink(topic.Json["Quest"], out var named)) return ReportSession.Canon(named);
                    parent = ph.Info.Parent == null ? null : ReportSession.Canon(ph.Info.Parent);
                }
                return parent ?? r.FromKey;
            }

            foreach (var (_, sp) in searched)
            {
                bool own = sp == p;
                ReportSession.AddSource(answer, sp, own && !side.InData ? side.Path : null);
                ReportSession.AddProblemNotes(answer, sp);
            }
            foreach (var n in links.Notes) answer.Notes.Add(n);
            answer.Notes.Add("\"yes\" is said of a source whose records show it: a recipe with its bench, a reward, an alias that creates the item, a merchant's chest, and a copy, a container or a carrier placed in a cell. An actor that takes its inventory (or, for a death item, its traits) from a template doesn't have what its own record lists. A quest, a line or a script that only names the item is \"unclear\": it may as well take it away or look for it. " +
                TestCellRule + " What stands only in one is \"unclear\"; whether another cell can be entered isn't looked at: its name is given.");
            if (!Papyrus)
                answer.Notes.Add("This game's scripts are text in its records. A script that names the item (or its list) is read for a line that gives it to the player (player.AddItem): in a quest's stage or a dialogue line that counts as a way to get it. scripts <plugin> --find AddItem lists every such line.");
            else answer.Notes.Add("Papyrus code is read only to tell an injector: a script on a record that holds the item (or its list) in a property is one when its compiled code calls AddForm on a leveled list held in a property with it. Each such source says how it was found: in its code, or, when no compiled script is found or its code shows no such call, by a struct that pairs the item with a list or by the script's name (quests only). A script that finds an item with GetFormFromFile, or adds it with AddItem on a FormID it builds itself, leaves no link in a record. scripts <plugin> --calls lists those calls, with the plugin and FormID each one names.");
            answer.Notes.Add((Papyrus
                ? "Vendors are found the way the game finds them: a faction's merchant container (Faction.MerchantContainer, VENC) is a placed chest, its base container's items are the faction's stock, and the NPCs in the faction sell them. The factions of the searched plugins and their masters are read." +
                    " A container, or a list a script adds to, with \"Vendor\" in its EditorID that no such faction names is shown as a vendor too, marked \"found by its EditorID only\"."
                : "Vendors are found the way this game finds them: a placed merchant names a placed chest as its own (MerchantContainer, XMRC), and its base container's items are what the merchant sells. The placed actors of the searched plugins and their masters are read." +
                    " A container with \"Vendor\" in its EditorID that no placed merchant names is shown as a vendor too, marked \"found by its EditorID only\".") +
                (vendors.Cost is { } vc ? $" Read for vendors: {vc}." : ""));
            if (!options.Dependents || !side.InData)
                answer.Notes.Add($"Only {string.Join(", ", answer.Searched)} {(answer.Searched.Count == 1 ? "was" : "were")} searched. A patch that masters {p.Name} can add its items to more lists.");
            answer.Read.Add(links.Cost);
            if (actors.Cost is { } stands) answer.Read.Add(stands);
            if (code.ScriptsLookedUp > 0)
                answer.Read.Add($"the compiled code of {code.ScriptsLookedUp:N0} script{(code.ScriptsLookedUp == 1 ? "" : "s")} on records that hold an item in a property, for AddForm calls ({code.ScriptsRead:N0} read from their files, {codeClock.Elapsed.TotalMilliseconds:N0} ms)");
            foreach (var n in code.UnreadNotes()) answer.Notes.Add(n);
            if (formLists.Count > 0)
                answer.Read.Add($"{formLists.Count:N0} form list{(formLists.Count == 1 ? "" : "s")} for the lists an injector adds to (each as the game uses it)");
            return answer;
        });
    }

    /// <summary>A record type given as a signature (WEAP) or as a Mutagen type name (Weapon).</summary>
    string Signature(string text)
    {
        text = text.Trim();
        if (_s.Schema.TypesOf(text.ToUpperInvariant()).Count > 0) return text.ToUpperInvariant();
        var type = _s.Schema.Model.RecordTypes.FirstOrDefault(t => t.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
        return type?.Sig ?? throw new ReportException($"there is no record type \"{text}\"", "give signatures such as WEAP,ARMO,AMMO,ALCH,MISC,BOOK");
    }

    static string ShortPath(string p)
    {
        p = p.Replace("VirtualMachineAdapter.", "VMAD.");
        return p.Length > 90 ? p[..90] + "…" : p;
    }
}
