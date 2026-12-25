// The raw view of a record of a plugin whose master isn't installed (GAPS S275). In Starfield the size of each master
// decides what a stored FormID means, so BethAgent reads nothing of such a plugin that needs one; its bytes need none. The
// record is found by its FormID as the file stores it, or by its EditorID, and the answer says what can't be told.
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethAgent.Index;
using BethAgent.Records;

namespace BethAgent.Engine
{
    public static class RawWithoutMasters
    {
        /// <summary>Answers when the plugin named is one whose records can't be told apart for a missing master, and gives
        /// true; false for any other plugin, which the record view answers as always.</summary>
        public static bool Run(EngineIndex eng, string record, string? plugin, IReadOnlyCollection<string> fields, int offset, int maxChars, string question, EngineAnswer answer)
        {
            string text = record.Trim().Trim('"', '\'');
            string idText = text;
            // (FormID:plugin with no plugin named: that plugin)
            if (text.LastIndexOf(':') is > 0 and var colon) { idText = text[..colon].Trim(); if (string.IsNullOrWhiteSpace(plugin)) plugin = text[(colon + 1)..].Trim(); }
            if (string.IsNullOrWhiteSpace(plugin)) return false;
            (HeaderIndex Ix, IndexedPlugin Plugin, bool ByPath) named;
            if (eng.Index.Plugin(plugin) is { } inData) named = (eng.Index, inData, false);
            else if (plugin.Contains('\\') || plugin.Contains('/'))
            {
                string full = Home.UserPath(plugin.Trim().Trim('"'));
                if (!File.Exists(full) || eng.ByPath(full) is not { } side) return false;
                named = (side.Ix, side.Plugin, true);
            }
            else return false;
            var p = named.Plugin;
            if (p.Problems.ReadError != null || p.Problems.MissingMasters.Count == 0 || ProblemNotes.Blocking(p) == null || p.Segment is not { } seg) return false;

            string masters = string.Join(", ", p.Problems.MissingMasters);
            string them = p.Problems.MissingMasters.Count == 1 ? "it" : "them";
            bool byId = idText.Length is > 0 and <= 8 && uint.TryParse(idText, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
            long? place = RecordPick.PlaceOf(idText);
            uint id = byId ? uint.Parse(idText, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0;
            var hits = new List<(long Offset, string Sig, uint Stored, string? Edid)>();
            // (no other verb lists the records of such a plugin, so the first ones are named when none fits)
            var first = new List<(long Offset, string Sig, uint Stored, string? Edid)>();
            using var file = File.OpenHandle(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> four = stackalloc byte[4];
            for (int e = 0; e < seg.Count; e++)
            {
                var entry = seg.Entries[e];
                if (RandomAccess.Read(file, four, entry.Offset + 12) != 4) continue;
                uint stored = BinaryPrimitives.ReadUInt32LittleEndian(four);
                string? edid = entry.HasEditorId ? seg.EditorId(e) : null;
                // (8 digits: the FormID as stored; fewer: the record's own part of it, by the form it has)
                bool same = place is { } at ? entry.Offset == at : byId && (idText.Length > 6 ? stored == id : id == ((stored >> 24) switch { 0xFE => stored & 0xFFF, 0xFD => stored & 0xFFFF, _ => stored & 0xFFFFFF }))
                    || edid != null && edid.Equals(idText, StringComparison.OrdinalIgnoreCase);
                if (same) hits.Add((entry.Offset, seg.SignatureOf(entry), stored, edid));
                else if (first.Count < 10) first.Add((entry.Offset, seg.SignatureOf(entry), stored, edid));
            }
            string shown = named.ByPath ? p.Path : p.Name;
            static string Name((long Offset, string Sig, uint Stored, string? Edid) h) => $"{h.Edid ?? "[no EditorID]"} {h.Sig}, FormID stored as {h.Stored:X8}";
            if (hits.Count == 0)
            {
                answer.Fail($"{shown} holds no record with the FormID or EditorID {idText}. It lists {(p.Problems.MissingMasters.Count == 1 ? "a master that isn't" : "masters that aren't")} in Data ({masters}), so a record of it is found here only by its FormID as the file stores it, or by its EditorID",
                    $"{(first.Count == 0 ? "it holds no records at all" : $"its {(seg.Count > first.Count ? $"first {first.Count} of {seg.Count:N0} records are" : seg.Count == 1 ? "one record is" : $"{seg.Count} records are")}: {string.Join("; ", first.Select(Name))}")}. Or put {masters} in the Data folder, then ask again");
                return true;
            }
            answer.Problem($"{shown} lists {(p.Problems.MissingMasters.Count == 1 ? "a master that isn't" : "masters that aren't")} in Data: {masters}. A master's size decides what a FormID in the file means, so whose record this is, and what its links point at, can't be told without {them}. The bytes are as the file has them.");
            var lines = new List<string>();
            int head;
            if (hits.Count > 1)
            {
                lines.Add($"{hits.Count} records of {p.Name} fit {idText}. None was picked: name one by its FormID as stored (8 digits), or by its place (0x{hits[0].Offset:X}).");
                foreach (var h in hits.Take(40)) lines.Add($"  {Name(h)}, at 0x{h.Offset:X}");
                if (hits.Count > 40) lines.Add($"  … {hits.Count - 40} more");
                head = 1;
            }
            else
            {
                var h = hits[0];
                var raw = RawRecord.Read(file, h.Offset);
                var sb = new StringBuilder();
                sb.Append($"{Name(h)}, in {p.Name}\n");
                sb.Append($"{raw.Signature} at 0x{h.Offset:X}: a {RawRecord.HeaderLength}-byte header and {raw.StoredSize:N0} bytes{(raw.Compressed ? $", compressed ({raw.Data.Length:N0} bytes inflated; the subrecords below are shown inflated)" : "")}\n");
                sb.Append($"Read from {(named.ByPath ? $"{p.Path}, the file you named, outside Data" : p.Name)}.\n");
                sb.Append($"header  {RawRecord.Hex(raw.Header)}\n");
                sb.Append($"        flags {raw.Flags:X8}, FormID {raw.FormId:X8}, version control {raw.VersionControl:X8}, form version {raw.FormVersion}, second version number {raw.Version2}\n");
                raw.AppendSubrecords(sb, 64, fields.Count > 0 ? fields : null);
                lines.AddRange(sb.ToString().TrimEnd('\n').Split('\n'));
                head = 3;
                answer.Read($"the bytes of 1 {h.Sig} of {p.Name}");
            }
            if (offset > 0 && offset >= lines.Count - head) { answer.Fail($"the cursor points past the end ({lines.Count - head:N0} lines)", "leave the cursor out to start over", 2); return true; }
            answer.Lines(lines, head, offset, maxChars, next => Cursors.Make(next, question));
            answer.Source(EngineIndex.Source(p, named.ByPath ? p.Path : null));
            return true;
        }
    }
}
