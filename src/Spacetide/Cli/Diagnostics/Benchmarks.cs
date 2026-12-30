using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>Timings: a scan (--bench), a scan against a plain reference walk (--compare), and saving and
    /// reloading a scan (--bench-cache).</summary>
    static class Benchmarks
    {
        public static void Scan(StringBuilder sb, string path, ScanMethod method, int threads, int run)
        {
            var proc = Process.GetCurrentProcess();
            proc.Refresh();
            var user0 = proc.UserProcessorTime;
            var kern0 = proc.PrivilegedProcessorTime;
            var sw = Stopwatch.StartNew();
            var t = ScanReport.Scan(path, method, threads);
            sw.Stop();
            proc.Refresh();
            var user = proc.UserProcessorTime - user0;
            var kern = proc.PrivilegedProcessorTime - kern0;
            sb.AppendLine();
            sb.AppendLine($"=== Run {run}: {path} ===");
            ScanReport.Describe(sb, t, sw.Elapsed);
            sb.AppendLine($"CPU time:      {user.TotalMilliseconds:N0} ms in SpaceTide's own code, {kern.TotalMilliseconds:N0} ms inside Windows (kernel) " +
                          $"= {100 * kern.TotalMilliseconds / Math.Max(1, user.TotalMilliseconds + kern.TotalMilliseconds):0}% kernel");
            int start = t.FindByPath(t.RequestedPath);
            if (start < 0) start = t.Root;
            sb.AppendLine($"Largest items in {t.GetPath(start)}:");
            foreach (int c in t.Children(start).Take(15))
                sb.AppendLine($"  {Format.Bytes(t.Alloc[c]),10}  {Format.Bytes(t.Size[c]),10}  {t.Files[c],9:N0} files  {t.GetName(c)}");
        }

        internal static bool ExploreOrder(StringBuilder sb, int files, int repeat)
        {
            if (files < 1 || files > 2000000 || repeat < 1) throw new ArgumentOutOfRangeException();
            var builder = new TreeBuilder(files + 1, files * 12 + 64, false);
            const string path = @"T:\";
            int root = builder.AddNode(-1, path, NodeFlags.Directory);
            var random = new Random(23);
            for (int i = 0; i < files; i++)
            {
                int id = builder.AddNode(root, "file" + i, NodeFlags.None);
                long n = random.Next(1 << 27);
                // Include zero, ties, cluster alignment, and both encodings of large values.
                if (i % 4096 == 0) n = (long)i << 30;
                if (i % 4096 == 1) n += 5L << 40;
                builder.Size[id] = n;
                builder.Alloc[id] = (n + 4095) & ~4095L;
            }
            var tree = FileTree.Build(builder, root, path, preferFileBacked: false);
            int start = tree.ChildStart[tree.Root];
            if (tree.ChildCount[tree.Root] != files) return false;
            var seen = new int[tree.Count];
            var times = new double[repeat];
            int run = 0;
            foreach (string mode in new[] { "logical", "on disk", "already ordered" })
            {
                var metric = mode == "logical" ? SizeMetric.Logical : SizeMetric.OnDisk;
                for (int r = 0; r < repeat; r++)
                {
                    if (mode != "already ordered")
                        for (int i = 0; i < files; i++) tree.ChildList[start + i] = i + 1;
                    var sw = Stopwatch.StartNew();
                    tree.SortChildren(metric);
                    times[r] = sw.Elapsed.TotalMilliseconds;
                    long last = long.MaxValue;
                    var sizes = tree.MetricArray;
                    run++;
                    for (int i = 0; i < files; i++)
                    {
                        int id = tree.ChildList[start + i];
                        if (id <= 0 || id >= tree.Count || seen[id] == run || sizes[id] > last) return false;
                        seen[id] = run;
                        last = sizes[id];
                    }
                }
                Array.Sort(times);
                sb.AppendLine($"Explore {mode}, {files:N0} files, median {times[repeat / 2]:F2} ms");
            }
            var rows = new UI.TreeRowCollection((node, depth) => new UI.TreeRow { Node = node, Depth = depth });
            long before = GC.GetTotalMemory(true);
            for (int r = 0; r < repeat; r++)
            {
                if (r > 0) rows.RemoveChildren(0, 0, files);
                var sw = Stopwatch.StartNew();
                rows.InsertChildren(0, tree.ChildList, start, files, 1);
                times[r] = sw.Elapsed.TotalMilliseconds;
                if (rows.Count != files) return false;
                for (int i = 0; i < files; i += Math.Max(1, files / 50))
                    if (rows[i].Node != tree.ChildList[start + i] || rows.IndexOf(rows[i]) != i) return false;
            }
            Array.Sort(times);
            long retained = GC.GetTotalMemory(true) - before;
            sb.AppendLine($"Explore expand, {files:N0} rows, median {times[repeat / 2]:F2} ms, managed heap change {retained:N0} bytes");
            GC.KeepAlive(rows);
            GC.KeepAlive(tree);
            return true;
        }

        // ------------------------------------------------------------------ duplicates

        /// <summary>--bench-dupes: a duplicate search as the Duplicates page runs it, with the time of each stage.</summary>
        public static bool Duplicates(StringBuilder sb, string path, long minBytes, bool withSystem, bool fromDrive = false, int threads = 0, bool check = false, bool repeat = false, bool reverse = false, bool hashSpeeds = false, bool early = false, bool samples = false, int probes = 0, string also = null)
        {
            var paths = (also == null ? new[] { path } : new[] { path }.Concat(also.Split('|')).ToArray()).Select(ScanEngine.NormalizePath).ToArray();
            var t = ScanReport.Scan(paths.Length == 1 ? paths[0] : ScanSet.Canonical(paths), ScanMethod.Auto);
            int scope = t.FindByPath(paths.Length == 1 ? t.RequestedPath : paths[0]);
            if (scope < 0) scope = t.Root;
            var scopes = paths.Length == 1 ? new[] { scope } : paths.Select(p => t.FindByPath(p)).ToArray();
            var vols = scopes.Select(s => VolumeInfo.ForPath(t.GetPath(s))).GroupBy(v => v.Root, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToArray();
            var opt = Spacetide.Core.Duplicates.DupOptions.For(vols, minBytes, !withSystem);
            opt.ReadFromDrive = fromDrive;
            if (threads > 0) opt.Threads = threads;
            if (probes > 0) opt.ProbeThreads = probes;
            opt.Early = early || samples;
            opt.SamplesOnly = samples;
            var p = new Spacetide.Core.Duplicates.DupProgress();
            var sw = Stopwatch.StartNew();
            long firstMs = -1;
            long lastLikely = -1;
            opt.MatchFound = (first, copy, newSet) =>
            {
                if (firstMs < 0) firstMs = sw.ElapsedMilliseconds;
                if (copy.Likely) lastLikely = sw.ElapsedMilliseconds;
            };
            var sets = Spacetide.Core.Duplicates.DuplicateFinder.Find(t, scopes, opt, p, System.Threading.CancellationToken.None);
            sw.Stop();
            sb.AppendLine($"=== Duplicates in {t.GetPath(scope)}: files of {Format.Bytes(minBytes)} and more{(withSystem ? "" : ", system folders skipped")} ===");
            sb.AppendLine($"Scan: {t.Elapsed.TotalSeconds:0.0} s, {scopes.Sum(s => t.Files[s]):N0} files; search: {sw.Elapsed.TotalSeconds:0.00} s with {opt.Threads} threads ({opt.ProbeThreads} for the first pass)");
            sb.AppendLine($"Search time {sw.Elapsed.TotalMilliseconds:F2} ms, {p.BytesHashed:N0} bytes hashed");
            sb.AppendLine(p.Summary);
            if (firstMs >= 0) sb.AppendLine($"the first match was ready after {firstMs:N0} ms");
            if (lastLikely >= 0) sb.AppendLine($"every set the samples found was listed after {lastLikely:N0} ms");
            if (repeat)
            {
                string[] Keys(List<Spacetide.Core.Duplicates.DuplicateGroup> groups) => groups.Select(g =>
                    g.Hash + "|" + string.Join("|", g.Files.Select(f => f.Path))).OrderBy(k => k, StringComparer.Ordinal).ToArray();
                var expected = Keys(sets);
                foreach (bool reuse in new[] { reverse, !reverse })
                {
                    opt.SkipReuse = !reuse;
                    var next = new Spacetide.Core.Duplicates.DupProgress();
                    firstMs = -1;
                    sw.Restart();
                    var again = Spacetide.Core.Duplicates.DuplicateFinder.Find(t, scopes, opt, next, System.Threading.CancellationToken.None);
                    sw.Stop();
                    sb.AppendLine($"Repeat (cache {reuse}) {sw.Elapsed.TotalMilliseconds:F2} ms, first {firstMs} ms, {next.BytesHashed:N0} bytes hashed, {next.Reused} reused");
                    if (!expected.SequenceEqual(Keys(again))) throw new System.IO.IOException("Duplicate sets changed on repeat.");
                    if (reuse) sets = again;
                }
            }
            sb.AppendLine($"{sets.Count:N0} sets, {Format.Bytes(sets.Sum(g => g.Wasted))} could be freed");
            if (check)
            {
                var verifier = new Spacetide.Core.Duplicates.DuplicateFinder.CopyVerifier();
                int checkedFiles = 0;
                sw.Restart();
                foreach (var group in sets)
                    for (int i = 1; i < group.Files.Count; i++)
                    {
                        if (!verifier.Verify(group.Files[0].Path, group.Files[i].Path, group.Size, out string reason))
                        {
                            sb.AppendLine("Verification failed: " + reason);
                            return false;
                        }
                        checkedFiles++;
                    }
                sb.AppendLine($"Verified {checkedFiles:N0} copies in {sw.Elapsed.TotalMilliseconds:F2} ms");
            }
            sb.AppendLine($"Large blocks: {ContentHash.Resolve(ContentHash.Preference)}");
            if (hashSpeeds) HashSpeeds(sb);
            else
            {
                // Keep the original XXH64 streaming baseline for comparisons with older reports.
                var data = new byte[64 << 20];
                new Random(1).NextBytes(data);
                var x = new XxHash64();
                x.Update(data, 0, 1 << 20);
                var hs = Stopwatch.StartNew();
                for (int r = 0; r < 8; r++) x.Update(data, 0, data.Length);
                x.Digest();
                sb.AppendLine($"xxHash64 alone, in memory: {0.5 / hs.Elapsed.TotalSeconds:0.0} GB/s on one thread ({opt.Threads} threads hash at once in the full pass)");
            }
            return true;
        }

        static unsafe void HashSpeeds(StringBuilder sb)
        {
            sb.AppendLine("Single-thread hash in memory (GiB/s):");
            var data = new byte[(64 << 20) + 64];
            new Random(1).NextBytes(data);
            var choices = new[] { HashChoice.XXH64, HashChoice.XXH3, HashChoice.ChainHash }
                .Where(c => ContentHash.Resolve(c) == c).ToArray();
            fixed (byte* p = data)
            foreach (int size in new[] { 1 << 10, 4 << 10, 8 << 10, 32 << 10, 256 << 10, 512 << 10, 1 << 20, 4 << 20, 64 << 20 })
            {
                var times = choices.ToDictionary(c => c, c => new double[5]);
                ulong sum = 0;
                for (int round = 0; round <= 5; round++)
                    for (int i = 0; i < choices.Length; i++)
                    {
                        var choice = choices[(i + round) % choices.Length];
                        var sw = Stopwatch.StartNew();
                        for (int r = 0; r < (256 << 20) / size; r++)
                            sum += ContentHash.Hash(p + (r & 63), size, choice);
                        sw.Stop();
                        if (round > 0) times[choice][round - 1] = 0.25 / sw.Elapsed.TotalSeconds;
                    }
                sb.AppendLine($"{size / 1024} KiB: " + string.Join(", ", choices.Select(c => $"{c} {times[c].OrderBy(x => x).ElementAt(2):F2}")));
                GC.KeepAlive(sum);
            }
        }

        // ------------------------------------------------------------------ against a reference walk

        public static bool Compare(StringBuilder sb, string path)
        {
            path = ScanEngine.NormalizePath(path);
            sb.AppendLine();
            sb.AppendLine("=== Compare: " + path + " ===");
            var t = ScanReport.Scan(path, ScanMethod.Enumerate);
            int node = t.FindByPath(path);
            var sw = Stopwatch.StartNew();
            var reference = new Totals();
            ReferenceWalk(path, reference);
            sw.Stop();
            sb.AppendLine($"SpaceTide enumeration: {t.Elapsed.TotalMilliseconds:N0} ms, {t.Files[node]:N0} files, {t.Dirs[node]:N0} folders, {t.Size[node]:N0} bytes, {t.DeniedCount} unreadable, {t.HardLinkCount} hard links");
            sb.AppendLine($"FindFirstFileEx walk:      {sw.ElapsedMilliseconds:N0} ms, {reference.Files:N0} files, {reference.Dirs:N0} folders, {reference.Bytes:N0} bytes, {reference.Denied} unreadable");
            sb.AppendLine($"Speed-up: {sw.Elapsed.TotalMilliseconds / Math.Max(1, t.Elapsed.TotalMilliseconds):0.0}x");
            sb.AppendLine($"Hard-link names counted once: {t.HardLinkDuplicateBytes:N0} bytes -> SpaceTide + those = {t.Size[node] + t.HardLinkDuplicateBytes:N0} bytes");
            bool same = t.Files[node] == reference.Files && t.Dirs[node] == reference.Dirs && t.Size[node] + t.HardLinkDuplicateBytes == reference.Bytes;
            sb.AppendLine(same ? "RESULT: PASS - identical file/folder counts and bytes (after hard-link accounting)"
                               : "RESULT: DIFFERENT - inspect (files changing during the scan also cause small differences)");
            return same;
        }

        sealed class Totals
        {
            public long Files, Dirs, Bytes, Denied;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int infoLevel, out WIN32_FIND_DATA data, int searchOp, IntPtr filter, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);

        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);

        /// <summary>A single-threaded walk with the documented FindFirstFileEx API, by the scanner's rules: junctions
        /// and symbolic links are not followed, cloud folders are.</summary>
        static void ReferenceWalk(string dir, Totals acc)
        {
            const int FindExInfoBasic = 1, FindFirstExLargeFetch = 2;
            const uint Directory = 0x10, ReparsePoint = 0x400, NameSurrogate = 0x20000000;
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                IntPtr h = FindFirstFileExW(Core.Organize.Organizer.Long(d).TrimEnd('\\') + @"\*", FindExInfoBasic, out var fd, 0, IntPtr.Zero, FindFirstExLargeFetch);
                if (h == new IntPtr(-1)) { acc.Denied++; continue; }
                try
                {
                    do
                    {
                        if (fd.cFileName == "." || fd.cFileName == "..") continue;
                        if ((fd.dwFileAttributes & Directory) != 0)
                        {
                            acc.Dirs++;
                            bool link = (fd.dwFileAttributes & ReparsePoint) != 0 && (fd.dwReserved0 & NameSurrogate) != 0;
                            if (!link) stack.Push(d.TrimEnd('\\') + "\\" + fd.cFileName);
                        }
                        else
                        {
                            acc.Files++;
                            acc.Bytes += ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                        }
                    } while (FindNextFileW(h, out fd));
                }
                finally { FindClose(h); }
            }
        }

        // ------------------------------------------------------------------ saved scans

        /// <summary>Scans, saves the scan, loads it again and compares every entry of the two.</summary>
        public static bool SavedScan(StringBuilder sb, string path, bool deleteAfter)
        {
            var t = ScanReport.Scan(path, ScanMethod.Auto);
            var sw = Stopwatch.StartNew();
            ScanCache.Save(t);
            sw.Stop();
            var info = ScanCache.List().First(i => string.Equals(i.RootPath, t.RootPath, StringComparison.OrdinalIgnoreCase));
            sb.AppendLine($"Scanned {t.Files[t.Root]:N0} files / {t.Dirs[t.Root]:N0} folders in {t.Elapsed.TotalMilliseconds:N0} ms");
            sb.AppendLine($"Saved cache: {Format.Bytes(info.Bytes)} in {sw.ElapsedMilliseconds:N0} ms");
            GC.Collect();
            sw.Restart();
            var l = ScanCache.Load(info.File, 30);
            sw.Stop();
            sb.AppendLine($"Loaded cache in {sw.ElapsedMilliseconds:N0} ms");
            bool same = l.Count == t.Count && l.Files[l.Root] == t.Files[t.Root] && l.Dirs[l.Root] == t.Dirs[t.Root] &&
                        l.Alloc[l.Root] == t.Alloc[t.Root] && l.Size[l.Root] == t.Size[t.Root] && l.Recent[l.Root] == t.Recent[t.Root];
            var rnd = new Random(1);
            int checkedPaths = 0, mismatches = 0;
            for (int i = 0; i < 2000; i++)
            {
                int n = rnd.Next(t.Count);
                if (!t.Has(n, NodeFlags.Exists) || !t.IsAlive(n)) continue;
                checkedPaths++;
                if (t.GetPath(n) != l.GetPath(n) || l.FindByPath(t.GetPath(n)) != n) mismatches++;
            }
            // every entry, not only the totals: a loaded scan works out "recent" one entry after the other, a fresh
            // scan in parallel while it adds up the folders - the two must agree
            int different = 0, names = 0;
            for (int i = 0; i < t.Count && i < l.Count; i++)
            {
                if (!SameName(t, l, i)) names++;
                if (!t.Has(i, NodeFlags.Exists)) continue;
                if (t.Size[i] != l.Size[i] || t.Alloc[i] != l.Alloc[i] || t.Files[i] != l.Files[i] || t.Dirs[i] != l.Dirs[i] ||
                    t.Recent[i] != l.Recent[i] || t.Modified[i] != l.Modified[i]) different++;
            }
            sb.AppendLine($"Every entry compared: {different:N0} of {t.Count:N0} differ, {names:N0} names differ");
            sb.AppendLine($"Names: {(t.Names.Length + t.WideNames.Length * 2L) / 1048576.0:N1} MB in the scan, " +
                          $"{(l.Names.Length + l.WideNames.Length * 2L) / 1048576.0:N1} MB reopened (each name once; one byte a letter, " +
                          $"{t.WideNames.Length:N0} letters of names beyond Latin-1 two)");
            if (different > 0 || names > 0) same = false;
            sb.AppendLine($"Totals identical: {same}; {checkedPaths:N0} random paths checked, {mismatches} mismatches");
            if (deleteAfter) System.IO.File.Delete(info.File);
            return same && mismatches == 0;
        }

        /// <summary>One saved scan written and opened in the format before this one and in this one, in turn.</summary>
        public static bool SavedForms(StringBuilder sb, string file, string folder, int repeat)
        {
            string plain = System.IO.Path.Combine(folder, "plain.scan"), formed = System.IO.Path.Combine(folder, "formed.scan"), again = System.IO.Path.Combine(folder, "again.scan");
            var tree = ScanCache.Load(file, 30);
            var times = new Dictionary<string, List<double>>();
            double Timed(string what, Action run)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                var clock = Stopwatch.StartNew();
                run();
                double took = clock.Elapsed.TotalMilliseconds;
                if (!times.TryGetValue(what, out var list)) times[what] = list = new List<double>();
                list.Add(took);
                return took;
            }
            void Write(string to, bool old, bool remember)
            {
                ScanCache.SavePlainForTests = old;
                try { ScanCache.SaveFile(tree, to, remember); }
                finally { ScanCache.SavePlainForTests = false; }
            }
            bool same = true;
            try
            {
                Write(formed, false, false);   // (nothing is timed before it was done once)
                Write(plain, true, false);
                ScanCache.Load(formed, 30);
                ScanCache.Load(plain, 30);
                times.Clear();
                for (int i = 0; i < repeat; i++)
                    foreach (bool old in new[] { i % 2 == 0, i % 2 != 0 })
                    {
                        string name = old ? "before" : "now", to = old ? plain : formed;
                        Timed("write " + name, () => Write(to, old, false));
                        FileTree opened = null;
                        Timed("open " + name, () => opened = ScanCache.Load(to, 30));
                        // (the scan that was opened, with one more date: most of its blocks are in the file already)
                        var kept = tree;
                        tree = opened;
                        opened.Modified[opened.Count / 2]++;
                        Timed("write after a change " + name, () => Write(again, old, true));
                        tree = kept;
                    }
                // what was written now, opened and written as before, is what was written as before
                byte[] expected = System.IO.File.ReadAllBytes(plain);
                var first = tree;
                tree = ScanCache.Load(formed, 30);
                Write(again, true, false);
                tree = first;
                same = System.IO.File.ReadAllBytes(again).SequenceEqual(expected);
                sb.AppendLine($"{System.IO.Path.GetFileName(file)}: {tree.Count:N0} entries, {new System.IO.FileInfo(plain).Length:N0} bytes before, {new System.IO.FileInfo(formed).Length:N0} now ({100.0 * new System.IO.FileInfo(formed).Length / new System.IO.FileInfo(plain).Length:N1} %)");
                foreach (string what in new[] { "write", "open", "write after a change" })
                {
                    string Middle(string of)
                    {
                        var list = times[of].OrderBy(x => x).ToList();
                        return $"{list[list.Count / 2]:N0} ms ({list[0]:N0}-{list[list.Count - 1]:N0})";
                    }
                    sb.AppendLine($"  {what}: before {Middle(what + " before")}, now {Middle(what + " now")}");
                }
                sb.AppendLine(same ? "  every byte is the same after it was opened" : "  IT IS NOT THE SAME");
            }
            finally
            {
                foreach (string made in new[] { plain, formed, again }) System.IO.File.Delete(made);
            }
            return same;
        }

        static bool SameName(FileTree a, FileTree b, int i)
        {
            int len = a.NameLen[i];
            if (b.NameLen[i] != len) return false;
            int x = a.NameStart[i], y = b.NameStart[i];
            for (int k = 0; k < len; k++)
                if (a.LetterAt(x, k) != b.LetterAt(y, k)) return false;
            return true;
        }
    }
}
