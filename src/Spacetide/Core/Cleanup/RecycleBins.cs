using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Spacetide.Core.Drives;

namespace Spacetide.Core.Cleanup
{
    /// <summary>
    /// Windows counts the Recycle Bins together. A disk that does not answer is left out
    /// and named. A review pins the choice of drives and items for the confirmation.
    /// </summary>
    internal sealed class RecycleBins
    {
        sealed class Bin { internal bool Read; internal long Bytes, Items; }

        /// <summary>How long all drives together are waited for, and then each of them: a disk that slept needs seconds to start.</summary>
        const int Together = 4000, Alone = 12000;

#if TESTS
        static bool AllDrives => Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES") == null;
#else
        const bool AllDrives = true;
#endif

        /// <param name="silent">the drives that did not answer ("K:, L:"), or null</param>
        /// <returns>False where Windows could not say.</returns>
        internal static bool Count(CancellationToken stop, out long bytes, out long items, out string silent)
        {
            bytes = items = 0;
            silent = null;
            if (AllDrives && Ask(null).InTime(Together, stop) is { } all)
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
                if (bin == null || !bin.Read) none.Add(root.TrimEnd('\\'));
                else (read, bytes, items) = (true, bytes + bin.Bytes, items + bin.Items);
            }
            if (none.Count > 0) silent = string.Join(", ", none);
            return read;
        }

        internal readonly long Bytes;
        internal readonly int Files;
        internal readonly string Silent;
        readonly List<BinContents> _bins;
        internal bool CanPause => _bins != null;
        /// <summary>What <see cref="Empty"/> took of them, also when it was stopped or could not get them all.</summary>
        internal long Gone { get; private set; }
        internal long Freed { get; private set; }

        /// <summary>Capture the items before asking. Use the Windows operation if the pairs do
        /// not account for the entire count, including anything on an unsupported volume.</summary>
        internal RecycleBins(CleanupItem item)
        {
            Bytes = item.Bytes;
            Files = item.Files;
            Silent = item.SilentDrives;
            if (Files <= 0 || Bytes < 0) return;
            string sid = Recover.RecycleBinList.UserSid();
            if (sid == null) return;
            var bins = new List<BinContents>();
            var questions = Roots(Silent).Select(root => DriveQuestion<BinContents>.Ask(null, report =>
            {
                if (!ShellOps.QueryRecycleBin(root, out _, out long count) || count <= 0) return null;
                var plan = BinContents.Review(root, sid, default, count);
                return plan?.Count == count ? plan : null;
            })).ToList();
            foreach (var question in questions)
            {
                var bin = question.InTime(Alone);
                if (bin != null) bins.Add(bin);
            }
            if (bins.Sum(b => (long)b.Count) == Files) _bins = bins;
        }

#if TESTS
        readonly bool _madeUp;

        /// <summary>Of made-up bins, never those of Windows.</summary>
        internal RecycleBins(BinContents sample) => (_bins, Files, Bytes, _madeUp) = (new List<BinContents> { sample }, sample.Count, 0, true);
#endif

        internal bool Changed(CleanupItem item) =>
            item.Bytes < 0 || item.Files > Files || item.Bytes > Bytes || item.SilentDrives != Silent;

        internal bool Empty(IntPtr owner, CleanupRunner.Progress progress, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (Files <= 0 || Bytes < 0) return false;
            bool complete = true;
            if (_bins == null)
            {
                if (AllDrives && Silent == null) complete = ShellOps.EmptyRecycleBin(owner);
                else foreach (string root in Roots(Silent)) complete &= ShellOps.EmptyRecycleBin(owner, root);
            }
            else
            {
                long before = Interlocked.Read(ref progress.Bytes);
                try
                {
                    foreach (var bin in _bins)
                    {
                        WorkPause.Point(stop);
                        stop.ThrowIfCancellationRequested();
                        complete &= bin.Empty(progress, stop);
                    }
                }
                finally
                {
                    Gone = _bins.Sum(bin => (long)bin.Gone);
                    Freed = Interlocked.Read(ref progress.Bytes) - before;
                    ShellOps.BinChanged();
                }
            }
#if TESTS
            if (_madeUp) return complete;   // (what the real ones hold is no part of it)
#endif
            // Never ask Windows to sweep up leftovers. New items and anything that could
            // not be checked must stay, even when the drive is otherwise empty.
            long bytes = Bytes, items = Files;
            string missed = null;
            bool read = (complete || _bins == null) && Count(stop, out bytes, out items, out missed);
            if (_bins == null && read) (Gone, Freed) = (Math.Max(0, Files - items), Math.Max(0, Bytes - bytes));
            return complete && read && missed == Silent && items == 0 && bytes == 0;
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
