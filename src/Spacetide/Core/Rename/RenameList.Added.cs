using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Organize;

namespace Spacetide.Core.Rename
{
    /// <summary>What of a folder gets new names.</summary>
    [Flags]
    public enum FolderUse { None = 0, Self = 1, Files = 2, Folders = 4, Deep = 8 }

    /// <summary>A folder added to the list, and what of it is renamed. It never changes: another choice is another one.</summary>
    public sealed class AddedFolder
    {
        public readonly string Path;
        public readonly FolderUse Use;
        /// <summary>How many names it brought in; those still in the list are counted from the list (NamesByFolder).</summary>
        public readonly int Brought;

        public AddedFolder(string path, FolderUse use, int brought = 0)
        {
            Path = path.Length > 3 ? path.TrimEnd('\\') : path;
            Use = use;
            Brought = brought;
        }

        /// <summary>Whether it brings in what is inside it: a file or a folder, this deep (1: directly in it).</summary>
        public bool Takes(bool directory, int depth) => Takes(Use, directory, depth);

        internal static bool Takes(FolderUse use, bool directory, int depth) =>
            (use & (directory ? FolderUse.Folders : FolderUse.Files)) != 0 && (depth == 1 || (use & FolderUse.Deep) != 0);
    }

    // The folders that were added as folders, and the order their names stand in: folder by folder as added, in each the
    // folder itself, the folders in it, the files in it, all as File Explorer shows them, then its subfolders the same way.
    // Names added one by one come first, in the order they came.
    public sealed partial class RenameList
    {
        /// <summary>The folders that were added, in the order they came.</summary>
        public AddedFolder[] Added { get; private set; } = Array.Empty<AddedFolder>();
        /// <summary>The added folder each name came with, counted from 1; 0 for a name added by itself. Null while no folder was added.</summary>
        public int[] AddedWith { get; private set; }
        /// <summary>Where each name stood in the order it was added, while the list is sorted another way; else null.</summary>
        int[] _addedAt;
        // A fresh import that lists each folder once ends with its already sorted
        // files. This applies only to those rows, until their names or order change.
        int _orderedFilesFrom = int.MaxValue;

        internal bool IsSorted => _addedAt != null;

        /// <summary>An empty list of this size that keeps what this one says of its added folders.</summary>
        RenameList Sized(int count, string[] names = null, int[] folders = null) => new RenameList(count, names, folders)
        {
            Added = Added, AddedWith = AddedWith == null ? null : new int[count], _addedAt = _addedAt == null ? null : new int[count], _leftOut = _leftOut
        };

        /// <summary>The same names, for a change of what is said of the added folders only.</summary>
        RenameList WithFolders(AddedFolder[] added, int[] addedWith)
        {
            var list = (RenameList)MemberwiseClone();
            list.Added = added;
            list.AddedWith = added.Length == 0 ? null : addedWith;
            list._byFolder = null;
            return list;
        }

        /// <summary>This list sorted: what <see cref="InOrder"/> gives, and the way back to the order the names were added in.</summary>
        internal RenameList Sorted(int[] order)
        {
            var list = InOrder(order);
            list._addedAt ??= order;
            return list;
        }

        internal RenameList AsAdded()
        {
            if (_addedAt == null) return this;
            int most = -1;
            foreach (int at in _addedAt) most = Math.Max(most, at);
            var place = new int[most + 1];
            for (int i = 0; i < Count; i++) place[_addedAt[i]] = i + 1;
            var order = new int[Count];
            int k = 0;
            foreach (int i in place)
                if (i > 0) order[k++] = i - 1;
            var list = InOrder(order);
            list._addedAt = null;
            return list;
        }

        /// <summary>More folders than this given by their own names at once are only names: a heading over each would double the list.</summary>
        internal const int FoldersApart = 20;

        /// <summary>
        /// The names from <paramref name="start"/> on have just come, with these folders among them: each is counted to
        /// the folder that brought it, and the list put in order.
        /// </summary>
        internal RenameList AddedWithFolders(int start, IReadOnlyList<AddedFolder> folders, CancellationToken ct)
        {
            if (Added.Length == 0 && folders.Count == 0 && Directories == 0) return this;
            var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var added = new List<AddedFolder>(Added);
            for (int k = 0; k < added.Count; k++) numbers[added[k].Path] = k + 1;
            foreach (var folder in folders)
                if (numbers.TryGetValue(folder.Path, out int known)) added[known - 1] = new AddedFolder(folder.Path, added[known - 1].Use | folder.Use, added[known - 1].Brought);
                else
                {
                    added.Add(folder);
                    numbers[folder.Path] = added.Count;
                }
            var with = new int[Count];
            if (AddedWith != null) Array.Copy(AddedWith, with, start);
            var alone = new List<int>();   // folders that came by themselves
            var inside = new (int Files, int Folders)?[Folders.Length];
            for (int i = start; i < Count; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                bool directory = IsDirectory(i);
                if (directory && added.Count > 0 && numbers.TryGetValue(PathOf(i), out int own) && (added[own - 1].Use & FolderUse.Self) != 0)
                {
                    with[i] = own;
                    continue;
                }
                int f = Folder[i];
                var (files, dirs) = inside[f] ??= Bringing(Folders[f].Path, added, numbers);
                with[i] = directory ? dirs : files;
                if (directory && dirs == 0 && alone.Count <= FoldersApart) alone.Add(i);
            }
            if (alone.Count <= FoldersApart)
                foreach (int i in alone)
                {
                    added.Add(new AddedFolder(PathOf(i), FolderUse.Self));
                    with[i] = added.Count;
                }
            if (added.Count == 0) return this;
            var came = new int[added.Count + 1];
            for (int i = start; i < Count; i++) came[with[i]]++;
            for (int k = 0; k < added.Count; k++)
                if (came[k + 1] > 0) added[k] = new AddedFolder(added[k].Path, added[k].Use, added[k].Brought + came[k + 1]);
            return WithFolders(added.ToArray(), with).InAddedOrder(ct);
        }

        // The added folder that brings in the files of a folder, and the one that brings in its folders: the nearest one above that does.
        static (int Files, int Folders) Bringing(string path, List<AddedFolder> added, Dictionary<string, int> numbers)
        {
            int files = 0, folders = 0, depth = 1;
            for (string at = path; at != null && (files == 0 || folders == 0); at = System.IO.Path.GetDirectoryName(at), depth++)
            {
                if (!numbers.TryGetValue(at, out int number)) continue;
                if (files == 0 && added[number - 1].Takes(false, depth)) files = number;
                if (folders == 0 && added[number - 1].Takes(true, depth)) folders = number;
            }
            return (files, folders);
        }

        internal static int Levels(string path)
        {
            int levels = path.EndsWith("\\", StringComparison.Ordinal) ? 0 : 1;
            foreach (char c in path)
                if (c == '\\') levels++;
            return levels;
        }

        bool IsAddedItself(int i, AddedFolder added)
        {
            if (!IsDirectory(i)) return false;
            string folder = Folders[Folder[i]].Path;
            return added.Path.Length == folder.Length + Name[i].Length + (folder.EndsWith("\\", StringComparison.Ordinal) ? 0 : 1) &&
                string.Equals(added.Path, PathOf(i), StringComparison.OrdinalIgnoreCase);
        }

        // The rows are put together from whole runs (the files of one folder, the folders of it): only the runs are sorted, and
        // the names in each, which mostly are in order already.
        RenameList InAddedOrder(CancellationToken ct)
        {
            var rank = FolderRanks();
            var runs = new List<(long Key, int Start, int Length)>();
            long previous = 0;
            int began = 0;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                int number = AddedWith[i];
                long key = number == 0 ? 0 : (long)number << 33 |
                    (IsAddedItself(i, Added[number - 1]) ? 0 : (long)rank[Folder[i]] << 1 | (IsDirectory(i) ? 0L : 1L));
                if (key != previous && i > 0)
                {
                    runs.Add((previous, began, i - began));
                    began = i;
                }
                previous = key;
            }
            if (Count > 0) runs.Add((previous, began, Count - began));
            var all = new ParallelOptions { CancellationToken = ct };
            // (the first run is that of the names added one by one, which stay as they came)
            int First() => runs.Count > 0 && runs[0].Key == 0 ? 1 : 0;
            // a folder read just now mostly stands as it should: nothing is made for it
            bool ordered = true;
            for (int r = 1; r < runs.Count && ordered; r++) ordered = runs[r - 1].Key < runs[r].Key;
            if (ordered && _orderedFilesFrom == 0) return this;
            if (ordered && Parallel.For(First(), runs.Count, all, (r, loop) =>
            {
                var run = runs[r];
                if (run.Start >= _orderedFilesFrom) return;
                if (!ParallelSort.Ordered(run.Start, run.Length, i => CompareNames(i - 1, i) <= 0, ct)) loop.Stop();
            }).IsCompleted) return this;

            runs.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Start.CompareTo(b.Start));
            var order = new int[Count];
            var blocks = new List<(int Start, int Length)>();
            int at = 0;
            for (int r = 0; r < runs.Count; r++)
            {
                var (key, start, length) = runs[r];
                for (int k = 0; k < length; k++) order[at + k] = start + k;
                if (r > 0 && key == runs[r - 1].Key) blocks[blocks.Count - 1] = (blocks[blocks.Count - 1].Start, blocks[blocks.Count - 1].Length + length);
                else blocks.Add((at, length));
                at += length;
            }
            Parallel.For(First(), blocks.Count, all, b => SortNames(order, blocks[b].Start, blocks[b].Length, ct));
            for (int i = 0; i < order.Length; i++)
                if (order[i] != i) return InOrder(order);
            return this;
        }

        int CompareNames(int a, int b)
        {
            int c = Organizer.LogicalComparer.Instance.Compare(Name[a], Name[b]);
            return c != 0 ? c : a.CompareTo(b);
        }

        void SortNames(int[] order, int start, int length, CancellationToken ct)
        {
            // Runs of a folder were joined in their original order. If the
            // first row is from the sorted tail, the entire block is from it.
            if (order[start] >= _orderedFilesFrom) return;
            if (ParallelSort.Ordered(start, length, k => CompareNames(order[k - 1], order[k]) < 0, ct)) return;
            var names = new int[length];
            Array.Copy(order, start, names, 0, length);
            ParallelSort.Sort(names, CompareNames);
            Array.Copy(names, 0, order, start, length);
        }

        // Each folder's place among the folders with names in the list: a folder before what is in it, side by side as File Explorer has them.
        int[] FolderRanks()
        {
            var rank = new int[Folders.Length];
            var used = new List<int>();
            for (int i = 0; i < Count; i++)
                if (AddedWith[i] > 0 && rank[Folder[i]] == 0)
                {
                    rank[Folder[i]] = -1;
                    used.Add(Folder[i]);
                }
            var order = used.ToArray();
            int Compare(int a, int b)
            {
                int c = ComparePlaces(Folders[a].Path, Folders[b].Path);
                return c != 0 ? c : a.CompareTo(b);
            }
            int k = 1;
            while (k < order.Length && Compare(order[k - 1], order[k]) < 0) k++;
            if (k < order.Length) ParallelSort.Sort(order, Compare);
            for (int r = 0; r < order.Length; r++) rank[order[r]] = r + 1;
            return rank;
        }

        internal static int ComparePlaces(string a, string b)
        {
            int at = 0, cut = 0, shared = Math.Min(a.Length, b.Length);
            for (; at < shared && a[at] == b[at]; at++)
                if (a[at] == '\\') cut = at + 1;
            if (at == shared && (a.Length == b.Length || (a.Length > shared ? a : b)[at] == '\\')) return a.Length.CompareTo(b.Length);
            string Part(string path)
            {
                int end = path.IndexOf('\\', cut);
                return end < 0 ? path.Substring(cut) : path.Substring(cut, end - cut);
            }
            return Organizer.LogicalComparer.Instance.Compare(Part(a), Part(b));
        }

        /// <summary>
        /// Another choice for an added folder: the names it no longer brings in leave. What it brings in now and did not
        /// before is added by the caller, so names taken off the list by hand stay off.
        /// </summary>
        internal RenameList Choose(int number, FolderUse use, CancellationToken ct)
        {
            var folder = new AddedFolder(Added[number - 1].Path, use);
            int top = Levels(folder.Path);
            var leaving = new List<int>();
            for (int i = 0; i < Count; i++)
                if (AddedWith[i] == number && !(IsAddedItself(i, folder) ? (use & FolderUse.Self) != 0
                    : folder.Takes(IsDirectory(i), Levels(Folders[Folder[i]].Path) - top + 1))) leaving.Add(i);
            var list = Without(leaving, ct);
            var added = (AddedFolder[])list.Added.Clone();
            // (with names gone, those left are all it brings in now)
            added[number - 1] = new AddedFolder(folder.Path, use, leaving.Count == 0 ? added[number - 1].Brought : list.NamesByFolder()[number]);
            return list.WithFolders(added, list.AddedWith);
        }

        /// <summary>This list without added folders and every name that came with them.</summary>
        internal RenameList WithoutFolders(Func<int, bool> leaves, CancellationToken ct = default)
        {
            // Removing individual names usually leaves every added folder in place.
            // Decide once per folder before walking the list again.
            ImportPoint(ct);
            var number = new int[Added.Length + 1];
            var kept = new List<AddedFolder>();
            for (int n = 1; n <= Added.Length; n++)
                if (!leaves(n))
                {
                    kept.Add(Added[n - 1]);
                    number[n] = kept.Count;
                }
            if (kept.Count == Added.Length) return this;
            var leaving = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                int n = AddedWith[i];
                if (n > 0 && number[n] == 0) leaving.Add(i);
            }
            var list = Without(leaving, ct);
            if (kept.Count == 0 && list.Count == 0) return Empty;
            return list.WithFolders(kept.ToArray(), Array.ConvertAll(list.AddedWith, n => number[n]));
        }

        /// <summary>How many names each added folder has in the list, by its number; at 0 those added one by one.</summary>
        internal int[] NamesByFolder(int[] shown = null)
        {
            if (shown == null && _byFolder != null) return _byFolder;
            var count = new int[Added.Length + 1];
            if (AddedWith == null) count[0] = shown?.Length ?? Count;
            else if (shown == null) foreach (int number in AddedWith) count[number]++;
            else foreach (int i in shown) count[AddedWith[i]]++;
            return shown == null ? _byFolder = count : count;
        }
        int[] _byFolder;   // (of the whole list: asked for with every letter of a rule)

        // After a rename or an undo the added folders are where their names are now: as far above a name as before.
        void FollowNames(RenameList before)
        {
            if (Added.Length == 0) return;
            var added = (AddedFolder[])Added.Clone();
            int missing = added.Length;
            for (int i = 0; i < Count && missing > 0; i++)
            {
                int number = AddedWith[i];
                if (number == 0 || !ReferenceEquals(added[number - 1], Added[number - 1])) continue;
                var folder = Added[number - 1];
                string path = PathOf(i);
                if (!before.IsAddedItself(i, folder))
                    for (int up = Levels(before.Folders[before.Folder[i]].Path) - Levels(folder.Path) + 1; up > 0; up--) path = System.IO.Path.GetDirectoryName(path);
                added[number - 1] = new AddedFolder(path, folder.Use, folder.Brought);
                missing--;
            }
            Added = added;
        }
    }
}
