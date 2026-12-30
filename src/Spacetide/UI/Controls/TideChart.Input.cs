using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Spacetide.UI.Controls
{
    // The size over time, what the mouse does on it.
    public sealed partial class TideChart
    {
        enum Drag { None, End, Both, View }

        int _hover = -1;                                // index into _all
        Point _mouse, _pressOrigin;
        Drag _drag;
        bool _dragTo;
        int _pressedPoint = -1;
        int _dragPreview = -1;                          // where the dragged end would go
        int _shift;                                     // how many scans both ends, or the view, have been dragged
        (int First, int Last) _pressedView;

        /// <summary>The two ends as they would be if the mouse were let go now.</summary>
        (int From, int To) Ends => _drag == Drag.Both ? (From + _shift, To + _shift)
            : _drag != Drag.End || _dragPreview < 0 ? (From, To) : _dragTo ? (From, _dragPreview) : (_dragPreview, To);

        /// <summary>The shown point nearest to a place across the chart.</summary>
        int NearestAlong(double x)
        {
            int first = 0, last = _xy.Count - 1;
            while (first < last)
            {
                int middle = (first + last) / 2;
                if (x < (_xy[middle].X + _xy[middle + 1].X) / 2) last = middle;
                else first = middle + 1;
            }
            return first;
        }

        int Nearest(Point m)
        {
            const double radius = 14;
            if (_xy.Count == 0 || _shape == TideShape.Changes || !_plot.Contains(m)) return -1;   // (bars have no dots)
            int best = -1;
            double bestDistance = radius * radius;
            // The points are laid out in time order. Only inspect points within reach of the pointer.
            int first = 0, last = _xy.Count;
            while (first < last)
            {
                int middle = (first + last) / 2;
                if (_xy[middle].X < m.X - radius) first = middle + 1;
                else last = middle;
            }
            for (int k = first; k < _xy.Count && _xy[k].X <= m.X + radius; k++)
            {
                double distance = (_xy[k] - m).LengthSquared;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = k;
                }
            }
            return best < 0 ? -1 : _shown[best];
        }

        int EndpointAt(Point mouse)
        {
            if (From < 0 || _xy.Count == 0) return -1;
            double Distance(int index)
            {
                int k = index - _shown[0];
                if (k < 0 || k >= _xy.Count) return double.PositiveInfinity;
                // its line is as good as its point, away from the points beside it
                double across = Math.Abs(_xy[k].X - mouse.X);
                return across <= 4 && mouse.Y >= _plot.Top && mouse.Y <= _plot.Bottom ? across * across : (_xy[k] - mouse).LengthSquared;
            }
            double from = Distance(From), to = Distance(To);
            if (Math.Min(from, to) <= 9 * 9) return from <= to ? From : To;
            if (_fromLabel.Contains(mouse)) return From;
            return _toLabel.Contains(mouse) ? To : -1;
        }

        Layer LayerAt(Point mouse)
        {
            if (_edges.Length == 0 || !_plot.Contains(mouse) || _xy.Count < 2 || Beyond(mouse.X)) return null;
            int k = NearestAlong(mouse.X);
            if (_xy[k].X > mouse.X && k > 0) k--;
            if (k == _xy.Count - 1) k--;
            double part = Math.Max(0, Math.Min(1, (mouse.X - _xy[k].X) / Math.Max(1, _xy[k + 1].X - _xy[k].X)));
            for (int j = 0; j < _layers.Length; j++)
            {
                double Edge(double[] edge) => edge[k] + (edge[k + 1] - edge[k]) * part;
                if (mouse.Y <= Edge(_edges[j]) && mouse.Y >= Edge(_edges[j + 1])) return _layers[j];
            }
            return null;
        }

        /// <summary>After the last scan, where only what may come is drawn.</summary>
        bool Beyond(double x) => _past.Right < _plot.Right && x > _past.Right + 14;

        bool IsLit(double x) => From >= 0 && x > Along(From) && x < Along(To);

        int DragPoint(double x)
        {
            if (_xy.Count == 0 || (_dragPreview < 0 && Math.Abs(x - _pressOrigin.X) < SystemParameters.MinimumHorizontalDragDistance)) return -1;
            int offset = _shown[0];
            int first = _dragTo ? Math.Max(0, From + 1 - offset) : 0;
            int last = _dragTo ? _xy.Count - 1 : Math.Min(_xy.Count - 1, To - 1 - offset);
            return first > last ? -1 : offset + Math.Max(first, Math.Min(last, NearestAlong(x)));
        }

        /// <summary>How many scans the lit part, or the view, has been dragged by now.</summary>
        int DragShift(double x)
        {
            if (_shift == 0 && Math.Abs(x - _pressOrigin.X) < SystemParameters.MinimumHorizontalDragDistance) return 0;
            if (_drag == Drag.Both) return Math.Max(-From, Math.Min(_all.Count - 1 - To, NearestAlong(x) - NearestAlong(_pressOrigin.X)));
            int steps = (int)Math.Round((_pressOrigin.X - x) * (_pressedView.Last - _pressedView.First) / _past.Width);
            return Math.Max(-_pressedView.First, Math.Min(_all.Count - 1 - _pressedView.Last, steps));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            _mouse = e.GetPosition(this);
            if (IsMouseCaptured)
            {
                int preview = _drag == Drag.End ? DragPoint(_mouse.X) : -1, shift = _drag == Drag.End ? 0 : DragShift(_mouse.X);
                if (preview == _dragPreview && shift == _shift) return;
                (_dragPreview, _shift) = (preview, shift);
                if (_drag == Drag.View) _zoom = (_pressedView.First + shift, _pressedView.Last + shift);
                Changed();
                return;
            }
            CancelPointPressIfMoved(_mouse);
            Cursor = EndpointAt(_mouse) >= 0 ? Cursors.SizeWE
                : CanPick(Nearest(_mouse), PickTo) || LayerAt(_mouse) != null ? Cursors.Hand : Cursors.Arrow;
            if (_shape == TideShape.Changes)
            {
                int slot = _plot.Contains(_mouse) ? SlotAt(_mouse.X) : -1;
                if (slot >= 0 && Cursor == Cursors.Arrow) Cursor = Cursors.Hand;
                if (slot < 0 && _hoverSlot < 0) return;
                _hoverSlot = slot;
                InvalidateVisual();
                return;
            }
            int hover = _xy.Count > 0 && _mouse.X >= _plot.Left - 6 && _mouse.Y <= _plot.Bottom + 4 && !Beyond(_mouse.X) ? _shown[NearestAlong(_mouse.X)] : -1;
            if (hover < 0 && _hover < 0) return;
            _hover = hover;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _pressedPoint = -1;
            if (_hover < 0 && _hoverSlot < 0) return;
            _hover = _hoverSlot = -1;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var mouse = e.GetPosition(this);
            int endpoint = EndpointAt(mouse);
            if (endpoint < 0 && BeginPointPress(mouse, PickTo))
            {
                e.Handled = true;
                return;
            }
            _pressedPoint = -1;
            if (endpoint < 0 && (_xy.Count == 0 || !_plot.Contains(mouse)) || !CaptureMouse()) return;
            _drag = endpoint >= 0 ? Drag.End : IsLit(mouse.X) ? Drag.Both : Drag.View;
            _dragTo = endpoint == To;
            _pressedView = VisibleRange();
            _pressOrigin = mouse;
            _shift = 0;
            if (_drag == Drag.End) Cursor = Cursors.SizeWE;
            Changed();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _dragPreview = -1;
            _shift = 0;
            _drag = Drag.None;
            Cursor = Cursors.Arrow;
            Changed();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            var mouse = e.GetPosition(this);
            if (!IsMouseCaptured)
            {
                if (FinishPointPress(mouse, PickTo)) e.Handled = true;
                return;
            }
            e.Handled = true;
            var drag = _drag;
            int picked = drag == Drag.End ? DragPoint(mouse.X) : -1, shift = drag == Drag.End ? 0 : DragShift(mouse.X);
            ReleaseMouseCapture();
            // Comparing reads saved scans. Preview while dragging and compare only on release.
            if (drag == Drag.End)
            {
                EndpointSelected?.Invoke(_dragTo);
                if (picked >= 0 && picked != (_dragTo ? To : From)) PointPicked?.Invoke(picked, _dragTo);
            }
            else if (shift == 0 && Math.Abs(mouse.X - _pressOrigin.X) < SystemParameters.MinimumHorizontalDragDistance)
            {
                if (_shape == TideShape.Changes)
                {
                    if (SlotAt(mouse.X) is int slot && slot >= 0) SlotPicked?.Invoke(_slots[slot].First - 1, _slots[slot].Last);
                }
                else if (LayerAt(mouse) is Layer layer) LayerPicked?.Invoke(layer);
            }
            else if (drag == Drag.Both && shift != 0) RangePicked?.Invoke(From + shift, To + shift);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            var mouse = e.GetPosition(this);
            if (_xy.Count == 0 || mouse.X < _plot.Left - 6) return;
            PointMenu?.Invoke(_shown[NearestAlong(mouse.X)]);
            e.Handled = true;
        }

        /// <summary>Fewer scans or more of them, round the one under the pointer.</summary>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (_xy.Count == 0 || IsMouseCaptured) return;
            e.Handled = true;
            ZoomAt(e.GetPosition(this).X, e.Delta > 0);
        }

        void ZoomAt(double x, bool closer)
        {
            const int least = 3;
            if (_all.Count <= least) return;
            var (first, last) = VisibleRange();
            int count = last - first + 1, now = Math.Max(least, Math.Min(_all.Count, closer ? count * 3 / 4 : count * 4 / 3 + 1));
            if (now == count) return;
            int pivot = first + NearestAlong(x);
            first = pivot - (int)Math.Round((pivot - first) * (now - 1) / (double)Math.Max(1, count - 1));
            first = Math.Max(0, Math.Min(_all.Count - now, first));
            _zoom = (first, first + now - 1);
            _sweep = false;
            Changed();
            Zoomed?.Invoke();
        }

        bool BeginPointPress(Point mouse, bool to)
        {
            _pressOrigin = mouse;
            int point = Nearest(mouse);
            _pressedPoint = CanPick(point, to) ? point : -1;
            return _pressedPoint >= 0;
        }

        void CancelPointPressIfMoved(Point mouse)
        {
            if (_pressedPoint >= 0 && (Math.Abs(mouse.X - _pressOrigin.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(mouse.Y - _pressOrigin.Y) >= SystemParameters.MinimumVerticalDragDistance)) _pressedPoint = -1;
        }

        bool FinishPointPress(Point mouse, bool to)
        {
            CancelPointPressIfMoved(mouse);
            int point = _pressedPoint;
            _pressedPoint = -1;
            if (!CanPick(point, to) || Nearest(mouse) != point) return false;
            PointPicked?.Invoke(point, to);
            return true;
        }

#if TESTS
        /// <summary>Screenshots: the pointer over the middle of the chart.</summary>
        internal void HoverForTest()
        {
            _hover = _all.Count * 3 / 4;
            _hoverSlot = _slots.Count == 0 ? -1 : _slots.IndexOf(_slots.OrderByDescending(slot => slot.AllAdded - slot.AllFreed).First());
            _mouse = new Point(ActualWidth * 0.7, ActualHeight * 0.55);
            InvalidateVisual();
        }
#endif

        bool PickTo => _activeTo || (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
    }
}
