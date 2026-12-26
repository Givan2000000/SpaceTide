using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// What fills a folder: the kind of file that takes most of the space in it and below it.  Worked out once for a scan,
    /// beside the work of the page that shows it: one walk over the whole tree, a byte for each entry.
    /// </summary>
    internal sealed class FolderKinds
    {
        /// <summary>The share of a folder's space one kind needs for the folder to count as its.</summary>
        const double Most = 0.45;
        static readonly int Kinds = (int)FileCategory.Folder;

        readonly NativeArray<byte> _kinds;
        readonly long[] _totals = new long[Kinds];
        readonly int _version;

        FolderKinds(FileTree tree, int version)
        {
            _kinds = Walk(tree, _totals);
            _version = version;
        }

        /// <summary>The kinds there are in the whole scan, the one with the most space first; null while that is not known.</summary>
        internal static List<FileCategory> Present(FileTree tree)
        {
            var totals = tree?.Kinds?._totals;
            if (totals == null) return null;
            var present = new List<FileCategory>();
            for (int k = 0; k < Kinds; k++) if (totals[k] > 0) present.Add((FileCategory)k);
            present.Sort((a, b) => totals[(int)b].CompareTo(totals[(int)a]));
            return present;
        }

        /// <summary>The kinds of a scan are there (told on a background thread).</summary>
        internal static event Action<FileTree> Ready;

        /// <summary>The kind that fills this folder; Folder while no kind does, or none is known yet.</summary>
        internal static FileCategory Of(FileTree tree, int folder)
        {
            var known = tree.Kinds;
            if (known == null || known._version != tree.Version) Make(tree);
            return known != null && folder < known._kinds.Length ? (FileCategory)known._kinds[folder] : FileCategory.Folder;
        }

        // A picked folder can be the only row in the list. After each edit the index is
        // new, so do not page in every drive just to colour a handful of items.
        internal static FileCategory ForItem(FileTree tree, int folder)
        {
            if (tree.Kinds?._version == tree.Version || tree.LiveSession != null ||
                tree.Files[folder] + tree.Dirs[folder] > 128) return Of(tree, folder);
            if (tree.Files[folder] == 0) return FileCategory.Folder;
            var sums = new long[Kinds];
            foreach (int id in tree.Descendants(folder))
                if (!tree.IsDir(id)) sums[(int)FileTypes.Of(tree, id)] += tree.Alloc[id];
            return Dominant(sums, 0);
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
            tree.MakingKinds = true;
            int version = tree.Version;
            Task.Run(() =>
            {
                try { tree.Kinds = new FolderKinds(tree, version); }
                finally { tree.MakingKinds = false; }
                Ready?.Invoke(tree);
            });
        }

        /// <summary>From the top down and back up: a folder's sums are complete when the walk leaves it.</summary>
        static NativeArray<byte> Walk(FileTree t, long[] totals)
        {
            var kinds = NativeArray<byte>.Allocate(t.Count);
            var sums = new long[32 * Kinds];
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
                        if (t.ChildCount[child] == 0) { kinds[child] = (byte)FileCategory.Folder; continue; }
                        inside = child;
                        break;
                    }
                    sums[at + (int)FileTypes.Of(t, child)] += t.Alloc[child];
                }
                if (inside >= 0)
                {
                    path[depth] = (folder, next + 1);
                    path.Add((inside, 0));
                    if (path.Count * Kinds > sums.Length) Array.Resize(ref sums, sums.Length * 2);
                    Array.Clear(sums, at + Kinds, Kinds);
                    continue;
                }
                kinds[folder] = (byte)Dominant(sums, at);
                path.RemoveAt(depth);
            }
            Array.Copy(sums, totals, Kinds);
            return kinds;
        }
    }
}
