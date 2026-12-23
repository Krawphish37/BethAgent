// The same text stored in two encodings (S263): an override's FULL in UTF-8 over its master's in code page 1252. Both read
// the same letters (TextEncodings), so no value differs, but the bytes do, and which of the two the game shows right isn't
// known. The comparison names such a field with the ones that hold the same value written another way.
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Compare;

public static class TextForms
{
    /// <summary>The subrecords that hold one text in two encodings, each once: "FULL (UTF-8 vs code page 1252)".</summary>
    public static List<string> Between(RecordEngine engineA, RecordRef a, RecordEngine engineB, RecordRef b)
    {
        var found = new List<string>();
        RawRecord ra, rb;
        try { ra = engineA.Raw(a); rb = engineB.Raw(b); }
        catch (Exception e) when (e is IOException or RecordException) { return found; }
        // The n-th subrecord of a signature against the n-th of the other record
        var at = new Dictionary<string, List<RawSubrecord>>(StringComparer.Ordinal);
        foreach (var s in rb.Subrecords) (at.TryGetValue(s.Signature, out var l) ? l : at[s.Signature] = new()).Add(s);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var s in ra.Subrecords)
        {
            int n = seen[s.Signature] = seen.GetValueOrDefault(s.Signature) + 1;
            if (!at.TryGetValue(s.Signature, out var others) || others.Count < n) continue;
            ReadOnlySpan<byte> x = Text(ra.Content(s)), y = Text(rb.Content(others[n - 1]));
            if (x.IndexOfAnyInRange((byte)0x80, (byte)0xFF) < 0 || x.SequenceEqual(y)) continue;
            bool ux = StoredText.IsUtf8(x), uy = StoredText.IsUtf8(y);
            if (ux == uy || TextEncodings.NonTranslated.GetString(x) != TextEncodings.NonTranslated.GetString(y)) continue;
            string said = $"{s.Signature} ({(ux ? "UTF-8 vs code page 1252" : "code page 1252 vs UTF-8")})";
            if (!found.Contains(said)) found.Add(said);
        }
        return found;
    }

    static ReadOnlySpan<byte> Text(ReadOnlySpan<byte> b) => b.Length > 0 && b[^1] == 0 ? b[..^1] : b;
}
