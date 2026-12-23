// A small reader of SQL text: words, strings and punctuation with comments left out. It is not a SQL parser. SQLite
// itself decides which tables and columns a statement names (see QueryEngine.Probe); this only splits statements,
// finds text literals and their neighbours, and looks for ORDER BY.
using System.Text;

namespace BethAgent.Query;

enum TokKind { Word, QuotedName, String, Number, Punct }

readonly record struct Tok(TokKind Kind, string Text, int Start, int End, int Depth)
{
    public bool Is(string word) => Kind == TokKind.Word && Text.Equals(word, StringComparison.OrdinalIgnoreCase);
    public bool IsPunct(string p) => Kind == TokKind.Punct && Text == p;
    public bool IsName => Kind is TokKind.Word or TokKind.QuotedName;
}

static class SqlText
{
    /// <summary>The tokens of a SQL text. <c>Text</c> of a string or quoted name is its content, unquoted.</summary>
    public static List<Tok> Tokenize(string sql)
    {
        var list = new List<Tok>();
        int depth = 0, i = 0, n = sql.Length;
        while (i < n)
        {
            char c = sql[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '-' && i + 1 < n && sql[i + 1] == '-') { while (i < n && sql[i] != '\n') i++; continue; }
            if (c == '/' && i + 1 < n && sql[i + 1] == '*') { int e = sql.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? n : e + 2; continue; }
            int start = i;
            if (c == '\'' || c == '"' || c == '`')
            {
                var sb = new StringBuilder();
                i++;
                while (i < n)
                {
                    if (sql[i] == c) { if (i + 1 < n && sql[i + 1] == c) { sb.Append(c); i += 2; continue; } i++; break; }
                    sb.Append(sql[i++]);
                }
                list.Add(new Tok(c == '\'' ? TokKind.String : TokKind.QuotedName, sb.ToString(), start, i, depth));
                continue;
            }
            if (c == '[')
            {
                int e = sql.IndexOf(']', i);
                if (e < 0) e = n - 1;
                list.Add(new Tok(TokKind.QuotedName, sql[(i + 1)..e], start, e + 1, depth));
                i = e + 1;
                continue;
            }
            if (char.IsLetter(c) || c == '_' || c == '$' && i + 1 < n && char.IsLetter(sql[i + 1]) || c == '@' || c == ':' && i + 1 < n && char.IsLetter(sql[i + 1]))
            {
                i++;
                while (i < n && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_' || sql[i] == '$')) i++;
                list.Add(new Tok(TokKind.Word, sql[start..i], start, i, depth));
                continue;
            }
            if (char.IsDigit(c) || c == '.' && i + 1 < n && char.IsDigit(sql[i + 1]))
            {
                i++;
                while (i < n && (char.IsLetterOrDigit(sql[i]) || sql[i] == '.' || (sql[i] is '+' or '-') && (sql[i - 1] is 'e' or 'E'))) i++;
                list.Add(new Tok(TokKind.Number, sql[start..i], start, i, depth));
                continue;
            }
            if (c == '(') { list.Add(new Tok(TokKind.Punct, "(", start, ++i, depth)); depth++; continue; }
            if (c == ')') { depth = Math.Max(0, depth - 1); list.Add(new Tok(TokKind.Punct, ")", start, ++i, depth)); continue; }
            // Two-character operators
            if (i + 1 < n)
            {
                string two = sql.Substring(i, 2);
                if (two is "<>" or "!=" or "<=" or ">=" or "==" or "||" or "->" or "<<" or ">>")
                {
                    if (two == "->" && i + 2 < n && sql[i + 2] == '>') { list.Add(new Tok(TokKind.Punct, "->>", start, i += 3, depth)); continue; }
                    list.Add(new Tok(TokKind.Punct, two, start, i += 2, depth));
                    continue;
                }
            }
            list.Add(new Tok(TokKind.Punct, c.ToString(), start, ++i, depth));
        }
        return list;
    }

    /// <summary>
    /// The names a statement gives its own WITH parts: <c>WITH a AS (…), b(x, y) AS (…)</c> gives a and b. A name
    /// counts when it follows WITH, RECURSIVE or a comma and is followed by AS ( or by a column list and AS (.
    /// </summary>
    public static HashSet<string> WithNames(List<Tok> toks)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i + 2 < toks.Count; i++)
        {
            if (!toks[i].IsName || !(toks[i - 1].Is("WITH") || toks[i - 1].Is("RECURSIVE") || toks[i - 1].IsPunct(","))) continue;
            int j = i + 1;
            if (toks[j].IsPunct("("))
            {
                // a column list: to its closing bracket
                int level = 0;
                for (; j < toks.Count; j++)
                {
                    if (toks[j].IsPunct("(")) level++;
                    else if (toks[j].IsPunct(")") && --level == 0) { j++; break; }
                }
            }
            if (j + 1 < toks.Count && toks[j].Is("AS") && (toks[j + 1].IsPunct("(") || toks[j + 1].Is("MATERIALIZED") || toks[j + 1].Is("NOT"))) names.Add(toks[i].Text);
        }
        return names;
    }

    /// <summary>The names that stand where a table stands: after FROM or JOIN, and after each comma of a FROM list. A bracket there is a subquery, not a name.</summary>
    public static List<string> TableNames(List<Tok> toks)
    {
        var names = new List<string>();
        for (int i = 0; i + 1 < toks.Count; i++)
        {
            if (!(toks[i].Is("FROM") || toks[i].Is("JOIN"))) continue;
            int j = i + 1;
            while (j < toks.Count && toks[j].IsName)
            {
                // schema.name: the name is the last part
                if (j + 2 < toks.Count && toks[j + 1].IsPunct(".") && toks[j + 2].IsName) j += 2;
                names.Add(toks[j].Text);
                j++;
                if (j < toks.Count && toks[j].Is("AS")) j++;
                if (j < toks.Count && toks[j].IsName && !IsClauseWord(toks[j])) j++;   // the alias
                if (j < toks.Count && toks[j].IsPunct(",") && toks[i].Is("FROM")) { j++; continue; }
                break;
            }
        }
        return names;
    }

    /// <summary>The same with the alias each is given ("" when none): "Links l", "Forms AS f".</summary>
    public static List<(string Table, string Alias)> TableAliases(List<Tok> toks)
    {
        var found = new List<(string, string)>();
        for (int i = 0; i + 1 < toks.Count; i++)
        {
            if (!(toks[i].Is("FROM") || toks[i].Is("JOIN"))) continue;
            int j = i + 1;
            while (j < toks.Count && toks[j].IsName)
            {
                if (j + 2 < toks.Count && toks[j + 1].IsPunct(".") && toks[j + 2].IsName) j += 2;
                string table = toks[j++].Text, alias = "";
                if (j < toks.Count && toks[j].Is("AS")) j++;
                if (j < toks.Count && toks[j].IsName && !IsClauseWord(toks[j])) alias = toks[j++].Text;
                found.Add((table, alias));
                if (j < toks.Count && toks[j].IsPunct(",") && toks[i].Is("FROM")) { j++; continue; }
                break;
            }
        }
        return found;
    }

    /// <summary>One SELECT's result columns: each one's own tokens and the name it is given ("" when none), and whether a
    /// star stands among them.</summary>
    sealed record Results(int At, int Depth, List<(List<Tok> Expr, string Name)> Items, bool Star, int End);

    static List<Results> ResultLists(List<Tok> toks)
    {
        var lists = new List<Results>();
        for (int s = 0; s < toks.Count; s++)
        {
            if (!toks[s].Is("SELECT")) continue;
            int depth = toks[s].Depth, i = s + 1;
            if (i < toks.Count && (toks[i].Is("DISTINCT") || toks[i].Is("ALL"))) i++;
            var items = new List<(List<Tok>, string)>();
            bool star = false;
            var one = new List<Tok>();
            void Close()
            {
                if (one.Count == 0) return;
                star |= one[^1].IsPunct("*") && (one.Count == 1 || one[^2].IsPunct("."));
                string name = "";
                // "x AS n", "x n": the last word is the name when what stands before it ends a value
                if (one.Count > 1 && (one[^1].IsName || one[^1].Kind == TokKind.String))
                {
                    if (one[^2].Is("AS")) { name = one[^1].Text; one = one.Take(one.Count - 2).ToList(); }
                    else if (one[^2].IsPunct(")") || one[^2].IsName && !one[^2].Is("NOT") && !one[^2].Is("COLLATE") && !one[^2].Is("IS") || one[^2].Kind is TokKind.String or TokKind.Number) { name = one[^1].Text; one = one.Take(one.Count - 1).ToList(); }
                }
                items.Add((one, name));
                one = new List<Tok>();
            }
            for (; i < toks.Count; i++)
            {
                var t = toks[i];
                if (t.Depth < depth || t.IsPunct(";") || t.IsPunct(")") && t.Depth == depth - 1) break;
                if (t.Depth == depth && (t.Is("FROM") || IsClauseWord(t))) break;
                if (t.Depth == depth && t.IsPunct(",")) { Close(); continue; }
                one.Add(t);
            }
            Close();
            lists.Add(new Results(s, depth, items, star, i));
        }
        return lists;
    }

    /// <summary>
    /// Every name the statement gives a column: its own, and those a result column passes it on under ("FormKey AS RefKey"
    /// in a subquery, the column list of a WITH part or a view, the first SELECT of a UNION). A comparison of any of them
    /// is one of the column: "placed.RefKey = a.ForcedReference" was seen as none, and the view was read for another
    /// view's FormKey alone (GAPS S278). Null when a star keeps the places from being told.
    /// </summary>
    public static HashSet<string>? NamesOf(List<Tok> toks, string column)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { column };
        var lists = ResultLists(toks);
        bool Is(List<Tok> e) => (e.Count == 1 || e.Count == 3 && e[1].IsPunct(".")) && e[^1].IsName && names.Contains(e[^1].Text);
        for (int had = 0; had != names.Count;)
        {
            had = names.Count;
            foreach (var l in lists)
                foreach (var (expr, name) in l.Items)
                    if (name.Length > 0 && Is(expr)) names.Add(name);
            for (int k = 0; k < lists.Count; k++)
            {
                var l = lists[k];
                // The names from outside: a column list before "AS (" or "AS", or the first SELECT of a compound
                List<string>? heads = null; bool blind = false;
                int b = l.At - 1;
                if (b >= 0 && toks[b].IsPunct("(")) b--;
                while (b >= 0 && (toks[b].Is("MATERIALIZED") || toks[b].Is("NOT"))) b--;
                if (b >= 1 && toks[b].Is("AS") && toks[b - 1].IsPunct(")"))
                {
                    int open = b - 2;
                    while (open >= 0 && !(toks[open].IsPunct("(") && toks[open].Depth == toks[b - 1].Depth)) open--;
                    if (open >= 1 && toks[open - 1].IsName) heads = toks.Skip(open + 1).Take(b - 1 - open - 1).Where(t => t.IsName || t.Kind == TokKind.String).Select(t => t.Text).ToList();
                }
                else if (k > 0)
                {
                    int f = l.At - 1;
                    if (f >= 0 && toks[f].Is("ALL")) f--;
                    if (f >= 0 && (toks[f].Is("UNION") || toks[f].Is("INTERSECT") || toks[f].Is("EXCEPT")))
                    {
                        // Back to the first SELECT of the compound at this depth
                        int first = k - 1;
                        for (int m = k - 1; m >= 0; m--)
                        {
                            if (lists[m].Depth != l.Depth) continue;
                            if (toks.Skip(lists[m].At).Take(l.At - lists[m].At).Any(t => t.Depth < l.Depth)) break;
                            first = m;
                        }
                        blind = lists[first].Star;
                        heads = lists[first].Items.Select(x => x.Name.Length > 0 ? x.Name : x.Expr.Count > 0 && x.Expr[^1].IsName ? x.Expr[^1].Text : "").ToList();
                    }
                }
                if (heads == null) continue;
                if (l.Star || blind) return null;
                for (int i = 0; i < Math.Min(heads.Count, l.Items.Count); i++)
                    if (heads[i].Length > 0 && Is(l.Items[i].Expr)) names.Add(heads[i]);
            }
        }
        return names;
    }

    static bool IsClauseWord(Tok t) => t.Kind == TokKind.Word && (t.Is("WHERE") || t.Is("JOIN") || t.Is("LEFT") || t.Is("INNER") || t.Is("CROSS") || t.Is("NATURAL") || t.Is("ON") || t.Is("USING")
        || t.Is("GROUP") || t.Is("ORDER") || t.Is("LIMIT") || t.Is("UNION") || t.Is("EXCEPT") || t.Is("INTERSECT") || t.Is("HAVING") || t.Is("WINDOW") || t.Is("RIGHT") || t.Is("FULL") || t.Is("OUTER"));

    /// <summary>The statements of a SQL text, cut at each <c>;</c> that is outside strings, names and comments.</summary>
    public static List<string> SplitStatements(string sql)
    {
        var parts = new List<string>();
        int from = 0;
        foreach (var t in Tokenize(sql))
        {
            if (!t.IsPunct(";")) continue;
            string s = sql[from..t.Start].Trim();
            if (HasContent(s)) parts.Add(s);
            from = t.End;
        }
        string last = sql[from..].Trim();
        if (HasContent(last)) parts.Add(last);
        return parts;
    }

    static bool HasContent(string s) => Tokenize(s).Count > 0;

    /// <summary>True when the statement's outermost SELECT has an ORDER BY.</summary>
    public static bool HasTopLevelOrderBy(List<Tok> toks)
    {
        for (int i = 0; i + 1 < toks.Count; i++)
            if (toks[i].Depth == 0 && toks[i].Is("ORDER") && toks[i + 1].Is("BY")) return true;
        return false;
    }

    /// <summary>A text as an SQL literal. A NUL character ends SQLite's reading of the statement ("unrecognized token"),
    /// so a text that holds one is written in parts, each NUL as char(0): the empty record type's four NULs, an Oblivion
    /// spell effect's MagicEffect default (GAPS S252).</summary>
    public static string Literal(string s)
    {
        if (!s.Contains('\0')) return "'" + s.Replace("'", "''") + "'";
        var parts = s.Split('\0').Select(x => x.Length == 0 ? null : "'" + x.Replace("'", "''") + "'").ToList();
        var sb = new System.Text.StringBuilder("(");
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i] != null) sb.Append(sb.Length > 1 ? " || " : "").Append(parts[i]);
            if (i < parts.Count - 1) sb.Append(sb.Length > 1 ? " || " : "").Append("char(0)");
        }
        return sb.Append(')').ToString();
    }
    public static string Name(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
}

/// <summary>Nearest names, for "did you mean": the one way of choosing them that describe and the record layer use too
/// (<see cref="BethAgent.SchemaGen.NearNames"/>).</summary>
static class Nearest
{
    public static string Norm(string s) => BethAgent.SchemaGen.NearNames.Norm(s);
    public static List<T> Pick<T>(string asked, IEnumerable<T> names, Func<T, IEnumerable<string>> texts, int take = 4, bool always = true)
        => BethAgent.SchemaGen.NearNames.Pick(asked, names, texts, take, always);
}
