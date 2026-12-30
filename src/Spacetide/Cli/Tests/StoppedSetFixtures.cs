using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// Stop of a scan or refresh of several drives: those that were read to the end are kept, whole, and the others are
    /// named: missing in a first scan, as the scan before found them in a refresh. Folders of one drive stand for drives.
    /// </summary>
    static class StoppedSetFixtures
    {
        static ScanOptions Of(string target, FileTree earlier = null, bool refresh = false) => new ScanOptions
        {
            Path = target, Method = ScanMethod.Enumerate, Threads = 2, PreviousSet = refresh ? earlier : null, EarlierSet = refresh ? null : earlier
        };

        /// <summary>Scans, and stops when the places <paramref name="open"/> are being read and the others are done.</summary>
        static FileTree Stop(ScanOptions options, bool keep, Action<CancellationToken> wait, params string[] open)
        {
            using var stop = new CancellationTokenSource();
            var live = new LiveScan(options.Path);
            var progress = new ScanProgress { Live = live };
            int reached = 0;
            live.ListedForTest = (path, id) =>
            {
                if (!open.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
                if (Interlocked.Increment(ref reached) == 1)
                    Task.Run(() =>
                    {
                        for (int i = 0; i < 2000 && live.Parts.Any(p => p.Ready == null && !open.Contains(p.Path, StringComparer.OrdinalIgnoreCase) && Alone(p.Path)); i++) Thread.Sleep(5);
                        Thread.Sleep(50);
                        progress.KeepFinished = keep;
                        stop.Cancel();
                    });
                wait(stop.Token);
            };
            // (of folders on one drive the second waits for the first)
            bool Alone(string path) => ScanEngine.DriveForTests != null || string.CompareOrdinal(path, open[0]) < 0;
            try { return ScanEngine.Scan(options, progress, stop.Token); }
            catch (OperationCanceledException) { return null; }
        }

        static void Until(CancellationToken stop) => stop.WaitHandle.WaitOne(20_000);

        // Hold up the cancellation callbacks after Stop is requested. The drives
        // can finish reading before their linked tokens get the message.
        static bool StoppedBeforeDelivery(ScanOptions options)
        {
            using var stop = new CancellationTokenSource();
            using var release = new ManualResetEventSlim();
            // One worker per drive waits at its first listing until every drive is reading.
            options.Threads = 1;
            var live = new LiveScan(options.Path);
            var progress = new ScanProgress { Live = live, KeepFinished = true };
            Task delivery = null;
            int reached = 0;
            live.ListedForTest = (_, id) =>
            {
                if (Interlocked.Increment(ref reached) == live.Parts.Length)
                    delivery = Task.Run(() =>
                    {
                        using var hold = stop.Token.Register(() => release.Wait(20_000));
                        stop.Cancel();
                    });
                Until(stop.Token);
            };
            try
            {
                ScanEngine.Scan(options, progress, stop.Token);
                return false;
            }
            catch (OperationCanceledException)
            {
                return stop.IsCancellationRequested && live.Parts.All(p => p.Ready == null && !p.Unavailable);
            }
            finally
            {
                release.Set();
                delivery?.GetAwaiter().GetResult();
            }
        }

        internal static void Run(string root, Action<bool, string> check)
        {
            var places = new[] { "One", "Two", "Three" }.Select(n => Path.Combine(root, n)).ToArray();
            string Payload(string place, string name) => Path.Combine(place, "sub", name);
            foreach (string place in places)
            {
                Directory.CreateDirectory(Path.Combine(place, "sub"));
                for (int i = 0; i < 20; i++) File.WriteAllBytes(Payload(place, "file " + i), new byte[5000 + i * 700]);
            }
            string target = ScanSet.Canonical(places), one = places[0], two = places[1], three = places[2];
            bool Has(FileTree t, string path) => t.FindByPath(path) >= 0;
            bool Sound(FileTree t) => t.CheckStructure() == "" && t.Files[t.Root] == t.Parts.Sum(p => t.Files[t.FindByPath(p)]) &&
                t.Alloc[t.Root] == t.Parts.Sum(p => t.Alloc[t.FindByPath(p)]);
            try
            {
                ScanEngine.DriveForTests = folder => folder + "\\";
                check(Stop(Of(target), false, Until, three) == null, "Stop: a scan of three drives that something else takes the place of leaves nothing");
                var part = Stop(Of(target), true, Until, three);
                check(part != null && part.Target == target && part.Parts.SequenceEqual(new[] { one, two }.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) &&
                    part.MissingParts.SequenceEqual(new[] { three }) && part.StoppedParts.SequenceEqual(new[] { three }) && Sound(part) &&
                    part.Files[part.Root] == 40 && !Has(part, three), "Stop: a scan of three drives keeps the two that are done and says that the third is missing");
                check(Stop(Of(target), true, Until, places) == null, "Stop: with no drive read to the end there is nothing to keep");

                string file = Path.Combine(root, "saved.scan");
                var whole = ScanEngine.Scan(Of(target), new ScanProgress(), CancellationToken.None);
                ScanCache.SaveFile(part, file);
                var reopened = ScanCache.Load(file, 30);
                bool first = reopened.MissingParts.SequenceEqual(new[] { three }) && reopened.Files[reopened.Root] == 40 && reopened.Parts.All(place => reopened.FactsByDrive.ContainsKey(place + "\\"));
                ScanCache.SaveFile(whole, file);
                ScanCache.SaveFile(part, file);
                check(first && ScanCache.Load(file, 30).MissingParts.Length == 0, "a stopped scan can be opened again, and never takes the place of a complete one");

                // each drive changed since: only those that were read again show it
                foreach (string place in places) File.WriteAllBytes(Payload(place, "new"), new byte[9000]);
                whole.ScannedAt = whole.ScannedAt.AddHours(-3);
                foreach (bool refresh in new[] { true, false })
                {
                    var mixed = Stop(Of(target, whole, refresh), true, Until, two);
                    string what = refresh ? "a refresh" : "a new full scan";
                    check(mixed != null && mixed.Parts.Length == 3 && mixed.MissingParts.Length == 0 && mixed.StoppedParts.SequenceEqual(new[] { two }) && Sound(mixed) &&
                        Has(mixed, Payload(one, "new")) && Has(mixed, Payload(three, "new")) && !Has(mixed, Payload(two, "new")) && Has(mixed, Payload(two, "file 3")),
                        $"Stop: {what} of three drives keeps the two that are done and shows the third as it was");
                    check(mixed.ScannedAt == whole.ScannedAt && mixed.FactsByDrive.Count == 3 && mixed.ScanMethod == whole.ScanMethod && mixed.FileSystem == whole.FileSystem &&
                        mixed.DriveTimes.Length == 3, $"Stop: what {what} left is as old as its oldest drive, with the figures of each");
                    var next = ScanEngine.Scan(Of(target, mixed, true), new ScanProgress(), CancellationToken.None);
                    check(next.StoppedParts == null && places.All(p => Has(next, Payload(p, "new"))) && next.ScannedAt > mixed.ScannedAt, $"the refresh after a stop of {what} reads all of them");
                }
                check(Stop(Of(target, whole, true), true, Until, places) == null, "Stop: a refresh that finished no drive leaves the scan before as it is");
                check(StoppedBeforeDelivery(Of(target, whole, true)), "Stop: drives that finish before their stop arrives cannot replace the earlier scan");
                var other = ScanEngine.Scan(new ScanOptions { Path = target, Method = ScanMethod.Enumerate, Metric = SizeMetric.Logical }, new ScanProgress(), CancellationToken.None);
                check(Stop(Of(target, other, true), true, Until, two) == null, "Stop: a scan before that is sorted by another size is not mixed in");

                // a drive that does not answer the stop either: its thread is left behind, the others are kept
                foreach (int later in new[] { 0, 1200 })
                    using (var release = new ManualResetEventSlim())
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        var silent = Stop(Of(target, whole, true), true, stop =>
                        {
                            if (later > 0 && stop.WaitHandle.WaitOne(20_000)) Thread.Sleep(later);
                            StallFixtures.Deaf(release);
                        }, two);
                        long ms = clock.ElapsedMilliseconds;
                        release.Set();
                        check(silent != null && silent.StoppedParts.SequenceEqual(new[] { two }) && Sound(silent) && ms < StallFixtures.Soon + 1000 + later,
                            $"Stop: two drives are kept while the third does not answer{(later > 0 ? " any more a moment after it" : "")} ({ms:N0} ms)");
                    }

                // the same with nobody at the PC to press Stop: the scan ends by itself, with the drives that answer
                ScanEngine.SilentForTests = 1500;
                foreach (bool refresh in new[] { true, false })
                    using (var release = new ManualResetEventSlim())
                    {
                        var live = new LiveScan(target) { ListedForTest = (path, id) => { if (path.Equals(two, StringComparison.OrdinalIgnoreCase)) StallFixtures.Deaf(release); } };
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        FileTree alone = null;
                        var scan = Task.Run(() => alone = ScanEngine.Scan(Of(target, refresh ? whole : null, refresh), new ScanProgress { Live = live }, CancellationToken.None));
                        bool ended = scan.Wait(20_000);
                        long ms = clock.ElapsedMilliseconds;
                        release.Set();
                        check(ended && alone.Unanswered && Sound(alone) && Has(alone, Payload(one, "new")) && Has(alone, Payload(three, "new")) && !Has(alone, Payload(two, "new")) &&
                            (refresh ? alone.StoppedParts.SequenceEqual(new[] { two }) && Has(alone, Payload(two, "file 3")) : alone.MissingParts.SequenceEqual(new[] { two })) && ms < 1500 + StallFixtures.Soon + 1000,
                            $"a drive that stops answering during {(refresh ? "a refresh" : "a scan")} is left out by itself, and the others are kept ({ms:N0} ms)");
                    }
                ScanEngine.SilentForTests = 0;

                ScanEngine.DriveForTests = null;
                string pair = ScanSet.Canonical(new[] { one, two });
                var folders = Stop(Of(pair), true, Until, ScanSet.Parts(pair)[1]);
                check(folders != null && folders.Parts.SequenceEqual(ScanSet.Parts(pair).Take(1)) && folders.MissingParts.SequenceEqual(ScanSet.Parts(pair).Skip(1)) && Sound(folders),
                    "Stop: of two folders on one drive the first is kept, whole");

                var prior = ScanEngine.Scan(Of(pair), new ScanProgress(), CancellationToken.None);
                var extend = Of(target, prior, refresh: true);
                extend.ExtendSelection = true;
                var stopped = Stop(extend, true, Until, three);
                check(stopped != null && stopped.StoppedParts.SequenceEqual(new[] { three }) && stopped.Parts.SequenceEqual(prior.Parts) &&
                    stopped.Files[stopped.Root] == prior.Files[prior.Root] && Sound(stopped),
                    "Stop: adding a third folder on one drive keeps the two cached folders and marks only the new one unfinished");
                prior = ScanEngine.Scan(Of(target), new ScanProgress(), CancellationToken.None);
                File.WriteAllText(Payload(one, "edited"), "first");
                File.WriteAllText(Payload(two, "edited"), "second");
                var update = Of(target, prior, refresh: true);
                update.ChangedPaths = new[] { one, two };
                var interrupted = Stop(update, true, Until, two);
                check(interrupted != null && interrupted.StoppedParts.SequenceEqual(new[] { two }) && Has(interrupted, Payload(one, "edited")) &&
                    !Has(interrupted, Payload(two, "edited")) && Has(interrupted, Payload(three, "file 3")) && Sound(interrupted),
                    "Stop: a targeted refresh keeps the finished folder, the old interrupted folder and the untouched sibling");
                var retry = Of(target, interrupted, refresh: true);
                retry.ChangedPaths = new[] { one };
                var finished = ScanEngine.Scan(retry, new ScanProgress(), CancellationToken.None);
                check(Has(finished, Payload(two, "edited")) && finished.StoppedParts == null && Sound(finished),
                    "The next targeted refresh also reads a previously interrupted folder");
                foreach (bool figures in new[] { true, false })
                {
                    if (!figures) foreach (var drive in interrupted.FactsByDrive.Values) drive.Folders = null;   // (as of a network share)
                    var beside = Of(target, interrupted, refresh: true);
                    beside.LeaveOut = new[] { two };
                    var left = ScanEngine.Scan(beside, new ScanProgress(), CancellationToken.None);
                    check(left.MissingParts.Length == 0 && left.StoppedParts == null && Has(left, Payload(one, "edited")) && !Has(left, Payload(two, "edited")) && Has(left, Payload(two, "file 3")) &&
                        Sound(left) && left.HistoryTime(two) == interrupted.HistoryTime(two) && left.HistoryTime(one) > left.HistoryTime(two),
                        "a folder that a stop left as it was, and that another scan reads now, stays as it was" + (figures ? "" : ", also without the figures of each folder"));
                }
            }
            finally { ScanEngine.DriveForTests = null; ScanEngine.SilentForTests = 0; }
            WhileChanging(check);
        }

        /// <summary>Entries taken off a scan while a set is made of it: the copy is sound, or there is none.</summary>
        static void WhileChanging(Action<bool, string> check)
        {
            const int Folders = 3000, Files = 40;
            var b = new TreeBuilder(Folders * (Files + 1) + 1, 16, false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            for (int d = 0; d < Folders; d++)
            {
                int folder = b.AddNode(root, "folder " + d, NodeFlags.Directory);
                for (int f = 0; f < Files; f++) b.Alloc[b.AddNode(folder, "file " + f, NodeFlags.None)] = 1 + (d * 31 + f * 17) % 5000;
            }
            var tree = FileTree.Build(b, root, @"X:\");
            int sound = 0, refused = 0, wrong = 0;
            using var ended = new ManualResetEventSlim();
            var changing = Task.Run(() =>
            {
                var random = new Random(7);
                var folders = tree.Children(tree.Root).ToArray();
                while (!ended.IsSet)
                {
                    int folder = folders[random.Next(folders.Length)];
                    if (tree.Has(folder, NodeFlags.Deleted)) continue;
                    if (random.Next(20) == 0) tree.Remove(folder);
                    else if (tree.ChildCount[folder] > 0) tree.RemoveMany(tree.Children(folder).Take(3).ToArray());
                }
            });
            for (int i = 0; i < 60 && !changing.IsCompleted; i++)
                try
                {
                    int version = tree.Version;
                    var copy = FileTree.Combine(new List<(FileTree Tree, int Node, string Path)> { (tree, tree.Root, @"X:\") }, @"X:\|Y:\", SizeMetric.OnDisk, 30);
                    if (tree.Version != version) refused++;    // (as a stopped scan does)
                    else if (copy.CheckStructure() == "") sound++;
                    else wrong++;
                }
                catch (FileTree.ChangedException) { refused++; }
            ended.Set();
            changing.Wait();
            check(wrong == 0 && refused > 0, $"a scan that changes while it is copied makes no broken set ({sound} sound, {refused} refused)");
        }
    }
}
