// GAPS S278, the last review's findings about queries: two ways to ask one thing that gave two answers. Each pair is asked in
// an engine of its own (nothing read before), and must agree, and not on nothing.
using static BethAgent.Query.Tests.Ctx;

namespace BethAgent.Query.Tests;

static class LastReviewTests
{
    public static string Run(Ctx c)
    {
        const string P = "kgcdoom.esm";
        int made = 0;
        QueryAnswer Ask(QueryEngine e, string sql, string plugins = P, ScopeKind scope = ScopeKind.Plugins) =>
            Must(e.Run(new QueryRequest { Sql = sql, Scope = scope, Plugins = scope == ScopeKind.Plugins ? plugins.Split(',') : Array.Empty<string>(), PageRows = 100000, AllowHeavy = true }), sql);
        QueryEngine Fresh() => c.NewEngine("last-review-" + ++made);
        string Rows(QueryAnswer a) => string.Join(" | ", a.Rows.Select(r => string.Join(", ", r.Select(v => v?.ToString() ?? "NULL"))).OrderBy(x => x, StringComparer.Ordinal));
        var said = new List<string>();
        void Same(string what, string one, string other, string plugins = P)
        {
            string a = Rows(Ask(Fresh(), one, plugins)), b = Rows(Ask(Fresh(), other, plugins));
            Check(a == b && a.Length > 0 && a != "0", $"{what}:\n  {one}\n    {a[..Math.Min(400, a.Length)]}\n  {other}\n    {b[..Math.Min(400, b.Length)]}");
            said.Add(what);
        }

        // A recipe of the plugin's own that makes a record of its own
        var pick = Ask(Fresh(), "SELECT FormKey, CreatedObject FROM ConstructibleObject WHERE CreatedObject LIKE '%:kgcdoom.esm' ORDER BY FormKey LIMIT 1;").Rows;
        Check(pick.Count == 1, "kgcdoom.esm has no recipe for a record of its own");
        string recipe = (string)pick[0][0]!, thing = (string)pick[0][1]!;
        string edid = (string)Ask(Fresh(), $"SELECT EditorID FROM Forms WHERE FormKey = '{thing}';").Rows[0][0]!;
        // (a keyword of the plugin's own that something links to)
        string keyword = (string)Ask(Fresh(), "SELECT l.ToKey, l.FromKey FROM Links l JOIN Forms f ON f.FormKey = l.ToKey WHERE f.Sig = 'KYWD' ORDER BY 1, 2 LIMIT 1;").Rows[0][0]!;
        string notWeapon = (string)Ask(Fresh(), "SELECT EditorID FROM Forms WHERE Sig <> 'WEAP' AND EditorID IS NOT NULL ORDER BY 1 LIMIT 1;").Rows[0][0]!;
        string right = $"SELECT c.FormKey, f.EditorID FROM ConstructibleObject c LEFT JOIN Forms f ON f.FormKey = c.CreatedObject WHERE c.FormKey = '{recipe}';";
        // 1. FormKey under another name: in a subquery, a WITH part, its column list, a view, the second SELECT of a UNION
        Same("a FormKey renamed in a subquery", $"SELECT c.FormKey, f.EditorID FROM ConstructibleObject c LEFT JOIN (SELECT FormKey AS fk, EditorID FROM Forms) f ON f.fk = c.CreatedObject WHERE c.FormKey = '{recipe}';", right);
        Same("without AS", $"SELECT c.FormKey, f.EditorID FROM ConstructibleObject c LEFT JOIN (SELECT FormKey fk, EditorID FROM Forms) f ON f.fk = c.CreatedObject WHERE c.FormKey = '{recipe}';", right);
        Same("in a WITH part", $"WITH w AS (SELECT FormKey AS fk, EditorID FROM Forms) SELECT c.FormKey, w.EditorID FROM ConstructibleObject c LEFT JOIN w ON c.CreatedObject = w.fk WHERE c.FormKey = '{recipe}';", right);
        Same("by a WITH part's column list", $"WITH w(fk, id) AS (SELECT FormKey, EditorID FROM Forms) SELECT c.FormKey, w.id FROM ConstructibleObject c LEFT JOIN w ON c.CreatedObject = w.fk WHERE c.FormKey = '{recipe}';", right);
        Same("in the second SELECT of a UNION", $"WITH w AS (SELECT 'x' AS fk, 'y' AS id UNION ALL SELECT FormKey, EditorID FROM Forms) SELECT c.FormKey, w.id FROM ConstructibleObject c LEFT JOIN w ON c.CreatedObject = w.fk WHERE c.FormKey = '{recipe}';", right);
        Same("in a view of the query's own", $"CREATE TEMP VIEW mine AS SELECT FormKey AS fk, EditorID FROM Forms; SELECT c.FormKey, m.EditorID FROM ConstructibleObject c LEFT JOIN mine m ON m.fk = c.CreatedObject WHERE c.FormKey = '{recipe}';", right);
        // 2. A member lookup beside a literal
        Same("x IN (SELECT FormKey FROM Forms) beside a literal", $"SELECT c.FormKey, c.CreatedObject IN (SELECT FormKey FROM Forms) FROM ConstructibleObject c JOIN Forms f ON f.FormKey = c.FormKey WHERE f.FormKey = '{recipe}';", $"SELECT '{recipe}', 1;");
        // 3. EditorIDs in other letters, narrowed or not
        Same("an EditorID in small letters", $"SELECT count(*) FROM Forms WHERE EditorID = '{edid.ToLowerInvariant()}';", $"SELECT count(*) FROM Forms WHERE EditorID = '{edid}';");
        // 5. Links and Records beside another table's Sig, and beside a list
        string sig = (string)Ask(Fresh(), $"SELECT Sig FROM Forms WHERE FormKey = '{thing}';").Rows[0][0]!;
        Same("Links joined to Forms by what they point at", $"SELECT l.FromType, count(*) FROM Links l JOIN Forms f ON f.FormKey = l.ToKey WHERE f.Sig = '{sig}' GROUP BY 1;", $"SELECT l.FromType, count(*) FROM Links l JOIN Forms f ON f.FormKey = l.ToKey WHERE f.Sig LIKE '{sig}' GROUP BY 1;");
        Same("Links whose target a subquery picks", $"SELECT count(*) FROM Links WHERE ToKey IN (SELECT FormKey FROM Forms WHERE Sig = '{sig}');", $"SELECT count(*) FROM Links WHERE ToKey IN (SELECT FormKey FROM Forms WHERE Sig LIKE '{sig}');");
        Same("Records joined by a field", $"SELECT c.FormKey, r.EditorID FROM ConstructibleObject c LEFT JOIN Records r ON r.FormKey = c.CreatedObject WHERE c.FormKey = '{recipe}';", right);
        Same("Links to a record named by EditorID on Forms", $"SELECT count(*) FROM Links l JOIN Forms f ON f.FormKey = l.ToKey WHERE f.EditorID = '{edid}';", $"SELECT count(*) FROM Links WHERE ToKey = '{thing}';");
        // 5b. What holds one table holds no other: a second SELECT, an OR, the kept side of a LEFT JOIN (GAPS S282)
        Same("links out of and into a type in one statement", "SELECT 'out', count(*) FROM Links l JOIN Weapon w ON w.FormKey = l.FromKey UNION ALL SELECT 'in', count(*) FROM Links l JOIN Weapon w ON w.FormKey = l.ToKey;",
            "SELECT 'out', count(*) FROM Links WHERE FromKey IN (SELECT FormKey FROM Weapon) UNION ALL SELECT 'in', count(*) FROM Links WHERE ToKey IN (SELECT FormKey FROM Weapon);");
        Same("links either way by an OR", "SELECT count(DISTINCT l.FromKey || l.Path || l.ToKey) FROM Links l JOIN Weapon w ON l.FromKey = w.FormKey OR l.ToKey = w.FormKey;",
            "SELECT count(DISTINCT FromKey || Path || ToKey) FROM Links WHERE FromKey IN (SELECT FormKey FROM Weapon) OR ToKey IN (SELECT FormKey FROM Weapon);");
        Same("records a LEFT JOIN finds no partner for", "SELECT count(*) FROM Records r LEFT JOIN Weapon w ON w.FormKey = r.FormKey WHERE w.FormKey IS NULL;", "SELECT count(*) FROM Records WHERE Type <> 'Weapon';");
        Same("a type named in one half of a UNION", "SELECT count(*) FROM (SELECT FormKey FROM Records WHERE Type = 'Weapon' UNION SELECT FormKey FROM Records);", "SELECT count(DISTINCT FormKey) FROM Records;");
        Same("a type or anything else", "SELECT count(*) FROM Records WHERE Type = 'Weapon' OR EditorID LIKE 'kgc%';", "SELECT count(*) FROM Records WHERE EditorID LIKE 'kgc%' OR Sig LIKE 'WEAP';");
        // A record read alone for a ToKey, and its type read whole for another part of the statement: each link once
        Same("a type and a target in one statement", $"SELECT count(*) FROM Links WHERE FromType = 'ConstructibleObject' AND ToKey = '{thing}';", $"SELECT count(*) FROM Links WHERE FromType LIKE 'ConstructibleObject' AND ToKey LIKE '{thing}';");
        Same("a target beside every link", $"SELECT count(*) FROM Links WHERE ToKey = '{thing}' UNION ALL SELECT count(*) FROM Links;", $"SELECT count(*) FROM Links WHERE ToKey LIKE '{thing}' UNION ALL SELECT count(*) FROM Links;");
        // 5c. The third look (GAPS S283): each of these gave rows too few without a word
        Same("a typed view by its named columns beside Conditions", "SELECT (SELECT count(EditorID) FROM ConstructibleObject), count(*) FROM Conditions WHERE Type = 'ConstructibleObject';",
            "SELECT (SELECT count(*) FROM Forms WHERE Sig = 'COBJ' AND EditorID IS NOT NULL), (SELECT count(*) FROM ConstructibleObject_Conditions);");
        Same("a link's target after a comma behind a subquery", $"SELECT count(*) FROM (SELECT 1 AS one) x, Links l WHERE l.ToKey = '{thing}';", $"SELECT count(*) FROM Links WHERE ToKey LIKE '{thing}';");
        Same("a WITH part by a type's name in small letters", $"WITH weapon AS (SELECT FormKey FROM Forms WHERE FormKey = '{recipe}') SELECT count(*) FROM Links l JOIN weapon w ON w.FormKey = l.FromKey;", $"SELECT count(*) FROM Links WHERE FromKey = '{recipe}';");
        Same("a view of the query's own over every link", $"CREATE TEMP VIEW mine AS SELECT FromKey AS k FROM Links; SELECT (SELECT count(*) FROM mine), count(*) FROM Links b WHERE b.FromKey = '{recipe}';", $"SELECT (SELECT count(*) FROM Links), (SELECT count(*) FROM Links WHERE FromKey LIKE '{recipe}');");
        Same("a join in brackets", $"SELECT count(*) FROM Forms f JOIN (Links l JOIN Forms t ON t.FormKey = l.ToKey) ON l.FromKey = f.FormKey WHERE f.FormKey = '{recipe}';", $"SELECT count(*) FROM Links l JOIN Forms t ON t.FormKey = l.ToKey WHERE l.FromKey LIKE '{recipe}';");
        // Keys a subquery over Records gives (GAPS S285): it needs the types of the table outside alone, but a NULL counts wherever it comes from
        Same("a key not among those a LEFT JOIN gives", $"SELECT count(*) FROM Weapon w WHERE w.FormKey NOT IN (SELECT r.FormKey FROM Links l LEFT JOIN Records r ON r.FormKey = l.ToKey WHERE l.ToKey = '{keyword}');", "SELECT count(*) FROM Weapon;");
        Same("no key at all beside keys of another type", $"SELECT count(*) FROM Forms f LEFT JOIN Weapon w ON w.FormKey = f.FormKey WHERE (w.FormKey IN (SELECT r.FormKey FROM Records r WHERE r.EditorID LIKE '{notWeapon}')) IS NULL;", "SELECT count(*) FROM Forms WHERE Sig <> 'WEAP';");
        Same("the highest key alone", "SELECT count(*) + 1 FROM Weapon WHERE FormKey IN (SELECT max(FormKey) FROM Records);", $"SELECT count(*) + 1 FROM Forms WHERE Sig = 'WEAP' AND FormKey = (SELECT max(FormKey) FROM Forms);");
        // A view of several parts joined to itself: SQLite worked it out once, without the columns that only the second place needs
        void Itself(string what, string prime, string one, string other)
        {
            var e = Fresh(); Ask(e, prime);
            string got = Rows(Ask(e, one)), want = Rows(Ask(Fresh(), other));
            Check(got == want && want.Length > 0, $"{what}:\n  {one}\n    {got}\n  {other}\n    {want}");
            said.Add(what);
        }
        Itself("a type read whole, joined to itself and grouped", "SELECT sum(length(Json)) FROM Weapon;", "SELECT a.Plugin, count(n.FormVersion) FROM Weapon a JOIN Weapon n ON n.FormKey = a.FormKey GROUP BY 1;", "SELECT Plugin, count(*) FROM Forms WHERE Sig = 'WEAP' GROUP BY 1;");
        Itself("a view of the query's own whose last part gives NULL, joined to itself", "SELECT count(*) FROM Forms;",
            "CREATE TEMP VIEW mine AS SELECT FormKey, EditorID, Plugin FROM Forms UNION ALL SELECT FormKey, EditorID, NULL FROM Forms WHERE 0; SELECT a.EditorID IS NULL, count(n.Plugin) FROM mine a JOIN mine n ON n.FormKey = a.FormKey GROUP BY 1;",
            "SELECT EditorID IS NULL, count(*) FROM Forms GROUP BY 1;");
        // and what does hold it reads no more than that
        void Reads(string what, string sql, int most)
        {
            var a = Ask(Fresh(), sql);
            Check(a.Rows.Count > 0 && a.TypesRead.Count <= most, $"{what}: read {a.TypesRead.Count} types ({string.Join(", ", a.TypesRead.Take(8))}), {most} needed\n  {sql}");
            said.Add(what);
        }
        Reads("a type named beside a subquery on Forms reads that type", "SELECT count(*) FROM Records WHERE Type = 'Weapon' AND FormKey IN (SELECT FormKey FROM Forms WHERE IsOverride = 0);", 1);
        Reads("what a record links to, by its EditorID on Forms", $"SELECT l.Path, l.ToKey FROM Links l JOIN Forms f ON f.FormKey = l.FromKey WHERE f.EditorID = '{edid}';", 1);
        Reads("a type in either branch of an OR", "SELECT Type, count(*) FROM Records WHERE (Type = 'Weapon' OR Type = 'Ammunition') AND IsOverride = 0 GROUP BY 1;", 2);
        Reads("a signature on Forms holds the links beside it", "SELECT count(*) FROM Links l JOIN Forms f ON f.FormKey = l.FromKey WHERE f.Sig = 'WEAP';", 1);
        Reads("keys from a subquery over Records", "SELECT count(*) FROM Weapon WHERE FormKey IN (SELECT FormKey FROM Records WHERE EditorID LIKE 'kgc%');", 1);
        Reads("the same with NOT and beside an OR", "SELECT count(*) FROM Weapon w WHERE w.EditorID LIKE 'x%' OR w.FormKey NOT IN (SELECT DISTINCT r.FormKey FROM Records r WHERE r.EditorID LIKE 'kgc%');", 1);
        // 6. Plugins by name, letter case aside, and masters that are there
        Same("a plugin's name in other letters", "SELECT Plugin FROM Plugins WHERE Plugin = 'STARFIELD.ESM';", "SELECT Plugin FROM Plugins WHERE Plugin = 'Starfield.esm';");
        var missing = Ask(Fresh(), "SELECT DISTINCT m.value FROM Plugins p, json_each(p.Masters) m WHERE m.value NOT IN (SELECT Plugin FROM Plugins);").Rows.Select(r => (string)r[0]!).ToList();
        Check(missing.All(m => c.Index.Plugin(m) == null), $"masters called missing that are in Data: {string.Join(", ", missing.Where(m => c.Index.Plugin(m) != null))}");
        // 7. An empty answer over a type read by key alone says how many there are
        var none = Ask(Fresh(), "SELECT * FROM Weapon WHERE FormKey = '000001:kgcdoom.esm';");
        string notes = string.Join("\n", none.Notes);
        Check(none.Rows.Count == 0 && !notes.Contains("among 0 ", StringComparison.Ordinal) && notes.Contains("Weapon", StringComparison.Ordinal), "an empty answer by FormKey: " + notes);
        return $"{said.Count} questions asked two ways agree ({string.Join("; ", said)}); {missing.Count} masters missing, none of them in Data";
    }
}
