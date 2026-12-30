using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    // The stored order is by original section number. Moving a section never detaches its live contents.
    internal sealed class SectionMoves
    {
        readonly Grid _host;
        readonly FrameworkElement[] _parts;
        readonly string[] _names;
        readonly Action _place;
        readonly string _key;
        readonly SectionHandle _group;
        SectionHandle[] _handles;
        MovePreview _preview;
        int _destination = -1;
        readonly int[] _order;

        internal SectionMoves(Grid host, string key, FrameworkElement[] parts, string[] names, Action place, SectionHandle group = null)
        {
            _host = host;
            _group = group;
            _key = key + ".Order";
            _parts = parts;
            _names = Array.ConvertAll(names, Words.Get);
            _place = place;
            var original = Enumerable.Range(0, parts.Length).ToArray();
            var saved = Read(_key, parts.Length);
            _order = saved.OrderBy(i => i).SequenceEqual(original) ? saved : original;
        }

        internal static int[] Read(string key, int count)
        {
            var result = new int[count];
            if (!Settings.Current.SectionLayouts.TryGetValue(key, out string text)) return result;
            var fields = text.Split(',');
            if (fields.Length != count) return result;
            for (int i = 0; i < fields.Length; i++)
                if (!int.TryParse(fields[i], out result[i]) || result[i] < 0 || result[i] > 10000)
                    return new int[count];
            return result;
        }

        /// <summary>Only the last part is moved by hand: the others have parts of their own, whose handles lie there.</summary>
        internal bool OnlyLast { get; set; }

        internal int Position(int id) => Array.IndexOf(_order, id);

        internal void HideHandles()
        {
            if (_handles != null)
                foreach (var grip in _handles) grip.Visibility = Visibility.Hidden;
        }

        internal void Reset()
        {
            Settings.Current.SectionLayouts.Remove(_key);
            Array.Sort(_order);
        }

        internal void Show(bool on)
        {
            if (!on || _parts.Count(p => p.Visibility == Visibility.Visible) < 2)
            {
                if (_handles == null) return;
                EndPreview();
                foreach (var handle in _handles) _host.Children.Remove(handle);
                _handles = null;
                return;
            }
            if (_handles == null) _handles = Enumerable.Range(0, _parts.Length).Select(Create).ToArray();
            for (int i = 0; i < _handles.Length; i++)
            {
                var part = _parts[i];
                var grip = _handles[i];
                grip.Visibility = part.Visibility;
                Grid.SetColumn(grip, Grid.GetColumn(part));
                Grid.SetRow(grip, Grid.GetRow(part));
                Grid.SetColumnSpan(grip, Grid.GetColumnSpan(part));
                Grid.SetRowSpan(grip, Grid.GetRowSpan(part));
                if (_group != null)
                {
                    // A single strip of three charts has a plot directly under the group label.
                    bool middleRow = _host.RowDefinitions.Count == 5 && Grid.GetRow(part) == 2;
                    bool middleColumn = _host.ColumnDefinitions.Count == 5 && Grid.GetColumn(part) == 2;
                    grip.VerticalContentAlignment = middleRow ? VerticalAlignment.Bottom :
                        middleColumn ? VerticalAlignment.Top : VerticalAlignment.Center;
                }
            }
            for (int i = 0; i < _handles.Length; i++)
            {
                var neighbours = Neighbours(i);
                bool At(ChartPosition side) => neighbours[(int)Reading.Side(side)] >= 0;
                _handles[i].Directions = (At(ChartPosition.Left) ? "←" : "") + (At(ChartPosition.Top) ? "↑" : "") +
                    (At(ChartPosition.Bottom) ? "↓" : "") + (At(ChartPosition.Right) ? "→" : "");
            }
        }

        // Use the same axis for the guide, key and drop, including plots next to a spanning chart.
        static ChartPosition Direction(SectionHandle from, SectionHandle to)
        {
            int dx = Grid.GetColumn(to) - Grid.GetColumn(from);
            if (dx >= Grid.GetColumnSpan(from)) return ChartPosition.Right;
            if (-dx >= Grid.GetColumnSpan(to)) return ChartPosition.Left;
            return Grid.GetRow(to) > Grid.GetRow(from) ? ChartPosition.Bottom : ChartPosition.Top;
        }

        int[] Neighbours(int id)
        {
            var slots = new[] { -1, -1, -1, -1 };
            var distance = new[] { int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue };
            var from = _handles[id];
            for (int i = 0; i < _handles.Length; i++)
            {
                var to = _handles[i];
                if (i == id || to.Visibility != Visibility.Visible) continue;
                int direction = (int)Direction(from, to);
                int gap = Math.Abs(Grid.GetColumn(to) - Grid.GetColumn(from)) + Math.Abs(Grid.GetRow(to) - Grid.GetRow(from));
                if (gap >= distance[direction]) continue;
                distance[direction] = gap;
                slots[direction] = i;
            }
            return slots;
        }

        void EndPreview()
        {
            if (_group != null) _group.Opacity = 1;
            _preview?.Close();
            _preview = null;
            _destination = -1;
        }

        internal void Swap(int id, int next)
        {
            int from = Position(id), to = Position(next);
            _order[from] = next;
            _order[to] = id;
            Settings.Current.SectionLayouts[_key] = string.Join(",", _order);
            _place();
            Settings.Current.Save();
        }

        Rect Box(int id) => new Rect((Point)VisualTreeHelper.GetOffset(_handles[id]), _handles[id].RenderSize);

        /// <summary>The section at this point, or the one next to it on a divider; -1 where that is the one that is moved.</summary>
        int Nearest(int id, Point at)
        {
            int nearest = -1;
            double least = DragWay.Off(Box(id), at);
            for (int i = 0; i < _handles.Length; i++)
            {
                if (i == id || !_handles[i].IsVisible) continue;
                double off = DragWay.Off(Box(i), at);
                if (off < least) (nearest, least) = (i, off);
            }
            return nearest;
        }

        void PreviewSwap(int id, int other, ChartPosition direction)
        {
            var reverse = (ChartPosition)(((int)direction + 2) % 4);
            if (_host is not TwoPanes)
            {
                // Chart dimensions belong to slots, including the double-width plot in a three-chart layout.
                var from = Box(id);
                var to = Box(other);
                _preview.Cover(from);
                _preview.Cover(to);
                _preview.Place(_parts[id], _names[id], to, true, direction);
                _preview.Place(_parts[other], _names[other], from, false, reverse);
                return;
            }

            // A card carries its size with it. Show the new footprint, including any intervening cards.
            int first = Math.Min(Position(id), Position(other)), last = Math.Max(Position(id), Position(other));
            _preview.Cover(Rect.Union(Box(id), Box(other)));
            var origin = Box(_order[first]).Location;
            double gap = _host.ColumnDefinitions[1].ActualWidth;
            for (int pos = first; pos <= last; pos++)
            {
                int item = _order[pos];
                if (_handles[item].Visibility != Visibility.Visible) continue;
                int here = item == id ? other : item == other ? id : item;
                var size = _handles[here].RenderSize;
                _preview.Place(_parts[here], _names[here], new Rect(origin, size), here == id,
                    here == id ? direction : here == other ? reverse : (ChartPosition?)null);
                origin.X += size.Width + gap;
            }
        }

        SectionHandle Create(int id)
        {
            var grip = new SectionHandle
            {
                Style = (Style)_host.FindResource("SectionGrip"), Tag = _names[id],
                ToolTip = Words.Get("Drag onto another section to swap places, or use the arrow keys.")
            };
            AutomationProperties.SetName(grip, string.Format(Words.Get("Rearrange {0}"), _names[id]));
            Panel.SetZIndex(grip, 1);
            if (OnlyLast && id < _parts.Length - 1) (grip.Opacity, grip.IsHitTestVisible, grip.Focusable) = (0, false, false);
            _host.Children.Add(grip);
            Point origin = default;
            int[] neighbours = null;
            grip.DragStarted += (s, e) =>
            {
                EndPreview();
                origin = new Point(e.HorizontalOffset, e.VerticalOffset) + VisualTreeHelper.GetOffset(grip);
                grip.Focus();
                neighbours = Neighbours(id);
                if (_group != null) _group.Opacity = 0;
                _preview = new MovePreview(_host, _parts[id], _names[id], neighbours.Select(n => n >= 0).ToArray());
            };
            grip.DragDelta += (s, e) =>
            {
                if (_preview == null) return;
                var point = new Point(origin.X + e.HorizontalChange, origin.Y + e.VerticalChange);
                int next = -1;
                if (MovePreview.Moved(e))
                {
                    point = _preview.Inside(point);
                    var guide = _preview.GuideAt(point);
                    next = guide.HasValue ? neighbours[(int)guide.Value] : Nearest(id, point);
                }
                if (next == _destination && next >= 0) return;
                _destination = next;
                if (next < 0) { _preview.Select(-1, point); return; }
                var direction = Direction(grip, _handles[next]);
                if (_preview.Select(next, point, direction, string.Format(Words.Get("Release to swap {0} and {1}"), _names[id], _names[next])))
                    PreviewSwap(id, next, direction);
            };
            grip.DragCompleted += (s, e) =>
            {
                int next = _destination;
                EndPreview();
                if (!e.Canceled && next >= 0 && grip.IsVisible && _handles[next].IsVisible) Swap(id, next);
            };
            grip.PreviewKeyDown += (s, e) =>
            {
                int direction = Reading.Along(e.Key) switch { Key.Right => 0, Key.Down => 1, Key.Left => 2, Key.Up => 3, _ => -1 };
                if (direction < 0) return;
                e.Handled = true;
                int next = Neighbours(id)[direction];
                if (next >= 0 && _preview == null) Swap(id, next);
            };
            return grip;
        }

        internal static GridSplitter Divider(string section, bool columns, string name, Action save, Action reset)
        {
            var split = new GridSplitter
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext, KeyboardIncrement = 8,
                ResizeDirection = columns ? GridResizeDirection.Columns : GridResizeDirection.Rows,
                Cursor = columns ? Cursors.SizeWE : Cursors.SizeNS,
                ToolTip = Words.Get("Drag or use the arrow keys to resize. Double-click to restore sizes.")
            };
            split.SetResourceReference(columns ? FrameworkElement.WidthProperty : FrameworkElement.HeightProperty, "Divider." + section);
            AutomationProperties.SetName(split, Words.Get("Resize " + name));   // "Resize sections", "Resize charts"
            split.DragCompleted += (s, e) => { if (!e.Canceled) save(); };
            split.KeyUp += (s, e) =>
            {
                if (columns ? e.Key == Key.Right || e.Key == Key.Left : e.Key == Key.Up || e.Key == Key.Down) save();
            };
            split.MouseDoubleClick += (s, e) => { reset(); e.Handled = true; };
            return split;
        }
    }
}
