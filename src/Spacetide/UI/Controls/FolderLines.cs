using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>How a list with open folders shows which of them a row is in.</summary>
    internal enum FolderLevels { Lines, Colors, Shades, Names, None }

    /// <summary>
    /// Shows in a list of folders that open which of them each row is in.  A line goes down from the open folder that is chosen, or
    /// that the chosen item is in; those of all the others show faintly while the mouse is over the list.  Shades or colored names
    /// can do it instead (Settings).  The rows draw this with their bars (<see cref="RowBar"/>): no row has a part more for it.
    /// </summary>
    internal sealed class FolderLines
    {
        static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(FolderLines), typeof(FolderLines),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
        internal static FolderLines Of(DependencyObject row) => (FolderLines)row.GetValue(OfProperty);

        static readonly string[] Inks = { "Documents", "Images", "Audio", "Archives", "Video", "Apps" };

        /// <summary>The color of the name of a row that is this deep, or null where names are not colored for it.</summary>
        internal static string Ink(int level) => level > 0 && Settings.Current.FolderLevels == FolderLevels.Names ? "NameInk" + Inks[(level - 1) % Inks.Length] : null;

        readonly ListView _list;
        readonly GridViewColumn _names;
        readonly Func<int, int> _level;
        readonly double _step, _arrow;
        Panel _rows;
        bool _over, _known;
        int _lit = -1, _from, _to;   // the level whose line is lit, and the rows found so far that are in that folder

        /// <param name="level">How deep the row at this place is.</param>
        /// <param name="step">How much further in each level begins.</param>
        /// <param name="arrow">Where the arrow that opens a folder has its middle, from where its level begins.</param>
        internal FolderLines(ListView list, GridViewColumn names, Func<int, int> level, double step, double arrow)
        {
            (_list, _names, _level, _step, _arrow) = (list, names, level, step, arrow);
            list.SetValue(OfProperty, this);
            list.MouseEnter += (s, e) => Over(true);
            list.MouseLeave += (s, e) => Over(false);
            list.SelectionChanged += (s, e) =>
            {
                var (lit, from, to) = (_lit, _from, _to);
                Find();
                if (_lit == lit && _from >= from && _from < to) (_from, _to) = (from, to);   // (another item in the same folder)
                else Redraw();
            };
            ((INotifyCollectionChanged)list.Items).CollectionChanged += (s, e) =>
            {
                _known = false;
                Redraw();
            };
        }

        internal void Over(bool over)
        {
            _over = over;
            Redraw();
        }

        /// <summary>The folder that is chosen, where it is open, or the one the chosen item is in.</summary>
        void Find()
        {
            int at = _list.SelectedIndex, count = _list.Items.Count;
            _known = true;
            (_lit, _from, _to) = (-1, 0, 0);
            if (at < 0 || at >= count) return;
            int level = _level(at);
            bool open = at + 1 < count && _level(at + 1) > level;
            (_lit, _from, _to) = open ? (level, at + 1, at + 2) : (level - 1, at, at + 1);
        }

        /// <summary>Whether the row is in that folder.  Looked for only as far as the rows in sight.</summary>
        bool InLit(int row)
        {
            if (!_known) Find();
            if (_lit < 0) return false;
            int count = _list.Items.Count;
            while (row < _from && _from > 0 && _level(_from - 1) > _lit) _from--;
            while (row >= _to && _to < count && _level(_to) > _lit) _to++;
            return row >= _from && row < _to;
        }

#if TESTS
        internal int LitForTest(int row) => InLit(row) ? _lit : -1;
#endif

        void Redraw()
        {
            if (!_list.IsVisible) return;
            if (_rows == null || !_rows.IsDescendantOf(_list))
                foreach (var panel in Views.V.All<VirtualizingStackPanel>(_list)) { _rows = panel; break; }
            if (_rows == null) return;
            foreach (UIElement row in _rows.Children)
                if (row is ListViewItem item) (item.Template?.FindName("Bar", item) as RowBar)?.InvalidateVisual();
        }

        // Where the names of the first level begin.
        double NamesAt()
        {
            double at = GridColumns.RowStart(_list) + 6;
            foreach (var column in ((GridView)_list.View).Columns)
                if (column == _names) break;
                else at += column.ActualWidth;
            return at;
        }

        /// <summary>Where the bar of this row begins: with its name, so that both are seen as one. What is all there is fills its row.</summary>
        internal double BarStart(RowBar bar)
        {
            int row = bar.TemplatedParent is ListViewItem item ? _list.ItemContainerGenerator.IndexFromContainer(item) : -1, level = row < 0 ? 0 : _level(row);
            return level <= 0 && bar.Share > .999 ? 0 : NamesAt() + Math.Max(0, level) * _step;
        }

        /// <param name="under">What belongs under the row's bar, or else what goes over it.</param>
        internal void Draw(DrawingContext dc, RowBar bar, bool under)
        {
            var kind = Settings.Current.FolderLevels;
            bool shades = kind == FolderLevels.Shades, colors = kind == FolderLevels.Colors;
            if (shades != under || kind is FolderLevels.None or FolderLevels.Names || bar.TemplatedParent is not ListViewItem item) return;
            int row = _list.ItemContainerGenerator.IndexFromContainer(item), level = row < 0 ? 0 : _level(row);
            if (level <= 0) return;
            bool lit = !shades && InLit(row), all = _over || shades || colors;
            if (!lit && !all) return;
            double at = NamesAt(), end = _list.ActualWidth, height = bar.ActualHeight + 1;   // (on over the hair between two rows)
            var ink = (Brush)bar.TryFindResource(shades ? "HoverOverlay" : "Muted");
            for (int i = 0; i < level; i++, at += _step)
            {
                bool full = lit && i == _lit;
                if (!full && !all) continue;
                if (!full) dc.PushOpacity(colors ? .7 : .4);
                dc.DrawRectangle(colors ? ShareBars.OfLevel(i) : ink, null, shades ? new Rect(at, 0, Math.Max(0, end - at), height) : new Rect(Math.Round(at + _arrow) - (colors ? 1 : 0), 0, colors ? 2 : 1, height));
                if (!full) dc.Pop();
            }
        }
    }
}
