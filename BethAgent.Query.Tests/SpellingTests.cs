// GAPS S247: a link's plugin spelled as the file in Data, on every route; GAPS S246: a list held by several kinds of
// component, whose entries hold a link in one kind and a number in the others, gives no value for an empty link.
using static BethAgent.Query.Tests.Ctx;

namespace BethAgent.Query.Tests;

static class SpellingTests
{
    const string Sf = "Starfield.esm", Lower = "SFBGS050.esm";

    /// <summary>SFBGS050.esm's header names its master "starfield.esm". Its armors' quality mods (QUPA, 50 links to
    /// Starfield.esm) are written "…:Starfield.esm" whether read from the bytes or through each record's JSON, and a
    /// link taken out of SQL's JSON functions, whose value has no letter-case rule, finds its record.</summary>
    public static string MasterSpelling(Ctx c)
    {
        var p = c.Index.Plugin(Lower) ?? throw new TestFailed($"{Lower} isn't in the Data folder");
        Check(p.Header!.Masters.Contains("starfield.esm"), $"{Lower}'s header no longer spells its master \"starfield.esm\": the test needs another plugin");
        var said = new List<string>();
        var bytes = c.Ok($"SELECT count(*), sum(instr(Value, ':starfield.esm') > 0), sum(instr(Value, ':Starfield.esm') > 0) FROM Armor_Components_QualityMods WHERE Plugin = '{Lower}'", Sf, Lower).Rows.Single();
        Check(Convert.ToInt64(bytes[0]) > 0 && Convert.ToInt64(bytes[1]) == 0 && Convert.ToInt64(bytes[2]) == Convert.ToInt64(bytes[0]),
            $"the quality mods list: {Cell(bytes[0])} links of {Lower}, {Cell(bytes[1])} spelled \"starfield.esm\" (expected 0), {Cell(bytes[2])} \"Starfield.esm\"");
        said.Add($"the list view: {Cell(bytes[0])} links, all \"Starfield.esm\"");
        // Every link in the armors' JSON
        var json = c.Ok($"SELECT count(*), sum(instr(j.value, ':starfield.esm') > 0) FROM Armor a, json_tree(a.Json) j WHERE a.Plugin = '{Lower}' AND j.type = 'text' AND j.value LIKE '%:%.esm'", Sf, Lower).Rows.Single();
        Check(Convert.ToInt64(json[0]) > 0 && Convert.ToInt64(json[1]) == 0, $"the armors' JSON: {Cell(json[0])} links, {Cell(json[1])} spelled \"starfield.esm\" (expected 0)");
        said.Add($"the armors' JSON: {Cell(json[0])} links, none \"starfield.esm\"");
        var joined = c.Ok($"SELECT count(*) FROM json_each((SELECT json_group_array(Value) FROM Armor_Components_QualityMods WHERE Plugin = '{Lower}')) j JOIN ArmorModification m ON j.value = m.FormKey", Sf, Lower);
        var all = c.Ok($"SELECT count(*) FROM Armor_Components_QualityMods WHERE Plugin = '{Lower}'", Sf, Lower);
        Check(Equals(joined.Rows.Single()[0], all.Rows.Single()[0]), $"links taken out of json_each found {Cell(joined.Rows.Single()[0])} of {Cell(all.Rows.Single()[0])} object mods");
        said.Add($"json_each's values find {Cell(joined.Rows.Single()[0])} of {Cell(all.Rows.Single()[0])}");
        // The record's own JSON (record, compare) too
        var armor = c.Ok($"SELECT FormKey FROM Armor_Components_QualityMods WHERE Plugin = '{Lower}' LIMIT 1", Sf, Lower).Rows.Single()[0]!.ToString()!;
        string recJson = c.Records.Json(c.Records.Load(Lower, armor)).ToJsonString();
        Check(!recJson.Contains(":starfield.esm\"", StringComparison.Ordinal) && recJson.Contains(":Starfield.esm\"", StringComparison.Ordinal), $"{armor}'s JSON still spells \"starfield.esm\"");
        said.Add($"{armor}'s JSON: \"Starfield.esm\"");
        return string.Join("; ", said);
    }

    /// <summary>A display case's items (DisplayCaseComponent, 003243:Starfield.esm) hold an empty link in Unknown1, which
    /// a contact shadow's and a volume's items hold as a number: NULL by every route, and the numbers as before.</summary>
    public static string OuterLinks(Ctx c)
    {
        const string where = "FROM Container_Components_Items WHERE FormKey = '003243:Starfield.esm'";
        var plain = c.Ok($"SELECT count(*), count(Unknown1) {where}", Sf).Rows.Single();
        var json = c.Ok($"SELECT count(*), count(Unknown1), sum(length(Json) > 0) {where}", Sf).Rows.Single();
        Check(Convert.ToInt64(plain[0]) > 0 && Convert.ToInt64(plain[1]) == 0 && Convert.ToInt64(json[1]) == 0,
            $"Loot_Display_WeaponRack02_Rare_100YearOld's {Cell(plain[0])} items: Unknown1 given {Cell(plain[1])} times read alone, {Cell(json[1])} times with Json (expected 0: each link is empty)");
        // The other kinds' numbers (Starfield.esm's generic base forms: 43,343 items): the same by both routes
        var a = c.Ok("SELECT count(Unknown1), total(Unknown1) FROM GenericBaseForm_Components_Items", Sf).Rows.Single();
        var b = c.Ok("SELECT count(Unknown1), total(Unknown1), count(Json) FROM GenericBaseForm_Components_Items", Sf).Rows.Single();
        Check(Convert.ToInt64(a[0]) > 0 && Equals(a[0], b[0]) && Equals(a[1], b[1]), $"Unknown1 of the generic base forms' items: {Cell(a[0])} values (sum {Cell(a[1])}) read alone, {Cell(b[0])} (sum {Cell(b[1])}) with Json");
        return $"{Cell(plain[0])} display-case items, Unknown1 NULL by both routes; {Cell(a[0])} generic base form items' numbers the same by both";
    }

    /// <summary>GAPS S242: a number Mutagen scales (an angle stored in radians, given in degrees) is read through its scale
    /// by every route: a furniture marker's RotationZ read alone from the bytes, and with Json (through Mutagen).</summary>
    public static string Rotations(Ctx c)
    {
        var a = c.Ok("SELECT count(RotationZ), round(total(RotationZ), 2), sum(round(RotationZ, 3) = 180) FROM Furniture_MarkerParameters", Sf).Rows.Single();
        var b = c.Ok("SELECT count(RotationZ), round(total(RotationZ), 2), sum(round(RotationZ, 3) = 180), count(Json) FROM Furniture_MarkerParameters", Sf).Rows.Single();
        Check(Convert.ToInt64(a[2]) > 0 && Equals(a[0], b[0]) && Equals(a[1], b[1]) && Equals(a[2], b[2]),
            $"Furniture_MarkerParameters.RotationZ: {Cell(a[0])} values, sum {Cell(a[1])}, {Cell(a[2])} at 180 read alone; {Cell(b[0])}, {Cell(b[1])}, {Cell(b[2])} with Json (a radian read would give 3.1415927)");
        return $"{Cell(a[0])} furniture markers' RotationZ in degrees by both routes ({Cell(a[2])} at 180)";
    }
}
