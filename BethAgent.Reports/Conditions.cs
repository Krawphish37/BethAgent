// Conditions as the reports show them: the function, its parameters with links labelled, what it runs on, the
// comparison, and whether it is joined to the next with OR. Read from a record's JSON beside the schema, so a value
// the JSON leaves out is its default (an operator left out is "equal to", a value left out is 0, and so is a parameter
// where the function takes a number: GetIsSex(0) asks for a male, GAPS S279).
// These games read a run of conditions joined with OR first, and all the runs must hold: A AND (B OR C). The text says so
// with brackets where a list has both words, and a condition is only ever left out of a text with its whole run (GAPS S279).
using System.Globalization;
using System.Text.Json.Nodes;
using BethAgent.Records;
using BethAgent.SchemaGen;

namespace BethAgent.Reports;

public sealed class ConditionParameter
{
    public required string Name { get; init; }
    /// <summary>The value as text: a number, or a link as EditorID (FormID:plugin).</summary>
    public required string Text { get; init; }
    /// <summary>The record a parameter names, when it is a link.</summary>
    public string? FormKey { get; init; }
}

public sealed class ConditionInfo
{
    /// <summary>The condition function: GetStageDone, GetIsID, GetLevel.</summary>
    public required string Function { get; init; }
    public List<ConditionParameter> Parameters { get; } = new();
    /// <summary>What the function runs on: Subject, Target, Reference, …</summary>
    public string RunOn { get; init; } = "Subject";
    /// <summary>The reference it runs on, when RunOn is Reference (a link).</summary>
    public string? Reference { get; init; }
    public string? ReferenceLabel { get; init; }
    /// <summary>Which one it runs on, when RunOn is QuestAlias (the alias's number in its quest), PackageData (the input's) or
    /// EventData (the event's member). Null: the condition names none (GAPS S282).</summary>
    public int? RunOnIndex { get; init; }
    /// <summary>The keyword of the link it follows, when RunOn is LinkedReference and the condition names one.</summary>
    public string? RunOnKeyword { get; init; }
    public string? RunOnKeywordLabel { get; init; }
    /// <summary>EqualTo, GreaterThanOrEqualTo, …</summary>
    public string Operator { get; init; } = "EqualTo";
    /// <summary>The value compared with: a number, or a global.</summary>
    public double? Value { get; init; }
    public string? Global { get; init; }
    public string? GlobalLabel { get; init; }
    /// <summary>True when the condition is joined to the next one with OR (AND otherwise).</summary>
    public bool Or { get; init; }
    public IReadOnlyList<string> Flags { get; init; } = Array.Empty<string>();

    public string OperatorSign => Operator switch
    {
        "EqualTo" => "=", "NotEqualTo" => "≠", "GreaterThan" => ">", "GreaterThanOrEqualTo" => "≥", "LessThan" => "<", "LessThanOrEqualTo" => "≤", var o => o,
    };

    public string ValueText => Global != null ? $"global {GlobalLabel ?? Global}" : (Value ?? 0).ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>True when the condition holds where its function gives 1 and not where it gives 0 (= 1, ≥ 1, > 0, ≠ 0): for a
    /// function that says yes or no (GetIsID), it must be yes. A global's value isn't known here (GAPS S279).</summary>
    public bool AsksForYes => Global == null && Holds(1) && !Holds(0);

    bool Holds(double given) => Operator switch
    {
        "EqualTo" => given == (Value ?? 0), "NotEqualTo" => given != (Value ?? 0), "GreaterThan" => given > (Value ?? 0),
        "GreaterThanOrEqualTo" => given >= (Value ?? 0), "LessThan" => given < (Value ?? 0), "LessThanOrEqualTo" => given <= (Value ?? 0), _ => false,
    };

    /// <summary>The flag that makes the condition run on the target where it says subject, and the other way round.</summary>
    public bool Swapped => Flags.Contains("SwapSubjectAndTarget");
    /// <summary>True when it runs on the subject: in a dialogue line, on the one who says it.</summary>
    public bool OnSubject => RunOn == "Subject" && !Swapped;

    /// <summary>What it runs on, with which one where the condition says so: QuestAlias 23, LinkedReference by keyword X. An event's
    /// member is two characters in the file (R1, K1), and is shown as those.</summary>
    string RunOnText
    {
        get
        {
            if (RunOnKeyword != null) return $"{RunOn} by keyword {RunOnKeywordLabel ?? RunOnKeyword}";
            if (RunOnIndex is { } n)
                return RunOn == "EventData" && n is > 0 and <= 0xFFFF && char.IsAsciiLetterOrDigit((char)(n & 0xFF)) && char.IsAsciiLetterOrDigit((char)(n >> 8))
                    ? $"{RunOn} {(char)(n & 0xFF)}{(char)(n >> 8)}" : $"{RunOn} {n.ToString(CultureInfo.InvariantCulture)}";
            return Reference != null ? $"{RunOn} {ReferenceLabel ?? Reference}" : RunOn;
        }
    }

    /// <summary>GetStageDone(MQ101 (…), 300) = 1</summary>
    public string Text
    {
        get
        {
            string args = Parameters.Count == 0 ? "" : "(" + string.Join(", ", Parameters.Select(p => p.Text)) + ")";
            string on = OnSubject ? "" : Swapped && RunOn is "Subject" or "Target" ? $" on {RunOn} (subject and target swapped)" : $" on {RunOnText}";
            return $"{Function}{args}{on} {OperatorSign} {ValueText}";
        }
    }

    public JsonObject ToJson()
    {
        var o = new JsonObject { ["function"] = Function };
        if (Parameters.Count > 0)
            o["parameters"] = new JsonArray(Parameters.Select(p => (JsonNode)(p.FormKey == null ? new JsonObject { ["name"] = p.Name, ["value"] = p.Text } : new JsonObject { ["name"] = p.Name, ["value"] = p.Text, ["formKey"] = p.FormKey })).ToArray());
        if (RunOn != "Subject") o["runOn"] = RunOn;
        if (RunOnIndex != null) o["runOnIndex"] = RunOnIndex;
        if (RunOnKeyword != null) o["runOnKeyword"] = RunOnKeywordLabel ?? RunOnKeyword;
        if (Reference != null) o["reference"] = ReferenceLabel ?? Reference;
        o["operator"] = Operator;
        if (Global != null) o["global"] = GlobalLabel ?? Global; else o["value"] = Value ?? 0;
        if (Or) o["or"] = true;
        o["text"] = Text;
        return o;
    }
}

public sealed class ConditionReader
{
    readonly RecordSchema _schema;
    readonly Func<string, string> _label;

    public ConditionReader(ReportSession session, Func<string, string> label) : this(session.Schema, label) { }

    /// <summary>A reader beside the schema alone: reading conditions out of a record's JSON takes nothing else of a session.</summary>
    public ConditionReader(RecordSchema schema, Func<string, string> label) { _schema = schema; _label = label; }

    static readonly HashSet<string> NotParameters = new(StringComparer.Ordinal)
    {
        // The CTDA's third parameter (bytes 28-31) is the run-on target's index, not a function's parameter: Starfield's
        // Unknown3 on the clean base, the old fork's ParameterThree, Skyrim's RunOnTypeIndex (GAPS S229). No function's
        // own ConditionData has a field of these names. It is told with what the condition runs on (One).
        RecordSplit.TypeKey, "RunOnType", "Reference", "ParameterThree", "Unknown3", "LinkedReferenceKeyword", "UseAliases", "UsePackageData", "RunOnTypeIndex",
    };
    /// <summary>The same for the games whose conditions hold their function as a value (see <see cref="One"/>).</summary>
    static readonly HashSet<string> NotParametersByValue = new(NotParameters, StringComparer.Ordinal)
    {
        "Function", "Unknown1", "Unknown2", "Unknown3", "Fluff", "CompareOperator", "Flags", "ComparisonValue", "ComparisonGlobal", "Versioning",
    };

    /// <summary>The conditions of a list as the JSON has it. Null or empty gives none.</summary>
    public List<ConditionInfo> Read(JsonNode? list)
    {
        var result = new List<ConditionInfo>();
        if (list is not JsonArray a) return result;
        foreach (var x in a)
            if (x is JsonObject c) result.Add(One(c));
        return result;
    }

    ConditionInfo One(JsonObject c)
    {
        // Skyrim and Starfield: the function is the kind of the condition's Data (GetStageDoneConditionData). Fallout 4: one
        // kind of Data for every function, with the function as its value. The older games: no Data, all in the condition.
        bool whole = GameInfo.Short == "Fallout3" || GameInfo.Short == "Oblivion";
        string kind = ReportSession.Str(c[RecordSplit.TypeKey]) ?? (whole ? "Condition" : "ConditionFloat");
        var data = whole ? c : c["Data"] as JsonObject ?? new JsonObject();
        string dataType = ReportSession.Str(data[RecordSplit.TypeKey]) ?? (whole ? "Condition" : "ConditionData");
        bool byValue = whole || dataType == "FunctionConditionData";
        string function = byValue ? ReportSession.Str(ReportSession.Value(_schema, data, dataType, "Function")) ?? "?" : dataType.EndsWith("ConditionData", StringComparison.Ordinal) && dataType.Length > 13 ? dataType[..^13] : dataType;
        var flags = (ReportSession.Value(_schema, c, kind, "Flags") as JsonArray)?.Select(f => ReportSession.Str(f) ?? "").Where(f => f.Length > 0).ToList() ?? new List<string>();
        string runOn = ReportSession.Str(ReportSession.Value(_schema, data, dataType, "RunOnType")) ?? "Subject";
        // Oblivion has no Run On, and Fallout 3's oldest conditions hold none (their JSON then says Subject by leaving it out): a flag
        // says it, which Mutagen calls UseAliases in Fallout 3 and New Vegas, games with no quest aliases (GAPS S278, S279)
        if (runOn == "Subject" && flags.Any(f => f == "RunOnTarget" || (OldFlagNames && f == "UseAliases"))) runOn = "Target";
        string? reference = ReportSession.IsLink(data["Reference"], out var rk) ? ReportSession.Canon(rk) : null;
        // Which alias, package input or event member that is: the third parameter (-1: none), which Skyrim calls RunOnTypeIndex and
        // Fallout 4 and Starfield Unknown3. Of a linked reference it is a keyword, which only the last two have as a link. The older
        // games have neither (GAPS S282)
        int? index = runOn is "QuestAlias" or "PackageData" or "EventData"
            && int.TryParse(ReportSession.Str(ReportSession.Value(_schema, data, dataType, "RunOnTypeIndex") ?? ReportSession.Value(_schema, data, dataType, "Unknown3")), NumberStyles.Integer, CultureInfo.InvariantCulture, out int which)
            && which != -1 && (which != 0 || runOn != "EventData") ? which : null;
        string? keyword = runOn == "LinkedReference" && ReportSession.IsLink(data["LinkedReferenceKeyword"], out var kk) ? ReportSession.Canon(kk) : null;
        var value = c["ComparisonGlobal"] is { } cg && ReportSession.IsLink(cg, out _) ? cg : c["ComparisonValue"];
        string? global = ReportSession.IsLink(value, out var gk) ? ReportSession.Canon(gk) : null;
        double? number = global == null && value is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        var info = new ConditionInfo
        {
            Function = function, RunOn = runOn, Reference = reference, ReferenceLabel = reference == null ? null : _label(reference),
            RunOnIndex = index, RunOnKeyword = keyword, RunOnKeywordLabel = keyword == null ? null : _label(keyword),
            Operator = ReportSession.Str(ReportSession.Value(_schema, c, kind, "CompareOperator")) ?? "EqualTo",
            Value = global == null ? number ?? 0 : null, Global = global, GlobalLabel = global == null ? null : _label(global),
            Or = flags.Contains("OR"), Flags = flags,
        };
        Parameters(info, data, dataType, byValue, function, flags);
        return info;
    }

    static readonly bool OldFlagNames = GameInfo.Short == "Fallout3";

    /// <summary>
    /// The function's parameters, in the file's order. A number the JSON leaves out (or gives as 0 or -1) is shown where the
    /// function takes a number there, and only there: every condition has the two places, whatever its function takes, and
    /// IsSneaking(0) would say something that isn't so. An empty link says nothing (GAPS S279).
    /// </summary>
    void Parameters(ConditionInfo info, JsonObject data, string dataType, bool byValue, string function, IReadOnlyList<string> flags)
    {
        bool Add(string name, JsonNode? x, bool takes)
        {
            if (x == null) return false;
            if (ReportSession.IsLink(x, out var fk)) { string key = ReportSession.Canon(fk); info.Parameters.Add(new ConditionParameter { Name = name, Text = _label(key), FormKey = key }); return true; }
            // (an enum of flags is a list of its names)
            string text = x is JsonArray names ? string.Join("+", names.Select(ReportSession.Str)) : ReportSession.Str(x) ?? "";
            if (text.Length == 0 || text == "Null" || (!takes && text is ("0" or "-1"))) return false;
            info.Parameters.Add(new ConditionParameter { Name = name, Text = text });
            return true;
        }
        var others = byValue ? NotParametersByValue : NotParameters;
        var done = new HashSet<string>(StringComparer.Ordinal);
        if (byValue)
            for (int slot = 0; slot < Slots.Length; slot++)
            {
                // Each of the two places is a text, a record or a number, by the function
                var (text, record, number) = Slots[slot];
                done.Add(text); done.Add(record); done.Add(number);
                bool takes = TakesNumber(function, slot, flags);
                if (Add(text, data[text], false) || Add(record, data[record], false) || Add(number, data[number], takes)) continue;
                if (takes) info.Parameters.Add(new ConditionParameter { Name = number, Text = "0" });
            }
        else
        {
            static bool True(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out bool b) && b;
            // The flags that make a parameter an alias's or a package data input's number instead of a link: 0 is one of them
            bool indexed = True(data["UseAliases"]) || True(data["UsePackageData"]);
            foreach (var prop in _schema.Props(dataType))
            {
                if (others.Contains(prop.Name) || prop.Name.Contains("Unused", StringComparison.Ordinal)) continue;
                done.Add(prop.Name);
                bool takes = KindTakesNumber(dataType, prop.Main, indexed);
                if (Add(prop.Name, data[prop.Name], takes) || !takes) continue;
                string text = prop.Main.Kind == "FormLinkOrIndex" ? "0" : ReportSession.Str(FieldLookup.DefaultOf(_schema, prop.Main).Json) ?? "0";
                info.Parameters.Add(new ConditionParameter { Name = prop.Name, Text = text == "0.0" ? "0" : text });
            }
        }
        // What is left: a field the schema has no parameter for
        foreach (var (name, x) in data)
            if (!done.Contains(name) && !others.Contains(name) && !name.Contains("Unused", StringComparison.Ordinal)) Add(name, x, false);
    }

    /// <summary>The two parameter places of the games whose conditions hold their function as a value: the text's field, the
    /// record's and the number's (only one of them is filled).</summary>
    static readonly (string Text, string Record, string Number)[] Slots = GameInfo.Short == "Fallout4"
        ? new[] { ("ParameterOneString", "ParameterOneRecord", "ParameterOneNumber"), ("ParameterTwoString", "ParameterTwoRecord", "ParameterTwoNumber") }
        : new[] { ("FirstParameterString", "FirstParameterRecord", "FirstParameter"), ("SecondParameterString", "SecondParameterRecord", "SecondParameter") };

    /// <summary>
    /// True where a function takes a number in its first (0) or second (1) place, in the games whose conditions hold their
    /// function as a value. Fallout 4: Mutagen's own table. Oblivion, Fallout 3 and New Vegas: Mutagen only knows which
    /// parameters are records there, so these are the functions whose code in New Vegas uses the place as a number (its
    /// condition functions, as the game's program has them), by the names the three games share; GetVATSValue, a stage and
    /// a script's variable are as in Mutagen's table for Skyrim. New Vegas's own functions have no name in Mutagen, so they
    /// come as their numbers: 420, 421 a quest's objective; 573, 574, 575 a reputation's kind (0 or 1). Its HasPerk has a
    /// second place that only turns something on: its 0 isn't shown.
    /// </summary>
    static bool TakesNumber(string function, int slot, IReadOnlyList<string> flags)
    {
#if GAME_FALLOUT4
        if (!Enum.TryParse<Mutagen.Bethesda.Fallout4.Condition.Function>(function, out var f)) return false;
        var types = Mutagen.Bethesda.Fallout4.Condition.GetParameterTypes(f);
        var category = Mutagen.Bethesda.Fallout4.ParameterTypeMixIn.GetCategory(slot == 0 ? types.First : types.Second);
        return category == Mutagen.Bethesda.Fallout4.Condition.ParameterCategory.Number
            || category == Mutagen.Bethesda.Fallout4.Condition.ParameterCategory.Form && (flags.Contains("ParametersUseAliases") || flags.Contains("UsePackData"));
#else
        return slot == 0
            ? function is "GetPos" or "GetAngle" or "GetStartingPos" or "GetStartingAngle" or "GetActorValue" or "GetBaseActorValue" or "GetPermanentActorValue"
                or "IsWeaponSkillType" or "GetIsSex" or "GetPCIsSex" or "GetIsUsedItemType" or "GetIsObjectType" or "GetPCMiscStat" or "MenuMode"
                or "GetPlayerControlsDisabled" or "IsLimbGone" or "GetIsCreatureType" or "IsPlayerActionActive" or "IsInCriticalStage" or "GetIsAlignment"
                or "GetIsUsedItemEquipType" or "GetVATSValue"
            : function is "GetStageDone" or "GetCrime" or "GetQuestVariable" or "GetScriptVariable" or "420" or "421" or "573" or "574" or "575";
#endif
    }

    /// <summary>
    /// The same for the games with a kind of Data for each function (Skyrim, Starfield), where the kind's fields say it: an
    /// alias's or package data's number where the flags make a link one, an enum, a number. Skyrim's kinds call the places
    /// their function doesn't take unused; Starfield's call every number FirstParameter and SecondParameter, so there
    /// Mutagen's table of the functions' parameters says which are taken.
    /// </summary>
    bool KindTakesNumber(string dataType, FieldDef field, bool indexed)
    {
        if (field.Kind == "FormLinkOrIndex") return indexed;
        if (field.Nullable || dataType == "UnknownConditionData" || field.Kind is not ("Enum" or "Float" or "Int8" or "UInt8" or "Int16" or "UInt16" or "Int32" or "UInt32")) return false;
#if GAME_STARFIELD
        if (field.Kind != "Enum" && field.Name is ("FirstParameter" or "SecondParameter"))
        {
            if (!_schema.Model.Objects.TryGetValue(dataType, out var kind) || !int.TryParse(kind.ConditionFunction, NumberStyles.Integer, CultureInfo.InvariantCulture, out int function)) return false;
            var types = Mutagen.Bethesda.Starfield.Condition.GetParameterTypes((Mutagen.Bethesda.Starfield.Condition.Function)function);
            return NumberTypes.Contains((field.Name == "FirstParameter" ? types.First : types.Second).ToString());
        }
#endif
        return true;
    }

#if GAME_STARFIELD
    /// <summary>Mutagen's Condition.ParameterType members that aren't records or texts.</summary>
    static readonly HashSet<string> NumberTypes = new(StringComparer.Ordinal)
    {
        "Alias", "Alignment", "Axis", "BiomeMask", "CastingSource", "CrimeType", "CriticalStage", "DamageCauseType", "EquipType", "Event", "Float", "FormType",
        "FurnitureEntry", "Integer", "LimbCategory", "MiscStat", "Packdata", "PerkCategory", "PerkSkillGroup", "PerkSkillGroupComparison", "Pronoun", "QuestStage",
        "ReactionType", "Sex", "WardState",
    };
#endif

    /// <summary>The runs of a list of conditions: each is one condition, or several joined with OR. The game asks each run by
    /// itself, and all of them must hold.</summary>
    public static List<List<ConditionInfo>> Runs(IEnumerable<ConditionInfo> conditions)
    {
        var runs = new List<List<ConditionInfo>>();
        bool open = false;
        foreach (var c in conditions)
        {
            if (!open) runs.Add(new List<ConditionInfo>());
            runs[^1].Add(c);
            open = c.Or;
        }
        return runs;
    }

    /// <summary>Conditions as one line, joined with AND and OR; each run of OR in brackets where the list has both. To leave a
    /// condition out, leave out its whole run (<see cref="Runs"/>): the others keep their meaning then.</summary>
    public static string Text(IReadOnlyList<ConditionInfo> conditions)
    {
        var runs = Runs(conditions);
        return string.Join(" AND ", runs.Select(r =>
        {
            string text = string.Join(" OR ", r.Select(c => c.Text));
            return r.Count > 1 && runs.Count > 1 ? $"({text})" : text;
        }));
    }
}
