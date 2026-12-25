// archive: what is inside BA2 archives? A plugin's own archives ("<name> - *.ba2"), one .ba2, or every archive in
// Data. A summary per archive; a list with a pattern; a search for a file across archives; the text of one file;
// and files copied out to a folder. Loose files in Data that the game uses in place of an archived one are noted.
// The archives are read with Mutagen's archive reader, live: nothing about them is stored.
// Nothing is ever written to the Data folder or the game's folder, and a file whose path inside the archive would
// lead outside the target folder is refused. A file that is already in the target folder is the user's: it stays as it is
// and is listed, unless overwrite is asked for. Each file is written under another name and moved into place whole.
// An archive that is cut short (it ends before the files it lists do) is said, with the files that aren't whole (GAPS S279).
using BethAgent.Index;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BethAgent.Reports;

using static ReportAnswer;

public enum ArchiveMode { Summary, List, Show, Extract }

/// <summary>One archive in a summary.</summary>
public sealed class ArchiveSummary
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public long Length { get; init; }
    public int Files { get; init; }
    /// <summary>File extensions with how many files have each, the most common first.</summary>
    public List<(string Extension, int Count)> Kinds { get; init; } = new();
    /// <summary>Files that also exist as a loose file in Data: the game uses the loose one.</summary>
    public int LooseCopies { get; init; }
    public string? Error { get; init; }
    /// <summary>Files the archive lists that aren't whole: it is cut short and ends before they do.</summary>
    public int CutOff { get; init; }
}

/// <summary>One file in a list.</summary>
public sealed class ArchiveFileRow
{
    public required string Archive { get; init; }
    public required string Path { get; init; }
    /// <summary>Bytes. Null for a texture: the archive's table doesn't give a texture's size.</summary>
    public long? Size { get; init; }
    /// <summary>True when Data also holds the path as a loose file: the game uses the loose one.</summary>
    public bool LooseCopy { get; init; }
    /// <summary>True when the archive is cut short and ends before this file does.</summary>
    public bool CutOff { get; init; }
    /// <summary>The file's extension, lower case with its dot (".nif"); "" for none.</summary>
    public string Extension => System.IO.Path.GetExtension(Path).ToLowerInvariant();
}

/// <summary>
/// The archives a caller named (a plugin's own, one .ba2, or every one in Data) with every file in each: what
/// <c>archive &lt;plugin&gt; list</c> lists, as data for code (the add-on API's <c>GameData.Archives</c>).
/// </summary>
public sealed class ArchiveContents
{
    /// <summary>What was asked about: "darkstar.esm", "all archives in Data", "x.ba2".</summary>
    public required string Target { get; init; }
    /// <summary>The plugin the archives belong to, when a plugin was named.</summary>
    public string? Plugin { get; init; }
    /// <summary>True when the archives sit in the Data folder: only then can a loose file in Data stand in for one of their files.</summary>
    public bool InData { get; init; }
    /// <summary>The archives in name order. An archive that couldn't be read has its <see cref="ArchiveListing.Error"/> and no files.</summary>
    public List<ArchiveListing> Archives { get; } = new();
    /// <summary>Why there are none, an archive that couldn't be read, a plugin file outside Data: one line each.</summary>
    public List<string> Notes { get; } = new();
    public long FileCount => Archives.Sum(a => (long)a.Files.Count);
}

/// <summary>One archive and every file in it, in the archive's own order.</summary>
public sealed class ArchiveListing
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    /// <summary>The archive file's size in bytes.</summary>
    public long Length { get; init; }
    /// <summary>Why it couldn't be read; its file list is then empty.</summary>
    public string? Error { get; init; }
    public List<ArchiveFileRow> Files { get; init; } = new();
}

public sealed class ArchiveAnswer : ReportAnswer
{
    public override string Kind => "archive";
    public ArchiveMode Mode { get; init; }
    /// <summary>What was asked about, for the heading: "darkstar.esm", "all archives in Data", "x.ba2".</summary>
    public required string Target { get; init; }
    public List<ArchiveSummary> Archives { get; } = new();
    public string? Pattern { get; init; }
    /// <summary>How many files the pattern was held against.</summary>
    public long FilesLookedAt { get; set; }
    public List<ArchiveFileRow> Files { get; } = new();

    // show
    public ArchiveFileRow? Shown { get; set; }
    public long ShownBytes { get; set; }
    public bool ShownIsText { get; set; }
    public string? Text { get; set; }

    // extract
    public string? To { get; set; }
    public long ExtractedBytes { get; set; }
    /// <summary>Files not written because their path inside the archive leads outside the target folder.</summary>
    public List<ArchiveFileRow> Refused { get; } = new();
    /// <summary>Files not written because the target folder already has one of that name (GAPS S279).</summary>
    public List<ArchiveFileRow> AlreadyThere { get; } = new();
    /// <summary>Files of the target folder that were replaced, as asked for.</summary>
    public List<ArchiveFileRow> Replaced { get; } = new();
    /// <summary>Files not written because the archive doesn't hold them whole, each with why.</summary>
    public List<(ArchiveFileRow File, string Why)> NotWhole { get; } = new();
    /// <summary>Paths that more than one of the archives holds: the archive the file was taken from, and each of the others with
    /// why it wasn't taken from that one (<see cref="ArchiveOrder.Choose"/>).</summary>
    public List<(string Path, string From, IReadOnlyList<(string Archive, string Why)> Others)> InSeveral { get; } = new();

    public long TotalBytes => Archives.Sum(a => a.Length);
    public long TotalFiles => Archives.Sum(a => (long)a.Files);

    protected override void Fill(JsonObject json)
    {
        json["mode"] = Mode.ToString().ToLowerInvariant();
        json["target"] = Target;
        json["archives"] = new JsonArray(Archives.Select(a =>
        {
            var o = new JsonObject { ["archive"] = a.Name, ["files"] = a.Files, ["bytes"] = a.Length };
            o["kinds"] = new JsonObject(a.Kinds.Select(k => new KeyValuePair<string, JsonNode?>(k.Extension.Length == 0 ? "(none)" : k.Extension, k.Count)));
            o["looseCopies"] = a.LooseCopies;
            if (a.CutOff > 0) o["filesCutOff"] = a.CutOff;
            if (a.Error != null) o["error"] = a.Error;
            return (JsonNode)o;
        }).ToArray());
        if (Pattern != null) json["pattern"] = Pattern;
        if (Mode != ArchiveMode.Summary)
        {
            json["filesLookedAt"] = FilesLookedAt;
            json["files"] = new JsonArray(Files.Select(f => (JsonNode)Row(f)).ToArray());
        }
        if (Shown != null)
        {
            var o = Row(Shown); o["bytes"] = ShownBytes; o["isText"] = ShownIsText;
            if (Text != null) o["text"] = Text;
            json["shown"] = o;
        }
        if (Mode == ArchiveMode.Extract)
        {
            json["to"] = To; json["extracted"] = Files.Count; json["extractedBytes"] = ExtractedBytes;
            json["refused"] = new JsonArray(Refused.Select(f => (JsonNode)Row(f)).ToArray());
            json["alreadyThere"] = new JsonArray(AlreadyThere.Select(f => (JsonNode)Row(f)).ToArray());
            json["replaced"] = new JsonArray(Replaced.Select(f => (JsonNode)Row(f)).ToArray());
            json["notWhole"] = new JsonArray(NotWhole.Select(f => { var o = Row(f.File); o["why"] = f.Why; return (JsonNode)o; }).ToArray());
            json["inSeveral"] = new JsonArray(InSeveral.Select(f => (JsonNode)new JsonObject { ["file"] = f.Path, ["from"] = f.From, ["notFrom"] = new JsonArray(f.Others.Select(x => (JsonNode)new JsonObject { ["archive"] = x.Archive, ["why"] = x.Why }).ToArray()) }).ToArray());
        }

        static JsonObject Row(ArchiveFileRow f)
        {
            var o = new JsonObject { ["archive"] = f.Archive, ["file"] = f.Path };
            if (f.Size != null) o["size"] = f.Size;
            if (f.LooseCopy) o["looseCopyInData"] = true;
            if (f.CutOff) o["cutOff"] = true;
            return o;
        }
    }

    /// <summary>"First.bsa: Second.esp loads after First.esp, so the game uses its file"; with several, each one's reason behind
    /// it in brackets (GAPS S282).</summary>
    internal static string NotFrom(IReadOnlyList<(string Archive, string Why)> others) =>
        others.Count == 1 ? $"{others[0].Archive}: {others[0].Why}" : string.Join(", nor from ", others.Select(x => $"{x.Archive} ({x.Why})"));

    internal static string Kb(long? bytes) => bytes == null ? "" : BethAgent.Records.Sizes.Text(bytes.Value);

    protected override void Render(ReportBody body, ReportTextOptions o)
    {
        string many = $"{Plural(Archives.Count, "archive")}, {Plural(TotalFiles, "file")}, {ArchiveStore.SizeText(TotalBytes)}";
        switch (Mode)
        {
            case ArchiveMode.Summary:
                body.RowNoun = "archives";
                body.Head.Add($"Archives of {Target}: {many}.");
                if (Archives.Count == 0) break;
                body.Head.Add("| Archive | Files | Size | Kinds | Loose copies in Data |");
                body.Head.Add("| :--- | ---: | ---: | :--- | ---: |");
                foreach (var a in Archives)
                    body.Rows.Add($"| {Cell(a.Name)} | {(a.Error != null ? "couldn't be read: " + Cell(a.Error) : N(a.Files))} | {ArchiveStore.SizeText(a.Length)} | " +
                        $"{string.Join(", ", a.Kinds.Take(o.Detail ? int.MaxValue : 6).Select(k => $"{(k.Extension.Length == 0 ? "(none)" : k.Extension)} {N(k.Count)}"))}{(!o.Detail && a.Kinds.Count > 6 ? ", …" : "")} | {(a.LooseCopies > 0 ? N(a.LooseCopies) : "")} |");
                break;
            case ArchiveMode.List:
                body.RowNoun = "files";
                body.Head.Add($"{(Pattern == null ? "Files" : $"Files matching \"{Pattern}\"")} in {Target} ({many}): {N(Files.Count)}.");
                if (Files.Count > 0)
                {
                    body.Head.Add("| Archive | File | Size | Loose copy in Data |");
                    body.Head.Add("| :--- | :--- | ---: | :--- |");
                }
                foreach (var f in Files) body.Rows.Add($"| {Cell(f.Archive)} | {Cell(f.Path)} | {Kb(f.Size)}{(f.CutOff ? (f.Size == null ? "" : ", ") + "NOT WHOLE" : "")} | {(f.LooseCopy ? "yes: the game uses the loose file" : "")} |");
                break;
            case ArchiveMode.Show:
                body.RowNoun = "lines";
                body.Head.Add($"{Shown!.Path} ({Shown.Archive}, {N(ShownBytes)} bytes){(Shown.LooseCopy ? ": a loose copy in Data is used by the game in its place" : "")}:");
                if (Text == null) body.Rows.Add("It is a binary file. Copy it out with extract to open it in another tool.");
                else foreach (var line in Text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n')) body.Rows.Add(line);
                break;
            case ArchiveMode.Extract:
                body.RowNoun = "files";
                body.Head.Add($"Extracted {Plural(Files.Count, "file")}, {ArchiveStore.SizeText(ExtractedBytes)}, matching \"{Pattern}\" from {Target} to {To} (their folders inside the archive kept)." +
                    (Replaced.Count > 0 ? $" {Plural(Replaced.Count, "file")} of that folder replaced, as asked for." : "") +
                    (AlreadyThere.Count > 0 ? $" {Plural(AlreadyThere.Count, "file")} NOT extracted: {(AlreadyThere.Count == 1 ? "it is" : "they are")} already there, and nothing is replaced unless asked for (overwrite; command line: --overwrite)." : "") +
                    (NotWhole.Count > 0 ? $" {Plural(NotWhole.Count, "file")} NOT extracted: {(NotWhole.Count == 1 ? "it isn't" : "they aren't")} whole in the archive." : "") +
                    (Refused.Count > 0 ? $" {Plural(Refused.Count, "file")} refused: {(Refused.Count == 1 ? "its path leads" : "their paths lead")} outside that folder." : ""));
                Rows("REFUSED", Refused.Select(f => $"{f.Path} ({f.Archive}): its path leads outside the target folder").ToList());
                Rows("NOT WHOLE", NotWhole.Select(f => $"{f.File.Path} ({f.File.Archive}): {f.Why}").ToList());
                Rows("ALREADY THERE", AlreadyThere.Select(f => $"{f.Path} ({f.Archive}): the file in the folder was left as it is").ToList());
                Rows("REPLACED", Replaced.Select(f => $"{f.Path} ({f.Archive})").ToList());
                Rows("IN SEVERAL ARCHIVES", InSeveral.Select(f => $"{f.Path}: {(Files.Any(w => w.Path.Equals(f.Path, StringComparison.OrdinalIgnoreCase)) ? "taken" : "not written; it would be taken")} from {f.From}, not from {NotFrom(f.Others)}").ToList());
                if (o.Detail) foreach (var f in Files) body.Rows.Add($"{f.Path} ({f.Archive})");
                break;

                void Rows(string word, List<string> rows)
                {
                    const int Compact = 40;
                    int show = o.Detail ? rows.Count : Math.Min(rows.Count, Compact);
                    foreach (var r in rows.Take(show)) body.Rows.Add($"{word} {r}");
                    if (show < rows.Count) body.Rows.Add($"{word} … {N(rows.Count - show)} more (detail lists every one)");
                }
        }
    }
}

/// <summary>The archives a file report reads, and how the answer names them.</summary>
public sealed class ArchiveTarget
{
    public required string Shown { get; init; }
    public List<ArchiveStamp> Archives { get; } = new();
    /// <summary>The plugin the archives belong to, when a plugin was named.</summary>
    public string? Plugin { get; init; }
    /// <summary>True when the archives sit in the Data folder: only then can a loose file in Data stand in for one of their files.</summary>
    public bool InData { get; init; } = true;
    public List<string> Notes { get; } = new();

    /// <summary>Which copies of the archives were read, for an answer's source: each one for up to 6, a count and total size for more.</summary>
    public IEnumerable<string> SourceLines(string what = "archives") =>
        Archives.Count <= 6 ? Archives.Select(a => a.SourceLine)
        : new[] { $"{ReportAnswer.N(Archives.Count)} {what} ({string.Join(", ", Archives.Take(2).Select(a => a.Name))}, …), {ArchiveStore.SizeText(Archives.Sum(a => a.Length))}" };
}

public sealed partial class ArchiveReport
{
    static readonly HashSet<string> TextKinds = new(StringComparer.OrdinalIgnoreCase)
        { ".mat", ".json", ".txt", ".psc", ".xml", ".ini", ".csv", ".cfg", ".lst", ".html", ".css", ".js", ".bat", ".log", ".md" };

    readonly ReportSession _s;

    public ArchiveReport(ReportSession session) { _s = session; }

    /// <summary>
    /// The archives a caller names: "all" (every archive in Data), a .ba2 (a name in Data, or a path), or a plugin
    /// (a name, or a path): its own archives, "&lt;plugin name&gt; - &lt;part&gt;.ba2" (<see cref="ArchiveStore.OfPlugin"/>). A plugin file outside Data
    /// is matched with the archives in Data that carry its name, unless <paramref name="beside"/> asks for the ones
    /// beside the file.
    /// </summary>
    public static ArchiveTarget Resolve(ReportSession s, string target, bool beside = false)
    {
        var store = s.Archives;
        string text = target.Trim().Trim('"');
        if (text.Length == 0) throw new ReportException("no archive or plugin was named", GameInfo.ArchiveWords("give a plugin's name, a .ba2 file, or all"));
        if (text.Equals("all", StringComparison.OrdinalIgnoreCase) || text == "*")
        {
            var all = new ArchiveTarget { Shown = "all archives in Data" };
            foreach (var a in store.AllInData()) all.Archives.Add(ArchiveStore.Stamp(a));
            return all;
        }
        bool looksLikePath = text.IndexOfAny(new[] { '\\', '/' }) >= 0 || System.IO.Path.IsPathRooted(text);
        if (text.EndsWith(GameInfo.ArchiveExtension, StringComparison.OrdinalIgnoreCase))
        {
            var data = DataView.Of(store.DataFolder);
            string path = !looksLikePath && data.Find(text) is { } inData ? inData : System.IO.Path.GetFullPath(text);
            if (!File.Exists(path))
                throw new ReportException(looksLikePath ? $"there is no file {path}" : $"there is no archive named {text} in the Data folder", "give an archive's file name in Data or its full path, a plugin's name, or all");
            bool dataOwn = IsInside(store.DataFolder, path) || data.IsTop(path);
            var one = new ArchiveTarget { Shown = System.IO.Path.GetFileName(path) + (dataOwn ? "" : $" ({System.IO.Path.GetDirectoryName(path)})"), InData = dataOwn };
            one.Archives.Add(ArchiveStore.Stamp(path));
            return one;
        }
        // A plugin: by its name (it needn't be a file: its archives are found by the name), or by a path
        string name = System.IO.Path.GetFileName(text);
        string? folder = looksLikePath ? System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(text)) : null;
        bool outside = folder != null && !string.Equals(folder.TrimEnd('\\'), store.DataFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && !DataView.Of(store.DataFolder).IsTop(text);
        if (looksLikePath && !File.Exists(System.IO.Path.GetFullPath(text))) throw new ReportException($"there is no file {System.IO.Path.GetFullPath(text)}", "give a plugin's name in Data or the full path of a plugin file");
        string pluginName = BethAgent.Compare.CompareSession.PluginNameOf(name) ?? name;
        var besideIt = outside ? ArchiveStore.OfPlugin(folder!, pluginName) : new List<string>();
        var t = new ArchiveTarget
        {
            Shown = outside && beside ? $"{pluginName} (archives beside it in {folder})" : pluginName,
            Plugin = pluginName, InData = !(outside && beside),
        };
        foreach (var a in outside && beside ? besideIt : ArchiveStore.OfPlugin(store.DataFolder, pluginName)) t.Archives.Add(ArchiveStore.Stamp(a));
        if (outside && !beside)
            t.Notes.Add($"{name} is a file outside Data. The archives read are the ones in Data named for {pluginName}" +
                (besideIt.Count > 0 ? $"; {Plural(besideIt.Count, "archive")} named for it {(besideIt.Count == 1 ? "sits" : "sit")} beside the file ({string.Join(", ", besideIt.Select(System.IO.Path.GetFileName))}): ask for the ones beside it to read {(besideIt.Count == 1 ? "that" : "those")} instead." : "; none sits beside the file."));
        return t;
    }

    static bool IsInside(string folder, string path) =>
        System.IO.Path.GetFullPath(path).StartsWith(System.IO.Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>A pattern with * or ? is held against the whole path. Any other text is looked for anywhere in it. Letter case doesn't count.</summary>
    internal static Func<string, bool> Matcher(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern)) return _ => true;
        string p = pattern.Replace('/', '\\');
        if (p.Contains('*') || p.Contains('?'))
        {
            var rx = new Regex("^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return s => rx.IsMatch(s);
        }
        return s => s.Contains(p, StringComparison.OrdinalIgnoreCase);
    }

    ArchiveAnswer Start(ArchiveMode mode, ArchiveTarget t, string? pattern)
    {
        var answer = new ArchiveAnswer { Mode = mode, Target = t.Shown, Pattern = pattern };
        foreach (var n in t.Notes) answer.Notes.Add(n);
        if (t.Archives.Count <= 6) foreach (var a in t.Archives) answer.Sources.Add(a.SourceLine);
        else answer.Sources.Add($"{N(t.Archives.Count)} archives in {_s.Archives.DataFolder}, {ArchiveStore.SizeText(t.Archives.Sum(a => a.Length))}");
        return answer;
    }

    /// <summary>Opens each archive in turn, adds its line to the answer, and hands it on. An archive's file list
    /// is let go again when the lists in memory pass the store's limit, so a walk over every archive stays small.
    /// With nothing to hand on (the summary) only the archive's name table is read (<see cref="ArchiveStore.PathsOf"/>).</summary>
    void Each(ArchiveAnswer answer, ArchiveTarget t, bool kinds, Action<ArchiveInfo>? use = null)
    {
        var store = _s.Archives;
        foreach (var stamp in t.Archives)
        {
            ArchiveInfo? a = use != null ? store.Open(stamp.Path) : null;
            ArchivePaths? names = a == null ? store.PathsOf(stamp.Path) : null;
            ArchiveStamp at = (ArchiveStamp?)a ?? names!;
            string? error = a != null ? a.Error : names!.Error;
            int files = a?.Files.Count ?? names!.Paths.Count;
            var cut = a != null ? a.Cut : names!.Cut;
            if (error != null) answer.Notes.Add($"{at.Name} couldn't be read: {error}.");
            if (cut != null) answer.Notes.Add(cut.Note(at.Name));
            int loose = 0;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (kinds)
                foreach (var path in a?.Files.Select(f => f.Path) ?? names!.Paths)
                {
                    string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                    counts[ext] = counts.GetValueOrDefault(ext) + 1;
                    if (t.InData && store.IsLoose(path)) loose++;
                }
            answer.Archives.Add(new ArchiveSummary
            {
                Name = at.Name, Path = at.Path, Length = at.Length, Files = files, Error = error, LooseCopies = loose, CutOff = cut?.Files.Count ?? 0,
                Kinds = counts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Select(k => (k.Key, k.Value)).ToList(),
            });
            if (a != null) use!(a);
        }
        answer.Read.Add($"the file lists of {Plural(t.Archives.Count, "archive")}{(store.ListsRead < t.Archives.Count ? $" ({N(t.Archives.Count - store.ListsRead)} from memory)" : "")}");
    }

    ArchiveFileRow Row(ArchiveTarget t, ArchivedFile f) =>
        new() { Archive = f.Archive.Name, Path = f.Path, Size = f.Size, LooseCopy = t.InData && _s.Archives.IsLoose(f.Path), CutOff = f.CutOff };

    string? NoArchives(ArchiveTarget t) =>
        t.Archives.Count > 0 ? null
        : t.Plugin != null ? $"{t.Plugin} has no archives: no file named \"{GameInfo.ArchiveNamePattern.Replace("<plugin name>", System.IO.Path.GetFileNameWithoutExtension(t.Plugin))}\" is in {(t.InData ? _s.Archives.DataFolder : "the folder beside it")}. A plugin without archives uses loose files, its masters' files or the game's."
            + (t.InData && _s.Index.Plugin(t.Plugin) == null ? $" There is no plugin named {t.Plugin} in Data either: check the name." : "")
        : $"There is no archive in {_s.Archives.DataFolder}.";

    /// <summary>One line per archive: how many files, its size, the kinds of file, how many have a loose copy in Data.</summary>
    public ArchiveAnswer Summary(string target, bool beside = false) => _s.RunFiles(() =>
    {
        var t = Resolve(_s, target, beside);
        var answer = Start(ArchiveMode.Summary, t, null);
        Each(answer, t, true);
        answer.EmptyReason = NoArchives(t);
        int loose = answer.Archives.Sum(a => a.LooseCopies);
        if (loose > 0) answer.Notes.Add($"{Plural(loose, "file")} in {(t.Archives.Count == 1 ? "this archive" : "these archives")} also {(loose == 1 ? "exists" : "exist")} as a loose file in Data. The game uses the loose file. List them with a pattern to see which.");
        return answer;
    });

    /// <summary>The files whose path fits a pattern (a glob with * and ?, or a text looked for anywhere in the path). No pattern: every file.</summary>
    public ArchiveAnswer List(string target, string? pattern = null, bool beside = false) => _s.RunFiles(() =>
    {
        var t = Resolve(_s, target, beside);
        var answer = Start(ArchiveMode.List, t, string.IsNullOrEmpty(pattern) ? null : pattern);
        var match = Matcher(pattern);
        Each(answer, t, false, a =>
        {
            foreach (var f in a.Files)
            {
                answer.FilesLookedAt++;
                if (match(f.Path)) answer.Files.Add(Row(t, f));
            }
        });
        answer.EmptyReason = NoArchives(t) ?? (answer.Files.Count == 0 ? $"No file fits \"{pattern}\": {N(answer.FilesLookedAt)} files in {Plural(t.Archives.Count, "archive")} were looked at. A pattern with * or ? must fit the whole path (*.mat, meshes\\*); any other text is looked for anywhere in the path." : null);
        int loose = answer.Files.Count(f => f.LooseCopy);
        if (loose > 0) answer.Notes.Add($"{Plural(loose, "file")} listed also {(loose == 1 ? "exists" : "exist")} as a loose file in Data. The game uses the loose file, not the archived one.");
        if (answer.Files.Any(f => f.Size == null && !f.CutOff)) answer.Notes.Add("Textures (.dds) are listed without a size: an archive's table doesn't hold a texture's size as a file.");
        return answer;
    });

    /// <summary>
    /// Every file of the archives a caller names, as data: the same archives and rows as <see cref="List"/> with no
    /// pattern (a plugin's own archives by the name rule of <see cref="Resolve"/>), grouped by archive. Nothing is
    /// printed and no file's bytes are read.
    /// </summary>
    public ArchiveContents Contents(string target, bool beside = false)
    {
        _s.Archives.Begin();
        var t = Resolve(_s, target, beside);
        var c = new ArchiveContents { Target = t.Shown, Plugin = t.Plugin, InData = t.InData };
        c.Notes.AddRange(t.Notes);
        foreach (var stamp in t.Archives)
        {
            var a = _s.Archives.Open(stamp.Path);
            if (a.Error != null) c.Notes.Add($"{a.Name} couldn't be read: {a.Error}.");
            if (a.Cut != null) c.Notes.Add(a.Cut.Note(a.Name));
            c.Archives.Add(new ArchiveListing { Name = a.Name, Path = a.Path, Length = a.Length, Error = a.Error, Files = a.Files.Select(f => Row(t, f)).ToList() });
        }
        if (NoArchives(t) is { } none) c.Notes.Add(none);
        return c;
    }

    /// <summary>The same as <see cref="List"/> over every archive in Data: which archive has this file?</summary>
    public ArchiveAnswer Find(string text, string target = "all") => List(target, text);

    /// <summary>One file's content. A text file (.mat, .psc, .json, …) is given as text; a binary file is only described. Of a
    /// path that several of the archives hold, the file the game loads is shown, as <see cref="Extract"/> takes it.</summary>
    public ArchiveAnswer Show(string target, string path, bool beside = false) => _s.RunFiles(() =>
    {
        var t = Resolve(_s, target, beside);
        string want = ArchiveStore.Normalize(path);
        if (want.Length == 0) throw new ReportException("no file was named", "give the file's path inside the archive, as a list shows it");
        // The archives that hold it, by their names alone (read side by side); then the one the game loads it from (GAPS S282)
        if (t.Archives.Count > 1) foreach (var read in _s.Archives.ReadAhead(t.Archives.Select(a => a.Path).ToList(), CancellationToken.None)) read.Wait();
        var holders = t.Archives.Where(a => _s.Archives.Names(a.Path).Has(want)).Select(a => a.Path).ToList();
        IReadOnlyList<(string Archive, string Why)> others = Array.Empty<(string Archive, string Why)>();
        string? from = holders.FirstOrDefault();
        if (holders.Count > 1) (from, others) = new ArchiveOrder(_s).Choose(holders, t.InData);
        var hit = from == null ? null : _s.Archives.Open(from).Find(want);
        var unread = t.Archives.Select(a => _s.Archives.Names(a.Path)).Where(n => n.Error != null).Select(n => $"{n.Name} couldn't be read, so it wasn't looked in: {n.Error}").ToList();
        if (hit == null)
        {
            string file = System.IO.Path.GetFileName(want);
            var near = t.Archives.SelectMany(a => _s.Archives.Open(a.Path).Files).Where(f => f.Path.EndsWith("\\" + file, StringComparison.OrdinalIgnoreCase) || f.Path.Equals(file, StringComparison.OrdinalIgnoreCase)).Take(5).Select(f => f.Path).ToList();
            throw new ReportException($"\"{want}\" isn't in {(t.Archives.Count == 0 ? t.Shown + " (it has no archives)" : t.Archives.Count <= 4 ? string.Join(", ", t.Archives.Select(a => a.Name)) : t.Shown)}{(unread.Count > 0 ? $" ({string.Join("; ", unread.Take(3))}{(unread.Count > 3 ? $"; and {unread.Count - 3} more" : "")})" : "")}",
                near.Count > 0 ? $"give the whole path: {string.Join("; ", near)}" : "find it with a list or a find first, and give the path as shown there");
        }
        var answer = Start(ArchiveMode.Show, t, null);
        if (others.Count > 0) answer.Notes.Add($"{hit.Path} is in {Plural(others.Count, "other archive")} too. Shown from {hit.Archive.Name}, not from {ArchiveAnswer.NotFrom(others)}.");
        foreach (var u in unread) answer.Notes.Add(u + ".");
        byte[] bytes;
        if (hit.CutOff) throw new ReportException($"{hit.Path} isn't whole in {hit.Archive.Name}: the archive is cut short and ends before the file does", "copy or download the archive again");
        try { bytes = hit.Bytes(); }
        catch (Exception e) when (ArchiveStore.ReadFault(e)) { throw new ReportException($"{hit.Path} couldn't be read from {hit.Archive.Name}: {e.Message.Split('\n')[0].Trim()}", "check the archive: it may be damaged"); }
        answer.Shown = Row(t, hit);
        answer.ShownBytes = bytes.Length;
        answer.ShownIsText = TextKinds.Contains(hit.Extension) || LooksLikeText(bytes);
        if (answer.ShownIsText) answer.Text = new UTF8Encoding(false).GetString(bytes).TrimStart('﻿');
        answer.Read.Add($"{hit.Path} from {hit.Archive.Name}");
        return answer;
    });

    static bool LooksLikeText(byte[] b)
    {
        int n = Math.Min(b.Length, 4096);
        for (int i = 0; i < n; i++) if (b[i] < 9) return false;
        return n > 0;
    }

    /// <summary>
    /// Where a file of an archive goes inside a target folder, or null when its path would lead outside that folder
    /// (".." steps, a drive, a rooted path). A path inside an archive is data from whoever made the archive.
    /// </summary>
    internal static string? SafeTarget(string targetFolder, string archivedPath)
    {
        string inside = System.IO.Path.GetFullPath(targetFolder).TrimEnd('\\') + "\\";
        if (archivedPath.Length == 0 || archivedPath.Contains(':') || System.IO.Path.IsPathRooted(archivedPath)) return null;
        string full;
        try { full = System.IO.Path.GetFullPath(System.IO.Path.Combine(inside, archivedPath)); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        return full.StartsWith(inside, StringComparison.OrdinalIgnoreCase) && full.Length > inside.Length ? full : null;
    }

    /// <summary>
    /// Copies the files that fit a pattern (a glob, or one whole path) into a folder, keeping their folders inside the
    /// archive. Never into the Data folder or the game's folder. A file the folder already has stays as it is and is
    /// listed; <paramref name="overwrite"/> replaces it. Of a path that several of the archives hold, the file the game
    /// loads is taken (<see cref="ArchiveOrder"/>), and the answer says so. A file is written under another name and moved into
    /// place, so a failed extraction leaves no part of a file behind (GAPS S279).
    /// </summary>
    public ArchiveAnswer Extract(string target, string pattern, string toFolder, bool beside = false, bool overwrite = false) => _s.RunFiles(() =>
    {
        if (string.IsNullOrWhiteSpace(toFolder)) throw new ReportException("no target folder was named", "say where to put the files: a folder outside the game's folders");
        if (string.IsNullOrWhiteSpace(pattern)) throw new ReportException("no file or pattern was named", "give one file's path, or a pattern such as *.mat or scripts\\*");
        string dest = System.IO.Path.GetFullPath(toFolder.Trim().Trim('"'));
        string? forbidden = _s.ReadOnlyFolderOf(dest);
        if (forbidden != null)
            throw new ReportException($"{dest} is inside {forbidden}, and nothing is ever written to the game's folders", "name a folder outside them");
        var t = Resolve(_s, target, beside);
        var answer = Start(ArchiveMode.Extract, t, pattern);
        answer.To = dest;
        string p = ArchiveStore.Normalize(pattern);
        Func<string, bool> match = p.Contains('*') || p.Contains('?') ? Matcher(p) : s => s.Equals(p, StringComparison.OrdinalIgnoreCase);
        // First which archive each path is taken from, then the files themselves
        var from = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var several = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Each(answer, t, false, a =>
        {
            foreach (var f in a.Files)
            {
                answer.FilesLookedAt++;
                if (!match(f.Path)) continue;
                if (!from.TryGetValue(f.Path, out var have)) { from[f.Path] = a.Path; continue; }
                if (!several.TryGetValue(f.Path, out var s))
                {
                    if (have == a.Path) continue; // the archive lists the path twice: the reader takes the first
                    several[f.Path] = s = new List<string> { have };
                }
                if (s[^1] != a.Path) s.Add(a.Path);
            }
        });
        // Which of several archives wins is asked once all that hold the path are known, with a reason for each of the others (GAPS S282)
        var order = new ArchiveOrder(_s);
        foreach (var (path, s) in several.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
        {
            var (at, others) = order.Choose(s, t.InData);
            from[path] = at;
            answer.InSeveral.Add((path, System.IO.Path.GetFileName(at), others));
        }

        var sources = new HashSet<string>(from.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var stamp in t.Archives.Where(a => sources.Contains(a.Path)))
        {
            var a = _s.Archives.Open(stamp.Path);
            foreach (var f in a.Files)
            {
                // (each path once: it is taken out when its file is done)
                if (!from.TryGetValue(f.Path, out var source) || source != a.Path) continue;
                from.Remove(f.Path);
                string? outPath = SafeTarget(dest, f.Path);
                if (outPath == null) { answer.Refused.Add(Row(t, f)); continue; }
                bool there = File.Exists(outPath) || Directory.Exists(outPath);
                if (there && !overwrite) { answer.AlreadyThere.Add(Row(t, f)); continue; }
                if (f.CutOff) { answer.NotWhole.Add((Row(t, f), $"{a.Name} is cut short and ends before this file does")); continue; }
                byte[] bytes;
                try { bytes = f.Bytes(); }
                catch (Exception e) when (ArchiveStore.ReadFault(e)) { answer.NotWhole.Add((Row(t, f), $"it couldn't be read from {a.Name} ({e.Message.Split('\n')[0].Trim().TrimEnd('.')})")); continue; }
                if (bytes.Length == 0 && f.Size is { } listed && listed > 0) { answer.NotWhole.Add((Row(t, f), $"{a.Name} gives none of its {N(listed)} bytes")); continue; }
                Write(outPath, bytes, overwrite, () => $"{f.Path} of {a.Name}", answer.Files.Count);
                var row = new ArchiveFileRow { Archive = a.Name, Path = f.Path, Size = bytes.Length, LooseCopy = t.InData && _s.Archives.IsLoose(f.Path) };
                answer.Files.Add(row);
                if (there) answer.Replaced.Add(row);
                answer.ExtractedBytes += bytes.Length;
            }
        }
        if (answer.Refused.Count > 0)
            answer.Notes.Add($"{Plural(answer.Refused.Count, "file")} {(answer.Refused.Count == 1 ? "was" : "were")} not extracted: {(answer.Refused.Count == 1 ? "its path" : "their paths")} inside the archive (\"..\", a drive, a rooted path) would write outside {dest}. An archive built that way is not to be trusted.");
        if (answer.AlreadyThere.Count > 0)
            answer.Notes.Add($"{Plural(answer.AlreadyThere.Count, "file")} {(answer.AlreadyThere.Count == 1 ? "was" : "were")} already in {dest} and {(answer.AlreadyThere.Count == 1 ? "was" : "were")} left as {(answer.AlreadyThere.Count == 1 ? "it is" : "they are")}: extract into another folder, or ask again with overwrite (command line: --overwrite) to replace {(answer.AlreadyThere.Count == 1 ? "it" : "them")}.");
        if (answer.InSeveral.Count > 0)
            answer.Notes.Add($"{Plural(answer.InSeveral.Count, "file")} {(answer.InSeveral.Count == 1 ? "is" : "are")} in more than one of these archives: one copy of each is used, and the row says from which archive and why.");
        if (answer.Files.Count + answer.Refused.Count + answer.AlreadyThere.Count + answer.NotWhole.Count == 0)
            answer.EmptyReason = NoArchives(t) ?? $"No file fits \"{pattern}\": {N(answer.FilesLookedAt)} files in {Plural(t.Archives.Count, "archive")} were looked at. Without * or ? the pattern must be one file's whole path.";
        int loose = answer.Files.Count(f => f.LooseCopy);
        if (loose > 0) answer.Notes.Add($"{Plural(loose, "file")} extracted also {(loose == 1 ? "exists" : "exist")} as a loose file in Data. The game uses the loose file; what was extracted is the archived one.");
        return answer;
    });

    /// <summary>Writes one extracted file: under a name of its own beside its place, then moved there whole. A failure (a full
    /// disk, a file another program holds) stops the extraction with the file, the archive and how many files were written
    /// before it, and leaves nothing of this one.</summary>
    static void Write(string path, byte[] bytes, bool overwrite, Func<string> what, int before)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".part";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw new ReportException($"{what()} couldn't be written to {path}: {e.Message.Split('\n')[0].Trim().TrimEnd('.')}. {Plural(before, "file")} {(before == 1 ? "was" : "were")} written before it and {(before == 1 ? "is" : "are")} whole; nothing of this one is left",
                "make room or close the program that holds the file, then ask again: files already there are left as they are");
        }
    }
}
