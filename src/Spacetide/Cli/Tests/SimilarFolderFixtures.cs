using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    static class SimilarFolderFixtures
    {
        const int Unit = 64 << 10;

        static readonly DateTime Day = new DateTime(2024, 7, 16, 9, 12, 0, DateTimeKind.Utc);

        static void Put(string path, int units, byte content, int day = 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var bytes = new byte[units * Unit];
            for (int i = 0; i < bytes.Length; i += 997) bytes[i] = (byte)(content + i / 997);
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, Day.AddDays(day));
        }

        static (FileTree Tree, List<DuplicateGroup> Groups, SimilarFolders Found) Search(string dir, long least)
        {
            var tree = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            var groups = DuplicateFinder.Find(tree, tree.Root, new DupOptions { MinSize = least, SkipSystemFolders = false }, new DupProgress(), CancellationToken.None);
            return (tree, groups, new SimilarFolders(tree, new[] { tree.Root }, groups, least, CancellationToken.None));
        }

        public static void Run(string dir, Action<bool, string> check)
        {
            CheckNumbers(Path.Combine(dir, "numbers"), check);
            CheckNesting(Path.Combine(dir, "nesting"), check);
            CheckAround(Path.Combine(dir, "around"), check);
            CheckSets(Path.Combine(dir, "sets"), check);
            CheckOverlap(Path.Combine(dir, "overlap"), check);
            CheckSmallFiles(Path.Combine(dir, "small"), check);
            CheckOneFolderTwice(Path.Combine(dir, "twice"), check);
            CheckLinks(Path.Combine(dir, "links"), check);
            CheckAgain(Path.Combine(dir, "again"), check);
            CheckRoom(Path.Combine(dir, "room"), check);
        }

        // Two folders are noted once for each file they share. Far more files than there is room for notes are still one pair.
        static void CheckRoom(string dir, Action<bool, string> check)
        {
            for (int i = 0; i < 40; i++)
                foreach (string side in new[] { "One", "Two" }) Put(Path.Combine(dir, side, "in", i + ".jpg"), 2 + i, (byte)(5 * i + 1));
            int most = SimilarFolders.MostPairs;
            SimilarFolders.MostPairs = 8;
            try
            {
                var sets = Search(dir, 1).Found.List(70, CancellationToken.None);
                check(sets.Count == 1 && sets[0].Pairs.Count == 1 && sets[0].Pairs[0].Same == 40 && sets[0].Pairs[0].Percent == 100,
                    "two folders that share more files than are noted at once are found, with all of them counted");
            }
            finally { SimilarFolders.MostPairs = most; }
        }

        // 6 pictures in "Backup", the same in "Photos", where 4 are second names of files in "Album": all 6 are the same, and Album is
        // no copy of Photos, as it is the same files
        static void CheckLinks(string dir, Action<bool, string> check)
        {
            string album = Path.Combine(dir, "Album"), backup = Path.Combine(dir, "Backup"), photos = Path.Combine(dir, "Photos");
            for (int i = 0; i < 6; i++) Put(Path.Combine(backup, i + ".jpg"), 20 + i, (byte)(10 * i + 1));
            for (int i = 0; i < 4; i++) Put(Path.Combine(album, i + ".jpg"), 20 + i, (byte)(10 * i + 1));
            Directory.CreateDirectory(photos);
            for (int i = 0; i < 4; i++) FastRefreshCheck.CreateHardLinkW(Path.Combine(photos, i + ".jpg"), Path.Combine(album, i + ".jpg"), IntPtr.Zero);
            for (int i = 4; i < 6; i++) Put(Path.Combine(photos, i + ".jpg"), 20 + i, (byte)(10 * i + 1));
            foreach (long least in new long[] { 1, 1L << 30 })   // compared by the search, and left out for their size
            {
                string how = least == 1 ? "" : ", of small files too";
                var (tree, groups, found) = Search(dir, least);
                int a = tree.FindByPath(album), b = tree.FindByPath(backup), p = tree.FindByPath(photos);
                var pairs = found.List(80, CancellationToken.None).SelectMany(set => set.Pairs).ToList();
                var pair = pairs.Count == 1 ? pairs[0] : null;
                check(pair != null && pair.Left + pair.Right == b + p && pair.Percent == 100 && pair.Same == 6 && pair.SameBytes == 135L * Unit && pair.LeftOnDisk == pair.RightOnDisk,
                    "a folder is listed as a copy when some of its files are hard links to others" + how);
                check(pair?.Linked == 4 && pair.SameOnDisk == 135L * Unit && (least > 1 || pair.Unread == 0), "they are counted as the same, and the folder with files of its own is what gives space back" + how);
                check(found.List(50, CancellationToken.None).SelectMany(set => set.Pairs).All(two => two.Left + two.Right != a + p), "two folders with the same hard links are no copies of each other" + how);
                var one = FolderMatch.Of(found, a, p, files: true);
                check(one.Same == 4 && one.OnlyLeft + one.OnlyRight == 2 && one.SameOnDisk == 0 && one.Unread == 0, "side by side they are the same, and removing one gives nothing back" + how);
                if (least > 1) continue;
                tree.FileId = null;   // as a scan of a whole drive has it
                var byName = FolderMatch.Of(new SimilarFolders(tree, new[] { tree.Root }, groups, least, CancellationToken.None), b, p, files: false);
                check(byName.Same == 6 && byName.Unread == 0 && byName.SameBytes == 135L * Unit, "the names of one file are known by name and time where the scan has no numbers for them");
                var marks = new CopyMarks(tree, groups);
                int marked = 0;
                foreach (var group in groups) marks.KeepFolders(group, new Dictionary<int, int> { [p] = p, [b] = p }, ref marked, found.Links);
                check(marked == 6 && groups.SelectMany(group => group.Files).Where(file => file.Selected).All(file => file.Path.StartsWith(backup)),
                    "keeping the folder with the links marks all its copies in the other");
                long all = marks.MarkedBytes, own = groups.SelectMany(group => group.Files).Where(file => file.Selected && file.Size >= 24 * Unit).Sum(marks.OnDisk);
                foreach (var group in groups)
                {
                    marks.Mark(group, group.Files.Single(file => file.Selected), false);
                    marks.Mark(group, group.Files.Single(file => !file.Path.StartsWith(backup)), true);
                }
                check(marks.Marked == 6 && own > 0 && all > own && marks.MarkedBytes == own && marks.Bytes == own, "a marked name of a file that has others is not said to free anything");
            }
        }

        // what is known of two files holds while they are as they were; a copy made since counts by name, size and last change
        static void CheckAgain(string dir, Action<bool, string> check)
        {
            string left = Path.Combine(dir, "Left"), right = Path.Combine(dir, "Right");
            foreach (string side in new[] { left, right })
            {
                Put(Path.Combine(side, "a.jpg"), 20, 1);
                Put(Path.Combine(side, "more", "b.jpg"), 10, 2);
                Put(Path.Combine(side, "false.txt"), 1, (byte)(side.Length * 10));   // the same name, size and time, other contents
            }
            Put(Path.Combine(left, "missing.jpg"), 12, 3);
            Put(Path.Combine(left, "c.jpg"), 6, 4);
            Put(Path.Combine(right, "renamed.jpg"), 6, 4, day: 3);
            var (tree, _, found) = Search(dir, 2L * Unit);
            var pair = FolderMatch.Of(found, tree.FindByPath(left), tree.FindByPath(right), files: true);
            pair.CheckContents(CancellationToken.None);
            FolderMatch Read()
            {
                var now = ScanEngine.Scan(new ScanOptions { Path = dir, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
                return pair.Again(now, now.FindByPath(left), now.FindByPath(right), CancellationToken.None);
            }
            check(pair.Same == 3 && pair.Changed == 1 && pair.OnlyLeft == 1 && Read() == null, "read again, two folders that did not change say the same");
            File.Copy(Path.Combine(left, "missing.jpg"), Path.Combine(right, "missing.jpg"));
            int folder = pair.Left;
            pair.Take(Read());
            check(pair.Same == 4 && pair.OnlyLeft == 0 && pair.OnlyRight == 0 && pair.Unread == 1 && pair.Left == folder, "a missing file that was copied is the same in both from then on");
            check(pair.Changed == 1 && Enumerable.Range(0, pair.Lines).Single(line => pair.State(line) == SameOrNot.Changed) is int other && pair.Tree.GetName(pair.LeftFile(other)) == "false.txt",
                "a difference found byte by byte is still known");
            check(Enumerable.Range(0, pair.Lines).Any(line => pair.State(line) == SameOrNot.Same && !pair.IsUnread(line) && pair.Tree.GetName(pair.RightFile(line)) == "renamed.jpg"), "a file with another name in the other folder still belongs to it");
            pair.Swap();
            (left, right) = (right, left);
            Put(Path.Combine(left, "a.jpg"), 22, 9, day: 9);
            File.Delete(Path.Combine(left, "renamed.jpg"));
            Directory.Move(Path.Combine(right, "more"), Path.Combine(right, "other"));
            pair.Take(Read());
            check(pair.Same == 2 && pair.Changed == 2 && pair.OnlyRight == 1 && pair.OnlyLeft == 0 && pair.Unread == 2, "a changed file, a deleted one and a folder with a new name are seen, also after the sides were swapped");
            check(pair.CheckContents(CancellationToken.None) == 0 && pair.Same == 2 && pair.Unread == 0, "the files that came since can be compared byte for byte");
        }

        // 20 + 10 + 2 the same (one of them renamed), 4 against 6 changed, 3 and 1 only in one: 32 of 42
        static void CheckNumbers(string dir, Action<bool, string> check)
        {
            string left = Path.Combine(dir, "Pictures", "Lisbon"), right = Path.Combine(dir, "Phone", "Trip");
            foreach (string side in new[] { left, right })
            {
                Put(Path.Combine(side, "a.jpg"), 20, 1);
                Put(Path.Combine(side, "more", "b.jpg"), 10, 2);
            }
            Put(Path.Combine(left, "c.jpg"), 2, 3);
            Put(Path.Combine(right, "renamed.jpg"), 2, 3, day: 5);
            Put(Path.Combine(left, "edited.jpg"), 4, 4);
            Put(Path.Combine(right, "edited.jpg"), 6, 5);
            Put(Path.Combine(left, "only left.jpg"), 3, 6);
            Put(Path.Combine(right, "only right.jpg"), 1, 7);
            var (tree, groups, found) = Search(dir, 1);
            var sets = found.List(70, CancellationToken.None);
            var pair = sets.Count == 1 && sets[0].Pairs.Count == 1 ? sets[0].Pairs[0] : null;
            var paths = pair == null ? new string[0] : new[] { tree.GetPath(pair.Left), tree.GetPath(pair.Right) }.OrderBy(p => p).ToArray();
            check(paths.SequenceEqual(new[] { right, left }) && pair.Same == 3 && pair.Changed == 1 && pair.OnlyLeft == 1 && pair.OnlyRight == 1 && pair.Unread == 0,
                "two folders that hold the same files are one pair, counted file by file, a renamed one too");
            check(pair?.Percent == 76 && pair.SameBytes == 32L * Unit && pair.ChangedBytes == 6L * Unit,
                "alike is what is the same by size, a file in both counting once and a changed one with its larger size: 32 of 42 is 76%");
            check(found.List(77, CancellationToken.None).Count == 0, "a pair less alike than asked for is not listed");
            var lines = pair == null ? null : FolderMatch.Of(found, tree.FindByPath(left), tree.FindByPath(right), files: true);
            var marks = new CopyMarks(tree, groups);
            DupFile At(string side, string name) => groups.SelectMany(group => group.Files).Single(file => file.Path == Path.Combine(side, name));
            DuplicateGroup SetOf(DupFile file) => groups.Single(group => group.Files.Contains(file));
            marks.Mark(SetOf(At(left, "a.jpg")), At(left, "a.jpg"), true);   // (marked before by a rule, or by hand)
            int one = tree.FindByPath(left), two = tree.FindByPath(right), marked = 0;
            foreach (var group in groups) marks.KeepFolders(group, new Dictionary<int, int> { [one] = one, [two] = one }, ref marked);
            check(marked == 3 && marks.Marked == 3 && groups.SelectMany(group => group.Files).All(file => file.Selected == file.Path.StartsWith(right)),
                "keeping one of two folders marks the copies in the other and takes the marks off its own");
            tree.RemoveMany(new List<int> { tree.FindByPath(Path.Combine(right, "a.jpg")) });
            var without = FolderMatch.Of(found, tree.FindByPath(left), tree.FindByPath(right), files: false);
            check(without.Same == 2 && without.OnlyLeft == 2, "a copy that was deleted since counts for its folder no longer");
            check(lines != null && lines.Lines == 6 && Enumerable.Range(0, 6).Count(i => lines.State(i) == SameOrNot.Same) == 3 &&
                Enumerable.Range(0, 6).Single(i => lines.State(i) == SameOrNot.OnlyLeft) is int only && tree.GetName(lines.LeftFile(only)) == "only left.jpg" && lines.RightFile(only) == -1,
                "the comparison has one line for two files that belong together and one for each that is alone");
        }

        // a whole folder copied with its subfolders is one pair, not one for each of them; two inside that are more alike show when that is asked for
        static void CheckNesting(string dir, Action<bool, string> check)
        {
            foreach (string top in new[] { "Work", "Copy of work" })
            {
                foreach (int year in new[] { 2023, 2024, 2025 }) Put(Path.Combine(dir, top, year.ToString(), "plan.dat"), 20 + year % 10, (byte)year);
                Put(Path.Combine(dir, top, "2025", top + ".dat"), 8, (byte)top.Length);
            }
            var (tree, _, found) = Search(dir, 1);
            var most = found.List(80, CancellationToken.None);
            check(most.Count == 1 && most[0].Folders.Select(tree.GetName).OrderBy(n => n).SequenceEqual(new[] { "Copy of work", "Work" }) && most[0].Pairs[0].Percent == 82,
                "a copied folder is listed once, without the folders inside it");
            var exact = found.List(100, CancellationToken.None);
            check(exact.Count == 2 && exact.All(set => set.Pairs[0].Percent == 100 && tree.GetName(set.Pairs[0].Left) == tree.GetName(set.Pairs[0].Right) && tree.GetName(set.Pairs[0].Left) != "2025"),
                "when only identical folders are asked for, those inside a pair that is less alike are listed");
        }

        // the folders around a copied one share nothing else: the copied one is listed, not they
        static void CheckAround(string dir, Action<bool, string> check)
        {
            foreach (string place in new[] { @"Projects\Harbor\film", @"Desktop\Harbor\film" }) Put(Path.Combine(dir, place, "cut.mov"), 24, 5);
            var (tree, _, found) = Search(dir, 1);
            var sets = found.List(80, CancellationToken.None);
            check(sets.Count == 1 && sets[0].Folders.All(folder => tree.GetName(folder) == "film"), "folders that only have one copied folder in common are not listed in its place");
        }

        // three places with the same files are one set of two pairs
        static void CheckSets(string dir, Action<bool, string> check)
        {
            foreach (string place in new[] { "One", "Two", "Three" }) Put(Path.Combine(dir, place, "disk.img"), 24, 9);
            Put(Path.Combine(dir, "Other", "alone.img"), 24, 77);
            var (_, _, found) = Search(dir, 1);
            var sets = found.List(100, CancellationToken.None);
            check(sets.Count == 1 && sets[0].Folders.Count() == 3 && sets[0].Pairs.Count == 2 && sets[0].Frees == 2L * 24 * Unit,
                "three folders with the same files are one set, which gives back two of them");
        }

        // "Home" and "Copy" are alike, and the folder "Trip" in both is once more elsewhere: that one is a third copy, not two
        static void CheckOverlap(string dir, Action<bool, string> check)
        {
            foreach (string place in new[] { @"Home\Trip", @"Copy\Trip", "Phone" })
                for (int i = 0; i < 3; i++) Put(Path.Combine(dir, place, i + ".jpg"), 12 + i, (byte)(40 + i));
            foreach (string place in new[] { "Home", "Copy" }) Put(Path.Combine(dir, place, "letter.doc"), 10, 60);
            var (_, _, found) = Search(dir, 1);
            var sets = found.List(100, CancellationToken.None);
            check(sets.Count == 2 && sets.Sum(set => set.Frees) == (39 + 10 + 39L) * Unit, "copies inside copied folders are counted once for each time they are there");
        }

        // a folder searched under two names, as with a letter made by SUBST, is no copy of itself: without one of them the files are gone
        static void CheckOneFolderTwice(string dir, Action<bool, string> check)
        {
            string real = Path.Combine(dir, "real"), other = Path.Combine(dir, "other name"), copy = Path.Combine(dir, "copy");
            foreach (string place in new[] { real, copy })
            {
                Put(Path.Combine(place, "large.dat"), 40, 1);
                for (int i = 0; i < 9; i++) Put(Path.Combine(place, "notes", i + ".txt"), 1, (byte)i);
            }
            Fixtures.Junction(other, real);
            string places = ScanSet.Canonical(new[] { real, other, copy });
            var tree = ScanEngine.Scan(new ScanOptions { Path = places, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            int[] roots = ScanSet.Parts(places).Select(tree.FindByPath).ToArray();
            var groups = DuplicateFinder.Find(tree, roots, new DupOptions { MinSize = 32L * Unit, SkipSystemFolders = false }, new DupProgress(), CancellationToken.None);
            var found = new SimilarFolders(tree, roots, groups, 32L * Unit, CancellationToken.None);
            int one = tree.FindByPath(real), two = tree.FindByPath(other), three = tree.FindByPath(copy);
            var pairs = found.List(50, CancellationToken.None).SelectMany(set => set.Pairs).ToList();
            check(roots.Length == 3 && tree.Files[two] == 10 && pairs.Count > 0 && pairs.All(pair => pair.Left == three || pair.Right == three),
                "one folder searched under two names is not listed as two folders that are alike, a real copy of it is");
            check(pairs.Count == 1 && pairs[0].SameOnDisk == found.List(50, CancellationToken.None).Single().Frees, $"what the copy frees counts once ({pairs.Count} pair)");
            var itself = FolderMatch.Of(found, one, two, files: true);
            int unread = itself.CheckContents(CancellationToken.None, all: true);
            check(unread == 10 && itself.Lines == 10 && Enumerable.Range(0, itself.Lines).All(line => itself.IsUnread(line) || itself.State(line) != SameOrNot.Same),
                $"a file is never confirmed as a copy of itself ({itself.Lines} lines, {unread} left out)");
            var real2 = FolderMatch.Of(found, one, three, files: true);
            int missed = real2.CheckContents(CancellationToken.None, all: true);
            check(missed == 0 && real2.Same == 10, $"the files of a real copy are confirmed ({real2.Same} of 10 the same, {missed} not read)");
        }

        // files under the smallest size searched: by name, size and last change, until their contents are checked
        static void CheckSmallFiles(string dir, Action<bool, string> check)
        {
            foreach (string place in new[] { "Left", "Right" })
            {
                Put(Path.Combine(dir, place, "large.dat"), 40, 1);
                Put(Path.Combine(dir, place, "small.txt"), 1, 2);
                Put(Path.Combine(dir, place, "touched.txt"), 1, 3, day: place.Length);
                Put(Path.Combine(dir, place, "false.txt"), 1, (byte)(place.Length * 10));   // the same name, size and time, other contents
            }
            var (tree, _, found) = Search(dir, 32L * Unit);
            var pair = FolderMatch.Of(found, tree.FindByPath(Path.Combine(dir, "Left")), tree.FindByPath(Path.Combine(dir, "Right")), files: true);
            check(pair.Same == 3 && pair.Unread == 2 && pair.Changed == 1, "files the search left out for their size are the same by name, size and last change");
            check(pair.CheckContents(CancellationToken.None) == 0 && pair.Same == 2 && pair.Unread == 0 && pair.Changed == 2,
                "checking the contents reads those files and finds the one that is different");
            string locked = Path.Combine(dir, "Right", "large.dat");
            foreach (bool drives in new[] { false, true })
            {
                DuplicateFinder.CopyVerifier.TwoDrivesForTests = drives;
                try
                {
                    using (var held = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                    {
                        held.Lock(0, 10);
                        int failed = pair.CheckContents(CancellationToken.None, all: true);
                        check(failed == 1 && pair.Changed == 2 && pair.Same == 2 && pair.Unread == 1 && pair.Failed.Length == 1 && pair.Failed[0].Path.Contains(locked),
                            $"a file that cannot be read is not said to be different{(drives ? ", on two drives either" : "")} ({failed} not read, {pair.Changed} different)");
                        held.Unlock(0, 10);
                    }
                    check(pair.CheckContents(CancellationToken.None) == 0 && pair.Same == 2 && pair.Unread == 0 && pair.Changed == 2, "... and is the same once it can be read");
                }
                finally { DuplicateFinder.CopyVerifier.TwoDrivesForTests = false; }
            }
            string cloud = Path.Combine(dir, "Right", "large.dat");
            File.SetAttributes(cloud, File.GetAttributes(cloud) | FileAttributes.Offline);
            check(pair.CheckContents(CancellationToken.None, all: true) == 1 && pair.Same == 2 && pair.Unread == 1, "a file that is only in the cloud is not read, as that would download it");
        }
    }
}
