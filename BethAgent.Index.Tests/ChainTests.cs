using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield;
using BethAgent.Index;

namespace BethAgent.Index.Tests;

/// <summary>
/// GAPS S115: a plugin built on a plugin whose master is missing can't be loaded either. Mutagen's load order drops
/// both (fixes.17, DropPlugin: "a loaded plugin whose master was dropped is dropped too") and xEdit loads neither; the
/// header index leaves the chain out of the winners, as it does a plugin built on one Mutagen refuses.
/// </summary>
static class ChainTests
{
    static void Check(bool ok, string what) => Ctx.Check(ok, what);

    public static string MissingMasterChain(Ctx ctx)
    {
        var data = ctx.DataIndex;
        var a = data.Plugin("atom74.esm") ?? throw new TestFailed("atom74.esm isn't in Data");
        Check(a.Header!.Masters.SequenceEqual(new[] { "Starfield.esm" }, StringComparer.OrdinalIgnoreCase), $"atom74.esm's masters are {string.Join(", ", a.Header.Masters)}, not Starfield.esm alone");
        string folder = ctx.Folder("chain");
        string copy = Path.Combine(folder, a.Name);
        File.Copy(a.Path, copy, overwrite: true);
        // B masters atom74.esm and holds one keyword of its own; C masters B
        string b = Write(folder, "beth_chain_b.esm", (a.Name, Mutagen.Bethesda.Plugins.MasterStyle.Small), "beth_chain_B");
        string c = Write(folder, "beth_chain_c.esm", ("beth_chain_b.esm", Mutagen.Bethesda.Plugins.MasterStyle.Full), "beth_chain_C");
        string txt = Path.Combine(folder, "plugins.txt");
        File.WriteAllLines(txt, new[] { "*atom74.esm", "*beth_chain_b.esm", "*beth_chain_c.esm" });

        string said;
        using (var index = new HeaderIndex(PluginSource.FromFiles(new[] { copy, b, c }), ctx.Options(pluginsTxt: txt)))
        {
            index.Refresh();
            var pa = index.Plugin("atom74.esm")!; var pb = index.Plugin("beth_chain_b.esm")!; var pc = index.Plugin("beth_chain_c.esm")!;
            Check(pa.Order.Enabled && pb.Order.Enabled && pc.Order.Enabled, "the three plugins aren't enabled by the test's plugins.txt");
            Check(pa.Problems.MissingMasters.SequenceEqual(new[] { "Starfield.esm" }) && pa.CantLoad && pa.LeftOut == null, $"atom74.esm without Starfield.esm: missing {string.Join(", ", pa.Problems.MissingMasters)}, can't load {pa.CantLoad}, left out \"{pa.LeftOut}\"");
            Check(pb.Problems.MissingMasters.Count == 0 && pb.Problems.MasterUnreadable == "atom74.esm" && pb.CantLoad && pb.LeftOut != null && pb.LeftOutShort == "a master can't be loaded",
                $"B, built on atom74.esm: master unreadable \"{pb.Problems.MasterUnreadable}\", can't load {pb.CantLoad}, left out \"{pb.LeftOut}\" ({pb.LeftOutShort})");
            Check(pc.Problems.MasterUnreadable == "beth_chain_b.esm" && pc.CantLoad && pc.LeftOut != null, $"C, built on B: master unreadable \"{pc.Problems.MasterUnreadable}\", left out \"{pc.LeftOut}\"");
            Check(pb.Problems.MasterRefused == null && pc.Problems.MasterRefused == null, "the chain of a missing master is called a refusal by Mutagen");
            Check(pb.Problems.Lines().Any(l => l.Contains("can't be loaded (a master of it isn't in Data)")), $"B's problems don't say why: {string.Join("; ", pb.Problems.Lines())}");
            foreach (var p in new[] { pb, pc })
            {
                var own = Own(index, p);
                Check(own != null && own.Winner < 0, $"{p.Name}'s own keyword has a winner: it should be left out of the winners");
            }
            said = $"atom74.esm without Starfield.esm: missing master, can't be loaded; B (masters atom74.esm) and C (masters B): can't be loaded, left out (\"{pb.LeftOut}\"; \"{pc.LeftOut}\"), their own records win nowhere";
        }
        // With the master there, the chain loads: nothing is left out, B's and C's keywords win
        using (var whole = new HeaderIndex(PluginSource.FromFiles(new[] { data.Plugin("Starfield.esm")!.Path, copy, b, c }), ctx.Options(pluginsTxt: txt)))
        {
            whole.Refresh();
            foreach (var name in new[] { "atom74.esm", "beth_chain_b.esm", "beth_chain_c.esm" })
            {
                var p = whole.Plugin(name)!;
                Check(!p.CantLoad && p.LeftOut == null && p.Problems.MasterUnreadable == null, $"{name} with Starfield.esm there: can't load {p.CantLoad}, left out \"{p.LeftOut}\"");
            }
            foreach (var name in new[] { "beth_chain_b.esm", "beth_chain_c.esm" })
                Check(Own(whole, whole.Plugin(name)!) is { Winner: >= 0 }, $"{name}'s own keyword has no winner with every master there");
        }
        return said + "; with Starfield.esm there, all three load and B's and C's keywords win";
    }

    /// <summary>
    /// GAPS S278: an enabled patch whose own master is missing can't be loaded, so it wins nothing: the version before it
    /// does. Its other masters are listed before the missing one, so its overrides of them resolve; until 1.1 they won.
    /// </summary>
    public static string MissingMasterWins(Ctx ctx)
    {
        string folder = ctx.Folder("missing-wins");
        static byte[] Sub(string sig, byte[] b) => System.Text.Encoding.ASCII.GetBytes(sig).Concat(BitConverter.GetBytes((ushort)b.Length)).Concat(b).ToArray();
        static byte[] Rec(string sig, uint flags, uint id, params byte[][] subs)
        {
            var d = subs.SelectMany(s => s).ToArray();
            return System.Text.Encoding.ASCII.GetBytes(sig).Concat(BitConverter.GetBytes(d.Length)).Concat(BitConverter.GetBytes(flags)).Concat(BitConverter.GetBytes(id)).Concat(new byte[4]).Concat(BitConverter.GetBytes((ushort)581)).Concat(new byte[2]).Concat(d).ToArray();
        }
        static byte[] Z(string s) => System.Text.Encoding.ASCII.GetBytes(s + "\0");
        string Plugin(string name, string edid, params string[] masters)
        {
            var head = Rec("TES4", 1, 0, new[] { Sub("HEDR", BitConverter.GetBytes(0.96f).Concat(BitConverter.GetBytes(1)).Concat(BitConverter.GetBytes(0x801)).ToArray()) }
                .Concat(masters.SelectMany(m => new[] { Sub("MAST", Z(m)), Sub("DATA", new byte[8]) })).ToArray());
            var record = Rec("KYWD", 0, 0x800, Sub("EDID", Z(edid)));
            var group = System.Text.Encoding.ASCII.GetBytes("GRUP").Concat(BitConverter.GetBytes(24 + record.Length)).Concat(System.Text.Encoding.ASCII.GetBytes("KYWD")).Concat(new byte[12]).Concat(record).ToArray();
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, head.Concat(group).ToArray());
            return path;
        }
        string one = Plugin("beth_wins_base.esm", "first"), good = Plugin("beth_wins_good.esm", "second", "beth_wins_base.esm"),
            broken = Plugin("beth_wins_broken.esm", "third", "beth_wins_base.esm", "beth_not_installed.esm");
        string txt = Path.Combine(folder, "plugins.txt");
        File.WriteAllLines(txt, new[] { "*beth_wins_base.esm", "*beth_wins_good.esm", "*beth_wins_broken.esm" });
        using var index = new HeaderIndex(PluginSource.FromFiles(new[] { one, good, broken }), ctx.Options(pluginsTxt: txt));
        index.Refresh();
        var b = index.Plugin("beth_wins_broken.esm")!;
        Check(b.Order.Enabled && b.CantLoad && !b.InPlay && b.LeftOutShort == "a master isn't in Data", $"the patch with a missing master: enabled {b.Order.Enabled}, can't load {b.CantLoad}, in play {b.InPlay}, \"{b.LeftOutShort}\"");
        var v = index.Versions("beth_wins_base.esm", 0x800) ?? throw new TestFailed("no plugin holds the record");
        string wins = v.Winner < 0 ? "none" : index.Plugins[v.Holders[v.Winner].Plugin].Name;
        Check(v.Holders.Count == 3 && wins == "beth_wins_good.esm", $"{v.Holders.Count} holders, the winner is {wins}, not beth_wins_good.esm");
        var each = v.Holders.Select(h => $"{index.Plugins[h.Plugin].Name} {index.IsWinner(h)}").ToList();
        Check(v.Holders.Count(index.IsWinner) == 1 && index.IsWinner(v.Holders[v.Winner]), $"IsWinner: {string.Join(", ", each)}");
        return "an enabled patch with a missing master wins nothing: the version of the plugin before it does";
    }

    static RecordVersions? Own(HeaderIndex index, IndexedPlugin p)
    {
        var seg = p.Segment!;
        return seg.FirstUnresolved > seg.FirstOwn ? index.Versions(p.Name, seg[seg.FirstOwn].LocalId) : null;
    }

    /// <summary>A plugin with one master and one keyword of its own, written by Mutagen.</summary>
    static string Write(string folder, string name, (string Name, Mutagen.Bethesda.Plugins.MasterStyle Style) master, string keyword)
    {
        var mod = new StarfieldMod(ModKey.FromFileName(name), StarfieldRelease.Starfield);
        mod.ModHeader.MasterReferences.Add(new MasterReference { Master = ModKey.FromFileName(master.Name) });
        mod.Keywords.AddNew(keyword);
        var order = new LoadOrder<IModMasterStyledGetter>(new IModMasterStyledGetter[]
        {
            new KeyedMasterStyle(ModKey.FromFileName(master.Name), master.Style), new KeyedMasterStyle(mod.ModKey, Mutagen.Bethesda.Plugins.MasterStyle.Full),
        });
        string path = Path.Combine(folder, name);
        mod.WriteToBinary(path, new BinaryWriteParameters { MasterFlagsLookup = order, ModKey = ModKeyOption.CorrectToPath, MastersListContent = MastersListContentOption.NoCheck });
        return path;
    }
}
