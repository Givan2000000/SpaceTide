using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>How the size over time is drawn: folders on top of each other, one line, or what was added and freed.</summary>
    public enum TideShape { Layers, Line, Changes }

    /// <summary>
    /// The size over time on the page Disk changes: every recorded scan is a point, and what lies between the two that are compared
    /// is lit.  A click on a point moves the end that is active there (with Shift, the second one); both ends can be dragged,
    /// and so can the lit part, which moves both.  The wheel zooms, a click on a layer picks its folder, one on a bar its time.
    ///
    /// What stands still is drawn once and kept; the pointer only draws its own mark and card over it.
    /// </summary>
    public sealed partial class TideChart : FrameworkElement
    {
        public sealed class Pt
        {
            public DateTime Time;
            public long Value;
            public bool IsNow;
            public object Tag;
        }

        /// <summary>A folder, with its size at every point.</summary>
        internal sealed class Layer
        {
            internal string Name, Path;
            internal int Node;
            internal Color Color;
            internal long[] Sizes;
        }

        /// <summary>A large change that is worth a word on the chart.</summary>
        internal sealed class Jump
        {
            internal int Point;
            internal string Name;
            internal long Change;
            internal Layer Within;      // whose color it has
        }

        /// <summary>Where the size is heading: as much as there is room for, and when it would come to that.</summary>
        internal sealed class Outlook
        {
            internal long Full;
            internal DateTime When;
            internal string Pace;
        }

        List<Pt> _all = new List<Pt>();
        Layer[] _layers = Array.Empty<Layer>();         // from the bottom up
        Jump[] _jumps = Array.Empty<Jump>();
        TideShape _shape;
        readonly List<int> _shown = new List<int>();   // indices into _all inside the visible time range
        readonly List<Point> _xy = new List<Point>();  // screen position of each shown point
        double[][] _edges = Array.Empty<double[]>();    // the lower edge of each layer at each shown point, and the upper one of the last
        internal static readonly TimeSpan DaySpan = TimeSpan.FromDays(1);
        TimeSpan? _span;                                // null = everything
        (int First, int Last)? _zoom;                   // the wheel's own range, of points
        Rect _plot, _past;                              // all of it, and the part with the scans: what may come is after that
        Outlook _ahead;
        DrawingGroup _still;
        (Size Size, Brush Ink, CultureInfo Culture, double Dpi) _stillFor;
        Rect _fromLabel, _toLabel;
        bool _activeTo, _sweep;
        Geometry _line;
        TranslateTransform _crest;

        /// <summary>Index (into the points) of the scan compared from; -1 = none.</summary>
        public int From { get; private set; } = -1;
        /// <summary>Index of the scan compared to, initially the scan on screen.</summary>
        public int To { get; private set; } = -1;

        /// <summary>A point was picked: (index, true when it became the "to" end).</summary>
        public event Action<int, bool> PointPicked;
        public event Action<bool> EndpointSelected;
        /// <summary>The lit part was dragged: both ends.</summary>
        internal event Action<int, int> RangePicked;
        internal event Action<Layer> LayerPicked;
        internal event Action<int> PointMenu;
        /// <summary>The wheel changed what is in sight, so it is none of the spans any more.</summary>
        internal event Action Zoomed;

        public TideChart()
        {
            Cursor = Cursors.Arrow;
            ClipToBounds = true;
            FlowDirection = FlowDirection.LeftToRight;
            IsVisibleChanged += (s, e) =>
            {
                _sweep = IsVisible;
                if (!IsVisible) StopSweep();
                else InvalidateVisual();
            };
        }

        public IReadOnlyList<Pt> Points => _all;

        /// <summary>What was chosen for the form it has.</summary>
        TideLook Look => Settings.Current.Tide(_shape);

        /// <summary>What the drive has room for; 0 where that is not known, or only a part of one is shown.</summary>
        internal long Room { get; set; }

        /// <summary>A small one that shows what the settings do: there is little room and time in it.</summary>
        internal bool Sample;

        internal TideShape Shape
        {
            get => _shape;
            set
            {
                _shape = value;
                Changed();
            }
        }

        /// <summary>Everything that stands still is drawn again.</summary>
        internal void Changed()
        {
            _still = null;
            InvalidateVisual();
        }

        /// <summary>Whatever was begun with the mouse or shown for it is over: the points move.</summary>
        void Reset()
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            _pressedPoint = _hover = _hoverSlot = -1;
            _shown.Clear();
            _xy.Clear();
            _sweep = true;
            Changed();
        }

        public void SetPoints(List<Pt> pts, int from, int to)
        {
            _all = pts ?? new List<Pt>();
            _layers = Array.Empty<Layer>();
            _jumps = Array.Empty<Jump>();
            _zoom = null;
            _ahead = null;
            Room = 0;
            From = from;
            To = to;
            Reset();
        }

        internal Outlook Ahead { get => _ahead; set { _ahead = value; Changed(); } }

        internal void SetLayers(Layer[] layers, Jump[] jumps)
        {
            (_layers, _jumps) = (layers, jumps);
            Changed();
        }

        internal Layer Picked { get; private set; }

        /// <summary>The layer of the folder the page looks at: the others step back.</summary>
        internal void Pick(Layer layer)
        {
            if (layer == Picked) return;
            Picked = layer;
            Changed();
        }

        public void SetSelection(int from, int to)
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
            From = from;
            To = to;
            Changed();
        }

        public void SetActiveEndpoint(bool to)
        {
            if (_activeTo == to) return;
            _activeTo = to;
            Changed();
        }

        internal bool CanPick(int index, bool to) => index >= 0 && index < _all.Count && From >= 0 &&
            (to ? index > From : index < To);

        internal void StepEndpoint(int direction)
        {
            int point = (_activeTo ? To : From) + direction;
            if (CanPick(point, _activeTo)) PointPicked?.Invoke(point, _activeTo);
        }

        /// <summary>The chart looks back so far from the scan on screen; null shows all scans.</summary>
        public void SetSpan(TimeSpan? span)
        {
            _zoom = null;
            _span = span;
            Reset();
        }

        /// <summary>
        /// The scan a stretch of time begins with: the one nearest to where it would begin.  So a week of scans is a week, and where
        /// there was none for longer, it goes back to the last one there is.
        /// </summary>
        internal static int StartOf(IReadOnlyList<Pt> points, TimeSpan? span)
        {
            int last = points.Count - 1;
            if (last < 1 || span == null) return 0;
            var start = points[last].Time - span.Value;
            int first = 0, end = last;
            while (first < end)
            {
                int middle = (first + end) / 2;
                if (points[middle].Time < start) first = middle + 1;
                else end = middle;
            }
            if (first == 0) return 0;
            return first == last || start - points[first - 1].Time <= points[first].Time - start ? first - 1 : first;
        }

        internal TimeSpan? Span => _span;

        /// <summary>The first scan of the time chosen, whatever the wheel shows of it.</summary>
        internal int First => StartOf(_all, _span);

        (int First, int Last) VisibleRange() => _zoom ?? (First, _all.Count - 1);

        internal bool IsPointVisible(int index)
        {
            var (first, last) = VisibleRange();
            return index >= first && index <= last;
        }

        protected override Size MeasureOverride(Size available) =>
            new Size(double.IsInfinity(available.Width) ? 600 : available.Width, double.IsInfinity(available.Height) ? 200 : available.Height);

        // ------------------------------------------------------------------ drawing


        FormattedText Txt(string s, double size, Brush b, bool semi = false) =>
            Reading.Drawn(s, semi ? Reading.Strong : Reading.Plain, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected override void OnRender(DrawingContext dc)
        {
            StopSweep();
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // takes the mouse everywhere
            if (_all.Count == 0 || ActualWidth < 80 || ActualHeight < 60)
            {
                _shown.Clear();
                _xy.Clear();
                _fromLabel = _toLabel = Rect.Empty;
                return;
            }
            var style = (RenderSize, Theme.Muted, CultureInfo.CurrentCulture, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (_still == null || style != _stillFor)
            {
                _still = new DrawingGroup();
                using (var still = _still.Open()) DrawStill(still);
                _still.Freeze();
                _stillFor = style;
            }
            dc.DrawDrawing(_still);
            DrawSweep(dc);
            if (_drag != Drag.None) return;
            if (_shape == TideShape.Changes) DrawSlotHover(dc);
            else if (_hover >= 0) DrawHover(dc);
        }

        /// <summary>A color for what stands still: a copy, as that picture is frozen with all it is drawn with, and every page shares
        /// the app's own.  A switch of the look draws the picture again.</summary>
        static Brush Still(string key) => (Brush)Theme.Live(key).GetCurrentValueAsFrozen();

        void DrawStill(DrawingContext dc)
        {
            _shown.Clear();
            _xy.Clear();
            _edges = Array.Empty<double[]>();
            _line = null;
            _fromLabel = _toLabel = Rect.Empty;
            _slots = new List<Slot>();
            var (firstScan, lastScan) = VisibleRange();
            for (int i = firstScan; i <= lastScan; i++) _shown.Add(i);
            DateTime t0 = _all[firstScan].Time, t1 = _all[lastScan].Time;
            bool onePoint = (t1 - t0).TotalSeconds < 60;
            if (onePoint) t0 = t1.AddMinutes(-30);
            if (_shape == TideShape.Changes && (_layers.Length == 0 || _layers[0].Sizes.Length == _all.Count))
            {
                _slots = SlotsOf(firstScan, lastScan, (t1 - t0).TotalSeconds, ActualWidth - 90);
                // (the hour or day that has begun is as wide as the others)
                if (_slots.Count > 0 && _slots[0].Start < t0) t0 = _slots[0].Start;
                if (_slots.Count > 0 && _slots[_slots.Count - 1].End > t1) t1 = _slots[_slots.Count - 1].End;
            }

            var ahead = LooksAhead(t0, t1) ? _ahead : null;
            var (low, high, step) = Scale(ahead);
            var levels = new List<(double Value, FormattedText Text)>();
            for (double v = Math.Ceiling(low / step) * step; v <= high; v += step)
                levels.Add((v, Txt(v == 0 ? "0" : _shape == TideShape.Changes ? Format.SignedBytes((long)v) : Format.Bytes((long)v), 11, Theme.Muted)));
            // (as wide whatever is drawn: the time stands still when another chart is chosen)
            double left = Math.Max(Txt(Format.SignedBytes((long)(-88.8 * (1L << 30))), 11, Theme.Muted).Width, levels.Max(level => level.Text.Width)) + 22;
            double top = ActualHeight < 150 ? 26 : 46;   // for the words of the two ends, and what is said over the line
            _past = _plot = new Rect(left, top, Math.Max(10, ActualWidth - left - 16), Math.Max(10, ActualHeight - top - 26));
            if (ahead != null) _past.Width = Math.Round((_plot.Width - AfterFull) * (1 - ToCome(t1 - t0, ahead.When - t1)));
            double seconds = Math.Max(1, (t1 - t0).TotalSeconds);
            double Y(double v) => _plot.Bottom - _plot.Height * (v - low) / (high - low);

            var grid = new Pen(Theme.Line, 1);
            foreach (var (value, text) in levels)
            {
                double y = Math.Round(Y(value)) + 0.5;
                dc.DrawLine(grid, new Point(_plot.Left, y), new Point(_plot.Right, y));
                dc.Write(text, new Point(_plot.Left - text.Width - 10, y - text.Height / 2));
            }
            foreach (int i in _shown) _xy.Add(new Point(TimeX(_all[i].Time, t0, seconds), Y(_shape == TideShape.Changes ? 0 : _all[i].Value)));
            if (_slots.Count > 0)
            {
                // (the bars lie between the scans they come from: each ends with the last one in it)
                _xy[0] = new Point(Math.Min(_xy[0].X, TimeX(_slots[0].Start, t0, seconds)), _xy[0].Y);
                foreach (var slot in _slots) _xy[slot.Last - firstScan] = new Point(TimeX(slot.End, t0, seconds), _xy[0].Y);
            }
            DrawTicks(dc, t0, t1, seconds, onePoint, ahead);

            var (from, to) = Ends;
            if (_shape == TideShape.Layers && _layers.Length > 0) StackLayers(Y);
            if (_xy.Count > 1 && _shape != TideShape.Changes) _line = LineOf(_xy, null);
            if (_shape == TideShape.Changes) { }   // (after the two ends: their lines go behind the words of the bars)
            else if (from < 0) DrawBody(dc);
            else
            {
                // what is not compared steps back
                dc.PushOpacity(Quiet);
                DrawBody(dc);
                dc.Pop();
                double lit = Along(from);
                dc.PushClip(new RectangleGeometry(new Rect(lit, 0, Math.Max(0, Along(to) - lit), ActualHeight)));
                DrawBody(dc);
                dc.Pop();
            }
            if (from >= 0)
            {
                bool activeTo = _drag == Drag.End ? _dragTo : _activeTo;
                _fromLabel = Mark(dc, from, Words.Get("From"), !activeTo, Rect.Empty);
                _toLabel = Mark(dc, to, Words.Get("To"), activeTo, _fromLabel);
            }
            var taken = new List<Rect> { _fromLabel, _toLabel };
            if (ahead != null) DrawAhead(dc, ahead, Y(ahead.Full), taken);
            else if (ToRoom) DrawLimit(dc, Y(Room), Room, Theme.Muted, taken);
            if (_shape == TideShape.Changes) DrawBars(dc, Y, t0, seconds, from, to, taken);
            else
            {
                DrawDots(dc, from, to);
                if (top > 26 && Look.Largest) DrawJumps(dc, taken);
                if (Look.Labels) SayLayers(dc, taken);
            }
        }

        // ---- where it is heading

        const double AfterFull = 10;   // room after the point where it would be full

        /// <summary>
        /// What may come is drawn on from the scan on screen: not much further than the scans in sight reach back, and only where
        /// the line it leads to leaves them their height.
        /// </summary>
        bool LooksAhead(DateTime t0, DateTime t1)
        {
            if (_ahead == null || _shape == TideShape.Changes || !Look.Ahead || _shown.Count < 3 || _shown[_shown.Count - 1] != _all.Count - 1) return false;
            if (Sample) return true;
            if (ActualWidth < 520) return false;
            double past = (t1 - t0).TotalDays, toCome = (_ahead.When - t1).TotalDays;
            if (past < 1 || toCome <= 0 || toCome > past * 4) return false;
            long low = _shown.Min(i => _all[i].Value), high = _shown.Max(i => _all[i].Value);
            return high < _ahead.Full && (ToRoom || _shape == TideShape.Layers ? high >= _ahead.Full / 2 : _ahead.Full - high <= (high - low) * 4);
        }

        /// <summary>How much of the width what may come takes: its share of the time, and never most of it.</summary>
        static double ToCome(TimeSpan past, TimeSpan toCome) => Math.Max(0.1, Math.Min(0.4, toCome.TotalDays / (past + toCome).TotalDays));

        /// <summary>The height is all the drive has room for.</summary>
        bool ToRoom => Room > 0 && _shape != TideShape.Changes && Look.Scale == TideScale.Drive;

        /// <summary>The line where there is no room left.</summary>
        void DrawLimit(DrawingContext dc, double y, long full, Brush ink, List<Rect> taken)
        {
            y = Math.Round(y) + 0.5;
            dc.DrawLine(new Pen(ink, 1), new Point(_plot.Left, y), new Point(_plot.Right, y));
            var limit = Txt(string.Format(Words.Get("Full, {0}"), Format.Bytes(full)), 11, ink);
            var said = new Rect(_plot.Left + 10, y - 2.5 - limit.Height, limit.Width, limit.Height);
            if (said.Y < 0 || taken.Any(other => !other.IsEmpty && other.IntersectsWith(said))) return;
            taken.Add(said);
            dc.Write(limit, said.TopLeft);
        }

        /// <summary>The way to where there is no room left, at the pace of the scans.</summary>
        void DrawAhead(DrawingContext dc, Outlook ahead, double y, List<Rect> taken)
        {
            var ink = Still("Warning");
            var now = _xy[_xy.Count - 1];
            var full = new Point(Math.Round(_plot.Right - AfterFull) + 0.5, Math.Round(y) + 0.5);
            dc.DrawLine(new Pen(ink, 1.8) { DashStyle = new DashStyle(new[] { 3.5, 2.5 }, 0), DashCap = PenLineCap.Flat }, now, full);
            dc.PushOpacity(0.5);
            dc.DrawLine(new Pen(ink, 1) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }, full, new Point(full.X, _plot.Bottom));
            dc.Pop();
            dc.DrawEllipse(Theme.Surface, new Pen(ink, 1.8), full, 4, 4);

            const double height = 20;
            bool Free(Rect box) => box.Y >= 0 && !taken.Any(other => !other.IsEmpty && other.IntersectsWith(box));
            var when = Txt(string.Format(Words.Get("Full around {0}"), Upcoming(ahead.When)), 11.5, ink, semi: true);
            var pace = Txt(Words.Alone(ahead.Pace), 11.5, Theme.Text2);
            foreach (double more in new[] { pace.Width + 8, 0 })
            {
                double width = when.Width + more + 16;
                var box = new Rect(_plot.Right - width, full.Y - 9 - height, width, height);
                if (!Free(box)) continue;
                taken.Add(box);
                LayoutMetrics.DrawBox(dc, Still("Elevated"), box, 4);
                dc.Write(when, new Point(box.X + 8, box.Y + (height - when.Height) / 2));
                if (more > 0) dc.Write(pace, new Point(box.Right - 8 - pace.Width, box.Y + (height - pace.Height) / 2));
                break;
            }
            DrawLimit(dc, y, ahead.Full, ink, taken);
        }

        /// <summary>A day to come: which one, or only its month where that is far away.</summary>
        string Upcoming(DateTime day) => (day - _all[_all.Count - 1].Time).TotalDays < 300 ? Format.MonthDay(day) : Format.Month(day);

        /// <summary>Where the scale begins and ends, and how far its lines are apart.</summary>
        (double Low, double High, double Step) Scale(Outlook ahead)
        {
            if (_shape == TideShape.Changes)
            {
                double reach = Reach(), up = 0, down = 0;
                foreach (var slot in _slots) (up, down) = (Math.Max(up, Math.Min(reach, slot.AllAdded)), Math.Max(down, Math.Min(reach, -slot.AllFreed)));
                double all = Math.Max(1 << 20, up + down);   // (with room for the words under what was freed)
                (up, down) = (Math.Max(up * 1.06, all * 0.08), Math.Max(down * 1.06, 0) + (down > 0 ? all * 0.12 : 0));
                return (-down, up, Step((up + down) / 6));
            }
            long lo = _shown.Min(i => _all[i].Value), hi = _shown.Max(i => _all[i].Value);
            if (ahead != null) hi = ahead.Full;
            if (ToRoom) hi = Math.Max(hi, Room);
            double low, high;
            if (_shape == TideShape.Line && Look.Scale == TideScale.Sight)
            {
                // the line alone uses the whole height, so that small changes show too
                double range = Math.Max(hi - lo, Math.Max(hi / 50, 64L << 20));
                (low, high) = (Math.Max(0, lo - range * 0.25), hi + range * 0.2);
            }
            else
            {
                (low, high) = (0, Math.Max(64L << 20, hi) * 1.12);
            }
            return (low, high, Step((high - low) / 5));
        }

        static double Step(double least)
        {
            double unit = 1;
            while (least / unit >= 512) unit *= 1024;
            foreach (int round in new[] { 1, 2, 5, 10, 20, 25, 50, 100, 128, 256 })   // (the last ones add up to whole ones of the next unit)
                if (round * unit >= least) return round * unit;
            return 512 * unit;
        }

        double TimeX(DateTime time, DateTime start, double seconds) =>
            _past.Left + _past.Width * Math.Max(0, Math.Min(1, (time - start).TotalSeconds / seconds));

        /// <summary>Where a scan stands across the chart; one out of sight, at the edge it lies beyond.</summary>
        double Along(int index)
        {
            int k = index - _shown[0];
            return k < 0 ? _past.Left : k >= _xy.Count ? _past.Right : _xy[k].X;
        }

        double LabelX(double center, double width) => Math.Max(_plot.Left - 4, Math.Min(_plot.Right - width, center - width / 2));

        static readonly (Unit Unit, int Count)[] TickSizes =
        {
            (Unit.Minute, 1), (Unit.Minute, 5), (Unit.Minute, 10), (Unit.Minute, 15), (Unit.Minute, 30), (Unit.Hour, 1), (Unit.Hour, 2), (Unit.Hour, 3), (Unit.Hour, 6), (Unit.Hour, 12),
            (Unit.Day, 1), (Unit.Day, 2), (Unit.Week, 1), (Unit.Week, 2), (Unit.Month, 1), (Unit.Month, 2), (Unit.Month, 3), (Unit.Month, 6), (Unit.Year, 1), (Unit.Year, 2), (Unit.Year, 5),
        };

        /// <summary>The round times that have room for their words.</summary>
        (Unit Unit, int Count) TicksFor(DateTime t0, DateTime t1)
        {
            double seconds = Math.Max(1, (t1 - t0).TotalSeconds);
            foreach (var (unit, count) in TickSizes)
            {
                // (noon, and a day in the middle of a month with a long name, are as wide as they get)
                var sample = unit == Unit.Minute || unit == Unit.Hour ? t1.Date.AddHours(12) : new DateTime(t1.Year, 9, 27);
                if (Seconds(unit, count) / seconds * _past.Width >= Txt(TickText(sample, unit, count, t1 - t0), 11, Theme.Muted).Width + 22) return (unit, count);
            }
            return (Unit.Year, 10);
        }

        static string TickText(DateTime t, Unit unit, int count, TimeSpan all) => unit switch
        {
            Unit.Minute or Unit.Hour => t.TimeOfDay == TimeSpan.Zero ? Format.MonthDay(t) : Format.Clock(t),
            Unit.Day when all.TotalDays < 9 && count == 1 => t.ToString("ddd ", CultureInfo.CurrentCulture) + Format.MonthDay(t),
            Unit.Day or Unit.Week => Format.MonthDay(t),
            Unit.Month => Format.Month(t),
            _ => t.Year.ToString(CultureInfo.CurrentCulture),
        };

        void DrawTicks(DrawingContext dc, DateTime t0, DateTime t1, double seconds, bool onePoint, Outlook ahead)
        {
            var raw = _xy.Select(p => p.X).ToArray();
            if (_shape != TideShape.Changes) Spread(_xy, _past.Left, _past.Right);
            // where a time lies once the scans are spread: along the same stretch as the line it falls on
            double AlongTime(DateTime t)
            {
                double r = TimeX(t, t0, seconds);
                if (_shape == TideShape.Changes) return r;   // (nothing is spread there, and the last bar goes on after the last scan)
                if (raw.Length < 2 || r <= raw[0]) return _xy.Count > 0 ? Math.Min(r, _xy[0].X) : r;
                for (int k = 1; k < raw.Length; k++)
                    if (r <= raw[k])
                        return raw[k] - raw[k - 1] < 0.01 ? _xy[k].X : _xy[k - 1].X + (_xy[k].X - _xy[k - 1].X) * (r - raw[k - 1]) / (raw[k] - raw[k - 1]);
                return _xy[_xy.Count - 1].X;
            }

            if (onePoint)
            {
                var ft1 = Txt(Format.MonthDay(t1) + ", " + Format.Clock(t1), 11, Theme.Muted);
                dc.Write(ft1, new Point(_plot.Right - ft1.Width, _plot.Bottom + 7));
                return;
            }
            double taken = double.MinValue;
            var mark = new Pen(Theme.Line, 1);
            var (unit, count) = TicksFor(t0, t1);
            // (a bar of a whole day, week or month has its date under it, not a line where it begins)
            bool under = _shape == TideShape.Changes && _slotSize.Count > 0 && _slotSize.Unit >= Unit.Day && !(_slotSize.Unit == Unit.Week && unit > Unit.Week);
            if (under && Seconds(unit, count) < Seconds(_slotSize.Unit, _slotSize.Count)) (unit, count) = _slotSize;
            for (var t = Begin(t0, unit, count); t <= t1; t = Next(t, unit, count))
            {
                if (t < t0) continue;
                if (under && t == t1) break;      // (the bar after the last one)
                bool newDay = unit <= Unit.Hour && t.TimeOfDay == TimeSpan.Zero;
                double at = Math.Round(AlongTime(t)) + 0.5;
                if (under) at = Math.Min(_past.Right, (at + AlongTime(Next(t, _slotSize.Unit, _slotSize.Count))) / 2);
                else dc.DrawLine(mark, new Point(at, newDay ? _plot.Top : _plot.Bottom), new Point(at, _plot.Bottom + 4));
                var ft = Txt(TickText(t, unit, count, t1 - t0), 11, newDay ? Still("Text2") : Theme.Muted);
                double x = LabelX(at, ft.Width);
                if (x < taken + 10) continue;     // squeezed together by the spread: the next one says it
                taken = x + ft.Width;
                dc.Write(ft, new Point(x, _plot.Bottom + 7));
            }
            if (ahead == null) return;
            double end = _plot.Right - AfterFull, width = end - _past.Right;
            for (int k = 1, more = Math.Max(1, Math.Min(6, (int)(width / 120))); k <= more; k++)
            {
                var ft = Txt(Upcoming(t1 + TimeSpan.FromSeconds((ahead.When - t1).TotalSeconds * k / more)), 11, Theme.Muted);
                double x = LabelX(_past.Right + width * k / more, ft.Width);
                if (x < taken + 10) continue;
                taken = x + ft.Width;
                dc.Write(ft, new Point(x, _plot.Bottom + 7));
            }
        }

        /// <summary>The edges between the layers.  What none of them holds is the lowest one's own ("Everything else").</summary>
        void StackLayers(Func<double, double> y)
        {
            _edges = new double[_layers.Length + 1][];
            for (int j = 0; j <= _layers.Length; j++) _edges[j] = new double[_shown.Count];
            for (int k = 0; k < _shown.Count; k++)
            {
                int i = _shown[k];
                double whole = 0, sum = 0;
                foreach (var layer in _layers) whole += layer.Sizes[i];
                double fit = whole > _all[i].Value ? _all[i].Value / whole : 1;   // folders measured otherwise than the drive never stand over it
                for (int j = 0; j < _layers.Length; j++)
                {
                    _edges[j][k] = y(sum);
                    sum += _layers[j].Sizes[i] * fit;
                }
                _edges[_layers.Length][k] = _xy[k].Y;
            }
        }

        static Geometry LineOf(List<Point> points, double? bottom)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(bottom == null ? points[0] : new Point(points[0].X, bottom.Value), bottom != null, bottom != null);
                for (int k = bottom == null ? 1 : 0; k < points.Count; k++) g.LineTo(points[k], bottom == null, true);
                if (bottom != null) g.LineTo(new Point(points[points.Count - 1].X, bottom.Value), false, false);
            }
            shape.Freeze();
            return shape;
        }

        Geometry LayerShape(int j)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(_xy[0].X, _edges[j + 1][0]), true, true);
                for (int k = 1; k < _xy.Count; k++) g.LineTo(new Point(_xy[k].X, _edges[j + 1][k]), false, false);
                for (int k = _xy.Count - 1; k >= 0; k--) g.LineTo(new Point(_xy[k].X, _edges[j][k]), false, false);
            }
            shape.Freeze();
            return shape;
        }

        const double Quiet = 0.36;   // how much is left of what is not compared

        /// <summary>The layers, or the water under the line, and the line.</summary>
        void DrawBody(DrawingContext dc)
        {
            if (_line == null) return;
            if (_edges.Length == 0 && !Look.Fill) { }
            else if (_edges.Length == 0) dc.DrawGeometry(Fade(Water, 0.55, 0.06), null, LineOf(_xy, _plot.Bottom));
            else
                for (int j = 0; j < _layers.Length; j++)
                {
                    bool quiet = Picked != null && Picked != _layers[j];
                    if (quiet) dc.PushOpacity(0.35);
                    dc.DrawGeometry(Fade(_layers[j].Color, 0.95, 0.62), new Pen(Still("CardBg"), 1), LayerShape(j));   // (an edge of its own beside the next)
                    if (quiet) dc.Pop();
                }
            dc.DrawGeometry(null, new Pen(_shape == TideShape.Line ? Theme.Solid(PageCharts.Of(PageCharts.Line).Color(0)) : Theme.Text, 2) { LineJoin = PenLineJoin.Round }, _line);
        }

        /// <summary>What is under the line.</summary>
        Color Water => _shape == TideShape.Line ? Visuals.FromArgb(PageCharts.Of(PageCharts.Line).Color(1)) : Theme.WaterColor;

        /// <summary>The name of each folder in its layer, where that is high enough for it: at its left, clear of the end that stands there.</summary>
        void SayLayers(DrawingContext dc, List<Rect> taken)
        {
            if (_edges.Length == 0 || _xy.Count < 2) return;
            for (int j = 0; j < _layers.Length; j++)
            {
                var name = Txt(_layers[j].Name, 11.5, Theme.LettersOn(Theme.Opaque(_layers[j].Color)), semi: true);
                name.MaxTextWidth = 170;
                name.MaxLineCount = 1;
                name.Trimming = TextTrimming.CharacterEllipsis;
                double width = Math.Min(170, name.Width), x = _past.Left + 14;
                if (x + width > _past.Left + _past.Width * (Sample ? 0.8 : 0.4)) continue;
                double top = double.MinValue, bottom = double.MaxValue;
                for (int k = 0; k < _xy.Count; k++)
                {
                    // (the scans on both sides of the words count as well)
                    if (k + 1 < _xy.Count && _xy[k + 1].X < x || k > 0 && _xy[k - 1].X > x + width) continue;
                    top = Math.Max(top, _edges[j + 1][k]);
                    bottom = Math.Min(bottom, _edges[j][k]);
                }
                var box = new Rect(x, (top + bottom - name.Height) / 2, width, name.Height);
                if (bottom - top < name.Height + 1 || taken.Any(other => other.IntersectsWith(box))) continue;
                bool quiet = Picked != null && Picked != _layers[j];
                if (quiet) dc.PushOpacity(0.35);
                dc.Write(name, box.TopLeft);
                if (quiet) dc.Pop();
            }
        }

        static Brush Fade(Color c, double top, double bottom)
        {
            var brush = new LinearGradientBrush(Color.FromArgb((byte)(255 * top), c.R, c.G, c.B), Color.FromArgb((byte)(255 * bottom), c.R, c.G, c.B), 90);
            brush.Freeze();
            return brush;
        }

        // One passing highlight on the actual observations. The chart itself never
        // moves. WPF animates only a brush, so long histories need no per-frame work.
        void DrawSweep(DrawingContext dc)
        {
            if (!_sweep || !IsVisible || _line == null || !Settings.Current.Animations || !SystemParameters.ClientAreaAnimation || App.Unattended) return;
            _sweep = false;
            var c = Water;
            var clear = Color.FromArgb(0, c.R, c.G, c.B);
            var crest = new LinearGradientBrush(clear, clear, 0);
            crest.GradientStops.Add(new GradientStop(Color.FromArgb(150, c.R, c.G, c.B), 0.46));
            crest.GradientStops.Add(new GradientStop(c, 0.52));
            crest.GradientStops.Add(new GradientStop(clear, 0.68));
            _crest = new TranslateTransform();
            crest.RelativeTransform = _crest;
            _crest.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1, 1, TimeSpan.FromSeconds(2.4))
                { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            dc.DrawGeometry(null, new Pen(crest, 3) { LineJoin = PenLineJoin.Round }, _line);
        }

        void StopSweep()
        {
            if (_crest == null) return;
            _crest.BeginAnimation(TranslateTransform.XProperty, null);
            _crest.X = 1;
            _crest = null;
        }

        /// <summary>
        /// Scans close together in time - scan, clean up, scan again - would sit on one spot at the chart's scale, and what
        /// changed between them would be a vertical line hidden at the edge.  Every scan gets a little room, taken from the
        /// stretches where scans are far apart: not so much that the times under the chart would be wrong.
        /// </summary>
        static void Spread(List<Point> xy, double left, double right)
        {
            int n = xy.Count;
            if (n < 2) return;
            double gap = Math.Min(8, (right - left) / (n - 1) / 4);
            var x = new double[n];
            for (int k = 0; k < n; k++) x[k] = xy[k].X;
            for (int k = 1; k < n; k++) x[k] = Math.Max(x[k], x[k - 1] + gap);
            x[n - 1] = Math.Min(x[n - 1], right);
            for (int k = n - 2; k >= 0; k--) x[k] = Math.Min(x[k], x[k + 1] - gap);
            if (x[0] < left - 0.5)   // cannot happen with the gap above, but never draw past the edge
                for (int k = 0; k < n; k++) x[k] = left + (right - left) * k / (n - 1);
            for (int k = 0; k < n; k++) xy[k] = new Point(x[k], xy[k].Y);
        }

        void DrawDots(DrawingContext dc, int from, int to)
        {
            bool room = _past.Width / _xy.Count >= 7;
            for (int k = 0; k < _xy.Count; k++)
            {
                int i = _shown[k];
                bool chosen = i == from || i == to;
                if (chosen) dc.DrawEllipse(_all[i].IsNow ? Theme.Surface : Theme.Text, new Pen(_all[i].IsNow ? Theme.Text : Theme.Surface, 1.5), _xy[k], 5, 5);
                else if (room && Look.Dots || _all[i].IsNow) dc.DrawEllipse(i > from && i < to || from < 0 ? Theme.Text : Theme.Muted, null, _xy[k], 2.5, 2.5);
            }
        }

        /// <summary>One end of the comparison: its line, a grip on it, and at the top what it is and the size then.</summary>
        Rect Mark(DrawingContext dc, int index, string word, bool active, Rect taken)
        {
            int k = index - _shown[0];
            if (k < 0 || k >= _xy.Count) return Rect.Empty;
            double x = Math.Round(_xy[k].X) + 0.5;
            var name = Txt(word, 11.5, Still(active ? "OnPick" : "Text"), semi: true);
            var size = Txt(Format.Bytes(_all[index].Value), 11.5, Theme.Text);
            const double height = 20;
            double box = name.Width + 14, whole = box + size.Width + 8;
            bool after = x - whole < 0;   // no room before the line
            var label = new Rect(after ? x : x - whole, 2, whole, height);
            if (!taken.IsEmpty && label.IntersectsWith(taken)) label.Y += height + 2;
            var face = new Rect(after ? x : x - box, label.Y, box, height);
            dc.DrawLine(new Pen(Theme.Text, 1), new Point(x, label.Y), new Point(x, _plot.Bottom));
            if (label.Y > 2) dc.DrawRectangle(Still("CardBg"), null, label);   // (the line of the other end goes behind it)
            dc.DrawRectangle(Still(active ? "SelectionBg" : "Elevated"), new Pen(Still(active ? "PickEdge" : "BorderBrush"), 1), face);
            dc.Write(name, new Point(face.X + 7, face.Y + (height - name.Height) / 2));
            dc.Write(size, new Point(after ? face.Right + 8 : label.X, face.Y + (height - size.Height) / 2));
            LayoutMetrics.DrawBox(dc, Theme.Text, new Rect(x - 3, _plot.Bottom - Math.Min(_plot.Height * 0.45, 46), 6, Math.Min(_plot.Height * 0.3, 28)), 3, new Pen(Theme.Surface, 1));
            return label;
        }

        /// <summary>A few words over the points where something large came or went, where they have room.</summary>
        void DrawJumps(DrawingContext dc, List<Rect> taken)
        {
            foreach (var jump in _jumps)
            {
                int k = jump.Point - _shown[0];
                if (k < 0 || k >= _xy.Count) continue;
                var name = Txt(jump.Name, 11.5, Theme.Text);
                name.MaxTextWidth = 190;
                name.MaxLineCount = 1;
                name.Trimming = TextTrimming.CharacterEllipsis;
                var change = Txt(Format.SignedBytes(jump.Change), 11.5, Theme.Text, semi: true);
                double nameWidth = Math.Min(190, name.Width), width = 8 + 10 + 7 + nameWidth + 10 + change.Width + 8;
                var at = _xy[k];
                double x = Math.Max(_plot.Left + 4, Math.Min(_plot.Right - 8 - width, at.X - width * 0.4)), over = at.Y;
                for (int i = 0; i < _xy.Count; i++)   // (over the line all along, also beside a steep drop)
                    if ((i + 1 >= _xy.Count || _xy[i + 1].X >= x) && (i == 0 || _xy[i - 1].X <= x + width)) over = Math.Min(over, _xy[i].Y);
                var box = new Rect(x, Math.Max(2, over - 32), width, 20);
                if (taken.Any(other => !other.IsEmpty && other.IntersectsWith(box))) continue;
                taken.Add(box);
                if (at.X < box.Right) dc.DrawLine(new Pen(Theme.Text2, 1), new Point(at.X, box.Bottom), new Point(at.X, at.Y - 4));
                LayoutMetrics.DrawBox(dc, Still("Elevated"), box, 4);
                dc.DrawRectangle(new SolidColorBrush(jump.Within.Color), null, new Rect(box.X + 8, box.Y + 5, 10, 10));
                dc.Write(name, new Point(box.X + 25, box.Y + (20 - name.Height) / 2));
                dc.Write(change, new Point(box.Right - 8 - change.Width, box.Y + (20 - change.Height) / 2));
            }
        }

        /// <summary>The scan nearest to the pointer: when it was, its size, and what grew and shrank since the one before it.</summary>
        void DrawHover(DrawingContext dc)
        {
            int k = _hover - _shown[0];
            if (k < 0 || k >= _xy.Count) return;
            var pt = _all[_hover];
            double x = Math.Round(_xy[k].X) + 0.5;
            dc.DrawLine(new Pen(Theme.Text2, 1) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }, new Point(x, _plot.Top - 8), new Point(x, _plot.Bottom));
            dc.DrawEllipse(Theme.Text, new Pen(Theme.Surface, 2), _xy[k], 6, 6);

            string when = Format.ShortDay(pt.Time, weekday: true) + ", " + Format.Clock(pt.Time);
            var lines = new List<(Color? Color, FormattedText Left, FormattedText Right)>
            {
                (null, Txt(pt.IsNow ? string.Format(Words.Get("Current scan, {0}"), when) : when, 12.5, Theme.TipText, semi: true), null),
                (null, Txt(Format.Bytes(pt.Value), 12, Theme.TipText), _hover == 0 ? null
                    : Txt(string.Format(Words.Get("{0} since the scan before"), Format.SignedBytes(pt.Value - _all[_hover - 1].Value)), 12, Theme.TipText)),
            };
            if (_edges.Length > 0)
                for (int j = _layers.Length - 1; j >= 0; j--) AddFolder(lines, _layers[j], Txt(Format.Bytes(_layers[j].Sizes[_hover]), 12, Theme.TipText));   // (from the top, as they lie on each other)
            else if (_hover > 0) AddFolders(lines, _layers.Select(layer => (layer, layer.Sizes[_hover] - layer.Sizes[_hover - 1])));
            DrawCard(dc, lines, x);
        }

        /// <summary>The folders that changed most, for the card.</summary>
        void AddFolders(List<(Color? Color, FormattedText Left, FormattedText Right)> lines, IEnumerable<(Layer Layer, long Change)> changes)
        {
            foreach (var (layer, change) in changes.Where(moved => Math.Abs(moved.Change) >= 1L << 20).OrderByDescending(moved => Math.Abs(moved.Change)).Take(4))
                AddFolder(lines, layer, Txt(Format.SignedBytes(change), 12, Theme.IsLight ? Theme.TipText : Theme.Live(change > 0 ? "DangerText" : "Success")));   // (the card is dark in a light look too)
        }

        void AddFolder(List<(Color? Color, FormattedText Left, FormattedText Right)> lines, Layer layer, FormattedText figure)
        {
            var name = Txt(layer.Name, 12, Theme.TipText);
            name.MaxTextWidth = 200;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            lines.Add((layer.Color, name, figure));
        }

        /// <summary>The card beside the pointer: a heading, and lines with a color, a name and a number.</summary>
        void DrawCard(DrawingContext dc, List<(Color? Color, FormattedText Left, FormattedText Right)> lines, double x, double beside = 0)
        {
            const double row = 19, pad = 11;
            double width = 2 * pad + lines.Max(line => (line.Color == null ? 0 : 17) + Math.Min(200, line.Left.Width) + (line.Right == null ? 0 : line.Right.Width + 18));
            width = Math.Max(width, 2 * pad + lines[0].Left.Width);
            double height = 2 * pad - 4 + lines.Count * row;
            // beside the line, on the side with more room
            beside += 14;
            double left = x + beside + width <= ActualWidth - 4 ? x + beside : x - beside - width;
            var card = new Rect(Math.Max(4, left), Math.Max(2, Math.Min(ActualHeight - height - 2, _mouse.Y - height / 2)), width, height);
            LayoutMetrics.DrawBox(dc, Theme.Surface, card, 6);   // (the card alone lets what is under it through)
            LayoutMetrics.DrawBox(dc, Theme.TipBack, card, 6, new Pen(Theme.Live("BorderBrush"), 1));
            double y = card.Y + pad - 2;
            foreach (var (color, text, right) in lines)
            {
                double at = card.X + pad;
                if (color != null)
                {
                    dc.DrawRectangle(new SolidColorBrush(color.Value), null, new Rect(at, y + 4, 9, 9));
                    at += 17;
                }
                dc.Write(text, new Point(at, y));
                if (right != null) dc.Write(right, new Point(card.Right - pad - right.Width, y));
                y += row;
            }
        }
    }
}
