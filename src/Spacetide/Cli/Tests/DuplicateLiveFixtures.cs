using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    static class DuplicateLiveFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            long large = DuplicateFinder.MiddleProbeSize;
            foreach (string name in new[] { "quick-a", "quick-b", "quick-c", "large-a", "large-b", "different-middle", "different-elsewhere" })
            {
                using var file = File.Create(Path.Combine(dir, name));
                file.SetLength(name.StartsWith("quick") ? 128 << 10 : large);
                if (!name.StartsWith("different")) continue;
                file.Position = name == "different-middle" ? large / 2 : large / 4;
                file.WriteByte(1);
            }
            var tree = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var p = new DupProgress();
            bool paths = true, largeStarted = false;
            int quickReads = 0, quickMatches = 0, newQuickSets = 0;
            var full = new List<string>();
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1 };
            opt.ReadForTests = (file, whole) =>
            {
                paths &= p.CurrentFile == file;
                if (file.Size == large) largeStarted = true;
                if (!whole) return;
                if (file.Size < large) quickReads++;
                full.Add(Path.GetFileName(file.Path));
            };
            opt.MatchFound = (first, copy, newSet) =>
            {
                if (first.Size == large) return;
                quickMatches++;
                if (newSet) newQuickSets++;
                check(!largeStarted && quickReads == quickMatches + 1,
                    "a fully checked copy appears immediately, before the large files and any remaining copies");
            };
            var groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(paths && p.CurrentFile == null && quickMatches == 2 && newQuickSets == 1,
                "the active path follows each reader and a third copy joins its existing live set");
            check(groups.Count == 2 && groups[0].Size == large && groups[0].Files.Count == 2 && groups[1].Files.Count == 3 &&
                !full.Contains("different-middle") && full.Contains("different-elsewhere") && p.Fraction == 1 && p.Done == 7,
                "a different midpoint saves a full read and files matching all three samples still need a whole-file match");

            CheckStreamWriters(Path.Combine(dir, "stream-locks"), check);
            CheckRemoving(Path.Combine(dir, "removing"), check);
            CheckReadOrder(check);
            CheckMatchIndex(check);
            CheckInterleaved(Path.Combine(dir, "interleaved"), check);
            CheckSizes(Path.Combine(dir, "mixed-sizes"), check);
            CheckSetOrder(Path.Combine(dir, "set-order"), check);
            CheckSpread(Path.Combine(dir, "spread"), check);
            CheckInterior(Path.Combine(dir, "interior"), check);
            CheckSmallGroups(Path.Combine(dir, "small-groups"), check);
            CheckUnread(Path.Combine(dir, "unread"), check);

            using var stop = new CancellationTokenSource();
            int delivered = 0;
            opt.ReadForTests = null;
            opt.MatchFound = (first, copy, newSet) => { delivered++; stop.Cancel(); };
            bool stopped = false;
            try { DuplicateFinder.Find(tree, tree.Root, opt, p, stop.Token); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped && delivered == 1 && p.CurrentFile == null && p.Done < p.Candidates,
                "canceling inside a batch retains the first confirmed pair and clears active readers");
        }

        // What could not be read is said, and never counted as compared; a place that is gone, or does not answer, ends the search.
        static void CheckUnread(string dir, Action<bool, string> check)
        {
            const int each = 40;
            string near = Path.Combine(dir, "near"), away = Path.Combine(dir, "away");
            var data = new byte[90_000];
            new Random(1).NextBytes(data);
            foreach (string folder in new[] { near, away })
            {
                Directory.CreateDirectory(folder);
                for (int i = 0; i < each; i++) File.WriteAllBytes(Path.Combine(folder, "file " + i.ToString("00")), data);
            }
            // two that differ in the middle only: a sample of it is read, then the whole file
            var other = (byte[])data.Clone();
            other[45_000] ^= 1;
            File.WriteAllBytes(Path.Combine(near, "other"), other);
            var tree = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var scopes = new[] { tree.FindByPath(near), tree.FindByPath(away) };
            string locked = Path.Combine(near, "file 07"), locked2 = Path.Combine(away, "file 00");
            foreach (bool ssd in new[] { false, true })
            {
                var p = new DupProgress();
                using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
                using (new FileStream(locked2, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var sets = DuplicateFinder.Find(tree, scopes, new DupOptions { MinSize = 1, Threads = 3, ProbeThreads = 3, LocalSsd = ssd }, p, CancellationToken.None);
                    check(p.Unread == 2 && p.Done == p.Candidates && p.Candidates == 2 * each + 1 && sets.Count == 1 && sets[0].Files.Count == 2 * each - 2 && p.Fraction == 1,
                        $"files in use by a program are counted as not read, each once ({p.Unread} of {p.Candidates})");
                }
            }

            // the drive is taken out while its files are read
            string gone = away + " (gone)";
            {
                var p = new DupProgress();
                int read = 0, reads = 0;
                string said = null;
                var opt = new DupOptions { MinSize = 1, Threads = 2, ProbeThreads = 2, ReadForTests = (file, _) =>
                {
                    Interlocked.Increment(ref reads);
                    if (!file.Path.StartsWith(away)) return;
                    // (the other thread may still have one of the files open: it finishes that, and waits here with the next)
                    lock (tree)
                        for (int wait = ++read == 5 ? 100 : 0; wait > 0; wait--)
                            try { Directory.Move(away, gone); return; }
                            catch (IOException) when (wait > 1) { Thread.Sleep(20); }
                } };
                try { DuplicateFinder.Find(tree, scopes, opt, p, CancellationToken.None); }
                catch (ScanUnavailableException ex) { said = ex.Message; }
                Directory.Move(gone, away);
                check(said == ScanUnavailableException.ForPath(away).Message && p.CurrentFile == null && reads < 2 * each,
                    "a search whose drive is gone says so at once, and never that it found nothing");
            }

            // the drive does not answer, and the person presses Stop: while files are read, and while two are compared
            foreach (bool comparing in new[] { false, true })
            {
                var p = new DupProgress();
                using var stop = new CancellationTokenSource();
                using var waiting = new ManualResetEventSlim();
                using var held = comparing ? new StallFixtures.Unanswering(locked) : null;
                int first = 0;
                var opt = new DupOptions { MinSize = 1, Threads = 3, ProbeThreads = 3, ReadForTests = (_, _) =>
                {
                    if (Interlocked.Exchange(ref first, 1) != 0) return;
                    waiting.Set();
                    StallFixtures.Silent();
                } };
                var work = System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    if (comparing) DuplicateFinder.FilesEqual(locked, locked2, stop.Token);
                    else DuplicateFinder.Find(tree, scopes, opt, p, stop.Token);
                }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
                bool asked = comparing ? held.Asked(5000) : waiting.Wait(5000);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                stop.Cancel();
                bool ended = false;
                try { ended = work.Wait(15_000); }
                catch (AggregateException ex) { ended = ex.InnerException is OperationCanceledException; }
                check(asked && ended && clock.ElapsedMilliseconds < StallFixtures.Soon && p.Unread == 0,
                    $"Stop: {(comparing ? "comparing two copies" : "a search")} ends when the drive does not answer ({clock.ElapsedMilliseconds} ms)");
            }

            // a copy that is about to be removed: nothing happens to it
            using (var held = new StallFixtures.Unanswering(locked))
            using (var stop = new CancellationTokenSource())
            {
                var work = System.Threading.Tasks.Task.Factory.StartNew(() => new DuplicateFinder.CopyVerifier().Act(locked, locked2, data.Length,
                    DuplicateFinder.CopyAction.Delete, null, out _, stop: stop.Token), System.Threading.Tasks.TaskCreationOptions.LongRunning);
                bool asked = held.Asked(5000), stopped = false;
                stop.Cancel();
                try { work.Wait(15_000); }
                catch (AggregateException ex) { stopped = ex.InnerException is OperationCanceledException; }
                check(asked && stopped && File.Exists(locked2), "Stop: a copy whose other one does not answer is neither removed nor said to differ");
            }
        }

        static void CheckRemoving(string folder, Action<bool, string> check)
        {
            string places = Path.Combine(folder, "kept as it is"), mine = Path.Combine(folder, "mine");
            Directory.CreateDirectory(places);
            Directory.CreateDirectory(mine);
            string keep = Path.Combine(places, "library.dll"), copy = Path.Combine(mine, "library.dll");
            File.WriteAllText(keep, "same");
            File.WriteAllText(copy, "same");
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            int keeper = tree.FindByPath(keep), candidate = tree.FindByPath(copy);
            var verifier = new DuplicateFinder.CopyVerifier();
            using (var stop = new CancellationTokenSource())
            {
                stop.Cancel();
                int stopped = 0;
                foreach (var action in new[] { DuplicateFinder.CopyAction.Verify, DuplicateFinder.CopyAction.Delete, DuplicateFinder.CopyAction.HardLink })
                    try { verifier.Act(keep, copy, 4, action, tree, out _, keeper, candidate, stop.Token); }
                    catch (OperationCanceledException) { stopped++; }
                check(stopped == 3 && File.Exists(copy) && RawFiles.Identity(copy) != RawFiles.Identity(keep), "Stop leaves the copy being compared as it is");
            }
            // a folder SpaceTide never changes anything in, as Windows' own are
            var before = Core.IgnoredPaths.Current;
            Core.IgnoredPaths.Current = new Core.IgnoredPaths(new[] { places });
            try
            {
                check(!Core.Safety.CanDelete(tree, keeper, out _) && !verifier.Act(keep, copy, 4, DuplicateFinder.CopyAction.HardLink, tree, out _, keeper, candidate) &&
                      File.Exists(copy) && RawFiles.Identity(copy) != RawFiles.Identity(keep), "a copy is not made one file with a protected original");
                check(!verifier.Act(copy, keep, 4, DuplicateFinder.CopyAction.Delete, tree, out _, candidate, keeper) && File.Exists(keep), "a protected file is not removed as a copy");
                check(verifier.Act(keep, copy, 4, DuplicateFinder.CopyAction.Delete, tree, out _, keeper, candidate) && !File.Exists(copy) && File.ReadAllText(keep) == "same",
                    "a copy of a protected file can be removed, and the protected file stays");
            }
            finally { Core.IgnoredPaths.Current = before; }
        }

        static void CheckStreamWriters(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            if (!Core.VolumeInfo.ForPath(folder).IsNtfs) return;
            var verifier = new DuplicateFinder.CopyVerifier();
            string keep = Path.Combine(folder, "keep"), copy = Path.Combine(folder, "copy");

            FileStream Stream(string path, uint disposition, string name = ":notes")
            {
                var handle = Core.Native.CreateFileW(RawFiles.LongPath(path) + name, 0x40000000, Core.Native.FILE_SHARE_ALL,
                    IntPtr.Zero, disposition, 0, IntPtr.Zero);
                if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception();
                return new FileStream(handle, FileAccess.Write);
            }

            void Create(string path)
            {
                File.WriteAllBytes(path, new byte[] { 12, 34 });
                using var stream = Stream(path, 1);
                stream.WriteByte(56);
            }

            Create(keep);
            Create(copy);
            foreach (string path in new[] { keep, copy })
            {
                // The writer explicitly allows delete access. The ordinary data
                // stream can still be locked even while this stream is changing.
                using (var writer = Stream(path, Core.Native.OPEN_EXISTING))
                {
                    bool refused = !verifier.Verify(keep, copy, 2, out _) &&
                        !verifier.Act(keep, copy, 2, DuplicateFinder.CopyAction.Delete, null, out _) &&
                        !verifier.Act(keep, copy, 2, DuplicateFinder.CopyAction.HardLink, null, out _);
                    check(refused && File.Exists(copy) && RawFiles.Identity(copy) != RawFiles.Identity(keep),
                        "an open named-stream writer blocks verification, deletion and linking on " + Path.GetFileName(path));
                }
                check(verifier.Verify(keep, copy, 2, out _), "stream handles released after a writer on " + Path.GetFileName(path));
            }
            using (var edit = Stream(copy, Core.Native.OPEN_EXISTING)) edit.WriteByte(57);
            check(!verifier.Verify(keep, copy, 2, out _), "different bytes in equal-length named streams block verification");
            using (var edit = Stream(copy, Core.Native.OPEN_EXISTING)) edit.WriteByte(56);
            // Check both a short stream list and one that needs the general walk.
            for (int i = 0; i < 24; i++)
            {
                string name = ":more-" + i + "-長い名前-123456789";
                using (var a = Stream(keep, 1, name)) a.WriteByte((byte)i);
                using (var b = Stream(copy, 1, name)) b.WriteByte((byte)i);
                if (i != 0 && i != 23) continue;
                check(verifier.Verify(keep, copy, 2, out _), "matching stream lists at " + name);
                using (var writer = Stream(copy, Core.Native.OPEN_EXISTING, name))
                    check(!verifier.Verify(keep, copy, 2, out _), "a writer blocks verification at " + name);
                using (var edit = Stream(copy, Core.Native.OPEN_EXISTING, name)) edit.WriteByte(55);
                check(!verifier.Verify(keep, copy, 2, out _), "a different byte blocks verification at " + name);
                using (var edit = Stream(copy, Core.Native.OPEN_EXISTING, name)) edit.WriteByte((byte)i);
            }
            check(verifier.Act(keep, copy, 2, DuplicateFinder.CopyAction.Delete, null, out _) &&
                !File.Exists(copy) && File.Exists(keep), "matching named streams allow deletion of just the selected copy");
            File.Copy(keep, copy);
            check(verifier.Act(keep, copy, 2, DuplicateFinder.CopyAction.HardLink, null, out _) &&
                RawFiles.Identity(copy) == RawFiles.Identity(keep) && RawFiles.Identity(keep).HasValue,
                "matching named streams allow hard linking after the writers close");
        }

        static void CheckMatchIndex(Action<bool, string> check)
        {
            const int count = 8192;
            var keys = new DuplicateFinder.PassIndex(count);
            var found = new int[count];
            // Equal high and low halves deliberately collide. The two parent
            // numbers also have identical low bits, but denote different sizes.
            for (int round = 0; round < 3; round++)
            {
                keys.Reset();
                int distinct = round == 0 ? 1 : round == 1 ? 128 : 32;
                System.Threading.Tasks.Parallel.For(0, count, i =>
                {
                    int group = i % distinct;
                    uint tag = (uint)(group >> 1);
                    found[i] = keys.First(i, (group & 1) * count, ((ulong)tag << 32) | tag);
                });
                bool correct = found.Count(n => n == -1) == distinct;
                for (int i = 0; i < count; i++)
                {
                    int first = found[i];
                    correct &= first == -1 || (first >= 0 && first < count && found[first] == -1 && first % distinct == i % distinct);
                }
                check(correct, "parallel readers agree on one first file for each of " + distinct + " colliding keys");
            }
        }

        static void CheckInterleaved(string folder, Action<bool, string> check)
        {
            // Each folder contributes one member to each size. Later folders
            // have to return to earlier groups after the index has grown.
            const int sizes = 97;
            using var b = new Core.TreeBuilder(600, 16000, false);
            int root = b.AddNode(-1, folder, Core.NodeFlags.Directory);
            for (int pass = 0; pass < 5; pass++)
            {
                string leaf = "part" + pass;
                Directory.CreateDirectory(Path.Combine(folder, leaf));
                int dir = b.AddNode(root, leaf, pass == 0 ? Core.NodeFlags.Directory | Core.NodeFlags.Hidden : Core.NodeFlags.Directory);
                for (int i = 1; i <= sizes; i++)
                {
                    string name = i + ".bin";
                    var data = new byte[i];
                    if (pass == 3) data[i - 1] = 1;
                    File.WriteAllBytes(Path.Combine(folder, leaf, name), data);
                    int node = b.AddNode(dir, name, pass == 4 ? Core.NodeFlags.Hidden : Core.NodeFlags.None);
                    b.Size[node] = b.Alloc[node] = i;
                }
            }
            var tree = Core.FileTree.Build(b, root, folder);
            foreach (bool hidden in new[] { false, true })
            {
                var seen = new HashSet<int>();
                var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, IncludeHidden = hidden };
                opt.ReadForTests = (f, whole) => seen.Add(f.Node);
                var p = new DupProgress();
                var sets = DuplicateFinder.Find(tree, root, opt, p, CancellationToken.None);
                int expected = hidden ? 5 : 4;
                check(sets.Count == sizes && p.Candidates == sizes * expected && seen.Count == p.Candidates &&
                    p.Done == p.Candidates && p.BytesHashed == sizes * (sizes + 1) / 2 * expected &&
                    sets.Select((g, i) => g.Size == sizes - i && g.Files.Count == expected - 1 &&
                        g.Files.All(f => tree.Size[f.Node] == g.Size &&
                            Path.GetFileName(Path.GetDirectoryName(f.Path)) != "part3" &&
                            (hidden || Path.GetFileName(Path.GetDirectoryName(f.Path)) != "part4"))).All(ok => ok),
                    "interleaved size groups retain every eligible file and reject changed bytes, hidden files=" + hidden);
            }

            // Separate roots use file identities in addition to hashes. Even
            // concurrent readers must publish each extra copy exactly once.
            var firstForSize = new DupFile[sizes + 1];
            var delivered = new HashSet<int>();
            bool complete = true;
            var concurrent = new DupOptions { MinSize = 1, Threads = 8, ProbeThreads = 16 };
            concurrent.MatchFound = (first, copy, newSet) =>
            {
                int size = (int)tree.Size[first.Node];
                if (newSet)
                {
                    complete &= firstForSize[size] == null && delivered.Add(first.Node);
                    firstForSize[size] = first;
                }
                complete &= firstForSize[size] == first && tree.Size[copy.Node] == size && delivered.Add(copy.Node);
            };
            var roots = tree.Children(root).ToArray();
            var result = DuplicateFinder.Find(tree, roots, concurrent, new DupProgress(), CancellationToken.None);
            check(complete && roots.Length == 5 && result.Count == sizes && delivered.Count == sizes * 4 &&
                result.All(g => g.Files.Count == 4 && g.Files.All(f => delivered.Contains(f.Node)) &&
                    g.Files.Select(f => Path.GetFileName(Path.GetDirectoryName(f.Path))).SequenceEqual(new[] { "part0", "part1", "part2", "part4" })),
                "parallel searches across five folders publish each copy once and keep the final path order");
        }

        static void CheckReadOrder(Action<bool, string> check)
        {
            var work = Enumerable.Range(0, Core.ParallelSort.Min + 53).Select(i =>
                new DupFile { Path = "file" + i, Record = (i * 37) % 113 - 1 }).ToList();
            var expected = work.OrderBy(f => f.Record).ThenBy(f => f.Path, StringComparer.Ordinal).ToArray();
            var scratch = Enumerable.Repeat(-1, work.Count + 1).ToArray();
            DuplicateFinder.InReadingOrder(work, scratch);
            check(work.SequenceEqual(expected) && scratch[work.Count] == -1,
                "large equal-size batches keep record and path order when reusing a larger array");
        }

        static void CheckSetOrder(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            for (int i = 0; i < 200; i++)
                foreach (string copy in new[] { "a", "b" }) File.WriteAllText(Path.Combine(folder, $"{i * 37 % 200:000}{copy}"), $"{i:0000}");
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            check(Enumerable.Range(0, 5).All(_ => DuplicateFinder.Find(tree, tree.Root, new DupOptions { MinSize = 1, Threads = 8, ProbeThreads = 16 }, new DupProgress(), CancellationToken.None)
                .Select(set => Path.GetFileName(set.Files[0].Path)).SequenceEqual(Enumerable.Range(0, 200).Select(i => $"{i:000}a"))),
                "sets that free the same are in the order of their paths, whichever reader finishes first");
        }

        static void CheckSizes(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            int[] sizes = { 1536, 32768, 32769, 131072, 131073, (2 << 20) + 9, (4 << 20) + 17 };
            foreach (int size in sizes)
                foreach (string suffix in new[] { "a", "b", "c" })
                {
                    using var file = File.Create(Path.Combine(folder, size + suffix));
                    file.SetLength(size);
                    file.Position = size - 1;
                    file.WriteByte(suffix == "c" ? (byte)2 : (byte)1);
                }
            File.WriteAllText(Path.Combine(folder, "single"), "only one");
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, LocalSsd = true };
            var p = new DupProgress();
            var groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Select(g => g.Size).SequenceEqual(sizes.Reverse().Select(n => (long)n)) &&
                groups.All(g => g.Files.Count == 2 && g.Files.All(f => !f.Path.EndsWith("c", StringComparison.Ordinal))) &&
                p.Candidates == 3 * sizes.Length && p.Done == p.Candidates && p.Fraction == 1,
                "one SSD reader handles mixed sample and full reads at the 32 and 128 KiB boundaries");

            // The two smallest jobs cost 18 MiB each. The first one encountered
            // becomes a group last. Stop before any synthetic path is opened.
            using var b = new Core.TreeBuilder(34000, 512000, false);
            int root = b.AddNode(-1, folder, Core.NodeFlags.Directory);
            void Add(int n, int allocated = 0)
            {
                int node = b.AddNode(root, "item" + b.Count, Core.NodeFlags.None);
                b.Size[node] = n;
                b.Alloc[node] = allocated == 0 ? n : allocated;
            }
            // FileTree orders siblings by allocated bytes. Put the two 9 MiB files at opposite ends.
            Add(9 << 20, 12 << 20);
            for (int i = 0; i < 3; i++) Add(6 << 20);
            for (int i = 0; i < Core.ParallelSort.Min; i++)
            {
                Add((10 << 20) + i);
                Add((10 << 20) + i);
            }
            Add(9 << 20, 4 << 20);
            var index = Core.FileTree.Build(b, root, folder);
            int first = index.ChildList[index.ChildStart[root]];
            int last = index.ChildList[index.ChildStart[root] + index.ChildCount[root] - 1];
            check(index.Size[first] == 9 << 20 && index.Size[last] == 9 << 20,
                "the first size encountered becomes a candidate after the other equal-cost job");
            using var stop = new CancellationTokenSource();
            long started = 0;
            opt.ReadForTests = (f, whole) =>
            {
                started = f.Size;
                stop.Cancel();
                stop.Token.ThrowIfCancellationRequested();
            };
            bool canceled = false;
            try { DuplicateFinder.Find(index, root, opt, p, stop.Token); }
            catch (OperationCanceledException) { canceled = true; }
            check(canceled && started == index.Size[first] && p.Candidates == 2 * Core.ParallelSort.Min + 5 && p.Done == 0,
                "parallel size ordering preserves equal-cost jobs in scan order and honors cancellation before I/O");
        }

        static void CheckSpread(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            const int size = (2 << 20) + 7;
            for (int i = 0; i < 4; i++)
            {
                using var file = File.Create(Path.Combine(folder, i + ".bin"));
                file.SetLength(size);
                if (i < 2) continue;
                file.Position = i == 2 ? size / 2 : size / 4;
                file.WriteByte(1);
            }
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, LocalSsd = true, SkipReuse = true };
            var p = new DupProgress();
            var sets = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(sets.Count == 1 && sets[0].Files.Count == 2 &&
                sets[0].Files.All(f => Path.GetFileName(f.Path) == "0.bin" || Path.GetFileName(f.Path) == "1.bin") &&
                p.Done == 4 && p.Fraction == 1 && p.BytesHashed == 3L * size + 4 * 2 * DuplicateFinder.Probe,
                "the SSD sample rejects a different middle and a whole hash rejects a change outside the sample");
        }

        static void CheckSmallGroups(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            const long medium = (8 << 20) + 7, large = DuplicateFinder.MiddleProbeSize + 9;
            void Add(string name, long size, long offset = -1)
            {
                using var file = File.Create(Path.Combine(folder, name));
                file.SetLength(size);
                if (offset < 0) return;
                file.Position = offset;
                file.WriteByte(1);
            }
            Add("first", medium);
            Add("copy", medium);
            Add("middle", medium, medium / 2);
            Add("leading", medium, 12000);
            Add("trailing", medium, medium - 12000);
            Add("elsewhere", medium, medium / 5);
            Add("base", large);
            Add("early", large, large / 8);
            Add("late", large, large - large / 8);
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, LocalSsd = true, SkipReuse = true };
            var full = new List<string>();
            opt.ReadForTests = (file, whole) => { if (whole) full.Add(Path.GetFileName(file.Path)); };
            var p = new DupProgress();
            var groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Count == 1 && groups[0].Files.Select(f => Path.GetFileName(f.Path)).SequenceEqual(new[] { "copy", "first" }) &&
                full.Count == 3 && full.Contains("elsewhere") && !full.Contains("middle") &&
                p.Candidates == 9 && p.Done == 9 && p.Fraction == 1 &&
                p.BytesHashed == 3 * medium + 6 * (2 * DuplicateFinder.Probe + 4096) + 3 * 4 * DuplicateFinder.Probe,
                "SSD samples reject differences at the midpoint and outer eighths. A change elsewhere still fails the full comparison");
        }

        static void CheckInterior(string folder, Action<bool, string> check)
        {
            Directory.CreateDirectory(folder);
            const int size = 4 << 20;
            for (int i = 0; i < 8; i++)
            {
                using var f = File.Create(Path.Combine(folder, i + ".bin"));
                f.SetLength(size);
                if (i < 2) continue;
                f.Position = i == 2 ? size / 4 + 7 : i == 3 ? size * 3 / 4 + 17 : size - 20001;
                f.WriteByte((byte)i);
            }
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var opt = new DupOptions { MinSize = 1, Threads = 1, ProbeThreads = 1, LocalSsd = true };
            var p = new DupProgress();
            var full = new List<string>();
            opt.ReadForTests = (file, whole) => { if (whole) full.Add(Path.GetFileName(file.Path)); };
            var groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Count == 1 && groups[0].Files.Count == 2 && groups[0].Files.All(f => Path.GetFileName(f.Path) == "0.bin" ||
                Path.GetFileName(f.Path) == "1.bin") && full.Count == 6 && !full.Contains("2.bin") && !full.Contains("3.bin") &&
                p.Done == 8 && p.Fraction == 1 && p.BytesHashed == 6L * size + 8 * (3 * DuplicateFinder.Probe + 8192),
                "SSD quarter samples eliminate two files and every matching sample still needs a full read");
            full.Clear();
            opt.LocalSsd = false;
            groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Count == 1 && groups[0].Files.Count == 2 && full.Count == 8 && p.Done == 8 && p.Fraction == 1,
                "other media find the same pair without adding random reads");

            opt.LocalSsd = true;
            opt.ReadForTests = null;
            groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Count == 1 && groups[0].Files.Count == 2 && p.Done == 8 && p.Fraction == 1 &&
                p.BytesHashed + p.Reused * size == 6L * size + 8 * (3 * DuplicateFinder.Probe + 8192),
                $"repeat search accounts for every hash ({p.Reused} journal-validated hits)");
            string changed = Path.Combine(folder, "1.bin");
            DateTime when = File.GetLastWriteTimeUtc(changed);
            // Change a byte outside every sampled range and restore the visible timestamp.
            using (var file = File.OpenWrite(changed))
            {
                file.Position = size / 8;
                file.WriteByte(42);
            }
            File.SetLastWriteTimeUtc(changed, when);
            groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
            check(groups.Count == 0 && p.BytesHashed >= size && p.Fraction == 1,
                "a same-size edit with the old timestamp invalidates a cached whole hash");
            using (var writer = new FileStream(changed, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                writer.Position = size / 8;
                writer.WriteByte(0);
                writer.Flush();
                groups = DuplicateFinder.Find(tree, tree.Root, opt, p, CancellationToken.None);
                check(groups.Count == 1 && groups[0].Files.Count == 2 && p.BytesHashed >= size,
                    "an open writer makes duplicate search read the current data");
            }
        }
    }
}
