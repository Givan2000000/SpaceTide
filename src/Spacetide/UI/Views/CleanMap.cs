using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// All that can be cleaned, each item a tile as large as its size: what is suggested has a color of its own, or what is marked once
    /// something is, and the rest is gray.  What a filter hides keeps its place and is dimmed, as in the other maps.  A click on a tile, or the wheel
    /// over it, chooses its row in the list; the wheel turned back chooses none.
    /// </summary>
    internal sealed class CleanMap : FrameworkElement, IKeyChart
    {
        // Smaller ones would be specks.
        const int MostTiles = 80;

        CleanRow[] _rows = Array.Empty<CleanRow>();
        double[] _sizes = Array.Empty<double>();
        Rect[] _tiles = Array.Empty<Rect>();
        Func<CleanRow, bool> _fits;
        CleanRow _chosen, _under, _pointed;   // chosen, under the mouse, and in the row of the list the mouse rests on

        internal event Action<CleanRow> Picked;
        /// <summary>The menu of an item is wanted: at the mouse, or for the keyboard at this point.</summary>
        internal event Action<CleanRow, Point?> MenuWanted;
        internal event Action Left;
#if TESTS
        internal Rect[] BoxesForTest => _tiles.ToArray();
        internal CleanRow PointedForTest => _pointed;
        internal IEnumerable<CleanRow> RowsForTest => _rows.Where(_fits);   // (those that are not dimmed)
#endif

        // (what is drawn is not turned round with the page)
        public CleanMap()
        {
            FlowDirection = FlowDirection.LeftToRight;
            new ChartKeys(this, tell => { for (int i = 0; i < _rows.Length; i++) if (_fits(_rows[i])) tell(i, _tiles[i]); })
            {
                Chosen = () => Array.IndexOf(_rows, _chosen),
                Show = i => i < 0 ? default : new Point((_tiles[i].Left + _tiles[i].Right) / 2, (_tiles[i].Top + _tiles[i].Bottom) / 2),
                Reach = i => Picked?.Invoke(_rows[i]),
                Enter = i => Picked?.Invoke(_rows[i]),
                Out = () => Left?.Invoke(),
                Menu = (i, at) => MenuWanted?.Invoke(_rows[i], at),
            };
        }

        /// <param name="marks">The marked ones are colored, rather than the suggested ones.</param>
        internal void Show(IEnumerable<CleanRow> rows, bool marks, Func<CleanRow, bool> fits)
        {
            _fits = fits;
            var before = _rows;
            // (sizes are measured on another thread and are unknown meanwhile: the boxes keep the ones they were drawn with)
            var sized = rows.Select(row => (Row: row, row.Bytes)).Where(each => each.Bytes > 0).OrderByDescending(each => each.Bytes).Take(MostTiles).ToArray();
            _rows = sized.Select(each => each.Row).ToArray();
            _sizes = sized.Select(each => (double)each.Bytes).ToArray();
            // a new item gets the color that the fewest have, and of those the least of the map; it keeps it, whatever is measured later
            foreach (var row in _rows.Where(row => row.Hue < 0))
            {
                var by = _rows.ToLookup(other => other.Hue, other => other.Bytes);
                row.Hue = Enumerable.Range(0, Theme.Boxes.Length).OrderBy(hue => by[hue].Count()).ThenBy(hue => by[hue].Sum()).First();
            }
            // the rows of the list go with their boxes
            var shown = new HashSet<CleanRow>(_rows);
            foreach (var row in before.Concat(_rows).Distinct())
            {
                bool lit = shown.Contains(row) && (marks ? row.Marked != false : row.Suggested && row.CanMark);
                if (row.Lit == lit) continue;
                row.Lit = lit;
                row.Changed();
            }
            Place(RenderSize);
            InvalidateVisual();
        }

        /// <summary>The color of an item, by the place it has among them; gray for what stands for several.</summary>
        internal static uint ColorOf(int hue) => hue < 0 ? Theme.BucketArgb : Theme.Boxes[PlaceOf(hue)];
        /// <summary>The same place in a look that has fewer colors.</summary>
        internal static int PlaceOf(int hue) => hue % Theme.Boxes.Length;

        /// <summary>What stands for the colored boxes in the key: the first three of their colors, side by side.</summary>
        internal static Brush Key()
        {
            var stops = new GradientStopCollection();
            for (int i = 0; i < 3; i++)
                foreach (double at in new[] { i / 3.0, (i + 1) / 3.0 }) stops.Add(new GradientStop(Visuals.FromArgb(ColorOf(i)), at));
            return new LinearGradientBrush(stops, 0);
        }

        internal void Choose(CleanRow row)
        {
            if (_chosen == row) return;
            _chosen = row;
            InvalidateVisual();
        }

        /// <summary>The box of a row of the list, for <see cref="Point"/>; -1 without one.</summary>
        internal int BoxOf(CleanRow row) => Array.IndexOf(_rows, row);

        /// <summary>Outlines what the mouse rests on in the list; -1 for nothing.</summary>
        internal void Point(int box)
        {
            var row = box >= 0 && box < _rows.Length ? _rows[box] : null;
            if (row == _pointed) return;
            _pointed = row;
            InvalidateVisual();
        }

        protected override Size ArrangeOverride(Size size)
        {
            Place(size);
            return size;
        }

        void Place(Size size)
        {
            _tiles = new Rect[_rows.Length];
            double all = _sizes.Sum();
            if (all <= 0 || size.Width < 1 || size.Height < 1) return;
            double scale = size.Width * size.Height / all;
            TreemapChart.Squarify(_sizes.Select(bytes => bytes * scale).ToList(), new Rect(size), _tiles);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // (the gaps are the map's too)
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int i = 0; i < _rows.Length; i++)
            {
                var row = _rows[i];
                var tile = _tiles[i];
                if (tile.Width < 2 || tile.Height < 2) continue;
                var box = new Rect(Math.Round(tile.X), Math.Round(tile.Y), 0, 0);
                box.Width = Math.Max(1, Math.Round(tile.Right) - box.X - 1);
                box.Height = Math.Max(1, Math.Round(tile.Bottom) - box.Y - 1);
                bool lit = row.Lit;
                uint color = ColorOf(row.Hue);
                dc.PushOpacity(_fits(row) ? 1 : 0.35);
                dc.DrawRectangle(lit ? new SolidColorBrush(Visuals.FromArgb(color)) : V.Res("Elevated"), null, box);
                if (row == _chosen)
                {
                    dc.DrawRectangle(null, new Pen(V.Res("PickEdge"), 2), Rect.Inflate(box, -1, -1));
                    dc.DrawRectangle(null, new Pen(V.Res("Bg"), 1), Rect.Inflate(box, -2.5, -2.5));
                }
                else if (row == _under || row == _pointed) dc.DrawRectangle(Theme.FlatHover, Theme.HoverPen, Rect.Inflate(box, -0.75, -0.75));
                Label(dc, row.Name, row.Size, box, lit ? Theme.LettersOn(color) : V.Res("Text2"), dip);
                dc.Pop();
            }
        }

        internal static void Label(DrawingContext dc, string item, string size, Rect box, Brush ink, double dip)
        {
            const double pad = 8, line = 17;
            if (box.Width < 56 || box.Height < line + pad) return;
            var name = Text(item, Reading.Strong);
            dc.PushClip(new RectangleGeometry(box));
            dc.Write(name, new Point(box.X + pad, box.Y + 6));
            if (box.Height >= 2 * line + pad) dc.Write(Text(size, Reading.Plain), new Point(box.X + pad, box.Y + 6 + line));
            dc.Pop();

            FormattedText Text(string text, Typeface face)
            {
                var drawn = Reading.Drawn(text, face, 12.5, ink, dip);
                drawn.MaxTextWidth = box.Width - pad - 4;
                drawn.MaxLineCount = 1;
                drawn.Trimming = TextTrimming.CharacterEllipsis;
                return drawn;
            }
        }

        CleanRow At(MouseEventArgs e)
        {
            int i = Array.FindIndex(_tiles, tile => tile.Contains(e.GetPosition(this)));
            return i < 0 || !_fits(_rows[i]) ? null : _rows[i];
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var row = At(e);
            if (row == _under) return;
            _under = row;
            InvalidateVisual();
            Cursor = row == null ? null : Cursors.Hand;
            ToolTip = row == null ? null : row.Name + "\n" + row.Size + (row.What == null ? "" : ". " + row.What);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_under == null) return;
            _under = null;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (At(e) is CleanRow row) Picked?.Invoke(row);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (e.Delta < 0) Left?.Invoke();
            else if (At(e) is CleanRow row) Picked?.Invoke(row);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (At(e) is not CleanRow row) return;
            e.Handled = true;
            MenuWanted?.Invoke(row, null);
        }
    }
}
