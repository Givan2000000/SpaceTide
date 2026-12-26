using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The border of buttons, fields and of what floats over a page.  Its round ends are half circles however low it is, and its line
    /// is as clear round a corner as along a side (WPF's own border leaves a dark seam between a line and what it surrounds).
    /// With <see cref="Shade"/> it casts a soft shadow, without an effect, which would blur the words on it.
    /// </summary>
    public class Plate : Border
    {
        public static readonly DependencyProperty ShadeProperty =
            DependencyProperty.Register(nameof(Shade), typeof(double), typeof(Plate), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>How far its shadow reaches; what is around it has that much room.</summary>
        public double Shade { get => (double)GetValue(ShadeProperty); set => SetValue(ShadeProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            var whole = new Rect(RenderSize);
            if (whole.Width <= 0 || whole.Height <= 0) return;
            double corner = Math.Min(CornerRadius.TopLeft, Math.Min(whole.Width, whole.Height) / 2);
            for (double reach = Shade; reach > 0; reach--)
            {
                var ring = whole;
                ring.Inflate(reach, reach);
                ring.Offset(0, Shade / 4);
                dc.DrawRoundedRectangle(Dark(.72 * (Shade - reach + .5) / (Shade * Shade)), null, ring, corner + reach, corner + reach);
            }
            var (line, round) = (BorderThickness, CornerRadius);
            if (line != new Thickness(line.Left) || round != new CornerRadius(round.TopLeft))
            {
                base.OnRender(dc);
                return;
            }
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double edge = line.Left <= 0 || BorderBrush is null or SolidColorBrush { Color: { A: 0 } } ? 0 : Math.Max(1, Math.Round(line.Left * dip)) / dip;
            var inside = new Rect(edge, edge, Math.Max(0, whole.Width - 2 * edge), Math.Max(0, whole.Height - 2 * edge));
            double within = Math.Max(0, corner - edge);
            if (edge > 0 && Solid(Background)) dc.DrawRoundedRectangle(BorderBrush, null, whole, corner, corner);   // (all of it: nothing shows between the two)
            else if (edge > 0)
            {
                // seen through: its fill reaches under the line, so that no seam shows at the corners
                dc.DrawRoundedRectangle(Background, null, whole, corner, corner);
                dc.DrawGeometry(BorderBrush, null, new GeometryGroup { Children = { new RectangleGeometry(whole, corner, corner), new RectangleGeometry(inside, within, within) } });
                return;
            }
            dc.DrawRoundedRectangle(Background, null, inside, within, within);
        }

        static bool Solid(Brush ground) => ground is { Opacity: 1 } &&
            (ground is SolidColorBrush { Color: { A: 255 } } || ground is GradientBrush fall && fall.GradientStops.All(stop => stop.Color.A == 255));

        static Brush Dark(double strength)
        {
            var ink = new SolidColorBrush(Color.FromArgb((byte)Math.Round(strength * 255), 0, 0, 0));
            ink.Freeze();
            return ink;
        }
    }
}
