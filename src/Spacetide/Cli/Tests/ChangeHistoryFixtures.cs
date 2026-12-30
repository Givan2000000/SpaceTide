using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spacetide.Core;

namespace Spacetide.Cli
{
    /// <summary>
    /// Which files changed between any two times, checked against what was really done: made-up drives are changed at random and
    /// scanned as a drive, as a folder and as a set, in any order, with scans deleted from the history and files deleted in the
    /// app in between.  Every pair of times of every location has to name exactly the files that differ, with both sizes.
    /// </summary>
    static class ChangeHistoryFixtures
    {
        const string First = @"Q:\", Second = @"R:\", Folder = @"Q:\Work";

        struct Kept
        {
            internal long Size, Modified;
            internal long Alloc => (Size + 4095) / 4096 * 4096;
        }

        sealed class Files : Dictionary<string, Kept>
        {
            internal Files() : base(StringComparer.OrdinalIgnoreCase) { }
            internal Files(Files other) : base(other, StringComparer.OrdinalIgnoreCase) { }
            internal IEnumerable<KeyValuePair<string, Kept>> In(string place) => this.Where(file => ScanSet.Parts(place).Any(part => ScanSet.Contains(part, file.Key)));
            internal long Alloc(string place) => In(place).Sum(file => file.Value.Alloc);
        }

        /// <summary>How long it takes to record a scan, without and with its files, and to compare: a made-up drive in memory, a part of
        /// it changed.  Usage: --bench-changes [--files 5000000] [--changed 50000] [--scans 0].  Scans: also how a record of so many scans,
        /// one each hour and each with other files changed, opens and what it takes on disk.  Only the history is written, where SPACETIDE_DATA is.</summary>
        internal static bool Bench(System.Text.StringBuilder sb, int files, int changed, int scans = 0)
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))) { sb.AppendLine("Set SPACETIDE_DATA to a scratch folder first: this writes history there."); return false; }
            const int Each = 9;   // files in a folder
            var start = DateTime.Now.AddHours(-1);
            FileTree Made(DateTime taken, int skip, int turn = 0)
            {
                using var b = new TreeBuilder(files + files / Each + 2, files * 14, false);
                int root = b.AddNode(-1, First.TrimEnd('\\'), NodeFlags.Directory), folder = root;
                var folders = new List<int> { root };
                for (int i = 0; i < files; i++)
                {
                    if (i % Each == 0) folders.Add(folder = b.AddNode(folders[folders.Count / 12], "folder " + i / Each, NodeFlags.Directory));
                    bool other = skip > 0 && (i + turn) % skip == 0;
                    if (other && i % 3 == 0) continue;   // gone
                    int node = b.AddNode(folder, "file " + i + ".dat", NodeFlags.None);
                    b.Size[node] = (i * 7919L % 90000 + 1) * (other ? 2 : 1);
                    b.Alloc[node] = (b.Size[node] + 4095) / 4096 * 4096;
                    b.Modified[node] = start.ToFileTimeUtc() + (other ? 1 : 0);
                }
                var tree = FileTree.Build(b, root, First, preferFileBacked: false);
                tree.ScannedAt = taken;
                return tree;
            }
            FileTree one = Made(start, 0), two = Made(start.AddMinutes(10), Math.Max(1, files / changed));
            sb.AppendLine($"{one.Count:N0} entries, about {changed:N0} files changed");
            void Time(string what, Action work)
            {
                var times = new List<double>();
                for (int i = 0; i < 3; i++)
                {
                    if (what[0] == 'R')
                    {
                        Snapshots.DeleteDrive(First);
                        Snapshots.Save(one, one.ScannedAt, true);
                    }
                    GC.Collect();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    work();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                sb.AppendLine($"{what,-52} {string.Join(" / ", times.Select(t => t.ToString("N0")))} ms");
            }
            Time("Record a scan, folders only", () => Snapshots.Save(two, two.ScannedAt, true));
            Time("Record a scan with its files", () => Snapshots.Save(two, two.ScannedAt, true, new Snapshots.Earlier(new[] { one })));
            var none = System.Threading.CancellationToken.None;
            Snapshots.Comparison found = null;
            Time("Find the times", () => Snapshots.MomentsOf(two, two.Root, First, none));
            Time("Compare the two scans", () => found = Snapshots.Between(two, two.Root, First, one.ScannedAt, null, null, none));
            UI.Controls.ChangeTree map = null;
            Time("Lay out the map's boxes", () => map = UI.Controls.ChangeTree.Of(found.Changes, two, two.Root, all: true, memory: false, none));
            two.ComputeRecent(30);
            Time("List what was written recently, all of it", () => UI.Views.GrowthView.HotItems(two, two.Root));
            two.ComputeRecent(0);
            Time("List what was written recently, nothing", () => UI.Views.GrowthView.HotItems(two, two.Root));
            sb.AppendLine($"{found.Changes.Count:N0} changes listed, {found.Omitted:N0} left out; history on disk {Snapshots.List(First).Sum(scan => scan.Bytes) / 1024:N0} KB");
            if (scans > 0) LongRecord();
            return true;

            void LongRecord()
            {
                Snapshots.DeleteDrive(First);
                (one, two, found, map) = (null, null, null, null);
                var first = DateTime.Now.AddHours(-scans);
                FileTree last = null;
                for (int i = 0; i < scans; i++)
                {
                    var next = Made(first.AddHours(i), Math.Max(1, files / changed), i + 1);
                    Snapshots.Save(next, next.ScannedAt, true, last == null ? null : new Snapshots.Earlier(new[] { last }));
                    last = next;
                    if (i % 20 == 0) GC.Collect();
                }
                sb.AppendLine($"{Snapshots.List(First).Count:N0} scans, one each hour, about {changed:N0} files changed in each: {Snapshots.List(First).Sum(scan => scan.Bytes) / 1024:N0} KB on disk");
                IReadOnlyList<Snapshots.Moment> times = null;
                Snapshots.Flow flow = null;
                Time("Find the times, read from the disk", () => { Snapshots.ClearCaches(); times = Snapshots.MomentsOf(last, last.Root, First, none); });
                Time("The sizes of every folder at each of them", () => { Snapshots.ClearCaches(); flow = Snapshots.FlowOf(last, last.Root, First, times, null, none); });
                Time("One folder's sizes out of it", () => flow.SizesOf(First.TrimEnd('\\')));
                Time("Compare the first with now", () => { Snapshots.ClearCaches(); Snapshots.Between(last, last.Root, First, times[0].Time, null, null, none); });
                Time("Compare the last hour", () => { Snapshots.ClearCaches(); Snapshots.Between(last, last.Root, First, times[times.Count - 1].Time, null, null, none); });
            }
        }

        static FileTree Scan(Files files, string target, DateTime taken)
        {
            var parts = ScanSet.Parts(target);
            bool set = parts.Length > 1;
            using var b = new TreeBuilder(files.Count * 2 + 16, files.Count * 40 + 4096, false);
            var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int root = set ? b.AddNode(-1, "", NodeFlags.Directory) : -1;
            foreach (string part in parts)
            {
                int top = b.AddNode(root, set ? part : ScanSet.ShortName(part), NodeFlags.Directory);
                if (!set) root = top;
                folders[part.TrimEnd('\\')] = top;
                int At(string path)
                {
                    if (folders.TryGetValue(path, out int at)) return at;
                    int cut = path.LastIndexOf('\\');
                    return folders[path] = b.AddNode(At(path.Substring(0, cut)), path.Substring(cut + 1), NodeFlags.Directory);
                }
                foreach (var file in files.In(part))
                {
                    int cut = file.Key.LastIndexOf('\\'), node = b.AddNode(At(file.Key.Substring(0, cut)), file.Key.Substring(cut + 1), NodeFlags.None);
                    (b.Size[node], b.Alloc[node], b.Modified[node]) = (file.Value.Size, file.Value.Alloc, file.Value.Modified);
                }
            }
            var tree = FileTree.Build(b, root, set ? "" : target, preferFileBacked: false);
            tree.ScannedAt = taken;
            if (set) (tree.Parts, tree.RequestedPath) = (parts, target);
            return tree;
        }

        /// <param name="times">What is thinned out goes by days, so a history that is begins at this many times of a day.</param>
        internal static void Run(string dir, Action<bool, string> check, int times = 4)
        {
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var (oldKeep, oldThin) = (Snapshots.KeepDays, Snapshots.ThinOut);
            (Snapshots.KeepDays, Snapshots.ThinOut) = (0, false);
            try
            {
                int pairs = 0, whole = 0, moments = 0, folders = 0;
                string wrong = null;
                for (int seed = 0; seed < 24 && wrong == null; seed++)
                {
                    Snapshots.ThinOut = seed % 4 == 3;
                    for (int part = 0; part < (Snapshots.ThinOut ? times : 1) && wrong == null; part++)
                    {
                        // (counted from now, as the age of a scan is)
                        var start = Snapshots.ThinOut ? DateTime.Now.AddDays(-5).AddMinutes(1440.0 * part / times) : new DateTime(2026, 5, 1, 8, 0, 0);
                        Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "random" + seed + "-" + part));
                        Snapshots.ClearCaches();
                        wrong = Course(seed, start, ref pairs, ref whole, ref moments, ref folders);
                        if (wrong != null) wrong = "seed " + seed + " from " + start.ToString("t") + ": " + wrong;
                    }
                }
                Snapshots.ThinOut = false;
                check(wrong == null && pairs > 1000 && whole > pairs * 0.8, wrong ??
                    $"every pair of times names exactly the files that differ, whatever was scanned in between ({pairs:N0} pairs at {moments:N0} times, {whole:N0} known all the way)");
                check(folders > 1000, $"and the chart has each folder at the size it had at each time ({folders:N0} courses)");
                Movers(check);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "small"));
                Snapshots.ClearCaches();
                SmallFile(check);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "sets"));
                Snapshots.ClearCaches();
                DeletedSetScan(check);
                Trends(check);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "stopped"));
                Snapshots.ClearCaches();
                StoppedSet(check);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "reopened"));
                Snapshots.ClearCaches();
                OpenedAgain(check);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(dir, "member"));
                Snapshots.ClearCaches();
                DeletedMember(check);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
                (Snapshots.KeepDays, Snapshots.ThinOut) = (oldKeep, oldThin);
                Snapshots.ClearCaches();
            }
        }

        /// <summary>The folders named for what came and went: the ones where it happened, not all that are around them.</summary>
        static void Movers(Action<bool, string> check)
        {
            const long gb = 1L << 30;
            var flow = new Snapshots.Flow(@"Q:\", 4);
            var source = new object();
            var at = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase)
            {
                [@"Q:\Users\Me\Videos\Raw"] = new[] { 100 * gb, 140 * gb, 90 * gb, 90 * gb },
                [@"Q:\Users\Me\Mail"] = new[] { 5 * gb, 5 * gb, 6 * gb, 6 * gb },
                [@"Q:\Games\One"] = new[] { 50 * gb, 50 * gb, 50 * gb, 70 * gb },
                [@"Q:\Games\Two"] = new[] { 0, 10 * gb, 25 * gb, 30 * gb },
                [@"Q:\Still"] = new[] { 900 * gb, 900 * gb, 900 * gb, 900 * gb },
            };
            foreach (string path in at.Keys.ToList())
                for (string above = path; above.Length > 2;)
                {
                    above = above.Substring(0, above.LastIndexOf('\\'));
                    if (!at.ContainsKey(above)) at[above] = new long[4];
                    for (int i = 0; i < 4; i++) at[above][i] += at[path][i];
                }
            var names = at.Keys.ToDictionary(flow.Place, path => path);
            for (int time = 0; time < 4; time++) flow.Add(time, source, new[] { @"Q:\" }, null, folder => at[names[folder]][time]);
            var all = flow.Busiest(0, 3, 6);
            check(all.Take(3).SequenceEqual(new[] { @"Q:\Users\Me\Videos\Raw", @"Q:\Games\Two", @"Q:\Games\One" }) && !all.Contains(@"Q:\Still") && !all.Any(one => all.Any(other => other != one && ScanSet.Contains(one, other))),
                "The folders where most came and went are named, none of them inside another (" + string.Join(", ", all) + ")");
            check(flow.Busiest(2, 3, 6).FirstOrDefault() == @"Q:\Games\One" && flow.Busiest(0, 3, 1).Count == 1 && flow.Busiest(1, 1, 6).Count == 0, "Another stretch of time has its own folders, and one without a change has none");
            check(flow.MoverAt(1, out long moved) == @"Q:\Users\Me\Videos\Raw" && moved == 40 * gb && flow.MoverAt(3, out moved) == @"Q:\Games\One" && moved == 20 * gb && flow.MoverAt(0, out _) == null,
                "The largest change of a scan has the folder it happened in");
        }

        static string Course(int seed, DateTime time, ref int pairs, ref int whole, ref int moments, ref int folders)
        {
            var random = new Random(seed);
            string set = ScanSet.Canonical(new[] { First, Second });
            var targets = new[] { First, Folder, Second, set };
            var world = new Files();
            var scans = new List<(DateTime Time, string Target, Files Files)>();
            var held = new Dictionary<string, FileTree>();   // the last scan of each
            var did = new List<string>();
            string Name() => new[] { First, Folder + @"\", Folder + @"\deep\", First + @"Other\", Second, Second + @"Work\" }[random.Next(6)] + "file" + random.Next(14) + ".dat";
            void Change()
            {
                for (int i = random.Next(6); i > 0; i--)
                {
                    string name = Name();
                    if (world.ContainsKey(name) && random.Next(3) == 0) world.Remove(name);
                    else if (world.TryGetValue(name, out var kept) && random.Next(3) == 0) world[name] = new Kept { Size = kept.Size, Modified = time.Ticks };
                    else world[name] = new Kept { Size = random.Next(5) == 0 ? random.Next(600) : random.Next(400_000), Modified = time.Ticks };
                }
            }
            // (each location exists all the time)
            foreach (string place in new[] { First, Folder + @"\", Second }) world[place + "stays"] = new Kept { Size = 5000, Modified = 1 };
            for (int step = 0; step < 14; step++)
            {
                time = time.AddMinutes(1 + random.Next(random.Next(3) == 0 ? 20 : 600)).AddTicks(random.Next(1000));
                Change();
                string target = targets[random.Next(targets.Length)];
                var tree = Scan(world, target, time);
                Snapshots.Save(tree, time, true, new Snapshots.Earlier(held.Values));
                held[target] = tree;
                scans.Add((time, target, new Files(world)));
                did.Add($"{time} {target}: {world.Count} files");
                if (random.Next(4) == 0 && scans.Count > 3)
                {
                    // one of the older ones is deleted from the history: what the scans around it say goes on
                    var old = scans[1 + random.Next(scans.Count - 2)];
                    Snapshots.Delete(Snapshots.List(old.Target).Where(info => info.Taken == old.Time).ToList());
                    did.Add($"deleted from the history: {old.Time} {old.Target}");
                }
                var edited = new Files(world);
                if (random.Next(3) == 0)
                {
                    string gone = world.In(ScanSet.Parts(target)[0]).Select(file => file.Key).Where(path => !path.EndsWith("stays")).OrderBy(path => path).FirstOrDefault();
                    if (gone != null)
                    {
                        tree.Remove(tree.FindByPath(gone));
                        world.Remove(gone);
                        did.Add("deleted here: " + gone);
                        edited.Remove(gone);
                    }
                }
                if (seed % 2 == 1) held[target] = tree = Again(tree);   // (SpaceTide is closed and opened again)
                if (Compare(tree, target, set, scans, edited, ref pairs, ref whole, ref moments, ref folders) is string wrong)
                    return $"after {step + 1} scans, {target}: {wrong}" + string.Concat(did.Select(line => "\r\n      " + line));
            }
            return null;
        }

        /// <summary>What the location held at a time: each drive or folder as the last scan still recorded found it, its own or one around it.</summary>
        static Files At(List<(DateTime Time, string Target, Files Files)> scans, string target, DateTime time, bool any = false)
        {
            var state = new Files();
            if (ScanSet.IsSet(target) && Snapshots.List(target).Any(info => info.Taken == time)) return scans.Single(scan => scan.Time == time).Files;
            foreach (string part in ScanSet.Parts(target))
            {
                var recorded = new HashSet<DateTime>(new[] { First, Folder, Second }.Where(place => ScanSet.Contains(place, part)).SelectMany(Snapshots.List).Select(info => info.Taken));
                var last = scans.Last(scan => scan.Time <= time && (any || recorded.Contains(scan.Time)) && ScanSet.Parts(scan.Target).Any(place => ScanSet.Contains(place, part)));
                foreach (var file in last.Files.In(part)) state[file.Key] = file.Value;
            }
            return state;
        }

        static string Compare(FileTree tree, string scanned, string set, List<(DateTime Time, string Target, Files Files)> scans, Files now, ref int pairs, ref int whole, ref int moments, ref int folders)
        {
            foreach (string target in new[] { First, Folder, Second, set })
            {
                if (target == set ? scanned != set : !ScanSet.Parts(scanned).Any(place => ScanSet.Contains(place, target))) continue;
                int scope = target == set ? tree.Root : tree.FindByPath(target);
                var times = Snapshots.MomentsOf(tree, scope, target, default);
                moments += times.Count;
                foreach (var moment in times)
                    if (moment.Alloc != At(scans, target, moment.Time).Alloc(target)) return $"{target} had {At(scans, target, moment.Time).Alloc(target):N0} at {moment.Time}, not {moment.Alloc:N0}";
                // the record behind the chart: each folder at each time
                var newest = Snapshots.List(target).FirstOrDefault(info => info.Taken == scans.Last().Time);
                foreach (var current in newest != null && now.Count == scans.Last().Files.Count ? new[] { null, newest } : new Snapshots.Info[] { null })
                {
                    var known = current == null ? times : times.Where(moment => moment.Time != current.Taken).ToList();
                    var flow = Snapshots.FlowOf(tree, scope, target, known, current, default);
                    foreach (string folder in new[] { @"Q:", Folder, Folder + @"\deep", @"Q:\Other", @"R:", @"R:\Work" })
                    {
                        if (!ScanSet.Parts(target).Any(part => ScanSet.Contains(part, folder))) continue;
                        var sizes = flow.SizesOf(folder);
                        if (sizes.Length != known.Count + 1) return $"{target}: {sizes.Length} sizes for {known.Count} times and now";
                        for (int i = 0; i < sizes.Length; i++)
                        {
                            long had = (i == known.Count ? now : At(scans, target, known[i].Time)).Alloc(folder);
                            if (sizes[i] != had && (sizes[i] != 0 || had >= 1 << 20)) return $"{target}: the record has {sizes[i]:N0} for {folder} at {(i == known.Count ? "the end" : known[i].Time.ToString())}, not {had:N0}";
                        }
                        folders++;
                    }
                }
                for (int from = 0; from < times.Count; from++)
                    for (int to = from + 1; to <= times.Count; to++)
                    {
                        var end = to == times.Count ? (DateTime?)null : times[to].Time;
                        var found = Snapshots.Between(tree, scope, target, times[from].Time, end, null, default);
                        var then = At(scans, target, found.FilesSince ?? times[from].Time, any: found.FilesSince != null);
                        var later = end == null ? now : At(scans, target, end.Value);
                        pairs++;
                        if (found.FilesSince == null) whole++;
                        else if (target == set) continue;   // (its members are known since different times)
                        string which = $"{target} from {times[from].Time} to {(end == null ? "now" : end.ToString())}";
                        var listed = found.Changes.Where(change => !change.Folder).ToDictionary(change => change.Path, StringComparer.OrdinalIgnoreCase);
                        foreach (string path in then.In(target).Concat(later.In(target)).Select(file => file.Key).Concat(listed.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
                        {
                            bool before = then.TryGetValue(path, out var a), after = later.TryGetValue(path, out var b);
                            bool differs = before != after || a.Size != b.Size || a.Modified != b.Modified;
                            if (!listed.TryGetValue(path, out var change))
                            {
                                if (differs) return $"{which}: {path} is missing";
                                continue;
                            }
                            // (one that was changed and changed back in between may be told of)
                            if (change.Before != before || change.After != after || change.ThenSize != a.Size || change.NowSize != b.Size || change.Then != a.Alloc || change.Now != b.Alloc)
                                return $"{which}: {path} is {change.ThenSize} to {change.NowSize}, not {a.Size} to {b.Size}";
                        }
                        if (found.FilesSince != null) continue;
                        if (found.Then != then.Alloc(target) || found.Now != later.Alloc(target)) return $"{which}: {found.Then:N0} to {found.Now:N0}, not {then.Alloc(target):N0} to {later.Alloc(target):N0}";
                        foreach (var folder in found.Changes.Where(change => change.Folder))
                            if (folder.Then != then.Alloc(folder.Path) || folder.Now != later.Alloc(folder.Path)) return $"{which}: the folder {folder.Path} is {folder.Then:N0} to {folder.Now:N0}";
                    }
            }
            return null;
        }

        static FileTree Again(FileTree tree)
        {
            string file = Path.Combine(Environment.GetEnvironmentVariable("SPACETIDE_DATA"), "again.scan");
            ScanCache.SaveFile(tree, file);
            return ScanCache.Load(file, 0).FullIndex;
        }

        /// <summary>What was deleted in SpaceTide is known to the history when it was closed before the next scan.</summary>
        static void OpenedAgain(Action<bool, string> check)
        {
            var files = new Files { [First + "stays.bin"] = new Kept { Size = 9000, Modified = 1 }, [Folder + @"\gone.bin"] = new Kept { Size = 90_000, Modified = 1 }, [Folder + @"\small.bin"] = new Kept { Size = 90_000, Modified = 1 } };
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            var tree = Scan(files, First, time);
            Snapshots.Save(tree, time, true, new Snapshots.Earlier(new FileTree[0]));
            tree.Remove(tree.FindByPath(Folder + @"\gone.bin"));
            tree.AdjustFile(tree.FindByPath(Folder + @"\small.bin"), 90_000, 4096);
            string Said(FileTree now, DateTime from) => string.Join(", ", Snapshots.Between(now, now.Root, First, from, null, null, default).Changes.Where(change => !change.Folder)
                .Select(change => FileTree.NameIn(change.Path) + " " + change.Then + " to " + change.Now).OrderBy(text => text, StringComparer.Ordinal));
            string before = Said(tree, time);
            tree = Again(tree);
            string after = Said(tree, time);
            check(before == "gone.bin 90112 to 0, small.bin 90112 to 4096" && after == before, "what was deleted in SpaceTide is listed as well after it was closed and opened again (" + before + "; " + after + ")");
            files.Remove(Folder + @"\gone.bin");
            var next = Scan(files, First, time.AddHours(1));
            Snapshots.Save(next, next.ScannedAt, true, new Snapshots.Earlier(new[] { tree }));
            string later = Said(next, time);
            check(later == "gone.bin 90112 to 0", "and the next scan has it in the history (" + later + ")");

            // A check that finds nothing new records it too. The saved scan must not say it a second time then.
            (tree.JournalId, tree.JournalUsn) = (1, 100);
            ScanCache.Save(tree);
            Snapshots.Save(tree, time.AddHours(2), true, new Snapshots.Earlier(new[] { next }));
            (tree.ScannedAt, tree.JournalUsn) = (time.AddHours(2), 200);
            ScanCache.Save(tree);
            var opened = ScanCache.Load(ScanCache.FileFor(First), 0).FullIndex;
            check(opened.Edits.Length == 0 && opened.ScannedAt == time.AddHours(2) && opened.RecordedAt == time.AddHours(2) && opened.JournalUsn == 200, "what a check has recorded is not told again by the saved scan (" + opened.Edits.Length + ")");
        }

        /// <summary>The history of one drive is deleted, and that of the set it was scanned with stays whole.</summary>
        static void DeletedMember(Action<bool, string> check)
        {
            var files = new Files { [First + "a.bin"] = new Kept { Size = 9000, Modified = 1 }, [Second + "b.bin"] = new Kept { Size = 9000, Modified = 1 } };
            string set = ScanSet.Canonical(new[] { First, Second });
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            FileTree last = null;
            for (int i = 0; i < 3; i++)
            {
                files[First + "new" + i] = new Kept { Size = 100_000, Modified = i };
                var tree = Scan(files, set, time.AddHours(i));
                Snapshots.Save(tree, tree.ScannedAt, true, new Snapshots.Earlier(new[] { last }));
                last = tree;
            }
            string Told() => Snapshots.Between(last, last.Root, set, time, null, null, default) is var found && found.FilesSince != null ? "since " + found.FilesSince :
                string.Join(" ", found.Changes.Where(change => !change.Folder).Select(change => change.Path).OrderBy(name => name, StringComparer.Ordinal));
            string before = Told();
            int deleted = Snapshots.DeleteDrive(First);
            Snapshots.ApplyRetention();
            string after = Told();
            check(deleted == 3 && Snapshots.List(First).Count == 0 && Snapshots.Drives().Count == 2 && before == @"Q:\new1 Q:\new2" && after == before,
                "the history of a set still knows its files when that of one of its drives was deleted (" + before + "; " + after + ")");
            Snapshots.DeleteDrive(set);
            check(!Directory.Exists(Snapshots.DirFor(First)) && !Directory.Exists(Snapshots.DirFor(set)) && Snapshots.List(Second).Count == 3, "what was kept for the set goes with it, and the other drive keeps its own");
            Snapshots.DeleteAll();
            check(Snapshots.TotalBytes(out int left) == 0 && left == 0, "nothing of a history is left when all of it is deleted");
        }

        /// <summary>A file of 28 KB put into a folder is found by a check of the drive, and on the page of the folder too.</summary>
        static void SmallFile(Action<bool, string> check)
        {
            var files = new Files { [Folder + @"\old.bin"] = new Kept { Size = 50 << 20, Modified = 1 }, [First + "other.bin"] = new Kept { Size = 900 << 20, Modified = 1 } };
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            var before = Scan(files, First, time);
            Snapshots.Save(before, time, true, new Snapshots.Earlier(new FileTree[0]));
            files[Folder + @"\note.txt"] = new Kept { Size = 28 << 10, Modified = 2 };
            var after = Scan(files, First, time.AddMinutes(5));
            Snapshots.Save(after, after.ScannedAt, true, new Snapshots.Earlier(new[] { before }));
            int scope = after.FindByPath(Folder);
            var times = Snapshots.MomentsOf(after, scope, Folder, default);
            var found = times.Count == 1 ? Snapshots.Between(after, scope, Folder, times[0].Time, null, null, default) : null;
            check(found?.Changes.Count == 1 && found.Changes[0] is { IsNew: true, Folder: false, Delta: 28 << 10 } change && change.Path == Folder + @"\note.txt" && change.When == after.ScannedAt,
                "a new file of 28 KB is listed by its name, also for a folder of which only the drive was scanned");
            check(Snapshots.List(Folder).Count == 0, "and the folder needs no recorded scans of its own for that");
            string In(DateTime one) => one.ToUniversalTime().ToString("yyyyMMdd-HHmmssfffffff", System.Globalization.CultureInfo.InvariantCulture);
            var steps = Directory.GetFiles(Snapshots.DirFor(First), "*.changes");
            check(steps.Length == 1 && Path.GetFileName(steps[0]).StartsWith(In(after.ScannedAt) + "_" + In(time) + "_", StringComparison.Ordinal),
                "what changed is kept by times that are the same in every time zone, as those of the scans are");
        }

        /// <summary>A scan of a set that was stopped: one drive was read again, the other is as it was before.</summary>
        static void StoppedSet(Action<bool, string> check)
        {
            string set = ScanSet.Canonical(new[] { First, Second });
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            var files = new Files { [First + "a.bin"] = new Kept { Size = 9000, Modified = 1 }, [Second + "b.bin"] = new Kept { Size = 9000, Modified = 1 } };
            FileTree Next(int hour, FileTree before)
            {
                var tree = Scan(files, set, time.AddHours(hour));
                Snapshots.Save(tree, tree.ScannedAt, true, new Snapshots.Earlier(new[] { before }));
                return tree;
            }
            var first = Next(0, null);
            files[First + "a1"] = files[Second + "b1"] = new Kept { Size = 100, Modified = 2 };
            var second = Next(1, first);

            files[First + "a2"] = new Kept { Size = 100, Modified = 3 };
            var stopped = Scan(files, set, second.ScannedAt);
            stopped.PartTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { [First] = time.AddHours(2), [Second] = second.ScannedAt };
            stopped.StoppedParts = new[] { Second };
            Snapshots.SavePart(stopped, stopped.FindByPath(First), First, time.AddHours(2), new Snapshots.Earlier(new[] { second }));
            int Recorded() => Snapshots.List(set).Single(info => info.Taken == second.ScannedAt).Files;
            int before = Recorded();
            Snapshots.Save(stopped, stopped.ScannedAt, includeParts: false, new Snapshots.Earlier(new[] { second }));
            check(before == 4 && Recorded() == before, $"what is recorded of the scan before a stopped one stays as it was ({before} files, then {Recorded()})");
            string Files(FileTree tree, DateTime from) => string.Join(" ", Snapshots.Between(tree, tree.Root, set, from, null, null, default) is var found && found.FilesSince != null ? new[] { "since " + found.FilesSince } :
                found.Changes.Where(change => !change.Folder).Select(change => change.Path + (change.IsNew ? "+" : change.IsGone ? "-" : "")).OrderBy(name => name, StringComparer.Ordinal).ToArray());
            check(Files(stopped, time) == @"Q:\a1+ Q:\a2+ R:\b1+", "a stopped scan of a set tells what is new on the drive it read, and of the other what was known (" + Files(stopped, time) + ")");

            files[Second + "b2"] = new Kept { Size = 100, Modified = 4 };
            files.Remove(First + "a1");
            var last = Next(3, stopped);
            check(Files(last, time) == @"Q:\a2+ R:\b1+ R:\b2+" && Files(last, second.ScannedAt) == @"Q:\a1- Q:\a2+ R:\b2+",
                "the scan after it goes on from both, each since it was last read (" + Files(last, time) + "; " + Files(last, second.ScannedAt) + ")");
        }

        /// <summary>A scan of a set deleted from its history does not come back through the drives that were recorded with it.</summary>
        /// <summary>The course of a whole scan's size: which earlier scan it is told from, and when its drive would be full.</summary>
        static void Trends(Action<bool, string> check)
        {
            const string place = @"V:\";
            var files = new Files { [place + "a.bin"] = new Kept { Size = 9000, Modified = 1 } };
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            FileTree last = null;
            FileTree At(int day, long used)
            {
                files[place + "b" + day] = new Kept { Size = 100_000, Modified = day };
                var tree = Scan(files, place, time.AddDays(day));
                (tree.VolumeRoot, tree.VolumeTotalBytes, tree.VolumeFreeBytes) = (place, 1000L << 30, (1000L << 30) - used);
                Snapshots.Save(tree, tree.ScannedAt, true, new Snapshots.Earlier(last == null ? new FileTree[0] : new[] { last }));
                return last = tree;
            }
            check(Snapshots.TrendOf(At(0, 500L << 30), 30, default) == null, "a first scan has no course");
            check(Snapshots.TrendOf(At(1, 510L << 30), 30, default) == null, "nor has one a day later");
            var week = Snapshots.TrendOf(At(14, 540L << 30), 30, default);
            check(week?.Days == 14 && week.Change == 40L << 30 && week.Sizes.Length == 3 && Math.Abs(week.WeeksLeft - 460 / 20.0) < 0.01, $"two weeks tell the way since the first scan: {week?.Change >> 30} GB in {week?.Days} days, full in {week?.WeeksLeft:N1} weeks");
            var month = Snapshots.TrendOf(At(40, 560L << 30), 30, default);
            check(month?.Days == 39 && month.Change == 50L << 30, $"later it is told from the last scan at least a month older: {month?.Days} days");
            check(double.IsInfinity(Snapshots.TrendOf(At(50, 480L << 30), 30, default).WeeksLeft), "a drive that does not grow is never full");
        }

        static void DeletedSetScan(Action<bool, string> check)
        {
            var files = new Files { [First + "a.bin"] = new Kept { Size = 9000, Modified = 1 }, [Second + "b.bin"] = new Kept { Size = 9000, Modified = 1 } };
            string set = ScanSet.Canonical(new[] { First, Second });
            var time = new DateTime(2026, 5, 1, 8, 0, 0);
            FileTree last = null;
            for (int i = 0; i < 4; i++)
            {
                files[First + "new" + i] = new Kept { Size = 100_000, Modified = i };
                var tree = Scan(files, set, time.AddHours(i));
                Snapshots.Save(tree, tree.ScannedAt, true, new Snapshots.Earlier(new[] { last }));
                last = tree;
            }
            Snapshots.Delete(Snapshots.List(set).Where(info => info.Taken == time.AddHours(1)).ToList());
            var times = Snapshots.MomentsOf(last, last.Root, set, default).ConvertAll(moment => moment.Time);
            var found = Snapshots.Between(last, last.Root, set, times[0], null, null, default);
            check(times.SequenceEqual(new[] { time, time.AddHours(2) }) && found.FilesSince == null && found.Changes.Count(change => change.IsNew && !change.Folder) == 3,
                "a scan of a set that was deleted stays deleted, and what changed around it is still known");
            files[Second + "alone"] = new Kept { Size = 100_000, Modified = 9 };
            var drive = Scan(files, Second, time.AddHours(5));
            Snapshots.Save(drive, drive.ScannedAt, true, new Snapshots.Earlier(new[] { last }));
            var again = Scan(files, set, time.AddHours(6));
            Snapshots.Save(again, again.ScannedAt, true, new Snapshots.Earlier(new[] { last, drive }));
            times = Snapshots.MomentsOf(again, again.Root, set, default).ConvertAll(moment => moment.Time);
            check(times.Contains(time.AddHours(5)) && Snapshots.Between(again, again.Root, set, time.AddHours(3), time.AddHours(5), null, default).Changes.Single(change => !change.Folder).Path == Second + "alone",
                "a check of one drive of a set is a time the set can be compared at");

            // the set on screen has a drive as it was before that was scanned by itself: compared since then, nothing is known to have changed on it
            var shown = Scan(files, set, time.AddHours(3));
            shown.PartTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { [First] = time.AddHours(6), [Second] = time.AddHours(3) };
            var since = Snapshots.Between(shown, shown.Root, set, time.AddHours(5), null, null, default);
            check(!since.Changes.Any(change => change.Path.StartsWith(Second, StringComparison.OrdinalIgnoreCase)), "a drive that was scanned by itself since the set can be compared from that time");
        }
    }
}
