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
    /// <summary>How the size over time is drawn: folders on top of each other, one line, or what each scan added and took away.</summary>
    public enum TideShape { Layers, Line, Changes }

    /// <summary>
    /// The size over time on the page Changes: every recorded scan is a point, and what lies between the two that are compared
    /// is lit.  A click on a point moves the end that is active there (with Shift, the second one); both ends can be dragged,
    /// and so can the lit part, which moves both.  The wheel zooms, a click on a layer picks its folder.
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
        Rect _plot;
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
            _pressedPoint = _hover = -1;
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
            From = from;
            To = to;
            Reset();
        }

        internal void SetLayers(Layer[] layers, Jump[] jumps)
        {
            (_layers, _jumps) = (layers, jumps);
            Changed();
        }

        internal Layer Picked { get; private set; }

        /// <summary>The layer of the folder the page looks at: the others step back.</summary>
        internal void Pick(Layer layer)
        {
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

        /// <summary>Day shows a calendar date, longer spans look back from the current scan, and null shows all scans.</summary>
        public void SetSpan(TimeSpan? span)
        {
            _zoom = null;
            _span = span;
            Reset();
        }

        internal DateTime? VisibleDay => _zoom == null && _span == DaySpan && _all.Count > 0 ? _all[_all.Count - 1].Time.Date : (DateTime?)null;

        DateTime VisibleStart => VisibleDay ?? (_span.HasValue ? _all[_all.Count - 1].Time - _span.Value : DateTime.MinValue);

        (int First, int Last) VisibleRange()
        {
            if (_zoom != null) return _zoom.Value;
            int first = 0, last = _all.Count - 1;
            if (_span.HasValue)
            {
                var start = VisibleStart;
                while (first < last)
                {
                    int middle = (first + last) / 2;
                    if (_all[middle].Time < start) first = middle + 1;
                    else last = middle;
                }
            }
            return (first, _all.Count - 1);
        }

        internal bool IsPointVisible(int index)
        {
            if (index < 0 || index >= _all.Count) return false;
            return _zoom != null ? index >= _zoom.Value.First && index <= _zoom.Value.Last : _all[index].Time >= VisibleStart;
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
            if (_hover >= 0 && _drag == Drag.None) DrawHover(dc);
        }

        void DrawStill(DrawingContext dc)
        {
            _shown.Clear();
            _xy.Clear();
            _edges = Array.Empty<double[]>();
            _line = null;
            _fromLabel = _toLabel = Rect.Empty;
            DateTime? day = VisibleDay;
            var (firstScan, lastScan) = VisibleRange();
            for (int i = firstScan; i <= lastScan; i++) _shown.Add(i);
            DateTime t0 = day ?? (_zoom == null && firstScan > 0 ? VisibleStart : _all[firstScan].Time);
            DateTime t1 = day?.AddTicks(TimeSpan.TicksPerDay - 1) ?? _all[lastScan].Time;
            bool onePoint = !day.HasValue && (t1 - t0).TotalSeconds < 60;
            if (onePoint) t0 = t1.AddMinutes(-30);

            var (low, high, step) = Scale();
            var levels = new List<(double Value, FormattedText Text)>();
            for (double v = Math.Ceiling(low / step) * step; v <= high; v += step)
                levels.Add((v, Txt(v == 0 ? "0" : _shape == TideShape.Changes ? Format.SignedBytes((long)v) : Format.Bytes((long)v), 11, Theme.Muted)));
            double left = Math.Max(44, levels.Max(level => level.Text.Width) + 22);
            double top = ActualHeight < 150 ? 26 : 46;   // for the words of the two ends, and what is said over the line
            _plot = new Rect(left, top, Math.Max(10, ActualWidth - left - 16), Math.Max(10, ActualHeight - top - 26));
            double seconds = Math.Max(1, (t1 - t0).TotalSeconds);
            double Y(double v) => _plot.Bottom - _plot.Height * (v - low) / (high - low);

            var grid = new Pen(Theme.Line, 1);
            foreach (var (value, text) in levels)
            {
                double y = Math.Round(Y(value)) + 0.5;
                dc.DrawLine(grid, new Point(_plot.Left, y), new Point(_plot.Right, y));
                dc.Write(text, new Point(_plot.Left - text.Width - 10, y - text.Height / 2));
            }
            foreach (int i in _shown) _xy.Add(new Point(TimeX(_all[i].Time, t0, seconds), Y(ValueAt(i))));
            // Day uses clock time for both dots and labels, including when scans are close together.
            if (day.HasValue) DrawDayTicks(dc);
            else DrawHistoryTicks(dc, t0, t1, seconds, onePoint);

            var (from, to) = Ends;
            if (_shape == TideShape.Layers && _layers.Length > 0) StackLayers(Y);
            if (_xy.Count > 1 && _shape != TideShape.Changes) _line = LineOf(_xy, null);
            if (_shape == TideShape.Changes) DrawBars(dc, Y(0), from, to);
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
            if (_shape != TideShape.Changes)
            {
                DrawDots(dc, from, to);
                if (top > 26) DrawJumps(dc);
            }
        }

        long ValueAt(int i) => _shape != TideShape.Changes ? _all[i].Value : i == 0 ? 0 : _all[i].Value - _all[i - 1].Value;

        /// <summary>Where the scale begins and ends, and how far its lines are apart.</summary>
        (double Low, double High, double Step) Scale()
        {
            long lo = long.MaxValue, hi = long.MinValue;
            foreach (int i in _shown)
            {
                lo = Math.Min(lo, ValueAt(i));
                hi = Math.Max(hi, ValueAt(i));
            }
            double low, high;
            if (_shape == TideShape.Line)
            {
                // the line alone uses the whole height, so that small changes show too
                double range = Math.Max(hi - lo, Math.Max(hi / 50, 64L << 20));
                (low, high) = (Math.Max(0, lo - range * 0.25), hi + range * 0.2);
            }
            else
            {
                double most = Math.Max(64L << 20, Math.Max(hi, -(double)lo));
                (low, high) = (_shape == TideShape.Changes ? Math.Min(0, lo * 1.12) : 0, hi <= 0 ? most * 0.12 : hi * 1.12);
            }
            return (low, high, Step((high - low) / 5));
        }

        static double Step(double least)
        {
            double unit = 1;
            while (least / unit >= 512) unit *= 1024;
            foreach (int round in new[] { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250 })
                if (round * unit >= least) return round * unit;
            return 500 * unit;
        }

        double TimeX(DateTime time, DateTime start, double seconds) =>
            _plot.Left + _plot.Width * Math.Max(0, Math.Min(1, (time - start).TotalSeconds / seconds));

        /// <summary>Where a scan stands across the chart; one out of sight, at the edge it lies beyond.</summary>
        double Along(int index)
        {
            int k = index - _shown[0];
            return k < 0 ? _plot.Left : k >= _xy.Count ? _plot.Right : _xy[k].X;
        }

        void DrawDayTicks(DrawingContext dc)
        {
            FormattedText Hour(TimeSpan time) => Txt(Format.Clock(DateTime.Today + time), 11, Theme.Muted);
            double room = Math.Max(55, Hour(TimeSpan.FromHours(12)).Width + 14);
            int labels = _plot.Width >= 8 * room ? 8 : _plot.Width >= 4 * room ? 4 : 2;
            double taken = double.MinValue;
            for (int k = 0; k <= labels; k++)
            {
                var ft = Hour(k == labels ? DaySpan - TimeSpan.FromMinutes(1) : TimeSpan.FromHours(k * (24 / labels)));
                double x = LabelX(_plot.Left + _plot.Width * k / labels, ft.Width);
                if (x < taken + 10) continue;
                taken = x + ft.Width;
                dc.Write(ft, new Point(x, _plot.Bottom + 7));
            }
        }

        double LabelX(double center, double width) => Math.Max(_plot.Left - 4, Math.Min(_plot.Right - width, center - width / 2));

        void DrawHistoryTicks(DrawingContext dc, DateTime t0, DateTime t1, double seconds, bool onePoint)
        {
            var raw = _xy.Select(p => p.X).ToArray();
            Spread(_xy, _plot.Left, _plot.Right);
            // where a time lies once the scans are spread: along the same stretch as the line it falls on
            double AlongTime(DateTime t)
            {
                double r = TimeX(t, t0, seconds);
                if (raw.Length < 2 || r <= raw[0]) return _xy.Count > 0 ? Math.Min(r, _xy[0].X) : r;
                for (int k = 1; k < raw.Length; k++)
                    if (r <= raw[k])
                        return raw[k] - raw[k - 1] < 0.01 ? _xy[k].X : _xy[k - 1].X + (_xy[k].X - _xy[k - 1].X) * (r - raw[k - 1]) / (raw[k] - raw[k - 1]);
                return _xy[_xy.Count - 1].X;
            }

            double days = (t1 - t0).TotalDays;
            string Tick(DateTime t) => days < 1.5 ? Format.Clock(t) : days < 7 ? t.ToString("ddd ", CultureInfo.CurrentCulture) + Format.Clock(t)
                : days < 300 ? Format.MonthDay(t) : Format.Month(t);
            int labels = Math.Max(2, Math.Min(10, (int)(_plot.Width / 120)));
            if (onePoint)
            {
                var ft1 = Txt(Format.MonthDay(t1) + ", " + Format.Clock(t1), 11, Theme.Muted);
                dc.Write(ft1, new Point(_plot.Right - ft1.Width, _plot.Bottom + 7));
                return;
            }
            string last = null;
            double taken = double.MinValue;
            for (int k = 0; k <= labels; k++)
            {
                var t = t0 + TimeSpan.FromSeconds((t1 - t0).TotalSeconds * k / labels);
                string label = Tick(t);
                if (label == last) continue;   // two ticks on the same day say it once
                var ft = Txt(label, 11, Theme.Muted);
                double x = LabelX(AlongTime(t), ft.Width);
                if (x < taken + 10) continue;     // squeezed together by the spread: the next one says it
                last = label;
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

        /// <summary>What each scan added or freed: compared are those after the first one, up to the second.</summary>
        void DrawBars(DrawingContext dc, double zero, int from, int to)
        {
            double width = Math.Max(2, Math.Min(16, _plot.Width / Math.Max(1, _xy.Count) * 0.6));
            for (int k = 0; k < _xy.Count; k++)
            {
                double y = _xy[k].Y;
                if (Math.Abs(y - zero) < 0.5) continue;
                bool quiet = from >= 0 && (_shown[k] <= from || _shown[k] > to);
                if (quiet) dc.PushOpacity(Quiet);
                dc.DrawRectangle(Theme.Live(y < zero ? "DangerText" : "Success"), null, new Rect(_xy[k].X - width / 2, Math.Min(y, zero), width, Math.Max(1.5, Math.Abs(y - zero))));
                if (quiet) dc.Pop();
            }
        }

        /// <summary>The layers, or the water under the line, and the line.</summary>
        void DrawBody(DrawingContext dc)
        {
            if (_line == null) return;
            if (_edges.Length == 0) dc.DrawGeometry(Fade(Theme.WaterColor, 0.55, 0.06), null, LineOf(_xy, _plot.Bottom));
            else
                for (int j = 0; j < _layers.Length; j++)
                {
                    bool quiet = Picked != null && Picked != _layers[j];
                    if (quiet) dc.PushOpacity(0.35);
                    dc.DrawGeometry(Fade(_layers[j].Color, 0.92, 0.42), null, LayerShape(j));
                    if (quiet) dc.Pop();
                }
            dc.DrawGeometry(null, new Pen(Theme.Text, 2) { LineJoin = PenLineJoin.Round }, _line);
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
            var c = Theme.WaterColor;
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

        /// <summary>Least room a scan gets on the chart.</summary>
        const double MinGap = 32;

        /// <summary>
        /// Scans close together in time - scan, clean up, scan again - would sit on one spot at the chart's scale, and
        /// what changed between them would be a vertical line hidden at the edge.  Every scan gets at least
        /// <see cref="MinGap"/> of room, taken from the stretches where scans are far apart; the rest keeps its time
        /// scale.
        /// </summary>
        static void Spread(List<Point> xy, double left, double right)
        {
            int n = xy.Count;
            if (n < 2) return;
            double gap = Math.Min(MinGap, (right - left) / (n - 1));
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
            bool room = _plot.Width / _xy.Count >= 7;
            for (int k = 0; k < _xy.Count; k++)
            {
                int i = _shown[k];
                bool chosen = i == from || i == to;
                if (chosen) dc.DrawEllipse(_all[i].IsNow ? Theme.Surface : Theme.Text, new Pen(_all[i].IsNow ? Theme.Text : Theme.Surface, 1.5), _xy[k], 5, 5);
                else if (room || _all[i].IsNow) dc.DrawEllipse(i > from && i < to || from < 0 ? Theme.Text : Theme.Muted, null, _xy[k], 2.5, 2.5);
            }
        }

        /// <summary>One end of the comparison: its line, a grip on it, and at the top what it is and the size then.</summary>
        Rect Mark(DrawingContext dc, int index, string word, bool active, Rect taken)
        {
            int k = index - _shown[0];
            if (k < 0 || k >= _xy.Count) return Rect.Empty;
            double x = Math.Round(_xy[k].X) + 0.5;
            var name = Txt(word, 11.5, Theme.Live(active ? "OnPick" : "Text"), semi: true);
            var size = Txt(Format.Bytes(_all[index].Value), 11.5, Theme.Text);
            const double height = 20;
            double box = name.Width + 14, whole = box + size.Width + 8;
            bool after = x - whole < 0;   // no room before the line
            var label = new Rect(after ? x : x - whole, 2, whole, height);
            if (!taken.IsEmpty && label.IntersectsWith(taken)) label.Y += height + 2;
            var face = new Rect(after ? x : x - box, label.Y, box, height);
            dc.DrawLine(new Pen(Theme.Text, 1), new Point(x, label.Y), new Point(x, _plot.Bottom));
            if (label.Y > 2) dc.DrawRectangle(Theme.Live("CardBg"), null, label);   // (the line of the other end goes behind it)
            dc.DrawRectangle(Theme.Live(active ? "SelectionBg" : "Elevated"), new Pen(Theme.Live(active ? "PickEdge" : "BorderBrush"), 1), face);
            dc.Write(name, new Point(face.X + 7, face.Y + (height - name.Height) / 2));
            dc.Write(size, new Point(after ? face.Right + 8 : label.X, face.Y + (height - size.Height) / 2));
            LayoutMetrics.DrawBox(dc, Theme.Text, new Rect(x - 3, _plot.Bottom - Math.Min(_plot.Height * 0.45, 46), 6, Math.Min(_plot.Height * 0.3, 28)), 3, new Pen(Theme.Surface, 1));
            return label;
        }

        /// <summary>A few words over the points where something large came or went, where they have room.</summary>
        void DrawJumps(DrawingContext dc)
        {
            var taken = new List<Rect> { _fromLabel, _toLabel };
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
                var box = new Rect(Math.Max(4, Math.Min(ActualWidth - 4 - width, at.X - width * 0.4)), Math.Max(2, at.Y - 32), width, 20);
                if (taken.Any(other => !other.IsEmpty && other.IntersectsWith(box))) continue;
                taken.Add(box);
                dc.DrawLine(new Pen(Theme.Text2, 1), new Point(at.X, box.Bottom), new Point(at.X, at.Y - 4));
                LayoutMetrics.DrawBox(dc, Theme.Live("Elevated"), box, 4);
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
            if (_shape != TideShape.Changes) dc.DrawEllipse(Theme.Text, new Pen(Theme.Surface, 2), _xy[k], 6, 6);

            string when = Format.ShortDay(pt.Time, weekday: true) + ", " + Format.Clock(pt.Time);
            var lines = new List<(Color? Color, FormattedText Left, FormattedText Right)>
            {
                (null, Txt(pt.IsNow ? string.Format(Words.Get("Current scan, {0}"), when) : when, 12.5, Theme.TipText, semi: true), null),
                (null, Txt(Format.Bytes(pt.Value), 12, Theme.TipText), _hover == 0 ? null
                    : Txt(string.Format(Words.Get("{0} since the scan before"), Format.SignedBytes(pt.Value - _all[_hover - 1].Value)), 12, Theme.TipText)),
            };
            if (_hover > 0)
                foreach (var (layer, change) in _layers.Select(layer => (layer, layer.Sizes[_hover] - layer.Sizes[_hover - 1]))
                             .Where(moved => Math.Abs(moved.Item2) >= 1L << 20).OrderByDescending(moved => Math.Abs(moved.Item2)).Take(4))
                {
                    var name = Txt(layer.Name, 12, Theme.TipText);
                    name.MaxTextWidth = 200;
                    name.MaxLineCount = 1;
                    name.Trimming = TextTrimming.CharacterEllipsis;
                    lines.Add((layer.Color, name, Txt(Format.SignedBytes(change), 12, Theme.IsLight ? Theme.TipText : Theme.Live(change > 0 ? "DangerText" : "Success"))));   // (the card is dark in a light look too)
                }

            const double row = 19, pad = 11;
            double width = 2 * pad + lines.Max(line => (line.Color == null ? 0 : 17) + Math.Min(200, line.Left.Width) + (line.Right == null ? 0 : line.Right.Width + 18));
            width = Math.Max(width, 2 * pad + lines[0].Left.Width);
            double height = 2 * pad - 4 + lines.Count * row;
            // beside the line, on the side with more room
            double left = x + 14 + width <= ActualWidth - 4 ? x + 14 : x - 14 - width;
            var card = new Rect(Math.Max(4, left), Math.Max(2, Math.Min(ActualHeight - height - 2, _mouse.Y - height / 2)), width, height);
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
