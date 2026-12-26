using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Organize;

namespace Spacetide.Cli
{
    /// <summary>The Copy / Move page's engine on real files: every size class, every choice for a taken name, a drive
    /// that gives back other bytes than it was sent, Stop, and moves - within the drive and as to another one.</summary>
    internal static unsafe class CopyFixtures
    {
        const int Mid = 3 * (1 << 20) + 5, Large = 33 * (1 << 20) + 7;

        internal static void Run(string root, Action<bool, string> check)
        {
            Directory.CreateDirectory(root);
            try
            {
                string volume = VolumeInfo.GetVolumeRoot(root);
                var disk = VolumeInfo.Query(volume);
                uint lane = unchecked((uint)Guid.NewGuid().GetHashCode());
                int first = CopyRun.TreeWorkers(lane, 8, out var a);
                using (a)
                {
                    int second = CopyRun.TreeWorkers(lane, 8, out var b);
                    using (b)
                    {
                        int third = CopyRun.TreeWorkers(lane, 8, out var c);
                        int separate = CopyRun.TreeWorkers(lane + 1, 8, out var other);
                        using (c)
                        using (other)
                            check(first == 8 && second == 3 && third == 1 && separate == 8,
                                "simultaneous small-file trees share workers only on the same volume");
                    }
                }
                int fresh = CopyRun.TreeWorkers(lane, 8, out var released);
                using (released) check(fresh == 8, "when concurrent copies finish the next tree gets all its workers");
                AlreadyGoing(root, check);
                var longReads = new CopyPlan { Bytes = 96L << 20, LargeBytes = 64L << 20 };
                check(CopyRun.ParallelDiskMove(longReads, true) && !CopyRun.ParallelDiskMove(longReads, false),
                    "a mixed disk move overlaps short checks only with read-back enabled");
                longReads.Bytes = 128L << 20;
                check(!CopyRun.ParallelDiskMove(longReads, true), "ordinary files keep their reader limit at half the bytes");
                var sourceDisk = new VolumeInfo { Root = @"D:\", Kind = DriveKind.Fixed, FileSystem = "NTFS",
                    SeekPenalty = true, BusType = "SATA" };
                check(CopyRun.MixedDiskSource(sourceDisk, @"E:\") && !CopyRun.MixedDiskSource(sourceDisk, @"d:\"),
                    "only a separate disk can feed the mixed NVMe write path");
                sourceDisk.SeekPenalty = null;
                check(!CopyRun.MixedDiskSource(sourceDisk, @"E:\"), "unknown source speed keeps normal scheduling");
                sourceDisk.SeekPenalty = true;
                sourceDisk.BusType = "USB";
                check(!CopyRun.MixedDiskSource(sourceDisk, @"E:\"), "a fixed USB disk keeps its reader limit");
                sourceDisk.BusType = "SATA";
                sourceDisk.Kind = DriveKind.Removable;
                check(!CopyRun.MixedDiskSource(sourceDisk, @"E:\"), "removable sources keep their reader limit");
                sourceDisk.Kind = DriveKind.Fixed;
                sourceDisk.FileSystem = "exFAT";
                check(!CopyRun.MixedDiskSource(sourceDisk, @"E:\"), "other filesystems keep normal scheduling");
                var mixed = new CopyPlan { Files = 1024, Bytes = 16L << 20, TinyFiles = 16 };
                check(CopyRun.DirectTinyFiles(mixed, 4096, 512) && !CopyRun.DirectTinyFiles(mixed, 65536, 512) &&
                    !CopyRun.DirectTinyFiles(mixed, 4096, 3584) && !CopyRun.DirectTinyFiles(mixed, 0, 512),
                    "only a known cluster size and covered record threshold can select direct tiny writes");
                mixed.TinyFiles++;
                mixed.LargeBytes = 1L << 30;
                mixed.LargeFiles = 1;
                mixed.Bytes += mixed.LargeBytes;
                check(!CopyRun.DirectTinyFiles(mixed, 4096, 512),
                    "one large file cannot hide the allocation cost of many tiny files");
                mixed.Files = 129;
                check(!CopyRun.DirectTinyFiles(mixed, 4096, 512), "a mixed batch keeps the same allocation cap");
                mixed.TinyFiles = 16;
                check(CopyRun.DirectTinyFiles(mixed, 4096, 512), "a full batch alongside a large file can use direct writes");
                mixed.Files--;
                check(!CopyRun.DirectTinyFiles(mixed, 4096, 512), "large files do not count toward the ordinary batch");
                mixed.Files = 10;
                mixed.TinyFiles = 1;
                check(!CopyRun.DirectTinyFiles(mixed, 4096, 512), "a short selection keeps its resident files");
                var expected = new System.Text.StringBuilder(1024);
                check(Native.GetVolumePathNameW(root, expected, expected.Capacity) &&
                    string.Equals(expected.ToString(), volume, StringComparison.OrdinalIgnoreCase),
                    "the transfer folder resolves to the same volume as the Windows mount lookup");
                check(!VolumeInfo.OnLetterVolume(Path.Combine(root, "missing")) &&
                    !VolumeInfo.OnLetterVolume(Path.Combine(root, "..")) && !VolumeInfo.OnLetterVolume(@"\\server\share\dir") &&
                    !VolumeInfo.OnLetterVolume(@"\\?\C:\folder") && !VolumeInfo.OnLetterVolume("relative"),
                    "uncertain volume paths require the full Windows mount lookup");
                if (VolumeInfo.IsLetterRoot(volume) && disk.Kind == DriveKind.Fixed && disk.FileSystem.Length != 0)
                {
                    var fs = new System.Text.StringBuilder(261);
                    check(VolumeInfo.TryFileSystem(root, volume, fs) && fs.ToString() == disk.FileSystem,
                        "the selected directory identifies the same file system as the drive");
                    check(!VolumeInfo.TryFileSystem(root, disk.Letter == 'C' ? @"D:\" : @"C:\", fs) &&
                        !VolumeInfo.TryFileSystem(Path.Combine(root, "missing"), volume, fs),
                        "an unrelated drive or a missing directory cannot supply storage hints");
                }
                string settings = Path.Combine(root, "transfer-options.ini");
                check(UI.Settings.OnDisk(settings) == null, "first transfer without preferences can use defaults");
                File.WriteAllText(settings, "IgnoredPaths=Sample\r\nPasteVerify=True\r\n");
                bool blocked = false;
                using (File.Open(settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    try { UI.Settings.OnDisk(settings); }
                    catch (IOException) { blocked = true; }
                }
                var options = UI.Settings.OnDisk(settings);
                check(blocked && options["IgnoredPaths"] == "Sample" && options["PasteVerify"] == "True",
                    "a locked settings file cannot silently disable exclusions or verification");
                check(UI.Settings.ReadPasteJobs(options) == 0, "Explorer transfers on the same physical drive queue by default");
                options["PasteJobs"] = "-1";
                check(UI.Settings.ReadPasteJobs(options) == UI.Settings.ParallelTransfers, "a saved Parallel choice starts every transfer at once");
                options["PasteJobs"] = "2";
                check(UI.Settings.ReadPasteJobs(options) == 2, "Explorer transfers have a separate job limit");
                options["PasteJobs"] = "-2";
                check(UI.Settings.ReadPasteJobs(options) == 0, "invalid job limits use Auto");
                CheckPasteQueue(root, check);
                PasteIntoOwnFolder(root, check);
                SpeedOfLastSeconds(check);
                SpeedGraph(check);
                check(UI.Settings.ReadCopyThreads(options) == 0, "existing preferences use automatic copy concurrency");
                check(UI.Settings.ReadHashAlgorithm(options) == HashChoice.Auto, "existing preferences use automatic hashing");
                options["HashAlgorithm"] = "unknown";
                check(UI.Settings.ReadHashAlgorithm(options) == HashChoice.Auto, "unknown hashing preference falls back to Auto");
                Acceleration(check);
                foreach (var choice in new[] { HashChoice.XXH64, HashChoice.XXH3, HashChoice.ChainHash })
                {
                    options["HashAlgorithm"] = choice.ToString();
                    check(UI.Settings.ReadHashAlgorithm(options) == choice, "read hash preference " + choice);
                    if (ContentHash.Resolve(choice) == choice) Hashes(choice, check);
                }
                check(ContentHash.Resolve(HashChoice.Auto) != HashChoice.Auto, "automatic hashing selects an available implementation");
                check(ContentHash.Resolve(HashChoice.Auto, 1023) == HashChoice.XXH64 &&
                      ContentHash.Resolve(HashChoice.Auto, 1024) == ContentHash.Resolve(HashChoice.XXH3) &&
                      ContentHash.Resolve(HashChoice.Auto, 1048576) == ContentHash.Resolve(HashChoice.XXH3) &&
                      ContentHash.Resolve(HashChoice.Auto, 1048577) == ContentHash.Resolve(HashChoice.ChainHash),
                      "automatic hashing follows the measured size thresholds and processor support");
                Hashes(HashChoice.Auto, check);
                CompareBytes(check);
                foreach (int threads in new[] { 1, 2, 4, 8, 16, 24, 32 })
                {
                    options["CopyThreads"] = threads.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    check(UI.Settings.ReadCopyThreads(options) == threads, "read copy limit " + threads);
                }
                foreach (string invalid in new[] { "-1", "0", "3", "64", "4294967296", "invalid" })
                {
                    options["CopyThreads"] = invalid;
                    check(UI.Settings.ReadCopyThreads(options) == 0, "invalid copy limit falls back to Auto " + invalid);
                }
                File.Delete(settings);
                Tests(root, check);
                FolderMoves(root, check);
                LongNames(root, check);
                ReviewNames(Path.Combine(root, "review"), check);
                StallFixtures.Run(Path.Combine(root, "stall"), check);
                RecentFolders(Path.Combine(root, "folder-dates"), check);
                History(root, check);
                if (disk.Kind == DriveKind.Fixed && disk.IsNtfs) TransferUndo(Path.Combine(root, "undo-transfers"), check);
#if !NATIVE_PASTE
                CheckBenchmark(root, check);
#endif
            }
            finally
            {
                CopyRun.AfterWriteForTests = null;
                CopyPlan.OtherDriveForTests = false;
            }
        }

        static void CheckPasteQueue(string root, Action<bool, string> check)
        {
            // Letters with no drive behind them keep lanes of their own; letters on one physical disk share one.
            var absent = Enumerable.Range('A', 26).Select(c => (char)c).Where(c => Native.GetDriveTypeW(c + @":\") == 1).Take(2).ToArray();
            check(PasteQueue.Lane(@"e:\one") == PasteQueue.Lane(@"E:\two") &&
                (absent.Length < 2 || PasteQueue.Lane(absent[0] + @":\one") != PasteQueue.Lane(absent[1] + @":\two")) &&
                PasteQueue.Lane(@"\\server\share") != PasteQueue.Lane(@"C:\one") &&
                PasteQueue.Lane(@"\\server\share") == PasteQueue.Lane(@"\\SERVER\other\folder"), "queue groups drives without case or folder bias");
            string server = PasteQueue.Lane(@"\\server\share");
            check(server != PasteQueue.Lane(@"\\other\share") && server == PasteQueue.Lane(@"\\server") && server == PasteQueue.Lane(@"\\?\UNC\Server\share\folder") &&
                PasteQueue.Lane(@"\\?\C:\one") == PasteQueue.Lane(@"C:\one") &&
                server == PasteQueue.Mapped(@"\Device\LanmanRedirector\;Z:000000000001f3a2\Server\share") &&
                server == PasteQueue.Mapped(@"\Device\Mup\;LanmanRedirector\;Z:000000000001f3a2\server\share") &&
                PasteQueue.Mapped("") == PasteQueue.Mapped(@"\Device\Odd") && server != PasteQueue.Mapped(""),
                "each server has a turn of its own, by its share or by a letter mapped to it: one that does not answer holds up no other");
            var fixedLetters = Enumerable.Range('C', 24).Select(c => (char)c).Where(c => Native.GetDriveTypeW(c + @":\") == 3).ToArray();
            check(fixedLetters.All(c => PasteQueue.Lane(c + @":\").StartsWith("Disk", StringComparison.Ordinal) ||
                    PasteQueue.Lane(c + @":\") == "Drive" + c),
                "each fixed drive queues by its physical disk, or by its letter where it has no single disk");
            CheckQueuedMove(root, 1, check);
            CheckQueueOrder(root, check);
            System.Threading.Tasks.Task.Run(() =>
            {
                using var stalled = new PasteQueue(new[] { @"\\server\share\one" }, @"\\server\other", 0);
                stalled.Enter(new[] { @"\\server\share\one" }, @"\\server\other", false, CancellationToken.None);
                bool same = true, apart = false;
                var others = new Thread(() =>
                {
                    using (var queue = new PasteQueue(new[] { @"\\server\share\two" }, @"\\server\share", 0)) same = queue.TryEnter(0);
                    using (var queue = new PasteQueue(new[] { @"\\nas\share\two" }, @"\\nas\share", 0)) apart = queue.TryEnter(0);
                });
                others.Start();
                others.Join();
                check(!same && apart, "a paste with one server waits for another with it, and not for one with another server");
            }).GetAwaiter().GetResult();
            CheckQueuedNewFolder(root, check);
            // WaitAll needs the same worker thread as a transfer. The fixture host runs on the UI thread.
            System.Threading.Tasks.Task.Run(() => CheckQueuedMove(root, 0, check)).GetAwaiter().GetResult();
        }

        // A paste into the folder the items are in, one way every time: a copy of each beside it under a numbered
        // name, a folder as a file, never one that is there; a cut of items already there changes nothing.
        static void PasteIntoOwnFolder(string root, Action<bool, string> check)
        {
            string here = Directory.CreateDirectory(Path.Combine(root, "own folder")).FullName;
            string note = Path.Combine(here, "notes.txt"), album = Path.Combine(here, "Album"), version = Path.Combine(here, "v1.5.0");
            File.WriteAllText(note, "keep me");
            Directory.CreateDirectory(Path.Combine(album, "Inside"));
            File.WriteAllText(Path.Combine(album, "one.jpg"), "one");
            File.WriteAllText(Path.Combine(album, "Inside", "two.jpg"), "two");
            Directory.CreateDirectory(version);
            check(CopyPlan.CopyName(here, "notes.txt", false) == "notes (2).txt" && CopyPlan.CopyName(here, "Album", true) == "Album (2)" &&
                CopyPlan.CopyName(here, "v1.5.0", true) == "v1.5.0 (2)", "a copy beside its original is named name (2), a folder after its whole name");
            CopyResult Paste()
            {
                var plan = CopyPlan.Make(new[] { note, album }, here, CopyClash.Review, 4, default, duplicateInPlace: true);
                if (plan.Replaced == 0) plan.Clash = CopyClash.Skip;
                return CopyRun.Run(plan, new CopyOptions(), default);
            }
            var first = Paste();
            bool Twin(string name, string folder) => File.ReadAllText(Path.Combine(here, name)) == "keep me" &&
                File.ReadAllText(Path.Combine(here, folder, "one.jpg")) == "one" && File.ReadAllText(Path.Combine(here, folder, "Inside", "two.jpg")) == "two";
            check(first.Failed == 0 && Twin("notes.txt", "Album") && Twin("notes (2).txt", "Album (2)"),
                "a file and a folder copied into their own folder each get a copy beside them, the originals untouched");
            string nextNote = CopyPlan.CopyName(here, "notes.txt", false), nextAlbum = CopyPlan.CopyName(here, "Album", true);
            var second = Paste();
            check(second.Failed == 0 && nextNote == "notes (3).txt" && nextAlbum == "Album (3)" && Twin(nextNote, nextAlbum) && Twin("notes (2).txt", "Album (2)"),
                "pasted again, the next free number, the name the question said, and no copy is replaced");
            bool refused = false;
            try { CopyPlan.Make(new[] { album }, here, CopyClash.Skip, 4, default); }
            catch (IOException) { refused = true; }
            check(refused, "outside a paste, a folder copied onto itself is still refused");

            string other = Directory.CreateDirectory(Path.Combine(root, "other folder")).FullName, away = Path.Combine(other, "away.txt");
            File.WriteAllText(away, "away");
            check(CopyPlan.Elsewhere(new[] { note, album }, here).Length == 0 &&
                CopyPlan.Elsewhere(new[] { note, album }, here.ToUpperInvariant() + "\\").Length == 0 &&
                CopyPlan.Elsewhere(new[] { note, away, album }, here).SequenceEqual(new[] { away }) &&
                CopyPlan.Elsewhere(new[] { away }, here).SequenceEqual(new[] { away }),
                "a cut pasted into its own folder leaves those items as they are and moves only the others");
        }

        // Three transfers share a drive for a minute at 10 MB/s each; two stop, and this one goes at 100 MB/s. Within
        // moments the speed and the time left shown say so, where the average of the whole run would still be creeping.
        // A paste of items another transfer is taking to the same folder adds none of them; of some, only the rest; once
        // that transfer has ended, the same paste is an ordinary one (OnTheirWay). The paths need not exist.
        static void AlreadyGoing(string root, Action<bool, string> check)
        {
            string from = Path.Combine(Path.GetFullPath(root), "going", "from"), into = Path.Combine(Path.GetFullPath(root), "going", "to");
            string a = Path.Combine(from, "a.mov"), b = Path.Combine(from, "b"), c = Path.Combine(from, "c.txt");
            string beside = Path.Combine(into, "d.txt");
            string[] pair = { a, b };
            int self = System.Diagnostics.Process.GetCurrentProcess().Id;
            check(OnTheirWay.Rest(pair, into, out var nobody) == pair && nobody.Program == 0,
                "a paste while no transfer is under way keeps all its items");
            using (var going = OnTheirWay.Publish(pair, into))
            {
                var none = OnTheirWay.Rest(new[] { a.ToUpperInvariant(), b + "\\" }, @"\\?\" + into + "\\", out var by);
                check(going != null && none.Length == 0 && by.Program == self,
                    "a paste of items another transfer is taking to the same folder adds nothing, whatever the case or form of the paths");
                var rest = OnTheirWay.Rest(new[] { a, c, b }, into, out var some);
                check(rest.Length == 1 && rest[0] == c && some.Program == self, "with one more item, only that one is left");
                check(OnTheirWay.Rest(pair, Path.Combine(into, "else"), out var other) == pair && other.Program == 0,
                    "the same items pasted into another folder are all copied");
                using (var copy = OnTheirWay.Publish(new[] { beside, c }, into))
                {
                    var two = OnTheirWay.Rest(new[] { a, b, c, beside }, into, out var most);
                    check(copy != null && two.Length == 1 && two[0] == beside && most.Program == self,
                        "items taken by two transfers are left out, but one pasted into its own folder is copied beside itself again");
                }
            }
            check(OnTheirWay.Rest(pair, into, out var after) == pair && after.Program == 0,
                "once that transfer has ended, the same paste is an ordinary one");
        }

        static void SpeedOfLastSeconds(Action<bool, string> check)
        {
            var recent = new UI.CopyStatus.Recent();
            var eta = new UI.ProgressEstimate(window: 10);
            const long total = 6000L << 20;
            double seconds = 0, rate = 0;
            long bytes = 0;
            string left = "";
            void Run(double until, long perSecond)
            {
                for (; seconds < until; seconds += 0.15)
                {
                    bytes += (long)(perSecond * 0.15);
                    rate = recent.Rate(1, seconds + 0.15, bytes, 0).Bytes;
                    left = eta.Sample(bytes / (double)total, seconds + 0.15, phase: "Copying");
                }
            }
            Run(60, 10L << 20);
            check(Math.Abs(rate - (10 << 20)) < 1 << 20, "a steady transfer shows its speed");
            Run(66, 100L << 20);
            check(rate > 95.0 * (1 << 20) && bytes / seconds < 20.0 * (1 << 20),
                $"five seconds after it speeds up, it shows the new speed ({rate / (1 << 20):0} MB/s, where the whole run's average is {bytes / seconds / (1 << 20):0})");
            Run(72, 100L << 20);
            check(left.EndsWith(" s left", StringComparison.Ordinal),
                $"and ten seconds after, the time left of that speed ({left}), not of the minute before");
        }

        // The copy windows' speed graph is the last minute of copying while it copies, and all of it once it is done: what
        // there is fills its width from the first reading, after a minute it scrolls. Its readings fall into slots fixed in
        // time, so it moves along without changing shape, and its top is a round speed at or above the highest in view.
        static void SpeedGraph(Action<bool, string> check)
        {
            double mb = Format.DecimalUnits ? 1e6 : 1 << 20;
            string Speed(int megabytes) => megabytes.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) + " MB/s";
            var graph = new UI.TransferSpeed();
            var points = new float[UI.TransferSpeed.Values];
            float Value(int i) => points[2 * i + 1];
            graph.Add(0.1, 0);
            check(graph.Read(points) == 0 && graph.TopText == "", "the speed graph begins with the first speed known, not the zero before it");
            graph.Add(0.25, 95 * mb);
            check(graph.Read(points) == 1 && points[0] == 0 && Math.Abs(Value(0) - 0.95f) < 0.001f && graph.Top == 100 * mb &&
                graph.Lines == 4 && graph.LineText(0) == "0" && graph.LineText(1) == Speed(25) && graph.LineText(2) == Speed(50) &&
                graph.TopText == Speed(100) && Math.Abs(graph.Peak - 95 * mb) < 1,
                "from its first reading the speed graph is filled from edge to edge, 95 MB/s under lines at 25, 50, 75 and 100 MB/s");
            for (double t = 0.4; t < 6; t += 0.15) graph.Add(t, (t < 3 ? 100 : 50) * mb);
            int n = graph.Read(points);
            int turn = Enumerable.Range(0, n).First(i => Value(i) < 0.75f);
            check(n == 16 && Value(0) > 0.95f && Value(n - 1) == 0.5f && points[2 * turn] > 0.4f && points[2 * turn] < 0.55f &&
                Enumerable.Range(1, n - 1).All(i => points[2 * i] > points[2 * i - 2]),
                $"during the first minute it spreads what there is over its width: the faster first half on the left, now on the right ({n} points, slower from {points[2 * turn]:0.00})");
            var before = (float[])points.Clone();
            graph.Add(6.02, 50 * mb);
            graph.Read(points);
            check(Enumerable.Range(0, n).All(i => Value(i) == before[2 * i + 1]), "a reading in the slot of the one before changes no point but that slot's");
            for (double t = 6; t < 40; t += 0.15) graph.Add(t, 100 * mb);
            for (double t = 40; t < 90; t += 0.15) graph.Add(t, 50 * mb);
            n = graph.Read(points);
            int faster = Enumerable.Range(0, n).Count(i => Value(i) > 0.9f);
            check(n == UI.TransferSpeed.Points && faster > n / 8 && faster < n / 4 && Value(0) > 0.9f && Value(n - 1) < 0.55f,
                $"after a minute and a half it shows the last minute: 10 s of the faster stretch on the left ({faster} of {n} points)");
            var markAt = new float[8];
            var marks = new string[8];
            int m = graph.Marks(markAt, marks);
            check(m == 4 && string.Join(" ", marks, 0, m) == "0:30 0:45 1:00 1:15" && Math.Abs(markAt[0] - (30 - graph.From) / 60) < 0.001 &&
                Math.Abs(graph.To - graph.From - 60) < 0.01,
                $"along its bottom the last minute is marked every 15 s of copying ({string.Join(" ", marks, 0, m)})");
            n = graph.Read(points, whole: true);
            turn = Enumerable.Range(n / 4, n - n / 4).First(i => Value(i) < 0.75f);
            check(n > 100 && n <= UI.TransferSpeed.Points && points[0] == 0 && Value(0) > 0.95f && Value(n - 1) == 0.5f &&
                Math.Abs(points[2 * turn] - (40 - 0.25) / (89.95 - 0.25)) < 0.02,
                $"once it is done the graph shows all of it: the faster first 40 s of 90 on the left ({n} points, slower from {points[2 * turn]:0.00})");
            m = graph.Marks(markAt, marks);
            check(m == 2 && string.Join(" ", marks, 0, m) == "0:30 1:00" && graph.Axes().EndsWith("\n" + ((int)Math.Round(markAt[0] * 1000)) + " 0:30\t" +
                ((int)Math.Round(markAt[1] * 1000)) + " 1:00", StringComparison.Ordinal) &&
                graph.Axes().StartsWith("0\t" + Speed(25) + "\t" + Speed(50) + "\t" + Speed(75) + "\t" + Speed(100) + "\n", StringComparison.Ordinal),
                $"all of it is marked every 30 s, and the helper's window is told the lines and the marks in one text ({graph.Axes().Replace("\t", " | ").Replace("\n", " / ")})");
            graph.Add(120, 50 * mb);
            graph.Read(points);
            check(Enumerable.Range(0, UI.TransferSpeed.Points).All(i => Value(i) == 1) && graph.Top == 50 * mb &&
                graph.Lines == 5 && graph.LineText(1) == Speed(10) && graph.TopText == Speed(50),
                "once the faster stretch has left the view, its lines are round speeds over what is in view: 10 to 50 MB/s over 50");
            graph.Add(119, 200 * mb);
            graph.Add(double.NaN, 200 * mb);
            graph.Add(121, double.PositiveInfinity);
            graph.Read(points);
            check(Math.Abs(graph.Peak - 50 * mb) < 1, "readings out of order or not numbers are left out");
            var fast = new UI.TransferSpeed();
            fast.Add(1, 3.86 * mb * (Format.DecimalUnits ? 1000 : 1024));
            fast.Read(points);
            check(fast.Lines == 4 && fast.TopText == 4.ToString(System.Globalization.CultureInfo.CurrentCulture) + " GB/s" &&
                fast.LineText(2) == 2.ToString(System.Globalization.CultureInfo.CurrentCulture) + " GB/s",
                $"3.86 GB/s is drawn under lines at 1, 2, 3 and 4 GB/s ({fast.LineText(1)} to {fast.TopText})");
            var even = new UI.TransferSpeed();
            even.Add(1, 202 * mb);
            even.Read(points);
            check(even.Lines == 5 && even.LineText(1) == Speed(50) && even.TopText == Speed(250),
                $"202 MB/s is drawn under lines at 50 to 250 MB/s, not under a top of 300 ({even.LineText(1)} to {even.TopText})");
            var round = new UI.TransferSpeed();
            round.Add(1, 999 * mb);
            round.Read(points);
            check(round.Lines == 4 && round.LineText(1) == (Format.DecimalUnits ? 0.25.ToString(System.Globalization.CultureInfo.CurrentCulture) + " GB/s" : Speed(250)),
                $"a top of 1000 MB/s is said in GB/s where sizes are counted in thousands ({round.LineText(1)} to {round.TopText})");
        }

        static void CheckQueueOrder(string root, Action<bool, string> check)
        {
            var picked = new[] { Path.Combine(root, "queue-order.txt") };
            File.WriteAllText(picked[0], "first");
            var first = new PasteQueue(picked, root, 1);
            first.Enter(picked, root, false, CancellationToken.None);
            using var cancel = new CancellationTokenSource(10000);
            var order = new System.Collections.Concurrent.ConcurrentQueue<int>();
            var workers = new Thread[3];
            bool queued = true;
            for (int i = 0; i < workers.Length; i++)
            {
                int n = i;
                var next = new PasteQueue(picked, root, 1);
                workers[i] = new Thread(() =>
                {
                    try
                    {
                        next.Enter(picked, root, false, cancel.Token);
                        order.Enqueue(n);
                        Thread.Sleep(20);   // (holds its turn as a transfer does)
                    }
                    catch (OperationCanceledException) { }
                    finally { next.Dispose(); }
                });
                workers[i].Start();
                queued &= SpinWait.SpinUntil(() => next.Waiting, 2000);
                Thread.Sleep(60);   // (each one is waiting before the next arrives)
            }
            first.Dispose();
            foreach (var worker in workers) worker.Join();
            check(queued && order.SequenceEqual(new[] { 0, 1, 2 }),
                "queued transfers on one drive start in the order they were pasted: " + string.Join(", ", order));
            File.Delete(picked[0]);
        }

        // A transfer can wait for its turn before its folder exists: a file manager's own copy command may name
        // a folder that the transfer is to make.
        static void CheckQueuedNewFolder(string root, Action<bool, string> check)
        {
            var picked = new[] { Path.Combine(root, "queue-new.txt") };
            File.WriteAllText(picked[0], "first");
            string target = Path.Combine(root, "queue-new-folder");
            var first = new PasteQueue(picked, root, 1);
            first.Enter(picked, root, false, CancellationToken.None);
            using var cancel = new CancellationTokenSource(10000);
            var next = new PasteQueue(picked, target, 1);
            Exception error = null;
            bool entered = false;
            var worker = new Thread(() =>
            {
                try
                {
                    next.Enter(picked, target, false, cancel.Token);
                    entered = true;
                }
                catch (Exception ex) { error = ex; }
                finally { next.Dispose(); }
            });
            worker.Start();
            bool queued = SpinWait.SpinUntil(() => next.Waiting, 2000);
            first.Dispose();
            worker.Join();
            check(queued && entered && error == null && !Directory.Exists(target),
                "a transfer to a folder that is yet to be made waits for its turn like any other" + (error == null ? "" : ": " + error.Message));
            File.Delete(picked[0]);
        }

        static void CheckQueuedMove(string root, int limit, Action<bool, string> check)
        {
            var picked = new[] { Path.Combine(root, "queue.txt") };
            File.WriteAllText(picked[0], "first");
            // Auto must use the same drive reservation for one drive and for several.
            // Only the letter of this additional source participates in scheduling.
            string extra = PasteQueue.Lane(root) == PasteQueue.Lane(@"A:\source") ? @"B:\source" : @"A:\source";
            var active = limit == 0 ? new[] { extra } : picked;
            using var first = new PasteQueue(active, root, limit);
            first.Enter(active, root, false, CancellationToken.None);
            using var cancel = new CancellationTokenSource(5000);
            var other = new PasteQueue(picked, root, limit);
            Exception error = null;
            var worker = new Thread(() =>
            {
                try { other.Enter(picked, root, true, cancel.Token); }
                catch (Exception ex) { error = ex; }
                finally { other.Dispose(); }
            });
            worker.Start();
            try
            {
                bool queued = SpinWait.SpinUntil(() => other.Waiting, 2000);
                check(queued, limit == 0 ? "a single-drive job waits for a transfer using that drive and another" :
                    "a second job waits without taking the active job's slot");
                if (queued)
                {
                    File.Move(picked[0], picked[0] + ".saved");
                    File.WriteAllText(picked[0], "replacement");
                    other.StartNow = true;
                }
            }
            finally { worker.Join(); }
            check(error is IOException && File.ReadAllText(picked[0]) == "replacement",
                "starting a queued move early refuses a different original");
            File.Delete(picked[0]);
            File.Delete(picked[0] + ".saved");
        }

        static void Acceleration(Action<bool, string> check)
        {
#if NATIVE_PASTE
            int width = ContentHash.Hardware.Width;
#else
            int width = NativeAcceleration.Width;
            if (NativeAcceleration.Expected)
            {
                foreach (string name in new[] { "HashWidth", "ParseMftFiles", "SearchNames", "SearchPatterns", "SelectNames",
                    "Xxh3Avx2", "Xxh3Avx512", "PrepareChain", "Chain512", "PasteEqual512" })
                    check(NativeAcceleration.HasExport(name), "the pinned native library provides " + name);
            }
#endif
            check((width == 0 || width == 256 || width == 512) &&
                (ContentHash.Resolve(HashChoice.XXH3) == HashChoice.XXH3) == (width >= 256) &&
                (ContentHash.Resolve(HashChoice.ChainHash) == HashChoice.ChainHash) == (width >= 512),
                "duplicate hashing selects the algorithms supported by the hardware probe");
        }

        static void CompareBytes(Action<bool, string> check)
        {
#if NATIVE_PASTE
            bool wide = ContentHash.Hardware.Width >= 512;
            const int threshold = 256;
#else
            bool wide = NativeAcceleration.Width >= 512;
            const int threshold = 4096;
#endif
            bool dispatch = true;
            var left = new byte[(1 << 20) + 64];
            var right = new byte[left.Length];
            bool equal = true, different = true;
            fixed (byte* a = left, b = right)
            {
                for (int i = 0; i <= 1 << 20; i++) a[i + 1] = b[i + 17] = (byte)(31 * i);
                foreach (int n in new[] { 0, 1, 255, 256, 4095, 4096, 4097, 4351, 4352, 1048577 })
                {
                    CopyNative.UsedWideCompare = false;
                    equal &= CopyNative.Same(a + 1, b + 17, n);
                    dispatch &= CopyNative.UsedWideCompare == (wide && n >= threshold);
                    if (n == 0) continue;
                    foreach (int at in new[] { 0, n / 2, n - 1 })
                    {
                        b[17 + at] ^= 1;
                        different &= !CopyNative.Same(a + 1, b + 17, n);
                        b[17 + at] ^= 1;
                    }
                }
            }
            check(dispatch, "verification uses AVX-512 at the expected sizes on supported processors");
            check(equal && different, "unaligned byte comparisons check both ends and the middle across vector boundaries");
        }

        static void Hashes(HashChoice choice, Action<bool, string> check)
        {
            var data = new byte[(1 << 20) + 66];
            var stream = new ContentHash(choice);
            fixed (byte* start = data)
            {
                byte* p = start + 1;
                for (int i = 0; i < data.Length - 1; i++) p[i] = (byte)(i * 31 + (i >> 8));
                if (choice == HashChoice.ChainHash || choice == HashChoice.XXH3)
                {
                    // Independent vectors from XXH3_64bits and chainhash_key_from_words
                    // (the input here is the key in physical order).
                    ulong* key = stackalloc ulong[39];
                    for (ulong i = 0; i < 39; i++) key[i] = unchecked(0x0302010007060504UL * i + 35791);
                    bool chain = choice == HashChoice.ChainHash;
                    check(ContentHash.TestVector(choice, p, 1024, (byte*)key) == (chain ? 0x91e7d42aefa829ddUL : 0x5a1893edffa2577cUL) &&
                          ContentHash.TestVector(choice, p, 32768, (byte*)key) == (chain ? 0x4c6438ee37eac7e1UL : 0x491669d1d79a3bbbUL) &&
                          ContentHash.TestVector(choice, p, 65537, (byte*)key) == (chain ? 0xdae3e44ee91e6b5cUL : 0xf2650c0da9714e74UL) &&
                          ContentHash.TestVector(choice, p, 1048577, (byte*)key) == (chain ? 0x84e97be559b04ddeUL : 0x93351979ec75d7d1UL),
                          choice + " reference vectors at a region boundary and one byte past 1 MiB");
                }
                bool same = true, changed = true;
                foreach (int n in new[] { 0, 1, 240, 241, 1023, 1024, 1025, 1087, 1088, 2047, 2048, 2049, 8191, 8192, 8193, 32768, 65537, 1048575, 1048576, 1048577 })
                {
                    ulong expected = ContentHash.Hash(p, n, choice);
                    foreach (int chunk in new[] { 63, 1024, 4097, 65536 })
                    {
                        stream.Reset(n);
                        for (int pos = 0; pos < n; pos += chunk) stream.Update(p + pos, Math.Min(chunk, n - pos));
                        same &= stream.Digest() == expected;
                    }
                    if (n == 0) continue;
                    foreach (int at in new[] { 0, n / 2, n - 1 })
                    {
                        p[at] ^= 1;
                        changed &= ContentHash.Hash(p, n, choice) != expected;
                        p[at] ^= 1;
                    }
                }
                check(same && changed, choice + " split reads equal unaligned whole reads and detect changes at both ends and inside");
            }
        }

#if !NATIVE_PASTE
        static void CheckBenchmark(string root, Action<bool, string> check)
        {
            string source = Path.Combine(root, "original-tree"), to = Path.Combine(root, "copy-tree");
            Directory.CreateDirectory(Path.Combine(source, "empty"));
            File.WriteAllText(Path.Combine(source, "a"), "first");
            File.WriteAllText(Path.Combine(source, "b"), "other");
            check(CopyBench.FolderProblem(source) == null && CopyBench.FolderProblem(to) != null &&
                CopyBench.FolderProblem(Path.Combine(source, "a")) != null,
                "benchmark accepts only folders it can still reopen");
            var expected = CopyBench.Inventory(source);
            using var hash = System.Security.Cryptography.SHA256.Create();
            var originals = expected.Where(p => p.Value >= 0).ToDictionary(p => p.Key,
                p => hash.ComputeHash(File.ReadAllBytes(source + p.Key)), StringComparer.Ordinal);
            string nested = Path.Combine(to, Path.GetFileName(source));
            Directory.CreateDirectory(nested);
            File.WriteAllText(Path.Combine(nested, "a"), "first");
            File.WriteAllText(Path.Combine(nested, "b"), "other");
            bool Matches() => CopyBench.SameTree(source, to, new CopyBench.Options(), expected, originals, out _);
            check(!Matches(), "benchmark catches a missing empty folder");
            Directory.CreateDirectory(Path.Combine(nested, "empty"));
            check(Matches(), "benchmark accepts a complete folder selection");
            File.Move(Path.Combine(nested, "b"), Path.Combine(to, "b"));
            check(!Matches(), "benchmark rejects a split output layout even when every byte is present");
            File.Move(Path.Combine(to, "b"), Path.Combine(nested, "b"));
            File.WriteAllText(Path.Combine(nested, "b"), "wrong");
            check(!Matches(), "benchmark rejects a same-length byte change");
            File.WriteAllText(Path.Combine(source, "b"), "wrong");
            check(!Matches(), "benchmark catches identical same-length changes to both source and destination");
            File.WriteAllText(Path.Combine(source, "b"), "other");
            File.WriteAllText(Path.Combine(nested, "b"), "other");
            check(Matches(), "benchmark accepts the restored originals");
            bool Moved() => CopyBench.SameTree(source, to, new CopyBench.Options { PairedMove = true }, expected, originals, out _);
            check(!Moved(), "the move benchmark rejects a copy that left the originals in place");
            string saved = source + "-saved";
            Directory.Move(source, saved);
            check(Moved(), "the move benchmark checks the destination against the original fingerprints");
            File.WriteAllText(Path.Combine(nested, "b"), "wrong");
            check(!Moved(), "the move benchmark rejects a same-length change after the source is gone");
            File.WriteAllText(Path.Combine(nested, "b"), "other");
            Directory.Move(saved, source);
            File.Move(Path.Combine(source, "b"), Path.Combine(source, "c"));
            File.Move(Path.Combine(nested, "b"), Path.Combine(nested, "c"));
            check(!Matches(), "benchmark remembers the original source paths");

            string folder = Directory.CreateDirectory(Path.Combine(source, "two words \u00e9")).FullName;
            File.WriteAllText(Path.Combine(folder, "inside"), "data");
            string list = CopyBench.SelectionList(root, source);
            string[] paths = File.ReadAllLines(list);
            check(paths.Length == 4 && paths.Contains(folder) && paths.Contains(Path.Combine(source, "empty")) &&
                paths.Contains(Path.Combine(source, "a")) && paths.Contains(Path.Combine(source, "c")),
                "the picker list includes every top-level selection once, including empty folders");
            bool refused = false;
            try { CopyBench.SelectionList(root, source); }
            catch (IOException) { refused = true; }
            check(refused && File.ReadAllLines(list).SequenceEqual(paths), "the driver preserves an existing selection file");
        }
#endif

        internal static bool Network(System.Text.StringBuilder sb, string local, string share)
        {
            if (string.IsNullOrEmpty(share)) throw new ArgumentException("Supply an empty network folder with --share.");
            local = Path.GetFullPath(local);
            share = Path.GetFullPath(share);
            if (VolumeInfo.ForPath(local).Kind != DriveKind.Fixed || VolumeInfo.ForPath(share).Kind != DriveKind.Network)
                throw new ArgumentException("Choose a local disk and a network share.");
            foreach (string folder in new[] { local, share })
                if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                    throw new IOException("The folder must be empty: " + folder);

            // Each test owns a new directory, even if the share points back to this PC.
            string from = Path.Combine(local, Guid.NewGuid().ToString("N"));
            string upload = Path.Combine(share, Guid.NewGuid().ToString("N"));
            string file = Path.Combine(from, "large-Ω.bin");
            string remote = Path.Combine(upload, Path.GetFileName(file));
            Write(file, Large, 74);
            bool passed = true;
            void Check(bool ok, string message)
            {
                sb.AppendLine((ok ? "PASS  " : "FAIL  ") + message);
                passed &= ok;
            }
            var result = Copy(new[] { file }, upload, CopyClash.Skip);
            Check(result.Verified && result.Checked == Large && result.Files == 1 && Same(file, remote),
                "verified upload including the last partial block" + First(result));
            result = Copy(new[] { file }, upload, CopyClash.Skip);
            Check(result.Skipped == 1 && result.Files == 0 && Same(file, remote), "an existing server copy is left alone");
            string back = Path.Combine(from, "download");
            result = Copy(new[] { remote }, back, CopyClash.Skip);
            Check(result.Verified && result.Checked == Large && result.Files == 1 && Same(file, Path.Combine(back, Path.GetFileName(file))),
                "verified download" + First(result));

            string batch = Path.Combine(from, "batch");
            for (int i = 0; i < 128; i++) Write(Path.Combine(batch, i + ".bin"), 4095 + i, i);
            result = Copy(new[] { batch }, upload, CopyClash.Skip);
            Check(result.Failed == 0 && result.Files == 128 && result.Checked == 128 * 4095 + 127 * 64 &&
                Enumerable.Range(0, 128).All(i => Same(Path.Combine(batch, i + ".bin"), Path.Combine(upload, "batch", i + ".bin"))),
                "a batch of small uploads keeps every byte around sector boundaries" + First(result));

            // Pick distinct names in the same server directory, leaving intervening files alone.
            string subset = Path.Combine(from, "subset");
            string[] selected = { "127.bin", "0.bin", "46.bin", "8.bin" };
            result = Copy(selected.Select(name => Path.Combine(upload, "batch", name)).ToArray(), subset, CopyClash.Skip);
            Check(result.Verified && result.Failed == 0 && result.Files == selected.Length &&
                Directory.GetFiles(subset).Length == selected.Length &&
                selected.All(name => Same(Path.Combine(batch, name), Path.Combine(subset, name))),
                "selected network files keep distinct names and contents without unselected neighbors" + First(result));

            string[] picks = Enumerable.Range(0, 32).Select(i => (127 - 3 * i) + ".bin").ToArray();
            string more = Path.Combine(from, "many picks");
            result = Copy(picks.Select(name => Path.Combine(upload, "batch", name)).ToArray(), more, CopyClash.Skip);
            Check(result.Verified && result.Failed == 0 && result.Files == picks.Length &&
                Directory.GetFiles(more).Length == picks.Length &&
                picks.All(name => Same(Path.Combine(batch, name), Path.Combine(more, name))),
                "a directory listing on the server copies only the selected files" + First(result));

            // A failed cross-volume move must leave the only original intact.
            string rejected = Path.Combine(upload, "corrupt");
            try
            {
                Corrupt((offset, length) => offset == CopyRun.LargeChunk);
                result = Move(new[] { file }, rejected, CopyClash.Skip);
            }
            finally { CopyRun.AfterWriteForTests = null; }
            Check(result.Failed == 1 && result.Removed == 0 && result.Errors.Any(e => e.Contains("did not read back")) &&
                Same(file, remote) && !Directory.EnumerateFileSystemEntries(rejected).Any(), "corruption prevents publication and source removal");
            result = Move(new[] { file }, Path.Combine(upload, "move"), CopyClash.Skip);
            Check(result.Verified && result.Checked == Large && result.Removed == 1 && !File.Exists(file) &&
                Same(remote, Path.Combine(upload, "move", Path.GetFileName(file))), "the original is removed only after successful verification" + First(result));

            string sparse = Path.Combine(from, "sparse.bin");
            using (var stream = File.Create(sparse))
            {
                if (!Native.DeviceIoControl(stream.SafeFileHandle, 0x900C4, null, 0, null, 0, out _, IntPtr.Zero))
                    throw new IOException("Use a local folder that supports sparse files.");
                stream.SetLength(Large);
                stream.WriteByte(9);
            }
            Check(CopyRun.RequestCompression(sparse, (uint)File.GetAttributes(sparse), Large) &&
                !CopyRun.RequestCompression(sparse, Native.FILE_ATTRIBUTE_SPARSE_FILE, Mid) &&
                !CopyRun.RequestCompression(sparse, Native.FILE_ATTRIBUTE_ENCRYPTED | Native.FILE_ATTRIBUTE_SPARSE_FILE, Large),
                "only large, compressible data requests compressed traffic");
            result = Copy(new[] { sparse }, upload, CopyClash.Skip);
            Check(result.Files == 1 && result.Verified && Same(sparse, Path.Combine(upload, "sparse.bin")),
                "the Windows copy path preserves a sparse file's contents" + First(result));
            return passed;
        }

        static void Tests(string root, Action<bool, string> check)
        {
            string from = Path.Combine(root, "from"), tree = Path.Combine(from, "tree");
            var old = new DateTime(2019, 3, 4, 5, 6, 7, DateTimeKind.Utc);

            // ---- a tree with every kind of file
            int[] sizes = { 0, 1, 100, 511, 512, 513, 4095, 4096, 4097,
                8191, 8192, 8193, 65535, 65536, 65537, 70001,
                (256 << 10) - 1, 256 << 10, (256 << 10) + 1, (512 << 10) - 1, 512 << 10, (512 << 10) + 1,
                (1 << 20) - 1, 1 << 20, (1 << 20) + 1, Mid, Large };
            foreach (int size in sizes) Write(Path.Combine(tree, "sizes", size + ".bin"), size, size + 1);
            var sizePlan = CopyPlan.Make(new[] { Path.Combine(tree, "sizes") }, Path.Combine(root, "size-plan"),
                CopyClash.Skip, 1, CancellationToken.None);
            check(sizePlan.TinyFiles == 3, "the plan counts 1, 100 and 511 bytes but excludes empty and 512-byte files");
            Write(Path.Combine(tree, "Größe und 日本語", "naïve – ✓.txt"), 2000, 7);
            Directory.CreateDirectory(Path.Combine(tree, "empty", "inner"));
            string deep = Path.Combine(tree, string.Join("\\", Enumerable.Repeat("a folder with a rather long name " + new string('x', 30), 5)));
            Write(Path.Combine(deep, "deep.txt"), 5000, 9);
            string marked = Path.Combine(tree, "marked.txt"), dated = Path.Combine(tree, "dated.txt"), streamed = Path.Combine(tree, "streamed.txt");
            Write(marked, 300, 11);
            Write(dated, 9000, 12);
            Write(streamed, 6000, 13);
            SetStream(streamed, "notes", new string('n', 5000));
            SetStream(marked, "notes", "beside a read-only file");
            SetStream(streamed, "Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            File.SetCreationTimeUtc(dated, old);
            File.SetLastWriteTimeUtc(dated, old.AddDays(40));
            File.SetAttributes(marked, FileAttributes.ReadOnly | FileAttributes.Hidden);
            Directory.SetLastWriteTimeUtc(Path.Combine(tree, "empty"), old);
            long files = Directory.EnumerateFiles(Long(tree), "*", SearchOption.AllDirectories).LongCount();
            long bytes = Directory.EnumerateFiles(Long(tree), "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);

            // ---- copy, each copy read back
            string to = Path.Combine(root, "to");
            Directory.SetCreationTimeUtc(tree, old.AddDays(-1));
            Directory.SetLastWriteTimeUtc(tree, old);
            var result = Copy(new[] { tree }, to, CopyClash.Skip);
            string copy = Path.Combine(to, "tree");
            check(result.Failed == 0 && result.Files == files && result.Bytes == bytes && result.Verified && !result.Stopped,
                $"copy: {files} files of every size are copied ({result.Files}, {result.Failed} failed: {First(result)})");
            check(Directory.GetCreationTimeUtc(copy) == Directory.GetCreationTimeUtc(tree) &&
                Directory.GetLastWriteTimeUtc(copy) == Directory.GetLastWriteTimeUtc(tree),
                "a directly selected folder retains its distinct creation and modification dates");
            check(SameTree(tree, copy, out string differs), "copy: every copy holds the same data, dates, attributes and named streams (" + differs + ")");
            check(result.Checked >= bytes - 1000, $"copy: what was written is read back and compared ({result.Checked:N0} of {bytes:N0} bytes)");
            check(Directory.Exists(Path.Combine(copy, "empty", "inner")) && Directory.GetLastWriteTimeUtc(Path.Combine(copy, "empty")) == old,
                "copy: folders with nothing in them are made, and a new folder gets its original's date");
            check(ReadStream(Path.Combine(copy, "streamed.txt"), "notes") == new string('n', 5000) && ReadStream(Path.Combine(copy, "streamed.txt"), "Zone.Identifier").Contains("ZoneId=3"),
                "copy: data stored beside a file goes with it");
            check(ReadStream(Path.Combine(copy, "marked.txt"), "notes") == "beside a read-only file", "copy: also beside a read-only file");
            bool ntfs = VolumeInfo.ForPath(root).IsNtfs;
            check(!ntfs || Allocated(Path.Combine(copy, "sizes", "100.bin")) % 4096 != 0 || Allocated(Path.Combine(copy, "sizes", "100.bin")) == 0,
                "copy: a file of 100 bytes still lives in the drive's index, taking no cluster");
            check(!Directory.EnumerateFiles(Long(to), "*" + CopyRun.PartEnding, SearchOption.AllDirectories).Any(), "copy: no unfinished file is left");

            LateVerification(root, tree, files, bytes, check);
            BufferedCopies(root, check);

            // ---- the other ways through: not read back, and all through Windows' cache
            string plain = Path.Combine(root, "plain"), cached = Path.Combine(root, "cached");
            result = Copy(new[] { tree }, plain, CopyClash.Skip, verify: false);
            check(result.Failed == 0 && !result.Verified && result.Checked == 0 && SameTree(tree, Path.Combine(plain, "tree"), out differs),
                "copy: without reading back, the copies are the same (" + differs + ")");
            check(result.Spent == null, "ordinary copies do not collect the diagnostic step report");
            result = Copy(new[] { tree }, cached, CopyClash.Skip, options: new CopyOptions { Cached = true, TimeSteps = true });
            check(result.Spent != null && result.Spent.Contains("open ") && result.Spent.Contains("close copy "),
                "the optional step report includes opening the source and closing its copy");
            check(result.Failed == 0 && result.Checked >= bytes - 1000 && SameTree(tree, Path.Combine(cached, "tree"), out differs),
                "copy: through Windows' cache, the copies are sent to the drive, read back from it and the same (" + differs + ")");
            result = Copy(new[] { tree }, Path.Combine(root, "one"), CopyClash.Skip, options: new CopyOptions { Threads = 1, LargeAtOnce = 0 });
            check(result.Failed == 0 && SameTree(tree, Path.Combine(root, "one", "tree"), out differs), "copy: on one thread, large files too (" + differs + ")");

            foreach (int limit in new[] { 1, 2 })
            {
                string limited = Path.Combine(root, "limited-" + limit);
                result = Copy(new[] { tree }, limited, CopyClash.Skip, options: new CopyOptions { FileLimit = limit, Verify = true });
                check(result.Workers + result.LargeAtOnce <= limit && result.Files == files && result.Failed == 0 &&
                    SameTree(tree, Path.Combine(limited, "tree"), out differs), "mixed verified copy respects file limit " + limit);
            }

            // ---- a name that is taken
            string theirs = Path.Combine(copy, "dated.txt"), theirLarge = Path.Combine(copy, "sizes", Large + ".bin");
            File.WriteAllText(theirs, "theirs");
            File.SetLastWriteTimeUtc(theirs, old.AddDays(50));                  // newer than ours
            File.WriteAllText(theirLarge, "their large one");
            File.SetLastWriteTimeUtc(theirLarge, old);                           // older than ours
            File.SetAttributes(Path.Combine(copy, "marked.txt"), FileAttributes.ReadOnly);
            var plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Skip, 4, CancellationToken.None);
            check(plan.Kept == files && plan.Files == 0 && plan.Replaced == 0, $"taken names: the plan knows every file is there already ({plan.Kept} of {files})");
            result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
            check(result.Skipped == files && result.Files == 0 && File.ReadAllText(theirs) == "theirs", "taken names, skip: nothing is written");
            plan = CopyPlan.Make(new[] { tree }, to, CopyClash.ReplaceOlder, 4, CancellationToken.None);
            check(plan.Replaced == 1 && plan.Files == 1, $"taken names, replace older: the plan counts the one older file ({plan.Replaced} of {plan.Files})");
            result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
            check(result.Files == 1 && File.ReadAllText(theirs) == "theirs" && new FileInfo(theirLarge).Length == Large && Same(Path.Combine(tree, "sizes", Large + ".bin"), theirLarge),
                "taken names, replace older: the older file is replaced, the newer one stays");
            plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Replace, 4, CancellationToken.None);
            check(plan.Replaced == files, $"taken names, replace: the plan counts every file it replaces ({plan.Replaced})");
            result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
            check(result.Failed == 0 && result.Files == files && SameTree(tree, copy, out differs) &&
                  !Directory.EnumerateFiles(Long(to), "*" + CopyRun.PartEnding, SearchOption.AllDirectories).Any(),
                "taken names, replace: every file is replaced, a read-only one too (" + differs + First(result) + ")");
            string both = Path.Combine(root, "both");
            Write(Path.Combine(both, "a.txt"), 10, 1);
            Write(Path.Combine(from, "a.txt"), 777, 2);
            Write(Path.Combine(from, "b.bin"), Large, 3);
            File.Copy(Path.Combine(from, "a.txt"), Path.Combine(both, "b.bin"));
            result = Copy(new[] { Path.Combine(from, "a.txt"), Path.Combine(from, "b.bin") }, both, CopyClash.KeepBoth);
            check(result.Files == 2 && new FileInfo(Path.Combine(both, "a.txt")).Length == 10 && Same(Path.Combine(from, "a.txt"), Path.Combine(both, "a (2).txt")) &&
                  new FileInfo(Path.Combine(both, "b.bin")).Length == 777 && Same(Path.Combine(from, "b.bin"), Path.Combine(both, "b (2).bin")),
                "taken names, keep both: the copy gets a number, the file that was there stays");

            BusySource(root, check);
            ChangedMoves(root, check);
            DestinationChanges(root, Path.Combine(from, "b.bin"), check);
            if (ntfs)
            {
                StreamMoves(root, check);
                // Force a small file and a much larger alternate stream through the same worker.
                string small = Path.Combine(root, "small.txt");
                Write(small, 4097, 5);
                string middle = new string('s', 8192) + "tail";
                SetStream(small, "middle", middle);
                string tiny = Path.Combine(root, "tiny.txt");
                string payload = new string('a', (128 << 10) + 7) + "end";
                Write(tiny, 64, 8);
                SetStream(tiny, "payload", payload);
                foreach (bool verify in new[] { false, true })
                {
                    string dest = Path.Combine(root, verify ? "checked-stream" : "plain-stream");
                    var grown = Copy(new[] { small }, dest, CopyClash.Skip, verify);
                    string first = Path.Combine(dest, "small.txt");
                    check(grown.Files == 1 && grown.Failed == 0 && grown.Verified == verify && Same(small, first) &&
                        ReadStream(first, "middle") == middle, "copy: a named stream grows beyond 8 KiB, verify=" + verify);
                    var copied = Copy(new[] { tiny }, dest, CopyClash.Skip, verify);
                    string path = Path.Combine(dest, "tiny.txt");
                    check(copied.Files == 1 && copied.Failed == 0 && copied.Verified == verify && Same(tiny, path) &&
                        ReadStream(path, "payload") == payload, "copy: growing a buffer keeps the entire named stream, verify=" + verify);
                }
            }

            // Some folders have more batches than the rest combined. Exercise short batches,
            // empty folders and the final batch after other workers have finished.
            string uneven = Path.Combine(root, "uneven");
            int total = 0;
            for (int d = 0; d < 23; d++)
            {
                string dir = Directory.CreateDirectory(Path.Combine(uneven, d.ToString())).FullName;
                int length = d == 0 ? 193 : d % 5;
                for (int i = 0; i < length; i++) Write(Path.Combine(dir, i + ".bin"), 4000 + i, ++total);
            }
            string spread = Path.Combine(root, "spread");
            using (var stopping = new CancellationTokenSource())
            {
                bool listingStopped = false;
                try
                {
                    CopyPlan.Make(new[] { uneven }, spread, CopyClash.Skip, 4, stopping.Token,
                        (filesSeen, bytesSeen) => stopping.Cancel());
                }
                catch (OperationCanceledException ex) when (ex.CancellationToken == stopping.Token) { listingStopped = true; }
                check(listingStopped && !Directory.Exists(spread), "Stop during a recursive listing leaves the destination untouched");
            }
            var interrupted = new IOException("Listing interrupted");
            int faulted = 0;
            bool reported = false;
            try
            {
                CopyPlan.Make(new[] { uneven }, spread, CopyClash.Skip, 4, CancellationToken.None,
                    (filesSeen, bytesSeen) => { if (filesSeen != 0 && Interlocked.Exchange(ref faulted, 1) == 0) throw interrupted; });
            }
            catch (IOException ex) when (ReferenceEquals(ex, interrupted)) { reported = true; }
            check(reported && !Directory.Exists(spread), "A failed folder worker reports its original error before a retry");
            result = Copy(new[] { uneven }, spread, CopyClash.Skip, verify: false);
            check(result.Files == total && result.Skipped + result.Failed == 0 &&
                SameTree(uneven, Path.Combine(spread, "uneven"), out differs),
                "uneven folder batches copy every selected file exactly once, including the last partial batch");

            // ---- two picked items of one name; files picked on their own
            Write(Path.Combine(from, "x", "same.txt"), 50, 4);
            Write(Path.Combine(from, "y", "same.txt"), 60, 5);
            Write(Path.Combine(from, "x", "dup", "1.txt"), 70, 6);
            Write(Path.Combine(from, "y", "dup", "2.txt"), 80, 7);
            string picked = Path.Combine(root, "picked");
            result = Copy(new[] { Path.Combine(from, "x", "same.txt"), Path.Combine(from, "y", "same.txt"), Path.Combine(from, "x", "dup"), Path.Combine(from, "y", "dup") }, picked, CopyClash.Replace);
            check(result.Failed == 0 && new FileInfo(Path.Combine(picked, "same.txt")).Length == 50 && new FileInfo(Path.Combine(picked, "same (2).txt")).Length == 60 &&
                  File.Exists(Path.Combine(picked, "dup", "1.txt")) && File.Exists(Path.Combine(picked, "dup (2)", "2.txt")),
                "two picked items of one name: the second gets a number, whatever the choice for taken names");

            // A loose selection shares its destination listing. A later collision must still be protected.
            string[] separate = { Path.Combine(from, "x", "same.txt"), Path.Combine(from, "y", "same.txt") };
            string gather = Directory.CreateDirectory(Path.Combine(root, "gather")).FullName;
            string existing = Path.Combine(gather, "same.txt"), late = Path.Combine(gather, "same (2).txt");
            File.WriteAllText(existing, "first");
            plan = CopyPlan.Make(separate, gather, CopyClash.Replace, 4, CancellationToken.None);
            check(plan.Replaced == 1 && plan.ReplacedBytes == 5 && plan.Files == 2,
                "separate folders share one destination with just the original collision");
            File.WriteAllText(late, "arrived after planning");
            result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
            check(result.Files == 1 && result.Skipped == 1 && result.Failed == 0 &&
                Same(separate[0], existing) && File.ReadAllText(late) == "arrived after planning" &&
                new FileInfo(separate[1]).Length == 60, "a new collision for a numbered file never grants replacement");
            foreach (int workers in new[] { 1, 4 })
            {
                plan = CopyPlan.Make(separate, gather, CopyClash.Skip, workers, CancellationToken.None);
                check(plan.Kept == 2 && plan.Files == 0 && plan.Room == 0,
                    "a new plan sees both existing names, listing threads " + workers);
            }

            // Select only a few names from a directory that spans more than one directory response.
            string crowded = Directory.CreateDirectory(Path.Combine(root, "crowded")).FullName;
            for (int i = 0; i < 1024; i++) File.WriteAllText(Path.Combine(crowded, "other-" + i + ".txt"), "");
            string firstTarget = Path.Combine(crowded, "SAME.txt"), numberedTarget = Path.Combine(crowded, "same (2).txt");
            File.WriteAllText(firstTarget, "first");
            plan = CopyPlan.Make(separate, crowded, CopyClash.Replace, 4, CancellationToken.None);
            check(plan.Replaced == 1 && plan.ReplacedBytes == 5 && plan.Files == 2,
                "a crowded destination counts the existing name even when its case differs");
            File.WriteAllText(numberedTarget, "new");
            result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
            check(result.Files == 1 && result.Skipped == 1 && result.Failed == 0 &&
                Same(separate[0], firstTarget) && File.ReadAllText(numberedTarget) == "new" && new FileInfo(separate[1]).Length == 60,
                "an indexed lookup cannot authorize a later collision on the numbered name");
            plan = CopyPlan.Make(separate, crowded, CopyClash.Skip, 4, CancellationToken.None);
            check(plan.Kept == 2 && plan.KeptBytes == separate.Sum(path => new FileInfo(path).Length) && plan.Files == 0,
                "indexed destination names include the number reserved for the second folder");
            string firstMissing = Path.Combine(from, "x", "elsewhere.bin");
            Write(firstMissing, 29, 8);
            plan = CopyPlan.Make(new[] { firstMissing, separate[0] }, crowded, CopyClash.Skip, 1, CancellationToken.None);
            check(plan.Kept == 1 && plan.KeptBytes == 50 && plan.Files == 1 && plan.Bytes == 29,
                "an absent first name does not hide a later collision in the same selection");

            PickedFiles(root, crowded, check);
            CopiesInPlace(Path.Combine(root, "duplicates"), check);

            // Long names outgrow the initial character buffer. An explicit number between
            // repeated names reserves that slot, even with a different spelling of the case.
            string stem = new string('a', 80);
            string[] numbered = { stem, stem.ToUpperInvariant(), stem + " (3)", stem, stem + " (6)", stem, stem };
            string[] expected = { "", " (2)", " (3)", " (4)", " (6)", " (5)", " (7)" };
            string output = Path.Combine(root, "numbered-out");
            for (int i = 0; i < numbered.Length; i++)
            {
                numbered[i] = Path.Combine(root, "numbered", i.ToString(), numbered[i] + ".bin");
                Write(numbered[i], 31 + i, i);
            }
            result = Copy(numbered, output, CopyClash.Skip);
            check(result.Files == numbered.Length && result.Failed + result.Skipped == 0 &&
                numbered.Select((source, i) => Same(source, Path.Combine(output, stem + expected[i] + ".bin"))).All(ok => ok),
                "repeated names retain the first available number and the correct contents across source folders");

            // ---- what cannot be done at all
            check(Refusal(() => CopyPlan.Make(new[] { tree }, Path.Combine(tree, "sizes", "inside"), CopyClash.Skip, 2, CancellationToken.None)) == CopyPlan.IntoItself + "\n" + tree,
                "a destination inside a folder being copied is refused");
            check(Refusal(() => CopyPlan.Make(new[] { tree }, from, CopyClash.Skip, 2, CancellationToken.None)) == CopyPlan.FolderOnItself + "\n" + tree, "copying a folder onto itself is refused");
            string own = Path.Combine(tree, "sizes", "100.bin");
            check(Refusal(() => CopyPlan.Make(new[] { own }, Path.GetDirectoryName(own), CopyClash.Skip, 2, CancellationToken.None)) == CopyPlan.FileOnItself + "\n" + own,
                "copying a file onto itself is refused");
            check(Throws(() => CopyPlan.Make(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows) }, picked, CopyClash.Skip, 2, CancellationToken.None, null, move: true)),
                "moving the Windows folder is refused before anything is read");

            // ---- a drive that gives back other bytes than it was sent
            foreach (var (what, name, when) in new (string, string, Func<long, int, bool>)[]
            {
                ("a file in the index", "100.bin", (at, length) => length == 100),
                ("a small file", "70001.bin", (at, length) => at == 0 && length == 73728),
                ("a file of several blocks", Mid + ".bin", (at, length) => at == 3 << 20 && length == 4096),
                ("a large file", Large + ".bin", (at, length) => at == 8 << 20 && length == 4 << 20),
            })
            {
                string bad = Path.Combine(root, "bad " + name);
                int hits = 0;
                Corrupt((at, length) => when(at, length) && Interlocked.Increment(ref hits) == 1);
                // The injected faults above address individual 1 MiB and 4 MiB writes.
                try { result = Copy(new[] { Path.Combine(tree, "sizes") }, bad, CopyClash.Skip, options: new CopyOptions { SeekPenalty = false }); }
                finally { CopyRun.AfterWriteForTests = null; }
                check(hits >= 1 && result.Failed == 1 && result.Files == sizes.Length - 1 && !File.Exists(Path.Combine(bad, "sizes", name)) &&
                      result.Errors.Count == 1 && result.Errors[0].Contains(name) && result.Errors[0].Contains("did not read back") &&
                      !Directory.EnumerateFiles(bad, "*" + CopyRun.PartEnding, SearchOption.AllDirectories).Any(),
                    $"read back: {what} that comes back changed is noticed, reported and removed, and the others are copied ({result.Failed} failed, {result.Files} copied)");
            }

            // A copy within one hard drive can fit the entire file in one write. Damage that
            // actual write and check that a move keeps its original too.
            foreach (bool move in new[] { false, true })
            {
                string bad = Path.Combine(root, move ? "disk-move" : "disk-copy");
                string original = Path.Combine(tree, "sizes", Mid + ".bin");
                byte[] contents = File.ReadAllBytes(original);
                int hits = 0;
                bool other = CopyPlan.OtherDriveForTests;
                try
                {
                    CopyPlan.OtherDriveForTests = move;
                    var diskPlan = CopyPlan.Make(new[] { original }, bad, CopyClash.Skip, 1, default, move: move);
                    Corrupt((at, length) => at == 0 && length >= Mid && Interlocked.Increment(ref hits) == 1);
                    result = CopyRun.Run(diskPlan, new CopyOptions { Move = move, Verify = !move, SeekPenalty = true }, default);
                }
                finally { CopyPlan.OtherDriveForTests = other; CopyRun.AfterWriteForTests = null; }
                check(hits == 1 && result.Verified && result.Failed == 1 && result.Removed == 0 && result.Files == 0 &&
                    result.Errors.Count == 1 && result.Errors[0].Contains("did not read back") && !Directory.EnumerateFileSystemEntries(bad).Any() &&
                    File.ReadAllBytes(original).SequenceEqual(contents), $"a single corrupt hard drive write leaves only the intact original (move: {move})");
            }

            TrailingData(root, ntfs, check);

            // The larger of two concurrent copies gets a bad last sector after the buffers have cycled.
            string good = Path.Combine(tree, "sizes", Large + ".bin"), longer = Path.Combine(root, "longer.bin");
            string pair = Path.Combine(root, "pair");
            const int Tail = 9 * CopyRun.LargeChunk;
            Write(longer, Tail + 7, 29);
            Corrupt((at, length) => at == Tail);
            try { result = Copy(new[] { good, longer }, pair, CopyClash.Skip, options: new CopyOptions { LargeAtOnce = 2 }); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(result.LargeAtOnce == 2 && result.Failed == 1 && result.Files == 1 && result.Errors.Count == 1 &&
                result.Errors[0].Contains("did not read back") && Directory.GetFiles(pair).Length == 1 &&
                Same(good, Path.Combine(pair, Path.GetFileName(good))) && File.Exists(longer),
                "read back: concurrent large copies reject a corrupt partial tail and keep the other file intact");

            // More files than workers, both within one folder and across an empty one.
            string batch = Path.Combine(root, "large batch"), batchTo = Path.Combine(root, "large copies");
            Directory.CreateDirectory(Path.Combine(batch, "empty"));
            Directory.CreateDirectory(Path.Combine(batch, "nested"));
            File.Copy(good, Path.Combine(batch, "a.bin"));
            File.Copy(longer, Path.Combine(batch, "b.bin"));
            Write(Path.Combine(batch, "nested", "a.bin"), Large, 41);
            result = Copy(new[] { batch }, batchTo, CopyClash.Skip, options: new CopyOptions { LargeAtOnce = 2 });
            check(result.Workers == 0 && result.LargeAtOnce == 2 && result.Files == 3 && result.Failed == 0 &&
                  result.Verified && result.Checked == 2L * Large + Tail + 7 &&
                  SameTree(batch, Path.Combine(batchTo, "large batch"), out differs),
                "large workers take every file once and keep the folder layout, including empty folders");

            // beside many other copies
            const long Others = 1L << 30;
            long taken = CopyRun.PooledForTests, wide = result.TransferBufferBytes;
            CopyRun.PooledForTests = Others;
            try { result = Copy(new[] { batch }, Path.Combine(root, "large copies beside others"), CopyClash.Skip, options: new CopyOptions { LargeAtOnce = 2 }); }
            finally
            {
                taken += CopyRun.PooledForTests - Others;
                CopyRun.PooledForTests = 0;
            }
            check(taken == 0 && result.TransferBufferBytes > 0 && result.TransferBufferBytes <= 16L << 20 && result.TransferBufferBytes < wide && result.Files == 3 && result.Failed == 0 &&
                  result.Verified && SameTree(batch, Path.Combine(root, "large copies beside others", "large batch"), out differs),
                $"beside many others a copy of large files takes less memory ({result.TransferBufferBytes >> 20} of {wide >> 20} MiB), gives all of it back, and is as whole");

            // ---- a file another program holds
            string held = Path.Combine(root, "held");
            using (new FileStream(Path.Combine(tree, "sizes", "4096.bin"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                result = Copy(new[] { Path.Combine(tree, "sizes") }, held, CopyClash.Skip);
            check(result.Failed == 1 && result.Files == sizes.Length - 1 && !File.Exists(Path.Combine(held, "sizes", "4096.bin")),
                "a file another program holds is reported, and the rest is copied");

            // ---- Stop
            string stopped = Path.Combine(root, "stopped");
            using (var stop = new CancellationTokenSource())
            {
                int writes = 0;
                CopyRun.AfterWriteForTests = (file, at, length) => { if (Interlocked.Increment(ref writes) == 6) stop.Cancel(); };
                plan = CopyPlan.Make(new[] { Path.Combine(tree, "sizes") }, stopped, CopyClash.Skip, 2, CancellationToken.None);
                result = CopyRun.Run(plan, new CopyOptions { Verify = true, Threads = 2 }, stop.Token);
                CopyRun.AfterWriteForTests = null;
            }
            bool whole = Directory.EnumerateFiles(stopped, "*", SearchOption.AllDirectories).All(f => Same(Path.Combine(tree, "sizes", Path.GetFileName(f)), f));
            check(result.Stopped && result.Files < sizes.Length && result.Failed == 0 && whole,
                $"stop: the run ends, and every file there is a whole copy - nothing half written ({result.Files} copied)");

            // ---- move within the drive: nothing is copied
            string work = Path.Combine(root, "work"), moved = Path.Combine(root, "moved");
            Copy(new[] { tree }, work, CopyClash.Skip);
            string mine = Path.Combine(work, "tree");
            result = Move(new[] { mine }, moved, CopyClash.Skip);
            check(result.FoldersMoved == 1 && result.Failed == 0 && result.Checked == 0 && !Directory.Exists(mine) && SameTree(tree, Path.Combine(moved, "tree"), out differs),
                "move within a drive: a folder with nothing of its name in the way goes whole, in one step (" + differs + ")");
            // into a folder that is there: file by file, a taken name as chosen
            Copy(new[] { Path.Combine(tree, "sizes") }, work, CopyClash.Skip);
            string into = Path.Combine(root, "into");
            Write(Path.Combine(into, "sizes", "100.bin"), 5, 1);
            Write(Path.Combine(into, "sizes", "other.bin"), 5, 1);
            result = Move(new[] { Path.Combine(work, "sizes") }, into, CopyClash.Skip);
            check(result.Moved == sizes.Length - 1 && result.Skipped == 1 && result.Failed == 0 && File.Exists(Path.Combine(work, "sizes", "100.bin")) &&
                  new FileInfo(Path.Combine(into, "sizes", "100.bin")).Length == 5 && Directory.GetFiles(Path.Combine(work, "sizes")).Length == 1 &&
                  Same(Path.Combine(tree, "sizes", Mid + ".bin"), Path.Combine(into, "sizes", Mid + ".bin")),
                $"move within a drive, into a folder that is there: files change folders, and one whose name is taken stays where it is ({result.Moved} moved, {result.Skipped} left)");
            result = Move(new[] { Path.Combine(work, "sizes") }, into, CopyClash.Replace);
            check(result.Moved == 1 && result.Failed == 0 && !Directory.Exists(Path.Combine(work, "sizes")) && new FileInfo(Path.Combine(into, "sizes", "100.bin")).Length == 100 &&
                  File.Exists(Path.Combine(into, "sizes", "other.bin")),
                "move within a drive, replace: the file takes the place of the one there, and its emptied folder is removed");

            // ---- move as to another drive: copied, read back, and only then removed
            CopyPlan.OtherDriveForTests = true;
            Copy(new[] { tree }, work, CopyClash.Skip);
            string far = Path.Combine(root, "far");
            result = Move(new[] { mine }, far, CopyClash.Skip);
            check(result.Failed == 0 && result.Files == files && result.Removed == files && result.Kept == 0 && result.Checked >= bytes - 1000 &&
                  !Directory.Exists(mine) && SameTree(tree, Path.Combine(far, "tree"), out differs),
                $"move to another drive: every file is copied, read back and then removed, read-only ones and the folders too ({result.Removed} of {files}; {differs}{First(result)})");

            // one copy comes back changed: its original stays
            Copy(new[] { Path.Combine(tree, "sizes") }, work, CopyClash.Skip);
            string far2 = Path.Combine(root, "far2");
            int once = 0;
            Corrupt((at, length) => at == 0 && length == 73728 && Interlocked.Increment(ref once) == 1);
            result = Move(new[] { Path.Combine(work, "sizes") }, far2, CopyClash.Skip);
            CopyRun.AfterWriteForTests = null;
            check(result.Failed == 1 && result.Removed == sizes.Length - 1 && Same(Path.Combine(tree, "sizes", "70001.bin"), Path.Combine(work, "sizes", "70001.bin")) &&
                  Directory.GetFiles(Path.Combine(work, "sizes")).Length == 1 && !File.Exists(Path.Combine(far2, "sizes", "70001.bin")),
                "move to another drive: a file whose copy fails keeps its original, in its folder, and the others are moved");
            Directory.Delete(Path.Combine(work, "sizes"), true);

            // an original a program still holds: copied, and kept
            Copy(new[] { Path.Combine(tree, "sizes") }, work, CopyClash.Skip);
            string far3 = Path.Combine(root, "far3");
            using (new FileStream(Path.Combine(work, "sizes", "4097.bin"), FileMode.Open, FileAccess.Read, FileShare.Read))
                result = Move(new[] { Path.Combine(work, "sizes") }, far3, CopyClash.Skip);
            check(result.Kept == 1 && result.Removed == sizes.Length - 1 && File.Exists(Path.Combine(work, "sizes", "4097.bin")) &&
                  Same(Path.Combine(tree, "sizes", "4097.bin"), Path.Combine(far3, "sizes", "4097.bin")),
                "move to another drive: an original a program holds open is kept, with its copy made, and said so");
            Directory.Delete(Path.Combine(work, "sizes"), true);

            // stopped half-way: each file is whole in one of the two places
            Copy(new[] { Path.Combine(tree, "sizes") }, work, CopyClash.Skip);
            string far4 = Path.Combine(root, "far4");
            using (var stop = new CancellationTokenSource())
            {
                int writes = 0;
                CopyRun.AfterWriteForTests = (file, at, length) => { if (Interlocked.Increment(ref writes) == 6) stop.Cancel(); };
                plan = CopyPlan.Make(new[] { Path.Combine(work, "sizes") }, far4, CopyClash.Skip, 2, CancellationToken.None, null, move: true);
                result = CopyRun.Run(plan, new CopyOptions { Move = true, Threads = 2 }, stop.Token);
                CopyRun.AfterWriteForTests = null;
            }
            int here = 0, there = 0, neither = 0, twice = 0;
            foreach (int size in sizes)
            {
                string original = Path.Combine(tree, "sizes", size + ".bin"), a = Path.Combine(work, "sizes", size + ".bin"), b = Path.Combine(far4, "sizes", size + ".bin");
                bool inA = File.Exists(a) && Same(original, a), inB = File.Exists(b) && Same(original, b);
                if (inA && inB) twice++; else if (inA) here++; else if (inB) there++; else neither++;
            }
            check(result.Stopped && neither == 0 && twice == 0 && there == result.Removed && here > 0 && there > 0,
                $"move to another drive, stopped half-way: every file is whole in exactly one place ({there} moved, {here} where they were, {neither} lost)");
            CopyPlan.OtherDriveForTests = false;
        }

        // Intervene after verification, while the engine would normally be finishing
        // other files in the same job. Keep size and last-write time unchanged.
        static void ChangedMoves(string root, Action<bool, string> check)
        {
            var drive = VolumeInfo.ForPath(root);
            bool ntfs = drive.IsNtfs;
            check(CopyRun.FlushVolumeName(@"C:\Mount\Data\") == null && CopyRun.FlushVolumeName(@"\\server\share\") == null &&
                CopyRun.FlushVolumeName(null) == null, "a mounted folder or share cannot flush through its parent drive letter");
            string volume = CopyRun.FlushVolumeName(drive.Root);
            if (ntfs && volume != null)
            {
                int status = CopyNative.OpenFolder(root, out IntPtr opened);
                try
                {
                    check(status == 0 && CopyRun.OnFlushVolume(opened, volume) &&
                        !CopyRun.OnFlushVolume(opened, volume.Substring(0, volume.Length - 1)) &&
                        !CopyRun.OnFlushVolume(opened, null), "only the actual destination volume covers the open folder");
                }
                finally { if (opened != IntPtr.Zero) Native.NtClose(opened); }

                string suffix = string.Concat(Enumerable.Repeat("\\" + new string('d', 120), 9));
                string deep = root.TrimEnd('\\') + suffix;
                Directory.CreateDirectory(Organizer.Long(deep));
                string resolved = Safety.RealPath(root);
                check(resolved != null && Safety.RealPath(deep) == resolved.TrimEnd('\\') + suffix,
                    "a long folder resolves to its full location for protection checks");
                status = CopyNative.OpenFolder(deep, out opened);
                try
                {
                    check(status == 0 && CopyRun.OnFlushVolume(opened, volume) &&
                        !CopyRun.OnFlushVolume(opened, volume.Substring(0, volume.Length - 1)),
                        "a long destination still requires an exact volume match");
                }
                finally { if (opened != IntPtr.Zero) Native.NtClose(opened); }
            }
            bool other = CopyPlan.OtherDriveForTests;
            CopyPlan.OtherDriveForTests = true;
            try
            {
                foreach (string test in new[] { "missing", "edited", "replaced", "original", "stream", "new-stream", "no-streams", "writer", "numbered" })
                {
                    bool named = test == "stream" || test == "new-stream" || test == "no-streams";
                    if ((named || test == "replaced") && !ntfs) continue;
                    string dir = Directory.CreateDirectory(Path.Combine(root, "move-" + test)).FullName;
                    string to = Directory.CreateDirectory(Path.Combine(dir, "to")).FullName;
                    string file = Path.Combine(dir, "sample.txt"), copy = Path.Combine(to, "sample.txt");
                    File.WriteAllText(file, "verified");
                    if (test == "stream") SetStream(file, "notes", "stored");
                    bool both = test == "numbered";
                    if (both) File.WriteAllText(copy, "mine");
                    var plan = CopyPlan.Make(new[] { file }, to, both ? CopyClash.KeepBoth : CopyClash.Skip,
                        1, CancellationToken.None, move: true);
                    FileStream editor = null;
                    var options = new CopyOptions { Move = true, NoDestinationStreams = test == "no-streams" };
                    options.BeforeRemoval = () =>
                    {
                        if (both) return;
                        if (test == "missing") { File.Delete(copy); return; }
                        if (test == "writer")
                        {
                            editor = File.Open(copy, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                            return;
                        }
                        string changed = test == "original" || test == "new-stream" || test == "no-streams" || test == "replaced" ? file : copy;
                        var time = File.GetLastWriteTimeUtc(changed);
                        if (test == "replaced")
                        {
                            File.Move(changed, changed + ".saved");
                            File.Copy(changed + ".saved", changed);
                        }
                        else if (named) SetStream(changed, "notes", "edited");
                        else File.WriteAllText(changed, "tampered");
                        File.SetLastWriteTimeUtc(changed, time);
                    };
                    CopyResult result;
                    try { result = CopyRun.Run(plan, options, CancellationToken.None); }
                    finally { editor?.Dispose(); }
                    bool ok = both
                        ? result.Removed == 1 && !File.Exists(file) && File.ReadAllText(copy) == "mine" &&
                          File.ReadAllText(Path.Combine(to, "sample (2).txt")) == "verified"
                        : result.Kept == 1 && result.Removed == 0 && File.Exists(file) &&
                          File.ReadAllText(file) == (test == "original" ? "tampered" : "verified") &&
                          (!named || ReadStream(file, "notes") == (test == "stream" ? "stored" : "edited"));
                    check(result.Files == 1 && result.Failed == 0 && ok, "move to another drive checks both files before removal (" + test + ")");
                }

                // A reader denying DELETE forces us to reopen and compare the pair.
                // A same-length edit with the same date must still be caught.
                string changedSource = Path.Combine(root, "reopened.txt"), changedTarget = Path.Combine(root, "reopened");
                string changedCopy = Path.Combine(changedTarget, "reopened.txt");
                File.WriteAllText(changedSource, "original");
                var reopen = CopyPlan.Make(new[] { changedSource }, changedTarget, CopyClash.Skip, 1, CancellationToken.None, move: true);
                using (var reader = File.OpenRead(changedSource))
                {
                    var kept = CopyRun.Run(reopen, new CopyOptions { Move = true, SkipMoveVerification = true, BeforeRemoval = () =>
                    {
                        reader.Dispose();
                        var time = File.GetLastWriteTimeUtc(changedCopy);
                        File.WriteAllText(changedCopy, "tampered");
                        File.SetLastWriteTimeUtc(changedCopy, time);
                    } }, CancellationToken.None);
                    check(!kept.Verified && kept.Checked == 0 && kept.Files == 1 && kept.Kept == 1 && kept.Removed == 0 &&
                        File.ReadAllText(changedSource) == "original" && File.ReadAllText(changedCopy) == "tampered" &&
                        kept.Errors.Any(e => e.Contains("no longer matches")), "move opt-out compares reopened pairs with independent buffers");
                }

                string requested = Path.Combine(root, "requested.bin");
                Write(requested, 4097, 31);
                var request = CopyPlan.Make(new[] { requested }, changedTarget, CopyClash.Skip, 1, CancellationToken.None, move: true);
                var forced = CopyRun.Run(request, new CopyOptions { Move = true, SkipMoveVerification = true, Verify = true }, CancellationToken.None);
                check(forced.Verified && forced.Checked == 4097 && forced.Removed == 1 && !File.Exists(requested),
                    "an explicit verification request overrides the move opt-out");

                string folder = Path.Combine(root, "held-move"), target = Path.Combine(root, "held-target");
                string large = Path.Combine(folder, "held.bin"), there = Path.Combine(target, "held-move", "held.bin");
                Write(large, (1 << 20) + 1, 23);
                if (ntfs) SetStream(large, "notes", "stored");
                var job = CopyPlan.Make(new[] { folder }, target, CopyClash.Skip, 1, CancellationToken.None, move: true);
                int blocked = 0;
                var move = new CopyOptions { Move = true, BeforeRemoval = () =>
                {
                    foreach (string path in new[] { large, there })
                        try { using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }
                        catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { blocked++; }
                }};
                var done = CopyRun.Run(job, move, CancellationToken.None);
                check(done.Removed == 1 && !Directory.Exists(folder) && File.Exists(there) && (!ntfs ||
                    blocked == 2 && ReadStream(there, "notes") == "stored"), "move protects a verified pair until removal and releases its folder");

                // Deferred shell safety must still refuse protected roots synchronously in the pre-check
                // and keep every original if full SHGetKnownFolderPath verification ever rejects a move.
                string guardFile = Path.Combine(root, "deferred-safety.txt");
                string guardTarget = Path.Combine(root, "deferred-target");
                File.WriteAllText(guardFile, "safe");
                bool precheckOk = SafetyFast.PreCheckSafeToDefer(new List<(string, bool, bool)> { (guardFile, false, true) }, out string noBlock) && noBlock == null &&
                    !SafetyFast.PreCheckSafeToDefer(new List<(string, bool, bool)> { (guardFile, false, false) }, out _) &&
                    !SafetyFast.PreCheckSafeToDefer(new List<(string, bool, bool)> { (Safety.WindowsDir, true, true) }, out _) &&
                    !SafetyFast.PreCheckSafeToDefer(new List<(string, bool, bool)> { (Environment.GetFolderPath(Environment.SpecialFolder.Desktop), true, true) }, out _);
                var guardedPlan = CopyPlan.Make(new[] { guardFile }, guardTarget, CopyClash.Skip, 1, CancellationToken.None, move: true);
                guardedPlan.DeferredSafety = new List<(string, bool)> { (Safety.WindowsDir, true) };
                var guardedResult = CopyRun.Run(guardedPlan, new CopyOptions { Move = true }, CancellationToken.None);
                // (a refusal stops the copy, so the one file may or may not have been copied first: each copy made is kept)
                check(precheckOk && guardedResult.Removed == 0 && guardedResult.Kept == guardedResult.Files && !guardedResult.Stopped &&
                    guardedResult.Failed > 0 && File.Exists(guardFile),
                    "deferred safety pre-check rejects protected roots and blocks removal if full verification rejects");

                // A refusal of the full check stops the copy at once, even a paused one, keeps every original and is
                // reported as what it is, not as a stop.
                string many = Path.Combine(root, "deferred-many"), manyTarget = Path.Combine(root, "deferred-many-target");
                for (int i = 0; i < 100; i++) Write(Path.Combine(many, i + ".bin"), 4000, i);
                var manyPlan = CopyPlan.Make(new[] { many }, manyTarget, CopyClash.Skip, 4, CancellationToken.None, move: true);
                manyPlan.DeferredSafety = new List<(string, bool)> { (Safety.WindowsDir, true) };
                var held = new WorkPause();
                held.Set(true);
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                {
                    var refused = CopyRun.Run(manyPlan, new CopyOptions { Move = true, Pause = held }, limit.Token);
                    check(!limit.IsCancellationRequested && !refused.Stopped && refused.Files == 0 && refused.Removed == 0 &&
                        refused.Failed > 0 && refused.Errors.Exists(e => e.Contains("This is not moved.")) &&
                        Directory.GetFiles(many).Length == 100 && (!Directory.Exists(manyTarget) ||
                            Directory.GetFiles(manyTarget, "*", SearchOption.AllDirectories).Length == 0),
                        "a refusal of the full safety check stops a move at once and is not taken for a stop");
                }

                string[] shortList = Directory.GetFiles(many).Take(12).ToArray();
                var shortPlan = CopyPlan.Make(shortList, manyTarget, CopyClash.Skip, 4, default, move: true);
                shortPlan.DeferredSafety = new List<(string, bool)> { (Safety.WindowsDir, true) };
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                {
                    var refused = CopyRun.Run(shortPlan, new CopyOptions { Move = true, SkipMoveVerification = true, Pause = held }, limit.Token);
                    check(!limit.IsCancellationRequested && !refused.Stopped && refused.Files == 0 && refused.Removed == 0 &&
                        refused.Failed > 0 && refused.Errors.Exists(e => e.Contains("This is not moved.")) && shortList.All(File.Exists),
                        "short unverified move batches also run the full protection check while paused");
                }

                // A replacement cannot be taken back, so a move leaves its full check for later only while it
                // replaces nothing.
                bool safetyReady = SafetyFast.Ready;
                string replaced = Path.Combine(root, "deferred-replace.txt"), replaceTarget = Path.Combine(root, "deferred-replace-target");
                File.WriteAllText(replaced, "new");
                CopyPlan nothingReplaced, replacing;
                try
                {
                    SafetyFast.Ready = false;
                    nothingReplaced = CopyPlan.Make(new[] { replaced }, replaceTarget, CopyClash.Replace, 1, CancellationToken.None,
                        move: true, deferShellSafety: true);
                    Directory.CreateDirectory(replaceTarget);
                    File.WriteAllText(Path.Combine(replaceTarget, "deferred-replace.txt"), "old");
                    replacing = CopyPlan.Make(new[] { replaced }, replaceTarget, CopyClash.Replace, 1, CancellationToken.None,
                        move: true, deferShellSafety: true);
                }
                finally { SafetyFast.Ready = safetyReady; }
                check(safetyReady && nothingReplaced.Replaced == 0 && nothingReplaced.DeferredSafety != null &&
                    replacing.Replaced == 1 && replacing.DeferredSafety == null,
                    "a move checks in full before it is planned when it replaces a file");
            }
            finally { CopyPlan.OtherDriveForTests = other; }
        }

        static void StreamMoves(string root, Action<bool, string> check)
        {
            byte* record = stackalloc byte[64];
            *(long*)(record + 8) = 1;
            *(char*)(record + 24) = ':';
            *(char*)(record + 26) = 'x';
            bool Valid(int next, int bytes, int left)
            {
                *(int*)record = next;
                *(int*)(record + 4) = bytes;
                return CopyRun.StreamEntry(record, left, out _, out _, out _);
            }
            check(Valid(0, 4, 28) && Valid(32, 4, 64) && !Valid(0, 4, 20) && !Valid(0, 4, 27) &&
                !Valid(0, 3, 28) && !Valid(0, int.MaxValue, 64) && !Valid(24, 4, 64) && !Valid(29, 4, 64) &&
                !Valid(32, 4, 55), "the stream reader checks each header, UTF-16 length and aligned offset against the reply");

            string target = Path.Combine(root, "streams");
            string file = Path.Combine(root, "many.txt");
            Write(file, 52, 11);
            // Enough names to exceed the initial 64 KiB listing.
            string prefix = new string('a', 190);
            for (int i = 0; i < 170; i++) SetStream(file, prefix + i, "part " + i);
            var result = Copy(new[] { file }, target, CopyClash.Skip);
            string there = Path.Combine(target, "many.txt");
            bool complete = result.Files == 1;
            try
            {
                for (int i = 0; i < 170 && complete; i++)
                    complete = ReadStream(there, prefix + i) == "part " + i;
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException) { complete = false; }
            check(complete, "copy keeps named data even when its listing exceeds 64 KiB" + First(result));

            string notes = Path.Combine(root, "notes.txt"), download = Path.Combine(root, "download.txt");
            Write(notes, 100, 3);
            Write(download, 100, 4);
            SetStream(notes, "notes", "keep");
            SetStream(download, "Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            CopyPlan.OtherDriveForTests = true;
            try
            {
                var plan = CopyPlan.Make(new[] { notes, download }, target, CopyClash.Skip, 2, CancellationToken.None, move: true);
                result = CopyRun.Run(plan, new CopyOptions { Move = true, NoDestinationStreams = true }, CancellationToken.None);
                check(result.Failed == 1 && result.Removed == 1 && File.Exists(notes) && ReadStream(notes, "notes") == "keep" &&
                    !File.Exists(Path.Combine(target, "notes.txt")) && !File.Exists(download) && File.Exists(Path.Combine(target, "download.txt")),
                    "moving to a drive without streams preserves files with named data and still moves downloads");

                string sparse = Path.Combine(root, "sparse.bin"), copy = Path.Combine(target, "sparse.bin");
                Write(sparse, 8192, 6);
                using (var stream = File.OpenWrite(sparse))
                {
                    const uint SetSparse = 0x900C4;
                    check(Native.DeviceIoControl(stream.SafeFileHandle, SetSparse, null, 0, null, 0, out _, IntPtr.Zero),
                        "the test file is sparse so Windows handles the copy");
                }
                File.SetAttributes(sparse, FileAttributes.ReadOnly);
                result = Move(new[] { sparse }, target, CopyClash.Skip);
                check(result.Removed == 1 && !File.Exists(sparse) && File.Exists(copy) &&
                    (File.GetAttributes(copy) & FileAttributes.ReadOnly) != 0 && new FileInfo(copy).Length == 8192,
                    "a read-only sparse file can be moved across drives and stays read-only" + First(result));
            }
            finally { CopyPlan.OtherDriveForTests = false; }
        }

        // The read-back must catch extra bytes even when the whole prefix matches.
        static void TrailingData(string root, bool ntfs, Action<bool, string> check)
        {
            void Extend(string name, int size, bool cached = false, bool stream = false, bool move = false)
            {
                string source = Path.Combine(root, "extra", name + ".bin");
                string target = Directory.CreateDirectory(Path.Combine(root, "extra-out", name)).FullName;
                string existing = Path.Combine(target, Path.GetFileName(source));
                Write(source, stream ? 17 : size, 16);
                if (stream) SetStream(source, "notes", new string('n', size));
                File.WriteAllText(existing, "keep this copy");
                bool extended = false;
                CopyRun.AfterWriteForTests = (file, offset, length) =>
                {
                    if (offset + length == size)
                        extended = CopyNative.SetLength(file, size + 4096L) == 0;
                };
                CopyResult result;
                try
                {
                    CopyPlan.OtherDriveForTests = move;
                    result = move ? Move(new[] { source }, target, CopyClash.Replace) :
                        Copy(new[] { source }, target, CopyClash.Replace, options: new CopyOptions { Cached = cached });
                }
                finally
                {
                    CopyPlan.OtherDriveForTests = false;
                    CopyRun.AfterWriteForTests = null;
                }
                check(extended && result.Failed == 1 && result.Files == 0 && result.Moved == 0 && result.Removed == 0 &&
                    result.Errors.Count == 1 && result.Errors[0].Contains("did not read back") &&
                    Directory.GetFiles(target).Length == 1 && File.Exists(existing) &&
                    File.ReadAllText(existing) == "keep this copy" &&
                    File.Exists(source) && new FileInfo(source).Length == (stream ? 17 : size) &&
                    (!stream || ReadStream(source, "notes") == new string('n', size)),
                    "read back rejects trailing data before replacement: " + name);
            }

            Extend("one block", 64 << 10);
            Extend("multiple blocks", 2 << 20);
            Extend("cached", 12 << 10, cached: true);
            Extend("pipeline", (int)CopyRun.LargeFrom);
            Extend("move", 128 << 10, move: true);
            if (ntfs) Extend("named stream", 128 << 10, stream: true);
        }

        static void QueuedCopies(string root, string source, Action<bool, string> check)
        {
            // (where several threads can write one file at once, these are the ways for when they cannot)
            // The source is 33 MiB plus seven bytes, with a named stream. Force only
            // the cache decision so that a just-written fixture takes the direct path.
            string folder = Path.Combine(root, "queued"), target = Path.Combine(folder, Path.GetFileName(source));
            var direct = new CopyOptions { ForceColdSource = true, NoSpread = true, TimeSteps = true };
            bool excluded = false;
            CopyRun.AfterWriteForTests = (_, at, _) =>
            {
                if (at != 0) return;
                try { using var writer = File.Open(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { excluded = true; }
            };
            CopyResult result;
            try { result = Copy(new[] { source }, folder, CopyClash.Skip, false, direct); }
            finally { CopyRun.AfterWriteForTests = null; }
            int blocks = (Large + CopyRun.LargeChunk - 1) / CopyRun.LargeChunk;
            check(excluded && direct.QueuedWrites == blocks && result.Files == 1 && result.Failed == 0 &&
                result.Bytes == Large && Same(source, target) && ReadStream(target, "notes") == "large file notes",
                "queued reads exclude writers and preserve every block, the partial tail and named data" + First(result));

            check(result.How.Contains(blocks + " queued blocks, submitting reads ") &&
                result.How.Contains("waiting for reads ") && result.How.Contains("writing "),
                "single-file timings distinguish read submission, completion and ordered writes");
            string keep = "existing destination";
            File.WriteAllText(target, keep);
            bool OriginalKept() => File.Exists(source) && File.ReadAllText(target) == keep && Directory.GetFiles(folder).Length == 1;
            var failed = new CopyOptions { ForceColdSource = true, NoSpread = true, FailFlush = true };
            result = Copy(new[] { source }, folder, CopyClash.Replace, false, failed);
            check(failed.QueuedWrites == blocks && result.Failed == 1 && result.Files == 0 && OriginalKept(),
                "a failed flush after queued reads cannot replace an existing destination");
            var cancel = new CopyOptions { ForceColdSource = true, NoSpread = true };
            using var stop = new CancellationTokenSource();
            var plan = CopyPlan.Make(new[] { source }, folder, CopyClash.Replace, 1, CancellationToken.None);
            var stopping = new CopyProgress();
            CopyRun.AfterWriteForTests = (_, _, _) => stop.Cancel();
            try { result = CopyRun.Run(plan, cancel, stop.Token, stopping); }
            finally { CopyRun.AfterWriteForTests = null; }
            using (var opened = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None))
                check(cancel.QueuedWrites == 1 && result.Stopped && result.Files == 0 && OriginalKept() && opened.Length == Large,
                    "stopping with outstanding reads closes the reader and leaves the original destination alone");
            long reached = stopping.Bytes();
            check(reached > 0 && reached < Large, $"a stopped copy shows how far it got, not the whole file ({reached:N0} of {Large:N0} bytes)");
            var failure = new InvalidOperationException("Cannot start the checker.");
            bool refused = false;
            try
            {
                Copy(new[] { source }, folder, CopyClash.Replace, true, new CopyOptions
                {
                    ForceColdSource = true, NoSpread = true, BeforeLargeCheck = () => throw failure
                });
            }
            catch (InvalidOperationException ex) when (ex == failure) { refused = true; }
            using (var opened = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None))
                check(refused && OriginalKept() && opened.Length == Large,
                    "a failed checker start drains the reader, releases the source and preserves the existing destination");
            var verified = new CopyOptions { ForceColdSource = true, NoSpread = true };
            result = Copy(new[] { source }, folder, CopyClash.Replace, true, verified);
            check(verified.QueuedWrites == 0 && result.Verified && result.Checked == result.Bytes + result.StreamBytes &&
                result.Files == 1 && Same(source, target), "verification still reads back the entire file and named data");

            // Ordinary workers share the queue code but own just two buffers each.
            string input = Path.Combine(root, "queued-ordinary"), output = Path.Combine(root, "queued-ordinary-out");
            string[] files = { Path.Combine(input, "aligned"), Path.Combine(input, "tail"), Path.Combine(input, "short") };
            Write(files[0], 8 << 20, 1);
            Write(files[1], (9 << 20) + 7, 2);
            Write(files[2], (8 << 20) - 1, 3);
            SetStream(files[1], "notes", "ordinary file notes");
            var ordinary = new CopyOptions { NameAtOnce = true, ForceColdSource = true, NoSpread = true, TimeSteps = true };
            result = Copy(files, output, CopyClash.Skip, false, ordinary);
            check(result.Failed == 0 && result.Files == 3 && ordinary.QueuedWrites == 18 &&
                files.All(f => Same(f, Path.Combine(output, Path.GetFileName(f)))) &&
                ReadStream(Path.Combine(output, "tail"), "notes") == "ordinary file notes",
                "ordinary reads overlap from eight MiB and preserve the tail and named data");

            string interrupted = Path.Combine(root, "queued-ordinary-stop");
            plan = CopyPlan.Make(new[] { files[1] }, interrupted, CopyClash.Skip, 1, CancellationToken.None);
            using var cancelRead = new CancellationTokenSource();
            var partial = new CopyOptions { ForceColdSource = true, NoSpread = true, NameAtOnce = true };
            CopyRun.AfterWriteForTests = (_, _, _) => cancelRead.Cancel();
            try { result = CopyRun.Run(plan, partial, cancelRead.Token); }
            finally { CopyRun.AfterWriteForTests = null; }
            using (var opened = File.Open(files[1], FileMode.Open, FileAccess.Read, FileShare.None))
                check(partial.QueuedWrites == 1 && result.Stopped && result.Files == 0 && opened.Length == (9 << 20) + 7 &&
                    !Directory.EnumerateFileSystemEntries(interrupted).Any(),
                    "stopping an ordinary queued copy drains the pending read and removes its partial file");

            var single = new[] { files[0] };
            plan = CopyPlan.Make(single, interrupted, CopyClash.Skip, 1, CancellationToken.None);
            var items = new CopyItems(plan, single);
            var skip = new CopyOptions { Items = items, ForceColdSource = true, NoSpread = true, NameAtOnce = true };
            CopyRun.AfterWriteForTests = (_, at, n) => { if (at + n == plan.Bytes) items.Set(0, CopyItems.Off); };
            try { result = CopyRun.Run(plan, skip, CancellationToken.None); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(skip.QueuedWrites == 8 && result.TakenOff == 1 && result.Files == 0 && result.Failed == 0 &&
                !Directory.EnumerateFileSystemEntries(interrupted).Any(),
                "taking an item off during its final queued write discards the unfinished file");
        }

        /// <summary>A mixed selection read the way a hard drive is read - its files in the order they lie on the
        /// drive, a large file's blocks asked for ahead - on whatever drive the fixtures run.</summary>
        static void DiskReads(string root, string large, Action<bool, string> check)
        {
            string home = Path.Combine(root, "disk-read"), tree = Path.Combine(home, "set");
            // sizes around every boundary of that way of reading, in two folders
            int[] sizes = { 0, 1, 300, 4096, 70_000, (1 << 20) - 1, 1 << 20, (1 << 20) + 1, (4 << 20) - 4096, 4 << 20, (4 << 20) + 5, 9 << 20 };
            for (int i = 0; i < sizes.Length; i++) Write(Path.Combine(tree, i % 2 == 0 ? "a" : "b", "f" + i + ".bin"), sizes[i], 40 + i);
            string first = Path.Combine(tree, "a", "large.bin");
            File.Copy(large, first);                                     // 33 MiB and seven bytes, with its notes
            Write(Path.Combine(tree, "b", "whole.bin"), 34 << 20, 77);   // ends with a whole block
            int files = sizes.Length + 2, placed = sizes.Count(s => s >= 4096) + 2;
            bool Notes(string folder) => ReadStream(Path.Combine(folder, "a", "large.bin"), "notes") == "large file notes";
            bool nvme = VolumeInfo.ForPath(root).BusType == "NVMe";
            string differs;
            foreach (bool verify in new[] { false, true })
            {
                string to = Path.Combine(home, verify ? "checked" : "plain"), copy = Path.Combine(to, "set");
                bool excluded = false;
                CopyRun.AfterWriteForTests = (_, at, _) =>
                {
                    if (at != 3 << 20) return;      // (only a large file is written in blocks of 1 MiB)
                    try { using var writer = File.Open(first, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
                    catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { excluded = true; }
                };
                CopyResult result;
                try { result = Copy(new[] { tree }, to, CopyClash.Skip, verify, new CopyOptions { DiskSource = true, ForceColdSource = true, TimeSteps = true }); }
                finally { CopyRun.AfterWriteForTests = null; }
                check(result.How.Contains("read in the order its files lie on it") && result.How.Contains(", " + placed + " files placed") &&
                    result.Workers == 8 && result.LargeAtOnce == 1,
                    "files read as from a hard drive are handed out by their place on it, eight at once: " + result.How);
                // (a plain copy hands a file under 64 KiB to the cache; one that waits for a hard drive need not)
                if (nvme && !verify)
                    check(result.How.Contains("past the cache from ") && !result.How.Contains("past the cache from " + (64 << 10) + " bytes"),
                        "a plain copy read as from a hard drive sends its short files straight to an NVMe drive: " + result.How);
                check(excluded && result.Files == files && result.Failed == 0 && result.Verified == verify &&
                    (!verify || result.Checked == result.Bytes + result.StreamBytes) && SameTree(tree, copy, out differs) && Notes(copy),
                    "reads queued on a hard drive keep writers out and every byte, tail and named stream, read back " + verify + First(result));
            }

            {
                string to = Path.Combine(home, "slow-index"), copy = Path.Combine(to, "set");
                var result = Copy(new[] { tree }, to, CopyClash.Skip, true, new CopyOptions { DiskSource = true, SlowIndex = true, TimeSteps = true });
                check((result.How.Contains(", 0 files placed") || result.How.Contains(", 1 files placed")) && result.Files == files && result.Failed == 0 && result.Verified &&
                    SameTree(tree, copy, out differs) && Notes(copy),
                    "a hard drive slow to say where its files lie is asked once, and the rest are copied in the plan's order" + First(result));
            }

            {
                string to = Path.Combine(home, "stopped"), copy = Path.Combine(to, "set");
                using var stop = new CancellationTokenSource();
                var plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Skip, 4, CancellationToken.None);
                CopyRun.AfterWriteForTests = (_, at, _) => { if (at == 3 << 20) stop.Cancel(); };
                CopyResult result;
                try { result = CopyRun.Run(plan, new CopyOptions { DiskSource = true, ForceColdSource = true }, stop.Token); }
                finally { CopyRun.AfterWriteForTests = null; }
                bool whole = Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).All(f => Same(f, tree + f.Substring(copy.Length)));
                using (File.Open(first, FileMode.Open, FileAccess.Read, FileShare.None))
                    check(result.Stopped && result.Files < files && whole,
                        "stopping with a hard drive's reads on their way leaves whole copies only and lets go of the original");
                result = Copy(new[] { tree }, to, CopyClash.Skip, true, new CopyOptions { DiskSource = true });
                check(result.Failed == 0 && result.Files + result.Skipped == files && SameTree(tree, copy, out differs) && Notes(copy),
                    "the rest of a stopped hard drive copy is copied by the next run" + First(result));
            }

            bool other = CopyPlan.OtherDriveForTests;
            CopyPlan.OtherDriveForTests = true;
            try
            {
                // Keep the small pair and the queued reader's original protected until the
                // destination confirms the whole move. A failed confirmation must release both.
                string refused = Path.Combine(home, "refused");
                string small = Path.Combine(tree, "a", "f4.bin");
                var picked = new[] { small, first };
                var pending = CopyPlan.Make(picked, refused, CopyClash.Skip, 4, CancellationToken.None, move: true);
                int blocked = 0;
                var guarded = new CopyOptions
                {
                    Move = true, DiskSource = true, ForceColdSource = true, ForceFileFlush = true, FailMarkerFlush = true,
                    BeforeRemoval = () =>
                    {
                        foreach (string path in picked)
                            foreach (string file in new[] { path, Path.Combine(refused, Path.GetFileName(path)) })
                                try { using var writer = File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
                                catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { blocked++; }
                    }
                };
                var failed = CopyRun.Run(pending, guarded, CancellationToken.None);
                check(blocked == 4 && failed.Verified && failed.Checked == pending.Bytes + failed.StreamBytes &&
                    failed.StreamBytes > 0 && failed.Kept == 2 && failed.Removed == 0 && picked.All(File.Exists),
                    "a hard drive move protects both pairs and keeps every original if the final flush fails" + First(failed));
                foreach (string path in picked)
                    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }

                string to = Path.Combine(home, "moved"), kept = Path.Combine(home, "plain", "set");
                var plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Skip, 4, CancellationToken.None, move: true);
                var result = CopyRun.Run(plan, new CopyOptions { Move = true, DiskSource = true }, CancellationToken.None);
                check(result.Failed == 0 && !Directory.Exists(tree) && SameTree(kept, Path.Combine(to, "set"), out differs) &&
                    Notes(Path.Combine(to, "set")), "a move read as from a hard drive removes its originals once every copy is whole" + First(result));
            }
            finally { CopyPlan.OtherDriveForTests = other; }
        }

        /// <summary>The whole way a copy takes to or from a drive on USB - two files at once on a stick, eight to
        /// a disk, one large file at a time, no write left for later - on whatever drive the fixtures run.</summary>
        static void RemovableDrives(string root, string large, Action<bool, string> check)
        {
            string home = Path.Combine(root, "usb"), tree = Path.Combine(home, "set");
            int[] sizes = { 0, 1, 511, 512, 4096, 70_000, (1 << 20) + 1, 5 << 20, 100, 8192, 200_000, 3000 };
            for (int i = 0; i < sizes.Length; i++) Write(Path.Combine(tree, i % 2 == 0 ? "a" : "b", "f" + i + ".bin"), sizes[i], 60 + i);
            string first = Path.Combine(tree, "a", "large.bin");
            File.Copy(large, first);                                     // 33 MiB and seven bytes, with its notes
            int files = sizes.Length + 1;
            bool Notes(string folder) => ReadStream(Path.Combine(folder, "a", "large.bin"), "notes") == "large file notes";
            string differs;
            foreach (bool verify in new[] { false, true })
            {
                string to = Path.Combine(home, verify ? "checked" : "plain"), copy = Path.Combine(to, "set");
                // (the two settings that leave a write for later are asked for, and must not apply)
                var result = Copy(new[] { tree }, to, CopyClash.Skip, verify,
                    new CopyOptions { Removable = true, NameAtOnce = true, AllowWriteBehind = true, TimeSteps = true });
                check(result.Workers == 2 && result.LargeAtOnce == 1 && result.How.StartsWith("past the cache from ", StringComparison.Ordinal),
                    "a stick on USB gets two files at once, one large file at a time, and no background writes: " + result.How);
                check(result.Files == files && result.Failed == 0 && result.Verified == verify &&
                    (!verify || result.Checked == result.Bytes + result.StreamBytes) && SameTree(tree, copy, out differs) && Notes(copy),
                    "every byte, tail and named stream reaches a drive on USB, read back " + verify + First(result));
            }

            {
                // a disk on USB, an SSD in an enclosure or a hard drive: more short files at once, the rest as on a stick
                string to = Path.Combine(home, "disk"), copy = Path.Combine(to, "set");
                var result = Copy(new[] { tree }, to, CopyClash.Skip, false,
                    new CopyOptions { Removable = true, UsbDisk = true, NameAtOnce = true, AllowWriteBehind = true, TimeSteps = true });
                check(result.Workers == 8 && result.LargeAtOnce == 1 && result.How.StartsWith("past the cache from ", StringComparison.Ordinal),
                    "a disk on USB gets eight files at once, one large file at a time, and no background writes: " +
                    result.Workers + " at once, " + result.How);
                check(result.Files == files && result.Failed == 0 && SameTree(tree, copy, out differs) && Notes(copy),
                    "every byte, tail and named stream reaches a disk on USB" + First(result));
            }

            {
                // a changed original replaces its copy, the rest is left alone
                string to = Path.Combine(home, "plain"), copy = Path.Combine(to, "set");
                Write(Path.Combine(tree, "b", "f5.bin"), 90_001, 99);
                var result = Copy(new[] { tree }, to, CopyClash.Replace, true, new CopyOptions { Removable = true });
                check(result.Failed == 0 && SameTree(tree, copy, out differs) && Notes(copy),
                    "replacing files on a drive on USB leaves every copy whole" + First(result));
            }

            {
                string to = Path.Combine(home, "stopped"), copy = Path.Combine(to, "set");
                using var stop = new CancellationTokenSource();
                var plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Skip, 4, CancellationToken.None);
                CopyRun.AfterWriteForTests = (_, at, _) => { if (at == 3 << 20) stop.Cancel(); };
                CopyResult result;
                try { result = CopyRun.Run(plan, new CopyOptions { Removable = true }, stop.Token); }
                finally { CopyRun.AfterWriteForTests = null; }
                bool whole = !Directory.Exists(copy) || Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).All(f => Same(f, tree + f.Substring(copy.Length)));
                using (File.Open(first, FileMode.Open, FileAccess.Read, FileShare.None))
                    check(result.Stopped && result.Files < files && whole,
                        "stopping a copy to a drive on USB leaves whole copies only and lets go of the original");
                result = Copy(new[] { tree }, to, CopyClash.Skip, true, new CopyOptions { Removable = true });
                check(result.Failed == 0 && result.Files + result.Skipped == files && SameTree(tree, copy, out differs) && Notes(copy),
                    "the rest of a stopped copy to a drive on USB is copied by the next run" + First(result));
            }

            bool other = CopyPlan.OtherDriveForTests;
            CopyPlan.OtherDriveForTests = true;
            try
            {
                // (asked to remove originals before the writes finish: a drive on USB never does)
                string to = Path.Combine(home, "moved"), kept = Path.Combine(home, "plain", "set");
                var plan = CopyPlan.Make(new[] { tree }, to, CopyClash.Skip, 4, CancellationToken.None, move: true);
                var result = CopyRun.Run(plan, new CopyOptions { Move = true, Removable = true, SkipMoveVerification = true, SkipMoveFlush = true },
                    CancellationToken.None);
                check(!result.SkippedMoveFlush, "a move to a drive on USB waits for the drive before an original goes");
                check(result.Failed == 0 && !Directory.Exists(tree) && SameTree(kept, Path.Combine(to, "set"), out differs) &&
                    Notes(Path.Combine(to, "set")), "a move to a drive on USB removes its originals once every copy is whole" + First(result));
            }
            finally { CopyPlan.OtherDriveForTests = other; }
        }

        /// <summary>A folder that compresses its files gets Windows' own copy, also when one large file is all
        /// that was picked.</summary>
        static unsafe void CompressingFolder(string root, string large, Action<bool, string> check)
        {
            string to = Path.Combine(root, "compressing");
            Directory.CreateDirectory(to);
            short format = 1;   // COMPRESSION_FORMAT_DEFAULT
            using (var folder = Native.CreateFileW(to, 0xC0000000, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING,
                       Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                if (folder.IsInvalid || !Native.DeviceIoControl(folder, 0x9C040 /* FSCTL_SET_COMPRESSION */, &format, 2, null, 0, out _, IntPtr.Zero))
                    return;   // (a drive that does not compress)
            int blocks = 0;
            CopyRun.AfterWriteForTests = (_, _, _) => Interlocked.Increment(ref blocks);
            CopyResult result;
            try { result = Copy(new[] { large }, to, CopyClash.Skip, true); }
            finally { CopyRun.AfterWriteForTests = null; }
            string copy = Path.Combine(to, Path.GetFileName(large));
            check(blocks == 0 && result.Failed == 0 && result.Files == 1 && Same(large, copy) && ReadStream(copy, "notes") == "large file notes",
                "one large file alone goes into a compressing folder by Windows' own copy, whole and with its notes" + First(result));
        }

        static void PairedCopies(string root, string first, Action<bool, string> check)
        {
            string second = Path.Combine(root, "paired.bin");
            Write(second, Large + 11, 27);
            var sources = new[] { first, second };
            string folder = Path.Combine(root, "paired-out");
            string a = Path.Combine(folder, Path.GetFileName(first)), b = Path.Combine(folder, Path.GetFileName(second));
            bool Intact() => Same(first, a) && Same(second, b) && ReadStream(a, "notes") == "large file notes";
            foreach (bool prepared in new[] { true, false })
            {
                var settings = new CopyOptions { SourcePrepared = prepared, ForceColdSource = !prepared, NoSpread = true };
                var result = Copy(sources, folder, CopyClash.Replace, false, settings);
                long limit = prepared ? 4L << 20 : 16L << 20;
                check(result.LargeAtOnce == 2 && result.TransferBufferBytes > 0 && result.TransferBufferBytes <= limit &&
                    result.Files == 2 && result.Failed == 0 && !result.Verified && Intact(),
                    "paired copies keep both partial tails and the named stream within the buffer limit, prepared " + prepared);
            }

            File.WriteAllText(a, "keep first");
            File.WriteAllText(b, "keep second");
            bool Kept() => File.ReadAllText(a) == "keep first" && File.ReadAllText(b) == "keep second" &&
                Directory.GetFiles(folder).Length == 2 && File.Exists(first) && File.Exists(second);
            var failed = Copy(sources, folder, CopyClash.Replace, false, new CopyOptions { SourcePrepared = true, FailFlush = true });
            check(failed.Failed == 2 && failed.Files == 0 && Kept(), "a failed flush preserves both previous destinations");

            using var stop = new CancellationTokenSource();
            var plan = CopyPlan.Make(sources, folder, CopyClash.Replace, 4, stop.Token);
            CopyRun.AfterWriteForTests = (_, _, _) => stop.Cancel();
            CopyResult stopped;
            try { stopped = CopyRun.Run(plan, new CopyOptions { SourcePrepared = true }, stop.Token); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(stopped.Stopped && stopped.Files == 0 && Kept(), "stopping a paired copy leaves no partial files");
            var verified = Copy(sources, folder, CopyClash.Replace, true, new CopyOptions { SourcePrepared = true });
            check(verified.Verified && verified.Files == 2 && verified.Checked == verified.Bytes + verified.StreamBytes &&
                verified.StreamBytes > 0 && Intact(), "paired verification checks both primary streams and named data");
        }

        static void SmallFolderQueue(string root, Action<bool, string> check)
        {
            string tree = Path.Combine(root, "small-folders");
            var files = Enumerable.Range(0, 512).Select(i => Path.Combine(tree, (i % 16).ToString(), i + ".bin")).ToArray();
            for (int i = 0; i < files.Length; i++) Write(files[i], 4097 + i, i);
            foreach (int limit in new[] { 0, 12 })
            {
                string to = Path.Combine(root, "small-queue-" + limit);
                var settings = new CopyOptions { NameAtOnce = true, AllowWriteBehind = true, FileLimit = limit };
                var result = Copy(files, to, CopyClash.Skip, false, settings);
                check((limit == 0 ? result.Workers > 0 && result.Workers <= 8 : result.Workers == limit) &&
                    result.Files == files.Length && result.Failed == 0 && result.Skipped == 0 &&
                    files.All(file => Same(file, Path.Combine(to, Path.GetFileName(file)))),
                    "a tree of small files keeps every byte with Auto or an explicit worker limit of " + limit);
            }
        }

        static void MixedBatches(string root, string source, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "mixed-batches");
            string other = Path.Combine(folder, "second.bin");
            Directory.CreateDirectory(folder);
            File.Copy(source, other);
            int[] sizes = { 0, 1, 511, 512, 513, 1023, 1024, 2047, 2048, 4095, 4096, 4097, 8191, 8193, 65535, 65536, 65537 };
            var small = sizes.Select((size, i) => Path.Combine(folder, i + ".dat")).ToArray();
            for (int i = 0; i < sizes.Length; i++) Write(small[i], sizes[i], i);
            SetStream(small[4], "note", "metadata");

            // With one ordinary worker and two large workers the two files can
            // share a batch, or be in different folders. No batch may run twice.
            string first = Path.Combine(folder, "first.bin");
            File.Copy(source, first);
            foreach (bool together in new[] { true, false })
            {
                string target = Path.Combine(root, together ? "together" : "apart");
                var selection = small.Concat(new[] { together ? first : source, other }).ToArray();
                var plan = CopyPlan.Make(selection, target, CopyClash.Skip, 4, CancellationToken.None);
                var result = CopyRun.Run(plan, new CopyOptions { FileLimit = 3, Verify = !together }, CancellationToken.None);
                check(result.LeadingBatches == (together ? 1 : 2) && result.LargeAtOnce == 2 &&
                    result.Workers == 1 && result.Failed == 0 && result.Skipped == 0 &&
                    result.Files == selection.Length && result.Bytes == plan.Bytes && result.Verified == !together &&
                    selection.All(file => Same(file, Path.Combine(target, Path.GetFileName(file)))) &&
                    ReadStream(Path.Combine(target, Path.GetFileName(small[4])), "note") == "metadata",
                    "priority batches copy each file once, with exact lengths and named data, together " + together);
            }

            // Two early batches and additional folder workers. A reduced pool still
            // has to copy every last byte, including the unaligned tails and streams.
            {
                string target = Path.Combine(root, "mixed-pipeline");
                var selection = small.Concat(new[] { source, other }).ToArray();
                var plan = CopyPlan.Make(selection, target, CopyClash.Skip, 4, CancellationToken.None);
                var result = CopyRun.Run(plan, new CopyOptions { FileLimit = 6, NoSpread = true }, CancellationToken.None);
                check(result.LeadingBatches == 2 && result.Workers == 4 && result.LargeAtOnce == 2 &&
                    result.TransferBufferBytes > 0 && result.TransferBufferBytes <= (8L << 20) &&
                    !result.Verified && result.Failed == 0 && result.Skipped == 0 &&
                    result.Files == selection.Length && result.Bytes == plan.Bytes &&
                    selection.All(file => Same(file, Path.Combine(target, Path.GetFileName(file)))) &&
                    ReadStream(Path.Combine(target, Path.GetFileName(source)), "notes") == "large file notes" &&
                    ReadStream(Path.Combine(target, Path.GetFileName(small[4])), "note") == "metadata",
                    "mixed batches overlap both large files with four folder workers within eight MiB of pipeline buffers");
            }

            // Fill one ordinary batch with enough data to cover both tiny files.
            // Verify sector padding never becomes part of a file or its named data.
            {
                string target = Path.Combine(root, "verified-mixed-batch");
                var extra = Enumerable.Range(0, 128 - small.Length).Select(i => Path.Combine(folder, "extra-" + i)).ToArray();
                for (int i = 0; i < extra.Length; i++) Write(extra[i], 20 << 10, i);
                var selection = small.Concat(extra).Concat(new[] { source }).ToArray();
                var plan = CopyPlan.Make(selection, target, CopyClash.Skip, 4, CancellationToken.None);
                var result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
                check(CopyRun.DirectTinyFiles(plan, 4096, 512) && result.Verified && result.Files == selection.Length &&
                    result.Failed == 0 && result.Checked == plan.Bytes + result.StreamBytes && result.StreamBytes > 0 &&
                    selection.All(file => Same(file, Path.Combine(target, Path.GetFileName(file)))) &&
                    ReadStream(Path.Combine(target, Path.GetFileName(small[4])), "note") == "metadata",
                    "a verified mixed batch checks every byte and preserves tiny files, tails and named data");
            }

            string moved = Path.Combine(root, "moved-batches");
            var moving = small.Concat(new[] { first, other }).ToArray();
            CopyPlan.OtherDriveForTests = true;
            try
            {
                string paired = Path.Combine(root, "paired-marker-failure");
                var pair = new[] { first, other };
                var pairedPlan = CopyPlan.Make(pair, paired, CopyClash.Skip, 4, CancellationToken.None, move: true);
                var unconfirmed = CopyRun.Run(pairedPlan, new CopyOptions { Move = true, ForceFileFlush = true,
                    FailMarkerFlush = true }, CancellationToken.None);
                check(unconfirmed.Verified && unconfirmed.Checked == pairedPlan.Bytes + unconfirmed.StreamBytes &&
                    unconfirmed.GroupedFlushes == 0 && unconfirmed.Removed == 0 && unconfirmed.Kept == pair.Length &&
                    unconfirmed.ErrorCount > 0 && pair.All(file => Same(file, Path.Combine(paired, Path.GetFileName(file)))),
                    "a failed drive confirmation keeps both verified large originals without a small-file group");

                // A mixed move where the ordinary files account for most of the bytes.
                // Both large readers keep their own buffers until their checks complete.
                string mixed = Path.Combine(root, "mixed-marker-failure");
                var batch = Enumerable.Range(0, 3).Select(i => Path.Combine(folder, "medium-" + i)).ToArray();
                for (int i = 0; i < batch.Length; i++) Write(batch[i], (23 << 20) + i, i + 1);
                var group = pair.Concat(batch).ToArray();
                var mixedPlan = CopyPlan.Make(group, mixed, CopyClash.Skip, 4, CancellationToken.None, move: true);
                var held = CopyRun.Run(mixedPlan, new CopyOptions { Move = true, ForceFileFlush = true,
                    FailMarkerFlush = true }, CancellationToken.None);
                check(held.LargeAtOnce == 2 && held.TransferBufferBytes > 0 && held.TransferBufferBytes <= (24L << 20) &&
                    held.Verified && held.Checked == mixedPlan.Bytes + held.StreamBytes && held.StreamBytes > 0 &&
                    held.Removed == 0 && held.Kept == group.Length && held.ErrorCount > 0 &&
                    group.All(file => Same(file, Path.Combine(mixed, Path.GetFileName(file)))),
                    "two verified pipelines use at most 24 MiB and keep every original on failed confirmation");

                var plan = CopyPlan.Make(moving, moved, CopyClash.Skip, 4, CancellationToken.None, move: true);
                var failed = CopyRun.Run(plan, new CopyOptions { FileLimit = 3, Move = true, ForceFileFlush = true, FailFlush = true }, CancellationToken.None);
                check(failed.Removed == 0 && failed.Failed > 0 && moving.All(File.Exists) &&
                    !Directory.EnumerateFileSystemEntries(moved).Any(), "failed move flushes keep originals and clean up pending targets");
                plan = CopyPlan.Make(moving, moved, CopyClash.Skip, 4, CancellationToken.None, move: true);
                int blocked = 0;
                void CheckLocks(string file, string destination)
                {
                    foreach (string path in new[] { file, Path.Combine(destination, Path.GetFileName(file)) })
                        try { using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }
                        catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { blocked++; }
                }
                var guarded = new CopyOptions { FileLimit = 3, Move = true, ForceFileFlush = true,
                    NameAtOnce = true, AllowWriteBehind = true, BeforeRemoval = () => CheckLocks(small[4], moved) };
                var result = CopyRun.Run(plan, guarded, CancellationToken.None);
                check(result.GroupedFlushes > 0, "direct moves group flushes without a volume handle");
                check(blocked == 2 && !result.SkippedMoveFlush && result.StreamBytes > 0 &&
                    result.Checked == result.Bytes + result.StreamBytes,
                    "verified grouped moves keep both files locked through removal and check every byte");
                check(result.LeadingBatches == 1 && result.Verified && !result.Buffered && result.Failed == 0 &&
                    result.Removed == moving.Length && result.Kept == 0 && moving.All(file => !File.Exists(file) &&
                        Same(Path.Combine(root, "together", Path.GetFileName(file)), Path.Combine(moved, Path.GetFileName(file)))) &&
                    ReadStream(Path.Combine(moved, Path.GetFileName(small[4])), "note") == "metadata",
                    "mixed moves verify the priority batch and visit every original again for removal");

                // At the NVMe group limit every pair must stay protected until the
                // drive confirms the writes. A failed final flush must release them all.
                string project = Path.Combine(root, "move-project"), copies = Path.Combine(root, "move-project-out");
                var files = Enumerable.Range(0, 1024).Select(i => Path.Combine(project, i + ".bin")).ToArray();
                for (int i = 0; i < files.Length; i++) Write(files[i], 4097, i);
                plan = CopyPlan.Make(files, copies, CopyClash.Skip, 4, CancellationToken.None, move: true);
                blocked = 0;
                failed = CopyRun.Run(plan, new CopyOptions
                {
                    Move = true, ForceFileFlush = true, FailMarkerFlush = true,
                    BeforeRemoval = () => { foreach (string file in files) CheckLocks(file, copies); }
                }, CancellationToken.None);
                check(failed.Verified && failed.Checked == plan.Bytes && failed.GroupedFlushes == files.Length &&
                    blocked == 2 * files.Length && failed.Removed == 0 && failed.Kept == files.Length && failed.ErrorCount > 0 &&
                    files.All(file => Same(file, Path.Combine(copies, Path.GetFileName(file)))),
                    "a verified NVMe move locks all 1,024 pairs and keeps every original on a failed final flush");

                string next = Path.Combine(root, "moved-no-readback");
                var inputs = moving.Select(f => Path.Combine(moved, Path.GetFileName(f))).ToArray();
                var fast = new CopyOptions { Move = true, SkipMoveVerification = true, FileLimit = 3, NameAtOnce = true,
                    AllowWriteBehind = true, ForceFileFlush = true, FailFlush = true };
                plan = CopyPlan.Make(inputs, next, CopyClash.Skip, 4, CancellationToken.None, move: true);
                failed = CopyRun.Run(plan, fast, CancellationToken.None);
                check(!failed.Verified && !failed.Buffered && failed.Removed == 0 && failed.Failed > 0 && inputs.All(File.Exists) &&
                    !Directory.EnumerateFileSystemEntries(next).Any(), "move opt-out cannot skip a failed flush or remove originals");
                fast.FailFlush = false;
                fast.ShortMarker = true;
                plan = CopyPlan.Make(inputs, next, CopyClash.Skip, 4, CancellationToken.None, move: true);
                failed = CopyRun.Run(plan, fast, CancellationToken.None);
                check(failed.Removed == 0 && failed.Kept == inputs.Length && inputs.All(File.Exists),
                    "move opt-out keeps every original when the destination barrier fails");
                var drive = VolumeInfo.ForPath(root);
                bool aligned = drive.ClusterSize == 4096 && (drive.SectorSize == 512 || drive.SectorSize == 4096);
                check(fast.MarkerBytes == (aligned ? 4096u : 1u) && Directory.EnumerateFiles(next).Count() == inputs.Length,
                    "a short final write rejects the entire move and removes the check file");
                fast.ShortMarker = false;
                fast.FailMarkerFlush = true;
                next = Path.Combine(root, "moved-marker-failure");
                plan = CopyPlan.Make(inputs, next, CopyClash.Skip, 4, CancellationToken.None, move: true);
                failed = CopyRun.Run(plan, fast, CancellationToken.None);
                check(failed.Removed == 0 && failed.Kept == inputs.Length && failed.ErrorCount > 0 &&
                    Directory.EnumerateFiles(next).Count() == inputs.Length &&
                    inputs.All(file => Same(file, Path.Combine(next, Path.GetFileName(file)))) &&
                    ReadStream(inputs[4], "note") == "metadata",
                    "a failed final flush keeps all originals and named data after successful per-file flushes");
                fast.FailMarkerFlush = false;
                next = Path.Combine(root, "moved-final");
                blocked = 0;
                fast.BeforeRemoval = () => CheckLocks(inputs[4], next);
                plan = CopyPlan.Make(inputs, next, CopyClash.Skip, 4, CancellationToken.None, move: true);
                result = CopyRun.Run(plan, fast, CancellationToken.None);
                check(!result.Verified && result.Checked == 0 && !result.Buffered && result.GroupedFlushes > 0 &&
                    result.Removed == inputs.Length && result.Kept == 0 && result.Failed == 0 && blocked == 2 &&
                    inputs.All(file => !File.Exists(file) && Same(Path.Combine(root, "together", Path.GetFileName(file)),
                        Path.Combine(next, Path.GetFileName(file)))) && ReadStream(Path.Combine(next, Path.GetFileName(small[4])), "note") == "metadata",
                    "move opt-out still protects both files, enforces exact lengths and preserves named data");

                // Named streams still need confirmation. A failure must keep the original intact.
                var early = new CopyOptions { Move = true, SkipMoveVerification = true, SkipMoveFlush = true,
                    ForceFileFlush = true, FailFlush = true, ShortMarker = true };
                string named = Path.Combine(next, Path.GetFileName(small[4]));
                string rejected = Path.Combine(root, "failed-early-stream");
                plan = CopyPlan.Make(new[] { named }, rejected, CopyClash.Skip, 1, default, move: true);
                failed = CopyRun.Run(plan, early, default);
                check(failed.Failed == 1 && failed.Removed == 0 && Same(Path.Combine(root, "together", Path.GetFileName(named)), named) &&
                    ReadStream(named, "note") == "metadata" && !Directory.EnumerateFileSystemEntries(rejected).Any(),
                    "a stream flush failure keeps the original and removes the incomplete target");

                string single = Path.Combine(root, "direct-original.dat");
                Write(single, 4097, 13);
                var expectedBytes = File.ReadAllBytes(single);
                string target = Path.Combine(root, "direct-single");
                plan = CopyPlan.Make(new[] { single }, target, CopyClash.Skip, 1, default, move: true);
                result = CopyRun.Run(plan, early, default);
                check(result.SkippedMoveFlush && result.Removed == 1 && result.Failed == 0 && !File.Exists(single) &&
                    File.ReadAllBytes(Path.Combine(target, Path.GetFileName(single))).SequenceEqual(expectedBytes),
                    "a new direct move skips both the optional file flush and the final marker");

                // Exercise both data paths with the two independent opt-outs.
                inputs = moving.Where(f => Path.GetFileName(f) != "0.dat")
                    .Select(f => Path.Combine(next, Path.GetFileName(f))).ToArray();
                next = Path.Combine(root, "direct-move");
                fast.SkipMoveFlush = fast.ShortMarker = true;
                blocked = 0;
                plan = CopyPlan.Make(inputs, next, CopyClash.Skip, 4, CancellationToken.None, move: true);
                result = CopyRun.Run(plan, fast, CancellationToken.None);
                check(result.SkippedMoveFlush && !result.Verified && result.GroupedFlushes == 0 &&
                    result.Removed == inputs.Length && result.Kept == 0 && result.Failed == 0 && blocked == 2 &&
                    inputs.All(file => !File.Exists(file) && Same(Path.Combine(root, "together", Path.GetFileName(file)),
                        Path.Combine(next, Path.GetFileName(file)))) && ReadStream(Path.Combine(next, Path.GetFileName(small[4])), "note") == "metadata",
                    "skipping write confirmation still locks both sides, preserves streams and moves the exact bytes");
                fast.BeforeRemoval = null;
                fast.FailFlush = true;
                var sample = Path.Combine(next, Path.GetFileName(small[5]));
                string old = Path.Combine(root, "protected-move");
                string existing = Path.Combine(old, Path.GetFileName(sample));
                Write(existing, 73, 12);
                var saved = File.ReadAllBytes(existing);
                plan = CopyPlan.Make(new[] { sample }, old, CopyClash.Replace, 1, default, move: true);
                failed = CopyRun.Run(plan, fast, default);
                check(!failed.SkippedMoveFlush && failed.Removed == 0 && failed.Failed > 0 && File.Exists(sample) &&
                    File.ReadAllBytes(existing).SequenceEqual(saved), "a move replacement still waits and retains both files on flush failure");
                foreach (var mode in new[] { "explicit", "default", "buffered" })
                {
                    var options = new CopyOptions
                    {
                        Move = true, SkipMoveFlush = true, ForceFileFlush = true, FailFlush = true,
                        Verify = mode == "explicit", SkipMoveVerification = mode != "default", Cached = mode == "buffered"
                    };
                    plan = CopyPlan.Make(new[] { sample }, Path.Combine(root, "guard-" + mode), CopyClash.Skip, 1, default, move: true);
                    failed = CopyRun.Run(plan, options, default);
                    check(!failed.SkippedMoveFlush && failed.Removed == 0 && failed.Failed > 0 && File.Exists(sample) &&
                        failed.Verified == (mode != "buffered"), "write confirmation stays on for " + mode + " move protection");
                }
            }
            finally { CopyPlan.OtherDriveForTests = false; }
        }

        static void LateVerification(string root, string tree, long files, long bytes, Action<bool, string> check)
        {
            var progress = new CopyProgress();
            string target = Path.Combine(root, "verify-late");
            var plan = CopyPlan.Make(new[] { tree }, target, CopyClash.Skip, 4, CancellationToken.None);
            var options = new CopyOptions { BeforeVerifyAfter = () =>
            {
                check(progress.Files() == files && progress.Checked() == 0 && progress.SetVerifyAfter(true),
                    "verification can be selected after the last write, without inline read-back");
            }};
            var r = CopyRun.Run(plan, options, CancellationToken.None, progress);
            check(r.Verified && r.Failed == 0 && r.Files == files && r.Checked == bytes &&
                progress.Phase == 4 && progress.FilesChecked() == files && progress.VerifyBytes == bytes &&
                !progress.SetVerifyAfter(false) && UI.CopyStatus.Read(plan, progress, TimeSpan.Zero).Fraction == 1,
                $"end verification covers the entire nested tree including empty files, streams and large files ({First(r)})");

            string source = Path.Combine(tree, "sizes", Mid + ".bin");
            string dest = Path.Combine(target, Path.GetFileName(source));
            progress = new CopyProgress();
            progress.SetVerifyAfter(true);
            plan = CopyPlan.Make(new[] { source }, target, CopyClash.Skip, 1, CancellationToken.None);
            options.BeforeVerifyAfter = () =>
            {
                using var changed = File.Open(dest, FileMode.Open, FileAccess.ReadWrite);
                changed.Position = Mid - 1;
                int last = changed.ReadByte();
                changed.Position--;
                changed.WriteByte((byte)(last ^ 1));
            };
            r = CopyRun.Run(plan, options, CancellationToken.None, progress);
            check(!r.Verified && r.Failed == 1 && r.VerificationFailures == 1 && r.Errors.Single().Contains(dest) &&
                File.Exists(source) && File.Exists(dest) && !Same(source, dest),
                "an equal-length change in the last block is reported and both files are kept");

            progress = new CopyProgress();
            progress.SetVerifyAfter(true);
            plan = CopyPlan.Make(new[] { source }, target, CopyClash.KeepBoth, 1, CancellationToken.None);
            r = CopyRun.Run(plan, new CopyOptions(), CancellationToken.None, progress);
            check(r.Verified && r.Failed == 0 && r.Files == 1 && r.Checked == Mid && !Same(source, dest),
                "end verification checks the numbered copy and leaves the conflicting file alone");

            string empty = Path.Combine(tree, "sizes", "0.bin");
            progress = new CopyProgress();
            progress.SetVerifyAfter(true);
            plan = CopyPlan.Make(new[] { source, empty }, target, CopyClash.Skip, 1, CancellationToken.None);
            r = CopyRun.Run(plan, new CopyOptions(), CancellationToken.None, progress);
            check(r.Verified && r.Skipped == 1 && r.Files == 1 && r.Checked == 0 && progress.VerifyFiles == 1 &&
                progress.FilesChecked() == 1, "end verification excludes skips and checks a zero-byte file");

            progress = new CopyProgress();
            progress.SetVerifyAfter(true);
            plan = CopyPlan.Make(new[] { source }, target, CopyClash.KeepBoth, 1, CancellationToken.None);
            options.BeforeVerifyAfter = () => progress.SetVerifyAfter(false);
            r = CopyRun.Run(plan, options, CancellationToken.None, progress);
            check(!r.Verified && r.Failed == 0 && r.Checked == 0 && progress.Phase == 2 && !progress.CanChooseVerification,
                "clearing verification before copying finishes skips the extra pass");

            progress = new CopyProgress();
            progress.SetVerifyAfter(true);
            plan = CopyPlan.Make(new[] { source }, target, CopyClash.KeepBoth, 1, CancellationToken.None);
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            options.Pause = pause;
            options.BeforeVerifyAfter = () => pause.Set(true);
            var task = System.Threading.Tasks.Task.Run(() => CopyRun.Run(plan, options, stop.Token, progress));
            bool paused = SpinWait.SpinUntil(() => progress.Phase == 4 || task.IsCompleted, 10000) &&
                progress.Phase == 4 && pause.Paused && !task.IsCompleted;
            stop.Cancel();
            pause.Set(false);
            r = task.GetAwaiter().GetResult();
            check(paused && r.Stopped && !r.Verified && r.Files == 1 && r.Failed == 0 && r.Checked == 0 &&
                File.Exists(source) && Directory.GetFiles(target, "*.bin").Count(f => Same(source, f)) == 3,
                "stopping paused verification keeps completed copies and never reports a pass");

            // Which copies are checked file by file, so that an old file goes only once the new one is good.
            var chosen = new CopyProgress();
            bool none = !chosen.ToBeChecked && !chosen.ChecksEach(true) && chosen.CanChooseVerification;
            chosen.SetVerifyAfter(true);
            check(none && chosen.ToBeChecked && !chosen.ChecksEach(false) && chosen.CanChooseVerification &&
                chosen.ChecksEach(true) && !chosen.CanChooseVerification && !chosen.SetVerifyAfter(false),
                "a copy to be checked is checked file by file where it replaces files, and else once it is copied, a choice open until then");

            // Verify on a finished copy (KeepForCheck): the same check asked once the copy is done, each file told as it
            // is checked (FileVerified), what it finds in the copy's own result.
            progress = new CopyProgress();
            long told = 0, same = 0;
            progress.FileVerified = (part, index, ok) =>
            {
                Interlocked.Increment(ref told);
                if (ok && part >= 0 && index >= 0) Interlocked.Increment(ref same);
            };
            plan = CopyPlan.Make(new[] { tree }, Path.Combine(root, "verify-later"), CopyClash.Skip, 4, CancellationToken.None);
            r = CopyRun.Run(plan, new CopyOptions { KeepForCheck = true }, CancellationToken.None, progress);
            var later = r.CheckLater;
            check(!r.Verified && r.Checked == 0 && later != null && told == 0 && progress.Phase != 4,
                "a copy not checked keeps its check for later, and tells of no file before it is asked");
            check(later(CancellationToken.None, progress) && r.Verified && r.Failed == 0 && r.Files == files && r.Checked == bytes &&
                r.CheckLater == null && told == files && same == files && progress.Phase == 4 && progress.FilesChecked() == files &&
                later(CancellationToken.None, progress) && told == files,
                $"Verify on a finished copy checks every file once, tells of each, and is then no longer offered ({First(r)})");
            check(CopyRun.Run(CopyPlan.Make(new[] { source }, Path.Combine(root, "verify-later-none"), CopyClash.Skip, 1, CancellationToken.None),
                new CopyOptions { KeepForCheck = true }, CancellationToken.None).CheckLater == null,
                "a copy without a window to offer Verify keeps nothing for later");

            progress = new CopyProgress();
            string again = Path.Combine(root, "verify-later-one");
            plan = CopyPlan.Make(new[] { source }, again, CopyClash.Skip, 1, CancellationToken.None);
            r = CopyRun.Run(plan, new CopyOptions { KeepForCheck = true }, CancellationToken.None, progress);
            string copied = Path.Combine(again, Path.GetFileName(source));
            using (var changed = File.Open(copied, FileMode.Open, FileAccess.ReadWrite))
            {
                changed.Position = Mid - 1;
                int last = changed.ReadByte();
                changed.Position--;
                changed.WriteByte((byte)(last ^ 1));
            }
            later = r.CheckLater;
            using (var stopped = new CancellationTokenSource())
            {
                stopped.Cancel();
                check(later != null && !later(stopped.Token, progress) && r.CheckLater != null && !r.Verified && r.Failed == 0 &&
                    r.Errors.Count == 0, "a check stopped before it began says nothing and is offered again");
            }
            string counted = "";
            check(later(CancellationToken.None, progress) && !r.Verified && r.Failed == 1 && r.VerificationFailures == 1 &&
                r.ErrorCount == 1 && r.Errors.Single().Contains(copied) && r.CheckLater != null && File.Exists(copied) &&
                (counted = UI.CopyStatus.Ended(r, plan, progress, TimeSpan.FromSeconds(1)).Count)
                    .StartsWith(string.Format(UI.Words.Get("{0} of {1} file done"), "1", "1") + ",", StringComparison.Ordinal),
                $"Verify on a finished copy finds a changed copy once, keeps it, counts its file once and is offered again ({counted})");
            using (var restored = File.Open(copied, FileMode.Open, FileAccess.ReadWrite))
            {
                restored.Position = Mid - 1;
                int flipped = restored.ReadByte();
                restored.Position--;
                restored.WriteByte((byte)(flipped ^ 1));
            }
            check(r.CheckLater?.Invoke(CancellationToken.None, progress) == true && r.Verified && r.Failed == 0 && r.VerificationFailures == 0 &&
                r.ErrorCount == 0 && r.Errors.Count == 0 && r.CheckLater == null && progress.FilesChecked() == 1,
                "Verify asked again once the copy is as it should be passes, and what the first check found is taken back");

            string busy = Directory.EnumerateFiles(tree, "*", SearchOption.AllDirectories).First(f => new FileInfo(f).Length > 0), partly;
            progress = new CopyProgress();
            using (var held = File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                plan = CopyPlan.Make(new[] { tree }, Path.Combine(root, "one-held"), CopyClash.Skip, 4, CancellationToken.None);
                r = CopyRun.Run(plan, new CopyOptions(), CancellationToken.None, progress);
                partly = UI.CopyStatus.Ended(r, plan, progress, TimeSpan.FromSeconds(1)).Count;
                check(r.Failed == 1 && partly == UI.CopyStatus.Tally(files - 1, files, bytes - held.Length, bytes),
                    $"a file that could not be copied is not among the files done, nor is its size ({partly})");
            }

            // Verify twice on a copy of many files, one of them bad: each check finds the same fault, counted the same,
            // and its count of files checked never passes the total, nor do its bytes; once the file is put right,
            // Verify passes, takes the fault back and is no longer offered.
            progress = new CopyProgress();
            string several = Path.Combine(root, "verify-later-twice");
            plan = CopyPlan.Make(new[] { tree }, several, CopyClash.Skip, 4, CancellationToken.None);
            r = CopyRun.Run(plan, new CopyOptions { KeepForCheck = true }, CancellationToken.None, progress);
            string bad = Directory.EnumerateFiles(several, "*", SearchOption.AllDirectories).First(f => new FileInfo(f).Length > 0);
            void Flip()
            {
                using var file = File.Open(bad, FileMode.Open, FileAccess.ReadWrite);
                file.Position = file.Length / 2;
                int b = file.ReadByte();
                file.Position--;
                file.WriteByte((byte)(b ^ 1));
            }
            Flip();
            long past = 0, looks = 0;
            progress.FileVerified = (part, index, ok) =>
            {
                Interlocked.Increment(ref looks);
                if (progress.FilesChecked() > progress.VerifyFiles || progress.Checked() > progress.VerifyBytes) Interlocked.Increment(ref past);
            };
            string all = files.ToString("N0");
            string Live() => UI.CopyStatus.Read(plan, progress, TimeSpan.Zero).Count;
            string End() => UI.CopyStatus.Ended(r, plan, progress, TimeSpan.FromSeconds(1)).Count;
            string checkedAll = string.Format(UI.Words.Get("{0} of {1} files checked"), all, all) + ",";
            string doneAll = string.Format(UI.Words.Get("{0} of {1} files done"), all, all) + ",";
            var seen = new List<string>();
            bool Faulted()
            {
                bool done = r.CheckLater?.Invoke(CancellationToken.None, progress) == true;
                seen.Add($"Failed {r.Failed}, errors {r.ErrorCount}/{r.Errors.Count}, {Live()} / {End()}");
                return done && !r.Verified && r.Failed == 1 && r.VerificationFailures == 1 && r.ErrorCount == 1 && r.Errors.Count == 1 &&
                    r.Errors[0].Contains(Path.GetFileName(bad)) && r.CheckLater != null && progress.FilesChecked() == files &&
                    Live().StartsWith(checkedAll, StringComparison.Ordinal) && End().StartsWith(doneAll, StringComparison.Ordinal);
            }
            bool first = Faulted(), second = Faulted();
            check(files > 1 && first && second && looks == 2 * files && past == 0,
                $"Verify twice on a copy with one bad file finds it each time, counted the same, and its counts never pass the total ({string.Join("; ", seen)})");
            Flip();
            check(r.CheckLater?.Invoke(CancellationToken.None, progress) == true && r.Verified && r.Failed == 0 && r.VerificationFailures == 0 &&
                r.ErrorCount == 0 && r.Errors.Count == 0 && r.CheckLater == null && looks == 3 * files && past == 0 &&
                Live().StartsWith(checkedAll, StringComparison.Ordinal) && End().StartsWith(doneAll, StringComparison.Ordinal),
                "once the bad file is put right, Verify passes, the fault is taken back, and Verify is no longer offered");
        }

        /// <summary>A copy that finished early lists its files, and their write check (WriteCheck) passes, names a file the
        /// drive refuses with why, and leaves alone one moved or deleted since.</summary>
        static void WriteChecks(string root, string file, List<string> unconfirmed, Action<bool, string> check)
        {
            if (unconfirmed != null)
            {
                check(unconfirmed.Count == 1 && unconfirmed[0].EndsWith(file.Substring(2), StringComparison.OrdinalIgnoreCase) &&
                    WriteCheck.Run(unconfirmed).Count == 0, "a copy that finished early is listed by its name, and reaches the drive");
                WriteCheck.FailForTests = handle => true;
                try
                {
                    var failed = WriteCheck.Run(unconfirmed);
                    check(failed.Count == 1 && failed[0].StartsWith(file, StringComparison.OrdinalIgnoreCase) && failed[0].IndexOf('\n') == file.Length &&
                        failed[0].Length > file.Length + 1,
                        "a file the drive refuses after the copy finished early is named, with why");
                }
                finally { WriteCheck.FailForTests = null; }
                using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    check(WriteCheck.Run(unconfirmed).Count == 0, "a copy another program holds open is left alone");
            }
            check(WriteCheck.Run(new List<string> { Path.Combine(root, "moved-since.bin") }).Count == 0 && WriteCheck.Run(null).Count == 0,
                "a copy moved or deleted since its copy finished is left alone");

            // Span two batches, including a missing file and a final short batch. Every
            // remaining file must get a full flush and failures keep their original names.
            string folder = Path.Combine(root, "write-check-batches");
            Directory.CreateDirectory(folder);
            string[] batch = Enumerable.Range(0, 131).Select(i => Path.Combine(folder, i + ".bin")).ToArray();
            foreach (string path in batch) Write(path, 8193, 17);
            File.Delete(batch[1]);
            int calls = 0;
            WriteCheck.FailForTests = handle => { Interlocked.Increment(ref calls); return true; };
            try
            {
                var pair = new[] { batch[2], batch[0] };
                var pairFailures = WriteCheck.Start(pair, 0).GetAwaiter().GetResult();
                check(calls == 2 && pairFailures.Select(reason => reason.Split('\n')[0]).SequenceEqual(pair),
                    "a pair confirms both writes and reports both failures in selection order");
                calls = 0;
                var failures = WriteCheck.Run(batch);
                check(calls == batch.Length - 1 && failures.Select(reason => reason.Split('\n')[0]).SequenceEqual(batch.Where(File.Exists)),
                    "batched writes confirm every open file and report all failures in selection order");
                calls = 0;
                failures = WriteCheck.Start(batch, diskSenders: 4).GetAwaiter().GetResult();
                check(calls == batch.Length - 1 && failures.Select(reason => reason.Split('\n')[0]).SequenceEqual(batch.Where(File.Exists)),
                    "background writes to a hard drive still ask for every file and report failures in selection order");
                // A hard drive is asked once to store what it holds. Refused, every file asks for itself.
                int asked = 0;
                calls = 0;
                WriteCheck.FailDriveForTests = () => { asked++; return false; };
                WriteCheck.FailForTests = handle => { Interlocked.Increment(ref calls); return false; };
                check(WriteCheck.Run(batch, diskSenders: 4).Count == 0 && asked == 1 && calls == batch.Length - 1,
                    "files on a hard drive are confirmed by one request to the drive, after all of them were sent");
                WriteCheck.FailDriveForTests = () => true;
                calls = 0;
                check(WriteCheck.Run(batch, diskSenders: 4).Count == 0 && calls == 2 * (batch.Length - 1),
                    "when the drive refuses that request, each file is confirmed by itself");
                calls = 0;
                WriteCheck.FailForTests = handle => Interlocked.Increment(ref calls) == 2 * (batch.Length - 1);
                check(WriteCheck.Run(batch, diskSenders: 4).Count == 1, "and the one that is refused as well is named");
            }
            finally { WriteCheck.FailForTests = null; WriteCheck.FailDriveForTests = null; }
            check(WriteCheck.Run(batch).Count == 0, "batched write confirmations succeed on retry");
            foreach (string path in batch.Where(File.Exists))
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
        }

        static void BufferedCopies(string root, Action<bool, string> check)
        {
            string source = Path.Combine(root, "fast-source", "video.bin");
            string to = Path.Combine(root, "fast-target"), file = Path.Combine(to, "video.bin");
            Write(source, Large, 1);
            SetStream(source, "notes", "large file notes");
            var options = new CopyOptions { AllowWriteBehind = true };
            var volume = VolumeInfo.ForPath(root);
            // (a copy finishes early on any drive inside the PC; those that test several at once need an SSD on NVMe)
            bool eligible = volume.Kind == DriveKind.Fixed && volume.IsNtfs && volume.BusType != "USB";
            if (eligible && volume.BusType == "NVMe" && volume.SeekPenalty == false)
            {
                SmallFolderQueue(root, check);
                MixedBatches(root, source, check);
                QueuedCopies(root, source, check);
                PairedCopies(root, source, check);
                // An NVMe SSD stores data as fast as Windows' memory takes it: a copy that finishes early writes past
                // that memory and only skips each file's wait, and its large file still goes to the write check.
                string nvmeEarly = Path.Combine(root, "nvme-early");
                var early = Copy(new[] { source }, nvmeEarly, CopyClash.Skip, verify: false,
                    options: new CopyOptions { AllowWriteBehind = true, NameAtOnce = true });
                string copied = Path.Combine(nvmeEarly, Path.GetFileName(source));
                check(!early.Buffered && early.Files == 1 && early.Unconfirmed != null && early.Unconfirmed.Count == 1 &&
                    Same(source, copied) && WriteCheck.Run(early.Unconfirmed).Count == 0,
                    "a copy that finishes early to an NVMe SSD is written past Windows' memory, and its large file is still confirmed");
            }
            if (volume.Kind == DriveKind.Fixed && volume.IsNtfs && volume.SeekPenalty == false) DiskReads(root, source, check);
            RemovableDrives(root, source, check);
            CompressingFolder(root, source, check);
            var result = Copy(new[] { source }, to, CopyClash.Skip, verify: false, options: options);
            check(result.Buffered == eligible && result.Files == 1 && !result.Verified && result.Checked == 0 &&
                Same(source, file) && ReadStream(file, "notes") == "large file notes",
                "fast copy preserves the final partial chunk and alternate stream, with direct fallback on other drives");
            WriteChecks(root, file, eligible ? result.Unconfirmed : null, check);
            Write(source, Large, 2);
            result = Copy(new[] { source }, to, CopyClash.Skip, verify: false, options: options);
            check(!result.Buffered && result.Skipped == 1 && !Same(source, file) && result.Unconfirmed == null,
                "fast copy leaves collisions untouched");
            result = Copy(new[] { source }, to, CopyClash.Replace, verify: false, options: options);
            check(!result.Buffered && result.Files == 1 && Same(source, file) && result.Unconfirmed == null,
                "replacement stays on the ordinary write path, and waits for the drive");

            result = Copy(new[] { source }, Path.Combine(root, "verify-fast"), CopyClash.Skip, options: options);
            check(!result.Buffered && result.Verified && result.Checked >= Large && result.Files == 1 && result.Unconfirmed == null,
                "verification takes precedence over buffered copies, and waits for the drive");
            string unflushed = Path.Combine(root, "unflushed");
            result = Copy(new[] { source }, unflushed, CopyClash.Skip, options: new CopyOptions { FailFlush = true, LargeAtOnce = 1 });
            check(result.Failed == 1 && result.Files == 0 && File.Exists(source) && !Directory.EnumerateFileSystemEntries(unflushed).Any(),
                "a failed final flush leaves the original and publishes no large copy");
            // Asked to name a large copy at once, a plain copy does not wait for the drive (so the failing wait is
            // never met); a copy that is read back still does, and nothing of it is published when that fails.
            string atOnce = Path.Combine(root, "at-once");
            result = Copy(new[] { source }, atOnce, CopyClash.Skip, verify: false,
                options: new CopyOptions { FailFlush = true, LargeAtOnce = 1, NameAtOnce = true });
            check(result.Failed == 0 && result.Files == 1 && Same(source, Path.Combine(atOnce, Path.GetFileName(source))),
                "a large copy that is named at once does not wait for the drive");
            string existing = Path.Combine(atOnce, Path.GetFileName(source));
            File.WriteAllText(existing, "keep the old contents");
            result = Copy(new[] { source }, atOnce, CopyClash.Replace, verify: false,
                options: new CopyOptions { FailFlush = true, LargeAtOnce = 1, NameAtOnce = true });
            check(result.Files == 0 && result.Failed == 1 && File.ReadAllText(existing) == "keep the old contents" &&
                Directory.GetFiles(atOnce).Length == 1 && File.Exists(source),
                "early completion cannot replace a file if the final flush fails");
            string atOnceChecked = Path.Combine(root, "at-once-checked");
            result = Copy(new[] { source }, atOnceChecked, CopyClash.Skip,
                options: new CopyOptions { FailFlush = true, LargeAtOnce = 1, NameAtOnce = true });
            check(result.Failed == 1 && result.Files == 0 && File.Exists(source) && !Directory.EnumerateFileSystemEntries(atOnceChecked).Any(),
                "a verified copy waits for the drive whatever was asked");
            string afterMove = Path.Combine(root, "early-move");
            CopyPlan.OtherDriveForTests = true;
            try
            {
                var move = CopyPlan.Make(new[] { source }, afterMove, CopyClash.Skip, 2, CancellationToken.None, move: true);
                result = CopyRun.Run(move, new CopyOptions { Move = true, NameAtOnce = true, FailFlush = true }, CancellationToken.None);
            }
            finally { CopyPlan.OtherDriveForTests = false; }
            check(result.Verified && result.Failed == 1 && result.Removed == 0 && File.Exists(source) &&
                !Directory.EnumerateFileSystemEntries(afterMove).Any(), "early completion cannot release a move source after a failed flush");
            string stopped = Path.Combine(root, "cancel-fast");
            using var stop = new CancellationTokenSource();
            var plan = CopyPlan.Make(new[] { source }, stopped, CopyClash.Skip, 2, CancellationToken.None);
            CopyRun.AfterWriteForTests = (handle, at, length) => { if (at == CopyRun.LargeChunk) stop.Cancel(); };
            try { result = CopyRun.Run(plan, new CopyOptions { Verify = false, AllowWriteBehind = true }, stop.Token); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(result.Stopped && result.Files == 0 && File.Exists(source) && !Directory.EnumerateFileSystemEntries(stopped).Any(),
                "a stopped fast copy leaves no partial file");

            string other = Path.Combine(root, "move-fast");
            CopyPlan.OtherDriveForTests = true;
            try
            {
                plan = CopyPlan.Make(new[] { source }, other, CopyClash.Skip, 2, CancellationToken.None, move: true);
                Corrupt((at, length) => at == CopyRun.LargeChunk);
                result = CopyRun.Run(plan, new CopyOptions { Verify = false, Move = true, AllowWriteBehind = true, LargeAtOnce = 1 }, CancellationToken.None);
            }
            finally { CopyPlan.OtherDriveForTests = false; CopyRun.AfterWriteForTests = null; }
            check(!result.Buffered && result.Verified && result.Failed == 1 && result.Removed == 0 &&
                File.Exists(source) && !Directory.EnumerateFileSystemEntries(other).Any(),
                "even with fast copy requested, a move checks every chunk and preserves the original on corruption");
        }

        // A writer that allows readers can change an already transferred block and a later one
        // without changing the length. Even a successful read-back would compare two different versions.
        static void BusySource(string root, Action<bool, string> check)
        {
            string source = Path.Combine(root, "writer.bin"), target = Path.Combine(root, "busy");
            Directory.CreateDirectory(target);
            string other = Path.Combine(target, Path.GetFileName(source));
            string conflict = CopyNative.Message(CopyNative.STATUS_SHARING_VIOLATION);
            foreach (var (verify, prepared) in new[] { (false, false), (false, true), (true, false), (true, true) })
            {
                File.WriteAllBytes(source, new byte[Large]);
                File.WriteAllText(other, "keep");
                CopyResult result;
                using (var writer = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    CopyRun.AfterWriteForTests = (h, offset, n) =>
                    {
                        if (offset != 0) return;
                        writer.WriteByte(1);
                        writer.Position = Large - 1;
                        writer.WriteByte(1);
                        writer.Flush(true);
                    };
                    try { result = Copy(new[] { source }, target, CopyClash.Replace, verify, new CopyOptions { SourcePrepared = prepared }); }
                    finally { CopyRun.AfterWriteForTests = null; }
                }
                check(result.Failed == 1 && result.Files == 0 && result.Errors.Any(e => e.Contains(conflict)) &&
                    new FileInfo(other).Length == 4 && File.ReadAllText(other) == "keep" && Directory.GetFiles(target).Length == 1,
                    $"busy source cannot replace a copy (verification {verify}, prepared {prepared})");
            }
            using (var writer = File.Open(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                string empty = Path.Combine(root, "busy-fast");
                var fast = Copy(new[] { source }, empty, CopyClash.Skip, false, new CopyOptions { AllowWriteBehind = true });
                check(fast.Failed == 1 && fast.Files == 0 && fast.Errors.Any(e => e.Contains(conflict)) &&
                    !Directory.EnumerateFileSystemEntries(empty).Any(), "Fast copy leaves no partial file when the source has a writer");
                var early = Copy(new[] { source }, empty, CopyClash.Skip, false, new CopyOptions { NameAtOnce = true });
                check(early.Failed == 1 && early.Files == 0 && early.Errors.Any(e => e.Contains(conflict)) &&
                    !Directory.EnumerateFileSystemEntries(empty).Any(), "early completion never bypasses an active writer");
                CopyPlan.OtherDriveForTests = true;
                try
                {
                    var move = Move(new[] { source }, target, CopyClash.Replace);
                    check(move.Failed == 1 && move.Removed == 0 && move.Errors.Any(e => e.Contains(conflict)) &&
                        File.Exists(source) && File.ReadAllText(other) == "keep", "a cross-drive move preserves both files on a sharing conflict");
                }
                finally { CopyPlan.OtherDriveForTests = false; }
            }
            bool blocked = false;
            CopyRun.AfterWriteForTests = (h, offset, n) =>
            {
                if (offset != 0) return;
                try { using var writer = File.Open(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { blocked = true; }
            };
            try
            {
                var copy = Copy(new[] { source }, target, CopyClash.Replace, false);
                check(blocked && copy.Files == 1 && Same(source, other), "a writer cannot join a copy in progress");
            }
            finally { CopyRun.AfterWriteForTests = null; }
            File.WriteAllText(source, "small");
            File.WriteAllText(other, "keep");
            using (var writer = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                check(Copy(new[] { source }, target, CopyClash.Replace, false).Failed == 1 && File.ReadAllText(other) == "keep",
                    "a small file open for writing cannot replace the destination");
            SetStream(source, "notes", "work");
            File.WriteAllText(other, "keep");
            using (var writer = OpenStream(source, "notes", 0x40000000, Native.OPEN_EXISTING))
                check(Copy(new[] { source }, target, CopyClash.Replace).Failed == 1 && File.ReadAllText(other) == "keep",
                    "a named stream open for writing prevents replacement");
            using (var reader = File.OpenRead(source))
                check(Copy(new[] { source }, target, CopyClash.Replace).Files == 1 && Same(source, other),
                    "a shared reader allows retry after the writer closes");
            using (var file = File.OpenWrite(source))
                check(Native.DeviceIoControl(file.SafeFileHandle, 0x900C4, null, 0, null, 0, out _, IntPtr.Zero),
                    "mark the busy-source fixture sparse to exercise the Windows copy path");
            File.WriteAllText(other, "keep");
            using (var writer = OpenStream(source, "notes", 0x40000000, Native.OPEN_EXISTING))
                check(Copy(new[] { source }, target, CopyClash.Replace, false).Failed == 1 && File.ReadAllText(other) == "keep",
                    "a busy named stream also prevents a sparse replacement");
            check(Copy(new[] { source }, target, CopyClash.Replace).Files == 1 && Same(source, other),
                "a sparse file and its named stream can be retried after the writer closes");

            Thread scanner = null;
            CopyRun.AfterWindowsCopyForTests = written =>
            {
                var read = File.OpenRead(written);
                scanner = new Thread(() => { Thread.Sleep(40); read.Dispose(); });
                scanner.Start();
            };
            try
            {
                var retry = Copy(new[] { source }, target, CopyClash.Replace);
                check(scanner != null && retry.Files == 1 && Same(source, other) && Directory.GetFiles(target).Length == 1,
                    "a brief sharing conflict after a Windows copy is retried without leaving a temporary file");
            }
            finally { CopyRun.AfterWindowsCopyForTests = null; scanner?.Join(); }

            foreach (bool verify in new[] { true, false })
            {
                string suffix = verify ? "checked" : "plain";
                string diverted = Path.Combine(target, "diverted-" + suffix);
                string foreign = null;
                File.WriteAllText(other, "keep");
                CopyRun.AfterWindowsCopyForTests = written =>
                {
                    foreign = Path.Combine(target, Path.GetFileName(written));
                    File.Move(foreign, diverted);
                    File.WriteAllText(foreign, "unrelated");
                };
                try
                {
                    var copy = Copy(new[] { source }, target, CopyClash.Replace, verify);
                    check(copy.Failed == 1 && File.Exists(foreign) && File.ReadAllText(foreign) == "unrelated" &&
                        File.ReadAllText(other) == "keep" && Same(source, diverted),
                        "a " + suffix + " sparse copy cannot publish or remove a file swapped into its temporary name");
                }
                finally { CopyRun.AfterWindowsCopyForTests = null; }
            }

            string bad = null;
            CopyRun.AfterWindowsCopyForTests = written =>
            {
                bad = Path.Combine(target, Path.GetFileName(written));
                File.WriteAllText(bad, "bad data");
            };
            try
            {
                var copy = Copy(new[] { source }, target, CopyClash.Replace);
                check(copy.Failed == 1 && bad != null && !File.Exists(bad) && File.ReadAllText(other) == "keep",
                    "a failed sparse verification removes only its own temporary file");
            }
            finally { CopyRun.AfterWindowsCopyForTests = null; }

            string emptySparse = Path.Combine(root, "empty-sparse.bin");
            using (var file = File.Create(emptySparse))
                check(Native.DeviceIoControl(file.SafeFileHandle, 0x900C4, null, 0, null, 0, out _, IntPtr.Zero),
                    "mark the zero-byte fixture sparse");
            var done = Copy(new[] { emptySparse }, target, CopyClash.Skip);
            check(done.Files == 1 && Same(emptySparse, Path.Combine(target, "empty-sparse.bin")),
                "Windows can identify and verify a zero-byte sparse copy" + First(done));

            // Supply the plan a file link would produce without requiring permission to create one.
            string linked = Path.Combine(root, "linked.bin");
            File.WriteAllText(linked, "linked data");
            var linkPlan = CopyPlan.Make(new[] { linked }, target, CopyClash.Skip, 1, default);
            var link = linkPlan.Parts[linkPlan.PartOf[0]];
            link.Flags[0] |= CopyPlan.Special | CopyPlan.FileLink;
            link.Size[0] = 0;
            var copied = CopyRun.Run(linkPlan, new CopyOptions { Verify = true }, default);
            check(copied.LinksCopied == 1 && copied.Checked == new FileInfo(linked).Length &&
                copied.Checked == copied.Bytes && Same(linked, Path.Combine(target, "linked.bin")),
                "verification counts the bytes copied from a file link's target");
        }

        static void DestinationChanges(string root, string large, Action<bool, string> check)
        {
            string target = Path.Combine(root, "changes"), source = Path.Combine(root, "source");
            Directory.CreateDirectory(target);
            Directory.CreateDirectory(source);
            check(Throws(() => CopyPlan.Make(new[] { large }, @"\archive", CopyClash.Skip, 1, CancellationToken.None)) &&
                Throws(() => CopyPlan.Make(new[] { large }, root.Substring(0, 2) + "archive", CopyClash.Skip, 1, CancellationToken.None)),
                "a partial destination cannot silently use the current drive or working folder");
            string blocked = Path.Combine(root, "blocked");
            var pending = CopyPlan.Make(new[] { large }, blocked, CopyClash.Skip, 1, CancellationToken.None);
            var ahead = new VolumeAhead(pending.Target);
            var volume = ahead.For(pending.Target);
            check(volume != null && !AppData.IsHeldRoot(volume.Root), "the Paste probe completes before recovery starts");
            check(volume != null && ReferenceEquals(volume, ahead.ReadyForRoot(volume.Root.ToLowerInvariant())) &&
                ahead.ReadyForRoot(null) == null && ahead.ReadyForRoot(volume.Root + "other") == null,
                "read-ahead reuses only the device information for its own volume");
            using (AppData.HoldWrites(new[] { root }))
            {
                check(Throws(() => CopyRun.Run(pending, new CopyOptions(), CancellationToken.None)) && !Directory.Exists(blocked),
                    "a drive claimed by Recover after planning receives no destination folder or files");
                var options = new CopyOptions { TargetVolume = ahead };
                check(Throws(() => CopyRun.Run(pending, options, CancellationToken.None)) && !Directory.Exists(blocked),
                    "a completed Paste probe cannot override a later recovery hold");
            }
            bool canceled = false;
            try { CopyRun.Run(pending, new CopyOptions(), new CancellationToken(true)); }
            catch (OperationCanceledException) { canceled = true; }
            check(canceled && !Directory.Exists(blocked), "Stop after planning leaves the destination untouched");
            var before = IgnoredPaths.Current;
            try
            {
                IgnoredPaths.Current = new IgnoredPaths(new[] { large });
                check(CopyReadAhead.Warm(new[] { large }, default) == 0,
                    "read-ahead skips ignored files");
                check(Throws(() => CopyRun.Run(pending, new CopyOptions(), CancellationToken.None)) && !Directory.Exists(blocked),
                    "a change to the ignore list invalidates an outstanding transfer plan");
            }
            finally { IgnoredPaths.Current = before; }
            check(CopyReadAhead.Warm(new[] { large }, new CancellationToken(true)) == 0 &&
                CopyReadAhead.Warm(new[] { source, root }, default) == 0,
                "read-ahead skips directories and stops on cancellation");
            string ordinary = Path.Combine(root, "unverified");
            var direct = CopyRun.Run(CopyPlan.Make(new[] { large }, ordinary, CopyClash.Skip, 1, default),
                new CopyOptions { ReadDepth = 2 }, default);
            check(!direct.Verified && !direct.Buffered && direct.Checked == 0 && direct.Files == 1 &&
                Same(large, Path.Combine(ordinary, Path.GetFileName(large))),
                $"ordinary paste reproduces the file without read-back, including a partial sector ({direct.RingBytes} ring bytes)");
            string unfinished = Path.Combine(target, Path.GetFileName(large) + CopyRun.PartEnding);
            File.WriteAllText(unfinished, "keep");
            var result = Copy(new[] { large }, target, CopyClash.Skip, options: new CopyOptions { LargeAtOnce = 1 });
            check(result.Files == 1 && Same(large, Path.Combine(target, Path.GetFileName(large))) &&
                File.Exists(unfinished) && File.ReadAllText(unfinished) == "keep",
                "a large copy leaves an existing file with the unfinished suffix intact");

            // A failed or stopped check must drain both workers before freeing the buffers.
            foreach (bool cancel in new[] { false, true })
            {
                using var stop = new CancellationTokenSource();
                string to = Path.Combine(root, cancel ? "cancel-large" : "corrupt-large");
                if (cancel) CopyRun.AfterWriteForTests = (file, at, length) => { if (at == CopyRun.LargeChunk) stop.Cancel(); };
                else Corrupt((at, length) => at == CopyRun.LargeChunk);
                try
                {
                    var verify = CopyPlan.Make(new[] { large }, to, CopyClash.Skip, 2, CancellationToken.None);
                    result = CopyRun.Run(verify, new CopyOptions { Verify = true, ReadDepth = 2, LargeAtOnce = 1 }, stop.Token);
                    check(verify.LargeFiles == 1 && result.Stopped == cancel && result.Failed == (cancel ? 0 : 1) &&
                        result.Files == 0 && File.Exists(large) && !Directory.EnumerateFileSystemEntries(to).Any(),
                        cancel ? "Stop while checking a large file removes the partial copy" : "a corrupt second chunk cannot be published");
                }
                finally { CopyRun.AfterWriteForTests = null; }
            }

            string existing = Path.Combine(target, Path.GetFileName(large));
            DateTime modified = File.GetLastWriteTimeUtc(large);
            File.SetLastWriteTimeUtc(existing, modified.AddDays(-1));
            CopyRun.AfterWriteForTests = (file, at, length) =>
            {
                if (at != 0) return;
                File.WriteAllText(existing, "changed during copy");
                File.SetLastWriteTimeUtc(existing, modified.AddDays(1));
            };
            try { result = Copy(new[] { large }, target, CopyClash.ReplaceOlder, options: new CopyOptions { LargeAtOnce = 1 }); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(result.Skipped == 1 && result.Files == 0 && result.Failed == 0 && File.ReadAllText(existing) == "changed during copy" &&
                Directory.EnumerateFiles(target, "*" + CopyRun.PartEnding).SequenceEqual(new[] { unfinished }),
                "a large replacement leaves a newer edit made during the copy and removes its own temporary file");

            CopyPlan.OtherDriveForTests = true;
            try
            {
                string small = Path.Combine(source, "small.bin");
                Write(small, 16384, 5);
                var movePlan = CopyPlan.Make(new[] { large, small }, target, CopyClash.Replace, 2, CancellationToken.None, move: true);
                result = CopyRun.Run(movePlan, new CopyOptions { Move = true, Cached = true, LargeAtOnce = 1, FailFlush = true }, CancellationToken.None);
                check(result.Failed == 2 && result.Removed == 0 && File.Exists(small) && File.Exists(large) &&
                    !File.Exists(Path.Combine(target, "small.bin")) && File.ReadAllText(existing) == "changed during copy",
                    "failed writes from the cache keep both originals and leave a previous destination intact");
            }
            finally { CopyPlan.OtherDriveForTests = false; }

            string empty = Directory.CreateDirectory(Path.Combine(source, "empty")).FullName;
            File.WriteAllText(Path.Combine(target, "empty"), "keep");
            result = Copy(new[] { empty }, target, CopyClash.Skip);
            check(result.Failed == 1 && result.ErrorCount == 1 && File.ReadAllText(Path.Combine(target, "empty")) == "keep",
                "an empty folder blocked by a file counts as a failure and explains why");

            foreach (bool move in new[] { false, true })
            {
                string action = move ? "move" : "copy";
                string file = Path.Combine(source, action), there = Path.Combine(target, action);
                File.WriteAllText(file, "original");
                var plan = CopyPlan.Make(new[] { file }, target, CopyClash.Replace, 1, CancellationToken.None, move: move);
                File.WriteAllText(there, "appeared");
                result = CopyRun.Run(plan, new CopyOptions { Move = move }, CancellationToken.None);
                check(plan.Replaced == 0 && result.Skipped == 1 && File.Exists(file) && File.ReadAllText(there) == "appeared",
                    action + " leaves a file that appeared after the replacement count was confirmed");
                File.WriteAllText(file, "original");
                DateTime when = File.GetLastWriteTimeUtc(file);
                File.SetLastWriteTimeUtc(there, when.AddDays(-1));
                plan = CopyPlan.Make(new[] { file }, target, CopyClash.ReplaceOlder, 1, CancellationToken.None, move: move);
                File.WriteAllText(there, "updated");
                File.SetLastWriteTimeUtc(there, when.AddDays(1));
                result = CopyRun.Run(plan, new CopyOptions { Move = move }, CancellationToken.None);
                check(plan.Replaced == 1 && result.Skipped == 1 && File.Exists(file) && File.ReadAllText(there) == "updated",
                    action + " checks Replace older again after review");
            }
            BusyReplacements(root, check);
            OverlappingTransfers(root, check);
            HeldItems(root, check);
#if !NATIVE_PASTE
            TheRest(root, check);
#endif
        }

        static void OverlappingTransfers(string root, Action<bool, string> check)
        {
            // Two jobs have already listed the same destination. Finish a move while
            // the other job is waiting for confirmation. Date and length still match.
            foreach (bool move in new[] { false, true })
            foreach (bool incoming in new[] { false, true })
            {
                string label = (move ? "move" : "copy") + (incoming ? "-source" : "-destination");
                string dir = Directory.CreateDirectory(Path.Combine(root, "overlap-" + label)).FullName;
                string target = Directory.CreateDirectory(Path.Combine(dir, "to")).FullName;
                string first = Path.Combine(dir, "item"), there = Path.Combine(target, "item");
                string second = Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "other")).FullName, "item");
                File.WriteAllText(first, "incoming");
                File.WriteAllText(there, "existing");
                File.WriteAllText(second, "moved-in");
                File.SetLastWriteTimeUtc(second, File.GetLastWriteTimeUtc(incoming ? first : there));
                var waiting = CopyPlan.Make(new[] { first }, target, CopyClash.Replace, 1, default, move: move);
                var finished = Move(new[] { second }, incoming ? dir : target, CopyClash.Replace);
                var late = CopyRun.Run(waiting, new CopyOptions { Move = move }, default);
                check(finished.Moved == 1 && !File.Exists(second) && late.Skipped + late.Failed == 1 &&
                    late.Moved + late.Files == 0 && File.Exists(first) &&
                    File.ReadAllText(first) == (incoming ? "moved-in" : "incoming") &&
                    File.ReadAllText(there) == (incoming ? "existing" : "moved-in") && Directory.GetFiles(target).Length == 1,
                    label + " protects a file moved into place while a batch replacement was awaiting confirmation");
            }

            string folder = Directory.CreateDirectory(Path.Combine(root, "swap-folder")).FullName;
            string to = Directory.CreateDirectory(Path.Combine(root, "swap-to")).FullName;
            var whole = CopyPlan.Make(new[] { folder }, to, CopyClash.Skip, 1, default, move: true);
            Directory.Move(folder, folder + "-old");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "new"), "different");
            var result = CopyRun.Run(whole, new CopyOptions { Move = true }, default);
            check(whole.WholeFolders == 1 && result.FoldersMoved == 0 && result.Failed == 1 &&
                File.Exists(Path.Combine(folder, "new")) && Directory.GetFileSystemEntries(to).Length == 0,
                "a same-drive move refuses a different folder substituted at the selected path");

            // Model the interval after a concurrent move has opened the source for
            // rename and before it commits. Two such handles could move it twice.
            foreach (bool directory in new[] { false, true })
            {
                string path = directory ? folder : Path.Combine(folder, "new");
                var planned = CopyPlan.Make(new[] { path }, to, CopyClash.Skip, 1, default, move: true);
                using var claimed = Native.CreateFileW(Long(path), CopyNative.DELETE, Native.FILE_SHARE_ALL,
                    IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                var other = CopyRun.Run(planned, new CopyOptions { Move = true }, default);
                check(!claimed.IsInvalid && other.Failed == 1 && other.Moved + other.FoldersMoved == 0 &&
                    File.Exists(Path.Combine(folder, "new")) && Directory.GetFileSystemEntries(to).Length == 0,
                    "a second same-drive move cannot acquire a pending rename of a " + (directory ? "folder" : "file"));
            }
        }

#if !NATIVE_PASTE
        // Retry takes only what an earlier run of the same items did not do, and puts it where that one would have.
        static void TheRest(string root, Action<bool, string> check)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "the-rest")).FullName;
            string Into(string name) => Directory.CreateDirectory(Path.Combine(dir, name)).FullName;
            int Count(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length;
            string films = Into(@"from\films"), extra = Into(@"from\films\extra"), other = Into(@"from\other");
            for (int i = 0; i < 6; i++) Write(Path.Combine(i < 4 ? films : extra, "film " + i + ".bin"), 3000 + i, 90 + i);
            foreach (string folder in new[] { films, other }) File.WriteAllText(Path.Combine(folder, "notes.txt"), folder);
            // (two files of one name picked in two folders: the second gets a number, also when it goes alone the next time)
            string[] picked = { films, Path.Combine(other, "notes.txt"), Path.Combine(extra, "film 4.bin") };
            var singles = new[] { Path.Combine(films, "notes.txt"), Path.Combine(other, "notes.txt") };

            bool cross = CopyPlan.OtherDriveForTests;
            foreach (bool move in new[] { false, true })
                foreach (var clash in new[] { CopyClash.KeepBoth, CopyClash.Replace, CopyClash.Skip })
                {
                    string name = (move ? "move " : "copy ") + clash, to = Into(name);
                    string from = films;
                    if (move)
                    {
                        CopyPlan.OtherDriveForTests = true;
                        from = Into(@"from\" + name);
                        foreach (string file in Directory.GetFiles(films)) File.Copy(file, Path.Combine(from, Path.GetFileName(file)));
                    }
                    try
                    {
                        string mine = Path.Combine(to, Path.GetFileName(from));
                        Directory.CreateDirectory(mine);
                        for (int i = 0; i < 3; i++) File.WriteAllText(Path.Combine(mine, "film " + i + ".bin"), "there");
                        int all = Count(from), were = 3;
                        CopyPlan plan;
                        CopyResult result;
                        using (File.Open(Path.Combine(from, "film 1.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
                        using (File.Open(Path.Combine(from, "film 3.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
                        {
                            plan = CopyPlan.Make(new[] { from }, to, clash, 2, default, move: move);
                            result = CopyRun.Run(plan, new CopyOptions { Move = move, Verify = true }, default);
                        }
                        int failed = clash == CopyClash.Skip ? 1 : 2;
                        var rest = plan.Rest((d, part, i) => false);
                        plan = CopyPlan.Make(new[] { from }, to, clash, 2, default, move: move, earlier: rest);
                        long asked = plan.Replaced;
                        long takes = plan.Files;
                        result = CopyRun.Run(plan, new CopyOptions { Move = move, Verify = true }, default);
                        check(rest.Files == failed && takes == failed && asked == (clash == CopyClash.Replace ? 1 : 0) && result.Failed == 0 && result.Files == failed &&
                            Count(mine) == (clash == CopyClash.KeepBoth ? all + were : all) && plan.Rest((d, part, i) => false).Files == 0,
                            name + ": trying again takes the " + failed + " files that were in use and no other (" + rest.Files + ", " + takes + ", " + asked + ", " + result.Files + ", " + Count(mine) + " of " + all + ")");
                    }
                    finally { CopyPlan.OtherDriveForTests = cross; }
                }

            string both = Into("same name");
            CopyPlan first;
            using (File.Open(singles[1], FileMode.Open, FileAccess.Read, FileShare.None))
            {
                first = CopyPlan.Make(singles, both, CopyClash.Skip, 2, default);
                CopyRun.Run(first, new CopyOptions(), default);
            }
            var again = CopyRun.Run(CopyPlan.Make(new[] { singles[1] }, both, CopyClash.Skip, 2, default, earlier: first.Rest((d, part, i) => false)), new CopyOptions(), default);
            check(again.Files == 1 && again.Skipped == 0 && File.ReadAllText(Path.Combine(both, "notes.txt")) == films && File.ReadAllText(Path.Combine(both, "notes (2).txt")) == other,
                "the second of two files of one name keeps its number when it is tried again alone");

            // stopped before anything was copied, then again, then a third time after another file failed
            string stopped = Into("stopped");
            using (var stop = new CancellationTokenSource())
            {
                first = CopyPlan.Make(picked, stopped, CopyClash.KeepBoth, 2, default);
                stop.Cancel();
                try { CopyRun.Run(first, new CopyOptions(), stop.Token); } catch (OperationCanceledException) { }
            }
            long none = first.Rest((d, part, i) => false).Files;
            CopyPlan second;
            using (File.Open(Path.Combine(extra, "film 5.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                second = CopyPlan.Make(picked, stopped, CopyClash.KeepBoth, 2, default, earlier: first.Rest((d, part, i) => false));
                CopyRun.Run(second, new CopyOptions(), default);
            }
            var last = CopyPlan.Make(picked, stopped, CopyClash.KeepBoth, 2, default, earlier: second.Rest((d, part, i) => false));
            CopyRun.Run(last, new CopyOptions(), default);
            check(none == first.Files && second.Files == first.Files && last.Files == 1 && Count(stopped) == first.Files && last.Rest((d, part, i) => false).Files == 0,
                "a run stopped at its start is taken up whole, and the one after it only what is left (" + none + ", " + second.Files + ", " + last.Files + ", " + Count(stopped) + " of " + first.Files + ")");
        }
#endif

        // The progress card's own Pause and Remove for each picked item: held back, an item waits while the others
        // go on; removed, it is left where it is, and the run's totals follow.
        static void HeldItems(string root, Action<bool, string> check)
        {
            string dir = Directory.CreateDirectory(Path.Combine(root, "held-items")).FullName;
            string Tree(string name, int files)
            {
                string folder = Directory.CreateDirectory(Path.Combine(dir, "from", name, "inner")).Parent.FullName;
                for (int i = 0; i < files; i++) File.WriteAllText(Path.Combine(folder, i % 2 == 0 ? "" : "inner", "f" + i), name + i);
                return folder;
            }
            string Into(string name) => Directory.CreateDirectory(Path.Combine(dir, name)).FullName;
            int Count(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length : 0;
            string a = Tree("a", 40), b = Tree("b", 40);
            string[] both = { a, b };

            string to = Into("to-removed");
            var plan = CopyPlan.Make(both, to, CopyClash.Skip, 2, default);
            var items = new CopyItems(plan, both);
            items.Set(1, CopyItems.Off);
            var result = CopyRun.Run(plan, new CopyOptions { Items = items }, default);
            check(result.Files == 40 && result.TakenOff == 40 && result.Failed == 0 && Count(Path.Combine(to, "a")) == 40 &&
                !Directory.Exists(Path.Combine(to, "b")) && items.Progress(0).DoneFiles == 40 && items.Progress(1).DoneFiles == 40,
                "an item removed before its turn is left out, folders and all, and the other item is copied");

            foreach (bool remove in new[] { false, true })
            {
                to = Into(remove ? "to-held-removed" : "to-held");
                plan = CopyPlan.Make(both, to, CopyClash.Skip, 2, default);
                items = new CopyItems(plan, both);
                items.Set(0, CopyItems.Held);
                var progress = new CopyProgress();
                var list = items;
                var running = System.Threading.Tasks.Task.Run(() => CopyRun.Run(plan, new CopyOptions { Items = list }, default, progress));
                bool waited = SpinWait.SpinUntil(() => list.Progress(1).DoneFiles == 40, 20000) && !running.Wait(300);
                long early = Count(Path.Combine(to, "a"));
                var active = progress.Working(new (int, long)[64], -1);
                int writing = progress.InFlight().Count;
                items.Set(0, remove ? CopyItems.Off : CopyItems.Going);
                result = running.Wait(20000) ? running.Result : null;
                check(waited && active.File < 0 && active.Count == 0 && writing == 0,
                    $"workers waiting for a held item no longer report completed files as active ({active.Count} files, {writing} items)");
                if (remove)
                    check(waited && early == 0 && result != null && result.Files == 40 && result.TakenOff == 40 &&
                        !Directory.Exists(Path.Combine(to, "a")) && Count(Path.Combine(to, "b")) == 40 &&
                        UI.CopyStatus.Read(plan, progress, TimeSpan.FromSeconds(1)).Fraction == 1,
                        "an item held and then removed ends the run's wait for it, and the bar ends full without it");
                else
                    check(waited && early == 0 && result != null && result.Files == 80 && result.TakenOff == 0 &&
                        Count(Path.Combine(to, "a")) == 40 && Same(Path.Combine(a, "inner", "f1"), Path.Combine(to, "a", "inner", "f1")),
                        "a held item waits while the other is copied, and is copied when it goes on");
            }

            string loose = Directory.CreateDirectory(Path.Combine(dir, "loose")).FullName;
            var picked = Enumerable.Range(0, 3).Select(i => Path.Combine(loose, "p" + i)).ToArray();
            foreach (string file in picked) File.WriteAllText(file, file);
            to = Into("to-loose");
            plan = CopyPlan.Make(picked, to, CopyClash.Skip, 2, default);
            items = new CopyItems(plan, picked);
            items.Set(1, CopyItems.Off);
            result = CopyRun.Run(plan, new CopyOptions { Items = items }, default);
            check(result.Files == 2 && result.TakenOff == 1 && File.Exists(Path.Combine(to, "p0")) && !File.Exists(Path.Combine(to, "p1")) &&
                File.Exists(Path.Combine(to, "p2")), "a file picked by itself and removed is left out, and the files picked beside it are copied");

            // within one drive a picked folder moves in one step and a picked file by name - both stay when removed
            // first (and both of one-letter names, which Windows takes only when asked in full)
            string c = Tree("c", 6), e = Tree("e", 6);
            string m = Path.Combine(dir, "from", "m"), n = Path.Combine(dir, "from", "n");
            File.WriteAllText(m, "m");
            File.WriteAllText(n, "n");
            var moving = new[] { c, e, m, n };
            to = Into("to-move");
            plan = CopyPlan.Make(moving, to, CopyClash.Skip, 2, default, move: true);
            items = new CopyItems(plan, moving);
            items.Set(1, CopyItems.Off);
            items.Set(3, CopyItems.Off);
            result = CopyRun.Run(plan, new CopyOptions { Move = true, Items = items }, default);
            check(result.Failed == 0 && !Directory.Exists(c) && Count(Path.Combine(to, "c")) == 6 && Count(e) == 6 &&
                !Directory.Exists(Path.Combine(to, "e")) && !File.Exists(m) && File.ReadAllText(Path.Combine(to, "m")) == "m" &&
                File.Exists(n) && !File.Exists(Path.Combine(to, "n")) && result.TakenOff == 1,
                "a move within a drive leaves the items removed before their turn where they are, and moves the others");

            // a large file being written when its item is removed: it ends there, and its unfinished copy goes
            string big = Path.Combine(dir, "from", "big.bin"), small = Path.Combine(dir, "from", "small.txt");
            var data = new byte[CopyRun.LargeFrom * 2];
            new Random(7).NextBytes(data);
            File.WriteAllBytes(big, data);
            File.WriteAllText(small, "small");
            var pair = new[] { big, small };
            foreach (bool pipeline in new[] { true, false })
            {
                to = Into(pipeline ? "to-large" : "to-ordinary");
                plan = CopyPlan.Make(pair, to, CopyClash.Skip, 2, default);
                items = new CopyItems(plan, pair);
                var cut = items;
                bool during = false;
                CopyRun.AfterWriteForTests = (target, offset, length) =>
                {
                    if (offset == 0 || cut.State(0) == CopyItems.Off) return;
                    during = true;
                    cut.Set(0, CopyItems.Off);
                };
                var large = new CopyProgress();
                try { result = CopyRun.Run(plan, new CopyOptions { Items = items, LargeAtOnce = pipeline ? 1 : 0, SeekPenalty = false }, default, large); }
                finally { CopyRun.AfterWriteForTests = null; }
                check(during && result.Files == 1 && result.TakenOff == 1 && result.Failed == 0 && !File.Exists(Path.Combine(to, "big.bin")) &&
                    Directory.GetFileSystemEntries(to).Length == 1 && large.Dropped() == data.Length &&
                    UI.CopyStatus.Read(plan, large, TimeSpan.FromSeconds(1)).Fraction == 1,
                    "a large file being copied ends when its item is removed, its unfinished copy is removed and the totals follow, pipeline " + pipeline);
            }

            if (!VolumeInfo.ForPath(dir).IsNtfs) return;
            using (var file = File.OpenWrite(big))
                check(Native.DeviceIoControl(file.SafeFileHandle, 0x900C4, null, 0, null, 0, out _, IntPtr.Zero),
                    "mark the per-item fixture sparse");
            to = Into("to-special");
            plan = CopyPlan.Make(pair, to, CopyClash.Skip, 2, default);
            items = new CopyItems(plan, pair);
            var bar = new CopyProgress();
            CopyRun.WindowsProgressForTests = done => { if (done > 0 && items.State(0) == CopyItems.Going) items.Set(0, CopyItems.Held); };
            try
            {
                var task = System.Threading.Tasks.Task.Run(() => CopyRun.Run(plan, new CopyOptions { Items = items }, default, bar));
                bool held = SpinWait.SpinUntil(() => items.State(0) == CopyItems.Held || task.IsCompleted, 20000) &&
                    !task.Wait(150) && bar.InFlight().TryGetValue(0, out long written) && written > 0;
                items.Set(0, CopyItems.Off);
                result = task.GetAwaiter().GetResult();
                check(held && result.Files == 1 && result.TakenOff == 1 && result.Failed == 0 && bar.Dropped() == data.Length &&
                    !File.Exists(Path.Combine(to, "big.bin")) && File.Exists(Path.Combine(to, "small.txt")),
                    "a sparse file copied by Windows pauses in progress and leaves no partial copy on removal");
            }
            finally { CopyRun.WindowsProgressForTests = null; }
        }

        // An editor that shares delete access can still be saving. Its handle must not end up
        // pointing at a displaced file, even when the editor writes to a named stream.
        static void BusyReplacements(string root, Action<bool, string> check)
        {
            var drive = VolumeInfo.ForPath(root);
            foreach (bool move in new[] { false, true })
            foreach (bool named in new[] { false, true })
            {
                if (named && !drive.IsNtfs) continue;
                string action = (move ? "move" : "copy") + (named ? "-stream" : "-data");
                string dir = Directory.CreateDirectory(Path.Combine(root, "busy-" + action)).FullName;
                string to = Directory.CreateDirectory(Path.Combine(dir, "to")).FullName;
                string file = Path.Combine(dir, "item"), there = Path.Combine(to, "item");
                File.WriteAllText(file, "incoming");
                File.WriteAllText(there, "existing");
                if (named) SetStream(there, "notes", "stored");
                File.SetLastWriteTimeUtc(there, File.GetLastWriteTimeUtc(file).AddDays(-1));
                var plan = CopyPlan.Make(new[] { file }, to, CopyClash.ReplaceOlder, 1, CancellationToken.None, move: move);
                CopyResult result;
                using (var editor = named ? OpenStream(there, "notes", 0x40000000, Native.OPEN_EXISTING) :
                    File.Open(there, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    result = CopyRun.Run(plan, new CopyOptions { Move = move, Verify = true }, CancellationToken.None);
                    editor.WriteByte((byte)'X');
                }
                check(plan.Replaced == 1 && result.Failed == 1 && result.Moved == 0 && result.Files == 0 &&
                    File.Exists(file) && File.ReadAllText(file) == "incoming" && Directory.GetFiles(to).Length == 1 &&
                    File.ReadAllText(there) == (named ? "existing" : "Xxisting") && (!named || ReadStream(there, "notes") == "Xtored"),
                    action + " leaves both files and the editor's data in place");
            }

            if (!drive.IsNtfs || drive.Kind == DriveKind.Network || OsVersion.Build < 17763) return;
            foreach (bool move in new[] { false, true })
            {
                string action = move ? "move" : "copy";
                string dir = Directory.CreateDirectory(Path.Combine(root, "swap-" + action)).FullName;
                string to = Directory.CreateDirectory(Path.Combine(dir, "to")).FullName;
                string file = Path.Combine(dir, "item"), there = Path.Combine(to, "item"), old = Path.Combine(to, "old");
                File.WriteAllText(file, "incoming");
                File.WriteAllText(there, "existing");
                File.SetLastWriteTimeUtc(there, File.GetLastWriteTimeUtc(file).AddDays(-1));
                var plan = CopyPlan.Make(new[] { file }, to, CopyClash.ReplaceOlder, 1, CancellationToken.None, move: move);
                CopyRun.AfterOlderCheckForTests = () =>
                {
                    File.Move(there, old);
                    File.WriteAllText(there, "different");
                    File.SetLastWriteTimeUtc(there, File.GetLastWriteTimeUtc(file).AddDays(-2));
                };
                CopyResult result;
                try { result = CopyRun.Run(plan, new CopyOptions { Move = move, Verify = true }, CancellationToken.None); }
                finally { CopyRun.AfterOlderCheckForTests = null; }
                check(result.Skipped == 1 && result.Failed == 0 && File.ReadAllText(file) == "incoming" &&
                    Directory.GetFiles(to).Length == 2 && File.ReadAllText(old) == "existing" && File.ReadAllText(there) == "different",
                    action + " keeps a different file substituted after the last timestamp check");
            }
        }

        // ------------------------------------------------------------------ helpers

        static void PickedFiles(string root, string crowded, Action<bool, string> check)
        {
            var names = Enumerable.Range(0, 40).Select(i => Path.Combine(crowded, "pick Ω " + (39 - i) + ".bin")).ToArray();
            for (int i = 0; i < names.Length; i++) Write(names[i], 41 + i, i);
            SetStream(names[13], "side", "selected stream");
            string target = Directory.CreateDirectory(Path.Combine(root, "picked files")).FullName;
            string To(int i) => Path.Combine(target, Path.GetFileName(names[i]));
            CopyPlan Plan(string[] paths) => CopyPlan.Make(paths, target, CopyClash.Replace, 4, CancellationToken.None);

            File.WriteAllText(To(3), "old");
            var plan = Plan(names);
            var part = plan.Parts[plan.PartOf[0]];
            check(plan.UnreadCount == 0 && plan.Files == names.Length && plan.Replaced == 1 && plan.ReplacedBytes == 3 &&
                names.Select((path, i) => part.Name(i) == Path.GetFileName(path) && part.Size[i] == 41 + i).All(ok => ok),
                "a sparse selection preserves order, sizes and existing names across directory queries");
            File.WriteAllText(To(7), "late");
            using (var writer = File.Open(names[11], FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                var result = CopyRun.Run(plan, new CopyOptions { Verify = true }, CancellationToken.None);
                check(result.Files == names.Length - 2 && result.Failed == 1 && result.Skipped == 1 &&
                    ReadStream(To(13), "side") == "selected stream" &&
                    File.ReadAllText(To(7)) == "late" && !File.Exists(To(11)) && Directory.GetFiles(target).Length == names.Length - 1 &&
                    names.Select((path, i) => i == 7 || i == 11 || Same(path, To(i))).All(ok => ok),
                    "verified picks protect a late arrival and a source open for writing");
            }
            var original = IgnoredPaths.Current;
            try
            {
                IgnoredPaths.Current = new IgnoredPaths(new[] { names[2], To(5) });
                plan = Plan(names);
                check(plan.Files == names.Length - 2 && plan.UnreadCount == 1 &&
                    plan.Unread[0].StartsWith(names[5] + "\n", StringComparison.Ordinal),
                    "ignored sources and destinations stay out of a selection");
                var handed = CopyPlan.Make(new[] { names[2] }, target, CopyClash.Skip, 1, CancellationToken.None,
                    reportIgnoredPicks: true);
                var excluded = CopyRun.Run(handed, new CopyOptions(), CancellationToken.None);
                check(handed.Files == 0 && excluded.Files == 0 && excluded.Failed == 1 && excluded.ErrorCount == 1 &&
                    excluded.Errors.Contains(names[2] + "\n" + IgnoredPaths.Reason),
                    "a file manager cannot receive success for an explicitly selected ignored item");
            }
            finally { IgnoredPaths.Current = original; }

            var differentCase = (string[])names.Clone();
            differentCase[1] = Path.Combine(crowded, Path.GetFileName(names[1]).ToUpperInvariant());
            plan = Plan(differentCase);
            part = plan.Parts[plan.PartOf[0]];
            check(plan.Files == names.Length && plan.UnreadCount == 0 &&
                names.Select((path, i) => part.Name(i) == Path.GetFileName(path)).All(ok => ok),
                "a fresh lookup resolves the stored spelling without repeating a previous pick");

            var mixed = (string[])names.Clone();
            mixed[0] = names[1];
            mixed[2] = Path.Combine(crowded, "missing");
            mixed[3] = Directory.CreateDirectory(Path.Combine(crowded, "nested")).FullName;
            Write(Path.Combine(mixed[3], "child"), 7, 1);
            plan = Plan(mixed);
            check(plan.Files == names.Length - 2 && plan.UnreadCount == 1 && plan.Folders == 2 &&
                plan.Unread[0].StartsWith(mixed[2] + "\n", StringComparison.Ordinal),
                "a repeated name, a missing file and a folder use ordinary selection rules");
        }

        // A just-updated child's timestamps in its parent's index can lag its own.
        static void RecentFolders(string root, Action<bool, string> check)
        {
            var from = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            var nested = Directory.CreateDirectory(Path.Combine(from, "recent", "deep")).FullName;
            foreach (bool verify in new[] { false, true })
            {
                string target = Directory.CreateDirectory(Path.Combine(root, verify ? "checked" : "plain")).FullName;
                File.WriteAllText(Path.Combine(nested, verify ? "second" : "first"), "folder time");
                var result = Copy(new[] { from }, target, CopyClash.Skip, verify);
                bool same = result.Failed == 0 && result.DatesLeft == 0;
                foreach (string path in new[] { from, Path.GetDirectoryName(nested), nested })
                {
                    string copy = Path.Combine(target, "source") + path.Substring(from.Length);
                    same &= Directory.Exists(copy) && Directory.GetCreationTimeUtc(path) == Directory.GetCreationTimeUtc(copy) &&
                        Directory.GetLastWriteTimeUtc(path) == Directory.GetLastWriteTimeUtc(copy);
                }
                check(same, "Newly changed folders retain their own creation and modified times, verification " + verify);
            }
        }

        static void CopiesInPlace(string root, Action<bool, string> check)
        {
            string Local(string name) => Path.Combine(root, name);
            string file = Local("note.txt");
            Directory.CreateDirectory(root);
            File.WriteAllText(file, "mine");
            check(Throws(() => CopyPlan.Make(new[] { file }, root, CopyClash.Skip, 1, default)) &&
                Throws(() => CopyPlan.Make(new[] { file }, root, CopyClash.Replace, 1, default, move: true, duplicateInPlace: true)) &&
                Throws(() => CopyPlan.Make(new[] { root }, Local("inside"), CopyClash.KeepBoth, 1, default, duplicateInPlace: true)),
                "duplicating a file does not allow an implicit desktop copy, a move in place or a recursive copy");

            var options = new CopyOptions { Verify = true };
            foreach (var clash in new[] { CopyClash.Skip, CopyClash.ReplaceOlder, CopyClash.Replace, CopyClash.Review, CopyClash.KeepBoth })
            {
                string dir = Directory.CreateDirectory(Local(clash.ToString())).FullName;
                string PathIn(string name) => Path.Combine(dir, name);
                string first = PathIn("note.txt"), second = PathIn("plain");
                File.WriteAllText(first, "mine");
                File.WriteAllText(second, "second");
                File.WriteAllText(PathIn("note (2).txt"), "taken");
                var plan = CopyPlan.Make(new[] { first, second }, dir + "\\", clash, 4, default,
                    duplicateInPlace: clash != CopyClash.KeepBoth);
                File.WriteAllText(PathIn("note (3).txt"), "arrived");
                if (clash != CopyClash.KeepBoth) plan.Clash = CopyClash.Skip; // Explorer found nothing to replace.
                var result = CopyRun.Run(plan, options, default);
                check(plan.Replaced == 0 && plan.Kept == 0 && result.Files == 2 && result.Failed == 0 &&
                    File.ReadAllText(first) == "mine" && File.ReadAllText(PathIn("note (2).txt")) == "taken" &&
                    File.ReadAllText(PathIn("note (3).txt")) == "arrived" &&
                    Same(first, PathIn("note (4).txt")) && Same(second, PathIn("plain (2)")),
                    "a copy in place numbers each file around existing and late arrivals, " + clash);
            }

            string other = Directory.CreateDirectory(Local("other")).FullName;
            string incoming = Path.Combine(other, "note.txt"), conflict = Path.Combine(other, "conflict");
            File.WriteAllText(incoming, "incoming");
            File.WriteAllText(conflict, "replace");
            File.WriteAllText(Local("conflict"), "existing");
            var mixed = CopyPlan.Make(new[] { incoming, file, conflict }, root, CopyClash.Review, 4, default, duplicateInPlace: true);
            int calls = 0;
            options.Review = (item, token) => { calls++; return item.Source == conflict ? ConflictChoice.Replace : ConflictChoice.Cancel; };
            var copied = CopyRun.Run(mixed, options, default);
            check(mixed.Replaced == 1 && calls == 1 && copied.Files == 3 && copied.Failed == 0 &&
                File.ReadAllText(file) == "mine" && Same(conflict, Local("conflict")) &&
                new HashSet<string> { File.ReadAllText(Local("note (2).txt")), File.ReadAllText(Local("note (3).txt")) }.SetEquals(new[] { "mine", "incoming" }),
                "a mixed paste keeps selected originals even when first offered an outside file of the same name");
        }

        static void ReviewNames(string root, Action<bool, string> check)
        {
            string from = Directory.CreateDirectory(Path.Combine(root, "from")).FullName;
            string to = Directory.CreateDirectory(Path.Combine(root, "to")).FullName;
            string Src(string name) => Path.Combine(from, name);
            string Dst(string name) => Path.Combine(to, name);
            var date = new DateTime(2024, 8, 10, 12, 0, 0, DateTimeKind.Utc);
            string[] files = { Src("equal"), Src("newer"), Src("older") };
            for (int i = 0; i < files.Length; i++)
            {
                string dst = Dst(Path.GetFileName(files[i]));
                File.WriteAllText(files[i], "incoming");
                File.WriteAllText(dst, "original");
                File.SetLastWriteTimeUtc(files[i], date);
                File.SetLastWriteTimeUtc(dst, date.AddDays(i == 2 ? -1 : i));
            }

            int calls = 0;
            CopyPlan reviewed = null;
            CopyResult Run(string[] paths, Func<CopyConflict, ConflictChoice> choose, bool move = false)
            {
                calls = 0;
                var plan = reviewed = CopyPlan.Make(paths, to, CopyClash.Review, 4, CancellationToken.None, null, move: move);
                return CopyRun.Run(plan, new CopyOptions
                {
                    Verify = true, Move = move,
                    Review = (item, token) => { calls++; return choose(item); }
                }, CancellationToken.None);
            }

            var result = Run(files, item => ConflictChoice.SkipAll, move: true);
            check(calls == 1 && result.Skipped == 3 && files.All(File.Exists) &&
                Directory.GetFiles(to).All(path => File.ReadAllText(path) == "original"), "Skip all keeps both sides of a move");

            File.WriteAllText(Dst("equal (2)"), "taken");
            result = Run(files, item => ConflictChoice.KeepBothAll);
            check(calls == 1 && result.Files == 3 && result.Checked == 24 && result.Failed == 0 &&
                CopyHistory.Replaced(reviewed) == 0 && File.ReadAllText(Dst("equal (2)")) == "taken" &&
                File.ReadAllText(Dst("equal (3)")) == "incoming" && File.ReadAllText(Dst("older (2)")) == "incoming" &&
                File.ReadAllText(Dst("newer (2)")) == "incoming" && files.All(File.Exists) &&
                files.All(path => File.ReadAllText(Dst(Path.GetFileName(path))) == "original"),
                "Keep both for all verifies each copy, avoids taken numbers and records no replacements");
            foreach (bool cross in new[] { false, true })
            {
                string stem = cross ? "across" : "within";
                File.WriteAllText(Src(stem + ".txt"), "incoming");
                File.WriteAllText(Dst(stem + ".txt"), "original");
                CopyPlan.OtherDriveForTests = cross;
                try
                {
                    result = Run(new[] { Src(stem + ".txt"), Src("older") },
                        item => item.Source == Src("older") ? ConflictChoice.Skip : ConflictChoice.KeepBoth, move: true);
                }
                finally { CopyPlan.OtherDriveForTests = false; }
                check(calls == 2 && result.Failed == 0 && result.Skipped == 1 && CopyHistory.Replaced(reviewed) == 0 &&
                    File.Exists(Src("older")) && !File.Exists(Src(stem + ".txt")) &&
                    File.ReadAllText(Dst(stem + ".txt")) == "original" && File.ReadAllText(Dst(stem + " (2).txt")) == "incoming",
                    "Keep both on a move preserves the existing file and the skipped source, cross drive " + cross);
            }

            bool details = true;
            result = Run(files, item =>
            {
                details &= item.SourceSize == 8 && item.DestinationSize == 8 &&
                    item.SourceModified == date.ToFileTimeUtc() && item.Remaining == 4 - calls &&
                    item.DestinationModified == File.GetLastWriteTimeUtc(item.Destination).ToFileTimeUtc();
                return item.Source == Src("newer") ? ConflictChoice.Replace : ConflictChoice.Skip;
            });
            check(details && calls == 3 && result.Skipped == 2 && result.Failed == 0 &&
                File.ReadAllText(Dst("newer")) == "incoming" && File.ReadAllText(Dst("equal")) == "original" &&
                File.ReadAllText(Dst("older")) == "original", "Review equal, newer and older files individually");

            result = Run(new[] { Src("equal") }, item =>
            {
                File.Move(item.Destination, Dst("previous"));
                File.WriteAllText(item.Destination, "new data");
                File.SetLastWriteTimeUtc(item.Destination, date);
                return ConflictChoice.Replace;
            }, move: true);
            check(calls == 1 && result.Skipped == 1 && File.Exists(Src("equal")) &&
                File.ReadAllText(Dst("equal")) == "new data", "A different file with identical size and date is never replaced");

            foreach (bool move in new[] { false, true })
            {
                result = Run(new[] { Src("equal") }, item =>
                {
                    File.Move(item.Source, Src("before"));
                    File.WriteAllText(item.Source, "switched");
                    File.SetLastWriteTimeUtc(item.Source, date);
                    return ConflictChoice.Replace;
                }, move);
                check(calls == 1 && result.Failed + result.Skipped == 1 && File.ReadAllText(Src("equal")) == "switched" &&
                    File.ReadAllText(Dst("equal")) == "new data", "Changing the incoming file cancels its replacement on " + (move ? "move" : "copy"));
                File.Delete(Src("equal"));
                File.Move(Src("before"), Src("equal"));
            }

            File.WriteAllText(Src("separate"), "complete");
            bool continued = false;
            result = Run(new[] { Src("older"), Src("separate") }, item =>
            {
                continued = SpinWait.SpinUntil(() => File.Exists(Dst("separate")) &&
                    FileReady(Dst("separate")), 5000);
                return ConflictChoice.Cancel;
            });
            check(continued && calls == 1 && result.Stopped && File.ReadAllText(Dst("separate")) == "complete" &&
                File.ReadAllText(Dst("older")) == "original", "New files can finish during review and survive cancellation");

            result = Run(files, item => ConflictChoice.ReplaceAll);
            check(calls == 1 && result.Files == 3 && result.Checked == 24 && result.Failed == 0 &&
                files.All(path => File.ReadAllText(Dst(Path.GetFileName(path))) == "incoming"), "Apply to all verifies each replacement");

            File.WriteAllText(Src("older"), "different");
            using (File.Open(Dst("older"), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                result = Run(new[] { Src("older") }, item => ConflictChoice.Replace);
            check(calls == 1 && result.Failed + result.Skipped == 1 && File.ReadAllText(Dst("older")) == "incoming",
                "A writer that shares delete still prevents replacement");

            foreach (bool otherDrive in new[] { false, true })
            {
                string name = otherDrive ? "cross" : "local";
                File.WriteAllText(Src(name), "move this");
                File.WriteAllText(Dst(name), "old");
                CopyPlan.OtherDriveForTests = otherDrive;
                try { result = Run(new[] { Src("older"), Src(name) }, item =>
                    item.Source == Src(name) ? ConflictChoice.Replace : ConflictChoice.Skip, move: true); }
                finally { CopyPlan.OtherDriveForTests = false; }
                check(calls == 2 && result.Skipped == 1 && result.Failed == 0 && !File.Exists(Src(name)) &&
                    File.ReadAllText(Dst(name)) == "move this" && File.ReadAllText(Src("older")) == "different" &&
                    File.ReadAllText(Dst("older")) == "incoming", "A mixed " + name + " move only removes the approved source");
            }

            static bool FileReady(string path)
            {
                try { using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); return file.Length == 8; }
                catch (IOException) { return false; }
            }
        }

        static void FolderMoves(string root, Action<bool, string> check)
        {
            string target = Path.Combine(root, "move-target");
            Directory.CreateDirectory(target);
            bool other = CopyPlan.OtherDriveForTests;
            try
            {
                CopyPlan.OtherDriveForTests = true;
                foreach (bool move in new[] { false, true })
                foreach (bool atSource in new[] { false, true })
                {
                    string name = "before-" + (move ? "move" : "copy") + (atSource ? "-from" : "-to");
                    string source = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                    string copy = Directory.CreateDirectory(Path.Combine(target, name)).FullName;
                    File.WriteAllText(Path.Combine(source, "file"), "original");
                    var plan = CopyPlan.Make(new[] { source }, target, CopyClash.Skip, 1, default, move: move);
                    string path = atSource ? source : copy;
                    Directory.Move(path, path + "-aside");
                    Directory.CreateDirectory(path);
                    if (atSource) File.WriteAllText(Path.Combine(path, "file"), "unrelated");
                    var result = CopyRun.Run(plan, new CopyOptions { Move = move }, default);
                    check(result.Failed != 0 && result.Files == 0 && !File.Exists(Path.Combine(copy, "file")) &&
                        File.ReadAllText(Path.Combine(source, "file")) == (atSource ? "unrelated" : "original"),
                        "a changed folder is refused before the first write, " + name);
                }
                foreach (string test in new[] { "empty-flush", "empty-short", "empty-ok" })
                {
                    string original = Path.Combine(root, test);
                    string empty = Path.Combine(original, "nested");
                    Directory.CreateDirectory(empty);
                    var plan = CopyPlan.Make(new[] { original }, target, CopyClash.Skip, 1, CancellationToken.None, move: true);
                    var options = new CopyOptions { Move = true, FailFlush = test == "empty-flush", ShortMarker = test == "empty-short" };
                    var result = CopyRun.Run(plan, options, CancellationToken.None);
                    bool arrived = Directory.Exists(Path.Combine(target, test, "nested"));
                    if (test == "empty-ok")
                        check(arrived && result.FoldersRemoved == 2 && result.Failed == 0 && !Directory.Exists(original),
                            "A confirmed empty tree moves with its nested folders");
                    else
                        check(arrived && result.FoldersRemoved == 0 && result.Failed != 0 && result.ErrorCount != 0 &&
                            Directory.Exists(empty) && !Directory.EnumerateFiles(target).Any(),
                            "Move keeps the empty tree if the destination check fails: " + test);
                }
                foreach (bool atSource in new[] { true, false })
                {
                    string name = atSource ? "swapped-source" : "swapped-target";
                    string source = Path.Combine(root, name);
                    Directory.CreateDirectory(source);
                    string path = atSource ? source : Path.Combine(target, name);
                    var plan = CopyPlan.Make(new[] { source }, target, CopyClash.Skip, 1, CancellationToken.None, move: true);
                    var options = new CopyOptions { Move = true, BeforeRemoval = () =>
                    {
                        Directory.Move(path, path + "-aside");
                        Directory.CreateDirectory(path);
                    } };
                    var result = CopyRun.Run(plan, options, CancellationToken.None);
                    check(result.FoldersRemoved == 0 && result.Failed != 0 && Directory.Exists(source) &&
                        Directory.Exists(path) && Directory.Exists(path + "-aside"), "Move keeps both folders after a swap at " + name);
                }
                if (VolumeInfo.ForPath(root).IsNtfs)
                {
                    string folder = Path.Combine(root, "folder-stream");
                    Directory.CreateDirectory(folder);
                    SetStream(folder, "notes", "keep");
                    var result = Move(new[] { folder }, target, CopyClash.Skip);
                    check(result.FoldersRemoved == 0 && result.Failed != 0 && Directory.Exists(folder) &&
                        ReadStream(folder, "notes") == "keep", "Move keeps an original folder that holds named data");
                }
            }
            finally { CopyPlan.OtherDriveForTests = other; }
        }

        static void LongNames(string root, Action<bool, string> check)
        {
            // One extra 64 KiB of UTF-16 would wrap a USHORT back to the valid prefix.
            string suffix = string.Concat(Enumerable.Repeat("\\" + new string('a', 127), 256));
            string target = Path.Combine(root, "long-target");
            Directory.CreateDirectory(target);
            string nt = CopyNative.NtPath(target) + suffix;
            fixed (char* p = nt)
            {
                int status = CopyNative.Create(IntPtr.Zero, p, nt.Length, CopyNative.FILE_READ_ATTRIBUTES,
                    Native.FILE_SHARE_ALL, CopyNative.FILE_OPEN, CopyNative.FILE_DIRECTORY_FILE, 0, 0, out IntPtr h);
                if (h != IntPtr.Zero) Native.NtClose(h);
                check(status != 0 && h == IntPtr.Zero, "An oversized native name cannot open the shorter folder");
                status = Native.OpenDirectory(IntPtr.Zero, p, nt.Length, out h);
                if (h != IntPtr.Zero) Native.NtClose(h);
                check(status != 0 && h == IntPtr.Zero, "An oversized scan path cannot list the shorter folder");
            }
            string file = Path.Combine(target, "file");
            File.WriteAllText(file, "keep");
            check(!Native.QueryFileSize(file + suffix, out _, out _), "An oversized path cannot report a different file's size");

            bool other = CopyPlan.OtherDriveForTests;
            try
            {
                CopyPlan.OtherDriveForTests = true;
                foreach (bool move in new[] { false, true })
                {
                    string source = Path.Combine(root, move ? "long-move" : "long-copy");
                    Directory.CreateDirectory(source);
                    var plan = CopyPlan.Make(new[] { source }, target, CopyClash.Skip, 1, CancellationToken.None, move: move);
                    string prefix = plan.To[0];
                    if (move) Directory.CreateDirectory(prefix);
                    // Simulate a deep destination without building a tree too deep for cleanup.
                    plan.To[0] += suffix;
                    var result = CopyRun.Run(plan, new CopyOptions { Move = move }, CancellationToken.None);
                    check(result.Failed == 1 && result.FoldersMade == 0 && result.FoldersRemoved == 0 &&
                        Directory.Exists(source) && Directory.Exists(prefix) == move, move
                        ? "An existing prefix of a long destination cannot authorize removing the original"
                        : "A long destination cannot create a folder at its shorter prefix");
                }
            }
            finally { CopyPlan.OtherDriveForTests = other; }
        }

        static CopyResult Copy(string[] sources, string target, CopyClash clash, bool verify = true, CopyOptions options = null)
        {
            var plan = CopyPlan.Make(sources, target, clash, 4, CancellationToken.None);
            options ??= new CopyOptions();
            options.Verify = verify;
            return CopyRun.Run(plan, options, CancellationToken.None);
        }

        static CopyResult Move(string[] sources, string target, CopyClash clash)
        {
            var plan = CopyPlan.Make(sources, target, clash, 4, CancellationToken.None, null, move: true);
            return CopyRun.Run(plan, new CopyOptions { Move = true }, CancellationToken.None);
        }

        static void TransferUndo(string root, Action<bool, string> check)
        {
            string previous = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(root, "data"));
            try
            {
                CopyResult Run(string[] paths, string target, CopyClash clash = CopyClash.Skip)
                {
                    var plan = CopyPlan.Make(paths, target, clash, 4, CancellationToken.None, null, move: true);
                    var result = CopyRun.Run(plan, new CopyOptions { Move = true, RecordUndo = true }, CancellationToken.None);
                    CopyHistory.Record(result, paths, target, "paste", CopyHistory.Replaced(plan), TimeSpan.Zero);
                    return result;
                }
                string Journal(CopyResult result) => Path.Combine(OrganizeRun.LogFolder, result.UndoKey + ".log");
                int Undo(string log, out List<string> problems) =>
                    OrganizeRun.Undo(log, new OrganizeRun.Progress(), CancellationToken.None, out problems);
                // Use the child's actual change time as the rename time so the tie
                // is deterministic even when the clock ticks between operations.
                string tied = Directory.CreateDirectory(Path.Combine(root, "tied")).FullName;
                string leaf = Path.Combine(tied, "item");
                var before = Spacetide.Core.Scanning.UsnJournal.Query(Path.GetPathRoot(root));
                File.WriteAllText(leaf, "data");
                var after = Spacetide.Core.Scanning.UsnJournal.Query(Path.GetPathRoot(root));
                using (var file = Native.CreateFileW(leaf, Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL,
                    IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (!CopyNative.Query(file.DangerousGetHandle(), out var entry)) throw new IOException("Missing test file.");
                    check(!OrganizeRun.TreeUnchanged(tied, entry.Changed, before, default) &&
                        !OrganizeRun.TreeUnchanged(tied, entry.Changed, default, default),
                        "Undo rejects a same-tick addition and an ambiguous legacy folder record");
                    if (after.IsValid)
                        check(OrganizeRun.TreeUnchanged(tied, entry.Changed, after, default),
                            "Undo accepts a tied timestamp when the change journal proves the file was already there");
                }
                foreach (bool across in new[] { false, true })
                {
                    CopyPlan.OtherDriveForTests = across;
                    string folder = Path.Combine(root, across ? "across" : "same");
                    string src = Directory.CreateDirectory(Path.Combine(folder, "source")).FullName;
                    string dst = Directory.CreateDirectory(Path.Combine(folder, "target")).FullName;
                    string Old(string name) => Path.Combine(src, name);
                    string New(string name) => Path.Combine(dst, name);
                    string[] paths = new[] { "ordinary", "occupied", "edited", "swapped", "locked" }.Select(Old).ToArray();
                    foreach (string path in paths) File.WriteAllText(path, "first");
                    var result = Run(paths, dst);
                    string log = Journal(result);
                    check(result.Failed == 0 && File.Exists(log) && CopyHistory.Read().Any(e => e.UndoKey == result.UndoKey) &&
                        (across ? result.Checked == 25 && result.Removed == 5 : result.Moved == 5 && result.Checked == 0),
                        $"transfer Undo records only completed moves and links the summary (across drives: {across})");
                    File.WriteAllText(Old("occupied"), "protected");
                    var time = File.GetLastWriteTimeUtc(New("edited"));
                    File.WriteAllText(New("edited"), "later");
                    File.SetLastWriteTimeUtc(New("edited"), time);
                    File.Move(New("swapped"), New("elsewhere"));
                    File.WriteAllText(New("swapped"), "other");
                    using (File.Open(New("locked"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var put = new OrganizeRun.Progress();
                        int restored = OrganizeRun.Undo(log, put, CancellationToken.None, out var problems);
                        check(put.PutBack.Count == 1 && put.PutBack.TryGetValue(New("ordinary"), out string at) && at == Old("ordinary") && put.Folders().SetEquals(new[] { src, dst }),
                            $"Undo says what is back and which folders a scan has to read again (across drives: {across})");
                        check(restored == 1 && problems.Count == 4 && File.ReadAllText(Old("ordinary")) == "first" &&
                            !File.Exists(New("ordinary")) && File.ReadAllText(Old("occupied")) == "protected" &&
                            File.ReadAllText(New("occupied")) == "first" && !File.Exists(Old("edited")) &&
                            File.ReadAllText(New("edited")) == "later" && File.ReadAllText(New("swapped")) == "other" &&
                            File.ReadAllText(New("elsewhere")) == "first" && !File.Exists(Old("swapped")) && !File.Exists(Old("locked")),
                            $"Undo skips edited, replaced, locked and occupied files (across drives: {across}, {restored} restored)");
                    }
                    File.Move(Old("occupied"), Old("protected"));
                    File.WriteAllText(Old("ordinary"), "kept");
                    int retry = Undo(log, out var remaining);
                    check(retry == 2 && remaining.Count == 2 && File.ReadAllText(Old("ordinary")) == "kept" &&
                        File.ReadAllText(Old("occupied")) == "first" && File.ReadAllText(Old("locked")) == "first" &&
                        File.ReadAllText(Old("protected")) == "protected" && OrganizeRun.ReadHistoryRun(log).Restored == 3,
                        $"retry touches only outstanding moves (across drives: {across})");
                    var single = new[] { Old("no-undo") };
                    File.WriteAllText(single[0], "test");
                    var unrecorded = CopyRun.Run(CopyPlan.Make(single, dst, CopyClash.Skip, 4, default, move: true),
                        new CopyOptions { Move = true, RecordUndo = false }, default);
                    CopyHistory.Record(unrecorded, single, dst, "page", 0, TimeSpan.Zero);
                    check(unrecorded.Failed == 0 && !unrecorded.SkippedMoveFlush && unrecorded.UndoKey == null &&
                        (across ? unrecorded.Checked == 4 && unrecorded.Removed == 1 : unrecorded.Moved == 1) &&
                        !File.Exists(single[0]) && File.ReadAllText(New("no-undo")) == "test" && File.Exists(log) &&
                        CopyHistory.Read().Any(e => e.Source == single[0] && e.UndoDisabled && e.UndoKey == null),
                        $"opting out of move Undo keeps checks, summaries and earlier journals (across drives: {across})");
                    File.WriteAllText(Old("duplicate"), "moved");
                    File.WriteAllText(New("duplicate"), "existing");
                    var renamed = Run(new[] { Old("duplicate") }, dst, CopyClash.KeepBoth);
                    check(renamed.UndoKey != null && Undo(Journal(renamed), out var clashes) == 1 && clashes.Count == 0 &&
                        File.ReadAllText(Old("duplicate")) == "moved" && File.ReadAllText(New("duplicate")) == "existing",
                        $"Undo follows the name chosen by Keep both (across drives: {across})");
                    File.WriteAllText(Old("replace"), "incoming");
                    File.WriteAllText(New("replace"), "old");
                    var replaced = Run(new[] { Old("replace") }, dst, CopyClash.Replace);
                    check(replaced.UndoKey == null && File.ReadAllText(New("replace")) == "incoming",
                        "a replacement never offers to restore an overwritten file");
                    var tree = Directory.CreateDirectory(Old("tree")).FullName;
                    File.WriteAllText(Path.Combine(tree, "nested"), "inside");
                    var moved = Run(new[] { tree }, dst);
                    check(Undo(Journal(moved), out var issues) == 1 && issues.Count == 0 &&
                        File.ReadAllText(Path.Combine(tree, "nested")) == "inside" && !File.Exists(Path.Combine(New("tree"), "nested")) &&
                        File.Exists(Path.ChangeExtension(Journal(moved), ".undone")),
                        $"Undo restores a moved tree and marks its journal complete (across drives: {across})");
                    if (!across)
                    {
                        Directory.CreateDirectory(Path.Combine(tree, "child"));
                        var again = Run(new[] { tree }, dst);
                        string extra = Path.Combine(New("tree"), "child", "added");
                        File.WriteAllText(extra, "added after move");
                        check(Undo(Journal(again), out var changed) == 0 && changed.Count == 1 &&
                            !Directory.Exists(tree) && File.ReadAllText(extra) == "added after move",
                            "Undo skips a whole folder when a nested item has changed");
                    }
                    else
                    {
                        // Cross several removal batches and leave a short final batch.
                        var batch = Enumerable.Range(0, 131).Select(i => Old("batch-" + i)).ToArray();
                        foreach (string path in batch) File.WriteAllText(path, Path.GetFileName(path));
                        var plan = CopyPlan.Make(batch, dst, CopyClash.Skip, 4, CancellationToken.None, move: true);
                        var move = CopyRun.Run(plan, new CopyOptions { Move = true, SkipMoveVerification = true,
                            ForceFileFlush = true, RecordUndo = true }, CancellationToken.None);
                        check(move.Removed == batch.Length && move.Failed == 0 && move.Kept == 0 && !move.Verified &&
                            !move.SkippedMoveFlush && move.UndoKey != null && batch.All(path => !File.Exists(path) &&
                                File.ReadAllText(New(Path.GetFileName(path))) == Path.GetFileName(path)),
                            "confirmed move without read-back records a full batch and its tail");
                        File.WriteAllText(batch[16], "occupied");
                        int undone = Undo(Journal(move), out var skipped);
                        check(undone == batch.Length - 1 && skipped.Count == 1 && File.ReadAllText(batch[16]) == "occupied" &&
                            File.ReadAllText(New("batch-16")) == "batch-16" && batch.Where(path => path != batch[16])
                                .All(path => File.ReadAllText(path) == Path.GetFileName(path) && !File.Exists(New(Path.GetFileName(path)))),
                            "batch Undo restores every eligible item and never replaces an occupied original");
                    }
                }
            }
            finally
            {
                CopyPlan.OtherDriveForTests = false;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous);
            }
        }

        static string First(CopyResult result) => result.Errors.Count == 0 ? "" : " " + result.Errors[0].Replace("\n", ": ");

        static string Long(string path) => Organizer.Long(path);

        /// <summary>The copy history: one whole line a run from programs that end at the same moment, read back newest
        /// first, a line it cannot read left out, and trimmed to the newest runs.</summary>
        static void History(string root, Action<bool, string> check)
        {
            string saved = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            string data = Path.Combine(root, "history-data");
            foreach (string log in new[] { @"C:\Mixed_09\copies.log", @"c:\i-ß\数据\copies.log", "x\\\U00010428" })
            {
                ulong expected = 14695981039346656037UL;
                foreach (char c in log.ToUpperInvariant()) expected = unchecked((expected ^ c) * 1099511628211UL);
                check(CopyHistory.PathHash(log) == expected, "history lock names retain invariant case mapping for " + log);
            }
            var savedLimit = CopyHistory.ReadLimit;
            var cap = default(CopyHistory.Limit);
            CopyHistory.ReadLimit = () => cap;
            bool Trim(int runs)
            {
                cap = new CopyHistory.Limit(runs);
                return CopyHistory.Trim();
            }
            try
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
                var sources = new[] { @"E:\Photos\a.jpg", @"E:\Photos\b\tab\tname.jpg" };
                // Eight writers at once, fifty runs each. Every line must be whole and read back.
                var writers = Enumerable.Range(0, 8).Select(w => new Thread(() =>
                {
                    for (int i = 0; i < 50; i++)
                        CopyHistory.Record(new CopyResult { Files = 1000 * w + i, Bytes = 1L << 30, FoldersMade = 2 }, sources, @"F:\Backup\Photos", "paste", 0,
                            TimeSpan.FromMilliseconds(1234));
                })).ToList();
                writers.ForEach(t => t.Start());
                writers.ForEach(t => t.Join());
                var runs = CopyHistory.Read();
                var counts = new HashSet<long>(runs.Select(r => r.Files));
                check(runs.Count == 400 && counts.Count == 400 && runs.All(r => r.Bytes == 1L << 30 && r.Folders == 2 && r.Items == 2 &&
                    r.Target == @"F:\Backup\Photos" && r.Source == sources[0] && r.Took.TotalMilliseconds == 1234 && !r.Move && r.Origin == "paste"),
                    $"the copy history keeps one whole line for each of 400 runs written at once, read {runs.Count}");
                var move = new CopyResult { Move = true, Moved = 3, Files = 2, Removed = 2, FoldersMoved = 1, Bytes = 5, Verified = true, Stopped = true, Failed = 1, Kept = 2, Skipped = 4 };
                CopyHistory.Record(move, new[] { "C:\\one\ttwo" }, "D:\\to", "handed", 6, TimeSpan.FromSeconds(2));
                var last = CopyHistory.Read()[0];
                check(last.Move && last.Files == 5 && last.Folders == 1 && last.Verified && last.Stopped && last.Failed == 1 && last.Kept == 2 &&
                    last.Skipped == 4 && last.Replaced == 6 && last.Source == "C:\\one two" && last.Origin == "handed" && CopyHistory.Read().Count == 401,
                    "a move's line keeps its outcome, and a tab in a name cannot split it");
                check(!last.SkippedMoveFlush, "protected moves do not report a skipped write confirmation");
                check(Trim(10) && CopyHistory.Read().Count == 10 && CopyHistory.Read()[0].Move && Trim(0) && CopyHistory.Read().Count == 10,
                    "All runs leaves every previously retained transfer intact");
                check(Trim(5) && CopyHistory.Read().Count == 5 && CopyHistory.Read()[0].Move,
                    "the copy history keeps the newest runs when trimmed");
                string[] fields = File.ReadAllLines(CopyHistory.FilePath).Last().Split('\t');
                var instant = new DateTime(2026, 1, 20, 11, 32, 47, DateTimeKind.Utc);
                fields[1] = instant.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
                check(fields[0] == "2" && CopyHistory.Parse(string.Join("\t", fields)).When == instant.ToLocalTime(),
                    "new UTC records show the time on this PC");
                fields[0] = "1";
                check(CopyHistory.Parse(string.Join("\t", fields)).When.Ticks == instant.Ticks,
                    "an earlier local timestamp stays local");
                fields[8] = "9223372036854775807";
                check(CopyHistory.Parse(string.Join("\t", fields)) == null, "an invalid duration cannot hide the rest of the history");

                // Complete another copy precisely when the new log is ready to replace the old one.
                var concurrent = new Thread(() => CopyHistory.Record(new CopyResult { Files = 77 }, sources,
                    @"D:\late", "paste", 0, TimeSpan.Zero));
                try
                {
                    var expected = CopyHistory.Read().Take(3).Select(r => r.Files).ToArray();
                    CopyHistory.BeforeReplaceForTests = () => { CopyHistory.BeforeReplaceForTests = null; concurrent.Start(); concurrent.Join(100); };
                    bool trimmed = Trim(4);
                    check(trimmed && concurrent.Join(5000) && CopyHistory.Read().Count == 4 &&
                        CopyHistory.Read()[0].Target == @"D:\late" && CopyHistory.Read().Skip(1).Select(r => r.Files).SequenceEqual(expected),
                        "a copy ending during history trimming stays in the log with exactly the newest runs");
                }
                finally { CopyHistory.BeforeReplaceForTests = null; }

                cap = default;
                CopyHistory.Record(move, sources, "another", "page", 0, TimeSpan.Zero);
                File.AppendAllText(CopyHistory.FilePath, "3\tfrom a later version\r\nnot a line\r\n");
                check(CopyHistory.Read().Count == 5, "lines the copy history cannot read are left out");
                using (AppData.HoldWrites(new[] { data }))
                {
                    CopyHistory.Record(move, sources, "D:\\to", "page", 0, TimeSpan.Zero);
                    check(CopyHistory.Read().Count == 5 && !Trim(1), "nothing is added to the copy history while Recover searches its drive");
                }

                string tail = "3\t" + new string('\u00e9', 33000) + "\r\n" + "3\tkept\r\n";
                File.WriteAllText(CopyHistory.FilePath, "drop\r\n\r\n" + tail);
                string other = CopyHistory.FilePath + ".tmp";
                File.WriteAllText(other, "unrelated");
                check(Trim(2) && File.ReadAllText(CopyHistory.FilePath) == tail && File.ReadAllText(other) == "unrelated",
                    "trimming keeps whole unknown records across blocks and leaves an existing temporary name alone");

                const int mib = 1 << 20;
                var large = string.Concat(Enumerable.Repeat("3\t" + new string('a', 4092) + "\r\n", 1025));
                File.WriteAllText(CopyHistory.FilePath, large);
                cap = default;
                CopyHistory.Record(move, sources, "all", "paste", 0, TimeSpan.Zero);
                check(CopyHistory.Trim() && File.ReadAllText(CopyHistory.FilePath).StartsWith(large, StringComparison.Ordinal) &&
                    CopyHistory.Read().Single().Target == "all", "All runs appends beyond 4 MiB without dropping any bytes");

                cap = new CopyHistory.Limit(1, bySize: true);
                string exact = large.Substring(0, mib);
                File.WriteAllText(CopyHistory.FilePath, "older\r\n" + exact);
                check(CopyHistory.Trim() && File.ReadAllText(CopyHistory.FilePath) == exact,
                    "a complete record exactly on the selected MiB boundary stays");
                string newest = exact.Substring(4096);
                File.WriteAllText(CopyHistory.FilePath, "older\r\n3\t" + new string('\u00e9', 2049) + "x\r\n" + newest);
                check(CopyHistory.Trim() && File.ReadAllText(CopyHistory.FilePath) == newest,
                    "a size boundary inside a UTF-8 character drops the entire old record");
                File.WriteAllText(CopyHistory.FilePath, exact);
                CopyHistory.Record(move, sources, "latest", "explorer", 0, TimeSpan.Zero);
                check(new FileInfo(CopyHistory.FilePath).Length <= mib && File.ReadAllText(CopyHistory.FilePath).StartsWith(newest, StringComparison.Ordinal) &&
                    CopyHistory.Read().Single().Target == "latest", "the append crossing a size limit applies it immediately");
                string original = File.ReadAllText(CopyHistory.FilePath);
                try
                {
                    CopyHistory.BeforeReplaceForTests = () => cap = default;
                    check(!Trim(1) && File.ReadAllText(CopyHistory.FilePath) == original,
                        "switching to All runs cancels a pending destructive trim");
                }
                finally { CopyHistory.BeforeReplaceForTests = null; }
            }
            finally
            {
                CopyHistory.ReadLimit = savedLimit;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", saved);
            }
        }

        static void Write(string path, int size, int seed)
        {
            Directory.CreateDirectory(Long(Path.GetDirectoryName(path)));
            var data = new byte[size];
            ulong x = 0x9E3779B97F4A7C15UL * (ulong)(seed + 1);
            for (int i = 0; i < size; i++)
            {
                if ((i & 7) == 0) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; }
                data[i] = (byte)(x >> ((i & 7) * 8));
            }
            File.WriteAllBytes(Long(path), data);
        }

        static FileStream OpenStream(string file, string stream, uint access, uint disposition) => new FileStream(
            Native.CreateFileW(Long(file) + ":" + stream, access, Native.FILE_SHARE_ALL, IntPtr.Zero, disposition, 0, IntPtr.Zero),
            access == 0x40000000 ? FileAccess.Write : FileAccess.Read);

        internal static void SetStream(string file, string stream, string text)
        {
            using var writer = new StreamWriter(OpenStream(file, stream, 0x40000000, 2), new System.Text.UTF8Encoding(false));
            writer.Write(text);
        }

        internal static string ReadStream(string file, string stream)
        {
            using var reader = new StreamReader(OpenStream(file, stream, 0x80000000, Native.OPEN_EXISTING));
            return reader.ReadToEnd();
        }

        static bool Same(string a, string b) => OrganizeRun.SameContents(Long(a), Long(b), CancellationToken.None);

        static bool Throws(Action action)
        {
            try { action(); return false; }
            catch (IOException) { return true; }
        }

        /// <summary>What the user is told when it is refused, or null.</summary>
        static string Refusal(Action action)
        {
            try { action(); return null; }
            catch (IOException ex) { return ex.Message; }
        }

        static long Allocated(string path)
        {
            if (CopyNative.Create(IntPtr.Zero, CopyNative.NtPath(path), CopyNative.FILE_READ_ATTRIBUTES | CopyNative.SYNCHRONIZE, 7, CopyNative.FILE_OPEN,
                    CopyNative.FILE_SYNCHRONOUS_IO_NONALERT, 0, 0, out IntPtr file) != 0) return -1;
            CopyNative.Query(file, out var info);
            Native.NtClose(file);
            return info.Allocated;
        }

        /// <summary>Makes the copy's drive give back other bytes for one block: junk is written over it right after
        /// the block itself, before it is read back.</summary>
        static void Corrupt(Func<long, int, bool> when)
        {
            CopyRun.AfterWriteForTests = (file, at, length) =>
            {
                if (!when(at, length)) return;
                IntPtr junk = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)4096, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                for (int i = 0; i < 4096; i++) ((byte*)junk)[i] = 0xEE;
                long pos = at;
                CopyNative.NtWriteFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, (byte*)junk, (uint)Math.Min(length, 4096), &pos, IntPtr.Zero);
                Native.VirtualFree(junk, UIntPtr.Zero, Native.MEM_RELEASE);
            };
        }

        /// <summary>Whether every file and folder under <paramref name="a"/> is under <paramref name="b"/> with the
        /// same data, named streams, dates and attributes, and nothing else is.</summary>
        static bool SameTree(string a, string b, out string differs)
        {
            differs = "";
            // (not Archive: a copy is a new file to a backup, and gets it as from Windows' own copy)
            const FileAttributes kept = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System;
            var here = Directory.EnumerateFileSystemEntries(Long(a), "*", SearchOption.AllDirectories).Select(p => p.Substring(Long(a).Length)).ToList();
            var there = new HashSet<string>(Directory.EnumerateFileSystemEntries(Long(b), "*", SearchOption.AllDirectories).Select(p => p.Substring(Long(b).Length)),
                StringComparer.OrdinalIgnoreCase);
            if (here.Count != there.Count) { differs = here.Count + " entries against " + there.Count; return false; }
            foreach (string name in here)
            {
                string x = Long(a) + name, y = Long(b) + name;
                if (!there.Contains(name)) { differs = "missing " + name; return false; }
                if (Directory.Exists(x)) { if (!Directory.Exists(y)) { differs = "no folder " + name; return false; } continue; }
                var fx = new FileInfo(x);
                var fy = new FileInfo(y);
                if (!fy.Exists || fx.Length != fy.Length || !OrganizeRun.SameContents(x, y, CancellationToken.None)) { differs = "data of " + name; return false; }
                if (fx.LastWriteTimeUtc != fy.LastWriteTimeUtc || fx.CreationTimeUtc != fy.CreationTimeUtc) { differs = "dates of " + name; return false; }
                if ((fx.Attributes & kept) != (fy.Attributes & kept)) { differs = "attributes of " + name; return false; }
            }
            return true;
        }
    }
}
