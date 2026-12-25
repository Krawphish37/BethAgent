// A condition's function parameters as links (GAPS S156). A CTDA holds, after its compare value (4) and its function
// index (a uint16 at 8, two bytes after it unknown), its function's parameters from byte 12 to 20 (Condition.Data's
// layoutOffset): Mutagen's condition reader (ConditionBinaryCreateTranslation.CreateDataFromBinaryInternal) picks the
// ConditionData kind by the function index (the XML's conditionFunction on each kind), and that kind's generated reader
// reads its fields one after another from byte 12: those of the CTDA (Int32, Float, an Enum of its byteLength, a FormLink,
// a FormLinkOrIndex), skipping its texts, which come from CIS1 and CIS2. A FormLink is a link; a FormLinkOrIndex is one
// unless the condition's flags (CTDA byte 0) say UseAliases (0x02) or UsePackageData (0x08), when it is an alias or a
// package data index (FormLinkOrIndex.UsesLink, which Mutagen's EnumerateFormLinks follows). A function no kind names is
// read as UnknownConditionData: two Int32, no link.
// The parameter fields are named as the kinds name them (FirstParameter, SecondParameter; GetIsVoiceType's
// VoiceTypeOrList, GetEventData's Record), one link field a condition place each: <c>Conditions[*]{ConditionFloat}.Data.FirstParameter</c>
// counts every kind's FirstParameter that is a link there. Mutagen's property of that name, on whichever kind the
// condition is, holds the same link.
// Mutagen 0.55.0-fixes.20 (C58 W19, C60) maps the parameters of UnknownConditionData and five string-parameter kinds
// (GetGraphVariableFloat, GetGraphVariableInt, HasVMScript, GetVMScriptVariable, GetVMQuestVariable) right through the
// interfaces; their record XML is unchanged, so the layout read here is too: GetVMQuestVariable's FirstParameter, its one
// link (a FormLinkOrIndex), stays first at CTDA byte 12 (move-fixes20.md; bethreport-tests link-census holds every link
// against Mutagen's).
// Skyrim's and Fallout 4's record XML name no conditionFunction and place no condition field (GAPS S252), so their
// readers are followed here from the decompiled 0.55.0-rebuild.2:
// - Skyrim (ConditionBinaryCreateTranslation.CreateDataFromBinaryInternal): the function index picks the kind named
//   after its Condition.Function member (GetIsID → GetIsIDConditionData; 402 members, 397 in its switch and the five
//   EP… ones, every name the same), GetVATSValue (407) the abstract AGetVATSValueConditionData, any other index
//   UnknownConditionData. AGetVATSValueConditionData.CreateFromBinary reads an int32 (its ValueFunction, 0 to 20) and
//   picks one of its 21 kinds by it (VatsKinds), else GetVATSValueUnknownConditionData; that kind's fields follow. Then
//   FillEndingParams: RunOnType, Reference (a FormID), RunOnTypeIndex.
// - Fallout 4 (ConditionFloat's FillBinaryDataCustom): GetEventData when the function index is 4672 (its Function and
//   Member, the two uint16 at 8, then Parameter3, a FormID at 12, then the ending: RunOnType at 16, Reference at 20,
//   Unknown3), else FunctionConditionData (FillBinaryParameterParsingCustom: two int32 at 12 and 16, each a FormID
//   when Mutagen's Condition.GetParameterTypes gives the function's parameter a Form category, then RunOnType at 20,
//   Reference at 24, Unknown3).
using System.Buffers.Binary;
using System.Globalization;
using BethAgent.SchemaGen;

namespace BethAgent.Records;

public static class ConditionParameters
{
    /// <summary>One link parameter of a kind: its field's name, its offset in the CTDA, and whether it is a FormLinkOrIndex.</summary>
    public readonly record struct Param(string Name, int Offset, bool OrIndex);

    sealed class Table
    {
        public readonly Dictionary<int, Param[]> ByFunction = new();
        /// <summary>Where the ending (RunOnType, Reference, …) starts, by function (Skyrim: after the kind's own fields).</summary>
        public readonly Dictionary<int, int> EndOf = new();
        /// <summary>A function whose kind is abstract (Skyrim's GetVATSValue): its kinds by the int32 at byte 12, the
        /// links and end of each, and the one for any other value.</summary>
        public readonly Dictionary<int, (Param[] Links, int End)[]> BySelector = new();
        public readonly Dictionary<int, (Param[] Links, int End)> SelectorDefault = new();
        public readonly Dictionary<int, string> KindByFunction = new();
        public string? CatchAll;
        public int? CatchAllEnd;
        public readonly List<string> Names = new();
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SchemaModel, Table> Tables = new();

    static Table Get(SchemaModel m) => Tables.GetValue(m, Make);

    /// <summary>For the walk check: the functions whose parameters don't end where Skyrim's condition ending starts, after
    /// two of four bytes. A field Mutagen adds must not move the reference behind it, and few records of a sample show it.</summary>
    public static IEnumerable<string> Misplaced(SchemaModel m)
    {
#if GAME_SKYRIM
        var t = Get(m);
        foreach (var (function, end) in t.EndOf) if (end != 20) yield return $"{t.KindByFunction[function]}: its parameters end at byte {end} of the condition, not 20";
        foreach (var (function, kinds) in t.BySelector) foreach (var (_, end) in kinds) if (end != 20) yield return $"a kind of {t.KindByFunction[function]}: its parameters end at byte {end} of the condition, not 20";
        if (t.CatchAllEnd is { } any && any != 20) yield return $"{t.CatchAll}: its parameters end at byte {any} of the condition, not 20";
#else
        yield break;
#endif
    }

    /// <summary>The flags (CTDA byte 0) that make a FormLinkOrIndex parameter an index: UseAliases, UsePackageData.</summary>
    public const byte IndexFlags = 0x02 | 0x08;

    /// <summary>The names of the parameter fields that are a link in some kind, in the kinds' order (FirstParameter,
    /// SecondParameter, VoiceTypeOrList, Record): each a link field at every condition place.</summary>
    public static IReadOnlyList<string> LinkNames(SchemaModel m) => Get(m).Names;

    /// <summary>The link parameters of the function a CTDA names (none for a function no kind names).</summary>
    public static IReadOnlyList<Param> Of(SchemaModel m, int function) => Get(m).ByFunction.TryGetValue(function, out var p) ? p : Array.Empty<Param>();

    /// <summary>The kind of ConditionData a function index picks (the XML's conditionFunction on each kind; "*" on the one
    /// that takes every index no other claims); null when the schema has none for it.</summary>
    public static string? KindOf(SchemaModel m, int function) { var t = Get(m); return t.KindByFunction.TryGetValue(function, out var k) ? k : t.CatchAll; }

    /// <summary>The links of one CTDA's parameters: field name, the FormID as stored, its offset.</summary>
    public static void Links(SchemaModel m, ReadOnlySpan<byte> ctda, Action<string, uint, int> link, Func<uint, bool>? inList = null)
    {
        if (ctda.Length < 10) return;
        int function = BinaryPrimitives.ReadUInt16LittleEndian(ctda[8..]);
        bool index = (ctda[0] & IndexFlags) != 0;
        foreach (var p in Params(Get(m), function, ctda).Links)
        {
            if (p.Offset + 4 > ctda.Length) continue;
            // A FormID where the flags say an index is a link all the same (HeldLinks)
            if (p.OrIndex && index && !(inList != null && BinaryPrimitives.ReadUInt32LittleEndian(ctda[p.Offset..]) is var held && HeldLinks.MayHold(held) && inList(held))) continue;
            link(p.Name, BinaryPrimitives.ReadUInt32LittleEndian(ctda[p.Offset..]), p.Offset);
        }
    }

    static (IReadOnlyList<Param> Links, int? End) Params(Table t, int function, ReadOnlySpan<byte> ctda)
    {
        if (t.BySelector.TryGetValue(function, out var kinds))
        {
            int sel = ctda.Length >= 16 ? BinaryPrimitives.ReadInt32LittleEndian(ctda[12..]) : -1;
            var k = sel >= 0 && sel < kinds.Length ? kinds[sel] : t.SelectorDefault[function];
            return (k.Links, k.End);
        }
        return (t.ByFunction.TryGetValue(function, out var p) ? p : Array.Empty<Param>(), t.EndOf.TryGetValue(function, out int e) ? e : null);
    }

    /// <summary>
    /// A CTDA's links in a game whose XML places no field of a condition (Skyrim, Fallout 4; see the top of this file):
    /// its parameters' and its Reference's, by field name under Data (Fallout 4's after the kind's mark, as its schema
    /// paths spell them: {FunctionConditionData}.ParameterOneRecord).
    /// False in another game: the XML's layout places them there.
    /// </summary>
    /// <param name="formVersion">The record's: a Fallout 4 record below 78 names an actor value by its old number (OlderForms.ActorValue).</param>
    public static bool HandLinks(SchemaModel m, ReadOnlySpan<byte> ctda, Action<string, uint, int> link, Func<uint, bool>? inList = null, int formVersion = int.MaxValue)
    {
#if GAME_SKYRIM
        if (ctda.Length < 12) return true;
        int function = BinaryPrimitives.ReadUInt16LittleEndian(ctda[8..]);
        Links(m, ctda, link, inList);
        var t = Get(m);
        int end = Params(t, function, ctda).End ?? (t.CatchAllEnd ?? 20);
        if (end + 8 <= ctda.Length) link("Reference", BinaryPrimitives.ReadUInt32LittleEndian(ctda[(end + 4)..]), end + 4);
        return true;
#elif GAME_FALLOUT4
        if (ctda.Length < 12) return true;
        int function = BinaryPrimitives.ReadUInt16LittleEndian(ctda[8..]);
        if (function == 4672)
        {
            if (ctda.Length >= 16) link("{GetEventData}.Parameter3", BinaryPrimitives.ReadUInt32LittleEndian(ctda[12..]), 12);
            if (ctda.Length >= 24) link("{GetEventData}.Reference", BinaryPrimitives.ReadUInt32LittleEndian(ctda[20..]), 20);
            Keyword("{GetEventData}", ctda, 16, 24);
            return true;
        }
        (Mutagen.Bethesda.Fallout4.Condition.ParameterType First, Mutagen.Bethesda.Fallout4.Condition.ParameterType Second, Mutagen.Bethesda.Fallout4.Condition.ParameterType) types;
        try { types = Mutagen.Bethesda.Fallout4.Condition.GetParameterTypes((Mutagen.Bethesda.Fallout4.Condition.Function)function); }
        catch (Exception) { types = default; }
        // Under Use Aliases or Use Pack Data a parameter that names a reference or an actor holds the quest alias's or the package
        // data's number, no record (M112, from 0.55.0-rebuild.5: ConditionBinaryCreateTranslation.HoldsIndex); the other kinds of
        // parameter name records under the flags too
        bool index = (ctda[0] & (byte)(Mutagen.Bethesda.Fallout4.Condition.Flag.ParametersUseAliases | Mutagen.Bethesda.Fallout4.Condition.Flag.UsePackData)) != 0;
        bool IsRecord(Mutagen.Bethesda.Fallout4.Condition.ParameterType type, uint stored) =>
            Mutagen.Bethesda.Fallout4.ParameterTypeMixIn.GetCategory(type) == Mutagen.Bethesda.Fallout4.Condition.ParameterCategory.Form
            && !(index && stored < 0x800 && type is Mutagen.Bethesda.Fallout4.Condition.ParameterType.ObjectReference or Mutagen.Bethesda.Fallout4.Condition.ParameterType.Actor);
        if (ctda.Length >= 16 && BinaryPrimitives.ReadUInt32LittleEndian(ctda[12..]) is var one && IsRecord(types.First, one))
            link("{FunctionConditionData}.ParameterOneRecord", types.First == Mutagen.Bethesda.Fallout4.Condition.ParameterType.ActorValue ? OlderForms.ActorValue(one, formVersion) : one, 12);
        if (ctda.Length >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(ctda[16..]) is var two && IsRecord(types.Second, two)) link("{FunctionConditionData}.ParameterTwoRecord", two, 16);
        if (ctda.Length >= 28) link("{FunctionConditionData}.Reference", BinaryPrimitives.ReadUInt32LittleEndian(ctda[24..]), 24);
        Keyword("{FunctionConditionData}", ctda, 20, 28);
        return true;
        // The third parameter is a keyword when the condition runs on a linked reference (4) and it isn't 0 or -1
        // (ConditionData's hand-written reader, from 0.55.0-rebuild.3)
        void Keyword(string kind, ReadOnlySpan<byte> c, int runOn, int at)
        {
            if (at + 4 <= c.Length && BinaryPrimitives.ReadInt32LittleEndian(c[runOn..]) == 4 && BinaryPrimitives.ReadUInt32LittleEndian(c[at..]) is not (0 or uint.MaxValue) and var keyword)
                link(kind + ".LinkedReferenceKeyword", keyword, at);
        }
#else
        return false;
#endif
    }

    /// <summary>Skyrim's GetVATSValue kinds, in the order of AGetVATSValueConditionData.ValueFunction (0 to 20) that
    /// AGetVATSValueConditionData.CreateFromBinary picks them by.</summary>
    static readonly string[] VatsKinds =
    {
        "Weapon", "WeaponOrList", "Target", "TargetOrList", "TargetDistance", "TargetPart", "Action", "IsSuccess",
        "IsCritical", "CriticalEffect", "CriticalEffectOrList", "IsFatal", "ExplodePart", "DismemberPart", "CripplePart",
        "WeaponType", "IsStranger", "IsParalyzingPalm", "ProjectileType", "DeliveryType", "CastingType",
    };

    static Table Make(SchemaModel m)
    {
        var t = new Table();
        int start = m.Objects.TryGetValue("Condition", out var cond) ? cond.Fields.FirstOrDefault(f => f.Name == "Data")?.LayoutOffsetNumber ?? 12 : 12;
        (Param[] Links, int End) Read(ObjDef od, int at)
        {
            var links = new List<Param>();
            foreach (var f in od.Fields.OrderBy(f => f.Ord))
            {
                // A text comes from CIS1 or CIS2; a field placed by hand-written code (the function itself) isn't read here
                // (f.Custom: it takes no bytes of its own. GetWithinDistance's DistanceIndex, from 0.55.0-rebuild.4, is Distance's
                // four bytes as a number; counted as four more, the condition's reference was read four bytes too far)
                if (f.Kind == "String" || f.Custom || f.Subrecord is "CIS1" or "CIS2" || f.LayoutOffsetNumber != null || f.Path != f.Name) continue;
                int? size = f.Kind switch
                {
                    "FormLink" or "FormLinkOrIndex" or "Int32" or "UInt32" or "Float" => 4,
                    "Int16" or "UInt16" => 2,
                    "Int8" or "UInt8" => 1,
                    "Enum" => f.Size ?? 4,
                    _ => null,
                };
                if (size is not int sz) break;
                if (f.Kind is "FormLink" or "FormLinkOrIndex")
                {
                    links.Add(new Param(f.Name, at, f.Kind == "FormLinkOrIndex"));
                }
                at += sz;
            }
            return (links.ToArray(), at);
        }
        // The function index of each kind: the XML's conditionFunction (Starfield), else (Skyrim) the kind named after
        // the function's Condition.Function member, as Mutagen's reader picks it (the top of this file)
        var byFunction = new List<(int Function, string Kind)>();
        var kinds = m.Variants("ConditionData").ToList();
        if (kinds.Any(k => m.Objects[k].ConditionFunction != null))
            foreach (var kind in kinds)
            {
                var od = m.Objects[kind];
                if (od.ConditionFunction == "*") t.CatchAll = kind;
                if (int.TryParse(od.ConditionFunction, NumberStyles.Integer, CultureInfo.InvariantCulture, out int function)) byFunction.Add((function, kind));
            }
#if GAME_SKYRIM
        else if (m.Enums.TryGetValue("Condition.Function", out var functions))
        {
            foreach (var member in functions)
                if (m.Objects.TryGetValue(member.Name + "ConditionData", out var od) && !od.Abstract) byFunction.Add(((int)member.Value, od.Name));
                else if (m.Objects.TryGetValue("A" + member.Name + "ConditionData", out var ab) && ab.Abstract)
                {
                    t.KindByFunction[(int)member.Value] = ab.Name;
                    var one = VatsKinds.Select(k => m.Objects.TryGetValue(member.Name + k + "ConditionData", out var v) ? Read(v, start + 4) : throw new InvalidDataException($"no {member.Name}{k}ConditionData in the schema")).ToArray();
                    t.BySelector[(int)member.Value] = one;
                    t.SelectorDefault[(int)member.Value] = m.Objects.TryGetValue(member.Name + "UnknownConditionData", out var u) ? Read(u, start) : (Array.Empty<Param>(), start);
                    // (AGetVATSValueConditionData.CreateFromBinary goes back over the number it read before it reads the
                    // unknown kind, which holds it: ValueType, Value)
                    foreach (var p in one.SelectMany(k => k.Links)) if (!t.Names.Contains(p.Name)) t.Names.Add(p.Name);
                }
            if (m.Objects.ContainsKey("UnknownConditionData")) t.CatchAll = "UnknownConditionData";
        }
#endif
        foreach (var (function, kind) in byFunction)
        {
            t.KindByFunction[function] = kind;
            var (links, end) = Read(m.Objects[kind], start);
            t.EndOf[function] = end;
            foreach (var p in links) if (!t.Names.Contains(p.Name)) t.Names.Add(p.Name);
            if (links.Length > 0) t.ByFunction[function] = links;
        }
        if (t.CatchAll != null) t.CatchAllEnd = Read(m.Objects[t.CatchAll], start).End;
        return t;
    }
}
