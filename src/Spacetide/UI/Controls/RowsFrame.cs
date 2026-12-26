using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The box around rows of a list that belong together and are chosen as one, such as a kind of file and its extensions.  It lies
    /// behind the list, in the same place, and goes along as the list is scrolled.
    /// </summary>
    public sealed class RowsFrame : Border
    {
        ListView _list;
        ScrollContentPresenter _sight;   // what scrolls the rows, under the headers
        Panel _rows;
        int _first = -1, _last;

        public RowsFrame()
        {
            IsHitTestVisible = false;
            VerticalAlignment = VerticalAlignment.Top;
            BorderThickness = new Thickness(1);
            SetResourceReference(BackgroundProperty, "PickTint");
            SetResourceReference(BorderBrushProperty, "PickEdge");
            Visibility = Visibility.Collapsed;
        }

        internal void Attach(ListView list)
        {
            _list = list;
            list.LayoutUpdated += (s, e) => Place();
        }

        /// <summary>Puts the box around these rows, or takes it away (-1).</summary>
        internal void Around(int first, int last)
        {
            (_first, _last) = (first, last);
            Place();
        }

        void Place()
        {
            if (_rows == null)
            {
                _sight = GridColumns.ScrollOf(_list)?.Template.FindName("PART_ScrollContentPresenter", GridColumns.ScrollOf(_list)) as ScrollContentPresenter;
                if (_sight?.Content is DependencyObject items && VisualTreeHelper.GetChildrenCount(items) > 0) _rows = VisualTreeHelper.GetChild(items, 0) as Panel;
            }
            var row = _first < 0 || _rows == null || _rows.Children.Count == 0 ? null : _rows.Children[0] as FrameworkElement;
            int at = row == null ? -1 : _list.ItemContainerGenerator.IndexFromContainer(row);
            Visibility = at < 0 ? Visibility.Collapsed : Visibility.Visible;
            if (at < 0) return;
            var ground = (UIElement)Parent;
            double height = row.ActualHeight + row.Margin.Top + row.Margin.Bottom, top = row.TranslatePoint(new Point(), ground).Y + (_first - at) * height;
            Margin = new Thickness(0, top, 0, 0);
            Height = (_last - _first + 1) * height;
            var shown = new Rect(0, _sight.TranslatePoint(new Point(), ground).Y - top, _sight.ActualWidth, _sight.ActualHeight);
            if (!(Clip is RectangleGeometry clip) || clip.Rect != shown) Clip = new RectangleGeometry(shown);
        }
    }
}
