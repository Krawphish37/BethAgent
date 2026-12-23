// A record that sits somewhere else (GAPS S279). A dialogue line is in a topic, a placed object in a cell, an outdoor cell
// in a worldspace, a topic (Fallout 4, Starfield) in a quest: the file says so by the group the record is in, not by a
// field of the record. An override that holds its master's data in another topic (0A9634:Skyrim.esm in HearthFires.esm)
// changes something: the line is said under the other topic. No comparison said it, and such an override with nothing else
// changed was called identical to its master, which a user cleans away. Where each record sits comes from the header index
// (Segment's parents, RecordInfo.Parent); no plugin file is read for it.
using System.Text.Json.Nodes;
using BethAgent.Index;

namespace BethAgent.Compare;

public sealed partial class CompareSession
{
    /// <summary>What a record of this type sits in.</summary>
    static string HolderOf(string signature) => signature switch
    {
        "INFO" => "topic",
        "CELL" or "ROAD" => "worldspace",
        "DIAL" or "SCEN" or "DLBR" => "quest",
        _ => "cell",
    };

    /// <summary>
    /// Whether two versions of one record sit in different records of the file (topic, cell, worldspace, quest). False for
    /// two records that aren't the same one, and where a missing master leaves it untold.
    /// </summary>
    /// <param name="canonA">What a FormKey of the first file is compared by (<see cref="DiffOptions.CanonA"/>).</param>
    public static bool Moved(RecordInfo a, RecordInfo b, Func<string, string>? canonA = null, Func<string, string>? canonB = null)
    {
        if (a.Parent == null && b.Parent == null || a.Unresolved || b.Unresolved) return false;
        if (!Same(a.FormKey, b.FormKey)) return false;
        if (Untold(a.Parent) || Untold(b.Parent)) return false;
        return a.Parent == null || b.Parent == null || !Same(a.Parent, b.Parent);

        bool Same(string x, string y) => string.Equals(canonA?.Invoke(x) ?? x, canonB?.Invoke(y) ?? y, StringComparison.OrdinalIgnoreCase);
        static bool Untold(string? parent) => parent != null && parent.Contains("(unresolved", StringComparison.Ordinal);
    }

    /// <summary>Adds the move to a comparison of two versions of one record: a difference that counts, so a record whose
    /// only change is the move is never an ITM. Nothing is added when both sit in the same place.</summary>
    public static void AddMove(RecordDiff diff, RecordInfo a, RecordInfo b, DiffOptions options)
    {
        if (diff.DifferentTypes || !Moved(a, b, options.CanonA, options.CanonB)) return;
        string holder = HolderOf(b.Signature);
        string Shown(string? parent) => parent == null ? $"in no {holder}" : options.Label(parent);
        diff.All.Add(new FieldDiff
        {
            Top = RecordDiff.GroupParent, Path = RecordDiff.GroupParent, Shown = RecordDiff.GroupParent, Readable = $"moved to another {holder}", Change = Change.Changed,
            A = Shown(a.Parent), B = Shown(b.Parent),
            AJson = a.Parent == null ? null : JsonValue.Create(a.Parent), BJson = b.Parent == null ? null : JsonValue.Create(b.Parent),
            CanonA = a.Parent == null ? "" : options.CanonA?.Invoke(a.Parent) ?? a.Parent, CanonB = b.Parent == null ? "" : options.CanonB?.Invoke(b.Parent) ?? b.Parent,
        });
    }
}
