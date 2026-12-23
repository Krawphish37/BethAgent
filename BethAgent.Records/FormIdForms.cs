// How a FormID is stored in a plugin's bytes (GAPS S39, fix F27). Starfield numbers a plugin's own records in one of
// three forms, and the game reads all three as the same record:
//  - the full index: the plugin's place after its Full masters (03000866), as the Creation Kit writes a small .esm;
//  - the Small (light) plugin form: FE + the plugin's place after its Small masters + 3 hex digits (FE001866);
//  - the Medium plugin form: FD + its place after its Medium masters + 4 hex digits (FD010866).
// xEdit writes the form the plugin's header gives (FE for Small, FD for Medium). A file edited by both kinds
// of tool can hold both forms, even in one record (12 darkstarpatch_* files; Mutagen's C158/C163).
// check's "FormID forms" rules count the forms; the raw view says which one a record header uses and what it means.
// The header's FormID is read from the file (4 bytes at 12); where a record's links to its own records sit, and in which
// form, the byte link walk says (GAPS S243). The rule itself is Mutagen's since
// fixes.20 (C58 W8): which numbering a stored value is in (its FormID), whether it is the plugin's own record and at its
// own place or past the list (SeparatedMasterPackage.Classify), the own index of each numbering (OwnIndex), through the
// plugin's FormIdResolver. Only the wording is BethAgent's.
using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using FormID = Mutagen.Bethesda.Plugins.FormID;
using Mutagen.Bethesda.Plugins.Records;
using BethAgent.Index;
using MasterStyle = BethAgent.Index.MasterStyle;

namespace BethAgent.Records;

/// <summary>The three ways a FormID can be stored.</summary>
public enum StoredForm : byte { FullIndex = 0, Small = 1, Medium = 2 }

/// <summary>One stored FormID of a link to the plugin's own record: the subrecord it sits in, where, its bytes and its
/// form (offset -1: somewhere in it, the walk of a bulky subrecord doesn't say where) (Mutagen's <see cref="StoredFormIdForm"/>; one past the list is told by its top byte, as for the headers).</summary>
public readonly record struct OwnLinkPlace(string Subrecord, int Offset, uint Raw, StoredForm Form);

public static class FormIdForms
{
    public const int Forms = 3;

    /// <summary>The form of a stored FormID: the numbering Mutagen's FormID reads it in (FE Small, FD Medium, else Full).
    /// Where a file numbers every master by the top byte (every game but Starfield) there is one form only: FE and FD
    /// are prefixes of the running game there, never of a file.</summary>
    public static StoredForm FormOf(uint raw) => !PluginHeader.SeparatedMasters ? StoredForm.FullIndex
        : new FormID(raw).FullMasterIndex switch { FormID.SmallMasterMarker => StoredForm.Small, FormID.MediumMasterMarker => StoredForm.Medium, _ => StoredForm.FullIndex };

    /// <summary>True when a stored FormID names the plugin's own record, as Mutagen classifies it
    /// (<c>SeparatedMasterPackage.Classify</c>: its index is at or past the plugin's masters of that numbering).
    /// <paramref name="atOwnNumber"/>: at the plugin's own place, not past the list (Mutagen's own place exists in the
    /// full form and in the form of the plugin's own size only).</summary>
    public static bool IsOwn(uint raw, FormIdResolver ids, out uint localId, out bool atOwnNumber)
    {
        var form = ids.Package.Classify(raw, out bool own);
        ids.TryResolve(raw, out int _, out localId);
        atOwnNumber = own && form != StoredFormIdForm.PastTheList;
        return own;
    }

    /// <summary>Whether a stored FormID's first byte is a place in the plugin's master list or its own, not one past it
    /// (Mutagen's IsPastTheList, which keeps a number such as 1.0 from reading as a FormID).</summary>
    public static Func<uint, bool> InList(FormIdResolver ids) => raw => ids.Package.Classify(raw, out _) != StoredFormIdForm.PastTheList;

    /// <summary>The form the plugin's header gives its own records: FE for Small, FD for Medium, the full index for Full.</summary>
    public static StoredForm Implied(MasterStyle self) => !PluginHeader.SeparatedMasters ? StoredForm.FullIndex
        : self switch { MasterStyle.Small => StoredForm.Small, MasterStyle.Medium => StoredForm.Medium, _ => StoredForm.FullIndex };

    /// <summary>The full index is read the same in a plugin of any size; FE only in a Small one, FD only in a Medium one.</summary>
    public static bool Allowed(StoredForm form, MasterStyle self) => form == StoredForm.FullIndex || form == Implied(self);

    /// <summary>The plugin's own records in a form, as a pattern: 03xxxxxx, FE001xxx, FD01xxxx (Mutagen's own index of the
    /// numbering, <c>OwnIndex</c>).</summary>
    public static string Pattern(StoredForm form, FormIdResolver ids) => form switch
    {
        StoredForm.Small => $"FE{ids.SmallMasters:X3}xxx",
        StoredForm.Medium => $"FD{ids.MediumMasters:X2}xxxx",
        _ => $"{ids.FullMasters:X2}xxxxxx",
    };

    /// <summary>"the full index", "the Small (light) form", "the Medium form".</summary>
    public static string Name(StoredForm form) => form switch { StoredForm.Small => "the Small (light) form", StoredForm.Medium => "the Medium form", _ => "the full index" };

    /// <summary>
    /// What a stored FormID means, for the raw view: "FE001863: the Small (light) form, own record 0x863",
    /// "0003C2B1: the full index 00, record 0x3C2B1 of its master Starfield.esm". A form the plugin's header doesn't give
    /// is said, and so is an own record named by a number past the plugin's own.
    /// </summary>
    /// <param name="ids">The plugin's resolver, with its names (<see cref="FormIdResolver.For"/>).</param>
    public static string Describe(uint raw, FormIdResolver ids, MasterStyle self)
    {
        if (raw == 0) return "00000000: null";
        uint top = raw >> 24;
        var form = FormOf(raw);
        string how = form switch
        {
            StoredForm.Small => $"the Small (light) form, Small number {(raw >> 12) & 0xFFF:X3}",
            StoredForm.Medium => $"the Medium form, Medium number {(raw >> 16) & 0xFF:X2}",
            _ => $"the full index {top:X2}",
        };
        if (!ids.TryResolve(raw, out string owner, out uint local))
            return $"{raw:X8}: {how}; whose record it is can't be told (a master before it is missing)";
        if (!IsOwn(raw, ids, out _, out bool atOwn))
            return $"{raw:X8}: {how}, record 0x{local:X} of its master {owner}";
        string text = $"{raw:X8}: {how}, own record 0x{local:X}";
        // One way to write an ID in these games' files: the top byte is the plugin's place after its masters
        if (!PluginHeader.SeparatedMasters && atOwn) return text + ": the top byte is the plugin's own place in its master list, whatever its size (the FE prefix of a light plugin exists in the running game only)";
        // Past the master list, as Mutagen classifies it (Classify, C203): a number past the plugin's own, or the plugin's own
        // number in a numbering the plugin has no place in (only the full index and the form of its own size are its places)
        if (!atOwn) text += $" (past the master list, as Mutagen classifies it: {(Allowed(form, self) ? $"the number is past the plugin's own, {Pattern(form, ids)}" : $"a {self} plugin has no place in this numbering")}; it reads as the plugin's own record)";
        if (!Allowed(form, self))
            text += $"; the plugin's header ({self}) doesn't give this form: it gives {Pattern(Implied(self), ids)}";
        else if (form != Implied(self))
            text += $", as the Creation Kit writes a {self} plugin; its header gives {Pattern(Implied(self), ids)}, and the game reads both alike";
        return text;
    }

    /// <summary>The FormIDs stored in the headers of the records at these file positions (each record's 4 bytes at 12),
    /// read through one mapping of the file.</summary>
    public static unsafe uint[] HeaderFormIds(string path, IReadOnlyList<long> offsets)
    {
        var ids = new uint[offsets.Count];
        if (offsets.Count == 0) return ids;
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long length = fs.Length;
        if (length == 0) return ids;
        using var mmf = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, true);
        using var view = mmf.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        byte* p = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
        try
        {
            p += view.PointerOffset;
            for (int i = 0; i < ids.Length; i++)
            {
                long at = offsets[i] + 12;
                if (at >= 0 && at + 4 <= length) ids[i] = BinaryPrimitives.ReadUInt32LittleEndian(new ReadOnlySpan<byte>(p + at, 4));
            }
        }
        finally { view.SafeMemoryMappedViewHandle.ReleasePointer(); }
        return ids;
    }

    /// <summary>
    /// Where a record's links to the plugin's own records are stored, and in which form: BethAgent's byte link walk
    /// (<see cref="LinkByteWalker"/>, held against Mutagen's value positions by bethrecord-tests link-positions) gives each
    /// link's place and its four bytes. The header's FormID isn't one of them. The places come in the record's order.
    /// Of the <paramref name="wanted"/> links Mutagen's own read of the record holds, those the walk places nowhere are
    /// <paramref name="notFound"/>.
    /// </summary>
    // 0 and FFFFFFFF are no link (Mutagen reads a dialogue response's Emotion FFFFFFFF as None): neither is counted
    public static List<OwnLinkPlace> OwnLinks(LinkByteWalker walker, string type, RawRecord raw, bool localized, FormIdResolver ids, long wanted, out long notFound, Func<uint, string?>? sigOf = null)
    {
        var places = new List<OwnLinkPlace>();
        // (a navmesh's links and the other bulky subrecords' come with no offset, -1, each of them once: the four bytes tell
        // the form all the same. Until S261 they were passed over, and check said their places weren't found)
        int unplaced = 0;
        foreach (var f in walker.Walk(LinkByteWalker.FieldsOf(walker.Schema, type), raw, localized, sigOf, InList(ids)).Where(f => f.Raw is not (0 or 0xFFFFFFFF)).DistinctBy(f => (f.Subrecord, f.Offset >= 0 ? f.Offset : --unplaced)).OrderBy(f => f.Subrecord).ThenBy(f => f.Offset))
            if (IsOwn(f.Raw, ids, out _, out _)) places.Add(new OwnLinkPlace(raw.Subrecords[f.Subrecord].Signature, f.Offset, f.Raw, FormOf(f.Raw)));
        notFound = Math.Max(0, wanted - places.Count);
        return places;
    }
}
