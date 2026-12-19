using System;

namespace BethAgent.Service
{
    /// <summary>
    /// The few words and numbers the coordinator and a worker must agree on, kept where both can read them: the
    /// coordinator (the engine) has none of the code that reads plugins.
    /// </summary>
    public static class HostWords
    {
        /// <summary>Exit code of a heavy command refused because memory was short.</summary>
        public const int NoMemoryCode = 8;

        /// <summary>The one line a heavy command fails with when memory is short. needMB is the estimate plus the spare.</summary>
        public static string NoMemoryLine(long needMB, long availableMB) =>
            $"Error: needs about {MemoryInfo.GB(needMB)} GB, {MemoryInfo.GB(Math.Max(0, availableMB))} GB is free. Fix: try again later, or close other programs.";

        /// <summary>The third answer at a permission point (J33): allow_heavy="save_index" (save-index on a command line).
        /// The record layer says it the same way (HeavyAnswers.IsSave).</summary>
        public static bool IsSave(string? value) =>
            value != null && (value.Trim().Equals("save_index", StringComparison.OrdinalIgnoreCase) || value.Trim().Equals("save-index", StringComparison.OrdinalIgnoreCase));

        /// <summary>--allow-heavy=save-index (or save_index): the third answer on a command line (J33).</summary>
        public static bool IsSaveFlag(string? arg) =>
            arg != null && arg.StartsWith("--allow-heavy=", StringComparison.OrdinalIgnoreCase) && IsSave(arg["--allow-heavy=".Length..]);
    }
}
