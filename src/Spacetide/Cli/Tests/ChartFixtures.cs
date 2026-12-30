using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Spacetide.Core;
using Spacetide.UI;
using Spacetide.UI.Controls;

namespace Spacetide.Cli
{
    /// <summary>
    /// The arithmetic under the charts added to Explore, checked without a window: circles that are packed never
    /// overlap and the circle around them holds them all; the curve the squares follow visits every square once
    /// without jumping; squares shared out add up; a time falls in the right month.  And the list of charts is the
    /// one the settings keep the choice from.  (What the charts look like is for --render-all and the eye.)
    /// </summary>
    static class ChartFixtures
    {
        /// <summary>What the charts of a search draw of each folder, against counting it one by one: its size, its files, its newest
        /// time, its entries and their order.</summary>
        static void FoundFiles(Action<bool, string> check)
        {
            var random = new Random(20261227);
            var b = new TreeBuilder(12000, 120000, trackFileIds: false);
            var dirs = new List<int> { b.AddNode(-1, @"X:\", NodeFlags.Directory) };
            for (int i = 1; i < 12000; i++)
            {
                int around = dirs[random.Next(dirs.Count)];
                if (random.Next(5) == 0) dirs.Add(b.AddNode(around, "d" + i, NodeFlags.Directory));
                else if (b.AddNode(around, "f" + i, NodeFlags.None) is int file)
                {
                    b.Size[file] = b.Alloc[file] = random.Next(12) == 0 ? 0 : 4096L * random.Next(1, 5000);
                    b.Modified[file] = 130000000000000000 + random.Next();
                }
            }
            var t = FileTree.Build(b, dirs[0], @"X:\");
            var found = new System.Collections.BitArray(t.Count);
            void Find(int node)
            {
                found[node] = true;
                if (t.IsDir(node)) foreach (int child in t.Children(node)) Find(child);
            }
            for (int id = 1; id < t.Count; id++) if (random.Next(t.IsDir(id) ? 90 : 25) == 0) Find(id);   // (a folder found counts with all in it)
            (long Bytes, int Files, long Newest) Count(int node)
            {
                if (!t.IsDir(node)) return found[node] ? (t.MetricOf(node), 1, t.Modified[node]) : (0, 0, 0);
                var sum = (Bytes: 0L, Files: 0, Newest: 0L);
                foreach (int child in t.Children(node)) if (Count(child) is var part) sum = (sum.Bytes + part.Bytes, sum.Files + part.Files, Math.Max(sum.Newest, part.Newest));
                return sum;
            }
            var files = new ChartFiles(t, found);
            int wrong = 0, folders = 0, misplaced = 0, partly = 0;
            for (int id = 0; id < t.Count; id++)
            {
                if (!t.IsDir(id)) continue;
                folders++;
                var want = Count(id);
                if (files.Bytes(t, id) != want.Bytes || files.Files(t, id) != want.Files || want.Files > 0 && files.Changed(t, id) != want.Newest) wrong++;
                var entries = files.In(t, id);
                var all = t.Children(id).ToList();
                var drawn = Enumerable.Range(0, entries.Count).Select(k => entries[k]).ToList();
                bool right = Enumerable.Range(0, entries.Count).All(k => all[entries.Place(k)] == entries[k]) && files.Rest(t, entries, 0) == want.Bytes &&
                    drawn.Zip(drawn.Skip(1), (one, next) => files.Bytes(t, one) >= files.Bytes(t, next)).All(ordered => ordered);
                // (with nothing but empty folders found in it, it has nothing to draw)
                right &= new HashSet<int>(drawn).SetEquals(all.Where(node => want.Files > 0 && (found[node] || Count(node).Files > 0))) && drawn.Distinct().Count() == drawn.Count;
                if (!right) misplaced++;
                if (drawn.Count > 0 && drawn.Count < all.Count) partly++;
            }
            check(wrong == 0 && misplaced == 0 && partly > 200,
                $"what the charts draw of {folders:N0} folders during a search is what counting it one by one gives, the largest first ({partly:N0} with a part of them found; {wrong} wrong, {misplaced} with other entries or another order)");
            files.LetGo();
            check(files.Bytes(t, 0) == Count(0).Bytes && files.Fits(t) && !files.Fits(null) && ChartFiles.All.Fits(t) && ChartFiles.All.Bytes(t, 0) == t.MetricOf(0) && ChartFiles.All.In(t, 0).Count == t.ChildCount[0],
                "after a rest it is worked out again, and without a search a chart draws all of the scan");
            var none = new ChartFiles(t, new System.Collections.BitArray(0));
            check(none.Bytes(t, 0) == 0 && none.Files(t, 0) == 0 && none.In(t, 0).Count == 0 && none.ChainEnd(t, 0) == 0, "with nothing found there is nothing to draw");

            // The folder itself can occupy space. Only its children belong in a chart's group of smaller entries.
            var flat = new TreeBuilder(5008, 50000, trackFileIds: false);
            int root = flat.AddNode(-1, @"X:\", NodeFlags.Directory);
            flat.Alloc[root] = 4096;
            int outer = flat.AddNode(root, "Outer", NodeFlags.Directory);
            int empty = flat.AddNode(outer, "Empty", NodeFlags.Directory);
            flat.Alloc[empty] = 8192;
            for (int i = 1; i <= 5000; i++)
            {
                int file = flat.AddNode(root, i.ToString(), NodeFlags.None);
                flat.Alloc[file] = 4096L * i;
                flat.Size[file] = 5001 - i;
            }
            var wide = FileTree.Build(flat, root, @"X:\", preferFileBacked: false);
            bool Remainders()
            {
                var entries = ChartFiles.All.In(wide, root);
                return new[] { 0, 1, 23, entries.Count / 2, entries.Count }.All(start =>
                    ChartFiles.All.Rest(wide, entries, start) == wide.Children(root).Skip(start).Sum(wide.MetricOf));
            }
            var selected = new System.Collections.BitArray(wide.Count);
            selected[empty] = true;
            var chosen = new ChartFiles(wide, selected);
            var placed = chosen.In(wide, root);
            check(placed.Count == 1 && placed[0] == outer && chosen.Rest(wide, placed, 0) == 8192,
                "an empty folder with space of its own is drawn through its parents when found");
            chosen.LetGo();
            bool rightSize = Remainders();
            wide.Remove(wide.Count - 1);
            bool removed = Remainders();
            wide.SortChildren(SizeMetric.Logical);
            check(rightSize && removed && Remainders(), "smaller entries add up after deleting a file and switching the size metric");

            var tied = new TreeBuilder(100, 1000, trackFileIds: false);
            int top = tied.AddNode(-1, @"X:\", NodeFlags.Directory);
            var marked = new System.Collections.BitArray(100);
            for (int i = 0; i < 33; i++)
            {
                int dir = tied.AddNode(top, i.ToString(), NodeFlags.Directory);
                int leaf = tied.AddNode(dir, "one", NodeFlags.None);
                tied.Alloc[leaf] = 4096;
                marked[leaf] = true;
                if (i % 3 == 0) marked[dir] = true;
                else tied.Alloc[tied.AddNode(dir, "two", NodeFlags.None)] = 4096;
            }
            var same = FileTree.Build(tied, top, @"X:\", preferFileBacked: false);
            var equal = new ChartFiles(same, marked);
            var together = equal.In(same, top);
            check(together.Count == 33 && Enumerable.Range(0, 33).All(i => together.Place(i) == i),
                "equal search results keep their scan order across whole and partially selected folders");
            equal.LetGo();
            bool stopped = false;
            try { _ = new FileTree.LitFolders(same, marked, new System.Threading.CancellationToken(true)); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped, "a cancelled chart search also stops when the list has few folders");

            var nested = new TreeBuilder(8, 80, trackFileIds: false);
            int start = nested.AddNode(-1, @"X:\", NodeFlags.Directory);
            int first = nested.AddNode(start, "first", NodeFlags.Directory);
            int second = nested.AddNode(first, "second", NodeFlags.Directory);
            int leafA = nested.AddNode(second, "a.jpg", NodeFlags.None);
            int leafB = nested.AddNode(first, "b.jpg", NodeFlags.None);
            int leafC = nested.AddNode(start, "c.mp4", NodeFlags.None);
            nested.Alloc[first] = 512;
            nested.Alloc[second] = 256;
            nested.Alloc[leafA] = 400;
            nested.Alloc[leafB] = 300;
            nested.Alloc[leafC] = 200;
            var mixed = FileTree.Build(nested, start, @"X:\", preferFileBacked: false);
            var hits = new List<int> { leafC, second, leafA, first };
            bool Shares()
            {
                var totals = UI.Views.SearchView.Weigh(mixed, hits, default);
                return totals.Files == 2 && totals.Folders == 2 && totals.Largest == first && totals.Bytes == 1668 &&
                    totals.Kinds[(int)FileCategory.Images] == 700 && totals.Kinds[(int)FileCategory.Video] == 200 &&
                    totals.Top[0] == 400 && totals.Top[1] == 200 && totals.Top[2] == 0 &&
                    !totals.Lit[start] && Enumerable.Range(1, 5).All(i => totals.Lit[i]);
            }
            bool forward = Shares();
            hits.Reverse();
            check(forward && Shares(), "matching folders, a nested match and a separate file count once in either order");
        }

        /// <summary>A few files chosen among many folders: only the folders with some of them are kept, and all four answers of
        /// every folder are those of counting one by one, also after others were added up in the same room.</summary>
        static void FewLit(Action<bool, string> check)
        {
            var random = new Random(20261228);
            const int folders = 9000;
            var b = new TreeBuilder(folders * 8, folders * 80, trackFileIds: false);
            var dirs = new List<int> { b.AddNode(-1, @"X:\", NodeFlags.Directory) };
            long day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
            for (int i = 1; i < folders * 6; i++)
            {
                int around = dirs[random.Next(dirs.Count)];
                if (dirs.Count < folders && random.Next(4) == 0) dirs.Add(b.AddNode(around, "d" + i, NodeFlags.Directory));
                else if (b.AddNode(around, "f" + i, NodeFlags.None) is int file)
                {
                    b.Size[file] = b.Alloc[file] = 4096L * random.Next(0, 5000);
                    b.Modified[file] = random.Next(50) == 0 ? DateTime.UtcNow.AddYears(5).ToFileTimeUtc() : day + random.Next(1, 300) * TimeSpan.TicksPerDay;
                }
            }
            var t = FileTree.Build(b, dirs[0], @"X:\");
            long now = DateTime.UtcNow.ToFileTimeUtc();
            System.Collections.BitArray Some(int oneOf)
            {
                var lit = new System.Collections.BitArray(t.Count);
                for (int id = 1; id < t.Count; id++) lit[id] = random.Next(t.IsDir(id) ? oneOf * 7 : oneOf) == 0;
                return lit;
            }
            int Wrong(FileTree.LitFolders sums, System.Collections.BitArray lit, out int filled)
            {
                int wrong = 0, some = 0;
                (long Bytes, int Files, long Newest, long Largest) Within(int folder)
                {
                    long bytes = 0, newest = 0, largest = -1;
                    int files = 0;
                    for (int k = 0; k < t.ChildCount[folder]; k++)
                    {
                        int node = t.ChildList[t.ChildStart[folder] + k];
                        var part = t.IsDir(node) ? Within(node) : (0, 0, 0, -1);
                        if (lit[node])
                            part = t.IsDir(node) ? (t.MetricOf(node), t.Files[node], t.Modified[node], t.LargestLeaf(node) is int leaf && leaf >= 0 ? t.MetricOf(leaf) : -1)
                                : (t.MetricOf(node), 1, t.Modified[node] <= now ? t.Modified[node] : 0, t.MetricOf(node));
                        if (part.Bytes <= 0 && part.Files == 0) continue;
                        (bytes, files, newest, largest) = (bytes + part.Bytes, files + part.Files, Math.Max(newest, part.Newest), Math.Max(largest, part.Largest));
                    }
                    if (files > 0) some++;
                    if (!lit[folder])
                    {
                        int first = sums.Largest(folder);
                        if (sums.Bytes(folder) != bytes || sums.Files(folder) != files || sums.Newest(folder) != newest || (first < 0 ? -1 : t.MetricOf(first)) != largest) wrong++;
                    }
                    return (bytes, files, newest, largest);
                }
                Within(0);
                filled = some;
                return wrong;
            }
            var few = Some(900);
            var kept = new FileTree.LitFolders(t, few);
            int before = Wrong(kept, few, out int filledFew), wrongMany = 0, wrongNext = 0, filledMany = 0;
            foreach (int oneOf in new[] { 2, 3000, 40, 900 })
            {
                var next = Some(oneOf);
                wrongNext += Wrong(new FileTree.LitFolders(t, next), next, out int filled);
                if (oneOf == 2) (wrongMany, filledMany) = (wrongNext, filled);
            }
            int after = Wrong(kept, few, out _);
            var none = new FileTree.LitFolders(t, new System.Collections.BitArray(t.Count));
            bool nothing = dirs.All(d => none.Bytes(d) == 0 && none.Files(d) == 0 && none.Newest(d) == 0 && none.Largest(d) < 0);
            for (int i = 0; i < 400; i++) if (random.Next(1, t.Count) is int gone && t.IsAlive(gone)) t.Remove(gone);
            var rest = Some(900);
            int left = Wrong(new FileTree.LitFolders(t, rest), rest, out _);
            check(before == 0 && after == 0 && wrongNext == 0 && left == 0 && nothing && filledFew < folders / 2 && filledMany > folders / 2,
                $"a few files chosen in {folders:N0} folders: bytes, files, newest and largest of each folder are those of counting one by one ({filledFew:N0} folders with some, {before} wrong; {after} after others were added up; " +
                $"{wrongMany} wrong with {filledMany:N0} filled, {wrongNext} in all others, {left} after deletions)");
        }

        /// <summary>Where chosen files stand in a long list, looked for by all cores, against looking one by one.</summary>
        static void PlacesInList(Action<bool, string> check)
        {
            var random = new Random(28);
            const int count = 200000;
            var b = new TreeBuilder(count + 1, count * 8, trackFileIds: false);
            int root = b.AddNode(-1, @"X:\", NodeFlags.Directory);
            for (int i = 0; i < count; i++) b.AddNode(root, "f" + i, NodeFlags.None);
            var t = FileTree.Build(b, root, @"X:\");
            var listed = Enumerable.Range(1, count).Where(n => n % 7 != 0).OrderBy(_ => random.Next()).ToArray();
            int wrong = 0, tried = 0;
            foreach (int length in new[] { 1, 65535, 65536, 65537, listed.Length })
                foreach (int many in new[] { 1, 40, 30000, count })
                {
                    var list = listed.Take(length).ToArray();
                    var nodes = many == count ? Enumerable.Range(1, count).ToArray() : Enumerable.Range(0, many).Select(_ => random.Next(1, count + 1)).ToArray();
                    var wanted = new HashSet<int>(nodes);
                    var want = Enumerable.Range(0, length).Where(i => wanted.Contains(list[i])).ToList();
                    var got = Spacetide.UI.Views.LargestFilesView.PlacesOf(t, list, nodes);
                    // (one range is never cut in two, not even where the part of one core ends)
                    bool apart = Enumerable.Range(1, Math.Max(0, got.Count - 1)).All(i => got[i].From > got[i - 1].To + 1);
                    if (!apart || !got.SelectMany(r => Enumerable.Range(r.From, r.To - r.From + 1)).SequenceEqual(want)) wrong++;
                    tried++;
                }
            check(wrong == 0, $"chosen files are found again in a list of up to {listed.Length:N0} at the places that looking one by one gives ({wrong} of {tried} wrong)");
        }

        /// <summary>What each folder holds of the files chosen in a list, which colors the boxes of the maps, against counting it
        /// one by one; and that a map is drawn again when its scan or its settings change.</summary>
        static void LitMaps(Action<bool, string> check)
        {
            FoundFiles(check);
            FewLit(check);
            PlacesInList(check);
            var random = new Random(20261222);
            foreach (int folders in new[] { 40, 9000 })   // (from 4,096 folders on all cores add them up)
            {
                var b = new TreeBuilder(folders * 8, folders * 80, trackFileIds: false);
                var dirs = new List<int> { b.AddNode(-1, @"X:\", NodeFlags.Directory) };
                for (int i = 1; i < folders * 6; i++)
                {
                    int around = dirs[random.Next(dirs.Count)];
                    if (dirs.Count < folders && random.Next(4) == 0) dirs.Add(b.AddNode(around, "d" + i, NodeFlags.Directory));
                    else if (b.AddNode(around, "f" + i, NodeFlags.None) is int file) b.Size[file] = b.Alloc[file] = 4096L * random.Next(0, 5000);
                }
                var t = FileTree.Build(b, dirs[0], @"X:\");
                var lit = new System.Collections.BitArray(t.Count);
                for (int id = 1; id < t.Count; id++) lit[id] = random.Next(t.IsDir(id) ? 60 : 9) == 0;
                (long Bytes, long Largest) Within(int folder)
                {
                    long bytes = 0, largest = -1;
                    for (int k = 0; k < t.ChildCount[folder]; k++)
                    {
                        int node = t.ChildList[t.ChildStart[folder] + k];
                        var part = lit[node] ? (t.MetricOf(node), t.MetricOf(t.LargestLeaf(node))) : t.IsDir(node) ? Within(node) : (0, -1);
                        bytes += part.Item1;
                        if (part.Item1 > 0) largest = Math.Max(largest, part.Item2);
                    }
                    return (bytes, largest);
                }
                int Wrong()
                {
                    var sums = new FileTree.LitFolders(t, lit);
                    int wrong = 0;
                    for (int id = 1; id < t.Count; id++)
                    {
                        if (!t.IsDir(id) || !t.IsAlive(id) || lit[id]) continue;
                        var want = Within(id);
                        int from = sums.Largest(id);
                        if (sums.Bytes(id) != want.Bytes || want.Bytes > 0 && (from < 0 || t.MetricOf(from) != want.Largest)) wrong++;
                    }
                    return wrong;
                }
                // the chosen files with the map for themselves
                bool Chosen(int node)
                {
                    for (; node >= 0; node = t.Parent[node]) if (lit[node]) return true;
                    return false;
                }
                var map = new TreemapChart { ExploreMode = true, ExtensionsOverride = false, Mode = ColorMode.Type, FreeSpaceOverride = false, OtherSpaceOverride = false };
                map.SetData(t, 0);
                map.Light(lit);
                var shared = map.TilesForTest(900, 600);
                map.LitOnly = true;
                var alone = map.TilesForTest(900, 600);
                var held = new FileTree.LitFolders(t, lit);
                var files = alone.Where(r => r.Leaf && r.Node >= 0 && !t.IsDir(r.Node)).ToList();
                long Weight(int node) => Chosen(node) ? t.MetricOf(node) : t.IsDir(node) ? held.Bytes(node) : 0;
                int strangers = files.Count(r => !Chosen(r.Node)), wrongSize = alone.Count(r => r.Node > 0 && r.Bytes != Weight(r.Node));
                long top = alone.Where(r => r.Parent == 0).Sum(r => r.Bytes);
                double covered = alone.Where(r => r.Parent == 0).Sum(r => r.Area) / (900 * 600);
                int others = shared.Count(r => r.Leaf && r.Node >= 0 && !t.IsDir(r.Node) && !Chosen(r.Node));
                int wanted = Enumerable.Range(1, t.Count - 1).Count(id => !t.IsDir(id) && t.MetricOf(id) > 0 && Chosen(id));
                // (every one of a few has a tile; of thousands the smallest share one)
                check((folders == 40 ? files.Count == wanted : files.Count > wanted / 2) && strangers == 0 && wrongSize == 0 && top == held.Bytes(0) && covered > 0.95 && others > 20,
                    $"the chosen files alone on a map: {files.Count:N0} of {wanted:N0} files, none of the others, each folder as large as what it holds of them, all of the room taken ({covered:P0}; {strangers} others, {wrongSize} wrong sizes, {held.Bytes(0) - top:N0} bytes missing)");
                map.Light(new System.Collections.BitArray(t.Count));
                check(map.TilesForTest(900, 600).Count == shared.Count, "with none of them in the folder on show the map holds all files");

                int before = Wrong();
                var kept = new FileTree.LitFolders(t, lit);
                bool holds = kept.Holds(t, lit);
                for (int i = 0; i < 20; i++) if (random.Next(1, t.Count) is int gone && t.IsAlive(gone)) t.Remove(gone);
                int after = Wrong();
                check(before == 0 && after == 0 && holds && !kept.Holds(t, lit),
                    $"what {dirs.Count:N0} folders hold of the chosen files is what counting them one by one gives, before and after deletions ({before} and {after} wrong)");
            }
            check(TreemapChart.Paleness(100, 100) == 0 && TreemapChart.Paleness(99, 100) == 0 && TreemapChart.Paleness(50, 100) == 4 && TreemapChart.Paleness(3, 100) == 7 &&
                  TreemapChart.Paleness(1, 100) == 8 && TreemapChart.Paleness(0, 100) == 8 && TreemapChart.Paleness(0, 0) == 8,
                "a box of the map has as much of its color as its files are chosen ones");
            var look = new Settings();
            var looks = new HashSet<string> { look.Treemap.LookNow };
            bool Another() => looks.Add(look.Treemap.LookNow);
            look.Treemap.SelectTheme(ChartTheme.Ember);
            bool seen = Another();
            look.Treemap.SetColour(3, 0xFF102030);
            seen &= Another();
            look.Treemap.Gradient = TileGradient.Flat;
            seen &= Another();
            look.TreemapLight.Brightness += 10;
            seen &= Another();
            look.TreemapHeadings = !look.TreemapHeadings;
            seen &= Another();
            look.TreemapFreeSpace = !look.TreemapFreeSpace;
            check(seen && Another(), "another palette, color, lighting, heading or free space has the maps beside the lists drawn again");
        }

        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- the charts of the Explore page --");

            long now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
            int[] limits = { 1, 7, 31, 92, 366, 1096 };
            bool ages = FileTypes.AgeBucket(0, now) == 6 && FileTypes.AgeBucket(now + 1, now) == 0;
            for (int i = 0; i < limits.Length; i++)
            {
                long at = now - limits[i] * TimeSpan.TicksPerDay;
                ages &= FileTypes.AgeBucket(at + 1, now) == i && FileTypes.AgeBucket(at, now) == i + 1;
            }
            check(ages, "chart age colours change on the exact file-time tick at each boundary");

            // ---- bubbles: packing
            var random = new Random(20261130);
            int sets = 0, circles = 0, loose = 0;
            double worstOverlap = 0, worstOutside = 0, worstSlack = 0;
            foreach (int n in new[] { 1, 2, 3, 5, 8, 13, 21, 30, 44 })
                foreach (double stretch in new[] { 1.0, 1.8, 2.6 })
                {
                    // sizes as on a disk: a few large things and many small ones, largest first
                    var r = Enumerable.Range(0, n).Select(i => Math.Sqrt(1 + 4000 * Math.Pow(random.NextDouble(), 4))).OrderByDescending(v => v).ToArray();
                    var x = new double[n];
                    var y = new double[n];
                    BubbleChart.PackCircles(r, x, y, stretch);
                    for (int i = 0; i < n; i++)
                    {
                        bool touches = n == 1;
                        for (int j = 0; j < n; j++)
                        {
                            if (i == j) continue;
                            double gap = Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j])) - r[i] - r[j];
                            worstOverlap = Math.Max(worstOverlap, -gap / Math.Min(r[i], r[j]));
                            if (gap < 1e-6 * (r[i] + r[j])) touches = true;
                        }
                        if (!touches) loose++;
                    }
                    BubbleChart.Enclose(r, x, y, out double cx, out double cy, out double radius);
                    double reach = 0, box = 0;
                    for (int i = 0; i < n; i++)
                    {
                        double d = Math.Sqrt((x[i] - cx) * (x[i] - cx) + (y[i] - cy) * (y[i] - cy)) + r[i];
                        reach = Math.Max(reach, d);
                        box = Math.Max(box, Math.Max(Math.Abs(x[i]) + r[i], Math.Abs(y[i]) + r[i]));
                    }
                    worstOutside = Math.Max(worstOutside, (reach - radius) / radius);
                    // no larger than a circle around the bounds of them all would be
                    worstSlack = Math.Max(worstSlack, radius / (box * Math.Sqrt(2)));
                    sets++;
                    circles += n;
                }
            check(worstOverlap < 1e-6 && loose == 0,
                $"circles packed for the bubbles never overlap, and each touches another ({sets} sets, {circles:N0} circles; deepest overlap {worstOverlap:E1} of a radius; {loose} left apart)");
            check(worstOutside < 1e-9 && worstSlack <= 1.0, $"the circle drawn around a folder's circles holds them all, and is no larger than one around their bounds ({worstSlack:P0} of it at most)");

            // ---- names on dots, and names as large as what they name
            var dots = new List<System.Windows.Rect> { new System.Windows.Rect(0, 0, 60, 60), new System.Windows.Rect(40, 20, 20, 20), new System.Windows.Rect(200, 0, 60, 60) };
            bool Free(double left, double top, double width, double height, int dot, params System.Windows.Rect[] names) =>
                ScatterChart.Free(new System.Windows.Rect(left, top, width, height), dots.Concat(names).ToList(), dot, dots.Count);
            check(!Free(10, 23, 40, 14, 0) && Free(4, 23, 34, 14, 0) && Free(10, 2, 32, 18, 0) && Free(10, 23, 40, 14, 1) &&
                  !Free(210, 23, 40, 14, 2, new System.Windows.Rect(240, 30, 40, 14)) && !Free(60, 30, 0, 0, 0) && Free(0, 30, 0, 0, 0),
                "a dot of the scatter chart is named where neither a dot in front of it nor another name hides the words");
            int[] Letters(int count, int each) => Enumerable.Repeat(each, count).ToArray();
            double Fitting(int count, Func<int, double> share) =>
                CloudChart.Fitting(76, new System.Windows.Size(800, 600), Letters(count, 10), Enumerable.Range(1, count).Select(share).ToArray());
            double level = Fitting(24, i => 1), falling = Fitting(24, i => 1 / Math.Sqrt(i * i)), pair = Fitting(2, i => 1);
            check(level < 0.6 && level > 0.25 && falling == 1 && pair == 1,
                $"the names of the cloud are smaller only where many are as large as each other ({level:0.00} of the usual size, {falling:0.00} where the sizes fall off)");
            var flat = new TreeBuilder(8, 64, trackFileIds: false);
            int top0 = flat.AddNode(-1, @"X:\", NodeFlags.Directory), bare = flat.AddNode(top0, "bare", NodeFlags.Directory), zeros = flat.AddNode(top0, "zeros", NodeFlags.Directory);
            flat.AddNode(zeros, "nothing in it.txt", NodeFlags.None);
            flat.AddNode(flat.AddNode(top0, "folders", NodeFlags.Directory), "empty", NodeFlags.Directory);
            flat.AddNode(top0, "closed", NodeFlags.Directory | NodeFlags.Denied);
            var flatTree = FileTree.Build(flat, top0, @"X:\");
            string Says(string name) => Visuals.Nothing(flatTree, Enumerable.Range(0, flatTree.Count).First(id => flatTree.GetName(id) == name));
            check(Says("bare") == Words.Get("Empty folder") && new[] { "zeros", "folders", "closed" }.All(name => Says(name) == Words.Get("Nothing to show here")),
                "only a folder with nothing in it is called empty: not one of files of 0 B, one of empty folders or one that could not be read");

            // ---- squares: the curve
            var wrong = new List<string>();
            int sheets = 0, diagonal = 0, steps = 0;
            foreach (var (cols, rows) in new[] { (1, 1), (1, 9), (9, 1), (2, 2), (5, 3), (3, 5), (16, 16), (30, 17), (17, 30), (41, 40), (64, 23), (57, 29), (3, 100), (100, 3), (53, 28) })
            {
                var path = SquaresChart.Curve(cols, rows);
                var seen = new bool[cols * rows];
                bool once = path.Length == cols * rows;
                foreach (int cell in path)
                {
                    if (cell < 0 || cell >= seen.Length || seen[cell]) { once = false; break; }
                    seen[cell] = true;
                }
                bool near = true;
                for (int i = 1; i < path.Length && once; i++)
                {
                    int dx = Math.Abs(path[i] % cols - path[i - 1] % cols), dy = Math.Abs(path[i] / cols - path[i - 1] / cols);
                    if (dx > 1 || dy > 1) near = false;
                    if (dx == 1 && dy == 1) diagonal++;
                    steps++;
                }
                if (!once || !near) wrong.Add($"{cols}x{rows}" + (once ? " jumps" : " misses or repeats a square"));
                sheets++;
            }
            check(wrong.Count == 0 && diagonal <= sheets,
                $"the curve the squares follow visits every square of a sheet once, each next to the one before ({sheets} sheets, {steps:N0} steps, {diagonal} of them corner to corner)" +
                (wrong.Count == 0 ? "" : " - wrong: " + string.Join(", ", wrong)));

            // ---- squares: sharing out
            bool shared = true;
            string sharedHow = "";
            foreach (int squares in new[] { 1, 7, 100, 1500 })
            {
                var weights = Enumerable.Range(0, 12).Select(i => 1 + 900 * Math.Pow(random.NextDouble(), 3)).OrderByDescending(v => v).ToArray();
                double sum = weights.Sum();
                var parts = weights.Select((wgt, i) => new SquaresChart.Part { Node = i, Exact = squares * wgt / sum }).ToList();
                var exact = parts.Select(p => p.Exact).ToArray();
                SquaresChart.Round(parts, squares);
                bool close = true;
                for (int i = 0; i < parts.Count; i++)
                    if (parts[i].Squares < Math.Floor(exact[i]) || parts[i].Squares > Math.Ceiling(exact[i])) close = false;
                if (parts.Sum(p => p.Squares) != squares || !close)
                {
                    shared = false;
                    sharedHow += $" {squares}: {parts.Sum(p => p.Squares)}";
                }
            }
            LitMaps(check);
            check(shared, "squares shared out by size add up to the sheet, and nothing gets more than a square over or under its share" + sharedHow);

            // ---- timeline: months
            var today = new DateTime(2026, 11, 30, 14, 0, 0);
            var months = SpreadChart.MonthStarts(today, new GregorianCalendar(), 1990);
            int Month(DateTime t) => SpreadChart.MonthOf(t.ToFileTime(), months);
            int nov = (2026 - 1990) * 12 + 10;
            check(months.Length == nov + 1 && Month(today) == nov && Month(new DateTime(2026, 11, 1)) == nov && Month(new DateTime(2026, 10, 31, 23, 59, 59)) == nov - 1 &&
                  Month(new DateTime(1990, 1, 1)) == 0 && Month(new DateTime(1990, 2, 1)) == 1 && Month(new DateTime(2000, 2, 29, 12, 0, 0)) == 121,
                "a file's last change falls in its month: the first moment of a month belongs to it, the moment before to the month before");
            check(Month(new DateTime(1985, 6, 1)) == 0 && SpreadChart.MonthOf(0, months) == 0 && Month(new DateTime(2031, 1, 1)) == nov,
                "a date before the timeline starts counts as its first month, no date at all too, and one in the future as this month");
            months = SpreadChart.MonthStarts(today, new PersianCalendar(), 1368);
            int azar = (1405 - 1368) * 12 + 8;
            check(months.Length == azar + 1 && Month(today) == azar && Month(new DateTime(2026, 11, 22)) == azar && Month(new DateTime(2026, 11, 21, 23, 59, 59)) == azar - 1 && Month(new DateTime(1989, 3, 21)) == 0,
                "in a region with a calendar of its own the months are those of that calendar");

            // ---- the list of charts, and the choice kept in the settings
            var kinds = (ChartKind[])Enum.GetValues(typeof(ChartKind));
            check(Charts.All.Length == kinds.Length && kinds.All(k => Charts.Of(k).Kind == k && Charts.Of(k).Icon.StartsWith("Ic", StringComparison.Ordinal) && Charts.Of(k).About.Length > 10) &&
                  Charts.All.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == kinds.Length && Charts.All.Select(c => c.Icon).Distinct().Count() == kinds.Length,
                $"each of the {kinds.Length} charts has a name, an icon and a line about it of its own ({string.Join(", ", Charts.All.Select(c => c.Name))})");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            // settings of the item details, which Explore no longer has, are read past
            File.WriteAllText(file, "ExploreDetails=True\r\nExploreDetailsHeightPercent=37\r\nExploreTreeWidth=40\r\nDivider.explore=-1\r\n");
            var older = Settings.Read(file);
            check(older.ExploreTreeWidth == 40 && older.DividerWidths.Count == 0 && !older.Entries().Any(e => e.Key.Contains("Details")),
                "settings of the item details from an earlier version are read past, invalid handles use the default");
            // half of the height below the list was how the charts came: left so, they move to today's usual place
            File.WriteAllText(file, "Chart=Treemap\r\nTreemapBelow=True\r\nTreemapHeightPercent=50\r\nExploreTreeWidth=55\r\n");
            var untouched = Settings.Read(file);
            check(untouched.ExploreChartPosition == ChartPosition.Right && untouched.ExploreTreeWidth == new Settings().ExploreTreeWidth,
                "charts left where an earlier version had put them take today's usual place");
            foreach (var kind in new[] { ChartKind.Sunburst, ChartKind.Treemap, ChartKind.FolderMap })
            {
                bool wasMap = kind != ChartKind.Sunburst;
                foreach (bool mapBelow in new[] { false, true })
                {
                    File.WriteAllText(file, $"Chart={kind}\r\nTreemapBelow={mapBelow}\r\nOtherChartsBelow={!mapBelow}\r\nTreemapHeightPercent=60\r\n");
                    check(Settings.Read(file).ExploreChartPosition == (wasMap == mapBelow ? ChartPosition.Bottom : ChartPosition.Right),
                        $"an earlier {kind} installation keeps its visible layout when TreemapBelow={mapBelow}");
                }
            }
            foreach (ChartPosition edge in Enum.GetValues(typeof(ChartPosition)))
            {
                File.WriteAllText(file, $"ExploreChartPosition={edge}\r\nRowBars=Behind\r\nChart=Treemap\r\nTreemapBelow={edge != ChartPosition.Bottom}\r\n");
                check(Settings.Read(file).ExploreChartPosition == edge, $"the shared {edge} layout takes precedence over old defaults");
            }
            File.WriteAllText(file, "Treemap=False\r\nTreemapFreeSpace=False\r\n");
            var legacyLayout = Settings.Read(file);
            check(legacyLayout.Chart == ChartKind.Sunburst && !legacyLayout.TreemapFreeSpace && legacyLayout.ExploreChartPosition == ChartPosition.Right,
                "the original two-chart setting still restores a side-by-side sunburst");
            File.WriteAllText(file, "Chart=Sunburst\r\nSimple=True\r\nExploreChartPosition=Left\r\nTreemapFreeSpace=False\r\n");
            var existing = Settings.Read(file);
            check(existing.Simple && existing.Chart == ChartKind.Sunburst && existing.ExploreChartPosition == ChartPosition.Left &&
                existing.Bars == BarColoring.Kinds && !existing.TreemapFreeSpace, "an existing layout survives changed defaults");
            ChartKind Editor(string query) => UI.Views.SettingsView.EditorFor(query, ChartKind.Sunburst);
            check(Editor("highlight custom") == ChartKind.Sunburst && Editor("verify copies") == ChartKind.Sunburst &&
                Editor("change brightness") == ChartKind.Treemap && Editor("highlight light") == ChartKind.Treemap &&
                Charts.All.All(c => Editor(c.Name) == c.Kind), "settings keeps the selected chart until a chart or one of its settings is named, including 3D pie");
            var defaults = Charts.ReadOrder(null);
            check(defaults.Take(4).SequenceEqual(new[] { ChartKind.Sunburst, ChartKind.Treemap, ChartKind.FolderMap, ChartKind.Bars }) &&
                defaults.Length == kinds.Length && kinds.All(defaults.Contains), "the four default shortcuts include Folder map and every chart stays available");
            File.WriteAllText(file, "ChartOrder= Cloud ,FolderMap,Cloud,unknown,3,bars\r\n");
            var order = Settings.Read(file).ChartOrder;
            check(order.Take(3).SequenceEqual(new[] { ChartKind.Cloud, ChartKind.FolderMap, ChartKind.Bars }) &&
                order.Skip(3).SequenceEqual(defaults.Except(order.Take(3))), "a partial chart order keeps recognized names once and appends missing charts");
            check(Charts.ReadPanels(" 2,unknown, PIE ,pie,,Cloud,Scatter").SequenceEqual(new[]
                { ChartKind.Pie, ChartKind.Pie, ChartKind.Cloud }) && Charts.ReadPanels("").Length == 0,
                "extra chart panels preserve repeated valid names in order, up to the panel limit");
            check(kinds.All(kind => Charts.ReadPanels(kind.ToString()).SequenceEqual(new[] { kind })),
                "each saved chart name selects its own panel");
            var originalOrder = (ChartKind[])order.Clone();
            check(Charts.Move(order, ChartKind.Cloud, order.Length) && order.Last() == ChartKind.Cloud &&
                !Charts.Move(order, ChartKind.Cloud, order.Length) && Charts.Move(order, ChartKind.Cloud, 0) && order.SequenceEqual(originalOrder),
                "chart moves honor both ends of the list, adjacent gaps, and the relative order of other charts");
            File.WriteAllText(file, "Chart=Timeline\r\n");
            var timeline = Settings.Read(file).Chart;
            File.WriteAllText(file, "Chart=Hologram\r\n");
            var unknown = Settings.Read(file).Chart;
            File.WriteAllText(file, "Chart=99\r\n");
            var number = Settings.Read(file).Chart;
            check(timeline == ChartKind.Timeline && unknown == ChartKind.Treemap && number == ChartKind.Treemap,
                "a chart chosen from the new ones is read back from the settings; a name that is no chart, or a number, gives the treemap");
            File.WriteAllText(file, "ColorMode=Age\r\nAppearance.Treemap.ColorMode=Type\r\nAppearance.Bars.ColorMode=Folder\r\nAppearance.Sunburst.ColorMode=99");
            var legacyModes = Settings.Read(file);
            check(legacyModes.ChartColoringFor(ChartKind.Treemap) == ChartColoring.FileTypes &&
                  legacyModes.ChartColoringFor(ChartKind.Bars) == ChartColoring.Items &&
                  legacyModes.ChartColoringFor(ChartKind.Icicle) == ChartColoring.Activity &&
                  legacyModes.ChartColoringFor(ChartKind.Sunburst) == ChartColoring.Activity &&
                  legacyModes.ChartColoringFor(ChartKind.FolderMap) == ChartColoring.Items,
                "old shared coloring seeds each chart with a color mode, and valid per-chart choices take precedence");

            // a treemap whose colors nobody chose gets today's, whatever else about it was set; chosen ones stay
            File.WriteAllText(file, "TreemapTheme=Prism\r\nTreemapExtensions=True\r\nTreemapGradient=Glow\r\nTreemapStrength=Soft\r\nTreemapColours=FF112233\r\nAppearance.Treemap.ColorMode=Folder\r\n");
            var light = Settings.Read(file);
            check(light.Treemap.Theme == new Settings().Treemap.Theme && light.ChartColoringFor(ChartKind.Treemap) == new Settings().ChartColoringFor(ChartKind.Treemap) &&
                light.TreemapHeadings && light.Treemap.Strength == GradientStrength.Soft && light.Treemap.Gradient == TileGradient.Glow,
                "a treemap from an earlier version with only its light set takes today's colors and keeps that light");
            // a file that took such a map over and wrote it down as chosen, and the same choices made since
            string carried = "TreemapTheme=Prism\r\nTreemapExtensions=True\r\nTreemapHeadings=False\r\nTreemapGradient=Glow\r\nTreemapStrength=Soft\r\nAppearance.Treemap.ColorMode=Folder\r\nExploreTreeWidth=36\r\n";
            File.WriteAllText(file, carried);
            var over = Settings.Read(file);
            check(over.Treemap.Theme == new Settings().Treemap.Theme && over.ChartColoringFor(ChartKind.Treemap) == new Settings().ChartColoringFor(ChartKind.Treemap) &&
                over.TreemapHeadings && over.Treemap.Strength == GradientStrength.Soft && over.ExploreTreeWidth == new Settings().ExploreTreeWidth,
                "colors and a width that were written down without being chosen become today's");
            over.Treemap.Theme = ChartTheme.Prism;
            over.SetChartColoring(ChartKind.Treemap, ChartColoring.Extensions);
            over.TreemapHeadings = false;
            over.ExploreTreeWidth = 36;
            File.WriteAllLines(file, over.Entries().Select(e => e.Key + "=" + e.Value));
            var since = Settings.Read(file);
            check(since.Treemap.Theme == ChartTheme.Prism && since.ChartColoringFor(ChartKind.Treemap) == ChartColoring.Extensions && !since.TreemapHeadings &&
                since.ExploreTreeWidth == 36, "the same colors and width stay once they are chosen");
            foreach (string chosen in new[] { "TreemapTheme=Ember", "TreemapExtensions=False", "Appearance.Treemap.ColorMode=Age", "TreemapHeadings=True\r\nTreemapTheme=Prism" })
            {
                File.WriteAllText(file, "TreemapStrength=Soft\r\n" + chosen + "\r\n");
                var own = Settings.Read(file);
                check(own.Treemap.Theme == (chosen == "TreemapTheme=Ember" ? ChartTheme.Ember : ChartTheme.Prism) &&
                    own.ChartColoringFor(ChartKind.Treemap) == (chosen.EndsWith("Age") ? ChartColoring.Activity : chosen.EndsWith("False") ? ChartColoring.Items : ChartColoring.Extensions),
                    "chosen treemap colors stay with " + chosen.Replace("\r\n", ", "));
            }

            File.WriteAllText(file, "TreemapTheme=99\r\nTreemapGradient=missing\r\nTreemapStrength=-1\r\nTreemapColours=00FF00,bad");
            var prefs = Settings.Read(file);
            check(prefs.Chart == ChartKind.Treemap && prefs.ExploreChartPosition == ChartPosition.Right && prefs.TreemapHeightPercent == 50 && prefs.TreemapLegend && prefs.TreemapFreeSpace && !prefs.TreemapOtherSpace,
                "the treemap opens beside the tree, with the legend, and at half height where it goes below");
            var map = prefs.Treemap;
            check(prefs.TreemapExtensions && map.Theme == ChartTheme.Prism && map.Gradient == TileGradient.Glow && map.Strength == GradientStrength.Strong &&
                  map.SavedColours == "", "unrecognized treemap preferences use the vivid defaults");
            map.SelectTheme(ChartTheme.Lagoon);
            var lagoon = map.Colours;
            map.SelectTheme(ChartTheme.Custom);
            check(map.Theme == ChartTheme.Custom && map.Colours.SequenceEqual(lagoon),
                "first opening Custom keeps the selected treemap colors");
            map.SelectTheme(ChartTheme.Ember);
            var original = (uint[])map.Colours.Clone();
            map.SelectTheme(ChartTheme.Custom);
            check(map.Theme == ChartTheme.Custom && map.Colours.SequenceEqual(original),
                "opening Custom after previewing it keeps the newly selected palette");
            map.SelectTheme(ChartTheme.Ember);
            map.SetColour(1, 0xFF0AF128);
            var custom = (uint[])map.Colours.Clone();
            const string named = "Evening | Zürich = 2";
            string legacy = Path.Combine(dir, "legacy-palettes.ini");
            File.WriteAllText(legacy, "TreemapTheme=Prism" + Environment.NewLine + "TreemapColours=" + map.SavedColours);
            var migrated = Settings.Read(legacy).Treemap;
            migrated.SelectPreset("Previous Custom");
            check(migrated.Colours.SequenceEqual(custom), "an edited palette from older settings can be recalled as Previous Custom");

            check(map.SavePreset(" " + named + " ") == null && map.SelectedPreset == named &&
                  map.SavePreset(named.ToLowerInvariant()) != null && map.SavePreset(" ") != null,
                "preset names are trimmed, nonempty and unique regardless of case");
            map.SelectTheme(ChartTheme.Custom);
            check(map.SelectedPreset == null && map.Colours.SequenceEqual(custom), "Custom starts with the selected named colors");
            map.SetColour(1, 0xFFAA8833);
            check(map.SavePreset("Second palette") == null, "a second custom palette can be saved separately");
            map.SelectPreset(named);
            check(map.Colours.SequenceEqual(custom), "editing the working palette preserves the saved snapshot");
            map.SelectTheme(ChartTheme.Ember);
            check(map.Colours.SequenceEqual(original) && custom[0] == original[0] && custom[1] == 0xFF0AF128,
                "editing a swatch starts from the selected palette and preserves the preset");
            map.Gradient = TileGradient.Cushion;
            map.Strength = GradientStrength.Soft;
            prefs.TreemapExtensions = false;
            prefs.ExploreChartPosition = ChartPosition.Top;
            prefs.TreemapLegend = false;
            prefs.TreemapFreeSpace = true;
            check(prefs.FolderMapLevels == 7 && prefs.FolderMapFreeSpace, "folder map starts with seven levels and whole-drive capacity");
            prefs.FolderMapLevels = 4;
            prefs.FolderMapFreeSpace = false;
            prefs.TreemapHeightPercent = 63;
            prefs.ChartOrder = order;
            prefs.Chart = ChartKind.Icicle;
            prefs.ExploreTreeWidth = 47;
            prefs.ExploreSort = "name";
            prefs.ExploreDescending = false;
            prefs.ColumnWidths["panes"] = "live-scan:640";
            prefs.ExploreColumns = "name,size,app,files,type";
            prefs.DividerWidths["default"] = 16;
            prefs.DividerWidths["explore"] = 24;
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                foreach (var chart in Charts.All.Where(c => c.Kind != ChartKind.Treemap))
                {
                    var appearance = prefs.Appearance(chart.Kind);
                    check(appearance.Theme == ChartTheme.Original && appearance.RenderPalette == null, chart.Name + " starts with its native colors");
                    var native = appearance.Colours;
                    appearance.SelectTheme(ChartTheme.Custom);
                    check(appearance.Colours.SequenceEqual(native), chart.Name + " starts Custom with the visible colors");
                    appearance.SelectPreset(named);
                    appearance.Detail = 2;
                }
                var nativeSunburst = new ChartAppearance(ChartKind.Sunburst, map);
                foreach (var mode in new[] { ColorMode.Type, ColorMode.Age })
                {
                    nativeSunburst.Mode = mode;
                    nativeSunburst.SelectTheme(ChartTheme.Original);
                    nativeSunburst.SelectTheme(ChartTheme.Custom);
                    bool same = mode == ColorMode.Type ? FileTypes.All.All(c => nativeSunburst.TypeColour(c) == UI.Theme.Look.Of(c)) :
                        Enumerable.Range(0, FileTypes.AgeBucketNames.Length).All(i => nativeSunburst.AgeColour(i) == UI.Theme.Look.Ages[i]);
                    check(same, "Custom preserves the native colors in " + mode + " mode");
                }
                var rings = prefs.Appearance(ChartKind.Sunburst);
                rings.SetColour(0, 0xFF124789);
                check(rings.SavePreset("Ring colors") == null && map.PresetNames.Contains("Ring colors") &&
                    prefs.Appearance(ChartKind.Bars).Colours.SequenceEqual(custom), "a palette saved from Sunburst is shared while edits remain independent");
                prefs.SetChartColoring(ChartKind.Treemap, ChartColoring.FileTypes);
                prefs.SetChartColoring(ChartKind.Sunburst, ChartColoring.Folders);
                prefs.SetChartColoring(ChartKind.Icicle, ChartColoring.Activity);
                prefs.Save();
                var saved = Settings.Read(file);
                check(saved.ChartOrder.SequenceEqual(order) && saved.Chart == ChartKind.Icicle, "the shortcut order and active chart survive a restart independently");
                check(saved.ChartColoringFor(ChartKind.Treemap) == ChartColoring.FileTypes &&
                      saved.ChartColoringFor(ChartKind.Sunburst) == ChartColoring.Folders &&
                      saved.ChartColoringFor(ChartKind.Icicle) == ChartColoring.Activity &&
                      saved.ChartColoringFor(ChartKind.Bars) == ChartColoring.Items,
                    "each chart restores its own coloring after a restart");
                check(saved.ExploreChartPosition == ChartPosition.Top && !saved.TreemapLegend && saved.TreemapFreeSpace && !saved.TreemapOtherSpace && saved.TreemapHeightPercent == 63,
                    "treemap placement, split, legend and individual capacity choices survive a restart");
                check(saved.FolderMapLevels == 4 && !saved.FolderMapFreeSpace, "folder map settings survive a restart independently of the file treemap");
                check(saved.ExploreTreeWidth == 47, "the tree's share beside the chart survives a restart");
                check(saved.ColumnWidths["panes"] == "live-scan:640" && saved.DividerWidths["default"] == 16 && saved.DividerWidths["explore"] == 24,
                    "live scan proportions and section-specific grab widths survive a restart");
                check(saved.ExploreSort == "name" && !saved.ExploreDescending && saved.ExploreColumns == "name,size,app,files,type", "the folder tree's chosen columns and their order survive a restart");
                foreach (var chart in Charts.All.Where(c => c.Kind != ChartKind.Treemap))
                {
                    var restored = saved.Appearance(chart.Kind);
                    bool sunburst = chart.Kind == ChartKind.Sunburst;
                    check(restored.Detail == 2 && restored.SelectedPreset == (sunburst ? "Ring colors" : named) &&
                        restored.Colours[0] == (sunburst ? 0xFF124789 : custom[0]), chart.Name + " restores its own options and preset");
                }
                var loaded = saved.Treemap;
                bool preset = !saved.TreemapExtensions && loaded.Theme == ChartTheme.Ember;
                loaded.SelectTheme(ChartTheme.Custom);
                check(preset && loaded.Colours.SequenceEqual(original) && loaded.Gradient == TileGradient.Cushion &&
                      loaded.Strength == GradientStrength.Soft, "Custom keeps the visible preset after restart and lighting persists independently");
                loaded.SelectPreset("Second palette");
                check(loaded.SelectedPreset == "Second palette" && loaded.Colours[1] == 0xFFAA8833, "the second named palette survives a restart");
                loaded.SelectPreset(named);
                check(loaded.SelectedPreset == named && loaded.Colours.SequenceEqual(custom), "the first named palette survives a restart");
                saved.Save();
                var active = Settings.Read(file).Treemap;
                check(active.SelectedPreset == named && active.Colours.SequenceEqual(custom), "the active named palette is restored on startup");

                var affected = Charts.All.Where(c => c.Kind != ChartKind.Sunburst).Select(c => c.Kind).ToArray();
                check(saved.DeleteChartPreset(named.ToLowerInvariant()).SequenceEqual(affected), "deleting a shared preset resets only the charts using it, regardless of name casing");
                saved.Save();
                var afterDelete = Settings.Read(file);
                check(afterDelete.Treemap.PresetNames.SequenceEqual(new[] { "Ring colors", "Second palette" }) &&
                    afterDelete.DeleteChartPreset(named).Count == 0, "the deletion persists and keeps the other presets");
                foreach (var kind in affected)
                {
                    var reset = afterDelete.Appearance(kind);
                    bool treemap = kind == ChartKind.Treemap;
                    check(reset.SelectedPreset == null && reset.Theme == (treemap ? ChartTheme.Tide : ChartTheme.Original) &&
                        reset.SavedColours == "" && reset.Detail == (treemap ? 1 : 2),
                        Charts.Of(kind).Name + " restores its default colors and keeps its other choices after preset deletion");
                }
                check(afterDelete.Treemap.Gradient == TileGradient.Cushion && afterDelete.Treemap.Strength == GradientStrength.Soft &&
                    afterDelete.Appearance(ChartKind.Sunburst).SelectedPreset == "Ring colors",
                    "deleting a preset keeps Treemap lighting and a different chart's selected preset");

                afterDelete.Treemap.SelectTheme(ChartTheme.Classic);
                afterDelete.Appearance(ChartKind.FolderMap).SelectTheme(ChartTheme.Classic);
                afterDelete.Save();
                var classic = Settings.Read(file);
                var colors = classic.Treemap.Colours;
                check(classic.Treemap.Theme == ChartTheme.Classic && colors.Length == 12 && colors[0] == 0xFF6565FF &&
                    colors[11] == 0xFF999999 && classic.Appearance(ChartKind.FolderMap).Colours.SequenceEqual(colors) &&
                    classic.TreemapFreeSpace && !classic.TreemapOtherSpace && !classic.FolderMapFreeSpace &&
                    classic.Treemap.Gradient == TileGradient.Cushion, "Classic persists without changing lighting or capacity choices");
                classic.Treemap.SelectTheme(ChartTheme.Custom);
                check(classic.Treemap.Colours.SequenceEqual(colors) && !ReferenceEquals(classic.Treemap.Colours, colors),
                    "Custom starts with an independent copy of Classic");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData); }
            ColorsOfEachMode(Path.Combine(dir, "mode-colors.ini"), check);
        }

        /// <summary>Colors changed by hand belong to the color mode they were changed in; themes and presets are for the whole chart.</summary>
        static void ColorsOfEachMode(string file, Action<bool, string> check)
        {
            Settings Again(Settings from)
            {
                File.WriteAllLines(file, from.Entries().Select(e => e.Key + "=" + e.Value));
                return Settings.Read(file);
            }
            foreach (var chart in Charts.All.Where(c => Settings.ColoringsOf(c.Kind).Any()))
            {
                var modes = Settings.ColoringsOf(chart.Kind).Select(m => m.Value).ToArray();
                var prefs = new Settings();
                var colors = prefs.Appearance(chart.Kind);
                var usual = modes.ToDictionary(m => m, m => (uint[])colors.ColoursFor(m).Clone());
                foreach (var edited in modes)
                {
                    prefs = new Settings();
                    colors = prefs.Appearance(chart.Kind);
                    prefs.SetChartColoring(chart.Kind, edited);
                    var theme = colors.Theme;
                    colors.SetColour(3, 0xFF0AF128);
                    bool Kept(Settings of)
                    {
                        var c = of.Appearance(chart.Kind);
                        return modes.All(m =>
                        {
                            of.SetChartColoring(chart.Kind, m);
                            bool own = m == edited;
                            return c.Theme == (own ? ChartTheme.Custom : theme) && c.SelectedPreset == null &&
                                (own ? c.Colours[3] == 0xFF0AF128 : c.Colours.SequenceEqual(usual[m])) &&
                                (c.RenderPalette == null) == (!own && theme == ChartTheme.Original);
                        });
                    }
                    check(Kept(prefs), chart.Name + ": a color changed in " + edited + " leaves the other modes alone");
                    check(Kept(Again(prefs)), chart.Name + ": the colors of " + edited + " stay with that mode after a restart");
                }

                prefs = new Settings();
                colors = prefs.Appearance(chart.Kind);
                foreach (var m in modes)
                {
                    prefs.SetChartColoring(chart.Kind, m);
                    colors.SetColour(0, 0xFF000001u + (uint)m);
                }
                prefs.SetChartColoring(chart.Kind, modes[0]);
                colors.SelectTheme(ChartTheme.Ember);
                prefs = Again(prefs);
                colors = prefs.Appearance(chart.Kind);
                check(colors.ThemeFor(modes[0]) == ChartTheme.Ember && modes.Skip(1).All(m => colors.ColoursFor(m)[0] == 0xFF000001u + (uint)m),
                    chart.Name + ": a theme takes the place of the colors in view and keeps those of the other modes");
                check(colors.SavePreset("Shared") == null && colors.SelectedPreset == "Shared", chart.Name + ": colors in view become a preset");
                prefs.SetChartColoring(chart.Kind, modes[1]);
                check(colors.SelectedPreset == null && colors.Theme == ChartTheme.Custom, chart.Name + ": a mode with colors of its own does not show the preset");
                check(prefs.DeleteChartPreset("Shared").SequenceEqual(new[] { chart.Kind }) && colors.ColoursFor(modes[1])[0] == 0xFF000001u + (uint)modes[1] &&
                    colors.ThemeFor(modes[0]) == new Settings().Appearance(chart.Kind).Theme, chart.Name + ": deleting the preset keeps the colors changed by hand");
            }

            // a pane that shows another mode than the settings takes the colors of its own mode
            var panes = new Settings();
            var rings = panes.Appearance(ChartKind.Sunburst);
            panes.SetChartColoring(ChartKind.Sunburst, ChartColoring.FileTypes);
            rings.SetColour(1, 0xFF0AF128);
            check(rings.RenderPaletteFor(ChartColoring.Activity) == null && rings.RenderPaletteFor(ChartColoring.FileTypes)[1] == 0xFF0AF128,
                "a chart in another mode than the settings keeps the colors of its mode");

            // earlier versions had one palette for all modes: it stays with the one it was last seen in
            string palette = string.Join(",", Enumerable.Range(1, 12).Select(i => i.ToString("X6")));
            File.WriteAllText(file, "Appearance.Sunburst.ColorMode=Type\r\nAppearance.Sunburst.Theme=Custom\r\nAppearance.Sunburst.Detail=2\r\nAppearance.Sunburst.Colours=" + palette +
                "\r\nAppearance.Sunburst.Preset=\r\nTreemapTheme=Custom\r\nTreemapPreset=\r\nTreemapExtensions=True\r\nAppearance.Treemap.ColorMode=Folder\r\nTreemapColours=" + palette + "\r\n");
            var before = Again(Settings.Read(file));
            rings = before.Appearance(ChartKind.Sunburst);
            check(rings.Detail == 2 && rings.ColoursFor(ChartColoring.FileTypes)[4] == 0xFF000005 && rings.ThemeFor(ChartColoring.Activity) == ChartTheme.Original &&
                before.Treemap.ColoursFor(ChartColoring.Extensions)[4] == 0xFF000005 && before.Treemap.ThemeFor(ChartColoring.FileTypes) == ChartTheme.Tide,
                "a palette of an earlier version stays with the mode it was last seen in");
        }
    }
}
