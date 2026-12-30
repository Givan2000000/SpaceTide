using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a chart draws of a scan: all of it, or during a search just what was found.  A folder is then as large as what was
    /// found in it, and one with nothing found in it is left out.  The charts of a page share one, so it is worked out once.
    /// </summary>
    public sealed class ChartFiles
    {
        internal static readonly ChartFiles All = new ChartFiles();

        /// <summary>What was found, and everything in the folders that were found; null for all of the scan.</summary>
        internal readonly BitArray Found;
        readonly FileTree _scan;
        FileTree.LitFolders _folders;
        readonly Dictionary<int, int[]> _places;   // by folder: which of its entries are drawn, the largest first
        readonly DispatcherTimer _rest;            // lets both go once nothing was drawn for a while: they are large
        bool _used;
        WeakReference _summed;
        int _version;
        SizeMetric _metric;
        Dictionary<int, long> _totals;

        ChartFiles() { }

        /// <param name="scan">The scan that was searched.</param>
        /// <param name="folders">What its folders hold of it, where that is worked out already.</param>
        internal ChartFiles(FileTree scan, BitArray found, FileTree.LitFolders folders = null)
        {
            (_scan, Found, _folders, _places) = (scan, found, folders, new Dictionary<int, int[]>());
            _rest = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            _rest.Tick += (s, e) =>
            {
                if (!_used) LetGo();
                _used = false;
            };
            if (folders != null) Keep();
        }

        /// <summary>False while a newer scan is shown than the one searched: its own answer is on the way, and until then a chart
        /// keeps the picture it has.</summary>
        internal bool Fits(FileTree tree) => Found == null || tree?.Source == _scan;

        internal void LetGo()
        {
            _rest?.Stop();
            _folders = null;
            _places?.Clear();
            _totals = null;
            _summed = null;
        }

        void Keep()
        {
            _used = true;
            if (!_rest.IsEnabled) _rest.Start();
        }

        internal FileTree.LitFolders Folders(FileTree tree)
        {
            if (_folders?.Holds(tree, Found) != true)
            {
                _places.Clear();
                _folders = new FileTree.LitFolders(tree, Found);
            }
            Keep();
            return _folders;
        }

        bool Has(int node) => node < Found.Length && Found[node];

        /// <summary>Everything in the folder is drawn.</summary>
        internal bool AllOf(int folder) => Found == null || Has(folder);

        /// <summary>How large a file or folder is drawn.</summary>
        internal long Bytes(FileTree tree, int node) => Found == null || Has(node) ? tree.MetricOf(node) : tree.IsDir(node) ? Folders(tree).Bytes(node) : 0;

        /// <summary>How many files a folder has on the chart.</summary>
        internal int Files(FileTree tree, int folder) => Found == null || Has(folder) ? tree.Files[folder] : Folders(tree).Files(folder);

        /// <summary>When a file, or the newest of the files that a folder has on the chart, was last changed.</summary>
        internal long Changed(FileTree tree, int node) => Found == null || Has(node) || !tree.IsDir(node) ? tree.Modified[node] : Folders(tree).Newest(node);

        /// <summary>The entries of a folder that are drawn, the largest first.</summary>
        internal ChartEntries In(FileTree tree, int folder)
        {
            if (Found == null || Has(folder)) return new ChartEntries(tree, folder, null);
            var folders = Folders(tree);
            if (!_places.TryGetValue(folder, out var places)) _places.Add(folder, places = Places(tree, folder, folders));
            return new ChartEntries(tree, folder, places);
        }

        /// <summary>What the entries of a folder from one on come to.</summary>
        internal long Rest(FileTree tree, ChartEntries entries, int from)
        {
            // A search already counted the selected children. A full folder can take space
            // of its own, so keep the children's sum separately for long lists.
            int folder = entries.Folder;
            if (from < entries.Count / 2 && (entries.Count >= 4096 || !AllOf(folder)))
            {
                long total = AllOf(folder) ? Children(tree, folder, entries) : Folders(tree).Bytes(folder);
                for (int k = 0; k < from; k++) total -= Bytes(tree, entries[k]);
                return total;
            }
            long sum = 0;
            for (int k = from; k < entries.Count; k++) sum += Bytes(tree, entries[k]);
            return sum;
        }

        long Children(FileTree tree, int folder, ChartEntries entries)
        {
            // All is shared by the charts. It must not keep a previous scan alive.
            if (_summed?.Target != tree || _version != tree.Version || _metric != tree.Metric)
            {
                _summed = new WeakReference(tree);
                _version = tree.Version;
                _metric = tree.Metric;
                _totals = new Dictionary<int, long>();
            }
            if (_totals.TryGetValue(folder, out long sum)) return sum;
            var bytes = tree.MetricArray;
            for (int k = 0; k < entries.Count; k++) sum += bytes[entries[k]];
            return _totals[folder] = sum;
        }

        // What was found itself is in order as the folder is.  Only folders with a part of them found come at another place.
        int[] Places(FileTree tree, int folder, FileTree.LitFolders folders)
        {
            if (folders.Files(folder) == 0 && folders.Bytes(folder) == 0) return Array.Empty<int>();
            int start = tree.ChildStart[folder], count = tree.ChildCount[folder];
            var whole = new List<int>();
            var parts = new List<int>();
            for (int k = 0; k < count; k++)
            {
                int node = tree.ChildList[start + k];
                if (Has(node)) whole.Add(k);
                else if (tree.IsDir(node) && (folders.Files(node) > 0 || folders.Bytes(node) > 0)) parts.Add(k);
            }
            if (parts.Count == 0) return whole.ToArray();
            // Sort only partially selected folders. Keep scan order on ties, including
            // where one of those folders and a whole item have the same size.
            var sizes = new long[parts.Count];
            for (int i = 0; i < sizes.Length; i++) sizes[i] = folders.Bytes(tree.ChildList[start + parts[i]]);
            var order = ParallelSort.ByKey(sizes, Comparer<long>.Default, descending: true);
            var all = new int[whole.Count + parts.Count];
            int w = 0;
            for (int p = 0; p < parts.Count; p++)
            {
                int i = order?[p] ?? p, part = parts[i];
                while (w < whole.Count)
                {
                    long size = tree.MetricOf(tree.ChildList[start + whole[w]]);
                    if (size < sizes[i] || size == sizes[i] && whole[w] > part) break;
                    all[p + w] = whole[w];
                    w++;
                }
                all[p + w] = part;
            }
            whole.CopyTo(w, all, parts.Count + w, whole.Count - w);
            return all;
        }

        /// <summary>The last of a chain of folders that each hold nothing but the next; the folder itself where it holds more.</summary>
        internal int ChainEnd(FileTree tree, int folder)
        {
            for (;;)
            {
                var entries = In(tree, folder);
                int only = -1;
                for (int k = 0; k < entries.Count; k++)
                {
                    int node = entries[k];
                    if (Bytes(tree, node) <= 0) continue;
                    if (only >= 0 || !tree.IsDir(node) || tree.ChildCount[node] == 0) return folder;
                    only = node;
                }
                if (only < 0) return folder;
                folder = only;
            }
        }

        /// <summary>The color of a file or folder; a folder has the kind and the age of what is drawn of it.</summary>
        internal uint Color(FileTree tree, int node, ColorMode mode, int branch, int depth, long now, uint[] palette) =>
            mode == ColorMode.Folder || AllOf(node) || !tree.IsDir(node) ? Visuals.NodeColor(tree, node, mode, branch, depth, now, palette)
                : Visuals.NodeColor(tree, node, mode, branch, depth, now, palette, Folders(tree).Largest(node), Folders(tree).Newest(node));

        /// <summary>What a chart says where it has nothing to draw.</summary>
        internal string Nothing(FileTree tree, int folder) =>
            Found != null && Files(tree, folder) == 0 && !OnlyEmptyFolders(tree) ? Words.Get("Nothing found") : Visuals.Nothing(tree, folder);

        bool OnlyEmptyFolders(FileTree tree) => Found.Length > 0 && Files(tree, tree.Root) == 0;

        /// <summary>"45% of this folder"; of what was found the share alone, as it is not one of the folder.</summary>
        internal string Share(double part) => Found != null ? Format.Percent(part) : string.Format(Words.Get("{0} of this folder"), Format.Percent(part));
    }

    /// <summary>The entries of a folder that a chart draws, the largest first.</summary>
    readonly struct ChartEntries
    {
        readonly NativeArray<int> _list;
        readonly int _start;
        readonly int[] _places;
        internal readonly int Count, Folder;

        internal ChartEntries(FileTree tree, int folder, int[] places)
        {
            (_list, _start, _places) = (tree.ChildList, tree.ChildStart[folder], places);
            Folder = folder;
            Count = places?.Length ?? tree.ChildCount[folder];
        }

        internal int this[int k] => _list[_start + Place(k)];

        /// <summary>Where it stands among all that is in the folder: its color goes by that, so a search changes none.</summary>
        internal int Place(int k) => _places == null ? k : _places[k];
    }
}
