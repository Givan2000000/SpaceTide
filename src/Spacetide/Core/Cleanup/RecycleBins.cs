using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Spacetide.Core.Drives;

namespace Spacetide.Core.Cleanup
{
    /// <summary>
    /// The Recycle Bins of all drives.  Windows counts and empties them in one call, which a disk that does not answer holds up for
    /// minutes.  After a while each drive is asked by itself, and one that stays silent is left out and named.
    /// </summary>
    internal static class RecycleBins
    {
        sealed class Bin { internal bool Read; internal long Bytes, Items; }

        /// <summary>How long all drives together are waited for, and then each of them: a disk that slept needs seconds to start.</summary>
        const int Together = 4000, Alone = 12000;

        /// <param name="silent">the drives that did not answer ("K:, L:"), or null</param>
        /// <returns>False where Windows could not say.</returns>
        internal static bool Count(CancellationToken stop, out long bytes, out long items, out string silent)
        {
            bytes = items = 0;
            silent = null;
            bool together = true;
#if TESTS
            together = Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES") == null;
#endif
            if (together && Ask(null).InTime(Together, stop) is { } all)
            {
                (bytes, items) = (all.Bytes, all.Items);
                return all.Read;
            }
            bool read = false;
            var none = new List<string>();
            var clock = Stopwatch.StartNew();
            foreach (var (root, question) in Roots(null).Select(root => (root, Ask(root))).ToList())
            {
                var bin = question.InTime(Math.Max((int)(Alone - clock.ElapsedMilliseconds), 1), stop);
                if (bin == null) none.Add(root.TrimEnd('\\'));
                else if (bin.Read) (read, bytes, items) = (true, bytes + bin.Bytes, items + bin.Items);
            }
            if (none.Count > 0) silent = string.Join(", ", none);
            return read;
        }

        /// <param name="silent">the drives left out, as <see cref="Count"/> named them</param>
        internal static bool Empty(IntPtr owner, string silent)
        {
            if (silent == null) return ShellOps.EmptyRecycleBin(owner);
            bool emptied = false;
            foreach (string root in Roots(silent)) emptied |= ShellOps.EmptyRecycleBin(owner, root);
            return emptied;
        }

        static List<string> Roots(string without) => VolumeInfo.LocalLetters().Select(letter => letter + @":\")
            .Where(root => without == null || without.IndexOf(root.TrimEnd('\\'), StringComparison.Ordinal) < 0).ToList();

        static DriveQuestion<Bin> Ask(string root) => DriveQuestion<Bin>.Ask(root ?? "", _ =>
        {
            bool read = ShellOps.QueryRecycleBin(root, out long bytes, out long items);
            return new Bin { Read = read, Bytes = bytes, Items = items };
        });
    }
}
