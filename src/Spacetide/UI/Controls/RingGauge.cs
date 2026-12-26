using System;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>Circular gauge (used / free) drawn with an arc.</summary>
    public sealed class RingGauge : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(RingGauge),
            new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(RingGauge),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(RingGauge),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
        public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
        public Brush Brush { get => (Brush)GetValue(BrushProperty); set => SetValue(BrushProperty, value); }
        public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

        public RingGauge() => FlowDirection = FlowDirection.LeftToRight;

        static Brush DefaultTrack => Theme.Track;
        static Brush DefaultBrush => (Brush)Application.Current.FindResource("AccentGradient");

        static Brush Freeze(Brush b)
        {
            b.Freeze();
            return b;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0) return;
            double t = Math.Min(Thickness, size / 3);
            double r = (size - t) / 2;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            var track = new Pen(Track ?? DefaultTrack, t);
            dc.DrawEllipse(null, track, c, r, r);
            double v = Math.Max(0, Math.Min(1, Value));
            if (v > 0) Arc(dc, new Pen(Brush ?? DefaultBrush, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, c, r, v);
        }

        /// <summary>A share of a circle, from the top clockwise.</summary>
        internal static void Arc(DrawingContext dc, Pen pen, Point middle, double r, double share)
        {
            if (share >= 0.9999)
            {
                dc.DrawEllipse(null, pen, middle, r, r);
                return;
            }
            double angle = share * 2 * Math.PI;
            var arc = new StreamGeometry();
            using (var to = arc.Open())
            {
                to.BeginFigure(new Point(middle.X, middle.Y - r), false, false);
                to.ArcTo(new Point(middle.X + r * Math.Sin(angle), middle.Y - r * Math.Cos(angle)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true, false);
            }
            arc.Freeze();
            dc.DrawGeometry(null, pen, arc);
        }
    }
}
