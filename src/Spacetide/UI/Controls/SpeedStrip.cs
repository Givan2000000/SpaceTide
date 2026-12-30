using System;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// How far a transfer is and how fast it went there, in one picture: it fills from its start to where the work is now, as
    /// high as the speed was at each point.
    /// </summary>
    internal sealed class SpeedStrip : FrameworkElement
    {
        const int Points = 180;
        readonly float[] _speeds = new float[Points];
        int _last = -1;
        double _at, _most;

        internal bool Empty => _last < 0;

        /// <summary>The speed in bytes a second with this much of the work done.</summary>
        internal void Add(double fraction, double speed)
        {
            fraction = Math.Max(0, Math.Min(1, fraction));
            int point = Math.Min(Points - 1, (int)(fraction * Points));
            if (point < _last) _last = -1;   // (what is left grew, or its next part began)
            for (int i = _last + 1; i <= point; i++) _speeds[i] = (float)speed;
            _speeds[point] = (float)speed;
            _last = point;
            _at = fraction;
            _most = 0;
            for (int i = 0; i <= point; i++) _most = Math.Max(_most, _speeds[i]);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            var ground = Theme.Live("Bg");
            var ink = Theme.Live("CopySpeed");
            dc.DrawRectangle(ground, null, new Rect(0, 0, w, h));
            if (_last < 0 || w <= 0 || h <= 0) return;
            double end = Math.Max(1, w * _at), step = w / Points;
            double High(int i) => h - 4 - (_most > 0 ? _speeds[Math.Min(i, _last)] / _most * (h - 14) : 0);
            var line = new StreamGeometry();
            var area = new StreamGeometry();
            void Follow(StreamGeometryContext to)
            {
                for (int i = 1; i <= _last && i * step < end; i++) to.LineTo(new Point(i * step, High(i)), true, true);
                to.LineTo(new Point(end, High(_last)), true, true);
            }
            using (var to = line.Open())
            {
                to.BeginFigure(new Point(0, High(0)), false, false);
                Follow(to);
            }
            using (var to = area.Open())
            {
                to.BeginFigure(new Point(0, h), true, true);
                to.LineTo(new Point(0, High(0)), false, false);
                Follow(to);
                to.LineTo(new Point(end, h), false, false);
            }
            line.Freeze();
            area.Freeze();
            dc.PushOpacity(0.28);
            dc.DrawGeometry(ink, null, area);
            dc.Pop();
            dc.DrawGeometry(null, new Pen(ink, 1.5) { LineJoin = PenLineJoin.Round }, line);
            dc.DrawRectangle(ink, null, new Rect(Math.Min(w, end) - 1, 0, 1, h));
        }
    }
}
