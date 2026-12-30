using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI;

namespace Spacetide.Cli
{
    static class FolderEditFixtures
    {
        internal static void Run(string root, Action<bool, string> check)
        {
            // Exercise mapped columns even on machines where a real test scan is small.
            const int files = 24000;
            var b = new TreeBuilder(files + 2, files * 20, false);
            b.AddNode(-1, root, NodeFlags.Directory);
            b.AddNode(0, "group", NodeFlags.Directory);
            for (int i = 0; i < files; i++)
            {
                int id = b.AddNode(1, "file-" + i, NodeFlags.None);
                b.Size[id] = b.Alloc[id] = i + 1;
            }
            var original = FileTree.Build(b, 0, root);
            long bytes = original.Size[0];
            using var remove = new FileTree.FolderEdits(original);
            remove.Removed.Add(2);
            var next = remove.Apply(CancellationToken.None);
            using var append = new FileTree.FolderEdits(next);
            int parent = append.Anchor(0, root, root);
            int large = append.Added.AddNode(parent, "wave-\u6D77.bin", NodeFlags.None);
            append.Added.Size[large] = 5000000000001L;
            append.Added.Alloc[large] = 2048;
            var third = append.Apply(CancellationToken.None);
            original.RemoveMany(new[] { 3, 4, 5 });
            next.AdjustFile(6, 1000000, 1000000);
            next.SortChildren(SizeMetric.Logical);
            third.TrimWorkingSet();
            check(original.Size[0] == bytes - 9 && original.IsAlive(2) && !next.IsAlive(2) &&
                next.Size[0] == bytes - 1 - 5 + 1000000 && next.Children(1).First() == 6 &&
                third.Size[0] == bytes + 5000000000000L && third.Children(1).First() == files + 1 &&
                third.GetName(third.Count - 1) == "wave-\u6D77.bin" && third.IsAlive(3) && third.Size[6] == 5,
                "three generations keep their own names, sizes, sort order and deleted entries after trimming");

            using var pick = new FileTree.FolderEdits(third);
            int top = pick.Anchor(0, root, root);
            int dir = pick.Added.AddNode(top, "small", NodeFlags.Directory);
            int sub = pick.Added.AddNode(dir, "nested", NodeFlags.Directory);
            int image = pick.Added.AddNode(sub, "photo.png", NodeFlags.None);
            int text = pick.Added.AddNode(dir, "readme.txt", NodeFlags.None);
            pick.Added.Alloc[image] = 8192;
            pick.Added.Alloc[text] = 4096;
            pick.Added.AddNode(sub, "empty.txt", NodeFlags.None);
            pick.Added.AddNode(top, "empty", NodeFlags.Directory);
            int mixed = pick.Added.AddNode(top, "mixed", NodeFlags.Directory);
            pick.Added.Alloc[pick.Added.AddNode(mixed, "clip.mp4", NodeFlags.None)] = 8000;
            for (int i = 0; i < 4; i++) pick.Added.Alloc[pick.Added.AddNode(mixed, i + ".txt", NodeFlags.None)] = 500;
            var picked = pick.Apply(CancellationToken.None);
            int mixedFolder = picked.FindByPath(Path.Combine(root, "mixed"));
            check(FolderKinds.ForItem(picked, mixedFolder) == FileCategory.Video &&
                FolderKinds.ForItem(picked, mixedFolder, byCount: true) == FileCategory.Documents, "one big video wins by size, four small documents by file count");
            int small = picked.FindByPath(Path.Combine(root, "small"));
            var colour = FolderKinds.ForItem(picked, small);
            check(colour == FileCategory.Images && !picked.MakingKinds && picked.Kinds == null,
                "a small picked folder gets its colour from its own files without reading every drive");
            check((int)FileCategory.Folder < 16 && FolderKinds.ForItem(picked, small, byCount: true) == FileCategory.Documents &&
                picked.Kinds == null, "file count includes zero-byte files in subfolders and can differ from size");
            FolderKinds.Of(picked, picked.Root);
            check(SpinWait.SpinUntil(() => picked.Kinds != null, 5000) && FolderKinds.Of(picked, small) == colour,
                "the picked folder has the same colour as in the full scan");

            check(FolderKinds.Of(picked, small, byCount: true) == FileCategory.Documents &&
                FolderKinds.Of(picked, picked.FindByPath(Path.Combine(root, "empty")), byCount: true) == FileCategory.Folder &&
                FolderKinds.Whole(picked)[(int)FileCategory.Images] >= 8192, "the index keeps the count and size colors apart, including empty folders");

            CheckReuse(root, third, check);
            CheckRotation(root, third, check);
            CheckDeletedParents(root, check);
            CheckDriveStarts(root + "-starts", check);

            string left = Directory.CreateDirectory(Path.Combine(root, "left")).FullName;
            string right = Directory.CreateDirectory(Path.Combine(root, "right")).FullName;
            string first = Path.Combine(left, "original.bin");
            File.WriteAllBytes(first, new byte[12345]);
            for (int i = 0; i < 8; i++) File.WriteAllText(Path.Combine(right, "existing-" + i), "file");
            FileTree Read(FileTree old = null, params string[] changes) => ScanEngine.Scan(new ScanOptions
            {
                Method = ScanMethod.Enumerate, Path = root, PreviousSet = old, ChangedPaths = old == null ? null : changes
            }, new ScanProgress(), CancellationToken.None);
            bool Same(FileTree t)
            {
                var all = Read();
                return t.HardLinkCount == all.HardLinkCount && t.HardLinkDuplicateBytes == all.HardLinkDuplicateBytes &&
                    t.Files[t.Root] == all.Files[all.Root] && t.Dirs[t.Root] == all.Dirs[all.Root] &&
                    RefreshCheck.Compare(new StringBuilder(), t, all, excuseLaterChanges: false);
            }
            var tree = Read();
            string extra = Path.Combine(right, "added.bin");
            File.Copy(first, extra);
            var copy = Read(tree, extra);
            check(Same(copy) && tree.FindByPath(extra) < 0, "adding a file to a full child slice retains the old index");
            // Saving inside either scanned folder would change its own last-write time.
            string saved = root + ".scan";
            ScanCache.SaveFile(copy, saved);
            var restored = ScanCache.Load(saved, 30);
            File.Delete(saved);
            check(Same(restored) && restored.FindByPath(extra) >= 0, "a saved incremental index reopens with all child slices intact");

            string nested = Directory.CreateDirectory(Path.Combine(left, "nested")).FullName;
            var resumed = Read(restored, nested);
            check(resumed.RefreshFolders == 1 && Same(resumed) && restored.FindByPath(nested) < 0,
                "the first change after reopening a saved folder lists only the affected parent");
            var deep = Read(copy, nested);
            string shallow = Directory.CreateDirectory(Path.Combine(root, "shallow")).FullName;
            var expanded = Read(deep, shallow);
            check(expanded.CheckStructure() == "" && Same(expanded) && deep.CheckStructure() == "",
                "a new top-level folder precedes the existing nested folders in the traversal");
            Directory.Delete(nested);
            Directory.Delete(shallow);
            copy = Read(expanded, left, root);
            check(copy.CheckStructure() == "" && Same(copy), "removing both branches retains the other folders in order");

            string alias = Path.Combine(right, "alias.bin");
            if (FastRefreshCheck.CreateHardLinkW(alias, first, IntPtr.Zero))
            {
                var linked = Read(copy, alias);
                check(Same(linked) && linked.Size[linked.Root] == copy.Size[copy.Root],
                    "a new hard link counts only once across the two folders");
                File.Delete(first);
                var single = Read(linked, first);
                check(Same(single) && single.Size[single.FindByPath(alias)] == 12345,
                    "deleting the primary name moves its bytes to the other folder");
                if (FastRefreshCheck.CreateHardLinkW(first, alias, IntPtr.Zero))
                {
                    var pair = Read(single, first);
                    string primary = pair.Size[pair.FindByPath(first)] != 0 ? first : alias;
                    File.Delete(primary);
                    File.WriteAllBytes(primary, new byte[5456]);
                    var replaced = Read(pair, primary);
                    check(Same(replaced) && replaced.HardLinkCount == 0 && pair.HardLinkCount == 1,
                        "replacing a hard link with an independent file removes the former group");
                }
            }

            // Delete takes a name off the scan at once. The refresh after it has to give its bytes to the name that is left.
            string[] pairOf = { Path.Combine(root, "one side", "in", "both.bin"), Path.Combine(root, "other side", "in", "both.bin") };
            foreach (string name in pairOf) Directory.CreateDirectory(Path.GetDirectoryName(name));
            File.WriteAllBytes(pairOf[0], new byte[54321]);
            for (int way = 0; way < 3 && FastRefreshCheck.CreateHardLinkW(pairOf[1], pairOf[0], IntPtr.Zero); way++)
            {
                var scanned = Read();
                string counted = scanned.Size[scanned.FindByPath(pairOf[0])] != 0 ? pairOf[0] : pairOf[1], kept = counted == pairOf[0] ? pairOf[1] : pairOf[0];
                string gone = way == 0 ? counted : way == 1 ? Path.GetDirectoryName(counted) : Path.GetDirectoryName(Path.GetDirectoryName(counted));
                if (way == 0) scanned.Remove(scanned.FindByPath(gone));
                else scanned.RemoveMany(new[] { scanned.FindByPath(gone) });
                if (way == 0) File.Delete(gone);
                else Directory.Delete(gone, true);
                var after = Read(scanned, gone);
                check(Same(after) && after.Size[after.FindByPath(kept)] == 54321 && after.HardLinkCount == scanned.HardLinkCount - 1,
                    "deleting " + new[] { "one of two names of a file", "the folder of one of them", "the folder above that" }[way] + " leaves its size to the other name at the next refresh");
                pairOf = new[] { kept, counted };
                Directory.CreateDirectory(Path.GetDirectoryName(counted));
            }
            CheckReopen(root, check);
        }

        static void CheckReopen(string root, Action<bool, string> check)
        {
            string a = Directory.CreateDirectory(Path.Combine(root, "first source")).FullName;
            string b = Directory.CreateDirectory(Path.Combine(root, "second source")).FullName;
            string from = Path.Combine(a, "file.bin"), to = Path.Combine(b, "file.bin");
            File.WriteAllBytes(from, new byte[2048]);
            string target = ScanSet.Canonical(new[] { a, b });
            var options = new ScanOptions { Path = target, Method = ScanMethod.Enumerate };
            var tree = ScanEngine.Scan(options, new ScanProgress(), CancellationToken.None);
            string path = root + ".scan";
            ScanCache.SaveFile(tree, path);
            var old = ScanCache.Load(path, options.RecentDays);
            check(old.PartUsedBytes?.Count == 2 &&
                tree.PartUsedBytes.All(pair => old.PartUsedBytes.TryGetValue(pair.Key, out long used) && used == pair.Value),
                "reopened history retains the drive usage of both selected locations");
            File.Move(from, to);
            options.ChangedPaths = new[] { from, to };
            FileTree Update(FileTree prior) =>
                ScanEngine.UpdateFolders(prior, options, new ScanProgress(), CancellationToken.None);
            var moved = Update(old);
            check(moved?.RefreshFolders == 2 && moved.RefreshCount == 1 && moved.FindByPath(from) < 0 &&
                moved.FindByPath(to) >= 0 && old.FindByPath(from) >= 0 && old.FindByPath(to) < 0,
                "moving between two reopened locations updates just the two folders and preserves the old scan");

            var bytes = File.ReadAllBytes(path);
            bytes[bytes.Length - 16] ^= 1;
            File.WriteAllBytes(path, bytes);
            bool rejected = false;
            try { ScanCache.Load(path, options.RecentDays); }
            catch (InvalidDataException) { rejected = true; }
            check(rejected, "a damaged source identity cannot authorize a partial refresh");
            tree.FactsByDrive = null;
            ScanCache.SaveFile(tree, path);
            var older = ScanCache.Load(path, options.RecentDays);
            check(older.FindByPath(from) >= 0 && Update(older) == null,
                "a saved scan without source identities is still readable and requires a fresh check");
            File.Delete(path);

            string drive = ScanEngine.VolumeKey(a);
            var facts = old.FactsByDrive[drive];
            facts.Serial ^= 1;
            check(Update(old) == null, "another volume at the same drive letter cannot reuse a saved scan");
            facts.Serial ^= 1;
            Directory.Move(a, a + "-original");
            Directory.CreateDirectory(a);
            check(Update(old) == null, "a replacement folder at the same path cannot reuse a saved scan");
        }

        // A folder that was there at scan time may now hold new files. Removing it
        // must also free those slots, even when its children were never listed again.
        static void CheckDeletedParents(string root, Action<bool, string> check)
        {
            var b = new TreeBuilder(128, 2048, false);
            b.AddNode(-1, root, NodeFlags.Directory);
            for (int i = 0; i < 8; i++)
            {
                int dir = b.AddNode(0, "parent-" + i, NodeFlags.Directory);
                int inner = b.AddNode(dir, "inside", NodeFlags.Directory);
                if (i % 2 == 0)
                    for (int k = 0; k < 16; k++) b.AddNode(inner, "original-" + k, NodeFlags.None);
            }
            var t = FileTree.Build(b, 0, root);
            int start = t.Count;
            bool same = true;
            for (int i = 0; i < 8; i++)
            {
                string path = Path.Combine(root, "parent-" + i, "inside");
                int inner = t.FindByPath(path);
                using var edit = new FileTree.FolderEdits(t);
                int anchor = edit.Anchor(inner, path, root);
                int child = edit.Added.AddNode(anchor, "added", NodeFlags.Directory);
                int file = edit.Added.AddNode(child, "photo-\u6D77.png", NodeFlags.None);
                edit.Added.Size[file] = edit.Added.Alloc[file] = i + 1;
                var next = edit.Apply(CancellationToken.None);
                same &= next.Count == start + 2 && next.Size[0] == i + 1 &&
                    next.FindByPath(Path.Combine(path, "added", "photo-\u6D77.png")) >= 0 && t.Size[0] == 0;
                if (i % 2 == 0) next.Remove(next.Parent[inner]);
                else next.RemoveMany(new[] { inner });
                same &= next.Size[0] == 0 && next.FindByPath(path) == -1;
                t = next;
            }
            check(same, "deleting an original parent reclaims the new files inside it without growing the index");
        }

        // Keep three live branches around the one being replaced. Recycling just the
        // last batch would grow the index on every rotation through these folders.
        static void CheckRotation(string root, FileTree t, Action<bool, string> check)
        {
            int start = t.Count;
            var ids = new int[4];
            bool same = true;
            for (int pass = 0; pass < 32; pass++)
            {
                using var edit = new FileTree.FolderEdits(t);
                int which = pass % ids.Length;
                if (pass >= ids.Length) edit.Removed.Add(ids[which]);
                int anchor = edit.Anchor(0, root, root);
                string name = "set-" + which;
                int parent = edit.Added.AddNode(anchor, name, NodeFlags.Directory);
                for (int i = 0; i < 64; i++)
                {
                    int file = edit.Added.AddNode(parent, "item-" + i, NodeFlags.None);
                    edit.Added.Size[file] = edit.Added.Alloc[file] = pass + 1;
                }
                var next = edit.Apply(CancellationToken.None);
                ids[which] = next.FindByPath(Path.Combine(root, name));
                for (int i = 0; i < ids.Length && i <= pass; i++)
                {
                    int id = next.FindByPath(Path.Combine(root, "set-" + i));
                    same &= id == ids[i] && id >= 0 && next.Files[id] == 64 &&
                        next.Size[id] == 64 * (pass - (pass - i) % 4 + 1);
                }
                same &= next.Count <= start + 4 * 65 && next.CheckStructure() == "";
                t = next;
            }
            check(same, "rotating replacements reuse holes without moving the other live folders");
        }

        /// <summary>As if SpaceTide was closed after it changed something, and started again.</summary>
        static void CheckStartAfterClosing(string root, string one, string late, FileTree whole, Func<string, FileTree, bool, string, FileTree> read, Action<bool, string> check)
        {
            string before = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(root, "data"));
            try
            {
                FileTree Reopened() => ScanCache.Load(ScanCache.Find(one).File, 30);
                FileTree Refreshed(FileTree tree) =>
                    ScanEngine.Refresh(tree, new ScanOptions { Method = ScanMethod.Enumerate, Path = one }, new ScanProgress(), CancellationToken.None, out _);
                bool Right(FileTree tree) => tree != null && tree.HasPlaceInJournal && RefreshCheck.Compare(new StringBuilder(), tree, read(one, null, true, null), excuseLaterChanges: false);
                string start = Path.ChangeExtension(ScanCache.FileFor(one), ".start"), after = Path.Combine(one, "after.txt");

                File.Delete(late);
                var scan = read(one, null, true, null);
                ScanCache.Save(scan);
                long length = new FileInfo(ScanCache.FileFor(one)).Length;
                check(!File.Exists(start) && Reopened().HasPlaceInJournal, "a saved scan has its own place to be checked from");
                var own = read(one, scan, true, null);
                ScanCache.Save(own);
                check(new FileInfo(start) is { Exists: true } kept && kept.Length == length && scan.Saved.File == start, "the scan SpaceTide changed something in is kept beside the new one, not written again");
                File.WriteAllText(late, "late");
                var opened = Reopened();
                check(!opened.HasPlaceInJournal && opened.RefreshStart == null && opened.CanCheckChanges && opened.ChecksByListing, "opened again, the scan knows where its check starts, and does not open that yet");

                // once more, before any check
                var twice = read(one, opened, true, null);
                ScanCache.Save(twice);
                check(twice.CanCheckChanges && File.Exists(start) && Reopened().CanCheckChanges, "another change before the check leaves it as it is");
                ScanCache.Save(read(one, own, true, null));
                check(File.Exists(start) && new FileInfo(start).Length == length, "so does one where that scan is still open");

                File.WriteAllText(after, "after");
                opened = Reopened();
                var next = Refreshed(opened);
                check(next != null && next.RefreshFolders == 1 && next.FindByPath(late) >= 0 && next.FindByPath(after) >= 0 && Right(next),
                    "after a restart the check lists just the folders that changed, and has what a full scan has");
                ScanCache.Save(next);
                check(!File.Exists(start) && Reopened().HasPlaceInJournal, "then the scan has its own place again, and the file beside it is gone");

                ScanCache.Save(read(one, next, true, null));
                File.Delete(after);
                var done = BackgroundTasks.CheckWithoutWindow(ScanCache.Find(one), CancellationToken.None, lowPriority: false, scheduled: true);
                check(done?.How == "updated" && !File.Exists(start) && Right(Reopened()), $"a scheduled check does the same without the window ({done?.How})");

                scan = read(one, null, true, null);
                own = read(one, scan, true, null);
                ScanCache.Save(own);
                check(File.Exists(start) && scan.Saved.File == start && Right(Refreshed(Reopened())), "where the changed scan is the first one saved, the one it was made from is saved with it");

                File.WriteAllBytes(start, new byte[100]);
                opened = Reopened();
                check(Refreshed(opened) == null && !opened.CanCheckChanges, "a damaged file beside it leads to a full scan");
                ScanCache.Save(read(one, scan, true, null));
                ScanCache.Save(whole);
                check(!File.Exists(start), "a folder read again in full does not go back to the scan before it");
                ScanCache.Save(own);
                long all = ScanCache.TotalBytes();
                check(File.Exists(start) && all >= new FileInfo(start).Length + new FileInfo(ScanCache.FileFor(one)).Length, "the room saved scans take counts it");
                ScanCache.DeleteAll();
                check(!File.Exists(start) && ScanCache.TotalBytes() == 0, "and it goes when saved scans are deleted");
            }
            finally
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", before);
                File.WriteAllText(late, "late");
            }
        }

        /// <summary>A set has the tree of each hard disk it was put together from.  A check starts from them whatever SpaceTide did to
        /// the set since; who takes what an entry is from them needs both to be alike.</summary>
        static void CheckDriveStarts(string root, Action<bool, string> check)
        {
            string one = Directory.CreateDirectory(Path.Combine(root, "one")).FullName, two = Directory.CreateDirectory(Path.Combine(root, "two")).FullName;
            string both = ScanSet.Canonical(new[] { one, two }), x = one + "\\", y = two + "\\";
            string file = Path.Combine(one, "a.txt");
            File.WriteAllText(file, "a");
            File.WriteAllText(Path.Combine(two, "b.txt"), "b");
            FileTree Read(string target, FileTree old = null, bool listFolders = true, string rescan = null) => ScanEngine.Scan(new ScanOptions
            {
                Method = ScanMethod.Enumerate, Path = target, PreviousSet = old, ChangedPaths = old == null ? null : new[] { rescan ?? file }, Rescan = rescan
            }, new ScanProgress { Live = listFolders ? null : new LiveScan(target) }, CancellationToken.None);
            var alone = Read(one);
            if (alone.HasPlaceInJournal)   // (a drive without Windows' record of changes is read again)
            {
                string late = Path.Combine(one, "late.txt");
                var own = Read(one, Read(one, alone));
                File.WriteAllText(late, "late");
                own.RemoveMany(new[] { own.FindByPath(file) });
                var next = ScanEngine.Refresh(own, new ScanOptions { Method = ScanMethod.Enumerate, Path = one }, new ScanProgress(), CancellationToken.None, out _);
                check(own.RefreshFolders == 1 && !own.HasPlaceInJournal && own.CheckFrom == alone && next != null && next.HasPlaceInJournal && next.CheckFrom == next &&
                    next.FindByPath(late) >= 0 && next.FindByPath(file) >= 0 && RefreshCheck.Compare(new StringBuilder(), next, Read(one), excuseLaterChanges: false),
                    "a scan of one place is checked from where it was before SpaceTide's own changes, not read again");
                var whole = Read(one, alone, rescan: one);
                check(!whole.CanCheckChanges, "but not where it was read again in full");
                CheckStartAfterClosing(root, one, late, whole, Read, check);
                File.Delete(late);
            }
            ScanEngine.DriveForTests = folder => ScanSet.Contains(one, folder) ? x : y;
            try
            {
                FileTree first = Read(one), second = Read(two);
                FileTree Set()
                {
                    var set = Read(both);
                    set.RefreshDrives = new Dictionary<string, FileTree>(StringComparer.OrdinalIgnoreCase) { [x] = first, [y] = second };
                    set.RefreshDrivesVersion = set.Version;
                    return set;
                }
                bool Has(FileTree set, string drive, FileTree tree) => set.RefreshDrives != null && set.RefreshDrives.TryGetValue(drive, out var kept) && kept == tree;

                var start = Set();
                var told = Read(both, start);
                check(told.RefreshFolders == 1 && Has(told, x, first) && Has(told, y, second) && start.MatchesDrive(x) && !told.MatchesDrive(x),
                    "after a change of SpaceTide's own the next check still has the tree of each drive to start from");
                told.RemoveMany(new[] { told.FindByPath(file) });
                var again = Read(both, told, listFolders: false);
                check(!Has(again, x, first) && Has(again, y, second) && !again.MatchesDrive(y) && again.FindByPath(file) >= 0,
                    "a drive that is kept has its tree for the next check, and nobody takes the one for the other");
                again = Read(both, Set(), listFolders: false);
                check(Has(again, y, second) && again.MatchesDrive(y), "where nothing was changed since, the kept drive and its tree are still alike");
                again = Read(both, Set(), rescan: one);
                check(!Has(again, x, first) && Has(again, y, second), "a folder read again in full is not lost to the tree from before it");
            }
            finally
            {
                ScanEngine.DriveForTests = null;
                Directory.Delete(root, true);
            }
        }

        // Repeated swaps cross the 64-node directory bitmaps, with both kinds of
        // names, previously empty directories and a different shape on each pass.
        static void CheckReuse(string root, FileTree start, Action<bool, string> check)
        {
            var t = start;
            string path = Path.Combine(root, "batch");
            bool same = true;
            int slots = 0, letters = 0, extent = 0;
            for (int pass = 0; pass < 24; pass++)
            {
                using var edit = new FileTree.FolderEdits(t);
                int old = t.FindByPath(path);
                if (pass > 0 && pass % 3 == 0) t.RemoveMany(new[] { old });
                else if (pass > 0) edit.Removed.Add(old);
                int anchor = edit.Anchor(0, root, root);
                int parent = edit.Added.AddNode(anchor, "batch", NodeFlags.Directory);
                int count = pass % 2 == 0 ? 242 : 3;
                for (int i = 0; i < count; i++)
                {
                    int dir = i % 7 == 0 ? edit.Added.AddNode(parent, "dir-" + i, NodeFlags.Directory) : parent;
                    int file = edit.Added.AddNode(dir, (i % 2 == 0 ? "photo-" : "wave-\u6D77-") + i, NodeFlags.None);
                    edit.Added.Size[file] = edit.Added.Alloc[file] = pass + 1;
                }
                var next = edit.Apply(CancellationToken.None);
                int added = next.FindByPath(path);
                same &= next.CheckStructure() == "" && added >= 0 && next.Files[added] == count &&
                    next.Size[added] == (long)count * (pass + 1) && next.FindByPath(Path.Combine(path, "wave-\u6D77-1")) >= 0 &&
                    next.GetName(start.Count - 1) == "wave-\u6D77.bin" && (pass == 0 || t.Files[old] == (pass % 2 == 0 ? 3 : 242));
                if (pass == 0) (slots, letters, extent) = (next.Count, next.Names.Length + next.WideNames.Length, next.ChildExtent);
                same &= next.Count == slots && next.Names.Length + next.WideNames.Length == letters && next.ChildExtent <= extent;
                t = next;
            }
            check(same, "changing and deleting the last branch reuses index space and preserves older snapshots");
            string saved = root + ".reuse";
            ScanCache.SaveFile(t, saved);
            var restored = ScanCache.Load(saved, 30);
            File.Delete(saved);
            check(restored.CheckStructure() == "" && restored.Files[restored.FindByPath(path)] == 3 &&
                restored.Size[0] == t.Size[0], "a saved index reopens after reusing a larger branch for a smaller one");
        }
    }
}
