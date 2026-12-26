using System;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>The progress bars that are drawn: water that rises along the bar, segments that fill one by one, a comet with
    /// its tail, and a thin line.</summary>
    public sealed class DrawnProgress : Moving
    {
        static DependencyProperty Part(string name, Type type, object usual) => DependencyProperty.Register(name, type, typeof(DrawnProgress),
            new FrameworkPropertyMetadata(usual, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty KindProperty = Part(nameof(Kind), typeof(BarMotion), BarMotion.Line);
        public BarMotion Kind { get => (BarMotion)GetValue(KindProperty); set => SetValue(KindProperty, value); }
        public static readonly DependencyProperty ValueProperty = Part(nameof(Value), typeof(double), 0d);
        public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
        public static readonly DependencyProperty MostProperty = Part(nameof(Most), typeof(double), 100d);
        public double Most { get => (double)GetValue(MostProperty); set => SetValue(MostProperty, value); }
        /// <summary>Nobody knows yet how much there is to do.</summary>
        public static readonly DependencyProperty UnknownProperty = Part(nameof(Unknown), typeof(bool), false);
        public bool Unknown { get => (bool)GetValue(UnknownProperty); set => SetValue(UnknownProperty, value); }
        public static readonly DependencyProperty InkProperty = Part(nameof(Ink), typeof(Brush), null);
        public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
        public static readonly DependencyProperty TrackProperty = Part(nameof(Track), typeof(Brush), null);
        public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

        protected override bool Moves => Kind != BarMotion.Line || Unknown;

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width < 4 || height < 2) return;
            double front = width * Math.Max(0, Math.Min(1, Most > 0 ? Value / Most : 0));
            if (Kind == BarMotion.Tide) Water(dc, width, height, front);
            else if (Kind == BarMotion.Segments) Segments(dc, width, height, front);
            else Line(dc, width, height, front);
        }

        void Water(DrawingContext dc, double width, double height, double front)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), height / 2, height / 2));
            dc.DrawRectangle(Track, null, new Rect(0, 0, width, height));
            if (Unknown) front = width;
            double level = height * (Unknown ? 0.62 : 0.3);
            Wave(dc, Ink, front, level, height, height * 0.15, -1.5, 0.45);
            Wave(dc, Ink, front, level, height, height * 0.15, 2.4, 1);
            dc.Pop();
        }

        /// <summary>One wave on the move, filled down to the bottom.</summary>
        internal static void Wave(DrawingContext dc, Brush ink, double width, double level, double bottom, double rise, double pace, double strength)
        {
            if (width <= 0) return;
            var wave = new StreamGeometry();
            using (var draw = wave.Open())
            {
                draw.BeginFigure(new Point(0, bottom), true, true);
                for (double x = 0; ; x += 4)
                {
                    double at = Math.Min(x, width);
                    draw.LineTo(new Point(at, level + Math.Sin(at / 11 + Now * pace) * rise), false, false);
                    if (at == width) break;
                }
                draw.LineTo(new Point(width, bottom), false, false);
            }
            dc.PushOpacity(strength);
            dc.DrawGeometry(ink, null, wave);
            dc.Pop();
        }

        void Segments(DrawingContext dc, double width, double height, double front)
        {
            const double step = 9, gap = 2;
            int count = Math.Max(1, (int)((width + gap) / step));
            double done = front / width * count, run = Now * 9 % (count + 6);
            for (int i = 0; i < count; i++)
            {
                var block = new Rect(i * step, 0, step - gap, height);
                double lit = Unknown ? Math.Max(0, 1 - Math.Abs(run - 3 - i) / 3) : i + 1 <= done ? 1 : i < done ? 0.45 + 0.35 * Math.Sin(Now * 4) : 0;
                dc.DrawRoundedRectangle(Track, null, block, 1.5, 1.5);
                if (lit <= 0) continue;
                dc.PushOpacity(lit);
                dc.DrawRoundedRectangle(Ink, null, block, 1.5, 1.5);
                dc.Pop();
            }
        }

        void Line(DrawingContext dc, double width, double height, double front)
        {
            double top = Math.Round(height / 2) - 1, tail = 0;
            dc.DrawRectangle(Track, null, new Rect(0, top, width, 2));
            if (Unknown)
            {
                // to the end and back
                double way = (1 - Math.Cos(Now * 2)) / 2, piece = Math.Min(90, width / 3);
                tail = way * (width - piece);
                front = tail + piece;
            }
            if (front > tail) dc.DrawRectangle(Ink, null, new Rect(tail, top, front - tail, 2));
            if (Kind != BarMotion.Comet) return;
            var head = new Point(Math.Max(3, Math.Min(width - 3, front)), top + 1);
            double glow = height / 2 * (0.8 + 0.2 * Math.Sin(Now * 4));
            dc.PushOpacity(0.25);
            dc.DrawEllipse(Ink, null, head, glow, glow);
            dc.Pop();
            dc.DrawEllipse(Ink, null, head, 3, 3);
        }
    }

    /// <summary>The task icons that are drawn: a drop of water, a moon on its way round, and bars that rise and fall.</summary>
    public sealed class DrawnTask : Moving
    {
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(DrawnTask),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
        public TaskAnimation Kind { get; set; }

        public DrawnTask() => Width = Height = 20;

        protected override void OnRender(DrawingContext dc)
        {
            var center = new Point(10, 10);
            if (Kind == TaskAnimation.Bars)
            {
                for (int i = 0; i < 3; i++)
                {
                    double tall = 9 + 6 * Math.Sin(Now * 5 - i * 1.1);
                    dc.DrawRoundedRectangle(Ink, null, new Rect(2.5 + i * 5.5, 18 - tall, 4, tall), 1, 1);
                }
                return;
            }
            dc.PushOpacity(0.4);
            dc.DrawEllipse(null, new Pen(Ink, 1.5), center, 8.2, 8.2);
            dc.Pop();
            if (Kind == TaskAnimation.Orbit)
            {
                dc.DrawEllipse(Ink, null, center, 2.6, 2.6);
                dc.DrawEllipse(Ink, null, center + new Vector(Math.Sin(Now * 4) * 8.2, -Math.Cos(Now * 4) * 8.2), 2.2, 2.2);
                return;
            }
            dc.PushClip(new EllipseGeometry(center, 7, 7));
            DrawnProgress.Wave(dc, Ink, 20, 9.5, 20, 1.6, 4, 1);
            dc.Pop();
        }
    }
}
