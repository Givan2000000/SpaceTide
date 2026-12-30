using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A drive in the tile view: its name, a tank filled as far as the drive is used with the figures beside it, and what can
    /// be done with it.  The tank grows with the room there is, and the share stands in its middle.  A place that is not a drive has
    /// its sign where the tank would be.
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
    internal sealed class WaterGauge : Panel
    {
        readonly FrameworkElement _share;
        // Where the water runs through the share, its letters are in the ink of the air above the wave and in that of the water below it.
        readonly Sunk _sunk;
        readonly Border _above, _below;
        readonly double _used, _phase;
        readonly TranslateTransform _drift = new TranslateTransform();
        readonly Brush _water, _wave;
        readonly Pen _crest;

        internal WaterGauge(char letter, double used, FrameworkElement share)
        {
            _share = share;
            // Space successive letters around the wave by the golden angle, independent of card order.
            _phase = PhaseOf(letter);
            _used = Math.Min(1, used);
            if (_used > 0)
            {
                Brush ink;
                (_water, _wave, _crest, ink) = Theme.DriveWater(_used);
                if (_used >= 0.65) share.SetValue(TextBlock.ForegroundProperty, ink);
                else if (_used > 0.35 && share is TextBlock text)
                {
                    _sunk = new Sunk
                    {
                        Style = Reading.Texts, Text = text.Text, FontWeight = text.FontWeight, Foreground = ink,
                        HorizontalAlignment = text.HorizontalAlignment, VerticalAlignment = text.VerticalAlignment
                    };
                    Children.Add(_above = new Border { Child = share });
                    Children.Add(_below = new Border { Child = _sunk, IsHitTestVisible = false });
                    return;
                }
            }
            Children.Add(share);
        }

        static double PhaseOf(char letter) => letter * 0.382 % 1;

        /// <summary>The same tank without a share in it, for a list.</summary>
        internal static void Paint(DrawingContext dc, Size size, double corner, double used, char letter) => Paint(dc, size, corner, Math.Min(1, used), PhaseOf(letter), Theme.DriveWater(Math.Min(1, used)), null);

        static void Paint(DrawingContext dc, Size size, double corner, double used, double phase, (Brush Water, Brush Wave, Pen Crest, Brush) of, Transform drift)
        {
            var tank = new Rect(0.5, 0.5, size.Width - 1, size.Height - 1);
            dc.DrawRoundedRectangle(Theme.Live("Bg"), null, tank, corner, corner);
            if (used > 0)
            {
                dc.PushClip(new RectangleGeometry(tank, corner, corner));
                double swell = Swell(size, used);
                if (drift != null) dc.PushTransform(drift);
                dc.DrawGeometry(of.Wave, null, Wave(size, used, phase, -swell, size.Height));
                dc.DrawGeometry(of.Water, of.Crest, Wave(size, used, phase, swell, size.Height));
                if (drift != null) dc.Pop();
                dc.Pop();
            }
            dc.DrawRoundedRectangle(null, new Pen(Theme.Live(VolumeInfo.IsFull(used) ? "Warning" : "BorderBrush"), 1), tank, corner, corner);
        }

        // (the share is read out once)
        sealed class Sunk : TextBlock
        {
            protected override AutomationPeer OnCreateAutomationPeer() => null;
        }

        protected override Size MeasureOverride(Size room)
        {
            double side = Math.Min(room.Width, room.Height);
            if (_used < 0) _share.Width = _share.Height = Math.Round(side * 0.4);
            else
            {
                double size = Math.Round(side * 0.14 + 5.5);
                // The middle of the figures, not that of their line, is the middle of the tank.
                var font = TextBlock.GetFontFamily(_share);
                double low = size * (font.Baseline - font.LineSpacing / 2 -
                    new Typeface(font, FontStyles.Normal, TextBlock.GetFontWeight(_share), FontStretches.Normal).CapsHeight / 2);
                foreach (var text in new[] { _share, _sunk })
                {
                    text?.SetValue(TextBlock.FontSizeProperty, size);
                    text?.SetValue(MarginProperty, new Thickness(0, 0, 0, Math.Max(0, Math.Round(2 * low))));
                }
            }
            foreach (UIElement part in Children) part.Measure(new Size(side, side));
            return new Size(side, side);
        }

        protected override Size ArrangeOverride(Size size)
        {
            foreach (UIElement part in Children) part.Arrange(new Rect(size));
            if (_sunk != null)
            {
                _above.Clip = Wave(size, _used, _phase, Swell(size, _used), 0);
                _below.Clip = Wave(size, _used, _phase, Swell(size, _used), size.Height);
                _above.Clip.Transform = _below.Clip.Transform = _drift;   // (they sway with the water)
            }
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
            Paint(dc, RenderSize, corner, _used, _phase, (_water, _wave, _crest, null), _drift);
        }

        static double Swell(Size tank, double used) => Math.Min(tank.Width * 0.03, tank.Height * Math.Min(used, 1 - used));

        /// <summary>What lies between the wave and the bottom of the tank, or its top. Draw two periods so the tank always shows
        /// one full wave, even as it slides.</summary>
        static Geometry Wave(Size tank, double used, double phase, double swell, double end)
        {
            double level = tank.Height * (1 - used);
            var wave = new StreamGeometry();
            using (var line = wave.Open())
            {
                double start = -phase * tank.Width, half = tank.Width / 2;
                line.BeginFigure(new Point(start, level), true, false);
                for (int i = 0; i < 4; i++)
                {
                    double x = start + i * half;
                    line.BezierTo(new Point(x + half * 0.36, level - 2 * swell), new Point(x + half * 0.64, level - 2 * swell), new Point(x + half, level), true, true);
                    swell = -swell;
                }
                line.LineTo(new Point(start + 2 * tank.Width, end), false, false);
                line.LineTo(new Point(start, end), false, false);
            }
            return wave;
        }
    }
}
