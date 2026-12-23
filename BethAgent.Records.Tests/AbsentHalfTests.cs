// absent-halves (GAPS S254): a gendered text's absent half is left out of the JSON, not written as {}; the record read
// back from that JSON is the same; a half that is an object, and may be {}, is left as it is.
using System.Text.Json.Nodes;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using BethAgent.Index;

namespace BethAgent.Records.Tests;

static class AbsentHalfTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);

    public static string Run(Ctx ctx)
    {
        // No field name has text halves in one object and other halves in another: a name says which it is
        var both = AbsentHalves.TextFields.Intersect(AbsentHalves.OtherFields).Order().ToList();
        Check(AbsentHalves.TextFields.Count > 0 && both.Count == 0, $"text halves: {string.Join(", ", AbsentHalves.TextFields.Order())}; also with other halves: {string.Join(", ", both)}");

        // Made objects: each half there or not. "Female": {} written in a text stays in it
        int made = 0;
        foreach (var (male, female) in new (string?, string?)[] { ("Boss", null), (null, "Boss"), (null, null), ("Boss", "Boss"), ("\"Female\": {}\n\"Male\": {},", null), ("", null) })
        {
            var arma = new ArmorAddon(new FormKey(ModKey.FromFileName("t.esm"), 0x800), StarfieldRelease.Starfield) { AltSkeleton = new GenderedItem<string?>(male, female) };
            string json = RecordSerializer.ToJson(arma);
            var halves = (JsonNode.Parse(json) as JsonObject)!["AltSkeleton"] as JsonObject;
            Check(halves != null && (string?)halves["Male"] == male && (string?)halves["Female"] == female && halves.Count == (male == null ? 0 : 1) + (female == null ? 0 : 1), $"halves '{male}', '{female}': {halves?.ToJsonString()}");
            var back = (IArmorAddonGetter)RecordSerializer.FromJson(json, "ArmorAddon");
            Check(back.AltSkeleton is { } b && b.Male == male && b.Female == female, $"halves '{male}', '{female}' read back: '{back.AltSkeleton?.Male}', '{back.AltSkeleton?.Female}'");
            made++;
        }
        // A translated text's halves (a faction rank's Title): the half that is there takes several lines
        foreach (var (male, female) in new (string?, string?)[] { ("Student", null), (null, "Student"), (null, null), ("Student", "Student") })
        {
            var rank = new Rank { Title = new GenderedItem<Mutagen.Bethesda.Strings.TranslatedString?>(male, female) };
            string json = RecordSerializer.ToJson(rank);
            var halves = (JsonNode.Parse(json) as JsonObject)!["Title"] as JsonObject;
            Check((halves?.Count ?? 0) == (male == null ? 0 : 1) + (female == null ? 0 : 1) && (male == null) == (halves?["Male"] == null) && (female == null) == (halves?["Female"] == null),
                $"a rank's Title '{male}', '{female}': {halves?.ToJsonString()}");
            var back = (IRankGetter)RecordSerializer.FromJson(json, "Rank");
            Check(back.Title?.Male?.String == male && back.Title?.Female?.String == female, $"a rank's Title '{male}', '{female}' read back: '{back.Title?.Male?.String}', '{back.Title?.Female?.String}'");
            made++;
        }
        // Real records: every record of the types that have such a field, against the serializer's own JSON
        var e = ctx.Engine;
        int records = 0, cut = 0, objects = 0;
        var types = ctx.Schema.Model.RecordTypes.Where(t => ctx.Schema.Model.Expand(t.Name).Any(r => (r.Path.EndsWith(".Male", StringComparison.Ordinal) || r.Path.EndsWith(".Female", StringComparison.Ordinal)))).ToList();
        foreach (string plugin in new[] { "Starfield.esm", "kgcdoom.esm", "darkstar.esm" })
        {
            if (ctx.DataIndex.Plugin(plugin) is not { Segment: { } seg } p) continue;
            e.Sessions.Use(plugin);
            foreach (var t in types)
                foreach (int i in seg.EntriesOf(t.Sig!).Take(400))
                {
                    var rec = e.Load(new RecordRef(p.Id, i)).Record;
                    records++;
                    int Empty(JsonNode? n, bool text, string name) => n switch
                    {
                        JsonObject o => o.Sum(x => Empty(x.Value, AbsentHalves.TextFields.Contains(name), x.Key)) + (o.Count == 0 && name is "Male" or "Female" && o.Count == 0 && text ? 1 : 0),
                        JsonArray a => a.Sum(x => Empty(x, false, "")),
                        _ => 0,
                    };
                    int Objects(JsonNode? n, string name) => n switch
                    {
                        JsonObject o => (o.Count == 0 && name is "Male" or "Female" && o.Count == 0 ? 1 : 0) + o.Sum(x => Objects(x.Value, x.Key)),
                        JsonArray a => a.Sum(x => Objects(x, "")),
                        _ => 0,
                    };
                    var ours = JsonNode.Parse(RecordSerializer.ToUtf8(rec));
                    var plain = JsonNode.Parse(RecordSerializer.ToUtf8Uncut(rec));
                    Check(Empty(ours, false, "") == 0, $"{t.Name} {rec.FormKey}: an absent text half is still in the JSON");
                    cut += Empty(plain, false, "");
                    int left = Objects(ours, "");
                    objects += left;
                    Check(Objects(plain, "") - Empty(plain, false, "") == left, $"{t.Name} {rec.FormKey}: a half that is an empty object was cut");
                }
        }
        Check(records > 1000 && cut > 0, $"{records} records, {cut} absent text halves: nothing was tested");
        return $"text halves in {string.Join(", ", AbsentHalves.TextFields.Order())}; {made} made pairs right both ways; {records:N0} records of {types.Count} types: {cut:N0} absent text halves left out, {objects:N0} empty object halves kept";
    }
}
