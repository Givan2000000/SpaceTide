using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // The files a list or a search is about, in color while all else is pale.  Where the tiles lie does not depend on it: when
    // others are lit their colors are worked out on a background thread, and the window's thread only paints them.  Or they
    // have the map for themselves (LitOnly), and are laid out anew.
    public sealed partial class TreemapChart
    {
        BitArray _lit;
        FileTree.LitFolders _litFolders;   // what each folder holds of them, while the map is drawn
        uint[] _tints;                     // each tile's color, and over it how many eighths of that are gone (8 = nothing in it is lit); null = all is in color
        LitPlan _plan;                     // the tiles as they lie, for the next ones
        CancellationTokenSource _lighting;
        bool _stale;                       // the tiles are where they belong and have new colors
        internal Task Lighting { get; private set; } = Task.CompletedTask;

        /// <summary>The files and folders in color while all else is dark; none given, everything is in color.</summary>
        /// <param name="folders">What the folders hold of it, where that is worked out already.</param>
        internal void Light(BitArray nodes, bool refresh = true, FileTree.LitFolders folders = null)
        {
            _lighting?.Cancel();
            _lit = nodes;
            if (nodes == null || folders != null) _litFolders = folders;
            if (!refresh) return;
            if (_dirty || _litOnly || !IsVisible || _paintSize != RenderSize || _tree == null) Refresh();
            else if (nodes != null) Lighting = LightLater();
            else
            {
                (_tints, _plan) = (null, null);
                Repaint();
            }
        }

        Spotlight _spot;

        /// <summary>Only the tiles of this color stay as they are; none given, all of them do.</summary>
        public void Spot(uint? color)
        {
            if (_spot.Set(color) && !_dirty) Repaint();
        }

        void Repaint()
        {
            _stale = true;
            InvalidateVisual();
        }

        /// <summary>The colors of the tiles as they lie, worked out away from the window; only the last ones asked for are painted.</summary>
        async Task LightLater()
        {
            using var stop = _lighting = new CancellationTokenSource();
            var (tree, lit, folders, plan, token) = (_tree, _lit, _litFolders, _plan ??= new LitPlan(this), stop.Token);
            try
            {
                var tints = await Task.Run(() =>
                {
                    if (folders?.Holds(tree, lit) != true) folders = new FileTree.LitFolders(tree, lit, token);
                    return plan.Tint(lit, folders, token);
                }, token);
                if (token.IsCancellationRequested) return;
                _litFolders = folders;
                if (_plan != plan) return;   // (laid out anew meanwhile, and lit then)
                _tints = tints;
                Repaint();
            }
            catch (OperationCanceledException) { }
            finally { if (_lighting == stop) _lighting = null; }
        }

        /// <summary>After the tiles were laid out: their colors at once.</summary>
        void LightNow()
        {
            _plan = null;
            _tints = null;
            if (_lit == null || _sole || _files.Found != null || _tree == null || _rects.Count == 0) return;
            if (_litFolders?.Holds(_tree, _lit) != true) _litFolders = new FileTree.LitFolders(_tree, _lit);
            _tints = (_plan = new LitPlan(this)).Tint(_lit, _litFolders, CancellationToken.None);
        }

        // ---- what is lit alone

        ChartFiles _files = ChartFiles.All;

        /// <summary>What is drawn of the folder on Explore: during a search what was found, alone, and nothing where nothing was.</summary>
        public ChartFiles Files
        {
            get => _files;
            set
            {
                if (_files == value) return;
                _files = value;
                LitOnly = value.Found != null;
                Light(value.Found, refresh: false);
                _legendRoot = -1;
            }
        }

        bool _litOnly, _sole;           // asked for; the tiles as they lie are so
        FileTree.LitFolders _alone;     // while they are laid out, and not within a folder that is lit itself

        /// <summary>What is lit has the whole map, and all else is left out: for a few files that would be specks among the rest.</summary>
        internal bool LitOnly
        {
            set
            {
                if (_litOnly == value) return;
                _litOnly = value;
                _dirty = true;
            }
        }

        // (with nothing of it in the folder on show, that is shown as it is: a list beside the map has chosen something elsewhere)
        void TakeLitOnly()
        {
            if (_lit == null || IsLit(_root, _root)) return;
            bool found = _files.Found != null;
            if (found) _litFolders = _files.Folders(_tree);
            else if (_litFolders?.Holds(_tree, _lit) != true) _litFolders = new FileTree.LitFolders(_tree, _lit);
            if (_litFolders.Bytes(_root) <= 0 && !found) return;
            _alone = _litFolders;
            _sole = true;
        }

        /// <summary>A folder, or one of those in it down to another, is lit itself.</summary>
        bool IsLit(int folder, int end)
        {
            if (_lit == null) return false;
            for (int v = end; v >= 0; v = _tree.Parent[v])
            {
                if (v < _lit.Length && _lit[v]) return true;
                if (v == folder) break;
            }
            return false;
        }

        long Weight(int node) => _alone == null || node < _lit.Length && _lit[node] ? _tree.MetricOf(node) : _tree.IsDir(node) ? _alone.Bytes(node) : 0;

        /// <summary>The file that gives a tile its color.</summary>
        int Stands(int node) => _alone != null && _tree.IsDir(node) && _alone.Largest(node) is int largest && largest >= 0 ? largest : node;

        /// <summary>The places of a folder's entries with anything lit in them, the largest first.</summary>
        int[] LitIn(int start, int count)
        {
            var places = new List<int>();
            var weights = new List<long>();
            for (int k = 0; k < count; k++)
                if (Weight(_tree.ChildList[start + k]) is long bytes && bytes > 0)
                {
                    places.Add(k);
                    weights.Add(-bytes);
                }
            var sorted = places.ToArray();
            Array.Sort(weights.ToArray(), sorted);
            return sorted;
        }

        int LitAt(int tile) => _tints == null ? 0 : (int)(_tints[tile] >> 24);

        int PaleAt(int tile)
        {
            if (!_spot.On) return LitAt(tile);
            Tinted(tile, out int pale);
            return pale;
        }

        /// <summary>A tile with the color it has now.</summary>
        Rc Tinted(int tile, out int pale)
        {
            var rc = _rects[tile];
            pale = LitAt(tile);
            if (_tints != null) rc.Color = 0xFF000000 | _tints[tile];
            if (_spot.On && rc is { Leaf: true, Node: >= -1 } && !_spot.Keeps(rc.Color)) pale = 8;
            return rc;
        }

        /// <summary>What a tile loses of its color for a share of it that is lit: less than a fiftieth is as good as nothing.</summary>
        internal static byte Paleness(long lit, long bytes) => (byte)(50 * (double)lit < bytes || bytes <= 0 ? 8 : Math.Min(7, 8 - Math.Round(8.0 * lit / bytes)));

        /// <summary>Something that is lit is large enough to be seen.</summary>
        internal bool ShowsLight
        {
            get
            {
                for (int i = 0; i < _rects.Count; i++)
                    if (LitAt(i) < 8 && _rects[i] is { Leaf: true, Node: >= -1 } tile && tile.W * tile.H >= 4) return true;
                return false;
            }
        }

        /// <summary>True for a folder in which nothing is lit.</summary>
        bool IsDark(int folder)
        {
            if (_tints == null && !_spot.On) return false;
            for (int i = folder + 1, end = _rects[folder].After; i < end; i++)
                if (_rects[i].Leaf && PaleAt(i) < 8) return false;
            return true;
        }

        /// <summary>Which color a file or folder has, on any thread.</summary>
        sealed class Grouping
        {
            readonly FileTree _tree;
            readonly ColorMode _mode;
            readonly long _now;
            readonly Dictionary<ulong, int> _slots;   // of the extensions, where these have the colors
            readonly int _colors;
            readonly byte[] _own;

            internal Grouping(FileTree tree, ColorMode mode, long now, Dictionary<ulong, int> slots, int colors, byte[] own) =>
                (_tree, _mode, _now, _slots, _colors, _own) = (tree, mode, now, slots == null ? null : new Dictionary<ulong, int>(slots), colors, own);

            internal bool ByBranch => _own == null && _slots == null && _mode == ColorMode.Folder;

            internal int Of(int node) => _own != null ? _own[_tree.IsDir(node) ? _tree.LargestLeaf(node) : node] : _slots != null ? _tree.IsDir(node) ? _colors : SlotForKey(_slots, ExtensionKey(_tree, node, out _, out _), _colors) :
                _mode == ColorMode.Type ? (int)KindOf(_tree, node) : _mode == ColorMode.Age ? FileTypes.AgeBucket(_tree.Modified[node], _now) : 0;
        }

        /// <summary>The tiles of one layout without their places: what their colors come from.</summary>
        sealed class LitPlan
        {
            struct Tile
            {
                public int Node, ChainEnd, After, Small;
                public long Bytes;
                public uint Color;
                public byte Group;
                public bool Leaf;
            }

            struct Sum
            {
                public long Lit, Most;
                public int From;   // the largest that is lit, which gives its color to a tile with little else lit
            }

            readonly FileTree _tree;
            readonly int _root;
            readonly Tile[] _tiles;
            readonly (int Folder, int From)[] _small;
            readonly Grouping _groups;
            readonly uint[] _colors;   // of the groups

            internal LitPlan(TreemapChart map)
            {
                (_tree, _root, _small, _groups) = (map._tree, map._root, map._small.ToArray(), map._grouping);
                _tiles = new Tile[map._rects.Count];
                for (int i = 0; i < _tiles.Length; i++)
                {
                    var rc = map._rects[i];
                    _tiles[i] = new Tile { Node = rc.Node, ChainEnd = rc.ChainEnd, After = rc.After, Small = rc.Small, Bytes = rc.Bytes, Color = rc.Color & 0xFFFFFF, Group = rc.Group, Leaf = rc.Leaf };
                }
                _colors = new uint[map.Groups];
                if (!_groups.ByBranch)
                    for (int i = 0; i < _colors.Length; i++) _colors[i] = map.GroupColour(i) & 0xFFFFFF;
            }

            internal uint[] Tint(BitArray lit, FileTree.LitFolders folders, CancellationToken stop)
            {
                var tints = new uint[_tiles.Length];
                var buckets = new List<int>();
                var wanted = new bool[_small.Length];
                int litTo = Is(_root) ? _tiles.Length : 0;   // up to here everything is in a folder that is lit itself
                for (int i = 0; i < _tiles.Length; i++)
                {
                    ref var tile = ref _tiles[i];
                    tints[i] = tile.Color;
                    if (i < litTo || tile.Node < -1) continue;
                    if (!tile.Leaf)
                    {
                        if (IsWhole(tile)) litTo = tile.After;
                    }
                    else if (tile.Node < 0)
                    {
                        buckets.Add(i);
                        wanted[tile.Small] = folders.Bytes(_small[tile.Small].Folder) > 0;
                    }
                    else
                    {
                        long bytes = _tree.MetricOf(tile.Node);
                        var part = In(tile.Node, bytes);
                        Fade(i, part.Bytes, bytes, part.From);
                    }
                }
                var sums = new Sum[_small.Length][];
                Parallel.For(0, _small.Length, new ParallelOptions { CancellationToken = stop }, at =>
                {
                    if (wanted[at]) sums[at] = AddUp(_small[at].Folder, _small[at].From);
                });
                foreach (int i in buckets)
                {
                    var sum = sums[_tiles[i].Small]?[_tiles[i].Group] ?? default;
                    Fade(i, sum.Lit, _tiles[i].Bytes, sum.Lit > 0 ? sum.From : -1);
                }
                return tints;

                bool Is(int node) => (uint)node < (uint)lit.Length && lit[node];

                // (its box stands for a chain of folders, the last being the one whose files are in it)
                bool IsWhole(in Tile folder)
                {
                    int v = folder.ChainEnd;
                    while (v != folder.Node && v >= 0 && !Is(v)) v = _tree.Parent[v];
                    return Is(v);
                }

                (long Bytes, int From) In(int node, long bytes) =>
                    Is(node) ? (bytes, node) : _tree.IsDir(node) ? (Math.Min(bytes, folders.Bytes(node)), folders.Largest(node)) : (0, -1);

                // a tile of which only a part is lit has the color of that part
                void Fade(int i, long part, long bytes, int from)
                {
                    uint pale = Paleness(part, bytes);
                    if (pale > 0 && from >= 0 && !_groups.ByBranch) tints[i] = _colors[_groups.Of(from)];
                    tints[i] |= pale << 24;
                }

                Sum[] AddUp(int folder, int from)
                {
                    var into = new Sum[_colors.Length];
                    for (int k = _tree.ChildStart[folder] + from, end = _tree.ChildStart[folder] + _tree.ChildCount[folder]; k < end; k++)
                    {
                        int node = _tree.ChildList[k];
                        var part = In(node, _tree.MetricOf(node));
                        if (part.Bytes <= 0) continue;
                        ref var sum = ref into[_groups.Of(node)];
                        sum.Lit += part.Bytes;
                        if (part.Bytes > sum.Most) (sum.Most, sum.From) = part;
                    }
                    return into;
                }
            }
        }
    }
}
