// check, the games' own rules (2026-12-24, Mutagen round 9's notes): what a record says and the game doesn't do. Each was read in
// the code of the games named with it and is broken by at least one installed plugin; nobody watched any in a running game.
// The findings behind them: C:\Modding\UnknownProfiler\decomp-check (F1 to F8 Fallout 4, N1 to N6 the older two, X Starfield).
//  - The records are read once from their bytes, on all cores (RecordPipeline); what needs another record (an enchantment, a
//    component's price, the other plugins' add-on nodes) is looked up after that, for the few records it matters for.
//  - One plugin: lines of check. Several (check @all --what rules): one table over all of them.
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using BethAgent.Compare;
using BethAgent.Index;
using BethAgent.Records;
using Microsoft.Win32.SafeHandles;
#if GAME_FALLOUT4
using Mutagen.Bethesda.Fallout4;
#endif

namespace BethAgent.Reports;

/// <summary>One rule: its name as check prints it, and what the player loses.</summary>
public sealed record GameRule(string Id, string Name, CheckLevel Level, string Loses);

/// <summary>One record that breaks a rule.</summary>
public sealed record RuleBreak(GameRule Rule, IndexedPlugin Plugin, int Entry, string? Field, string Problem);

public sealed class GameRules(ReportSession session)
{
#if GAME_FALLOUT4
    static readonly bool Fo4 = true, Older = false, Sf = false; const int ExplosionAt = 32; const string ProjectileData = "DNAM"; const int FlagBytes = 2;
#elif GAME_FALLOUT3
    static readonly bool Fo4 = false, Older = true, Sf = false; const int ExplosionAt = 36; const string ProjectileData = "DATA"; const int FlagBytes = 2;
#elif GAME_SKYRIM || GAME_OBLIVION
    static readonly bool Fo4 = false, Older = false, Sf = false; const int ExplosionAt = 36; const string ProjectileData = "DATA"; const int FlagBytes = 2;
#else
    static readonly bool Fo4 = false, Older = false, Sf = true; const int ExplosionAt = 32; const string ProjectileData = "PROD"; const int FlagBytes = 4;
#endif
    const uint Deleted = 0x20, Persistent = 0x400, Partial = 0x4000;

    static readonly GameRule
        Keywords = new("rule-keyword-list", "A keyword count has its list", CheckLevel.Error, "the game takes the part behind the count for the list, whatever it is, and that part is lost: a model, a link, a value"),
        Tabs = new("rule-perk-tabs", "A perk effect has its entry point's number of condition tabs", CheckLevel.Error, "with another number the game never applies the effect"),
        DeadPerk = new("rule-perk-unused", "A perk effect uses an entry point the game asks for", CheckLevel.Warn, "no part of the game asks for this entry point, so the effect does nothing"),
        Property = new("rule-mod-property", "A modification's value fits what it changes", CheckLevel.Error, "the game doesn't refuse it: the change does nothing"),
        Parent = new("rule-template-parent", "An object template's parent is in its list", CheckLevel.Warn, "the game takes the template as one without a parent: it inherits nothing"),
        Enchant = new("rule-enchantment", "An item's enchantment fits the item", CheckLevel.Error, "the game drops the enchantment without a message: armor needs constant effect on self, a weapon fire and forget on touch"),
        Month = new("rule-package-month", "A package's month exists", CheckLevel.Error, "\"any month\" is 0 from form version 122 on; -1, the older way, is a month that never comes, and the package is never chosen"),
        Default = new("rule-value-default", "An actor value's default counts", CheckLevel.Warn, "without one of the four default flags the number counts for placed objects only: on an actor the value starts at 0"),
        PackData = new("rule-condition-data", "A condition on package data asks for a reference or a number", CheckLevel.Error, "with the flag Use Package Data the game throws away a person, keyword or faction it is asked about, so the condition is about nothing"),
        CellPlace = new("rule-cell-place", "An outdoor cell of a master has its place", CheckLevel.Error, "the game finds a master's outdoor cell by XCLC: without it nothing the plugin holds in that cell is read"),
        Listed = new("rule-overridden-list", "A master's header lists the placed objects and navmeshes it changes", CheckLevel.Error, "the game keeps the earlier plugin's version of one that isn't in the list (ONAM): the change has no effect"),
        Node = new("rule-addon-number", "An add-on node's number is its own", CheckLevel.Warn, "meshes ask for the number, not for the record: the effect of the plugin loaded last shows in the other's meshes too"),
        Never = new("rule-chance-99", "A leveled entry can be drawn", CheckLevel.Warn, "a chance of none of 99 on an entry means never, not once in a hundred: that would be 98"),
        Long = new("rule-list-255", "A leveled list has at most 255 entries", CheckLevel.Error, "the game counts them in one byte and starts again with an empty list at the 256th: those before are never drawn"),
        Explode = new("rule-projectile-explosion", "A projectile with an explosion has the flag for it", CheckLevel.Warn, "without the flag Explosion the game drops the link: the projectile never explodes"),
        Price = new("rule-price-of-parts", "A price that is worked out from the parts agrees with them", CheckLevel.Warn, "with the flag Calc Value From Components the stored price isn't used"),
        Face = new("rule-face-values", "A person's face settings all have a value", CheckLevel.Warn, "the settings without one count as 0"),
        NoEffect = new("rule-effect-missing", "An effect names a magic effect that is there", CheckLevel.Error, "the game makes no such effect, and gives its conditions to the effect it read before, which can be another item's"),
        LineEnd = new("rule-line-place", "A changed line keeps its place in the topic", CheckLevel.Warn, "an override without PNAM goes to the end of its quest's lines in the topic, so another line may be said in its place"),
        Links = new("rule-partial-masters", "A partial record's plugin lists the masters in the same order", CheckLevel.Error, "the game reads these links of the version under it by this plugin's list of masters: they name another record, or none"),
        Template = new("rule-package-version", "Packages keep up with their template's version", CheckLevel.Warn, "each time a save is loaded the game throws away how far such a package had come and starts it again");

    /// <summary>The rules whose code was read in this pack's game.</summary>
    public static readonly IReadOnlyList<GameRule> All =
        Fo4 ? new[] { Keywords, Tabs, Property, Parent, Enchant, Month, Default, PackData, CellPlace, Listed, Node, Never, Long, Explode, Price, Face, NoEffect, Links, Template }
        : Sf ? new[] { Default, Listed, Long, Explode, Template } : Older ? new[] { DeadPerk, Listed, Explode, LineEnd } : Array.Empty<GameRule>();

    /// <summary>Said behind every rule.</summary>
    public const string Read = "read in the game's code, not watched in a running game";

    // Fallout 4: how many condition tabs each perk entry point has. The game's own table isn't in its files; every effect of an entry
    // point has the same number in all 739 plugins, but for two of 579 on 35 (F5-049). Entry points with under three effects are left out
    const string TabTable = "0:1 1:3 2:3 4:3 8:2 9:2 10:1 11:2 13:1 14:2 15:1 18:3 22:3 26:2 29:3 30:3 33:2 35:3 36:3 37:3 41:2 42:2 44:3 47:2 48:2 51:3 56:3 57:2 58:1 59:2 60:2 62:1 76:2 79:3 82:2 91:2 92:2 93:4 94:4 95:2 96:1 98:1 99:2 100:1 101:1 102:1 105:2 106:1 107:3 108:3 109:3 110:1 113:4 115:3 118:3 119:1 121:2 122:2 123:1 124:1 125:2 126:1 128:2 130:3 131:1 132:1 134:2 135:1 137:1 140:1 141:2 142:1";
    static readonly Dictionary<int, int> TabsOf = TabTable.Split(' ').Select(p => p.Split(':')).ToDictionary(p => int.Parse(p[0], CultureInfo.InvariantCulture), p => int.Parse(p[1], CultureInfo.InvariantCulture));
    // The entry points no part of the program asks for (N3-N05): eleven in New Vegas, six in Fallout 3
    static readonly HashSet<int> Unasked = GameInfo.Name.Contains("New Vegas", StringComparison.Ordinal) ? new() { 3, 5, 7, 13, 16, 18, 19, 45, 49, 50, 60 } : new() { 5, 7, 13, 16, 18, 19 };

    static readonly HashSet<string> World = new(StringComparer.Ordinal) { "REFR", "ACHR", "ACRE", "PGRE", "PMIS", "PHZD", "PARW", "PBAR", "PBEA", "PCON", "PFLA", "LAND", "NAVM", "NAVI", "CELL", "WRLD", "RFGP" };
    static readonly HashSet<string> Placed = new(StringComparer.Ordinal) { "REFR", "ACHR", "ACRE", "PGRE", "PMIS", "PHZD", "PARW", "PBAR", "PBEA", "PCON", "PFLA", "LAND", "NAVM" };
    static readonly HashSet<string> LeveledTypes = new(StringComparer.Ordinal) { "LVLI", "LVLN", "LVSP", "LVLP", "LVLB", "LVSC" };
    static readonly HashSet<string> Magic = new(StringComparer.Ordinal) { "ALCH", "ENCH", "INGR", "SPEL" };

    /// <summary>What a record's bytes gave: a break as it is (<see cref="Text"/>), or something to look up.</summary>
    readonly record struct Found(int Set, int Entry, GameRule Rule, string? Field, string? Text, uint A = 0, uint B = 0, string? C = null, uint[]? Many = null);

    /// <summary>Steps through a record's subrecords (XXXX sizes the next one).</summary>
    ref struct Subs(ReadOnlySpan<byte> body)
    {
        readonly ReadOnlySpan<byte> _body = body;
        int _at = 0;
        public uint Sig { get; private set; }
        public ReadOnlySpan<byte> Data { get; private set; }
        public bool Next()
        {
            uint? big = null;
            while (_at + 6 <= _body.Length)
            {
                uint sig = BinaryPrimitives.ReadUInt32LittleEndian(_body[_at..]); int n = BinaryPrimitives.ReadUInt16LittleEndian(_body[(_at + 4)..]);
                _at += 6;
                if (sig == 0x58585858 && n == 4 && _at + 4 <= _body.Length) { big = BinaryPrimitives.ReadUInt32LittleEndian(_body[_at..]); _at += 4; continue; }
                long len = Math.Min(big ?? (uint)n, _body.Length - _at);
                Sig = sig; Data = _body.Slice(_at, (int)len); _at += (int)len;
                return true;
            }
            return false;
        }
    }

    static uint S(string s) => (uint)(s[0] | s[1] << 8 | s[2] << 16 | s[3] << 24);
    static readonly uint KSIZ = S("KSIZ"), KWDA = S("KWDA"), PRKE = S("PRKE"), DATA = S("DATA"), OBTS = S("OBTS"), EITM = S("EITM"), PSDT = S("PSDT"), NAM0 = S("NAM0"), AVFL = S("AVFL"), CTDA = S("CTDA"),
        LVLO = S("LVLO"), CVPA = S("CVPA"), MSDK = S("MSDK"), MSDV = S("MSDV"), EFID = S("EFID"), PNAM = S("PNAM"), QSTI = S("QSTI"), PKCU = S("PKCU"), CNAM = S("CNAM"), PROJ = S(ProjectileData);
    /// <summary>The places in a CTDA whose parameter names a record that package data can't stand for: a person, a keyword, a faction. A placed object
    /// or a person in the world is a package's input there, and stays.</summary>
    static IEnumerable<int> Records(int function)
    {
#if GAME_FALLOUT4
        Condition.ParameterType[] types;
        try { var (first, second, _) = Condition.GetParameterTypes((Condition.Function)function); types = new[] { first, second }; }
        catch (Exception) { yield break; }   // (a number that is no function)
        for (int i = 0; i < 2; i++)
            if (types[i].GetCategory() == Condition.ParameterCategory.Form && types[i] is not (Condition.ParameterType.ObjectReference or Condition.ParameterType.Actor)) yield return 12 + 4 * i;
#else
        _ = function; yield break;
#endif
    }
    static string FunctionName(uint function)
    {
#if GAME_FALLOUT4
        if (Enum.IsDefined((Condition.Function)function)) return ((Condition.Function)function).ToString();
#endif
        return $"function {function}";
    }
    static string Text(uint sig) => Encoding.Latin1.GetString(BitConverter.GetBytes(sig));
    static uint U(ReadOnlySpan<byte> b, int at = 0) => at + 4 <= b.Length ? BinaryPrimitives.ReadUInt32LittleEndian(b[at..]) : 0;

    /// <summary>One record's bytes held against the rules that need no other record.</summary>
    void Judge(in PipelineRecord rec, List<Found> found)
    {
        if (rec.Problem != PipelineProblem.None || (rec.Header.Flags & Deleted) != 0) return;
        string sig = rec.Plugin.Segment!.SignatureOf(rec.Header);
        int set = rec.Set, entry = rec.EntryIndex;
        ushort form = rec.Head.Length >= 24 ? BinaryPrimitives.ReadUInt16LittleEndian(rec.Head[20..]) : (ushort)0;
        void Hit(GameRule rule, string? field, string text) => found.Add(new(set, entry, rule, field, text));
        var subs = new Subs(rec.Data);
        uint count = 0; bool counted = false;          // a KSIZ waits for its KWDA
        int effect = 0; byte effectType = 255;          // PRKE
        int templates = 0, entries = 0, never = 0, keys = -1, values = 0;
        var parents = new List<short>();
        float number = 0; uint flags = 0; bool hasPlace = false; uint quest = 0;
        uint price = 0; List<uint>? parts = null;
        uint missing = 0; int conditions = 0; bool inEffect = false;
        void EndEffect() { if (inEffect) found.Add(new(set, entry, NoEffect, "EFID", null, missing, (uint)conditions)); inEffect = false; }
        while (subs.Next())
        {
            uint s = subs.Sig; var d = subs.Data;
            if (Fo4)
            {
                if (counted && s != KWDA) Hit(Keywords, "KSIZ", $"it counts {count:N0} keyword{(count == 1 ? "" : "s")} and no list (KWDA) follows: the game takes the {Text(s)} behind it for the list, so {Text(s)} ({d.Length:N0} byte{(d.Length == 1 ? "" : "s")}) is lost");
                counted = s == KSIZ; if (counted) count = U(d);
                if (s == CTDA && d.Length >= 20 && (d[0] & 0x0A) == 0x08)
                    foreach (int at in Records(BinaryPrimitives.ReadUInt16LittleEndian(d[8..])))
                        if (U(d, at) is var asked and not 0) found.Add(new(set, entry, PackData, "CTDA", null, asked, BinaryPrimitives.ReadUInt16LittleEndian(d[8..])));
                if (s == EITM && (sig is "WEAP" or "ARMO") && U(d) != 0) found.Add(new(set, entry, Enchant, "EITM", null, U(d), 0, sig));
                if (s == OBTS)
                {
                    templates++;
                    if (d.Length >= 14) parents.Add(BinaryPrimitives.ReadInt16LittleEndian(d[12..]));
                    if (d.Length >= 16) { int at = 16 + d[15] * 4 + 2; Properties(d, at + (int)U(d) * 7, (int)U(d, 4), sig, "OBTS", Hit); }
                }
                if (s == DATA && sig == "OMOD" && d.Length >= 28)
                {
                    int at = 20; at += 4 + (int)U(d, at) * 4; at += 4 + (int)U(d, at) * 8;
                    Properties(d, at + (int)U(d) * 7, (int)U(d, 4), Encoding.Latin1.GetString(d.Slice(10, 4)), "DATA", Hit);
                }
                if (s == PSDT && sig == "PACK" && d.Length >= 1 && d[0] == 0xFF && form >= 122) Hit(Month, "PSDT", $"its month is -1 in a record of form version {form}");
                if (s == MSDK) keys = d.Length / 4; else if (s == MSDV) values = d.Length / 4;
                if (s == CVPA) { parts = new(); for (int i = 0; i + 8 <= d.Length; i += 8) { parts.Add(U(d, i)); parts.Add(U(d, i + 4)); } }
                if (s == DATA && (sig is "MISC" or "KEYM")) price = U(d);
                if (Magic.Contains(sig)) { if (s == EFID) { EndEffect(); inEffect = true; missing = U(d); conditions = 0; } else if (s == CTDA && inEffect) conditions++; }
            }
            if (sig == "PERK" && (Fo4 || Older))
            {
                if (s == PRKE) { effect++; effectType = d.Length > 0 ? d[0] : (byte)255; }
                else if (s == DATA && effectType == 2 && d.Length == 3)
                {
                    if (Fo4 && TabsOf.TryGetValue(d[0], out int tabs) && tabs != d[2]) Hit(Tabs, $"DATA (effect {effect})", $"entry point {d[0]} with {d[2]} condition tab{(d[2] == 1 ? "" : "s")}, where the game wants {tabs}");
                    if (Older && Unasked.Contains(d[0])) Hit(DeadPerk, $"DATA (effect {effect})", $"entry point {d[0]}");
                }
            }
            if (sig == "AVIF" && (Fo4 || Sf)) { if (s == NAM0 && d.Length == 4) number = BinaryPrimitives.ReadSingleLittleEndian(d); else if (s == AVFL) flags = U(d); }
            if (s == LVLO && (Fo4 || Sf) && LeveledTypes.Contains(sig)) { entries++; if (Fo4 && form >= 69 && d.Length >= 12 && d[10] == 99) never++; }
            if (s == PROJ && sig == "PROJ" && d.Length >= ExplosionAt + 4 && U(d, ExplosionAt) != 0 && ((FlagBytes == 4 ? U(d) : BinaryPrimitives.ReadUInt16LittleEndian(d)) & 2) == 0)
                found.Add(new(set, entry, Explode, ProjectileData, null, U(d, ExplosionAt)));
            if (sig == "INFO" && Older) { if (s == PNAM) hasPlace = true; else if (s == QSTI) quest = U(d); }
            if (sig == "PACK" && s == PKCU && d.Length >= 12 && (Fo4 || Sf)) found.Add(new(set, entry, Template, "PKCU", null, U(d, 4), U(d, 8)));
        }
        EndEffect();
        for (int i = 0; i < parents.Count; i++) if (parents[i] >= templates) Hit(Parent, $"OBTS (template {i})", $"its parent is number {parents[i]} of a list of {templates}");
        if (sig == "AVIF" && number != 0 && (flags & 0x3C00) == 0) Hit(Default, "NAM0", $"a default of {number.ToString("R", CultureInfo.InvariantCulture)} and none of the flags that make it count");
        if (entries > 255) Hit(Long, "LVLO", $"{entries:N0} entries: only the last {entries % 256} are left in the game");
        if (never > 0) Hit(Never, "LVLO", $"{never:N0} of its {entries:N0} entries {(never == 1 ? "has" : "have")} a chance of none of 99");
        if (keys > values) Hit(Face, "MSDK", $"{keys} settings and {values} values");
        if (parts != null && (sig is "MISC" or "KEYM") && (rec.Header.Flags & 0x800) != 0) found.Add(new(set, entry, Price, "DATA", null, price, 0, null, parts.ToArray()));
        if (sig == "INFO" && Older && !hasPlace && rec.Header.Owner != rec.Plugin.Segment!.SelfOwner) found.Add(new(set, entry, LineEnd, "PNAM", null, quest));
    }

    /// <summary>Fallout 4: the properties of a modification or a template, 24 bytes each (value type, function, property, two values, step).
    /// Judged only when they fill the subrecord to its end.</summary>
    static void Properties(ReadOnlySpan<byte> d, int at, int count, string target, string field, Action<GameRule, string?, string> hit)
    {
        if (at < 0 || count < 0 || at + (long)count * 24 != d.Length) return;
        for (int i = 0; i < count; i++, at += 24)
        {
            int kind = d[at], function = d[at + 4], property = BinaryPrimitives.ReadUInt16LittleEndian(d[(at + 8)..]);
            string where = $"{field} (property {i})";
            // (0 a whole number, 1 a decimal, 4 a link, 6 a link with an amount; function 0 sets, 1 multiplies and adds, 2 adds)
            if (kind == 0 && function == 1) hit(Property, where, $"property {property} is multiplied by a whole number: the game reads its bytes as a decimal, which is next to nothing");
            else if ((target == "WEAP" && property == 77 || target == "ARMO" && property == ArmorDamage) && kind == 4) hit(Property, where, "a damage type stored as a plain link, without the amount the game takes from it: it adds no damage");
            else if (target == "WEAP" && property == 52 && (function != 0 || kind != 4)) hit(Property, where, "the attack sound is changed by a number or by adding: the game takes a sound that is set, and nothing else");
        }
    }
    const int ArmorDamage = 9;

    // ------------------------------------------------------------------ What needs other records
    sealed class Reading(ReportSession session) : IDisposable
    {
        readonly Dictionary<string, SafeFileHandle> _files = new(StringComparer.OrdinalIgnoreCase);
        public RawRecord Raw(IndexedPlugin p, int entry)
        {
            if (!_files.TryGetValue(p.Path, out var f)) _files[p.Path] = f = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return RawRecord.Read(f, p.Segment![entry].Offset);
        }
        public RawRecord Raw(Hit h) => Raw(h.Plugin, h.Ref.Entry);
        public void Dispose() { foreach (var f in _files.Values) f.Dispose(); }

        /// <summary>The version of a record that counts for a plugin: the one the game uses when the plugin is loaded, else the one it
        /// sees itself.</summary>
        public Hit? Version(PluginSide side, uint raw)
        {
            if (raw == 0 || !side.Plugin.FormIds.TryResolve(raw, out string owner, out uint id)) return null;
            if (side.InData && side.Plugin.InPlay && session.Winner(owner, id) is { Won: true } won) return won;
            return session.Seen(side, owner, id) ?? (side.InData ? session.Winner(owner, id) : null);
        }
    }

    static byte[]? First(RawRecord r, string sig, int least = 0) { foreach (var s in r.Subrecords) if (s.Signature == sig && s.Length >= least) return r.Content(s).ToArray(); return null; }

    /// <summary>Every break of these plugins, by plugin, then rule, then the records' order.</summary>
    public List<RuleBreak> Find(IReadOnlyList<PluginSide> sides, out long records)
    {
        var all = new List<RuleBreak>(); records = 0;
        if (All.Count == 0) return all;
        var sets = sides.Select(s => new ReadSet { Plugin = s.Plugin, Signatures = s.Segment.Signatures.Select(x => !World.Contains(x.Signature)).ToArray() }).ToList();
        var stats = new PipelineStats();
        var found = RecordPipeline.ReadAll<Found>(sets, Judge, new PipelineOptions { Stats = stats });
        for (int i = 0; i < sides.Count; i++) records += stats.Records[i];
        using var read = new Reading(session);
        void Add(Found f, string text) => all.Add(new(f.Rule, sides[f.Set].Plugin, f.Entry, f.Field, text));
        Lazy<List<Node1>> nodes = new(() => AddonNodes(read, sides));
        Lazy<List<(IndexedPlugin Plugin, int Entry, string Template, uint Version)>> users = new(PackageUsers);
        foreach (var f in found)
        {
            var side = sides[f.Set];
            if (f.Text != null) { Add(f, f.Text); continue; }
            if (f.Rule == Explode) Add(f, $"it names {Label(side, f.A)} and hasn't the flag");
            else if (f.Rule == PackData) { if (read.Version(side, f.A) is { } asked) Add(f, $"{FunctionName(f.B)} asks about {asked.Info.Label} on package data"); }
            else if (f.Rule == Enchant) { if (read.Version(side, f.A) is { } ench && ench.Signature == "ENCH" && Fits(read.Raw(ench), f.C!) is { } why) Add(f, $"{ench.Info.Label} {why}"); }
            else if (f.Rule == NoEffect)
            {
                if (f.A != 0 && read.Version(side, f.A) != null || f.A != 0 && !side.Plugin.FormIds.TryResolve(f.A, out string _, out uint _)) continue;
                Add(f, $"{(f.A == 0 ? "an effect names no magic effect" : $"an effect names {Label(side, f.A)}, which isn't there")}{(f.B == 0 ? "" : $"; its {f.B:N0} condition{(f.B == 1 ? " goes" : "s go")} to the effect read before it")}");
            }
            else if (f.Rule == Price)
            {
                long sum = 0; bool known = true;
                for (int i = 0; i < f.Many!.Length; i += 2)
                    if (read.Version(side, f.Many[i]) is { } part && First(read.Raw(part), "DATA", 4) is { } worth) sum += (long)U(worth) * f.Many[i + 1]; else known = false;
                if (known && sum != f.A) Add(f, $"it stores {f.A:N0}, and its parts are worth {sum:N0}: the game uses that");
            }
            else if (f.Rule == LineEnd) { if (Behind(read, side, f) is > 0 and var n) Add(f, $"in the version before, {n:N0} more line{(n == 1 ? "" : "s")} of the same quest stood behind it"); }
            else if (f.Rule == Template) Raised(read, side, f, users, Add);
        }
        for (int i = 0; i < sides.Count; i++) FromIndex(read, sides[i], i, nodes, Add);
        var order = All.Select((r, n) => (r, n)).ToDictionary(x => x.r, x => x.n);
        var place = sides.Select((s, n) => (s.Plugin, n)).GroupBy(x => x.Plugin).ToDictionary(g => g.Key, g => g.First().n);
        return all.OrderBy(b => place[b.Plugin]).ThenBy(b => order[b.Rule]).ThenBy(b => b.Entry).ToList();
    }

    string Label(PluginSide side, uint raw)
    {
        if (!side.Plugin.FormIds.TryResolve(raw, out string owner, out uint id)) return raw.ToString("X8", CultureInfo.InvariantCulture);
        return (session.Seen(side, owner, id) ?? session.Winner(owner, id))?.Info.Label ?? $"{id:X6}:{owner}";
    }

    /// <summary>Why an enchantment doesn't fit an item of this type; null when it does.</summary>
    static string? Fits(RawRecord ench, string item)
    {
        if (First(ench, "ENIT", 24) is not { } e) return null;
        uint cast = U(e, 8), target = U(e, 16), kind = U(e, 20);
        string Is() => $"is {(cast switch { 0 => "a constant effect", 1 => "fire and forget", 2 => "concentration", _ => $"cast type {cast}" })} on {(target switch { 0 => "self", 1 => "touch", 2 => "an aimed target", _ => $"target {target}" })}";
        if (item == "ARMO") return cast == 0 && target == 0 ? null : Is();
        return cast == 1 && target == 1 || kind == 12 ? null : Is();   // (12: a staff's enchantment)
    }

    /// <summary>The rules that go by what the header index has: cells, placed objects, partial forms, add-on nodes.</summary>
    void FromIndex(Reading read, PluginSide side, int set, Lazy<List<Node1>> nodes, Action<Found, string> add)
    {
        var p = side.Plugin; var seg = p.Segment!;
        bool master = CheckReport.ReadAsMaster(p);
        void Hit(GameRule rule, int entry, string? field, string text) => add(new(set, entry, rule, field, null), text);
        HashSet<ulong>? listed = null;
        HashSet<ulong> Names()
        {
            if (listed != null) return listed;
            listed = new();
            using var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = RawRecord.Read(file, 0);
            foreach (var s in head.Subrecords)
                if (s.Signature == "ONAM")
                    for (int i = 0; i + 4 <= s.Length; i += 4) if (p.FormIds.TryResolve(U(head.Content(s), i), out int owner, out uint id)) listed.Add((ulong)owner << 24 | id);
            return listed;
        }
        if (master && (Fo4 || Sf || Older))
        {
            var nothing = new HashSet<int>(p.Problems.OverridesOfNothing);
            Lazy<HashSet<string>> packIns = new(() => PackInCells(side));
            for (int i = 0; i < seg.FirstOwn; i++)
            {
                var e = seg[i]; string sig = seg.SignatureOf(e);
                // (0x80000000: a navmesh the Creation Kit keeps to make others from, which the game passes over)
                if (!Placed.Contains(sig) || (e.Flags & Persistent) != 0 || nothing.Contains(i) || sig == "NAVM" && (e.Flags & 0x80000000) != 0 || Names().Contains(e.Key)) continue;
                // (Starfield reads the cell a pack-in is made of at the start, and doesn't ask for the list there: X3-012)
                if (Sf && seg.TryGetParent(e, out int cellOwner, out uint cell) && packIns.Value.Contains($"{cell:X6}:{seg.Names[cellOwner]}")) continue;
                Hit(Listed, i, null, (e.Flags & Deleted) != 0 ? "it deletes the record, and the header doesn't list it" : "it changes the record, and the header doesn't list it");
            }
        }
        if (Fo4 && master)
        {
            var worlds = new HashSet<ulong>(seg.EntriesOf("WRLD").Select(i => seg[i].Key));
            foreach (int i in seg.EntriesOf("CELL"))
            {
                var e = seg[i];
                if ((e.Flags & (Persistent | Deleted)) != 0 || !seg.TryGetParent(e, out int owner, out uint id) || !worlds.Contains((ulong)owner << 24 | id)) continue;
                if (First(read.Raw(p, i), "XCLC") != null) continue;
                int inside = 0, gone = 0;
                for (int j = 0; j < seg.Count; j++)
                    if (Placed.Contains(seg.SignatureOf(seg[j])) && seg.TryGetParent(seg[j], out int o, out uint c) && ((ulong)o << 24 | c) == e.Key) { inside++; if (seg[j].Owner != seg.SelfOwner && Names().Contains(seg[j].Key)) gone++; }
                Hit(CellPlace, i, "XCLC", $"it has none, and holds {inside:N0} object{(inside == 1 ? "" : "s")}{(gone == 0 ? "" : $"; {gone:N0} of them {(gone == 1 ? "is" : "are")} in the header's list, so the game doesn't take the earlier version either: {(gone == 1 ? "it is" : "they are")} gone")}");
            }
        }
        if (Fo4)
        {
            for (int i = 0; i < seg.FirstUnresolved; i++)
                if ((seg[i].Flags & Partial) != 0 && LateLinks.TryGetValue(seg.SignatureOf(seg[i]), out var fields)) Late(read, side, i, fields, Hit);
            foreach (var mine in nodes.Value.Where(n => ReferenceEquals(n.Plugin, p) && n.Own))
                foreach (var other in nodes.Value)
                    if (other.Own && other.Number == mine.Number && !(ReferenceEquals(other.Plugin, p) && other.Entry == mine.Entry) && !SameEffect(mine, other)
                        && (other.Plugin.InPlay || side.HasMaster(other.Plugin.Name) || ReferenceEquals(other.Plugin, p)))
                        Hit(Node, mine.Entry, "DATA", $"number {mine.Number} is {session.Index.Describe(new RecordRef(other.Plugin.Id, other.Entry)).Label}'s too");
        }
    }

    // Fallout 4: the links the game turns into records only when every plugin is read, by the master list of the last plugin that holds
    // the record (F2-N06: ExtraDataList::InitItem, and the InitItem of the five types)
    static readonly Dictionary<string, string[]> LateLinks = new(StringComparer.Ordinal)
    {
        ["CELL"] = new[] { "LTMP", "XLCN", "XEZN", "XCMO", "XCAS", "XCIM", "XCWT", "XOWN" }, ["WRLD"] = new[] { "WNAM", "CNAM", "NAM2", "NAM3", "ZNAM", "XLCN", "XEZN", "LTMP" },
        ["LCTN"] = new[] { "PNAM", "NAM1", "FNAM", "MNAM" }, ["DIAL"] = new[] { "BNAM", "KNAM" }, ["QUST"] = new[] { "QTGL", "LNAM", "XNAM" },
    };

    void Late(Reading read, PluginSide side, int entry, string[] fields, Action<GameRule, int, string?, string> hit)
    {
        if (!side.InData || session.Index.Versions(session.Index.FormKeyOf(new RecordRef(side.Plugin.Id, entry))) is not { } versions) return;
        // The last plugin that holds it, and the last whole version under it
        var held = versions.Holders.Where(h => session.Index.Plugins[h.Plugin].InPlay || h.Plugin == side.Plugin.Id).ToList();
        if (held.Count < 2 || held[^1].Plugin != side.Plugin.Id) return;
        int at = held.Count - 2;
        while (at >= 0 && (session.Index.Plugins[held[at].Plugin].Segment![held[at].Entry].Flags & Partial) != 0) at--;
        if (at < 0) return;
        var whole = session.Index.Plugins[held[at].Plugin];
        var raw = read.Raw(whole, held[at].Entry); var mine = read.Raw(side.Plugin, entry);
        foreach (string field in fields)
        {
            if (First(raw, field, 4) is not { } link || U(link) == 0 || First(mine, field, 4) != null || !whole.FormIds.TryResolve(U(link), out string owner, out uint id)) continue;
            bool same = side.Plugin.FormIds.TryResolve(U(link), out string owner2, out uint id2) && id == id2 && owner.Equals(owner2, StringComparison.OrdinalIgnoreCase);
            if (!same) hit(Links, entry, field, $"{U(link):X8} is {session.Winner(owner, id)?.Info.Label ?? $"{id:X6}:{owner}"} in {whole.Name}'s version, and {id2:X6}:{owner2} by this plugin's list{(session.Winner(owner2, id2) == null ? ", which isn't there" : "")}");
        }
    }

    // ------------------------------------------------------------------ Add-on nodes, package templates, lines
    sealed record Node1(IndexedPlugin Plugin, int Entry, uint Number, string Model, string Name, bool Own);

    /// <summary>One effect that two mods carry along: their meshes have one file name, or their names have a part in common
    /// (DCG_LightNode-TableLamp and JP2_LightNode-TableLamp). Eleven of the nineteen numbers two nodes share are such.</summary>
    static bool SameEffect(Node1 a, Node1 b) => a.Model.Length > 0 && Path.GetFileName(a.Model).Equals(Path.GetFileName(b.Model), StringComparison.OrdinalIgnoreCase)
        || a.Name.Split('_').Where(x => x.Length >= 8).Intersect(b.Name.Split('_'), StringComparer.OrdinalIgnoreCase).Any();

    /// <summary>The add-on nodes of the loaded plugins and of those asked about.</summary>
    List<Node1> AddonNodes(Reading read, IReadOnlyList<PluginSide> sides)
    {
        var list = new List<Node1>();
        var plugins = sides.Select(s => s.Plugin).Concat(session.Index.Plugins.Where(p => p is { InPlay: true, Segment: not null })).Distinct();
        foreach (var p in plugins)
            foreach (int i in p.Segment!.EntriesOf("ADDN"))
            {
                var raw = read.Raw(p, i);
                if (First(raw, "DATA", 4) is { } d) list.Add(new(p, i, U(d), First(raw, "MODL") is { } m ? Encoding.Latin1.GetString(m).TrimEnd('\0') : "", p.Segment.EditorId(i) ?? "", p.Segment[i].Owner == p.Segment.SelfOwner));
            }
        return list;
    }

    /// <summary>The cells that pack-ins (PKIN) of a plugin or its masters are made of.</summary>
    HashSet<string> PackInCells(PluginSide side)
    {
        var plugins = side.Masters.Select(m => session.Index.Plugin(m)).Append(side.Plugin).Where(p => p?.Segment != null).Select(p => p!).ToList();
        var sets = plugins.Select(p => new ReadSet { Plugin = p, Signatures = p.Segment!.Signatures.Select(s => s.Signature == "PKIN").ToArray() }).ToList();
        var cells = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in RecordPipeline.Read<Found>(sets, (in PipelineRecord rec, List<Found> output) =>
        {
            var subs = new Subs(rec.Data);
            while (subs.Next()) if (subs.Sig == CNAM && subs.Data.Length == 4) output.Add(new(rec.Set, rec.EntryIndex, Listed, null, null, U(subs.Data)));
        }))
            if (plugins[f.Set].FormIds.TryResolve(f.A, out string owner, out uint id)) cells.Add($"{id:X6}:{owner}");
        return cells;
    }

    /// <summary>Every package of the loaded plugins that names a template, in the version the game uses.</summary>
    List<(IndexedPlugin, int, string, uint)> PackageUsers()
    {
        var plugins = session.Index.Plugins.Where(p => p is { InPlay: true, Segment: not null } && p.Segment.Signatures.Any(s => s.Signature == "PACK")).ToList();
        var sets = plugins.Select(p => new ReadSet { Plugin = p, Signatures = p.Segment!.Signatures.Select(s => s.Signature == "PACK").ToArray() }).ToList();
        var list = new List<(IndexedPlugin, int, string, uint)>();
        foreach (var f in RecordPipeline.Read<Found>(sets, (in PipelineRecord rec, List<Found> output) =>
        {
            if (rec.Problem != PipelineProblem.None) return;
            var subs = new Subs(rec.Data);
            while (subs.Next()) if (subs.Sig == PKCU && subs.Data.Length >= 12) { output.Add(new(rec.Set, rec.EntryIndex, Template, null, null, U(subs.Data, 4), U(subs.Data, 8))); return; }
        }))
        {
            var p = plugins[f.Set];
            if (f.A != 0 && session.Index.IsWinner(new RecordRef(p.Id, f.Entry)) && p.FormIds.TryResolve(f.A, out string owner, out uint id)) list.Add((p, f.Entry, $"{id:X6}:{owner}".ToLowerInvariant(), f.B));
        }
        return list;
    }

    /// <summary>A template (a package that names none) this plugin gives a higher version, and the packages that stay behind.</summary>
    void Raised(Reading read, PluginSide side, Found f, Lazy<List<(IndexedPlugin Plugin, int Entry, string Template, uint Version)>> users, Action<Found, string> add)
    {
        var p = side.Plugin; var e = p.Segment![f.Entry];
        if (f.A != 0 || f.B == 0 || e.Owner == p.Segment.SelfOwner || !side.InData || !p.InPlay || !session.Index.IsWinner(new RecordRef(p.Id, f.Entry))) return;
        string key = session.Index.FormKeyOf(new RecordRef(p.Id, f.Entry));
        var held = session.Index.Versions(key)!.Holders.Where(h => session.Index.Plugins[h.Plugin].InPlay).ToList();
        int at = held.FindIndex(h => h.Plugin == p.Id);
        if (at <= 0 || First(read.Raw(session.Index.Plugins[held[at - 1].Plugin], held[at - 1].Entry), "PKCU", 12) is not { } before || U(before, 8) >= f.B) return;
        var behind = users.Value.Where(u => u.Version < f.B && u.Template.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
        if (behind.Count > 0)
            add(f, $"it raises the version of this template from {U(before, 8)} to {f.B}, and {behind.Count:N0} package{(behind.Count == 1 ? "" : "s")} that use{(behind.Count == 1 ? "s" : "")} it stay{(behind.Count == 1 ? "s" : "")} lower: {string.Join("; ", behind.Take(8).Select(u => $"{session.Index.Describe(new RecordRef(u.Plugin.Id, u.Entry)).Label} in {u.Plugin.Name}"))}{(behind.Count > 8 ? "; …" : "")}");
    }

    /// <summary>Fallout 3, New Vegas: how many lines of the same quest, without a place of their own either, stood behind this one in its
    /// topic in the plugin it comes from.</summary>
    int Behind(Reading read, PluginSide side, Found f)
    {
        var p = side.Plugin; var seg = p.Segment!; var e = seg[f.Entry];
        string owner = seg.Names[e.Owner];
        if (session.Seen(side, owner, e.LocalId, mastersOnly: true) is not { } before) return 0;
        var bp = before.Plugin; var bseg = bp.Segment!; var line = before.Entry;
        if (!bseg.TryGetParent(line, out int topicOwner, out uint topic) || First(read.Raw(before), "PNAM") != null) return 0;
        string? Quest(IndexedPlugin of, RawRecord r) => First(r, "QSTI", 4) is { } q && of.FormIds.TryResolve(U(q), out string o, out uint id) ? $"{id:X6}:{o}".ToLowerInvariant() : null;
        string? quest = Quest(bp, read.Raw(before));
        int behind = 0;
        foreach (int i in bseg.EntriesOf("INFO"))
        {
            var x = bseg[i];
            if (x.Offset <= line.Offset || (x.Flags & Deleted) != 0 || !bseg.TryGetParent(x, out int o, out uint t) || o != topicOwner || t != topic) continue;
            var raw = read.Raw(bp, i);
            if (First(raw, "PNAM") == null && Quest(bp, raw) == quest) behind++;
        }
        return behind;
    }

    // ------------------------------------------------------------------ Several plugins at once
    /// <summary>check @all --what rules: every plugin of a set held against the rules.</summary>
    public RulesAnswer Over(string plugins) => session.Run(scope =>
    {
        session.Index.Refresh();
        if (All.Count == 0) throw new ReportException(None, "check <plugin> makes the other checks");
        var set = PluginSet.Parse(session, plugins, "@loaded");
        var answer = new RulesAnswer { Set = set };
        var sides = new List<PluginSide>();
        foreach (var p in set.Plugins)
        {
            if (p.Segment == null) { answer.Notes.Add($"{p.Name} can't be read ({p.Problems.ReadError ?? "it has no header index"}): left out."); continue; }
            ReportSession.AddSource(answer, p);
            sides.Add(session.Side(set.Plugins.Count == 1 && !ReferenceEquals(set.Index, session.Index) ? p.Path : p.Name));
        }
        answer.PluginsRead = sides.Count;
        var broken = Find(sides, out long records);
        foreach (var b in broken) answer.Breaks.Add((b, (ReferenceEquals(set.Index, session.Index) ? session.Index : set.Index).Describe(new RecordRef(b.Plugin.Id, b.Entry))));
        answer.Records = records;
        answer.Read.Add($"{ReportAnswer.N(records)} records of {ReportAnswer.Plural(sides.Count, "plugin")} from their bytes");
        return answer;
    });

    public static string None => $"no rule is known for {GameInfo.Name}: they were read in the code of Fallout 4, Starfield, New Vegas and Fallout 3";
}

public sealed class RulesAnswer : ReportAnswer
{
    public override string Kind => "rules";
    public required PluginSet Set { get; init; }
    public int PluginsRead;
    public long Records;
    public List<(RuleBreak Break, RecordInfo Record)> Breaks { get; } = new();

    protected override void Render(ReportBody body, ReportTextOptions options)
    {
        body.Head.Add($"{Plural(PluginsRead, "plugin")} of {Set.Shown} held against {Plural(GameRules.All.Count, "rule")} of {GameInfo.Name} ({GameRules.Read}): {Plural(Breaks.Count, "record")} in {Plural(Breaks.Select(b => b.Break.Plugin).Distinct().Count(), "plugin")} break{(Breaks.Count == 1 ? "s" : "")} one.");
        foreach (var g in Breaks.GroupBy(b => b.Break.Rule).OrderBy(g => g.Key.Level).ThenByDescending(g => g.Count()))
            body.Head.Add($"{(g.Key.Level == CheckLevel.Error ? "ERROR" : "WARN")} {g.Key.Name}: {N(g.Count())} in {Plural(g.Select(b => b.Break.Plugin).Distinct().Count(), "plugin")}; {g.Key.Loses}.");
        body.Empty = "No record breaks one.";
        if (Breaks.Count == 0) return;
        body.Head.Add("");
        body.Head.Add("| Plugin | Rule | Record | Type | What is wrong |"); body.Head.Add("|---|---|---|---|---|");
        foreach (var (b, r) in Breaks) body.Rows.Add($"| {Cell(b.Plugin.Name)} | {b.Rule.Name} | {Cell(r.Label)} | {r.Signature} | {(b.Field == null ? "" : b.Field + ": ")}{Cell(b.Problem)} |");
    }

    protected override void Fill(JsonObject json)
    {
        json["plugins"] = Set.Shown; json["pluginsRead"] = PluginsRead; json["records"] = Records;
        json["rules"] = new JsonArray(GameRules.All.Select(r => (JsonNode)new JsonObject { ["id"] = r.Id, ["rule"] = r.Name, ["level"] = r.Level == CheckLevel.Error ? "ERROR" : "WARN", ["loses"] = r.Loses, ["broken"] = Breaks.Count(b => b.Break.Rule == r) }).ToArray());
        json["breaks"] = JsonPart(json, Breaks, "rows", b => new JsonObject { ["plugin"] = b.Break.Plugin.Name, ["rule"] = b.Break.Rule.Id, ["formKey"] = b.Record.FormKey, ["record"] = b.Record.Label, ["signature"] = b.Record.Signature, ["field"] = b.Break.Field, ["problem"] = b.Break.Problem });
    }
}
