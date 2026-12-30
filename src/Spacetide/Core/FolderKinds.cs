using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// The leading file types by space and by file count, including subfolders. Worked out once for a scan,
    /// beside the work of the page that shows it: one walk over the whole tree, a byte for each entry.
    /// </summary>
    internal sealed class FolderKinds
    {
        /// <summary>The share of a folder's space one kind needs for the folder to count as its.</summary>
        const double Most = 0.45;
        static readonly int Kinds = (int)FileCategory.Folder;

        readonly NativeArray<byte> _kinds;
        readonly long[] _onDisk = new long[Kinds], _sizes = new long[Kinds];   // of the whole scan
        readonly int _version;

        FolderKinds(FileTree tree, int version)
        {
            _kinds = Walk(tree, _onDisk, _sizes);
            _version = version;
        }

        /// <summary>How much space each kind of file takes in the whole scan, by the measure on show.  Null while nobody knows: it is
        /// worked out then, and <see cref="Ready"/> tells when it is.</summary>
        /// <param name="exact">Not as it was before the last change to the scan either.</param>
        internal static long[] Whole(FileTree tree, bool exact = false)
        {
            var known = tree.Kinds;
            bool current = known?._version == tree.Version;
            if (!current) Make(tree);
            return known == null || exact && !current ? null : tree.Metric == SizeMetric.Logical ? known._sizes : known._onDisk;
        }

        /// <summary>The kinds with any space in these sums, the one with the most first.</summary>
        internal static List<FileCategory> Largest(long[] sums)
        {
            var present = new List<FileCategory>();
            for (int k = 0; k < Kinds; k++) if (sums[k] > 0) present.Add((FileCategory)k);
            present.Sort((a, b) => sums[(int)b].CompareTo(sums[(int)a]));
            return present;
        }

        /// <summary>The kinds of a scan are there (told on a background thread).</summary>
        internal static event Action<FileTree> Ready;

        /// <summary>The kind that fills this folder; Folder while no kind does, or none is known yet.</summary>
        internal static FileCategory Of(FileTree tree, int folder, bool byCount = false)
        {
            var known = tree.Kinds;
            if (known == null || known._version != tree.Version) Make(tree);
            if (known == null || folder >= known._kinds.Length) return FileCategory.Folder;
            int both = known._kinds[folder];
            return (FileCategory)(byCount ? both >> 4 : both & 15);
        }

        // A picked folder can be the only row in the list. After each edit the index is
        // new, so do not page in every drive just to colour a handful of items.
        internal static FileCategory ForItem(FileTree tree, int folder, bool byCount = false)
        {
            if (tree.Kinds?._version == tree.Version || tree.LiveSession != null ||
                tree.Files[folder] + tree.Dirs[folder] > 128) return Of(tree, folder, byCount);
            if (tree.Files[folder] == 0) return FileCategory.Folder;
            var sums = new long[Kinds];
            foreach (int id in tree.Descendants(folder))
                if (!tree.IsDir(id)) sums[(int)FileTypes.Of(tree, id)] += byCount ? 1 : tree.Alloc[id];
            return Dominant(sums, 0);
        }

        /// <summary>How much space each kind of file takes in these folders and files; null when stopped.</summary>
        internal static long[] Sums(FileTree tree, IReadOnlyList<int> nodes, Func<bool> stopped)
        {
            var sums = new long[Kinds];
            var folders = new Stack<int>();
            void Add(int id)
            {
                if (tree.IsDir(id)) folders.Push(id);
                else sums[(int)FileTypes.Of(tree, id)] += tree.MetricOf(id);
            }
            for (int i = 0; i < nodes.Count; i++) Add(nodes[i]);
            while (folders.Count > 0)
            {
                if (stopped?.Invoke() == true) return null;
                int folder = folders.Pop(), start = tree.ChildStart[folder], count = tree.ChildCount[folder];
                for (int i = 0; i < count; i++) Add(tree.ChildList[start + i]);
            }
            return sums;
        }

        // The full walk also rolls this folder's totals into its parent's row.
        static FileCategory Dominant(long[] sums, int at)
        {
            long all = 0, largest = 0;
            int kind = 0;
            for (int k = 0; k < Kinds; k++)
            {
                long bytes = sums[at + k];
                all += bytes;
                if (bytes > largest) { largest = bytes; kind = k; }
                if (at > 0) sums[at - Kinds + k] += bytes;
            }
            return largest > 0 && largest >= all * Most ? (FileCategory)kind : FileCategory.Folder;
        }

        static void Make(FileTree tree)
        {
            if (tree.LiveSession != null || tree.MakingKinds) return;   // (a scan still running changes under the walk)
            int version = tree.Version;
            var walk = new Task(() =>
            {
                try { tree.Kinds = new FolderKinds(tree, version); }
                finally { tree.KindsWalk = null; }
                Ready?.Invoke(tree);
            });
            tree.KindsWalk = walk;
            walk.Start(TaskScheduler.Default);
        }

        /// <summary>From the top down and back up: a folder's sums are complete when the walk leaves it.</summary>
        static NativeArray<byte> Walk(FileTree t, long[] onDisk, long[] sizes)
        {
            var kinds = NativeArray<byte>.Allocate(t.Count);
            // The two categories fit in one byte per entry. Only the open ancestors need running counts.
            const byte empty = (byte)((int)FileCategory.Folder | (int)FileCategory.Folder << 4);
            var sums = new long[32 * Kinds];
            var counts = new long[sums.Length];
            var path = new List<(int Folder, int Next)>(32) { (t.Root, 0) };
            while (path.Count > 0)
            {
                int depth = path.Count - 1, at = depth * Kinds;
                var (folder, next) = path[depth];
                int start = t.ChildStart[folder], count = t.ChildCount[folder], inside = -1;
                for (; next < count; next++)
                {
                    int child = t.ChildList[start + next];
                    if (t.IsDir(child))
                    {
                        if (t.ChildCount[child] == 0) { kinds[child] = empty; continue; }
                        inside = child;
                        break;
                    }
                    int kind = (int)FileTypes.OfFile(t.Names, t.WideNames, t.NameStart[child], t.NameLen[child]);
                    sums[at + kind] += t.Alloc[child];
                    counts[at + kind]++;
                    sizes[kind] += t.Size[child];
                }
                if (inside >= 0)
                {
                    path[depth] = (folder, next + 1);
                    path.Add((inside, 0));
                    if (path.Count * Kinds > sums.Length)
                    {
                        Array.Resize(ref sums, sums.Length * 2);
                        Array.Resize(ref counts, sums.Length);
                    }
                    Array.Clear(sums, at + Kinds, Kinds);
                    Array.Clear(counts, at + Kinds, Kinds);
                    continue;
                }
                kinds[folder] = (byte)((int)Dominant(sums, at) | (int)Dominant(counts, at) << 4);
                path.RemoveAt(depth);
            }
            Array.Copy(sums, onDisk, Kinds);
            return kinds;
        }
    }
}
