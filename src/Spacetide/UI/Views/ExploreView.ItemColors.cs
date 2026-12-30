using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // With a chart that has a color for each item, the list has the same ones: a folder is found on the other side by its color.
    // Outside that folder the rows keep their normal file and folder colors.
    public partial class ExploreView
    {
        Func<int, int, int, uint> _itemColor;   // of a file or folder, by the place its item has in the folder on the chart, and how deep it is in that
        object[] _colorsOf;
        readonly Dictionary<int, int> _itemPlaces = new Dictionary<int, int>();
        int _nextPlace;

        /// <summary>The colors of the chart on show, for its key and for the list; null where they do not stand for items.</summary>
        Func<int, int, int, uint> ItemColors(uint[] palette) => _kind == ChartKind.Treemap ? (node, place, depth) => Treemap.BranchColour(place)
            : _charts[(int)_kind] is SunburstChart rings ? (node, place, depth) => rings.ItemColor(S.Tree, node, place, depth, 0)
            : (node, place, depth) => Visuals.NodeColor(S.Tree, node, ColorMode.Folder, place, depth, 0, palette);

        /// <summary>The list goes with the chart: called whenever the chart, its folder or its colors may be other ones.</summary>
        void ColorList(Func<int, int, int, uint> colors)
        {
            _itemColor = ChartCard.Visibility == Visibility.Visible ? colors : null;
            object[] now = null;
            if (_itemColor != null)
            {
                object[] of = { S.Tree, S.Tree.Version, S.Tree.Metric, S.Folder, Theme.Look, ShareBars.Coloring, Settings.Current.FolderColors, _kind == ChartKind.Treemap, _kind == ChartKind.Sunburst };
                now = new object[of.Length + 24];
                of.CopyTo(now, 0);
                for (int place = 0; place < 24; place++) now[of.Length + place] = _itemColor(S.Folder, place, 0);
            }
            if (KeyLights.Same(now, _colorsOf)) return;
            _colorsOf = now;
            _itemPlaces.Clear();
            _nextPlace = 0;
            _rows.Colors = Pinned.Colors = _itemColor == null ? null : ColorInList;
            foreach (var row in _rows.Rows.Realized) row.Recolor(_rows.Colors);
            Pinned.Refresh();
            UpdateFullInfo();
        }

#if TESTS
        internal KeyLights KeyForTest => _keyLights;
        internal Func<int, uint?> ListColorsForTest => _rows.Colors;
        internal IEnumerable<(uint Color, int Node)> KeyItemsForTest => _legendEntries.Select(entry => (entry.Color, entry.Node));
        internal IFolderChart ChartOnShowForTest => _charts[(int)_kind];
        internal void ChartsForTest(bool shown) => SetChartPaneVisible(shown);
#endif

        uint? ColorInList(int node)
        {
            var tree = S.Tree;
            if (_itemColor == null || tree == null || (uint)node >= (uint)tree.Count) return null;
            int depth = -1, at = node, item = node;
            for (; at >= 0 && at != S.Folder; at = tree.Parent[at], depth++) item = at;
            if (at < 0 || depth < 0) return null;
            if (!_itemPlaces.TryGetValue(item, out int place))
            {
                // (the rows come largest first, one after another, so the place after the last one is mostly the right one)
                int start = tree.ChildStart[S.Folder], count = tree.ChildCount[S.Folder];
                place = _nextPlace < count && tree.ChildList[start + _nextPlace] == item ? _nextPlace : 0;
                while (place < count && tree.ChildList[start + place] != item) place++;
                if (place == count) place = -1;
                _itemPlaces.Add(item, place);
                _nextPlace = place + 1;
            }
            return place < 0 ? (uint?)null : _itemColor(node, place, depth);
        }
    }
}
