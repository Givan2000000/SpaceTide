using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    static partial class Fixtures
    {
        /// <summary>The tests of one folder read again alone.</summary>
        internal static bool Rescan(StringBuilder sb, string root)
        {
            _fail = 0;
            RescanFixture(sb, Path.GetFullPath(root));
            return _fail == 0;
        }

        /// <summary>--bench-rescan: a full scan of a place, one folder of it read again, and a refresh, in turn. Only reads.</summary>
        internal static bool RescanTimes(StringBuilder sb, string place, string folder, int rounds)
        {
            var times = new Dictionary<string, List<double>>();
            void Time(string what, Action act)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                act();
                (times.TryGetValue(what, out var list) ? list : times[what] = new List<double>()).Add(watch.Elapsed.TotalMilliseconds);
            }
            FileTree scan = null;
            string why = null, note = "";
            for (int round = 0; round < rounds; round++)
            {
                Time("full scan", () => scan = ScanDir(place));
                Time("the folder read again", () => scan = ScanEngine.Refresh(scan, new ScanOptions { Path = place, Method = ScanMethod.Enumerate, PreviousSet = scan, Rescan = folder,
                    ChangedPaths = new[] { folder }, Listings = new DirectoryScanner.FolderListings(new[] { folder }) }, new ScanProgress(), CancellationToken.None, out why));
                if (scan == null) { sb.AppendLine("The folder could not be read again: " + why); return false; }
                note = scan.RefreshNote;
                Time("refresh", () => ScanEngine.Refresh(scan, new ScanOptions { Path = place, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None, out why));
                var before = scan;
                Time("the folder read again in place", () => ScanEngine.UpdateFolders(before, new ScanOptions { Path = place, Method = ScanMethod.Enumerate,
                    ChangedPaths = new[] { folder }, Listings = new DirectoryScanner.FolderListings(new[] { folder }) }, new ScanProgress(), CancellationToken.None));
            }
            int at = scan.FindByPath(folder);
            sb.AppendLine($"{place}: {scan.Files[scan.Root]:N0} files; {folder}: {scan.Files[at]:N0} files in {scan.Dirs[at]:N0} folders");
            foreach (var (what, list) in times.Select(pair => (pair.Key, pair.Value)))
                sb.AppendLine($"  {what,-32} median {list.OrderBy(ms => ms).ElementAt(list.Count / 2),8:N0} ms   ({string.Join(", ", list.Select(ms => ms.ToString("N0")))})");
            sb.AppendLine("  " + note);
            return true;
        }

        /// <summary>One folder of a scan is read again from the start: it shows what is there now, whatever Windows recorded, and the
        /// scan stays one that the next refresh can go on from.</summary>
        static void RescanFixture(StringBuilder sb, string dir)
        {
            sb.AppendLine("-- one folder read again --");
            string P(string rel) => Path.Combine(dir, rel);
            Write(P(@"work\old.txt"), 1000, 3);
            Write(P(@"work\gone.txt"), 1500, 3);
            Write(P(@"work\name before.txt"), 1600, 3);
            Write(P(@"work\goes.txt"), 1700, 3);
            Write(P(@"work\deep\b.txt"), 3000, 3);
            Write(P(@"work\deep\inner\a.txt"), 2000, 3);
            Write(P(@"work\folder goes\c.txt"), 2100, 3);
            Write(P(@"work\linked.bin"), 50_000, 5);
            Write(P(@"beside\d.txt"), 4000, 3);
            HardLink(P(@"beside\other name.bin"), P(@"work\linked.bin"));
            for (int i = 0; i < 40; i++) Write(P($@"beside\more {i % 5}\{i}.txt"), 1000 + i, 10);

            ScanOptions Again(FileTree old, string folder) => new ScanOptions { Path = old.Target, Method = ScanMethod.Enumerate, PreviousSet = old, Rescan = folder,
                ChangedPaths = new[] { folder }, Listings = new DirectoryScanner.FolderListings(new[] { folder }) };
            long SizeOf(FileTree tree, string rel) => tree.FindByPath(P(rel)) is int at && at >= 0 ? tree.Size[at] : -1;
            void Same(FileTree tree, string what)
            {
                var report = new StringBuilder();
                bool same = tree != null && RefreshCheck.Compare(report, tree, ScanDir(tree.Target), excuseLaterChanges: false);
                Check(sb, same, what);
                if (!same) sb.Append(report);
            }

            var scan = ScanDir(dir);
            Check(sb, ScanEngine.CanRescan(scan, P("work")) && !ScanEngine.CanRescan(scan, @"\\server\share\work"), "a folder of the scan can be read again on its own, one elsewhere cannot");
            var ids = new HashSet<long>();
            DirectoryScanner.AddListed(P("work"), VolumeInfo.ForPath(dir), ids, new ScanProgress(), CancellationToken.None);
            var expected = scan.Descendants(scan.FindByPath(P("work")), includeSelf: true).Select(i => scan.FileId[i] & (long)NtfsMftScanner.RefMask).ToList();
            Check(sb, scan.FileId == null || ids.IsSupersetOf(expected), $"the files and folders in it are found on the drive ({ids.Count} of {expected.Distinct().Count()})");
            string why = DirectoryScanner.WhyNotRefreshable(scan, VolumeInfo.ForPath(dir));
            if (why == null)
            {
                // two wrong sizes that Windows has nothing to say about
                foreach (string rel in new[] { @"work\deep\inner\a.txt", @"beside\d.txt" }) scan.AdjustFile(scan.FindByPath(P(rel)), 1, 1);
                var refreshed = ScanEngine.Refresh(scan, new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None, out why);
                var reread = ScanEngine.Refresh(scan, Again(scan, P("work")), new ScanProgress(), CancellationToken.None, out why);
                Check(sb, refreshed != null && SizeOf(refreshed, @"work\deep\inner\a.txt") == 1 && reread != null && SizeOf(reread, @"work\deep\inner\a.txt") == 2000 && SizeOf(reread, @"beside\d.txt") == 1,
                    "a folder read again shows what a refresh has no reason to look at, and the rest of the scan stays" + (reread == null ? " (declined: " + why + ")" : ""));
            }
            else sb.AppendLine("SKIP  with the record of changes: " + why);

            scan = ScanDir(dir);
            File.AppendAllText(P(@"work\old.txt"), new string('x', 9000));
            File.Delete(P(@"work\gone.txt"));
            File.Move(P(@"work\name before.txt"), P(@"work\name after.txt"));
            File.Move(P(@"work\goes.txt"), P(@"beside\came.txt"));
            Directory.Move(P(@"work\folder goes"), P(@"beside\folder came"));
            Write(P(@"work\new\1\2\n.txt"), 700, 0);
            Write(P(@"work\deep\inner\more.txt"), 800, 0);
            File.Delete(P(@"work\linked.bin"));
            HardLink(P(@"work\deep\third name.bin"), P(@"beside\other name.bin"));
            Junction(P(@"work\link"), P("beside"));
            try
            {
                if (why == null)
                {
                    var next = ScanEngine.Refresh(scan, Again(scan, P("work")), new ScanProgress(), CancellationToken.None, out why);
                    Same(next, "a folder read again after ten kinds of change: the scan equals a full scan" + (next == null ? " (declined: " + why + ")" : ""));
                    Write(P(@"beside\later.txt"), 900, 0);
                    Write(P(@"work\deep\later.txt"), 950, 0);
                    var later = next == null ? null : ScanEngine.Refresh(next, new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None, out why);
                    Same(later, "...and the next refresh goes on from there" + (later == null ? " (declined: " + why + ")" : " (" + later.RefreshNote + ")"));
                    Directory.Delete(P(@"work\deep"), true);
                    var gone = later == null ? null : ScanEngine.Refresh(later, Again(later, P(@"work\deep")), new ScanProgress(), CancellationToken.None, out why);
                    Same(gone, "a folder that is not there any more leaves the scan" + (gone == null ? " (declined: " + why + ")" : ""));
                    scan = gone ?? ScanDir(dir);
                    Write(P(@"work\deep\back.txt"), 960, 0);
                }
                // without the record of changes the folder is put into the scan in place
                scan = ScanDir(dir);
                Write(P(@"work\new\1\2\late.txt"), 970, 0);
                File.Delete(P(@"work\old.txt"));
                Same(ScanEngine.Scan(Again(scan, P("work")), new ScanProgress(), CancellationToken.None), "without a record of changes the folder is read again in place");

                // two places scanned together: a folder in one of them, then one of them as a whole
                var set = ScanDir(ScanSet.Canonical(new[] { P("work"), P("beside") }));
                Write(P(@"work\new\in set.txt"), 980, 0);
                Write(P(@"work\top.txt"), 985, 0);
                Write(P(@"beside\more 1\unread.txt"), 990, 0);
                string Said(FileTree tree) => " (" + string.Join(", ", new[] { @"work\new\in set.txt", @"work\top.txt", @"beside\more 1\unread.txt" }.Select(rel => SizeOf(tree, rel))) + ")" + tree.CheckStructure();
                var part = ScanEngine.Scan(Again(set, P(@"work\new")), new ScanProgress(), CancellationToken.None);
                Check(sb, SizeOf(part, @"work\new\in set.txt") == 980 && SizeOf(part, @"work\top.txt") == -1 && SizeOf(part, @"beside\more 1\unread.txt") == -1 && part.CheckStructure() == "",
                    "in several places scanned together only the folder is read again" + Said(part));
                part = ScanEngine.Scan(Again(part, P("work")), new ScanProgress(), CancellationToken.None);
                Check(sb, SizeOf(part, @"work\top.txt") == 985 && SizeOf(part, @"beside\more 1\unread.txt") == -1 && SizeOf(part, @"beside\d.txt") == 4000 && part.Target == set.Target && part.CheckStructure() == "",
                    "...and one whole place without the other" + Said(part));
            }
            finally { Directory.Delete(P(@"work\link")); }

            // a drive scanned without administrator rights, once there are some
            FileTree Drive(string root = @"C:\", string method = "Directory enumeration", string system = "NTFS", ulong journal = 1, bool failed = false)
            {
                var tree = ScanDir(P("beside"));
                (tree.RootPath, tree.ScanMethod, tree.FileSystem, tree.JournalId, tree.FastScanFailed) = (root, method, system, journal, failed);
                tree.FactsByDrive = null;
                return tree;
            }
            bool Due(FileTree tree, ScanMethod method = ScanMethod.Auto, bool administrator = true) => ScanEngine.FastScanDue(tree, method, administrator);
            Check(sb, Due(Drive()) && Due(Drive(), ScanMethod.Mft), "as administrator a refresh reads a drive by Fast scan that was scanned without the rights for it");
            Check(sb, !Due(Drive(), administrator: false) && !Due(Drive(), ScanMethod.Enumerate) && !Due(Drive(method: "NTFS MFT")) && !Due(Drive(@"C:\Windows")) &&
                !Due(Drive(system: "ReFS")) && !Due(Drive(journal: 0)) && !Due(Drive(failed: true)) && !Due(null),
                "...not without the rights, with standard scans chosen, for a Fast scan, a folder or another file system, nor where Fast scan failed before");
        }
    }
}
