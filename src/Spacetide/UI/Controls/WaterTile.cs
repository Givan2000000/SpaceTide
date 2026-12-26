using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A drive in the tile view: its name, a tank filled as far as the drive is used with the figures beside it, and what can
    /// be done with it.  The tank grows with the room there is; the share stands in the water or, above it, in the air: the level
    /// never runs through it.  A place that is not a drive has its sign where the tank would be.
    /// </summary>
    public sealed class WaterTile : Panel
    {
        const double Edge = 14, Beside = 16, LeastTank = 68, MostTank = 168;

        readonly FrameworkElement _head, _words, _foot;
        readonly WaterGauge _gauge;
        double _room, _side = LeastTank;   // the height a tile can have, the side of its tank
        Rect _tank;
#if TESTS
        internal Rect TankForTest => _tank;
        internal WaterGauge GaugeForTest => _gauge;
#endif

        internal WaterTile(FrameworkElement head, WaterGauge gauge, FrameworkElement words, FrameworkElement foot)
        {
            _gauge = gauge;
            foreach (var part in new[] { _head = head, gauge, _words = words, _foot = foot }) Children.Add(part);
        }

        /// <summary>Makes the tank as large as a tile of this height has room for.</summary>
        internal void Grow(double height)
        {
            _room = height;
            InvalidateMeasure();
        }

        /// <summary>The least it is wide: neither what can be done nor the first figure is broken or cut.</summary>
        internal double Least()
        {
            var all = new Size(double.PositiveInfinity, double.PositiveInfinity);
            var figure = ((Panel)_words).Children[0];
            _foot.Measure(all);
            figure.Measure(all);
            return Math.Max(_foot.DesiredSize.Width, LeastTank + 2 * Edge + Beside + figure.DesiredSize.Width) + 2;
        }

        protected override Size MeasureOverride(Size room)
        {
            _head.Measure(room);
            _foot.Measure(room);
            _side = Math.Round(Math.Max(LeastTank, Math.Min(MostTank, Math.Min(room.Width * 0.36, _room - 2 - _head.DesiredSize.Height - _foot.DesiredSize.Height - 2 * Edge))));
            _gauge.Measure(new Size(_side, _side));
            _words.Measure(new Size(Math.Max(0, room.Width - _side - 2 * Edge - Beside), double.PositiveInfinity));
            return new Size(room.Width, _head.DesiredSize.Height + 2 * Edge + Math.Max(_side, _words.DesiredSize.Height) + _foot.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double top = _head.DesiredSize.Height, foot = _foot.DesiredSize.Height, body = size.Height - top - foot;
            _head.Arrange(new Rect(0, 0, size.Width, top));
            _foot.Arrange(new Rect(0, size.Height - foot, size.Width, foot));
            _tank = new Rect(Edge, top + Math.Round((body - _side) / 2), _side, _side);
            double left = _tank.Right + Beside;
            _words.Arrange(new Rect(left, top + Math.Round((body - _words.DesiredSize.Height) / 2), Math.Max(0, size.Width - left - Edge), _words.DesiredSize.Height));
            _gauge.Arrange(_tank);
            return size;
        }
    }

    /// <summary>The same water level, lettering and hover motion on drive tiles and beside the list.</summary>
    internal sealed class WaterGauge : Decorator
    {
        readonly FrameworkElement _share;
        readonly double _used, _phase;
        readonly TranslateTransform _drift = new TranslateTransform();
        readonly Brush _water, _wave;
        readonly Pen _crest;

        internal WaterGauge(char letter, double used, FrameworkElement share)
        {
            Child = _share = share;
            // Space successive letters around the wave by the golden angle, independent of card order.
            _phase = letter * 0.382 % 1;
            _used = Math.Min(1, used);
            if (_used > 0)
            {
                Brush ink;
                (_water, _wave, _crest, ink) = Theme.DriveWater(_used);
                if (_used >= 0.5) share.SetValue(TextBlock.ForegroundProperty, ink);
            }
        }

        protected override Size MeasureOverride(Size room)
        {
            double side = Math.Min(room.Width, room.Height);
            if (_used < 0) _share.Width = _share.Height = Math.Round(side * 0.4);
            else _share.SetValue(TextBlock.FontSizeProperty, Math.Round(side * 0.14 + 5.5));
            _share.Measure(new Size(side, side));
            return new Size(side, side);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double level = size.Height * (1 - Math.Max(0, _used));
            _share.Arrange(_used < 0.5 ? new Rect(0, 0, size.Width, level) : new Rect(0, level, size.Width, size.Height - level));
            return size;
        }

        /// <summary>Slide the existing drawing once and back. No timer or redrawing the curve each frame.</summary>
        internal void Sway()
        {
            int time = Settings.Current.Moves(700);
            if (time == 0 || App.Unattended || _used <= 0 || _used >= 1 || _drift.X != 0) return;
            var slide = new DoubleAnimation(0, ActualWidth * (_phase < 0.5 ? -0.14 : 0.14), TimeSpan.FromMilliseconds(time))
            {
                AutoReverse = true, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop
            };
            Timeline.SetDesiredFrameRate(slide, 24);
            _drift.BeginAnimation(TranslateTransform.XProperty, slide);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 1 || ActualHeight < 1) return;
            double corner = ((CornerRadius)FindResource("Radius8")).TopLeft;
            var tank = new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1);
            dc.DrawRoundedRectangle(Theme.Live("Bg"), null, tank, corner, corner);
            if (_used > 0)
            {
                dc.PushClip(new RectangleGeometry(tank, corner, corner));
                double level = ActualHeight * (1 - _used), swell = Math.Min(ActualWidth * 0.03, Math.Min(level, ActualHeight - level));
                dc.PushTransform(_drift);
                dc.DrawGeometry(_wave, null, Wave(level, -swell));
                dc.DrawGeometry(_water, _crest, Wave(level, swell));
                dc.Pop();
                dc.Pop();
            }
            dc.DrawRoundedRectangle(null, new Pen(Theme.Live("BorderBrush"), 1), tank, corner, corner);
        }

        /// <summary>Draw two periods so the tank always shows one full wave, even as it slides.</summary>
        Geometry Wave(double level, double swell)
        {
            var wave = new StreamGeometry();
            using (var line = wave.Open())
            {
                double start = -_phase * ActualWidth, half = ActualWidth / 2;
                line.BeginFigure(new Point(start, level), true, false);
                for (int i = 0; i < 4; i++)
                {
                    double x = start + i * half;
                    line.BezierTo(new Point(x + half * 0.36, level - 2 * swell), new Point(x + half * 0.64, level - 2 * swell), new Point(x + half, level), true, true);
                    swell = -swell;
                }
                line.LineTo(new Point(start + 2 * ActualWidth, ActualHeight), false, false);
                line.LineTo(new Point(start, ActualHeight), false, false);
            }
            return wave;
        }
    }
}
