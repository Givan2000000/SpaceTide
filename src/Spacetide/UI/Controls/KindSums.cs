using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>How much space each kind of file takes in what a part of the window shows: known at once where there is little in it, else
    /// worked out beside the page.  All of a scan is counted once for everyone who asks (<see cref="FolderKinds"/>).</summary>
    sealed class KindSums
    {
        const int AtOnce = 20000;      // (this many files take a fraction of a millisecond)

        int _asked;     // (counts on when it is dropped too: a sum still under way is then an old one)
        FileTree _tree;
        (int Folder, int Version, SizeMetric Metric) _of;
        long[] _last;   // of one folder

        internal void Drop()
        {
            _asked++;
            (_tree, _last) = (null, null);
        }

        /// <summary>All of one folder.  While it is counted, the numbers of the one before stay, or those of the scan before its last change.</summary>
        /// <param name="counted">They are known, and can be asked for again.</param>
        internal long[] In(FileTree tree, int folder, Action counted)
        {
            if (folder < 0 || tree.LiveSession != null) return null;   // (a scan still running changes under the walk)
            var now = (folder, tree.Version, tree.Metric);
            if (_tree == tree && _of == now && _last != null) return _last;
            if (_tree != tree) _last = null;
            var sums = Of(tree, new[] { folder }, later =>
            {
                (_tree, _of, _last) = (tree, now, later);
                counted();
            });
            if (sums != null) (_tree, _of, _last) = (tree, now, sums);
            return sums ?? _last ?? FolderKinds.Whole(tree);
        }

        /// <summary>A kind's share of it; null where it is not known, and for the only one there is.</summary>
        internal static string Share(long[] sums, FileCategory kind)
        {
            if (sums == null) return null;
            long own = sums[(int)kind], all = sums.Sum();
            return own == all ? null : Format.Percent(own / (double)all);
        }

        /// <param name="later">Is given the sums that were not known at once, unless something else was asked for meanwhile.</param>
        internal long[] Of(FileTree tree, IReadOnlyList<int> nodes, Action<long[]> later)
        {
            int asked = ++_asked;
            long items = 0;
            foreach (int node in nodes) items += tree.IsDir(node) ? tree.Files[node] + tree.Dirs[node] : 1;
            if (items <= AtOnce) return FolderKinds.Sums(tree, nodes, null);
            Func<long[]> work = () => FolderKinds.Sums(tree, nodes, () => Volatile.Read(ref _asked) != asked);
            Task<long[]> counted;
            if (nodes.Count == 1 && nodes[0] == tree.Root)
            {
                if (FolderKinds.Whole(tree, exact: true) is { } whole) return whole;
                var walk = tree.KindsWalk ?? Task.CompletedTask;
                counted = walk.ContinueWith(_ => FolderKinds.Whole(tree, exact: true) ?? work(), TaskScheduler.Default);
            }
            else counted = Task.Run(work);
            counted.ContinueWith(sums =>
            {
                if (_asked == asked && sums.Status == TaskStatus.RanToCompletion && sums.Result != null) later(sums.Result);
            }, TaskScheduler.FromCurrentSynchronizationContext());
            return null;
        }
    }
}
