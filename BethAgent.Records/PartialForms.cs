// Partial forms laid over the version under them (GAPS S286). "The record the game has" below means this one.
//
// What the game takes of a partial form, read in the code of Fallout 4 and Starfield (GAPS S291; not watched in a running game):
// nothing of a cell, topic or quest itself; of a worldspace only bounds wider than the ones there; of a location every field, its
// special references and unique people added to those there. Mutagen's MergeOnto does so from 0.55.0-rebuild.9 on. For Skyrim it
// lays every field the partial form holds over the version under it, as xEdit shows it: how much of that the game takes isn't known.
//
// Partial forms. A record with the header flag 0x4000 of a type that can be one holds only
// what its plugin changes; the game keeps the version before it for the rest. Where BethAgent speaks of the record the game has
// (the winner), such a record is laid over the version under it with Mutagen's MergeOnto; where a plugin's own version is asked
// for, it is given as written.
//
// The version under it: the one before it in the load order. xEdit's conflict view does so (Core/wbConflict.pas: where a partial
// form lacks an element it goes back to the version before it in the list of all versions); nothing proves it in a running game.
// (compare and check speak of what a plugin was built on, and take the last of the plugin's own masters: CompareSession.Effective.)
//
// Which types: those Mutagen marks in the game (IsPartialFormable, asked with CanBePartialForm); there is no list of them here. On
// another type the flag means something else.
using BethAgent.Index;
using Mutagen.Bethesda.Plugins.Records;

namespace BethAgent.Records;

/// <summary>A winning partial form and what lies under it.</summary>
/// <param name="Top">The partial form that wins.</param>
/// <param name="Under">The versions it lies on, the nearest first: partial forms, and last the whole one. When it can't be merged, what was found on the way.</param>
/// <param name="Why">Why it can't be laid over anything, as the end of a sentence: "no version under it". Null: it can.</param>
/// <param name="PassedOver">Plugins whose version lies between them and that Mutagen refuses to read.</param>
public sealed record PartialChain(RecordRef Top, IReadOnlyList<RecordRef> Under, string? Why, IReadOnlyList<string> PassedOver);

/// <summary>Winning partial forms, by the header index alone: no record is read.</summary>
public static class PartialForms
{
    /// <summary>The record header's flag of a partial form.</summary>
    public const uint Flag = 0x4000;
    const uint Deleted = 0x20;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Formable = new(StringComparer.Ordinal);

    /// <summary>Records of this signature can be partial forms (Mutagen's IsPartialFormable).</summary>
    public static bool CanBe(RecordSchema schema, string signature) => Formable.GetOrAdd(signature, sig =>
        schema.TypesOf(sig).Any(t => typeof(GameMod).Assembly.GetType($"{GameInfo.Namespace}I{t}Getter") is { } g && PartialFormMixIn.CanBePartialForm(g)));

    /// <summary>What a winning partial form lies on. Null: the record is no partial form, or not the version the game uses.</summary>
    public static PartialChain? Winner(HeaderIndex index, RecordSchema schema, RecordRef r)
    {
        var p = index.Plugins[r.Plugin];
        var e = p.Segment![r.Entry];
        if ((e.Flags & Flag) == 0) return null;
        string sig = p.Segment.SignatureOf(e);
        if (!CanBe(schema, sig) || !index.IsWinner(r)) return null;
        var under = new List<RecordRef>(); var passed = new List<string>();
        PartialChain Not(string why) => new(r, under, why, passed);
        if ((e.Flags & Deleted) != 0) return Not("it deletes the record");
        if (index.Versions(index.FormKeyOf(r)) is not { } versions) return Not("no version under it");
        for (int i = versions.Holders.ToList().IndexOf(r) - 1; i >= 0; i--)
        {
            var h = versions.Holders[i];
            var hp = index.Plugins[h.Plugin];
            if (h.Plugin == r.Plugin || !hp.Order.Enabled || hp.CantLoad) continue;
            // (the game has the version of a plugin Mutagen refuses; it can't be read here)
            if (hp.LeftOut != null) { passed.Add(hp.Name); continue; }
            var he = hp.Segment![h.Entry];
            if (!hp.Segment.SignatureOf(he).Equals(sig, StringComparison.Ordinal)) return Not($"the version under it, {hp.Name}'s, is of another type ({hp.Segment.SignatureOf(he)})");
            if ((he.Flags & Deleted) != 0) return Not($"the version under it, {hp.Name}'s, is deleted");
            under.Add(h);
            if ((he.Flags & Flag) == 0) return new(r, under, null, passed);
        }
        return Not(under.Count == 0 ? "no version under it" : $"nothing but {(under.Count == 1 ? "another partial form" : "other partial forms")} under it");
    }

    /// <summary>The winning partial forms of a signature among these plugins.</summary>
    public static IEnumerable<RecordRef> Winners(HeaderIndex index, RecordSchema schema, string signature, IEnumerable<IndexedPlugin> plugins)
    {
        if (!CanBe(schema, signature)) yield break;
        foreach (var p in plugins)
        {
            if (!p.InPlay || p.Segment is not { } seg) continue;
            foreach (int i in seg.EntriesOf(signature))
                if ((seg[i].Flags & Flag) != 0 && index.IsWinner(new RecordRef(p.Id, i))) yield return new RecordRef(p.Id, i);
        }
    }

    /// <summary>"SFBGS00D.esm's partial form over Starfield.esm's version", with the partial forms between them and the plugins passed over.</summary>
    public static string Say(HeaderIndex index, PartialChain chain)
    {
        string Name(RecordRef r) => index.Plugins[r.Plugin].Name;
        string passed = chain.PassedOver.Count == 0 ? "" : $" ({string.Join(", ", chain.PassedOver)}, which Mutagen refuses, passed over)";
        if (chain.Why != null) return $"{Name(chain.Top)}'s partial form, as written: {chain.Why}{passed}";
        string between = string.Concat(chain.Under.Take(chain.Under.Count - 1).Select(r => $" over {Name(r)}'s partial form"));
        return $"{Name(chain.Top)}'s partial form{between} over {Name(chain.Under[^1])}'s version{passed}";
    }

    /// <summary>Whether a partial form of this signature gives the record's own fields (its EditorID, its name): in Fallout 4 and
    /// Starfield only a location's does.</summary>
    public static bool GivesFields(string signature)
    {
#if GAME_FALLOUT4 || GAME_STARFIELD
        return signature is not ("CELL" or "DIAL" or "QUST" or "WRLD");
#else
        _ = signature; return true;
#endif
    }

    /// <summary>Why the game doesn't have a field that a partial form of this signature holds; null where it takes what one holds.</summary>
    public static string? NotTaken(string signature) => GivesFields(signature) ? null
        : signature == "WRLD" ? "the game takes only wider bounds of a partial worldspace" : $"the game takes nothing of a partial {(signature == "CELL" ? "cell" : signature == "DIAL" ? "topic" : "quest")} itself";

    /// <summary>What the game takes of a partial form of this signature, as a sentence for the note on a record shown laid together.</summary>
    public static string GameTakes(string signature)
    {
#if GAME_FALLOUT4 || GAME_STARFIELD
        const string By = " (read in the game's code, not watched in a running game)";
        string? kind = signature switch { "CELL" => "cell", "DIAL" => "topic", "QUST" => "quest", _ => null };
        if (kind != null) return $"The game takes nothing of a partial {kind} itself, only the records inside it{By}: every field is that of the version under it.";
        if (signature == "WRLD") return $"The game takes only wider bounds of a partial worldspace, and the records inside it{By}: every other field is that of the version under it.";
        if (signature == "LCTN") return $"The game takes every field a partial location holds, and adds its special references and unique people to those that are there{By}.";
#endif
        return "The game may use less of a partial form than that.";
    }

    /// <summary>The EditorID of the record the game has: the winning version's own, or, where that is a partial form that leaves it out
    /// (or that the game takes no field of), that of the version under it.</summary>
    public static string? EditorIdOf(HeaderIndex index, RecordSchema schema, RecordRef r)
    {
        var seg = index.Plugins[r.Plugin].Segment!;
        string? own = seg.EditorId(r.Entry);
        if (own != null && ((seg[r.Entry].Flags & Flag) == 0 || GivesFields(seg.SignatureOf(seg[r.Entry])))) return own;
        return (Winner(index, schema, r) is { Why: null } chain ? EditorIdUnder(index, chain) : null) ?? own;
    }

    /// <summary>The EditorID of the nearest version under a partial form that has one.</summary>
    public static string? EditorIdUnder(HeaderIndex index, PartialChain chain) =>
        (GivesFields(index.Plugins[chain.Top.Plugin].Segment!.SignatureOf(index.Plugins[chain.Top.Plugin].Segment![chain.Top.Entry])) ? chain.Under : chain.Under.Reverse()).Select(u => index.Plugins[u.Plugin].Segment!.EditorId(u.Entry)).FirstOrDefault(e => e != null);

    /// <summary>The in-game name of the record the game has: the winning version's own, or, where that is a partial form that leaves
    /// its name out, the name of the version under it.</summary>
    public static string? NameOf(HeaderIndex index, RecordSchema schema, RecordRef r, Mutagen.Bethesda.Strings.Language language = Mutagen.Bethesda.Strings.Language.English, string? dataFolder = null)
    {
        var seg = index.Plugins[r.Plugin].Segment!;
        string? own = RecordNames.Of(index.Plugins[r.Plugin], r.Entry, schema, language, dataFolder);
        if (own != null && ((seg[r.Entry].Flags & Flag) == 0 || GivesFields(seg.SignatureOf(seg[r.Entry])))) return own;
        if (Winner(index, schema, r) is not { Why: null } chain) return own;
        // (where the game takes no field of a partial form: the name of the whole version alone, none when that has none)
        return GivesFields(seg.SignatureOf(seg[r.Entry])) ? chain.Under.Select(u => RecordNames.Of(index.Plugins[u.Plugin], u.Entry, schema, language, dataFolder)).FirstOrDefault(n => n != null)
            : RecordNames.Of(index.Plugins[chain.Under[^1].Plugin], chain.Under[^1].Entry, schema, language, dataFolder);
    }
}

public sealed partial class RecordEngine
{
    /// <summary>Records of this signature can be partial forms (Mutagen's IsPartialFormable).</summary>
    public bool CanBePartial(string signature) => PartialForms.CanBe(Schema, signature);

    /// <summary>What a winning partial form lies on. Null: the record is no partial form, or not the version the game uses.</summary>
    public PartialChain? PartialWinner(RecordRef r) => PartialForms.Winner(Index, Schema, r);

    /// <summary>
    /// The record the game has: a winning partial form laid over the versions under it, from the last whole one up. Any other record,
    /// and one that can't be laid over anything, as <see cref="Load(RecordRef)"/> reads it.
    /// The plugins of <paramref name="chain"/> must be open when several threads read (<see cref="OpenPartial"/>).
    /// One that Mutagen doesn't merge comes as written, with the reason (<see cref="LoadedRecord.NotLaid"/>): a version under it that it
    /// can't read, or another FormKey there (an ID above a light plugin's size: the header index and the game cut it, Mutagen doesn't).
    /// </summary>
    public LoadedRecord LoadAsGame(RecordRef r, PartialChain? chain)
    {
        var top = Load(r);
        if (chain is not { Why: null }) return top;
        LoadedRecord With(IMajorRecordGetter record, PartialChain? laid, PartialChain? notLaid, List<LoadedRecord>? pieces) => new()
        {
            Ref = top.Ref, Info = top.Info, Type = top.Type, Record = record, Route = top.Route, Session = top.Session, Children = top.Children, Partial = laid, NotLaid = notLaid, Pieces = pieces,
        };
        var pieces = new List<LoadedRecord> { top };
        try
        {
            foreach (var u in chain.Under) pieces.Add(LoadAlone(u));
            var record = pieces[^1].Record;
            for (int i = pieces.Count - 2; i >= 0; i--) record = pieces[i].Record.MergeOnto(record);
            return With(record, chain, null, pieces);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            string over = Index.Plugins[chain.Under[Math.Min(pieces.Count, chain.Under.Count) - 1].Plugin].Name;
            return With(top.Record, null, chain with { Why = $"it can't be laid over {over}'s version ({e.Message.Split('\n')[0].Trim().TrimEnd('.')})" }, null);
        }
    }

    /// <summary>The version a field of a merged record comes from: the first of its pieces, the partial form that wins first, whose
    /// field reads the same. A record that isn't merged is its own.</summary>
    /// <param name="field">The field's first name: "Name", "Stages".</param>
    public LoadedRecord HomeOf(LoadedRecord rec, string field)
    {
        if (rec.Pieces is not { } pieces) return rec;
        var (merged, of) = rec.PieceFields ??= (Json(rec), pieces.Select(p => Json(p)).ToList());
        int at = of.FindIndex(p => System.Text.Json.Nodes.JsonNode.DeepEquals(p[field], merged[field]));
        return at < 0 ? rec : pieces[at];
    }

    /// <summary>A plugin that isn't localized but ships strings tables: each tagged text of the record's JSON with what the tables of the
    /// plugin it comes from hold for it (GAPS S190, TagTexts.cs).</summary>
    public void AddTables(LoadedRecord rec, System.Text.Json.Nodes.JsonObject json)
    {
        if (rec.Partial == null) { if (!rec.Session.Localized) TagTexts.AddTables(json, () => rec.Session.TagTexts); return; }
        foreach (var (name, node) in json.ToList()) TagTexts.AddTables(node, () => HomeOf(rec, name).Session is { Localized: false } own ? own.TagTexts : null);
    }

    /// <summary>The same for one caller: finds what lies under it.</summary>
    public LoadedRecord LoadAsGame(RecordRef r) => LoadAsGame(r, PartialWinner(r));

    /// <summary>
    /// Whether the game has a field of this version, though a partial form of a later plugin wins: null when no partial form lies
    /// over it, else whether the field (its first name, "Aliases" of "Aliases[2].Items") reads the same in the merged record.
    /// </summary>
    /// <param name="chain">The winning partial form over it. With a Why: it couldn't be laid over this version (null is given).</param>
    public bool? KeptInGame(RecordRef r, string field, out PartialChain? chain)
    {
        chain = null;
        var info = Index.Describe(r);
        if (info.Unresolved || !CanBePartial(info.Signature) || Index.Versions(info.FormKey) is not { Winner: >= 0 } v) return null;
        if (PartialWinner(v.Holders[v.Winner]) is not { Why: null } c || !c.Under.Contains(r)) return null;
        chain = c;
        string name = field[..(field.IndexOfAny(new[] { '.', '[', '{' }) is >= 0 and var cut ? cut : field.Length)];
        OpenPartial(c); Sessions.Get(Index.Plugins[c.Top.Plugin].Name);
        var game = LoadAsGame(c.Top, c);
        if (game.NotLaid != null) { chain = game.NotLaid; return null; }
        return System.Text.Json.Nodes.JsonNode.DeepEquals(Json(game)[name], Json(LoadAlone(r))[name]);
    }

    /// <summary>Why the game doesn't have this field of the version that wins, though it wins: it is a partial form of a type the game takes
    /// no field of (<see cref="PartialForms.NotTaken"/>), and the record under it has another. Null: it has it, or nothing is known.</summary>
    public string? NotTakenInGame(RecordRef r, string field)
    {
        var seg = Index.Plugins[r.Plugin].Segment!;
        if ((seg[r.Entry].Flags & PartialForms.Flag) == 0 || PartialForms.NotTaken(seg.SignatureOf(seg[r.Entry])) is not { } why || PartialWinner(r) is not { Why: null } c) return null;
        OpenPartial(c); Sessions.Get(Index.Plugins[c.Top.Plugin].Name);
        var game = LoadAsGame(c.Top, c);
        if (game.NotLaid != null) return null;
        string name = field[..(field.IndexOfAny(new[] { '.', '[', '{' }) is >= 0 and var cut ? cut : field.Length)];
        return System.Text.Json.Nodes.JsonNode.DeepEquals(Json(game)[name], Json(LoadAlone(r))[name]) ? null : why;
    }

    /// <summary>Opens the plugins under a partial form, on the caller's thread.</summary>
    public void OpenPartial(PartialChain chain)
    {
        foreach (var r in chain.Under) Sessions.Get(Index.Plugins[r.Plugin].Name);
    }
}
