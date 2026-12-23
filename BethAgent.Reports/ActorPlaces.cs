// Where an actor stands in the world (GAPS S279): what an NPC or a creature carries is something the player can get only
// where one of them is placed. An actor is placed by a placed actor whose base it is (ACHR, and ACRE for the older games'
// creatures), by a leveled list of actors that names it (LVLN, LVLC), or by another actor that takes the part asked about
// from it (a template), each of which is placed the same way in turn. Read from the files' bytes on all cores, once per
// command, from the plugins that are searched and their masters; only the actors with a template on the way are read
// through Mutagen, which says what they take from it.
// An actor that takes a part from a template has the template's: its own list isn't used (GAPS S282). New Vegas's program
// copies the template's items over the actor's own with the Inventory flag, and the template's death item over its own with
// the Traits flag; both take the flag and a template. The official files say the same of Skyrim and Fallout 4: of the actors
// whose two templates have different death items, those of Fallout 4 saved after both have the one of the Traits template (146
// of 146 in the DLCs and mods here). In Starfield the death item goes with the Inventory flag (GAPS S283): of the 2,048
// actors with that flag and an NPC as a template, 2,047 have its death item, and all 105 whose Traits template has another.
using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json.Nodes;
using BethAgent.Compare;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Reports;

/// <summary>What an actor may take from a template instead of having its own, by the flag that says so: Inventory (its items and
/// outfits), Traits (its death item; Starfield: Inventory too), Factions (the factions it is in).</summary>
public enum ActorPart { Inventory, DeathItem, Factions }

/// <summary>Placed copies of an actor in one cell ("" when the cell isn't known), and the lists and actors between it and the placed one.</summary>
public sealed record ActorPlace(string Cell, int Count, IReadOnlyList<string> Through);

/// <param name="Places">Where it was found placed: every cell of the actor itself, else those of the first list or actor on the
/// way that has one. Test cells don't end the search, so places by several ways can stand here, each with its own.</param>
/// <param name="NamedBy">The first list or actor that names it, when it isn't placed itself. Null: none.</param>
/// <param name="TakenFrom">The template it takes the part from: its own isn't used, and no place is looked for. Null: it has its own.</param>
public sealed record ActorAnswer(IReadOnlyList<ActorPlace> Places, string? NamedBy, string? TakenFrom);

public sealed class ActorPlaces
{
    readonly VendorIndex _from;
    readonly Func<string, bool> _isTestCell;
    Dictionary<string, Dictionary<string, int>>? _placed, _placedLists;
    Dictionary<string, List<(string Key, Hit Hit, bool Template)>>? _namedBy;
    // The actors whose record names a template, once ReadHolders looked at them all
    HashSet<string>? _templated;
    // For each actor asked about, the template of each part (by ActorPart); null where it has its own
    readonly Dictionary<string, string?[]> _takes = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ActorAnswer>[] _answers = Enum.GetValues<ActorPart>().Select(_ => new Dictionary<string, ActorAnswer>(StringComparer.OrdinalIgnoreCase)).ToArray();
    int _actors, _holders, _lists;
    double _seconds;

    /// <summary>How many lists and templates deep an actor is followed.</summary>
    const int Depth = 6;
    /// <summary>Oblivion's actors have no templates, and it places a list of creatures as an object (REFR), not as an actor.</summary>
    static readonly bool HasTemplates = GameInfo.Pack != "Oblivion", PlacesListsAsObjects = GameInfo.Pack == "Oblivion";

    /// <param name="from">The plugins looked through (the searched ones and their masters), and how their records are read.</param>
    /// <param name="isTestCell">Whether a cell is told apart as a test cell: a place there doesn't end the search.</param>
    public ActorPlaces(VendorIndex from, Func<string, bool> isTestCell) { _from = from; _isTestCell = isTestCell; }

    /// <summary>What was read, for the answer's cost line. Null while nothing was.</summary>
    public string? Cost => _placed == null ? null :
        $"the bases of {_actors:N0} placed actors" + (_lists > 0 ? $" and of {_lists:N0} placed lists of creatures" : "") + (_namedBy != null ? $" and the lists and templates of {_holders:N0} actors and leveled lists of actors" : "") + $" ({_seconds:F1} s)";

    /// <summary>Where the actors that have this one's part (its items, its death item, its factions) are placed in the plugins looked through.</summary>
    public ActorAnswer Of(string formKey, ActorPart part)
    {
        string key = ReportSession.Canon(formKey);
        var answers = _answers[(int)part];
        if (answers.TryGetValue(key, out var have)) return have;
        if (HasTemplates && _from.Find(key) is { } own && TemplateOf(key, own, part) is { } template)
            return answers[key] = new ActorAnswer(Array.Empty<ActorPlace>(), null, template);
        ReadPlaced();
        var places = new List<ActorPlace>();
        string? namedBy = null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Key, List<string> Through, Hit? Template, string Of)>();
        queue.Enqueue((key, new List<string>(), null, ""));
        while (queue.Count > 0 && !places.Any(p => !_isTestCell(p.Cell)))
        {
            var (at, through, actor, of) = queue.Dequeue();
            // An actor can name one template for this part and others for the rest: it counts as seen only where it was reached
            // by the right one (GAPS S282)
            if (seen.Contains(at) || (actor is { } hit && !of.Equals(TemplateOf(at, hit, part), StringComparison.OrdinalIgnoreCase))) continue;
            seen.Add(at);
            if (through.Count > 0) namedBy ??= through[0];
            if (_placed!.TryGetValue(at, out var cells) || (PlacesListsAsObjects && through.Count > 0 && ReadPlacedLists().TryGetValue(at, out cells)))
                places.AddRange(cells.Select(c => new ActorPlace(c.Key, c.Value, through)));
            if (through.Count >= Depth || places.Any(p => !_isTestCell(p.Cell))) continue;
            ReadHolders();
            if (_namedBy!.TryGetValue(at, out var holders))
                foreach (var h in holders)
                    if (!seen.Contains(h.Key)) queue.Enqueue((h.Key, through.Append(h.Key).ToList(), h.Template ? h.Hit : (Hit?)null, at));
        }
        return answers[key] = new ActorAnswer(places, namedBy, null);
    }

    /// <summary>The placed actors of the plugins: each base with the cells it stands in.</summary>
    void ReadPlaced()
    {
        if (_placed != null) return;
        var clock = Stopwatch.StartNew();
        _placed = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        foreach (string signature in new[] { "ACHR", "ACRE" }) _actors += Place(_from.Winners(signature).Values, _placed);
        _seconds += clock.Elapsed.TotalSeconds;
    }

    /// <summary>
    /// Oblivion's placed lists of creatures: each list with the cells it stands in. The objects of all the plugins, the masters'
    /// too (GAPS S282: a creature a mod adds to a master's list stands where the master placed the list), are searched once for
    /// every such list's FormID, and only the ones that hold one are read.
    /// </summary>
    Dictionary<string, Dictionary<string, int>> ReadPlacedLists()
    {
        if (_placedLists != null) return _placedLists;
        var clock = Stopwatch.StartNew();
        _placedLists = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        var lists = _from.Winners("LVLC").Keys.ToList();
        var plugins = _from.Plugins;
        var entries = plugins.Select(x => x.Plugin.Segment is { } seg && x.Plugin.Problems.MissingMasters.Count == 0 ? seg.EntriesOf("REFR").Where(i => i < seg.FirstUnresolved).ToArray() : null).ToList();
        var holders = new ByteHolders(plugins.Select(x => x.Plugin).ToList(), entries, _from.Scope);
        holders.Prefetch(lists);
        var objects = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
        foreach (string list in lists)
        {
            var found = holders.Of(list);
            for (int i = 0; i < found.Length; i++)
                foreach (int entry in found[i] ?? new List<int>())
                {
                    // (the version the last of the plugins holds decides, as for the placed actors)
                    string key = ReportSession.Canon(plugins[i].Engine.Index.Describe(new RecordRef(plugins[i].Plugin.Id, entry)).FormKey);
                    if (!objects.ContainsKey(key) && _from.Find(key) is { } hit) objects[key] = hit;
                }
        }
        var placed = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        Place(objects.Values, placed);
        // (an object whose bytes hold a list's FormID may name it as something else than its base)
        foreach (string list in lists)
            if (placed.TryGetValue(list, out var cells)) { _placedLists[list] = cells; _lists += cells.Values.Sum(); }
        _seconds += clock.Elapsed.TotalSeconds;
        return _placedLists;
    }

    /// <summary>Adds the base of each of these placed records with its cell. Returns how many were looked at.</summary>
    int Place(IEnumerable<Hit> records, Dictionary<string, Dictionary<string, int>> into)
    {
        // (a deleted one stands nowhere)
        var hits = records.Where(h => (h.Entry.Flags & 0x20) == 0).ToList();
        var bases = _from.FromBytes<string?>(hits, (raw, ids) => raw.Subrecords.Where(s => s.Signature == "NAME" && s.Length == 4).Select(s => Named(raw, s, 0, ids)).FirstOrDefault(), null);
        for (int i = 0; i < hits.Count; i++)
        {
            if (bases[i] is not { } key) continue;
            string cell = hits[i].Info.Parent is { } parent ? ReportSession.Canon(parent) : "";
            if (!into.TryGetValue(key, out var cells)) into[key] = cells = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            cells[cell] = cells.GetValueOrDefault(cell) + 1;
        }
        return hits.Count;
    }

    /// <summary>The leveled lists of actors and the actors with a template: for each actor, what names it.</summary>
    void ReadHolders()
    {
        if (_namedBy != null) return;
        var clock = Stopwatch.StartNew();
        _namedBy = new Dictionary<string, List<(string, Hit, bool)>>(StringComparer.OrdinalIgnoreCase);
        var templated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string signature in new[] { "LVLN", "LVLC", "NPC_", "CREA" })
        {
            var winners = _from.Winners(signature).ToList();
            _holders += winners.Count;
            bool list = signature is "LVLN" or "LVLC";
            var named = _from.FromBytes<List<string>?>(winners.Select(w => w.Value).ToList(), (raw, ids) =>
            {
                List<string>? keys = null;
                foreach (var s in raw.Subrecords)
                    // An entry's record is at byte 4 in all six games (LVLO). A template is one FormID (TPLT); Fallout 4 and Starfield
                    // have one more for each part of the actor (TPTA)
                    if (list ? s.Signature == "LVLO" && s.Length >= 8 : s.Signature == "TPLT" && s.Length == 4) Add(s, list ? 4 : 0);
                    else if (!list && s.Signature == "TPTA") for (int at = 0; at + 4 <= s.Length; at += 4) Add(s, at);
                return keys;
                void Add(RawSubrecord s, int at)
                {
                    if (Named(raw, s, at, ids) is { } key && !(keys ??= new List<string>()).Contains(key, StringComparer.OrdinalIgnoreCase)) keys.Add(key);
                }
            }, null);
            for (int i = 0; i < winners.Count; i++)
                foreach (string target in named[i] ?? new List<string>())
                {
                    if (!list) templated.Add(winners[i].Key);
                    if (!_namedBy.TryGetValue(target, out var holders)) _namedBy[target] = holders = new List<(string, Hit, bool)>();
                    holders.Add((winners[i].Key, winners[i].Value, !list));
                }
        }
        _templated = templated;
        _seconds += clock.Elapsed.TotalSeconds;
    }

    /// <summary>The record a FormID in a subrecord names, as a FormKey. Null for none, or one that can't be told.</summary>
    static string? Named(RawRecord raw, RawSubrecord sub, int at, FormIdResolver ids)
    {
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(raw.Content(sub)[at..]);
        return id != 0 && ids.TryResolve(id, out string owner, out uint local) ? $"{local:X6}:{owner}" : null;
    }

    /// <summary>The template an actor takes this part from: its flag among what it takes from templates, and the template
    /// (Fallout 4 and Starfield may name another one for a part than the default). Null: it has its own, for want of the flag
    /// or of a template. Each actor is read once, and one that names no template isn't read once that is known.</summary>
    string? TemplateOf(string key, Hit actor, ActorPart part)
    {
        if (_takes.TryGetValue(key, out var have)) return have[(int)part];
        var takes = new string?[_answers.Length];
        _takes[key] = takes;
        if ((_templated != null && !_templated.Contains(key)) || _from.Read(actor) is not { } view) return null;
        var j = view.Json;
        var flags = (j["Configuration"] as JsonObject)?["TemplateFlags"] ?? j["UseTemplateActors"];
        var names = flags is JsonArray a ? a.Select(ReportSession.Str).ToList() : new List<string?> { ReportSession.Str(flags) };
        foreach (var p in Enum.GetValues<ActorPart>())
        {
            var (flag, named) = p == ActorPart.Factions ? ("Factions", "FactionsTemplate") : p == ActorPart.DeathItem && !GameInfo.IsStarfield ? ("Traits", "TraitTemplate") : ("Inventory", "InventoryTemplate");
            if (!names.Contains(flag)) continue;
            var own = (j["TemplateActors"] as JsonObject)?[named];
            if (ReportSession.IsLink(own, out var template) || ReportSession.IsLink(j["Template"] ?? j["DefaultTemplate"], out template)) takes[(int)p] = ReportSession.Canon(template);
        }
        return takes[(int)part];
    }
}
