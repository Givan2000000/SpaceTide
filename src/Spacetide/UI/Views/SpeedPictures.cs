using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>What a line of the speed test reached, reading or writing: the number on a bar that is as long as it is on the line's scale.
    /// The first line's is large, with what it is over the number and what changed under it.</summary>
    sealed class SpeedCell : FrameworkElement
    {
        internal const double Tall = 28, Large = 80;
        /// <summary>Between two of them, beside and under each other.</summary>
        internal const int Gap = 4;
        /// <summary>How strongly the color shows on what stands behind the latest numbers.</summary>
        internal const double Faint = 0.42;
        const double Side = 12;

        public static readonly DependencyProperty GrownProperty = DependencyProperty.Register(nameof(Grown), typeof(double), typeof(SpeedCell),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        /// <summary>How much of the bar is there, 0 to 1: one that was just measured runs out to its length.</summary>
        public double Grown { get => (double)GetValue(GrownProperty); set => SetValue(GrownProperty, value); }

        readonly double _share;
        readonly bool _writes, _strong;
        readonly string _head, _value, _unit, _note, _spoken;

        /// <param name="share">Of the scale, 0 to 1; not a number while it is not measured.</param>
        /// <param name="value">The number with its unit, or what is going on in place of it.</param>
        /// <param name="strong">Something is there or going on.</param>
        /// <param name="head">What it is, over the number: the cell is a large one.</param>
        internal SpeedCell(string spoken, bool writes, double share, string value, bool strong, string head, string note)
        {
            (_spoken, _writes, _share, _strong, _head, _note) = (spoken, writes, share, strong, head, note);
            int cut = share >= 0 ? value.LastIndexOf(' ') : -1;     // ("3,480 MB/s", but "95,120/s")
            (_value, _unit) = cut > 0 ? (value.Substring(0, cut), value.Substring(cut + 1)) : (value, null);
            Height = head != null ? Large : Tall;
            FlowDirection = FlowDirection.LeftToRight;      // (what runs from the right is turned round here, so that letters are not)
            SnapsToDevicePixels = true;
            Loaded += (s, e) => Theme.Changed += InvalidateVisual;
            Unloaded += (s, e) => Theme.Changed -= InvalidateVisual;
        }

#if TESTS
        internal string Said => _unit == null ? _value : _value + " " + _unit;
        internal (bool Writes, double Share, bool Large) Bar => (_writes, _share, _head != null);
#endif

        /// <summary>The color of reading or of writing: the first two of the large boxes in the charts.</summary>
        internal static Color ColorOf(bool writes)
        {
            uint color = PageCharts.Of(PageCharts.Speeds).Color(writes ? 1 : 0);
            return Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
        }

        internal static Brush Fill(bool writes, double strength = 1)
        {
            var brush = new SolidColorBrush(ColorOf(writes)) { Opacity = strength };
            brush.Freeze();
            return brush;
        }

        /// <param name="gone">So many milliseconds of it are over: the page was drawn anew meanwhile.</param>
        internal void Grow(int time, int gone) => BeginAnimation(GrownProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(time))
            { BeginTime = TimeSpan.FromMilliseconds(-gone), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        sealed class Peer : FrameworkElementAutomationPeer
        {
            internal Peer(SpeedCell cell) : base(cell) { }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override string GetNameCore() => ((SpeedCell)Owner)._spoken;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width < 2) return;
            bool right = Reading.FromRight;
            dc.DrawRectangle(Theme.Live("Track"), null, new Rect(0, 0, width, height));
            double bar = _share >= 0 ? Math.Max(3, Math.Round(width * Math.Min(1, _share) * Grown)) : 0;
            Rect Part(double from, double wide) => new Rect(right ? width - from - wide : from, 0, wide, height);
            if (bar > 0)
            {
                dc.DrawRectangle(Fill(_writes), null, Part(0, bar));
                // (the same words over the bar and beside it, each in the ink that is read on it)
                Color ink = Theme.DarkInkOn(ColorOf(_writes)) ? Colors.Black : Colors.White;
                dc.PushClip(new RectangleGeometry(Part(0, bar)));
                Letters(dc, right, new SolidColorBrush(ink), new SolidColorBrush(ink) { Opacity = 0.86 });
                dc.Pop();
            }
            if (bar >= width) return;
            dc.PushClip(new RectangleGeometry(Part(bar, width - bar)));
            Letters(dc, right, Theme.Live("Text"), Theme.Live("Text2"));
            dc.Pop();
        }

        void Letters(DrawingContext dc, bool right, Brush ink, Brush quiet)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText Drawn(string text, bool bold, double size, Brush with) => Reading.Drawn(text, bold ? Reading.Strong : Reading.Plain, size, with, dpi);
            void At(FormattedText text, double from, double top) => dc.Write(text, new Point(right ? ActualWidth - from - text.Width : from, top));
            bool there = _share >= 0;
            var value = Drawn(_value, there, !there ? 13 : _head != null ? 23 : 15, there || _strong ? ink : quiet);
            var unit = _unit == null ? null : Drawn(_unit, false, _head != null ? 14 : 12, quiet);
            double top = (ActualHeight - value.Height) / 2;
            if (_head != null)
            {
                var head = Drawn(_head, false, 12, quiet);
                var note = _note == null ? null : Drawn(_note, false, 12, quiet);
                if (note != null && note.Width > ActualWidth - 2 * Side) note = null;       // (its tip says it too)
                double all = head.Height + value.Height + (note?.Height ?? 0);
                top = (ActualHeight - all) / 2;
                At(head, Side, top);
                top += head.Height;
                if (note != null) At(note, Side, top + value.Height);
            }
            // a number and its unit stay in this order, whichever way the page runs
            double wide = value.Width + (unit == null ? 0 : 5 + unit.Width), left = right ? ActualWidth - Side - wide : Side;
            dc.Write(value, new Point(left, top));
            if (unit != null) dc.Write(unit, new Point(left + value.Width + 5, top + value.Baseline - unit.Baseline));
        }
    }

    /// <summary>How fast a disk reads from its start to its end, as one hill, with a thin line for the test before.  Under it stand the
    /// speed at the start, on average and at the end; with the pointer over it, the one there.</summary>
    sealed class CurvePicture : FrameworkElement
    {
        const double Hill = 72, Letters = 12, Foot = 20;

        readonly double[] _speeds, _before;
        readonly long _bytes;
        readonly Func<double, string> _say;
        int _at = -1;

        internal CurvePicture(double[] speeds, double[] before, long bytes, Func<double, string> say)
        {
            (_speeds, _before, _bytes, _say) = (speeds, before, bytes, say);
            Height = Hill + Foot;
            FlowDirection = FlowDirection.LeftToRight;      // (from the start of the disk to its end, as the other charts run)
            Loaded += (s, e) => Theme.Changed += InvalidateVisual;
            Unloaded += (s, e) => Theme.Changed -= InvalidateVisual;
        }

        static IEnumerable<double> Read(IEnumerable<double> speeds) => speeds.Where(speed => speed > 0);

        /// <summary>The average over the disk, and over its first and last tenth; 0 where nothing was read.</summary>
        internal static (double All, double Start, double End) Speeds(double[] speeds)
        {
            int part = Math.Max(1, speeds.Length / 10);
            double Mean(IEnumerable<double> some) => Read(some).DefaultIfEmpty(0).Average();
            return (Mean(speeds), Mean(speeds.Take(part)), Mean(speeds.Skip(speeds.Length - part)));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = Math.Max(0, Math.Min(_speeds.Length - 1, (int)(e.GetPosition(this).X / Math.Max(1, ActualWidth) * _speeds.Length)));
            if (at == _at) return;
            _at = at;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _at = -1;
            InvalidateVisual();
        }

#if TESTS
        internal void PointForTest(int at) { _at = at; InvalidateVisual(); }
#endif

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            if (width < 20) return;
            var whole = new Rect(0, 0, width, Hill);
            dc.DrawRectangle(Theme.Live("Track"), null, whole);
            double full = 1.12 * Math.Max(1, Read(_speeds).Concat(_before == null ? Array.Empty<double>() : Read(_before)).DefaultIfEmpty(1).Max());
            Brush ink = Theme.Live("Text2"), strong = Theme.Live("Text");
            double X(int i, int count) => count < 2 ? 0 : i * width / (count - 1);
            double Y(double speed) => Hill * (1 - speed / full);
            foreach (var (from, to) in Stretches(_speeds))
            {
                var points = Enumerable.Range(from, to - from + 1).Select(i => new Point(X(i, _speeds.Length), Y(_speeds[i]))).ToList();
                if (points.Count == 1) points.Add(new Point(Math.Min(width, points[0].X + width / _speeds.Length), points[0].Y));
                dc.DrawGeometry(SpeedCell.Fill(false, SpeedCell.Faint), null, Line(new[] { new Point(points[0].X, Hill) }.Concat(points).Concat(new[] { new Point(points[points.Count - 1].X, Hill) }), closed: true));
                dc.DrawGeometry(null, new Pen(SpeedCell.Fill(false), 2.5) { LineJoin = PenLineJoin.Round }, Line(points, closed: false));
            }
            if (_before != null)
                foreach (var (from, to) in Stretches(_before).Where(part => part.To > part.From))
                    dc.DrawGeometry(null, new Pen(strong, 1), Line(Enumerable.Range(from, to - from + 1).Select(i => new Point(X(i, _before.Length), Y(_before[i]))), closed: false));
            for (int i = 0; i < _speeds.Length; i++)     // (a place that could not be read)
                if (_speeds[i] < 0) dc.DrawRectangle(Theme.Live("DangerText"), null, new Rect(Math.Min(width - 3, X(i, _speeds.Length)), 0, 3, Hill));
            var (all, start, end) = Speeds(_speeds);
            double foot = Hill + 4;
            if (_at >= 0 && !double.IsNaN(_speeds[_at]))
            {
                double x = X(_at, _speeds.Length);
                dc.DrawRectangle(strong, null, new Rect(Math.Min(width - 1, Math.Round(x)), 0, 1, Hill));
                var there = Drawn(string.Format(Words.Get("{0} at {1}"), _speeds[_at] > 0 ? _say(_speeds[_at]) : Words.Get("Could not be read"),
                    Core.Drives.DriveHealth.MakerBytes((long)(_bytes * (_at / (double)Math.Max(1, _speeds.Length - 1))))), strong);
                dc.Write(there, new Point(Math.Max(0, Math.Min(width - there.Width, x - there.Width / 2)), foot));
                return;
            }
            if (all <= 0) return;
            FormattedText first = Drawn(string.Format(Words.Get("{0} at the start"), _say(start)), ink), middle = Drawn(string.Format(Words.Get("{0} on average"), _say(all)), strong),
                last = Drawn(string.Format(Words.Get("{0} at the end"), _say(end)), ink);
            if (first.Width + middle.Width + last.Width + 32 <= width)
            {
                dc.Write(first, new Point(0, foot));
                dc.Write(last, new Point(width - last.Width, foot));
                dc.Write(middle, new Point((width - middle.Width) / 2, foot));
            }
            else if (first.Width + last.Width + 16 <= width)
            {
                dc.Write(first, new Point(0, foot));
                dc.Write(last, new Point(width - last.Width, foot));
            }
            else dc.Write(middle, new Point(0, foot));
        }

        static IEnumerable<(int From, int To)> Stretches(double[] speeds)
        {
            for (int i = 0; i < speeds.Length; i++)
            {
                if (!(speeds[i] > 0)) continue;
                int from = i;
                while (i + 1 < speeds.Length && speeds[i + 1] > 0) i++;
                yield return (from, i);
            }
        }

        static Geometry Line(IEnumerable<Point> points, bool closed)
        {
            var all = points.ToList();
            var line = new StreamGeometry();
            using (var draw = line.Open())
            {
                draw.BeginFigure(all[0], closed, closed);
                draw.PolyLineTo(all.Skip(1).ToList(), !closed, true);
            }
            line.Freeze();
            return line;
        }

        FormattedText Drawn(string text, Brush ink) => Reading.Drawn(text, Reading.Plain, Letters, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    /// <summary>All tests of a drive side by side, the latest at the right, one column each: the one shown is bright, and a click shows another.</summary>
    sealed class CoursePicture : Panel
    {
        const double Tall = 48, Widest = 26, Narrowest = 3;

        internal CoursePicture(IReadOnlyList<(double Share, string Tip)> tests, int shown, bool writes, Action<int> choose)
        {
            Height = Tall;
            FlowDirection = FlowDirection.LeftToRight;      // time runs on to the right, as in the other charts
            SnapsToDevicePixels = true;
            for (int i = 0; i < tests.Count; i++)
            {
                int mine = i;
                var column = new Column(tests[i].Share, i == shown, writes) { ToolTip = tests[i].Tip };
                ToolTipService.SetInitialShowDelay(column, 150);
                column.MouseLeftButtonUp += (s, e) => choose(mine);
                Children.Add(column);
            }
            Loaded += (s, e) => Theme.Changed += Redraw;
            Unloaded += (s, e) => Theme.Changed -= Redraw;
        }

        void Redraw() { InvalidateVisual(); foreach (UIElement column in Children) column.InvalidateVisual(); }

        protected override Size MeasureOverride(Size room)
        {
            foreach (UIElement column in Children) column.Measure(room);
            return new Size(0, Tall);
        }

        protected override Size ArrangeOverride(Size room)
        {
            // the latest ones that have room
            double each = Math.Max(Narrowest, Math.Min(Widest, Math.Floor(room.Width / Math.Max(1, Children.Count))));
            int fit = Math.Min(Children.Count, (int)(room.Width / each)), left = Children.Count - fit;
            for (int i = 0; i < Children.Count; i++) Children[i].Arrange(i < left ? new Rect() : new Rect((i - left) * each, 0, each, Tall));
            return room;
        }

        protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Theme.Live("SectionLine"), null, new Rect(0, Tall - 1, ActualWidth, 1));

        sealed class Column : FrameworkElement
        {
            readonly double _share;
            readonly bool _shown, _writes;

            internal Column(double share, bool shown, bool writes)
            {
                (_share, _shown, _writes, Cursor) = (share, shown, writes, Cursors.Hand);
                MouseEnter += (s, e) => InvalidateVisual();
                MouseLeave += (s, e) => InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (ActualWidth <= 0) return;
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));     // (all of it takes the pointer)
                double tall = Math.Max(2, Math.Round((ActualHeight - 1) * Math.Max(0, Math.Min(1, _share)))), gap = ActualWidth >= 6 ? 2 : 1;
                dc.DrawRectangle(SpeedCell.Fill(_writes, _shown ? 1 : IsMouseOver ? 0.75 : SpeedCell.Faint), null, new Rect(0, ActualHeight - 1 - tall, ActualWidth - gap, tall));
            }
        }
    }
}
