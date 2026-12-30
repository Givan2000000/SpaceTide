using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// The Rename list made from a scan: there at once and without a look at the disk, and what the scan could not know -
    /// a name taken since, a file gone, a folder moved - found before anything is renamed.
    /// </summary>
    static class RenameScanFixtures
    {
        static readonly Func<string, string> Free = _ => null;

        static Rule[] Rule(RuleKind kind, string text) => new[] { new Rule(kind) { Text = text } };

        static FileTree Scanned(string folder) =>
            ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate, KeepRefreshState = true }, new ScanProgress(), CancellationToken.None);

        static List<int> All(FileTree tree, Func<int, bool> which = null) =>
            tree.Descendants(tree.Root).Where(n => n != tree.Root && tree.IsAlive(n) && (which == null || which(n))).ToList();

        static RenameList From(FileTree tree, List<int> nodes, RenameList list = null) => (list ?? RenameList.Empty).AddScanned(tree, nodes, Free, Free, CancellationToken.None);

        static int Row(RenameList list, string path) => Enumerable.Range(0, list.Count).Single(i => string.Equals(list.PathOf(i), path, StringComparison.OrdinalIgnoreCase));

        // What the page does behind the list: ask for changes, read what has to be read, take over what differs.
        static int Checked(RenameList list, bool again = false)
        {
            list.AskChanges(again, CancellationToken.None);
            var found = list.Compare(list.Unsure(), Free, Free, CancellationToken.None);
            list.TakeOver(found, Free, Free, CancellationToken.None);
            return found.Count;
        }

        public static void Run(string dir, Action<bool, string> check)
        {
            MadeUp(check);
            string a = Path.Combine(dir, "A"), b = Path.Combine(dir, "B"), deep = Path.Combine(b, "Deep");
            Directory.CreateDirectory(a);
            Directory.CreateDirectory(deep);
            void Write(string folder, string name, string text) => File.WriteAllText(Path.Combine(folder, name), text);
            foreach (string name in new[] { "a1.txt", "a2.txt", "keep.txt" }) Write(a, name, name);
            Write(b, "b1.txt", "b1");
            Write(deep, "d1.txt", "d1");
            // (what was written just now is closed and on record before the scan begins)
            var tree = Scanned(dir);
            var nodes = All(tree, n => tree.GetName(n) != "keep.txt" && tree.Parent[n] != tree.Root);
            FolderListing.Listed = 0;
            var list = From(tree, nodes);
            int first = Row(list, Path.Combine(a, "a1.txt")), own = Row(list, deep);
            check(FolderListing.Listed == 0 && list.Count == 5 && list.Folders.Length == 3 &&
                  list.Size[first] == 6 && list.Modified[first] == File.GetLastWriteTimeUtc(Path.Combine(a, "a1.txt")).ToFileTimeUtc() && list.FileId[first] != 0 &&
                  list.IsDirectory(own) && list.Modified[own] == 0 && list.Folders[list.Folder[first]].Others.SetEquals(new[] { "keep.txt" }),
                "a list from a scan has names, sizes, dates, ids and the other names of each folder without reading the disk");
            var plan = RenamePlan.Make(list, Rule(RuleKind.Add, "New "), ClashMode.Skip);
            check(plan.Ready == 5 && plan.Pending == 0 && FolderListing.Listed == 0, "... and new names for all of it, still without the disk");
            bool journal = tree.JournalId != 0;
            check(!list.Confirm(plan, Free, Free, CancellationToken.None) && (journal ? FolderListing.Listed == 0 : FolderListing.Listed == 3) && list.Edits == 0,
                journal ? "before a run Windows' record of changes says that nothing happened: no folder is opened" : "before a run the folders are read where Windows keeps no record of changes");

            // when a file was made is not in a scan: a few are read for the example, the others wait until all are wanted
            var made = new[] { new Rule(RuleKind.Date) { Of = DateOf.Made, Text = "yyyy" } };
            string year = File.GetCreationTime(Path.Combine(a, "a1.txt")).ToString("yyyy");
            if (journal)
            {
                var preview = new RenamePlan.TagPreview { First = first, PageStart = first, SampleSize = 1 };
                var some = RenamePlan.Make(list, made, ClashMode.Skip, CancellationToken.None, null, preview);
                check(some.NewName[first]?.Contains(year) == true && some.Pending > 0 && !some.CanApply && FolderListing.Listed == 1,
                    "a rule that asks when files were made reads the folder of the example only, and the others are still to check");
            }
            var all = RenamePlan.Make(list, made, ClashMode.Skip);
            check(all.Pending == 0 && all.NewName.Count(n => n?.Contains(year) == true) == 5, "... and all of them once all names are wanted");

            // Even on a drive with a journal, exercise a second confirmation without one.
            var withoutJournal = Scanned(dir);
            withoutJournal.JournalId = 0;
            int folderA = withoutJournal.FindByPath(a);
            var plain = From(withoutJournal, All(withoutJournal, n => withoutJournal.Parent[n] == folderA && withoutJournal.GetName(n) != "keep.txt"));
            var initial = RenamePlan.Make(plain, Rule(RuleKind.Add, "New "), ClashMode.Skip);
            check(initial.Ready == 2 && !plain.Confirm(initial, Free, Free, CancellationToken.None),
                "without a journal the first confirmation finds both names free");

            // a name taken after the scan
            Write(a, "New a1.txt", "came later");
            check(plain.Confirm(initial, Free, Free, CancellationToken.None) && plain.Edits != initial.Edits &&
                RenamePlan.Make(plain, Rule(RuleKind.Add, "New "), ClashMode.Skip).Ready == 1,
                "without a journal a second confirmation catches a new conflict after the first read");
            check(list.Confirm(plan, Free, Free, CancellationToken.None) && list.Edits == 1 && list.Edits != plan.Edits &&
                  list.Folders[list.Folder[first]].Others.SetEquals(new[] { "keep.txt", "New a1.txt" }),
                "a name taken after the scan is found before the run, and the plan made before is not the list's any more");
            var again = RenamePlan.Make(list, Rule(RuleKind.Add, "New "), ClashMode.Skip);
            check(again.State[first] == FileState.Taken && again.Ready == 4 && !list.Confirm(again, Free, Free, CancellationToken.None),
                "... the names worked out again leave it, and then nothing more is to be found");
            RenameRun.Apply(again, "Scan clash", new OrganizeRun.Progress(), CancellationToken.None);
            check(File.ReadAllText(Path.Combine(a, "New a1.txt")) == "came later" && File.ReadAllText(Path.Combine(a, "a1.txt")) == "a1.txt" && File.Exists(Path.Combine(a, "New a2.txt")),
                "... and the run renames the others and touches neither of the two");

            // a file gone, one changed, one new, and a folder moved with everything in it
            string c = Path.Combine(dir, "C"), inside = Path.Combine(c, "Inside");
            Directory.CreateDirectory(inside);
            foreach (string name in new[] { "c1.txt", "c2.txt", "c3.txt" }) Write(c, name, name);
            Write(inside, "i1.txt", "i1");
            tree = Scanned(c);
            list = From(tree, All(tree));
            File.Delete(Path.Combine(c, "c1.txt"));
            Write(c, "c2.txt", "longer than before");
            Write(c, "c4.txt", "new");
            check(Checked(list) == 1 && (list.Flags[Row(list, Path.Combine(c, "c1.txt"))] & FileFlags.Gone) != 0 && list.Size[Row(list, Path.Combine(c, "c2.txt"))] == 18 &&
                  list.Folders[list.Folder[Row(list, Path.Combine(c, "c3.txt"))]].Others.SetEquals(new[] { "c4.txt" }) && list.Count == 5 && list.Unsure().Count == 0,
                "what changed since the scan is found behind the list: gone, larger, and a new name that is taken");
            int folder = Row(list, inside);
            check(list.Modified[folder] == Directory.GetLastWriteTimeUtc(inside).ToFileTimeUtc() && list.Created[Row(list, Path.Combine(c, "c3.txt"))] > 0,
                "... and a folder that was read says when it and its files were made and changed");
            string row = Path.Combine(inside, "i1.txt");
            int i1 = Row(list, row);
            Directory.Move(c, c + " moved");
            Directory.CreateDirectory(c);
            check(Checked(list, again: true) > 0 && (list.Flags[i1] & FileFlags.Gone) != 0, "a folder moved away takes what is inside it along, though nothing happened in there");
            Directory.Delete(c);
            Directory.Move(c + " moved", c);
            check(Checked(list, again: true) > 0 && (list.Flags[i1] & FileFlags.Gone) == 0, "... and back in its place all of it is there again");

            // saved anew since the scan: another file, under the name that was chosen
            string saved = Path.Combine(dir, "Saved"), letter = Path.Combine(saved, "letter.txt");
            Directory.CreateDirectory(saved);
            Write(saved, "letter.txt", "first");
            tree = Scanned(saved);
            list = From(tree, All(tree));
            long before = list.FileId[0];
            File.Delete(letter);
            Write(saved, "letter.txt", "saved anew");
            check(Checked(list) == 1 && (list.Flags[0] & FileFlags.Gone) == 0 && list.Size[0] == 10 && list.FileId[0] != before, "a file saved anew since the scan is the one that was chosen, not gone");
            RenameRun.Apply(RenamePlan.Make(list, Rule(RuleKind.Add, "New "), ClashMode.Skip), "Scan saved", new OrganizeRun.Progress(), CancellationToken.None);
            check(File.ReadAllText(Path.Combine(saved, "New letter.txt")) == "saved anew", "... and gets its new name");

            // more from a scan into folders that are listed already
            tree = Scanned(c);
            var some2 = From(tree, All(tree, n => tree.GetName(n) == "c3.txt"));
            var more = From(tree, All(tree, n => !tree.IsDir(n)), some2);
            check(some2.Folders[0].Others.Count == 3 && more.Count == 4 && more.Folders.Length == 2 && more.Folders[0].Others.SetEquals(new[] { "Inside" }) && more.Unsure().Count == 2 && some2.Count == 1,
                "more of a listed folder joins its rows, none twice, and the list before is as it was");
            Reread(Path.Combine(dir, "Known"), check);
        }

        // A folder some scan knows, given by its path: what comes of it is what reading all of it gives.
        static void Reread(string dir, Action<bool, string> check)
        {
            string At(params string[] parts) => Path.Combine(dir, Path.Combine(parts));
            void Write(string text, params string[] parts)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(At(parts)));
                File.WriteAllText(At(parts), text);
            }
            for (int i = 0; i < 40; i++) Write("x", "Part " + i, "x.txt");
            foreach (string part in new[] { "Goes", "Moves", "Swaps" })
            {
                Write("1", part, "one.txt");
                Write("2", part, "Sub", "two.txt");
            }
            var tree = Scanned(dir);
            var untouched = RenameList.ReadChanged(tree, tree.Root, Free, CancellationToken.None);
            if (tree.JournalId == 0)
            {
                check(untouched == null, "without a record of changes a folder a scan knows is read whole");
                return;
            }
            check(untouched is var (same0, read0) && same0.Count == 47 && read0.Count == 0, "of a folder nothing happened in since the scan nothing is read");
            File.AppendAllText(At("Part 1", "x.txt"), "longer");
            Write("n", "Part 2", "new.txt");
            Write("n", "New", "Below", "new.txt");
            File.Delete(At("Part 3", "x.txt"));
            Directory.Delete(At("Goes"), true);
            Directory.Move(At("Moves"), At("Part 4", "Moved"));
            Directory.Move(At("Swaps"), At("Part 5", "Swapped"));
            Write("other", "Swaps", "Sub", "other.txt");       // (another folder under the old name, with a folder of the same name in it)
            FolderListing.Listed = 0;
            var now = RenameList.ReadChanged(tree, tree.Root, Free, CancellationToken.None);
            int listed = FolderListing.Listed;
            var whole = RenameList.ReadWhole(dir, true, Free, CancellationToken.None);
            var expected = whole.SelectMany(r => r.Entries.Where(e => !e.IsFolder).Select(e => Path.Combine(r.Path, e.Name) + "|" + e.Size + "|" + e.Modified)).OrderBy(x => x, StringComparer.Ordinal);
            var given = now == null ? Enumerable.Empty<string>() : now.Value.Read.SelectMany(r => r.Entries.Where(e => !e.IsFolder).Select(e => Path.Combine(r.Path, e.Name) + "|" + e.Size + "|" + e.Modified))
                .Concat(now.Value.Same.SelectMany(f => tree.Children(f).ToArray().Where(n => !tree.IsDir(n)).Select(n => tree.GetPath(n) + "|" + tree.Size[n] + "|" + tree.Modified[n]))).OrderBy(x => x, StringComparer.Ordinal);
            check(expected.SequenceEqual(given) && listed < whole.Count / 2, $"what changed since is read, and all together is what the disk holds ({listed} of {whole.Count} folders read)");
        }

        // Trees no disk has: a set put together from drives, names that differ in case only, and what is never renamed.
        static void MadeUp(Action<bool, string> check)
        {
            FileTree Drive(string root, long ids)
            {
                var b = new TreeBuilder(8, 128, trackFileIds: true);
                int top = b.AddNode(-1, root, NodeFlags.Directory);
                int one = b.AddNode(top, "one", NodeFlags.Directory), two = b.AddNode(top, "two", NodeFlags.Directory);
                b.AddNode(one, "a.txt", NodeFlags.None);
                b.AddNode(two, "b.txt", NodeFlags.None);
                b.AddNode(two, "c.txt", NodeFlags.None);
                for (int n = 0; n < b.Count; n++) b.FileId[n] = ids + n;
                var drive = FileTree.Build(b, top, root);
                drive.VolumeRoot = root;
                return drive;
            }
            FileTree x = Drive(@"X:\", 1000), y = Drive(@"Y:\", 5000);
            var set = FileTree.Combine(new[] { (x, x.Root, @"X:\"), (y, y.Root, @"Y:\") }, @"X:\|Y:\", SizeMetric.Logical, 30);
            var without = From(set, All(set, n => !set.Has(set.Parent[n], NodeFlags.Virtual)));
            set.RefreshDrives = new Dictionary<string, FileTree> { [@"X:\"] = x, [@"Y:\"] = y };
            set.RefreshDrivesVersion = set.Version;
            var with = From(set, All(set, n => !set.Has(set.Parent[n], NodeFlags.Virtual)));
            bool Right(FileTree drive) => Enumerable.Range(0, with.Count).Where(i => with.PathOf(i).StartsWith(drive.VolumeRoot)).All(i => with.FileId[i] == drive.IdentityOf(drive.FindByPath(with.PathOf(i))));
            check(without.Count == 10 && without.FileId.All(id => id == 0) && with.Count == 10 && with.FileId.All(id => id != 0) && Right(x) && Right(y),
                "from a scan of several drives each entry has the id its own drive gave it, while the set knows its drives");
            FileTree Again() => FileTree.Combine(new[] { (x, x.Root, @"X:\"), (y, y.Root, @"Y:\") }, @"X:\|Y:\", SizeMetric.Logical, 30);
            FileTree changed = Again(), next = Again();
            changed.RefreshDrives = new Dictionary<string, FileTree> { [@"Y:\"] = y };   // (not alike any more)
            next.KeepDrive(set, @"X:\");
            next.KeepDrive(changed, @"Y:\");
            next.RefreshDrivesVersion = next.Version;
            with = From(next, All(next, n => !next.Has(next.Parent[n], NodeFlags.Virtual)));
            check(Right(x) && Enumerable.Range(0, with.Count).All(i => with.PathOf(i).StartsWith(@"Y:\") == (with.FileId[i] == 0)),
                "no entry gets an id from a drive's tree that the set has gone on from");

            // a long list is asked itself whether it has an item, a short one by its paths: both have to say the same
            var some = From(set, All(set, n => !set.Has(set.Parent[n], NodeFlags.Virtual) && n % 3 != 0));
            ListedPaths names = new ListedPaths.Names(some), paths = ListedPaths.Of(Enumerable.Range(0, some.Count).Select(some.PathOf));
            var asked = All(set).Select(set.GetPath).SelectMany(path => new[] { path, path.ToUpperInvariant(), path + "x", path + @"\a.txt" }).ToList();
            check(some.Count > 0 && names.Count == paths.Count && asked.All(path => names.Has(path) == paths.Has(path) && names.HasIn(path) == paths.HasIn(path)) &&
                  names.In(set, CancellationToken.None).SequenceEqual(paths.In(set, CancellationToken.None)) && names.In(x, CancellationToken.None).SequenceEqual(paths.In(x, CancellationToken.None)),
                "a long list says of every path, folder and scan what a set of its paths says");

            var odd = new TreeBuilder(8, 128, trackFileIds: false);
            int root = odd.AddNode(-1, @"X:\", NodeFlags.Directory), twins = odd.AddNode(root, "twins", NodeFlags.Directory), kinds = odd.AddNode(root, "kinds", NodeFlags.Directory);
            odd.AddNode(twins, "A.txt", NodeFlags.None);
            odd.AddNode(twins, "a.txt", NodeFlags.None);
            foreach (var (name, flags) in new[] { ("plain.txt", NodeFlags.None), ("system.ini", NodeFlags.System), ("cloud.jpg", NodeFlags.Offline), ("link", NodeFlags.Directory | NodeFlags.Reparse),
                ("far", NodeFlags.Directory | NodeFlags.Offline), ("folder", NodeFlags.Directory) }) odd.AddNode(kinds, name, flags);
            var tree = FileTree.Build(odd, root, @"X:\");
            var list = From(tree, All(tree, n => tree.Parent[n] != tree.Root));
            FileFlags Of(string name) => list.Flags[Array.IndexOf(list.Name, name)] & ~FileFlags.FromScan;
            check(Of("plain.txt") == FileFlags.None && Of("folder") == FileFlags.Directory && (Of("system.ini") & FileFlags.Protected) != 0 && Of("cloud.jpg") == FileFlags.CloudOnly &&
                  (Of("link") & (FileFlags.Protected | FileFlags.Link)) == (FileFlags.Protected | FileFlags.Link) && (Of("far") & (FileFlags.Protected | FileFlags.CloudOnly)) == (FileFlags.Protected | FileFlags.CloudOnly),
                "a scan's system items, links and items only in the cloud are marked as the disk marks them");
            check(list.Folders.Single(f => f.Path == @"X:\twins").Why != null && RenamePlan.Make(list, Rule(RuleKind.Add, "x"), ClashMode.Skip).Protected == 4,
                "names that differ in case only stay as they are, from a scan too");
        }
    }
}
