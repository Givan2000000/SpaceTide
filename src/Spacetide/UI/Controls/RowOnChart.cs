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
        object _row;
        bool _shown;

        /// <param name="nodeOf">The file or folder of a row; -1 for a row without one.</param>
        /// <param name="show">Outlines it on the chart; -1 takes the outline off.</param>
        internal static void Follow(ItemsControl list, Func<object, int> nodeOf, Action<int> show) => new RowOnChart(list, nodeOf, show);

        RowOnChart(ItemsControl list, Func<object, int> nodeOf, Action<int> show)
        {
            (_nodeOf, _show) = (nodeOf, show);
            _rest.Tick += (s, e) =>
            {
                _rest.Stop();
                int node = _nodeOf(_row);
                if (node < 0) return;
                _shown = true;
                _show(node);
            };
            list.PreviewMouseMove += (s, e) => Over(RowAt(e.OriginalSource as DependencyObject));
            list.MouseLeave += (s, e) => Over(null);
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
            if (_shown) _show(-1);
            _shown = false;
            if (row != null) _rest.Start();
        }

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
