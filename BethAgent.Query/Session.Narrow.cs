// Which record types each place of Records, Links, Conditions and Forms in a statement is held to (GAPS S282). A place is
// one table in one SELECT; a comparison holds it only when no row can come from it that fails the comparison:
//   - it stands in the WHERE of that SELECT, or in the ON of an inner join there, or in the ON of a LEFT JOIN when the place
//     is the joined table (the other side keeps its rows whatever the ON says);
//   - it is one of the ANDed conditions, or each branch of an OR has one (WHERE Type = 'Weapon' OR Type = 'Armor').
// What holds: a type (Type, FromType, Sig), a record (FormKey, FromKey, EditorID), what a link points at (ToKey), and an
// equality with a table that is itself held: a record type's own view, or Forms and Records by the record they share.
// Anything else leaves the place open, and every type is read for it: slower, never short. Until 1.1 one comparison
// anywhere in the statement held every place, so a second SELECT, an OR or a LEFT JOIN gave rows too few.
using BethAgent.Index;

namespace BethAgent.Query;

public sealed partial class QueryEngine
{
    sealed partial class Session
    {
        /// <summary>The types a place is held to. Named: asked for by type, read even when big. Types may be fewer than what a
        /// ToKey needs: those are found by the link indexes (AutoReads' LinkTarget).</summary>
        sealed class Held
        {
            public readonly HashSet<string> Types = new(StringComparer.Ordinal), Named = new(StringComparer.Ordinal);
            /// <summary>Those of <see cref="Types"/> whose rows it needs whatever they point at (no ToKey beside them): an index of who
            /// links to one record can't stand in for reading them.</summary>
            public readonly HashSet<string> Whole = new(StringComparer.Ordinal);
            /// <summary>The records it is held to, when it is by records (FormKeys): what a link joined to it points at.</summary>
            public HashSet<string>? Records;
            /// <summary>Links joined to records that are named: the records its links must point at.</summary>
            public readonly HashSet<string> Targets = new(StringComparer.OrdinalIgnoreCase);
            /// <summary>Links it needs come from types that aren't among <see cref="Types"/>: those that link to a target, which only the link
            /// indexes know. A table joined to such links by their record can't be held to these types (GAPS S289).</summary>
            public bool Open;
            public static Held Join(Held a, Held b)
            {
                var h = new Held { Open = a.Open || b.Open };
                h.Types.UnionWith(a.Types); h.Types.UnionWith(b.Types); h.Named.UnionWith(a.Named); h.Named.UnionWith(b.Named); h.Whole.UnionWith(a.Whole); h.Whole.UnionWith(b.Whole);
                h.Targets.UnionWith(a.Targets); h.Targets.UnionWith(b.Targets);
                if (a.Records != null && b.Records != null) h.Records = new HashSet<string>(a.Records.Concat(b.Records), StringComparer.OrdinalIgnoreCase);
                return h;
            }
            /// <summary>Two conditions that both hold: the types of the one, of which only the links to the other's targets are needed;
            /// else the narrower of the two.</summary>
            public static Held Both(Held a, Held b)
            {
                if (a.Targets.Count == 0 && b.Targets.Count > 0) (a, b) = (b, a);
                if (a.Targets.Count > 0 && b.Targets.Count == 0)
                {
                    var h = new Held { Records = b.Records };
                    h.Targets.UnionWith(a.Targets); h.Types.UnionWith(b.Types); h.Named.UnionWith(b.Named);
                    return h;
                }
                if (a.Open != b.Open) return a.Open ? b : a;
                return b.Types.Count < a.Types.Count || b.Types.Count == a.Types.Count && a.Records == null && b.Records != null ? b : a;
            }
        }

        Dictionary<string, HashSet<string>>? _sharing;
        /// <summary>The types that have a record under the FormKey of a record of this type: an override built for an older version of its
        /// master may be of another type than its base, and one plugin may hold two records under one FormKey. A join by FormKey reaches both.</summary>
        IEnumerable<string> SharingKeys(string signature)
        {
            if (_sharing == null)
            {
                _sharing = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                void Share(IEnumerable<string> types)
                {
                    var sigs = types.ToHashSet(StringComparer.Ordinal);
                    if (sigs.Count > 1) foreach (string s in sigs) { if (!_sharing.TryGetValue(s, out var with)) _sharing[s] = with = new HashSet<string>(StringComparer.Ordinal); with.UnionWith(sigs); }
                }
                foreach (var p in _members)
                {
                    foreach (int entry in p.Problems.TypeMismatches.Concat(p.Problems.SameRecordTwice).Distinct())
                        if (Index.Versions(Index.Describe(new RecordRef(p.Id, entry)).FormKey) is { } versions)
                            Share(versions.Holders.Where(h => _members.Contains(Index.Plugins[h.Plugin])).Select(h => Index.Describe(h).Signature));
                    if (p.Problems.Duplicates > 0)
                        foreach (var same in Enumerable.Range(0, p.Segment!.Count).Select(i => Index.Describe(new RecordRef(p.Id, i))).GroupBy(d => d.FormKey, StringComparer.OrdinalIgnoreCase))
                            Share(same.Select(d => d.Signature));
                }
            }
            return _sharing.TryGetValue(signature, out var others) ? others : Array.Empty<string>();
        }

        sealed class Shape
        {
            sealed record Place(string Table, string Alias, int At, int Select, bool LeftOf);
            /// <summary>A WHERE or an ON: its tokens, and for a LEFT JOIN's ON the one place it holds (-1: every place).</summary>
            sealed record Clause(int From, int To, int Only);
            /// <summary>Unclear: it has a join in brackets, whose tables aren't taken apart here: nothing in it is held. Kept: a RIGHT, FULL
            /// or NATURAL join, which may keep rows of any table without a partner.</summary>
            sealed class Select { public int Start, End, Depth, Outer = -1; public bool Unclear, Kept; public readonly List<int> Places = new(); public readonly List<Clause> Clauses = new(); }

            readonly List<Tok> _t;
            readonly Session _s;
            readonly List<Place> _places = new();
            readonly List<Select> _selects = new();
            readonly Held?[] _held;
            /// <summary>The statement's own WITH names: such a name is that part, not the record type of the same name.</summary>
            readonly HashSet<string> _with;
            /// <summary>Every place of the three was found. A place that isn't could need any type.</summary>
            public bool Judged { get; }

            static readonly HashSet<string> Ends = new(StringComparer.OrdinalIgnoreCase)
                { "LEFT", "RIGHT", "FULL", "INNER", "CROSS", "NATURAL", "JOIN", "WHERE", "GROUP", "ORDER", "LIMIT", "HAVING", "WINDOW", "UNION", "EXCEPT", "INTERSECT" };

            Tok At(int i) => i >= 0 && i < _t.Count ? _t[i] : new Tok(TokKind.Punct, ";", 0, 0, 0);

            public Shape(Session s, List<Tok> toks)
            {
                _s = s; _t = toks; _with = SqlText.WithNames(toks);
                for (int i = 0; i < _t.Count; i++)
                    if (_t[i].Is("SELECT"))
                    {
                        int d = _t[i].Depth, e = i + 1;
                        while (e < _t.Count && _t[e].Depth >= d && !(_t[e].Depth == d && (_t[e].Is("UNION") || _t[e].Is("EXCEPT") || _t[e].Is("INTERSECT") || _t[e].IsPunct(";")))) e++;
                        _selects.Add(new Select { Start = i, End = e, Depth = d });
                    }
                for (int k = 0; k < _selects.Count; k++)
                {
                    for (int o = k - 1; o >= 0; o--) if (_selects[o].Start < _selects[k].Start && _selects[k].Start < _selects[o].End && _selects[o].Depth < _selects[k].Depth) { _selects[k].Outer = o; break; }
                    Read(k);
                }
                _held = new Held?[_places.Count];
                // Each name of the three that stands where a table can, counted another way: not a column, an alias or a WITH name
                int named = Enumerable.Range(0, _t.Count).Count(i => Three(_t[i]) && !At(i + 1).IsPunct(".") && !At(i + 1).IsPunct("(") && (At(i - 1).Is("FROM") || At(i - 1).Is("JOIN") || At(i - 1).IsPunct(",") || At(i - 1).IsPunct("(") || At(i - 1).IsPunct(".")));
                Judged = named > 0 && named == _places.Count(p => p.Table is "Records" or "Links" or "Conditions" || p.Table.ToLowerInvariant() is "records" or "links" or "conditions");
                // A record type's own view, or a list of it, holds that type's records and no others
                for (int p = 0; p < _places.Count; p++)
                    if (_places[p].Table.Length > 0 && _s._e.Views.Find(_places[p].Table) is { } view)
                    {
                        var h = new Held();
                        foreach (string t in _s._e.Views.Catalog(view.Root).Typed.Types) if (_s._e._schema.SignatureOf(t) is { } sig) { h.Types.Add(sig); h.Named.Add(sig); h.Whole.Add(sig); }
                        _held[p] = h;
                    }
                // Until nothing more is held: a place joined to one held by its own comparison is held by that
                for (bool more = true; more;)
                {
                    more = false;
                    for (int p = 0; p < _places.Count; p++)
                    {
                        if (_selects[_places[p].Select].Unclear) continue;
                        bool view = _held[p] != null && _s._e.Views.Find(_places[p].Table) != null;
                        if (_held[p] != null && !(view && _held[p]!.Records == null)) continue;
                        Held? best = null;
                        // (its own SELECT's clauses alone: a condition of the SELECT around it, or of one inside it, holds other rows)
                        foreach (var c in _selects[_places[p].Select].Clauses)
                            if ((c.Only < 0 || c.Only == p) && Any(c.From, c.To, _selects[_places[p].Select].Depth, p) is { } h) best = best == null ? h : Held.Both(best, h);
                        if (Member(p) is { } member) best = best == null ? member : Held.Both(best, member);
                        if (best == null) continue;
                        // A view's own type stands; which of its records is what a link joined to it needs
                        if (view) { if (best.Records == null) continue; _held[p]!.Records = best.Records; }
                        else _held[p] = best;
                        more = true;
                    }
                }
            }

            /// <summary>The tables and the clauses of one SELECT.</summary>
            void Read(int k)
            {
                var s = _selects[k]; int d = s.Depth;
                bool inFrom = false, left = false, whole = true;
                int last = -1; bool lastLeft = false;
                for (int i = s.Start + 1; i < s.End; i++)
                {
                    if (_t[i].Depth != d) continue;
                    var t = _t[i];
                    if (t.Is("RIGHT") || t.Is("FULL") || t.Is("NATURAL")) whole = false;
                    if (t.Is("LEFT")) left = true;
                    else if (t.Is("INNER") || t.Is("CROSS") || t.Is("RIGHT") || t.Is("FULL")) left = false;
                    if (t.Is("FROM")) inFrom = true;
                    else if (t.Is("WHERE"))
                    {
                        inFrom = false;
                        s.Clauses.Add(new Clause(i + 1, Stop(i + 1, s.End, d, false), -1));
                    }
                    else if (t.Is("GROUP") || t.Is("ORDER") || t.Is("LIMIT") || t.Is("HAVING") || t.Is("WINDOW")) inFrom = false;
                    if (inFrom && (t.Is("FROM") || t.Is("JOIN") || t.IsPunct(",")))
                    {
                        lastLeft = t.Is("JOIN") && left; left = false; last = -1;
                        int j = i + 1;
                        if (At(j).IsPunct("(") && !At(j + 1).Is("SELECT") && !At(j + 1).Is("WITH") && !At(j + 1).Is("VALUES")) s.Unclear = true;
                        if (At(j).IsPunct("("))
                        {
                            // A subquery: its own SELECT is read by itself. Here it is a table no comparison can hold
                            while (j < s.End && !(At(j).IsPunct(")") && At(j).Depth == d)) j++;
                            j++;
                            string name = AliasAt(j);
                            last = _places.Count; _places.Add(new Place("", name, i, k, lastLeft)); s.Places.Add(last);
                        }
                        else if (At(j).IsName)
                        {
                            if (At(j + 1).IsPunct(".") && At(j + 2).IsName) j += 2;
                            string table = _with.Contains(At(j).Text) ? "" : At(j).Text, given = AliasAt(j + 1);
                            if (At(j + 1).IsPunct("(")) { table = ""; int d2 = At(j + 1).Depth; j += 2; while (j < s.End && !(At(j).IsPunct(")") && At(j).Depth == d2)) j++; given = AliasAt(j + 1); }   // json_each(…) j
                            last = _places.Count; _places.Add(new Place(table, given.Length > 0 || table.Length > 0 ? given : At(j).Text, j, k, lastLeft)); s.Places.Add(last);
                        }
                    }
                    if (inFrom && t.Is("ON")) s.Clauses.Add(new Clause(i + 1, Stop(i + 1, s.End, d, true), lastLeft ? last : -1));
                }
                // Every row of a joined table is kept in some way there: only the WHERE holds
                s.Kept = !whole;
                if (!whole) s.Clauses.RemoveAll(c => !At(c.From - 1).Is("WHERE"));
            }

            string AliasAt(int j)
            {
                if (At(j).Is("AS")) j++;
                return At(j).IsName && !Ends.Contains(At(j).Text) && !At(j).Is("ON") && !At(j).Is("USING") && !At(j).Is("INDEXED") && !At(j).Is("NOT") && !At(j).Is("AS") ? At(j).Text : "";
            }

            int Stop(int from, int end, int d, bool on)
            {
                int i = from;
                while (i < end && !(_t[i].Depth == d && (_t[i].Kind == TokKind.Word && Ends.Contains(_t[i].Text) && !(_t[i + 1 < _t.Count ? i + 1 : i].IsPunct("(") && (_t[i].Is("LEFT") || _t[i].Is("RIGHT"))) || on && (_t[i].IsPunct(",") || _t[i].Is("ON"))))) i++;
                return i;
            }

            /// <summary>The place a name stands for in one SELECT, or in a SELECT around it; -1: none, or more than one.</summary>
            int Resolve(int select, string table, string column)
            {
                for (int k = select; k >= 0; k = _selects[k].Outer)
                {
                    if (_selects[k].Unclear) return -1;
                    var fit = _selects[k].Places.Where(p => table.Length > 0 ? (_places[p].Alias.Length > 0 ? _places[p].Alias : _places[p].Table).Equals(table, StringComparison.OrdinalIgnoreCase)
                        : _places[p].Table.Length > 0 && Has(_places[p].Table, column)).ToList();
                    if (fit.Count == 1) return fit[0];
                    if (fit.Count > 1) return -1;
                    // (a subquery's columns aren't known: an unqualified name may be one of them)
                    if (table.Length == 0 && _selects[k].Places.Any(p => _places[p].Table.Length == 0 || !Known(_places[p].Table))) return -1;
                }
                return -1;
            }

            bool Known(string table) => Special.Columns(table, true) != null || _s._e.Views.Find(table) != null;
            bool Has(string table, string column) => Special.Columns(table, true)?.Contains(column, StringComparer.OrdinalIgnoreCase)
                ?? (_s._e.Views.Find(table) is { } v && (v.ByName.ContainsKey(column) || v.FixedColumns.Contains(column, StringComparer.OrdinalIgnoreCase)));

            /// <summary>What a whole condition holds a place to; null when some row of the place can pass it whatever it is.</summary>
            Held? Any(int from, int to, int d, int place)
            {
                Held? all = null;
                foreach (var (a, b) in Split(from, to, d, "OR"))
                {
                    if (All(a, b, d, place) is not { } one) return null;
                    all = all == null ? one : Held.Join(all, one);
                }
                return all;
            }

            Held? All(int from, int to, int d, int place)
            {
                Held? best = null;
                foreach (var (a, b) in Split(from, to, d, "AND"))
                {
                    if (One(a, b, d, place) is not { } h) continue;
                    best = best == null ? h : Held.Both(best, h);
                }
                return best;
            }

            /// <summary>The parts of a condition between the ANDs or ORs of its own level: not a BETWEEN's AND, nor one inside CASE … END.</summary>
            IEnumerable<(int From, int To)> Split(int from, int to, int d, string word)
            {
                int start = from, cases = 0; bool between = false;
                for (int i = from; i < to; i++)
                {
                    if (_t[i].Depth != d) continue;
                    if (_t[i].Is("CASE")) cases++;
                    else if (_t[i].Is("END") && cases > 0) cases--;
                    if (cases > 0) continue;
                    if (_t[i].Is("BETWEEN")) { between = true; continue; }
                    if (between && _t[i].Is("AND")) { between = false; continue; }
                    if (!_t[i].Is(word)) continue;
                    yield return (start, i);
                    start = i + 1;
                }
                yield return (start, to);
            }

            /// <summary>
            /// The place whose key a subquery gives for "x.FormKey IN (SELECT r.FormKey FROM Records r …)": a row of it whose record isn't
            /// of a type x is held to can't be the one asked for, so it needs x's types alone (GAPS S285). It holds for NOT IN and beside
            /// an OR too, since only the answer of the IN itself is looked at: no more and no fewer keys of x are in the list. But a key
            /// that is NULL would change that answer, so neither place may be on the side a LEFT JOIN fills up; and the subquery gives
            /// this one column, row by row: no aggregate, no group, no LIMIT.
            /// </summary>
            Held? Member(int place)
            {
                var s = _selects[_places[place].Select];
                if (s.Outer < 0 || _places[place].LeftOf || s.Kept || !At(s.Start - 1).IsPunct("(") || !At(s.Start - 2).Is("IN")) return null;
                int i = s.Start + 1;
                if (At(i).Is("DISTINCT") || At(i).Is("ALL")) i++;
                if (Name(i, out int next) is not { } key || !IsKey(place, key.Column) || Resolve(_places[place].Select, key.Table, key.Column) != place) return null;
                if (At(next).Is("AS")) next++;
                if (!At(next).Is("FROM") && !At(++next).Is("FROM")) return null;
                for (int k = next; k < s.End; k++) if (_t[k].Depth == s.Depth && (_t[k].Is("LIMIT") || _t[k].Is("GROUP") || _t[k].Is("HAVING") || _t[k].Is("OFFSET"))) return null;
                // x.FormKey [NOT] IN (: a name that is the whole of the left side
                int end = s.Start - 3;
                if (At(end).Is("NOT")) end--;
                int from = At(end - 1).IsPunct(".") ? end - 2 : end;
                if (Name(from, out int stop) is not { } asked || stop != end + 1) return null;
                var before = At(from - 1);
                if (!(before.IsPunct("(") || before.IsPunct(",") || new[] { "WHERE", "AND", "OR", "NOT", "ON", "WHEN", "SELECT" }.Any(before.Is))) return null;
                var outer = _selects[s.Outer];
                if (outer.Unclear || outer.Kept || Resolve(s.Outer, asked.Table, asked.Column) is not (>= 0 and var x) || _places[x].LeftOf || !IsKey(x, asked.Column) || _held[x] is not { Types.Count: > 0, Open: false } by) return null;
                var h = new Held { Records = by.Records };
                h.Named.UnionWith(by.Named);
                foreach (string sig in by.Types) { h.Types.Add(sig); h.Types.UnionWith(_s.SharingKeys(sig)); }
                h.Whole.UnionWith(h.Types);
                return h;
            }

            /// <summary>The column is the key of the place's own record: FormKey, or of a link FromKey.</summary>
            bool IsKey(int place, string column) => _places[place].Table.Equals("Links", StringComparison.OrdinalIgnoreCase) ? In(column, "FromKey") : In(column, "FormKey");

            /// <summary>One comparison, or a condition in brackets.</summary>
            Held? One(int from, int to, int d, int place)
            {
                while (to > from && _t[to - 1].IsPunct(";")) to--;
                if (to <= from) return null;
                // (…): the condition inside, when the brackets are the whole of it
                if (_t[from].IsPunct("(") && _t[to - 1].IsPunct(")") && Enumerable.Range(from + 1, to - from - 2).All(i => _t[i].Depth > d) && !At(from + 1).Is("SELECT") && !At(from + 1).Is("WITH"))
                    return Any(from + 1, to - 1, d + 1, place);
                // x = 'text' COLLATE NOCASE
                if (to - from >= 3 && _t[to - 2].Is("COLLATE")) to -= 2;
                var left = Name(from, out int next);
                if (left is { } l && (At(next).IsPunct("=") || At(next).IsPunct("==")) && next < to)
                {
                    if (next + 2 == to && _t[next + 1].Kind == TokKind.String) return Resolve(_places[place].Select, l.Table, l.Column) == place ? Value(l.Column, _t[next + 1].Text) : null;
                    if (Name(next + 1, out int after) is { } r && after == to) return Same(place, l, r) ?? Same(place, r, l);
                    return null;
                }
                // 'text' = x
                if (_t[from].Kind == TokKind.String && (At(from + 1).IsPunct("=") || At(from + 1).IsPunct("==")) && Name(from + 2, out int stop) is { } n && stop == to)
                    return Resolve(_places[place].Select, n.Table, n.Column) == place ? Value(n.Column, _t[from].Text) : null;
                // x IN ('a', 'b')
                if (left is { } c && At(next).Is("IN") && At(next + 1).IsPunct("(") && At(to - 1).IsPunct(")") && Resolve(_places[place].Select, c.Table, c.Column) == place)
                {
                    Held? all = null;
                    for (int i = next + 2; i < to - 1; i++)
                    {
                        if (_t[i].IsPunct(",")) continue;
                        if (_t[i].Kind != TokKind.String || Value(c.Column, _t[i].Text) is not { } one) return null;
                        all = all == null ? one : Held.Join(all, one);
                    }
                    return all;
                }
                return null;
            }

            /// <summary>A column name at a token, and the token after it.</summary>
            (string Table, string Column)? Name(int i, out int next)
            {
                next = i;
                if (!At(i).IsName) return null;
                if (At(i + 1).IsPunct(".") && At(i + 2).IsName) { next = i + 3; return (At(i).Text, At(i + 2).Text); }
                if (At(i + 1).IsPunct("(")) return null;
                next = i + 1;
                return ("", At(i).Text);
            }

            static bool In(string column, params string[] names) => names.Contains(column, StringComparer.OrdinalIgnoreCase);

            /// <summary>What a text holds a place's column to.</summary>
            Held? Value(string column, string value)
            {
                var h = new Held();
                if (In(column, TypeColumns))
                {
                    // (a name that is no type matches no row: held to nothing, and AutoReads says so)
                    if (_s.SigOfType(value) is { } sig) { h.Types.Add(sig); h.Named.Add(sig); h.Whole.Add(sig); }
                    return h;
                }
                if (In(column, "ToKey")) { h.Targets.Add(value); h.Open = true; return h; }   // the types that link to it: AutoReads' LinkTarget
                if (In(column, "FormKey", "FromKey", "EditorID"))
                {
                    var refs = new List<RecordRef>();
                    if (In(column, "EditorID")) refs.AddRange(_s.Index.FindEditorId(value));
                    else if (HeaderIndex.TryParseFormKey(value, out _, out _) && _s.Index.Versions(value) is { } v) refs.AddRange(v.Holders);
                    h.Records = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var r in refs) { var info = _s.Index.Describe(r); h.Records.Add(info.FormKey); if (_s._members.Contains(_s.Index.Plugins[r.Plugin])) { h.Types.Add(info.Signature); h.Whole.Add(info.Signature); } }
                    return h;
                }
                return null;
            }

            /// <summary>place.column = other.column: the same record in both, or a link and what it points at.</summary>
            Held? Same(int place, (string Table, string Column) mine, (string Table, string Column) theirs)
            {
                int select = _places[place].Select;
                if (Resolve(select, mine.Table, mine.Column) != place || Resolve(select, theirs.Table, theirs.Column) is not (>= 0 and var other) || other == place || _held[other] is not { } by) return null;
                bool theirRecord = In(theirs.Column, "FormKey") || In(theirs.Column, "FromKey") && _places[other].Table.Equals("Links", StringComparison.OrdinalIgnoreCase);
                if (In(mine.Column, "FormKey", "FromKey") && theirRecord)
                {
                    var h = new Held { Records = by.Records };
                    // (of a link: the record that has it, not what it points at)
                    h.Types.UnionWith(by.Types); h.Named.UnionWith(by.Named);
                    foreach (string sig in by.Types) h.Types.UnionWith(_s.SharingKeys(sig));
                    h.Whole.UnionWith(h.Types);
                    return by.Open ? null : h;
                }
                // Links joined to records that are named: the links that point at them (LinkTarget reads their types)
                if (!In(mine.Column, "ToKey") || !In(theirs.Column, "FormKey") || by.Records is not { Count: <= 64 } keys) return null;
                var to = new Held { Open = true }; to.Targets.UnionWith(keys);
                return to;
            }

            static bool Three(Tok t) => t.IsName && t.Text.ToLowerInvariant() is "records" or "links" or "conditions" && t.IsName;

            /// <summary>Each place of Records, Links and Conditions: what it is held to, or null.</summary>
            public IEnumerable<(string Table, Held? Held)> Three() =>
                Enumerable.Range(0, _places.Count).Where(p => _places[p].Table.ToLowerInvariant() is "records" or "links" or "conditions").Select(p => (_places[p].Table, _held[p]));
        }
    }
}
