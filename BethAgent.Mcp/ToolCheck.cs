using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;

namespace BethAgent.Mcp;

/// <summary>
/// What a call gives is held against what its tool takes, before the arguments are bound (GAPS S279). The library drops an
/// argument the tool doesn't have without a word, so a wider question was answered as if it had never been given; and of one
/// that is missing or of the wrong type it says only that the call failed. Here each is one line, "Error: … Fix: …", that
/// names the argument and what to write instead. What a tool takes comes from its method in <see cref="NewTools"/>.
/// </summary>
public static class ToolCheck
{
    sealed record Param(string Name, Type Type, bool Needed, string? Says);

    static readonly Dictionary<string, List<Param>> Tools = typeof(NewTools).GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Select(m => (Method: m, Name: m.GetCustomAttribute<McpServerToolAttribute>()?.Name ?? "")).Where(x => x.Name.Length > 0)
        .ToDictionary(x => x.Name, x => x.Method.GetParameters()
            .Where(p => p.ParameterType != typeof(CancellationToken) && !p.ParameterType.IsGenericType) // the call's own: progress and cancel
            .Select(p => new Param(p.Name ?? "", p.ParameterType, !p.HasDefaultValue, p.GetCustomAttribute<DescriptionAttribute>()?.Description)).ToList());

    /// <summary>A tool's verb: the arguments its command line takes without a name, in this order, and those only the
    /// command line has (each verb's Known list in BethAgent.Pack\Engine less the tool's own): they work through beth_run.</summary>
    sealed record Verb(string Name, string[] Bare, string[] OnlyRun);

    static readonly Dictionary<string, Verb> Verbs = new()
    {
        ["beth_find"] = new("find", ["query"], []),
        ["beth_record"] = new("record", ["record"], []),
        ["beth_describe"] = new("describe", ["what"], ["all", "max_chars"]),
        ["beth_query"] = new("query", ["sql"], ["max_chars", "file"]),
        ["beth_refs"] = new("refs", ["record"], ["search"]),
        ["beth_compare"] = new("compare", ["kind"], ["plugin", "max_chars", "language", "all"]),
        ["beth_loadorder"] = new("loadorder", ["view", "plugin"], ["since", "limit"]),
        ["beth_check"] = new("check", ["plugin"], ["max_chars", "language", "all"]),
        ["beth_saved"] = new("saved", ["action", "name", "args"], ["plugins", "scope", "language", "max_chars", "overwrite", "file"]),
    };

    /// <summary>Names that mean the same: of a group that holds the name given, the first one the tool has is the one to write.</summary>
    static readonly string[][] Alike =
    [
        ["limit", "rows", "max_rows", "max_results", "count", "top", "page_size"],
        ["plugins", "in", "plugin", "mod", "mods", "file"],
        ["types", "type", "signature", "signatures", "sig", "record_type"],
        ["record", "query", "sql", "what", "name", "id", "formid", "form_id", "formkey", "form_key", "editorid", "editor_id", "edid", "search", "pattern", "term", "type", "field", "record_a"],
        ["a", "plugin", "plugins", "in", "file", "left", "plugin_a"],
        ["b", "right", "plugin_b", "reference", "other"],
        ["view", "kind", "what", "action", "mode"],
        ["language", "lang", "locale"],
        ["fields", "field", "path", "paths"],
        ["max_chars", "max_characters", "max_length"],
        ["args", "command", "arguments", "params", "parameters", "parameter"],
        ["allow_heavy", "heavy", "force"],
        ["cursor", "page", "offset", "next"],
        ["job", "job_id", "id"],
        ["wait_seconds", "wait", "timeout"],
        ["plugin", "name", "path"], // last: a tool that asks about records means those by a name
    ];

    /// <summary>What an argument takes, where its description in the tool's definition doesn't say it.</summary>
    static readonly Dictionary<string, string> Hints = new()
    {
        ["beth_refs.record"] = "a FormKey or an EditorID", ["beth_compare.kind"] = "versions, records, plugin_vs_masters, plugins or patch_vs_reference",
        ["beth_job.job"] = "the job number a call came back with", ["beth_run.args"] = "the verb and its words as a list, one item a word",
    };

    static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The call's own answer form, for an error said before the tool runs.</summary>
    public static bool WantsJson(IReadOnlyDictionary<string, JsonElement> args) =>
        args.TryGetValue("format", out var f) && f.ValueKind == JsonValueKind.String && string.Equals(f.GetString(), "json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Null when the call can go on, else its one line. <paramref name="args"/>: the arguments as they go on to the tool:
    /// one given as null is one not given, a number written as a text is the number, a word of beth_run's args that was
    /// written as a number is a word, and args sent as one text in JSON are the list or the object in it.
    /// </summary>
    public static string? Check(string tool, IDictionary<string, JsonElement>? given, out Dictionary<string, JsonElement> args)
    {
        args = new Dictionary<string, JsonElement>();
        if (given != null)
            foreach (var kv in given)
                if (kv.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)) args[kv.Key] = kv.Value;
        if (!Tools.TryGetValue(tool, out var takes)) return null; // the library says that there is no such tool
        if (args.TryGetValue("args", out var sent)) args["args"] = Unwrapped(sent);
        foreach (var name in args.Keys)
            if (!takes.Any(p => p.Name == name)) return Unknown(tool, takes, args, name);
        foreach (var p in takes)
            if (p.Needed && !args.ContainsKey(p.Name)) return $"Error: {tool} needs {p.Name}, and it wasn't given. Fix: add \"{p.Name}\": {Takes(tool, p)}.";
        foreach (var p in takes)
            if (args.TryGetValue(p.Name, out var value) && Wrong(tool, p, value, args) is { } wrong) return wrong;
        return null;
    }

    /// <summary>What an argument takes, in words: its own description, or its type.</summary>
    static string Takes(string tool, Param p) =>
        Hints.TryGetValue(tool + "." + p.Name, out var hint) ? hint : p.Says is { Length: > 0 } says ? says.TrimEnd('.')
        : p.Type == typeof(bool) ? "true or false" : p.Type == typeof(int) ? "a whole number" : p.Type == typeof(string[]) ? "a list of texts" : "a text";

    // ---------------------------------------------------------------- An argument the tool doesn't have
    static string Unknown(string tool, List<Param> takes, Dictionary<string, JsonElement> args, string name)
    {
        var value = args[name];
        // maxChars, max-chars and MAX_CHARS are max_chars
        string plain = Regex.Replace(name.Trim().TrimStart('-'), "(?<=[a-z0-9])(?=[A-Z])", "_").Replace('-', '_').ToLowerInvariant();
        string head = $"Error: {tool} has no argument named '{name}', so nothing was asked. Fix: ", tail = $". {tool} takes {string.Join(", ", takes.Select(p => p.Name))}.";
        var others = args.Where(kv => kv.Key != name).ToDictionary(kv => kv.Key, kv => kv.Value);
        if (takes.FirstOrDefault(p => p.Name == plain) is { } same) return head + Instead(same) + tail;
        if (tool == "beth_run" && (args.ContainsKey("args") || !Alike.First(g => g[0] == "args").Contains(plain)))
            return head + (plain is "json" ? "write \"format\": \"json\"" : $"put it among the words of args: {Form("beth_run", others, plain, value)}") + tail;
        Verbs.TryGetValue(tool, out var verb);
        // compare's plugin is the record's plugin of kind versions; for the other kinds the plugin meant is a
        bool versions = args.TryGetValue("kind", out var kind) && kind.ValueKind == JsonValueKind.String && kind.GetString() is "versions";
        if (verb != null && verb.OnlyRun.Contains(plain) && (tool != "beth_compare" || plain != "plugin" || versions))
            return value.ValueKind == JsonValueKind.False ? head + "leave it out: it is off unless it is asked for" + tail
                : head + $"beth_run takes it for this verb: beth_run {Form(tool, others, plain, value)}" + tail;
        // What beth_refs leaves out to save time is world data, and its yes to it is world: "leave it out" led to the answer without it again (GAPS S282)
        if (tool == "beth_refs" && Alike.First(g => g[0] == "allow_heavy").Contains(plain))
            return head + (AsText(value) is "false" ? "leave it out: world data that takes long to search is left out unless world is true" : Instead(takes.First(p => p.Name == "world"))) + tail;
        // A stored query's own parameters look like the tool's arguments: only the plain ones are looked for by another name
        var groups = tool == "beth_saved" ? Alike.Where(g => g[0] is "limit" or "allow_heavy" or "cursor" or "args") : Alike;
        // For these two, "type" and "what" ask which check or which comparison, and beth_check's own what is that too: none of them is what to look for (GAPS S282)
        string sought = (tool is "beth_check" or "beth_compare") && (plain is "what" or "type") ? "kind" : plain;
        foreach (var group in groups)
        {
            if (group[0] == "record" && tool == "beth_check") continue;
            if (group.Contains(sought) && group.FirstOrDefault(n => takes.Any(p => p.Name == n)) is { } means) return head + Instead(takes.First(p => p.Name == means)) + tail;
        }
        if (tool == "beth_saved")
            return head + $"a stored query's own parameters go in args: \"args\": {{\"{name}\": {Shown(AsText(value) ?? "…")}}}" + tail;
        // A name that means something, here or in another tool, is no typing error: formid isn't format (GAPS S282)
        bool known = Alike.Any(g => g.Contains(plain)) || Tools.Values.Any(t => t.Any(p => p.Name == plain));
        if (takes.Select(p => (Param: p, Far: Distance(plain, p.Name))).Where(x => !known && x.Far <= Math.Min(2, x.Param.Name.Length / 2) || plain.Length > 3 && (x.Param.Name.StartsWith(plain, StringComparison.Ordinal) || plain.StartsWith(x.Param.Name + "_", StringComparison.Ordinal)))
            .OrderBy(x => x.Far).Select(x => x.Param).FirstOrDefault() is { } near) return head + Instead(near) + tail;
        return head + "leave it out" + tail;

        string Instead(Param p) => args.ContainsKey(p.Name) ? $"use {p.Name} alone, which is given too"
            : Better(p, value) is { } better ? $"write \"{p.Name}\": {Shown(better)} ({Takes(tool, p)})" : $"use {p.Name} ({Takes(tool, p)})";
    }

    /// <summary>How many letters one name is from another.</summary>
    static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int corner = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(above, row[j - 1]) + 1, corner + (a[i - 1] == b[j - 1] ? 0 : 1));
                corner = above;
            }
        }
        return row[b.Length];
    }

    // ---------------------------------------------------------------- An argument of the wrong type
    static string? Wrong(string tool, Param p, JsonElement v, Dictionary<string, JsonElement> args)
    {
        string takes;
        if (p.Type == typeof(string)) { if (v.ValueKind == JsonValueKind.String) return null; takes = "one text"; }
        else if (p.Type == typeof(bool)) { if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return null; takes = "true or false, without quotes"; }
        else if (p.Type == typeof(int))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out _)) return null;
            if (Better(p, v) is int number) { args[p.Name] = JsonSerializer.SerializeToElement(number); return null; }
            takes = "a whole number";
        }
        else if (p.Type == typeof(string[]))
        {
            if (Words(v) is { } list) { args[p.Name] = JsonSerializer.SerializeToElement(list); return null; }
            takes = "a list of texts, one item a word";
        }
        else if (p.Name is "allow_heavy" or "world")
        {
            if (v.ValueKind is JsonValueKind.True or JsonValueKind.False || AsText(v)?.Trim().ToLowerInvariant() is "" or "true" or "false" or "1" or "0" or "yes" or "no" or "save_index" or "save-index") return null;
            return $"Error: {tool}'s {p.Name} doesn't take {Said(v)}. Fix: use true, false or \"save_index\".";
        }
        else // beth_saved's args: the query's parameters
        {
            if (v.ValueKind is JsonValueKind.Object or JsonValueKind.String or JsonValueKind.Array) return null;
            return $"Error: {tool}'s {p.Name} takes the query's parameters by name, not {Said(v)}. Fix: write them as an object: \"{p.Name}\": {{\"plugin\": \"x.esm\"}}.";
        }
        return $"Error: {tool}'s {p.Name} takes {takes}, not {Said(v)}. Fix: " + (Better(p, v) is { } better ? $"write \"{p.Name}\": {Shown(better)}." : $"give {Takes(tool, p)}.");
    }

    static string Said(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Array => "a list", JsonValueKind.Object => "an object", JsonValueKind.Number => "a number (" + v.GetRawText() + ")",
        JsonValueKind.String => "the text " + Shown(v.GetString() ?? ""), _ => v.GetRawText(),
    };

    /// <summary>The value as an argument of this type takes it, when what was given can only mean one thing; else null.</summary>
    static object? Better(Param p, JsonElement v)
    {
        string? text = AsText(v);
        if (p.Type == typeof(string)) return text;
        if (p.Type == typeof(string[]))
        {
            if (Words(Unwrapped(v)) is { } list) return list;
            // (a text that begins as a list and isn't one in JSON, single quotes in it, say: cut at its spaces it gave "[" and "," as words)
            if (v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith('[')) return null;
            return Regex.Matches(text, "\"([^\"]*)\"|[^\\s\"]+").Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Value).ToArray();
        }
        if (p.Type == typeof(int)) return int.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int n) ? n : null;
        if (p.Type == typeof(bool)) return text?.Trim().ToLowerInvariant() switch { "true" or "1" or "yes" => true, "false" or "0" or "no" => false, _ => null };
        return v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : text;
    }

    /// <summary>The items of a list of plain values as texts; null for anything else.</summary>
    static string[]? Words(JsonElement v) =>
        v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
            ? v.EnumerateArray().Select(x => AsText(x) ?? "").ToArray() : null;

    /// <summary>The list or the object a text holds in JSON: clients send args that way ("[\"sources\", \"darkstar.esm\"]" as one text;
    /// GAPS S282). Any other value is itself.</summary>
    static JsonElement Unwrapped(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.String || v.GetString() is not { } text || !(text.TrimStart().StartsWith('[') || text.TrimStart().StartsWith('{'))) return v;
        try { using var whole = JsonDocument.Parse(text); return whole.RootElement.Clone(); }
        catch (JsonException) { return v; }
    }

    /// <summary>A plain value as a text; a list of plain ones with commas between them. Null for an object, or a list of anything else.</summary>
    static string? AsText(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => v.GetRawText(),
        JsonValueKind.Array when v.EnumerateArray().All(x => x.ValueKind is JsonValueKind.String or JsonValueKind.Number) => string.Join(",", v.EnumerateArray().Select(AsText)),
        _ => null,
    };

    /// <summary>A value as JSON, a long text by its place only: the line stays a line.</summary>
    static string Shown(object value) => value is string[] words ? "[" + string.Join(", ", words.Select(w => Shown(w))) + "]"
        : JsonSerializer.Serialize(value is string { Length: > 80 } ? "<the same text>" : value, Relaxed);

    // ---------------------------------------------------------------- The same call through beth_run
    /// <summary>
    /// A call as beth_run takes it, with one more option: {"args": ["check", "x.esm", "--max-chars", "60000"], "game": "Skyrim"}.
    /// <paramref name="tool"/> beth_run: its own args with the option at their end.
    /// </summary>
    static string Form(string tool, IReadOnlyDictionary<string, JsonElement> args, string option, JsonElement? value)
    {
        var words = new List<string>();
        if (tool == "beth_run")
        {
            if (args.TryGetValue("args", out var line) && line.ValueKind == JsonValueKind.Array) words.AddRange(line.EnumerateArray().Select(x => AsText(x) ?? ""));
            if (words.Count == 0) words.Add("<verb>");
        }
        else
        {
            var verb = Verbs[tool];
            words.Add(verb.Name);
            if (tool == "beth_saved" && !args.ContainsKey("action")) words.Add("list");
            foreach (var bare in verb.Bare)
            {
                if (!args.TryGetValue(bare, out var v)) continue;
                if (v.ValueKind == JsonValueKind.Object) // a stored query's parameters
                    words.AddRange(v.EnumerateObject().Select(q => q.Name + "=" + (AsText(q.Value) is { } t ? t.Any(char.IsWhiteSpace) ? "\"" + t + "\"" : t : q.Value.GetRawText())));
                else if (bare == "args" && v.ValueKind == JsonValueKind.Array) words.AddRange(v.EnumerateArray().Select(x => AsText(x) ?? ""));
                else if (AsText(v) is { } text)
                    // The command line holds typed SQL to its last ';' (a shell may have cut it)
                    words.Add(bare != "sql" ? text : text.Length > 80 ? "<the same SQL, with ; at its end>" : text.TrimEnd().TrimEnd(';') + ";");
            }
            foreach (var kv in args)
                if (!verb.Bare.Contains(kv.Key) && kv.Key is not ("game" or "format" or "cursor" or "allow_heavy")) Option(kv.Key, kv.Value);
        }
        Option(option, value);
        string form = "{\"args\": " + Shown(words.ToArray());
        foreach (var kept in new[] { "allow_heavy", "game", "format" })
            if (args.TryGetValue(kept, out var v)) form += $", \"{kept}\": {v.GetRawText()}";
        return form + "}";

        void Option(string name, JsonElement? given)
        {
            string flag = "--" + name.Replace('_', '-');
            if (given is not { } v) { words.Add(flag); return; }
            string? text = AsText(v);
            if (text is "true") words.Add(flag); // true itself, or "true"
            else if (text is "false") { if (name == "world" && tool == "beth_refs") words.Add("--no-world"); }
            else if (name == "world" && text is "save_index" or "save-index") words.Add("--world=save-index");
            else { words.Add(flag); words.Add(text ?? v.GetRawText()); }
        }
    }

    /// <summary>
    /// For an error whose fix names an option the tool doesn't have, though its verb does ("… or raise max_chars"): the
    /// beth_run call that does it, else null (GAPS S279). The error's words are the verb's own, written for both ways in.
    /// A scope is that option only where no plugin was named: a cursor's error says "with the same SQL and scope that gave
    /// it", and a call with scope winners there answers another question (GAPS S282).
    /// </summary>
    public static string? WayThroughRun(string tool, IReadOnlyDictionary<string, JsonElement> args, string error)
    {
        int fix = error.IndexOf(" Fix: ", StringComparison.Ordinal);
        string wrong = fix >= 0 ? error[..fix] : error, ways = fix >= 0 ? error[fix..] : "";
        // A refused save has its way out in what is wrong: "… or ask to replace it (overwrite)"
        string option = error.Contains("(overwrite)", StringComparison.Ordinal) ? "overwrite" : Regex.IsMatch(ways, @"(?<![-\w])max_chars\b") ? "max_chars"
            : Regex.IsMatch(wrong, @"none was named|names no plugin\.?$") && Regex.IsMatch(ways, @"(?<![-\w])scope\b") ? "scope" : "";
        if (option.Length == 0) return null;
        if (tool != "beth_run" && !(Verbs.TryGetValue(tool, out var verb) && verb.OnlyRun.Contains(option))) return null;
        // "… is 4,123,456 characters, more than the 200,000 allowed": that many are needed
        string value = option == "scope" ? "winners" : Regex.Match(error, @"([\d,]+) characters") is { Success: true } size ? size.Groups[1].Value.Replace(",", "") : "<a larger number>";
        string form = Form(tool, args, option, option == "overwrite" ? null : JsonSerializer.SerializeToElement(value));
        return tool == "beth_run" ? $"With --{option.Replace('_', '-')}: {form}" : $"{tool} itself takes no {option}; beth_run does for this verb: beth_run {form}";
    }
}
