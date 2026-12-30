using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// The record the schedule keeps of a drive over time: every change between its scans reaches the page Disk changes, also when
    /// something else is on screen while they run, no drive is read twice, and each drive of a set can be said to fill up.
    /// </summary>
    static class ScheduleRecordFixtures
    {
        static FileTree Scan(string target) =>
            ScanEngine.Scan(new ScanOptions { Path = target, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);

        static void Write(string path, int bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, new byte[bytes]);
        }

        /// <summary>The files a scan has, each with its size: two scans of the same state have the same.</summary>
        static string Files(FileTree tree) => string.Join("|", Enumerable.Range(0, tree.Count).Where(id => tree.IsAlive(id) && !tree.IsDir(id))
            .Select(id => tree.GetPath(id) + "=" + tree.Size[id]).OrderBy(name => name, StringComparer.OrdinalIgnoreCase));

        static string Told(FileTree tree, DateTime from)
        {
            var found = Snapshots.Between(tree, tree.Root, tree.Target, from, null, null, default);
            return string.Join(" ", found.Changes.Where(change => !change.Folder)
                .Select(change => Path.GetFileName(change.Path) + (change.IsNew ? "+" : change.IsGone ? "-" : change.Now > change.Then ? ">" : "<")).OrderBy(name => name, StringComparer.Ordinal));
        }

        internal static void Run(string dir, Action<bool, string> check)
        {
            Warnings(check);
            check(Snapshots.Earlier.RoomToOpen(120L << 20, 1L << 30) && !Snapshots.Earlier.RoomToOpen(400L << 20, 1L << 30) && Snapshots.Earlier.RoomToOpen(10L << 20, 0),
                "on a PC with 1 GB left a drive of millions of files is still compared file by file");
            var settings = Settings.Current;
            var (schedule, since, all, selected, last, sets, with) = (settings.Schedule, settings.ScheduleSince, settings.ScheduleAllDrives, settings.ScheduleSelected, settings.LastScan, settings.ScanSets.ToList(), settings.ScanWith);
            bool enabled = Snapshots.Enabled;
            try
            {
                ScanCache.DeleteAll();
                Snapshots.DeleteAll();
                Snapshots.Enabled = true;
                settings.ScanSets.Clear();
                settings.ScanWith = ScanMethod.Enumerate;
                NoDriveTwice(Path.Combine(dir, "twice"), check);
                ScanCache.DeleteAll();
                Snapshots.DeleteAll();
                WhileSomethingElseIsShown(Path.Combine(dir, "record"), check);
                ScanCache.DeleteAll();
                Snapshots.DeleteAll();
                FromAnOlderSavedScan(Path.Combine(dir, "older"), check);
            }
            finally
            {
                (settings.Schedule, settings.ScheduleSince, settings.ScheduleAllDrives, settings.ScheduleSelected, settings.LastScan, settings.ScanWith) = (schedule, since, all, selected, last, with);
                settings.ScanSets.Clear();
                settings.ScanSets.AddRange(sets);
                ScanCache.DeleteAll();
                Snapshots.DeleteAll();
                Snapshots.Enabled = enabled;
            }
        }

        static void Warnings(Action<bool, string> check)
        {
            const long gb = 1L << 30;
            var day = TimeSpan.FromHours(24);
            SpaceAlert.Item Drive(string root, long used, bool disk = true) => new SpaceAlert.Item { Root = root, Id = "volume " + root[0], Name = "Data (" + root.TrimEnd('\\') + ")", Disk = disk, Free = (500 - used) * gb, Total = 500 * gb };
            // (E: has been almost full for long, and it was said)
            Settings With(int growth, int percent = 10)
            {
                var settings = new Settings { AlertGB = growth, LowSpacePercent = percent, AlertsBegan = true };
                settings.AlertsTold["volume E"] = 1;
                return settings;
            }
            string Told(Settings settings, long before, long now, string together, params SpaceAlert.Item[] places) => string.Join(" | ",
                BackgroundTasks.News(settings, places.ToList(), "target", together, before * gb, now * gb, day).Select(item => (item.Root == null ? "" : item.Root + " " + Format.Bytes(item.Free) + (item.Grew == null ? "" : " ")) + item.Grew));
            var filling = new[] { Drive(@"C:\", 452), Drive(@"D:\", 104), Drive(@"E:\", 470) };
            var quiet = With(0);
            string low = Told(quiet, 900, 902, "This PC", filling);
            check(low == @"C:\ 48.0 GB" && Told(quiet, 902, 904, "This PC", filling) == "", "drives scanned together: the one that fills up is told of, once, and no other (" + low + ")");
            string both = Told(With(5), 900, 920, "This PC", filling);
            check(both == @"C:\ 48.0 GB | This PC grew by 20.0 GB in 24 hours.", "... beside what all of them grew by (" + both + ")");
            check(Told(With(5), 0, 920, "This PC", filling) == @"C:\ 48.0 GB", "... also when a drive was missing and nothing can be said about the growth");
            check(Told(With(0, percent: 5), 900, 902, "This PC", Drive(@"C:\", 451)) == "" && Told(With(0), 900, 902, "This PC") == "",
                "a drive above the chosen limit and a set without figures are not worth a word");
            string one = Told(With(5), 440, 452, null, Drive(@"C:\", 452));
            check(one == @"C:\ 48.0 GB Data (C:) grew by 12.0 GB in 24 hours." && Told(With(5), 92, 104, null, Drive(@"D:\", 104)) == @"D:\ 396 GB Data (D:) grew by 12.0 GB in 24 hours." && Told(With(5), 101, 104, null, Drive(@"D:\", 104)) == "",
                "a drive of its own is told of by its name, with what it grew by (" + one + ")");
            var chosen = With(5);
            chosen.WatchSpaceOf("volume C", disk: true, on: false, "Data (C:)");
            check(Told(chosen, 440, 452, null, Drive(@"C:\", 452)) == "", "one whose box was cleared is told of for nothing");
            var fresh = With(0);
            fresh.AlertsBegan = false;
            check(Told(fresh, 900, 902, "This PC", filling) == "" && fresh.AlertsTold.Count == 2, "before the first look at the drives it is only remembered which are almost full");

            // a stick is watched where it is scanned by the schedule or its box was ticked
            var settings = new Settings { AlertsBegan = true };
            bool Watched(string id, bool disk) => settings.WatchedSpace()(id, disk);
            bool unasked = Watched("disk", true) && !Watched("stick", false);
            settings.Schedule = ScanSchedule.Parse("every 6");
            settings.ScheduleSelected = true;
            settings.ScheduleVolumes['S'] = "stick";
            bool scheduled = Watched("stick", false) && !Watched("other stick", false);
            settings.WatchSpaceOf("stick", disk: false, on: false, "Stick (S:)");
            bool cleared = !Watched("stick", false) && settings.AlertDrives.Count == 1;
            settings.WatchSpaceOf("stick", disk: false, on: true, "Stick (S:)");
            check(unasked && scheduled && cleared && Watched("stick", false) && settings.AlertDrives.Count == 0, "disks are watched, a stick only with the schedule, and each as its box says; a box that says what is so anyway is not kept");
        }

        static void NoDriveTwice(string dir, Action<bool, string> check)
        {
            var settings = Settings.Current;
            var drives = ScanSet.LocalDrives();
            Write(Path.Combine(dir, "one", "a.bin"), 5000);
            var folder = Scan(Path.Combine(dir, "one"));
            // a scan of drives without reading them: small folders under their names
            FileTree Of(IEnumerable<string> roots)
            {
                var parts = roots.Select(root => (folder, folder.Root, root)).ToList();
                var set = FileTree.Combine(parts, ScanSet.Canonical(roots), SizeMetric.OnDisk, 30);
                set.ScannedAt = DateTime.Now;
                return set;
            }
            var some = drives.Take(Math.Max(2, drives.Count - 1)).Select(drive => drive.Root).ToArray();
            if (some.Length < 2) some = new[] { drives[0].Root, @"Q:\" };
            var shown = Of(some);
            ScanCache.Save(shown);
            settings.LastScan = shown.Target;
            settings.Schedule = new ScanSchedule { Kind = ScheduleKind.Daily, Minute = 120 };
            settings.ScheduleSelected = false;
            settings.ScheduleAllDrives = true;
            var watched = BackgroundTasks.Watched();
            var read = watched.SelectMany(info => ScanSet.Parts(info.Target)).ToList();
            check(read.Count == read.Distinct(StringComparer.OrdinalIgnoreCase).Count() && drives.All(drive => read.Contains(drive.Root, StringComparer.OrdinalIgnoreCase)),
                $"\"Include all drives\" with {some.Length} drives on screen together reads each of the {drives.Count} drives once, the others too ({read.Count} drives to read)");
            settings.ScheduleAllDrives = false;

            const long gb = 1L << 30;
            shown.DriveSpace = some.ToDictionary(root => shown.FindByPath(root), root => (1000 * gb, 50 * gb));
            shown.MissingParts = new[] { some[1] };
            var filling = BackgroundTasks.DrivesIn(shown, root => 900 * gb);
            check(filling.Count == some.Length - 1 && filling.All(drive => drive.Drive != some[1] && drive.Before == 900 * gb && drive.Now == 950 * gb && drive.Total == 1000 * gb) && BackgroundTasks.DrivesIn(folder, root => 0) == null,
                "each drive of a set is compared with what it held before, but none that was not there");
        }

        /// <summary>A frequent schedule does not write the saved scan at every check: the next ones are compared with one that is older
        /// than the last that is recorded.</summary>
        static void FromAnOlderSavedScan(string dir, Action<bool, string> check)
        {
            string File(string name) => Path.Combine(dir, name);
            Write(File("stays.txt"), 7_000);
            Write(File("grows.log"), 20_000);
            Write(File("same.db"), 40_000);
            Write(File("goes.iso"), 300_000);
            var first = Scan(dir);
            Snapshots.TrySave(first);
            ScanCache.Save(first);
            FileTree Checked()
            {
                Thread.Sleep(1100);   // (the history knows its scans by the second)
                var tree = Scan(dir);
                Snapshots.TrySave(tree, ScanCache.LoadComplete(dir, SizeMetric.OnDisk, 30));
                return tree;
            }
            string Between(FileTree now, DateTime from, DateTime to) => string.Join(" ", Snapshots.Between(now, now.Root, now.Target, from, to, null, default).Changes.Where(change => !change.Folder)
                .Select(change => Path.GetFileName(change.Path) + (change.IsNew ? "+" : change.IsGone ? "-" : change.Now > change.Then ? ">" : change.Now < change.Then ? "<" : "=")).OrderBy(name => name, StringComparer.Ordinal));
            Write(File("grows.log"), 60_000);
            Write(File("comes.tmp"), 90_000);
            Write(File("same.db"), 40_000);
            var second = Checked();
            Write(File("grows.log"), 100_000);
            System.IO.File.Delete(File("goes.iso"));
            var third = Checked();
            var fourth = Checked();   // nothing new
            System.IO.File.Delete(File("comes.tmp"));
            Write(File("grows.log"), 20_000);
            var fifth = Checked();
            string one = Between(fifth, first.ScannedAt, second.ScannedAt), two = Between(fifth, second.ScannedAt, third.ScannedAt),
                three = Between(fifth, third.ScannedAt, fourth.ScannedAt), four = Between(fifth, fourth.ScannedAt, fifth.ScannedAt), all = Between(fifth, first.ScannedAt, fifth.ScannedAt);
            check(one.Contains("comes.tmp+") && one.Contains("grows.log>") && !one.Contains("goes.iso"), "checks from an older saved scan: the first one records what is new (" + one + ")");
            check(two == "goes.iso- grows.log>", "... the second only what happened since the first (" + two + ")");
            check(three == "", "... one that found nothing new records nothing again (" + three + ")");
            check(four == "comes.tmp- grows.log<", "... and one after which all is as it was in the saved scan tells how it came back (" + four + ")");
            check(all.Contains("goes.iso-") && !all.Contains("comes.tmp") && !all.Contains("stays.txt") && !all.Contains("grows.log>"), "... together they tell what is different from the start (" + all + ")");
            var steps = Snapshots.StepsOf(dir).OrderBy(step => step.To).ToList();
            check(steps.Count == 4 && Enumerable.Range(1, 3).All(i => steps[i].From == steps[i - 1].To), "... each step goes on from the one before (" + steps.Count + " steps)");

            // ---- the scan the saved one stands at is deleted, by hand or because older ones are thinned out
            Snapshots.Delete(Snapshots.List(dir).Where(scan => scan.Taken == first.ScannedAt || scan.Taken == third.ScannedAt));
            Write(File("late.txt"), 5_000);
            var sixth = Checked();
            steps = Snapshots.StepsOf(dir).OrderBy(step => step.To).ToList();
            string rest = Between(sixth, second.ScannedAt, sixth.ScannedAt), late = Between(sixth, fifth.ScannedAt, sixth.ScannedAt);
            check(steps.Count == 4 && Enumerable.Range(1, 3).All(i => steps[i].From == steps[i - 1].To) && late == "late.txt+" && rest.Contains("late.txt+") && rest.Contains("goes.iso-"),
                "without that scan the lists of changed files still lead from one to the next (" + steps.Count + " steps, " + late + " / " + rest + ")");

            // ---- the joined list cannot be written, as on a full drive: what it was to be made of stays
            var before = steps.Select(step => step.File).ToList();
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(before[0]), Path.GetFileName(steps[2].File).Split('_')[0] + "_" + Path.GetFileName(steps[1].File).Split('_')[1] + "_" +
                Path.GetFileName(steps[1].File).Split('_')[2] + ".tmp"));
            Snapshots.Delete(Snapshots.List(dir).Where(scan => scan.Taken == steps[1].To));
            check(before.All(System.IO.File.Exists), "a list that could not be joined leaves the two it was to be made of");

            // ---- one of the lists is damaged: later checks are recorded all the same
            System.IO.File.WriteAllBytes(steps[0].File, System.IO.File.ReadAllBytes(steps[0].File).Take(40).ToArray());
            Write(File("later.txt"), 5_000);
            var seventh = Checked();
            check(Snapshots.StepsOf(dir).Any(step => step.To == seventh.ScannedAt), "a damaged list keeps no later check from recording its files");
        }

        static void WhileSomethingElseIsShown(string dir, Action<bool, string> check)
        {
            string a = Path.Combine(dir, "a"), b = Path.Combine(dir, "b"), inA = Path.Combine(a, "in");
            Write(Path.Combine(inA, "grows.log"), 20_000);
            Write(Path.Combine(inA, "shrinks.db"), 90_000);
            Write(Path.Combine(a, "goes.iso"), 300_000);
            Write(Path.Combine(a, "stays.txt"), 7_000);
            Write(Path.Combine(b, "other.bin"), 50_000);
            string set = ScanSet.Canonical(new[] { a, b });
            FileTree Shown(string target)
            {
                var tree = Scan(target);
                Snapshots.TrySave(tree);
                ScanCache.Save(tree);
                return tree;
            }
            void Scheduled(string target) => BackgroundTasks.CheckWithoutWindow(ScanCache.Find(target) ?? new ScanCache.Info { RootPath = target, VolumeRoot = target }, CancellationToken.None, lowPriority: false, scheduled: true);

            // ---- a set is on screen, one of its places is on the schedule and was never scanned by itself
            var shown = Shown(set);
            var first = shown.ScannedAt;
            check(Snapshots.NewerThan(shown, set) == null && ScanEngine.FromNewerScans(shown) == null, "what was scanned last has no newer scan to take in");
            Thread.Sleep(20);
            Write(Path.Combine(inA, "grows.log"), 60_000);
            Write(Path.Combine(inA, "shrinks.db"), 10_000);
            Write(Path.Combine(a, "new", "added.jpg"), 28_000);
            File.Delete(Path.Combine(a, "goes.iso"));
            Write(Path.Combine(b, "other.bin"), 80_000);   // (b is not on the schedule: it stays as it was seen)
            Scheduled(a);
            const string changed = "added.jpg+ goes.iso- grows.log> shrinks.db<";
            check(Snapshots.NewerThan(shown, set) != null, "a scheduled scan of one place is seen from the set that is on screen");
            var taken = ScanEngine.FromNewerScans(shown);
            check(taken != null && Files(taken) == Files(Scan(a)) + "|" + Path.Combine(b, "other.bin") + "=50000",
                "what it found is put in, and the place that is not on the schedule was not read");
            if (taken == null) return;
            string told = Told(taken, first);
            check(told == changed, "Disk changes lists every file of it: " + told);
            check(taken.HistoryTime(b) == first && taken.HistoryTime(a) == Snapshots.List(a)[0].Taken && taken.ScannedAt == taken.HistoryTime(a) && Snapshots.NewerThan(taken, set) == null &&
                  Snapshots.MomentsOf(taken, taken.Root, set, default).Count == 1,
                "each place keeps the time it was read at, and nothing newer is left");
            check(taken.ScannedOf(a) == taken.ScannedAt && taken.ScannedOf(b) == first && shown.ScannedOf(a) == shown.ScannedAt,
                "a place that was not read again does not count as scanned just now");
            var part = new IgnoredPaths(new[] { inA }).Apply(taken);
            check(part != taken && part.FindByPath(inA) < 0 && part.ScannedOf(a) == taken.ScannedAt && part.ScannedOf(b) == first, "nor with a folder that is ignored");

            // ---- saved and opened again, as after a restart
            ScanCache.Save(taken);
            var reopened = ScanCache.LoadComplete(set, SizeMetric.OnDisk, 30);
            check(reopened != null && reopened.HistoryTime(b) == first && reopened.HistoryTime(a) == taken.HistoryTime(a) && Files(reopened) == Files(taken) && Told(reopened, first) == changed,
                "saved and opened again it still knows when each place was read, and tells the same");

            // ---- two more scheduled scans, one of them with nothing new
            Thread.Sleep(20);
            Scheduled(a);
            Thread.Sleep(20);
            Write(Path.Combine(a, "second.txt"), 12_000);
            Scheduled(a);
            var later = reopened == null ? null : ScanEngine.FromNewerScans(reopened);
            check(later != null && Snapshots.MomentsOf(later, later.Root, set, default).Count == 3 && Told(later, first) == "added.jpg+ goes.iso- grows.log> second.txt+ shrinks.db<" &&
                  Told(later, taken.ScannedAt) == "second.txt+",
                "every scheduled scan is a time to compare with" + (later == null ? "" : $" ({Snapshots.MomentsOf(later, later.Root, set, default).Count} earlier; {Told(later, taken.ScannedAt)})"));

            // ---- F5 afterwards reads both and goes on from each
            Thread.Sleep(20);
            if (later != null) ScanCache.Save(later);
            var pressed = Shown(set);
            check(later != null && Told(pressed, later.ScannedAt) == "other.bin>" && Told(pressed, first) == "added.jpg+ goes.iso- grows.log> other.bin> second.txt+ shrinks.db<",
                "a refresh of the whole set then adds only what happened since each was read (" + (later == null ? "" : Told(pressed, later.ScannedAt)) + ")");

            // ---- a folder is on screen and the place around it is on the schedule
            var folder = Shown(inA);
            var before = folder.ScannedAt;
            Thread.Sleep(20);
            Write(Path.Combine(inA, "late.zip"), 33_000);
            Write(Path.Combine(inA, "grows.log"), 75_000);
            Scheduled(a);
            var inside = ScanEngine.FromNewerScans(folder);
            check(inside != null && !inside.IsSet && string.Equals(inside.Target, inA, StringComparison.OrdinalIgnoreCase) && Files(inside) == Files(Scan(inA)) && Told(inside, before) == "grows.log> late.zip+",
                "a folder on screen is brought up to date from a scheduled scan of the drive it is on (" + (inside == null ? "nothing" : Told(inside, before)) + ")");

            // ---- what was deleted in SpaceTide since is not brought back
            var edited = Scan(set);
            Snapshots.TrySave(edited);
            Thread.Sleep(20);
            Scheduled(a);
            edited.Remove(edited.FindByPath(Path.Combine(b, "other.bin")));
            check(ScanEngine.FromNewerScans(edited) == null, "a scan that SpaceTide deleted files from is left to its own refresh");

            // ---- the newer scan is one of several places as well
            string c = Path.Combine(dir, "c");
            Write(Path.Combine(c, "third.bin"), 40_000);
            var pair = Shown(set);
            Thread.Sleep(20);
            var other = Shown(ScanSet.Canonical(new[] { a, c }));
            var together = ScanEngine.FromNewerScans(pair);
            check(together != null && other.PartUsedBytes[a] > 0 && together.PartUsedBytes[a] == other.PartUsedBytes[a] && together.PartUsedBytes[b] == pair.PartUsedBytes[b],
                "how full a drive was is taken from a newer scan of several drives too" + (together == null ? "" : $" ({together.PartUsedBytes[a]:N0} of {other.PartUsedBytes[a]:N0})"));
        }
    }
}
