using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The row of a list that the mouse rests on is outlined on the chart beside the list, so it can be found there without
    /// being chosen.  Only a row that the mouse rests on: a chart does not flicker while the mouse crosses the list.
    /// </summary>
    sealed class RowOnChart
    {
        readonly Func<object, int> _nodeOf;
        readonly Action<int> _show;
        readonly DispatcherTimer _rest = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(90) };
        readonly bool _hold;
        object _row;
        bool _shown;

        /// <param name="nodeOf">The file or folder of a row; -1 for a row without one.</param>
        /// <param name="show">Outlines it on the chart; -1 takes the outline off.</param>
        /// <param name="hold">For what changes all of the chart: it stays until the mouse rests on another row or off the list.</param>
        internal static RowOnChart Follow(ItemsControl list, Func<object, int> nodeOf, Action<int> show, bool hold = false) => new RowOnChart(list, nodeOf, show, hold);

        RowOnChart(ItemsControl list, Func<object, int> nodeOf, Action<int> show, bool hold)
        {
            (_nodeOf, _show, _hold) = (nodeOf, show, hold);
            _rest.Tick += (s, e) => Rested();
            list.PreviewMouseMove += (s, e) => Over(RowAt(e.OriginalSource as DependencyObject));
            list.MouseLeave += (s, e) => Over(null);
        }

        void Rested()
        {
            _rest.Stop();
            int node = _row == null ? -1 : _nodeOf(_row);
            if (node < 0 && !_shown) return;
            _shown = node >= 0;
            _show(node);
        }

        object RowAt(DependencyObject at)
        {
            while (at != null && at is not ListBoxItem) at = at is Visual or Visual3D ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at);
            return (at as ListBoxItem)?.Content;
        }

        void Over(object row)
        {
            if (ReferenceEquals(row, _row)) return;
            _row = row;
            _rest.Stop();
            if (_shown && !_hold)
            {
                _shown = false;
                _show(-1);
            }
            if (row != null || _shown) _rest.Start();
        }

#if TESTS
        /// <summary>As if the mouse rested on this row; null for none.</summary>
        internal void PointForTest(object row)
        {
            Over(row);
            Rested();
        }
#endif

        /// <summary>Outlines a file or folder, or the smallest folder around it that the chart draws.</summary>
        internal static void Outline(IFolderChart chart, FileTree tree, int root, int node)
        {
            if (tree != null && ((FrameworkElement)chart).IsVisible)
                for (int at = node; at >= 0 && at != root; at = tree.Parent[at])
                    if (chart.ShowHover(at, fromList: true)) return;
            chart.ShowHover(-1, fromList: true);
        }
    }
}
