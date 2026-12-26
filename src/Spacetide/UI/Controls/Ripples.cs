using System;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Soft light that runs along the bands of a <see cref="RoutePicture"/> toward where the files go, while they do.  Only this
    /// thin layer is drawn again, one shape with one moving brush; the picture under it stays as it is.
    /// </summary>
    internal sealed class Ripples : Moving
    {
        /// <summary>One ripple to the next, and how far they come in a second.</summary>
        const double Apart = 150, Speed = 84;
        static readonly GradientStopCollection Light = Stops();

        internal RoutePicture Over;
        /// <summary>The run they stand for; still while it is held.</summary>
        internal Func<bool> Runs = () => false;

        protected override bool Moves => Settings.Current.MovingCharts && Runs();

        static GradientStopCollection Stops()
        {
            GradientStop At(double at, byte strength) => new GradientStop(Color.FromArgb(strength, 255, 255, 255), at);
            var stops = new GradientStopCollection { At(0, 0), At(.45, 0), At(.8, 58), At(.88, 58), At(1, 0) };
            stops.Freeze();
            return stops;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Over?.Stream == null || !Settings.Current.MovingCharts) return;
            double at = Now * Speed % Apart;
            if (Reading.FromRight) at = -at;
            var brush = new LinearGradientBrush(Light, new Point(at, 0), new Point(at + (Reading.FromRight ? -Apart : Apart), 0))
            {
                MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat,
            };
            brush.Freeze();
            dc.DrawGeometry(brush, null, Over.Stream);
        }
    }
}
