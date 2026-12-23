// Links the byte walk once missed (GAPS S244, S245), held so they stay found.
// S244: on the rebuilt Mutagen a condition's text parameters (GetGraphVariableFloat, HasVMScript, ...) lost CIS1/CIS2, the
// schema took every kind's FirstParameter and SecondParameter for texts, and the byte readers dropped every link in a
// condition's parameters: profile --subrecords * --type ALCH --in Starfield.esm counted 360 on 1.0.7 and 0 on the rebuild.
// S245: a traversal list (XTV2) of a placed object ends with 8 raw bytes the walk gave up on, so none was followed:
// REFR of sfta01.esm, 31 records said "the byte walk couldn't follow Traversals[*].Traversal".
using BethAgent.Reports;

namespace BethAgent.Reports.Tests;

static class FixedLinkTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);
    static string N(long n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static string Links(Ctx ctx)
    {
        var alch = new TypeStatsReport(ctx.Session).Stats(new SubrecordsOptions { Signatures = "*", In = "Starfield.esm", Type = "ALCH" }).Types.Single();
        var cond = alch.Links.Where(l => l.Place.Path.Contains("Conditions[*]", StringComparison.Ordinal) && l.Place.Path.Contains("Parameter", StringComparison.Ordinal)).ToList();
        long condLinks = cond.Sum(l => l.Links);
        Check(condLinks >= 360, $"S244: ALCH of Starfield.esm, links in conditions' parameters: {N(condLinks)} (360 on 1.0.7, 0 when lost): {string.Join(", ", cond.Select(l => $"{l.Place.Path} {l.Links}"))}");

        var refr = new TypeStatsReport(ctx.Session).Stats(new SubrecordsOptions { Signatures = "*", In = "sfta01.esm", Type = "REFR" }).Types.Single();
        var trav = refr.Links.Where(l => l.Place.Path.StartsWith("Traversals[*]", StringComparison.Ordinal)).ToList();
        long travLinks = trav.Sum(l => l.Links);
        Check(refr.WalkProblems == 0 && !refr.WalkLost.Keys.Any(k => k.Contains("Traversal", StringComparison.Ordinal)) && travLinks > 0,
            $"S245: REFR of sfta01.esm: {refr.WalkProblems} records the walk couldn't follow ({string.Join(", ", refr.WalkLost.Select(x => $"{x.Key} {x.Value}"))}); traversal links {N(travLinks)}");
        return $"S244: {N(condLinks)} links in ALCH conditions' parameters of Starfield.esm; S245: {N(travLinks)} traversal links in sfta01.esm's REFR, every record followed";
    }
}
