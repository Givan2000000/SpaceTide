using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    static class LiveScanFixtures
    {
        public static void Run(string root, Action<bool, string> check)
        {
            check(UI.MainWindow.WaitForFinalIndex(0.9, 1500, 50, false) &&
                !UI.MainWindow.WaitForFinalIndex(0.9, 1500, 1000, false) &&
                !UI.MainWindow.WaitForFinalIndex(0.9, 1500, 50, true) &&
                !UI.MainWindow.WaitForFinalIndex(0.9, 30000, 50, false) &&
                !UI.MainWindow.WaitForFinalIndex(-1, 1500, 50, false),
                "A nearly complete index defers a redundant preview, but a stalled, paused, slow or unmeasured read does not.");
            foreach (var name in new[] { "first", "second", "third" })
            {
                var path = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                File.WriteAllBytes(Path.Combine(path, "payload.bin"), new byte[8192]);
            }
            var opts = new ScanOptions { Path = root, Method = ScanMethod.Enumerate, Threads = 1 };
            var live = new LiveScan(root);
            var progress = new ScanProgress { Live = live };
            using var pause = new AutoResetEvent(false);
            using var resume = new AutoResetEvent(false);
            int visits = 0;
            live.ListedForTest = (_, id) =>
            {
                if (Interlocked.Increment(ref visits) <= 2)
                {
                    pause.Set();
                    resume.WaitOne(TimeSpan.FromSeconds(15));
                }
            };
            var scanning = Task.Run(() => ScanEngine.Scan(opts, progress, CancellationToken.None));
            try
            {
                if (!pause.WaitOne(TimeSpan.FromSeconds(10))) throw new TimeoutException("Root listing was not published.");
                var scanner = live.Parts[0].Listing;
                int revision = 0;
                var first = scanner.Browse(root, ref revision, out var complete);
                check(first.ChildCount[first.Root] == 3 && !complete[first.Root], "the unfinished drive exposes its folders before any of them is read");
                int rootRevision = revision;
                check(scanner.Browse(root, ref revision, out var unchanged) == null && unchanged == null && revision == rootRevision,
                    "polling an unchanged folder leaves its revision and listing alone");
                var index = live.Snapshot(opts.Metric, opts.RecentDays, null, CancellationToken.None);
                check(index.LiveSession == live && index.Dirs[index.Root] == 3 && index.Files[index.Root] == 0,
                    "tools share the index of committed directories before a single-drive scan finishes");
                // The first folder in enumeration order is at the bottom of the normal LIFO queue.
                string path = first.GetPath(1);
                revision = 0;
                check(scanner.Browse(path, ref revision, out _) == null, "opening a queued folder requests it before its listing exists");
                var ahead = live.Snapshot(opts.Metric, opts.RecentDays, path, CancellationToken.None);
                check(ahead.FindByPath(Path.Combine(path, "payload.bin")) >= 0 && ahead.Files[ahead.Root] == 1,
                    "opening an unread folder adds its files to the shared index while the scan worker is paused");
                resume.Set();
                if (!pause.WaitOne(TimeSpan.FromSeconds(10))) throw new TimeoutException("Priority folder was not published.");
                var chosen = scanner.Browse(path, ref revision, out complete);
                check(chosen?.GetName(chosen.Children(chosen.Root).Single()) == "payload.bin" && complete[0],
                    "the next folder read is the one opened, and its file is immediately available");
                check(scanner.Browse(new string(path.ToCharArray()), ref revision, out _) == null &&
                    scanner.Browse(Path.Combine(path, "missing"), ref revision, out _) == null,
                    "repeated requests compare path contents and a missing child cannot reuse its parent");
                var parentView = scanner.Browse(root, ref rootRevision, out complete);
                check(parentView != null && parentView.ChildCount[parentView.Root] == 3 && complete.Count(value => value) == 1,
                    "returning to the parent shows the newly completed child");
                revision = 0;
                check(scanner.Browse(path, ref revision, out complete)?.Files[0] == 1 && complete[0],
                    "returning to a published child starts a fresh view");
                var direct = DirectoryScanner.BrowseOne(path, CancellationToken.None);
                check(direct.Size[direct.Root] == 8192 && direct.Files[direct.Root] == 1,
                    "an on-demand listing for a sequential drive scan reads only the opened folder");
            }
            finally { resume.Set(); scanning.GetAwaiter().GetResult(); }
            var tree = scanning.Result;
            var reference = ScanEngine.Scan(opts, new ScanProgress(), CancellationToken.None);
            var diff = TreeDiff.Compare(reference, tree, 0);
            check(diff.OnlyA == 0 && diff.OnlyB == 0 && diff.Different == 0 && visits == 4,
                "changing scan order reads each folder once and preserves every final entry");
            check(live.Parts[0].Listing == null, "the live directory index is released after the scan");

            var set = new LiveScan(ScanSet.Canonical(new[] { Path.Combine(root, "first"), Path.Combine(root, "second") }));
            bool openedReady = false;
            set.ListedForTest = (_, id) =>
            {
                var ready = set.Parts[0].Ready;
                if (ready != null && set.Parts[1].Listing != null && set.Parts[1].Ready == null)
                    openedReady = ready.FindByPath(Path.Combine(set.Parts[0].Path, "payload.bin")) >= 0;
            };
            opts.Path = set.Target;
            ScanEngine.Scan(opts, new ScanProgress { Live = set }, CancellationToken.None);
            check(openedReady && set.Parts.All(p => p.Status == "Ready"),
                "one completed location can be browsed while the next is still scanning, and both finish ready");

            string third = Path.Combine(root, "third");
            string deep = Directory.CreateDirectory(Path.Combine(third, "nested")).FullName;
            Directory.CreateDirectory(Path.Combine(third, "sibling"));
            File.WriteAllText(Path.Combine(deep, "first.txt"), "requested");
            var route = new LiveScan(root);
            int visited = 0;
            bool directRoute = false;
            route.ListedForTest = (_, id) =>
            {
                if (++visited == 1) route.PreferredPath = deep;
                if (visited != 3) return;
                var listed = route.Parts[0].Listing.ReadListing(deep);
                directRoute = listed?.Files[listed.Root] == 1;
            };
            opts.Path = root;
            ScanEngine.Scan(opts, new ScanProgress { Live = route }, CancellationToken.None);
            check(directRoute, "a one-worker scan follows both unread ancestors to the requested folder before its siblings");
            var cold = new LiveScan(root);
            FileTree Open(string path) => cold.Snapshot(opts.Metric, opts.RecentDays, path, CancellationToken.None);
            var leaf = Open(deep);
            var sibling = Open(Path.Combine(third, "sibling"));
            var parent = Open(third);
            var empty = UI.Views.LargestFilesView.Collect(sibling, sibling.FindByPath(Path.Combine(third, "sibling")), 0,
                (0, long.MaxValue), new NameSearch.Query(""), CancellationToken.None, out long bytes, out int count);
            check(empty.Count == 0 && count == 0 && bytes == 0, "Largest Files returns empty totals for a live folder with no indexed files");
            check(leaf.FindByPath(Path.Combine(deep, "first.txt")) >= 0 && leaf.ChildCount[leaf.Root] == 1 &&
                leaf.FindByPath(Path.Combine(third, "payload.bin")) < 0 && sibling.FindByPath(deep) >= 0 &&
                parent.FindByPath(Path.Combine(third, "payload.bin")) >= 0,
                "a pasted path reads only the names along its route, keeps both requested branches, and lists their parent in full when opened");
            var queued = new LiveScan(ScanSet.Canonical(Directory.GetDirectories(root)));
            var order = new System.Collections.Generic.List<string>();
            queued.PartFinished = (t, node, location, date) =>
            {
                order.Add(location);
                if (order.Count == 1) queued.PreferredPath = deep;
            };
            opts.Path = queued.Target;
            var combined = ScanEngine.Scan(opts, new ScanProgress { Live = queued }, CancellationToken.None);
            check(order.Count == 3 && order[1] == third && combined.Files[combined.Root] == 4,
                "a nested request moves its waiting location ahead of the other folders on the drive");
            var widening = new LiveScan(queued.Target);
            var cachedPart = widening.For(third);
            cachedPart.Previous = combined;
            cachedPart.PreviousRoot = combined.FindByPath(third);
            string added = Directory.CreateDirectory(Path.Combine(third, "new")).FullName;
            File.WriteAllText(Path.Combine(added, "new.txt"), "new");
            var overlay = widening.Snapshot(opts.Metric, opts.RecentDays, added, CancellationToken.None);
            var updated = widening.Snapshot(opts.Metric, opts.RecentDays, null, CancellationToken.None);
            check(new[] { overlay, updated }.All(t => t.FindByPath(Path.Combine(added, "new.txt")) >= 0 &&
                    t.FindByPath(Path.Combine(deep, "first.txt")) >= 0) && combined.FindByPath(added) < 0,
                "a newly requested folder appears beside saved results and survives the next progress update");

            var partial = new LiveScan(queued.Target);
            partial.For(third).Ready = combined;
            string pasted = Path.Combine(deep, "pasted.txt");
            File.WriteAllText(pasted, "new");
            var refreshed = partial.Snapshot(opts.Metric, opts.RecentDays, deep, CancellationToken.None, refresh: true);
            var next = partial.Snapshot(opts.Metric, opts.RecentDays, null, CancellationToken.None);
            check(refreshed.FindByPath(pasted) >= 0 && next.FindByPath(pasted) >= 0 &&
                next.FindByPath(Path.Combine(deep, "first.txt")) >= 0 && combined.FindByPath(pasted) < 0,
                "a paste on a completed location stays visible while other locations scan without changing the saved index");

            // MFT workers can finish chunks out of order. Record 1 names a parent in the next chunk.
            var b = new TreeBuilder(8, 64, false);
            b.AddNode(-1, root, NodeFlags.Directory);
            b.AddNode(2, "child.txt", NodeFlags.None);
            b.AddNode(0, "folder", NodeFlags.Directory);
            b.AddNode(2, "old-name.txt", NodeFlags.None);
            var listings = new System.Collections.Generic.Dictionary<string, FileTree>();
            using (var seq = new NativeGrowBuffer<ushort>(4, 4096))
            using (var pseq = new NativeGrowBuffer<ushort>(4, 4096))
            {
                seq.CopyFrom(new ushort[] { 7, 1, 3, 1 }, 0, 0, 4);
                pseq.CopyFrom(new ushort[] { 0, 3, 7, 2 }, 0, 0, 4);
                var records = new LiveRecords(b, 0, root, seq, pseq);
                records.Publish(0, 2);
                FileTree Read() => records.Read(opts.Metric, opts.RecentDays, CancellationToken.None, listings);
                var before = Read();
                records.Publish(2, 2);
                var after = Read();
                check(before.Files[before.Root] == 0 && after.Files[after.Root] == 1 &&
                    after.FindByPath(Path.Combine(root, "folder", "child.txt")) >= 0 && after.OrphanCount == 0,
                    "live MFT names appear only after the parent chunk arrives and reused parent references are excluded");
                records.Close();
                check(Read() == null, "final MFT processing retires the raw live reader before resolving links");
                b.Dispose();
            }

            var image = MftBench.Make(32_769, out _);
            var mft = new ScanProgress { Live = new LiveScan(image.Root) };
            int observed = 0, threads = NtfsMftScanner.WorkersOverride;
            try
            {
                NtfsMftScanner.WorkersOverride = 1;
                mft.Live.ChunkPublishedForTest = () =>
                {
                    if (observed != 0) return;
                    var batch = mft.Records.Read(opts.Metric, opts.RecentDays, CancellationToken.None, listings);
                    observed = batch.Files[batch.Root];
                };
                var finished = NtfsMftScanner.ScanImage(image, keepState: false, progress: mft);
                check(observed > 0 && observed < finished.Files[finished.Root] && mft.Records == null,
                    "the NTFS parser publishes searchable rooted files before it finishes reading a volume image");
            }
            finally { NtfsMftScanner.WorkersOverride = threads; }
            QueuedMft(root, check);
            PausedScans(root, check);
            PausedWork(root, check);
        }

        static void WaitUntilPaused(WorkPause pause) { for (int i = 0; i < 2000 && !pause.Paused; i++) Thread.Sleep(5); }

        /// <summary>Pause: a folder scan, alone and as a set, lists nothing more until it is resumed, then finds what a
        /// scan that was never paused finds, with the time it was held left out; Stop ends a paused scan.</summary>
        static void PausedScans(string root, Action<bool, string> check)
        {
            foreach (string target in new[] { root, ScanSet.Canonical(Directory.GetDirectories(root)) })
            {
                var opts = new ScanOptions { Path = target, Method = ScanMethod.Enumerate, Threads = 1 };
                var reference = ScanEngine.Scan(opts, new ScanProgress(), CancellationToken.None);
                var pause = new WorkPause();
                var live = new LiveScan(target);
                int listed = 0;
                live.ListedForTest = (_, id) => { if (Interlocked.Increment(ref listed) == 1) pause.Set(true); };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var scanning = Task.Run(() => ScanEngine.Scan(opts, new ScanProgress { Live = live, Pause = pause }, CancellationToken.None));
                WaitUntilPaused(pause);
                Thread.Sleep(400);
                bool holding = pause.Paused && !scanning.IsCompleted && Volatile.Read(ref listed) == 1;
                pause.Set(false);
                var tree = scanning.Result;
                clock.Stop();
                var margin = TimeSpan.FromMilliseconds(300);
                bool timed = tree.Elapsed + margin < clock.Elapsed &&
                    (tree.DriveTimes ?? new (string Drive, TimeSpan Elapsed)[0]).All(d => d.Elapsed + margin < clock.Elapsed);
                check(holding && TreeDiff.Compare(reference, tree).Same && timed,
                    (target == root ? "a paused folder scan" : "a paused scan of several folders") +
                    " lists nothing more until it is resumed, then finds every entry, and its time leaves the pause out");
            }

            using var stop = new CancellationTokenSource();
            var held = new WorkPause();
            var stopping = new LiveScan(root) { ListedForTest = (_, id) => held.Set(true) };
            var stopOptions = new ScanOptions { Path = root, Method = ScanMethod.Enumerate, Threads = 1 };
            var paused = Task.Run(() => ScanEngine.Scan(stopOptions, new ScanProgress { Live = stopping, Pause = held }, stop.Token));
            WaitUntilPaused(held);
            stop.Cancel();
            bool stopped = false;
            try { paused.Wait(5000); }
            catch (AggregateException ex) when (ex.InnerException is OperationCanceledException) { stopped = true; }
            check(stopped && held.Paused, "Stop ends a paused scan at once, without resuming it first");

            using var cancel = new CancellationTokenSource();
            var middle = new WorkPause();
            int queries = 0, listedWhilePaused = 0;
            var reading = new LiveScan(root)
            {
                DirectoryStatusForTest = (_, status) =>
                {
                    if (Interlocked.Increment(ref queries) == 1) middle.Set(true);
                    return status;
                },
                ListedForTest = (_, id) => Interlocked.Increment(ref listedWhilePaused)
            };
            var partial = Task.Run(() => ScanEngine.Scan(stopOptions, new ScanProgress { Live = reading, Pause = middle }, cancel.Token));
            WaitUntilPaused(middle);
            Thread.Sleep(100);
            bool waiting = !partial.IsCompleted && Volatile.Read(ref listedWhilePaused) == 0;
            cancel.Cancel();
            stopped = false;
            try { partial.Wait(5000); }
            catch (AggregateException ex) when (ex.InnerException is OperationCanceledException) { stopped = true; }
            check(waiting && stopped && middle.Paused && queries == 1,
                "Pause and Stop between directory reads prevent another query before the folder finishes");
        }

        /// <summary>Pause of the other tools' work: what runs inside WorkPause.Run - on its own thread, on the threads it
        /// starts and in its Parallel loops - waits at its next stop, carries on when resumed, and ends when stopped.</summary>
        static void PausedWork(string root, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "paused-delete");
            try
            {
                for (int d = 0; d < 4; d++)
                {
                    string sub = Directory.CreateDirectory(Path.Combine(folder, "d" + d)).FullName;
                    for (int f = 0; f < 50; f++) File.WriteAllText(Path.Combine(sub, f + ".txt"), "x");
                }
                var pause = new WorkPause();
                pause.Set(true);
                var progress = new FastDelete.Progress();
                var deleting = Task.Run(() => WorkPause.Run(pause, () => FastDelete.Delete(folder, 4, progress, CancellationToken.None)));
                Thread.Sleep(400);
                bool holding = !deleting.IsCompleted && Interlocked.Read(ref progress.Files) == 0 && Directory.Exists(folder);
                pause.Set(false);
                var done = deleting.Result;
                check(holding && done.RootRemoved && done.Files == 200 && !Directory.Exists(folder),
                    "a paused delete removes nothing until it is resumed, then the whole folder");

                bool reached = false, other = false;
                var held = new WorkPause();
                held.Set(true);
                Thread started = null;
                WorkPause.Run(held, () =>
                {
                    started = new Thread(() => { WorkPause.Point(CancellationToken.None); reached = true; });
                    started.Start();
                });
                var free = new Thread(() => { WorkPause.Point(CancellationToken.None); other = true; });
                free.Start();
                bool waits = free.Join(2000) && !started.Join(300) && !reached;
                held.Set(false);
                check(waits && other && started.Join(2000) && reached,
                    "a thread started by paused work waits at its stops until it is resumed, and other work does not");

                Directory.CreateDirectory(folder);
                for (int f = 0; f < 50; f++) File.WriteAllText(Path.Combine(folder, f + ".txt"), "x");
                using var stop = new CancellationTokenSource();
                var still = new WorkPause();
                still.Set(true);
                var stopping = Task.Run(() => WorkPause.Run(still, () => FastDelete.Delete(folder, 1, new FastDelete.Progress(), stop.Token)));
                Thread.Sleep(100);
                stop.Cancel();
                check(stopping.Wait(5000) && stopping.Result.Cancelled && still.Paused && Directory.GetFiles(folder).Length == 50,
                    "Stop ends a paused delete at once and leaves what it had not reached");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        /// <summary>Stop of every kind of scan while its drive does not answer (<see cref="StallFixtures"/>).</summary>
        public static void Unanswered(string root, Action<bool, string> check)
        {
            string Folders(string name)
            {
                string at = Path.Combine(root, name);
                for (int i = 0; i < 40; i++) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(at, "folder " + i)).FullName, "file"), "data");
                return at;
            }
            // the scan's threads wait for the drive one after the other, from the third answer on
            Task<(bool Stopped, long Ms)> Stop(Func<Action, CancellationToken, object> scan, Action silent = null) => Task.Run(async () =>
            {
                var stop = new CancellationTokenSource();
                var stuck = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                int asked = 0;
                var work = Task.Factory.StartNew(() => scan(() =>
                {
                    if (Interlocked.Increment(ref asked) <= 2) return;
                    stuck.TrySetResult(true);
                    (silent ?? (() => StallFixtures.Silent()))();
                }, stop.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                await Task.WhenAny(stuck.Task, work, Task.Delay(10_000));
                await Task.Delay(100);
                bool waited = stuck.Task.IsCompleted && !work.IsCompleted;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                stop.Cancel();
                await Task.WhenAny(work, Task.Delay(20_000));
                long ms = clock.ElapsedMilliseconds;
                bool stopped = waited && work.IsFaulted && work.Exception.InnerException is OperationCanceledException;
                stop.Dispose();   // (as the page does, whatever is left of the scan)
                return (stopped, ms);
            });
            ScanProgress Live(string target, Action listed)
            {
                var live = new LiveScan(target) { DirectoryStatusForTest = (_, status) => { listed(); return status; } };
                return new ScanProgress { Live = live };
            }
            string one = Folders("one"), two = Folders("two"), set = ScanSet.Canonical(new[] { Folders("three"), Folders("four") }), lost = Folders("lost");
            var options = new ScanOptions { Path = two, Method = ScanMethod.Enumerate, Threads = 4 };
            var before = ScanEngine.Scan(options, new ScanProgress(), CancellationToken.None);
            string added = Directory.CreateDirectory(Path.Combine(two, "added")).FullName;
            for (int i = 0; i < 10; i++) Directory.CreateDirectory(Path.Combine(added, "new " + i));
            ScanOptions Of(string path) => new ScanOptions { Path = path, Method = ScanMethod.Enumerate, Threads = 4 };

            var image = MftBench.Make(120_000, out _);
            using var release = new ManualResetEventSlim();
            int left = 0;
            var stops = new (string What, Task<(bool Stopped, long Ms)> Run)[]
            {
                ("a scan of a folder", Stop((silent, token) => ScanEngine.Scan(Of(one), Live(one, silent), token))),
                ("a scan of several places", Stop((silent, token) => ScanEngine.Scan(Of(set), Live(set, silent), token))),
                ("a Fast scan", Stop((silent, token) =>
                {
                    var progress = new ScanProgress { Live = new LiveScan(image.Root) };
                    progress.Live.ChunkPublishedForTest = silent;
                    return StuckCalls.Guard(token, _ => NtfsMftScanner.ScanImage(image, progress: progress, token: token));
                })),
                ("a search for deleted files", Stop((silent, token) =>
                {
                    var progress = new DeletedSearchProgress(false) { IndexBlockForTest = silent };
                    return StuckCalls.Guard(token, _ => NtfsMftScanner.FindDeletedInImage(image, null, 0, progress, token));
                })),
                ("a scan whose disk ignores that a read was cancelled", Stop((silent, token) => ScanEngine.Scan(Of(lost), Live(lost, silent), token), () =>
                {
                    Interlocked.Increment(ref left);
                    StallFixtures.Deaf(release);
                    Interlocked.Decrement(ref left);
                })),
                ("a refresh", !before.VolumeRoot.StartsWith("\\\\", StringComparison.Ordinal) && before.JournalId != 0
                    ? Stop((silent, token) => ScanEngine.Refresh(before, options, Live(two, silent), token, out _)) : null),
            };
            foreach (var (what, run) in stops)
            {
                if (run == null) continue;
                var (stopped, ms) = run.GetAwaiter().GetResult();
                check(stopped && ms < StallFixtures.Soon, $"Stop: {what} ends when the drive does not answer ({ms:N0} ms)");
            }
            bool behind = Volatile.Read(ref left) > 0;
            release.Set();
            bool gone = false;
            for (int i = 0; i < 100 && !gone; i++)
            {
                Thread.Sleep(50);
                if (Volatile.Read(ref left) != 0) continue;
                try { Directory.Delete(lost, true); gone = true; } catch (IOException) { }
            }
            check(behind && gone, "a scan left behind by Stop lets go of the drive once it answers");
        }

        static void QueuedMft(string root, Action<bool, string> check)
        {
            var image = MftBench.Make(40_967, out var made);
            // Mix a torn sector, a hidden file and a wide name into an otherwise ordinary batch.
            int r = 32;
            int NextFile()
            {
                while (made.Kind[r] != 1) r++;
                return 2 * image.ClusterSize + r++ * image.RecordSize;
            }
            image.Bytes[NextFile() + 510] ^= 1;
            image.Bytes[NextFile() + 56 + 24 + 32] |= 2;
            image.Bytes[NextFile() + 152 + 24 + 66 + 1] = 0x65;
            var reference = NtfsMftScanner.ScanImage(image, managedParser: true);
            var parsed = NtfsMftScanner.ScanImage(image);
            check(TreeDiff.Compare(reference, parsed).Same &&
                parsed.Notes.Any(note => note.StartsWith("1 damaged MFT", StringComparison.Ordinal)) &&
                (!NativeAcceleration.Expected || parsed.Notes.Any(note => note.StartsWith("The native parser handled ", StringComparison.Ordinal) &&
                    !note.StartsWith("The native parser handled 0 ", StringComparison.Ordinal))),
                "ordinary, wide, hidden and damaged MFT records match the general parser");
            var volume = new VolumeInfo { BusType = "NVMe", SeekPenalty = false };
            string file = Path.Combine(root, "queued-mft.img");
            // Split a read inside its first 128 KiB, leave three physical clusters between the two runs,
            // then append a sparse tail with an allocated bitmap bit pointing at a zero record.
            long clusters = image.MftRuns[0][2];
            const int split = 17, gap = 3;
            int cluster = image.ClusterSize, cut = (2 + split) * cluster;
            using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(image.Bytes, 0, cut);
                stream.Position += gap * cluster;
                stream.Write(image.Bytes, cut, image.Bytes.Length - cut);
            }
            try
            {
                image.Records = 262_145;
                Array.Resize(ref image.Bitmap, (image.Records + 7) / 8);
                image.Bitmap[image.Bitmap.Length - 1] = 1;
                image.MftRuns = new[]
                {
                    new long[] { 0, 2, split }, new long[] { split, 2 + split + gap, clusters - split },
                    new long[] { clusters, -1, ((long)image.Records * image.RecordSize + cluster - 1) / cluster - clusters }
                };
                var tree = NtfsMftScanner.ScanImageFile(image, file, volume);
                check(tree.Notes.Any(note => note.Contains("queue depth")) && TreeDiff.Compare(reference, tree).Same,
                    "queued MFT reads spanning fragmented and sparse extents match every entry in the memory scan");

                using var stop = new CancellationTokenSource();
                var progress = new ScanProgress { Live = new LiveScan(image.Root) };
                progress.Live.ChunkPublishedForTest = stop.Cancel;
                bool cancelled = false;
                try { NtfsMftScanner.ScanImageFile(image, file, volume, progress: progress, cancel: stop.Token); }
                catch (OperationCanceledException) { cancelled = true; }
                check(cancelled && progress.Records == null, "canceling a queued scan retires the live reader and releases the file");

                var pause = new WorkPause();
                var held = new ScanProgress { Live = new LiveScan(image.Root), Pause = pause };
                int chunks = 0;
                held.Live.ChunkPublishedForTest = () => { if (Interlocked.Increment(ref chunks) == 1) pause.Set(true); };
                var reading = Task.Run(() => NtfsMftScanner.ScanImageFile(image, file, volume, progress: held));
                WaitUntilPaused(pause);
                Thread.Sleep(300);   // each reader finishes the piece it has, then waits
                int whilePaused = Volatile.Read(ref chunks);
                Thread.Sleep(300);
                bool holding = !reading.IsCompleted && Volatile.Read(ref chunks) == whilePaused;
                pause.Set(false);
                check(holding && TreeDiff.Compare(tree, reading.Result).Same,
                    "a paused Fast scan reads no more of the index until it is resumed, then matches every entry");

                // Give every 4 MiB window a bitmap entry. The sparse tail reads as zeros.
                // The first request straddles extents, then the reader can queue the next pair.
                var bitmap = image.Bitmap;
                image.Bitmap = (byte[])bitmap.Clone();
                for (int i = 0; i < image.Records; i += (4 << 20) / image.RecordSize)
                    image.Bitmap[i >> 3] |= 1;
                var disk = NtfsMftScanner.ScanImageFile(image, file, new VolumeInfo { SeekPenalty = true });
                check(disk.Notes.Any(note => note.Contains("queue depth 2,")) && TreeDiff.Compare(reference, disk).Same,
                    "two-slot hard disk reads preserve every entry across fragmented and sparse runs");
                // Make record queries see the same three-cluster gap as the on-disk reader.
                // Two initial misses, cached records, then a sparse tail exercise both hand-offs.
                image.Bytes = File.ReadAllBytes(file);
                int published = 0;
                var resumedProgress = new ScanProgress { Live = new LiveScan(image.Root) };
                resumedProgress.Live.ChunkPublishedForTest = () => published++;
                var resumed = NtfsMftScanner.ScanImageFile(image, file, new VolumeInfo { SeekPenalty = true },
                    progress: resumedProgress, stallFirstTwo: true);
                check(resumed.Notes.Any(note => note.Contains("queried from NTFS, the rest straight from the disk")) &&
                    resumedProgress.BytesRead == resumedProgress.BytesToRead &&
                    published == (resumedProgress.BytesToRead + (4 << 20) - 1) / (4 << 20) &&
                    TreeDiff.Compare(reference, resumed).Same,
                    "a hard disk finds cached records after two slow chunks and counts each chunk only once");
                using var stopAfterHandoff = new CancellationTokenSource();
                var live = new ScanProgress { Live = new LiveScan(image.Root) };
                int seen = 0;
                live.Live.ChunkPublishedForTest = () => { if (++seen == 7) stopAfterHandoff.Cancel(); };
                cancelled = false;
                try
                {
                    NtfsMftScanner.ScanImageFile(image, file, new VolumeInfo { SeekPenalty = true },
                        progress: live, cancel: stopAfterHandoff.Token, stallFirstTwo: true);
                }
                catch (OperationCanceledException) { cancelled = true; }
                check(cancelled && seen == 7 && live.Records == null,
                    "canceling after the return to cached records stops publication and retires the live reader");
                image.Bitmap = bitmap;

                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None))
                    stream.SetLength(stream.Length - cluster);
                bool rejected = false;
                try { NtfsMftScanner.ScanImageFile(image, file, volume); }
                catch (ScanException) { rejected = true; }
                check(rejected, "a short queued MFT read rejects the scan");
            }
            finally { File.Delete(file); }
        }
    }
}
