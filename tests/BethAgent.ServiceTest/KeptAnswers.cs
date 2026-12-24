using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BethAgent.Service;

namespace BethAgent.ServiceTest;

/// <summary>
/// `keptanswers` (GAPS S296): what the service keeps of finished answers. A service must run on the test home. A long text goes
/// through the pipe in pieces and comes out the same; many long answers don't take more than the limit together: those whose caller
/// has them go first, a short one and one that is being paged through stay, a dropped one says so; the service's own memory comes down.
/// </summary>
public static partial class T
{
    static async Task KeptAnswers()
    {
        // What JSON must escape, and signs of two halves that end up on both sides of a piece's border
        var odd = new StringBuilder(); var rnd = new Random(5);
        while (odd.Length < 700_000) odd.Append(rnd.Next(8) switch { 0 => "\"\\\n\t", 1 => "é漢", 2 => "\U0001F409", 3 => "<ID=0007>", 4 => "\u0001", _ => new string('x', rnd.Next(1, 30)) });
        foreach (int shift in new[] { 0, 1 })
        {
            var e = new WorkerEvent { Evt = "done", Out = new string('a', shift) + odd, Err = "short \"note\"", Code = 3 };
            using var m = new MemoryStream(); Wire.Send(m, e);
            string line = Encoding.UTF8.GetString(m.ToArray());
            var back = Wire.Deserialize<WorkerEvent>(line);
            Check($"kept: a long text sent in pieces comes out the same (shift {shift})", back?.Out == e.Out && back.Err == e.Err && back.Code == 3 && line.EndsWith('\n') && line.Count(c => c == '\n') == 1
                && JsonDocument.Parse(line).RootElement.GetProperty("out").GetString() == e.Out, $"{line.Length:N0} characters of JSON");
        }

        static Request Big(int width = 44) => Cmd("__test", "rows", "100000", width.ToString());
        long Own(string s) => Regex.Match(s, @"the service itself (\d+) MB") is { Success: true } x ? long.Parse(x.Groups[1].Value) : -1;
        long Kept(string s) => Regex.Match(s, @"keeps for up to an hour: (\d+) MB") is { Success: true } x ? long.Parse(x.Groups[1].Value) : -1;
        var small = await Call(Cmd("__test", "echo", "short"));
        var paged = await Call(new Request { Op = "run", Args = ["__test", "rows", "100000", "44"], Agent = "test", WaitMs = -1, Structured = true, PageChars = 5000 });
        var first = await Call(Big());
        long most = 0; string? newest = null;
        for (int i = 0; i < 80; i++) { var r = await Call(Big()); newest = r.Job; if (r.Out.Length < 4_000_000 || r.Code != 0) { Check("kept: a long answer is whole", false, $"{r.Out.Length:N0} characters, exit {r.Code}"); return; } most = Math.Max(most, Own(await Status())); }
        string status = await Status();
        Check("kept: 82 answers of about 10 MB keep to the limit together", Kept(status) is > 100 and <= 256, $"kept {Kept(status)} MB; the service itself {Own(status)} MB, most {most} MB");
        var gone = await Call(new Request { Op = "job", Job = first.Job, WaitMs = 0 });
        Check("kept: the oldest one its caller had is gone, and it says how long answers are kept", gone.Error?.Contains("up to an hour") == true, gone.Error ?? $"{gone.Out.Length:N0} characters");
        var there = await Call(new Request { Op = "job", Job = newest, WaitMs = 0 });
        Check("kept: the newest is still there", there.Out.Length > 4_000_000, there.Error ?? "");
        Check("kept: a short answer stays", (await Call(new Request { Op = "job", Job = small.Job, WaitMs = 0 })).Out.Trim() == "short");
        var next = await Call(new Request { Op = "more", Cursor = paged.More?.Cursor, PageChars = 5000 });
        Check("kept: one that is being paged through stays: its next page", next.Answer?.Contains("| Row | Text |") == true && next.More?.From == paged.More!.Shown + 1, next.Error ?? $"rows from {next.More?.From}");
        long ms = await UntilStatus(s => Own(s) is >= 0 and < 700, 150_000);
        Check("kept: the service gives its own memory back", ms >= 0, $"{Own(await Status())} MB after {Math.Max(0, ms) / 1000} s, while it keeps {Kept(await Status())} MB of answers");
    }
}
