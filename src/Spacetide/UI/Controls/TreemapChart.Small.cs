using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // What is too small for a tile of its own, added up by color.  Of the entries a map goes through nearly all are these,
    // most of them in a few folders with a hundred thousand files each.
    public sealed partial class TreemapChart
    {
        struct SmallItems
        {
            public long Bytes;
            public int Count;

            public void Add(long bytes, int items)
            {
                Bytes += bytes;
                Count += items;
            }
        }

        const int Many = 512;   // entries of a folder from which on its sums are kept

        // The maps of all pages show the same scan, so what one of them adds up serves the others, at any size.
        static readonly Dictionary<(int Folder, ColorMode Mode), SmallItems[]> _sums = new Dictionary<(int, ColorMode), SmallItems[]>();
        static readonly WeakReference<FileTree> _sumsOf = new WeakReference<FileTree>(null);
        static int _sumsVersion;
        static SizeMetric _sumsMetric;

        /// <summary>Adds the entries of a folder from one on, the largest being first, to what is too small for a tile.</summary>
        unsafe void AddSmall(int folder, int from, SmallItems* small, int groups)
        {
            int start = _tree.ChildStart[folder], count = _tree.ChildCount[folder];
            SmallItems[] sums;
            if (!Keeps || from > count / 2) sums = AddUp(_tree, _grouping, start + from, start + count, groups);
            else
            {
                StartSums();
                if (!_sums.TryGetValue((folder, Mode), out sums)) _sums.Add((folder, Mode), sums = AddUp(_tree, _grouping, start, start + count, groups));
                for (int k = start; k < start + from; k++)
                    if (_tree.MetricOf(_tree.ChildList[k]) is long bytes && bytes > 0) small[ColourGroup(_tree.ChildList[k])].Add(-bytes, -1);
            }
            for (int g = 0; g < groups; g++) small[g].Add(sums[g].Bytes, sums[g].Count);
        }

        /// <summary>By age and by extension a sum holds for this day and this legend only.</summary>
        bool Keeps => !_extensionLayout && !Painted && Mode != ColorMode.Age;

        void StartSums()
        {
            if (_sumsOf.TryGetTarget(out var tree) && tree == _tree && _sumsVersion == tree.Version && _sumsMetric == tree.Metric) return;
            _sums.Clear();
            _sumsOf.SetTarget(_tree);
            (_sumsVersion, _sumsMetric) = (_tree.Version, _tree.Metric);
        }

        static SmallItems[] AddUp(FileTree tree, Grouping grouping, int from, int to, int groups)
        {
            var sums = new SmallItems[groups];
            void Range(int first, int end, SmallItems[] into)
            {
                for (int k = first; k < end; k++)
                    if (tree.MetricOf(tree.ChildList[k]) is long bytes && bytes > 0) into[grouping.Of(tree.ChildList[k])].Add(bytes, 1);
            }
            if (to - from < 8 * Many) Range(from, to, sums);
            else Parallel.ForEach(Partitioner.Create(from, to, 4 * Many), () => new SmallItems[groups], (range, state, own) =>
            {
                Range(range.Item1, range.Item2, own);
                return own;
            }, own =>
            {
                lock (sums)
                    for (int g = 0; g < groups; g++) sums[g].Add(own[g].Bytes, own[g].Count);
            });
            return sums;
        }

        // ---- the first map of a large scan

        const int Large = 1 << 20;   // files from which on it is not left to the window
        static readonly WeakReference<FileTree> _readOf = new WeakReference<FileTree>(null);
        static readonly HashSet<(int Root, ColorMode Mode)> _read = new HashSet<(int, ColorMode)>();
        bool _reading;

        /// <summary>The first map goes through parts of a scan nothing has read yet, and Windows may have to fetch them from the disk.  That is
        /// done away from the window, which keeps what it shows until the map can be drawn at once.</summary>
        bool ReadsFirst()
        {
            if (_reading) return true;
            if (_tree == null || _root < 0 || _tree.LiveSession != null || _tree.Files[_root] < Large || ActualWidth < 10 || ActualHeight < 10) return false;
            if (!_readOf.TryGetTarget(out var of) || of != _tree)
            {
                _read.Clear();
                _readOf.SetTarget(_tree);
            }
            if (!_read.Add((_root, Mode))) return false;
            ReadAhead();
            return true;
        }

        async void ReadAhead()
        {
            _reading = true;
            var (tree, root, mode, version, metric) = (_tree, _root, Mode, _tree.Version, _tree.Metric);
            var (grouping, groups, tile) = (new Grouping(tree, mode, DateTime.UtcNow.ToFileTimeUtc(), null, 0, Own?.GroupOf), Groups, LeastTile * tree.MetricOf(root) / (ActualWidth * ActualHeight));
            var sums = new List<(int Folder, SmallItems[] Items)>();
            void Read(int folder, int depth)
            {
                int start = tree.ChildStart[folder], count = tree.ChildCount[folder];
                for (int k = 0; k < count; k++)
                {
                    int node = tree.ChildList[start + k];
                    if (tree.MetricOf(node) < tile)
                    {
                        if (count - k >= Many) sums.Add((folder, AddUp(tree, grouping, start, start + count, groups)));
                        else AddUp(tree, grouping, start + k, start + count, groups);
                        return;
                    }
                    if (tree.IsDir(node) && depth < DefaultDepth) Read(node, depth + 1);
                    else grouping.Of(node);
                }
            }
            try { await Task.Run(() => Read(root, 0)); }
            finally
            {
                _reading = false;
                if (tree == _tree && version == tree.Version && metric == tree.Metric && mode == Mode && Keeps)
                {
                    StartSums();
                    foreach (var (folder, items) in sums) _sums[(folder, mode)] = items;
                }
                Refresh();
            }
        }
    }
}
