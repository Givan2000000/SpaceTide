using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Flow: the shown folder as a bar on the left, and a band from it to each thing inside it, as wide as that thing
    /// is large - and on from there, level by level.  Where the space goes is followed with the eye, like water
    /// through a delta; names stand beside the bars, not squeezed into them.
    /// </summary>
    public sealed class FlowChart : CellChart
    {
        struct Band
        {
            public double X0, X1, FromTop, FromBottom, ToTop, ToBottom;
            public uint Color;
        }

        struct Stop
        {
            public int Node, Parent, Count;
            public double X, Y, H, LabelW;
            public long Bytes;
            public uint Color;
            public bool Spaced;
        }

        const double BarW = 10;
        readonly List<Band> _bands = new List<Band>();
        readonly List<Stop> _stops = new List<Stop>();
        double[] _x = new double[0], _next = new double[0];
        int _levels, _deepest;
        double _top, _bottom;

        protected override void Layout(Size size, long now)
        {
            _bands.Clear();
            _stops.Clear();
            double w = size.Width, h = size.Height;
            long total = Whole;
            AddHead(w, total);
            if (total <= 0) return;
            // as many levels as fit with room for a name beside each bar
            _levels = Detail == 0 ? 2 : Detail == 2 ? 5 : Math.Max(2, Math.Min(5, (int)(w / 150)));
            _x = new double[_levels + 1];
            _next = new double[_levels + 1];
            _top = HeadH + 2;
            _bottom = h - 2;
            double room = _bottom - _top;
            // Once to see how much the gaps between the bars push the columns down, then again with the bars that
            // much shorter; what a last folder's gaps still add is squeezed out of every height alike.
            _deepest = 1;
            double over = Run(room / total, now, false) - _bottom;
            _levels = _deepest;   // (folders that go less deep have the whole width all the same)
            double unit = w / (0.4 + (_levels - 1) + 0.85);
            for (int k = 1; k <= _levels; k++) _x[k] = Snap(0.4 * unit + (k - 1) * unit);
            double scale = over > 0 ? room / total * Math.Max(0.45, (room - over) / room) : room / total;
            double end = Run(scale, now, true);
            double squeeze = end > _bottom ? room / (end - _top) : 1;
            for (int i = 0; i < _stops.Count; i++)
            {
                var s = _stops[i];
                s.Y = Snap(_top + (s.Y - _top) * squeeze);
                s.H = Math.Max(Px, s.H * squeeze);
                _stops[i] = s;
            }
            for (int i = 0; i < _bands.Count; i++)
            {
                var b = _bands[i];
                b.FromTop = _top + (b.FromTop - _top) * squeeze;
                b.FromBottom = _top + (b.FromBottom - _top) * squeeze;
                b.ToTop = _top + (b.ToTop - _top) * squeeze;
                b.ToBottom = _top + (b.ToBottom - _top) * squeeze;
                _bands[i] = b;
            }
            // the shown folder: its bar leads up, like the strip above
            Cells.Add(new Cell { Node = UpNode, Parent = Root, Box = new Rect(0, _top, BarW, Math.Max(Px, total * scale * squeeze)), Color = Theme.ElevatedArgb, Bytes = total });
            foreach (var s in _stops)
            {
                // the name beside the bar takes the mouse with it; the bar itself is what lights up
                double hit = s.Spaced ? 16 : s.H;
                double labelW = s.LabelW > 0 && hit >= 12 ? s.LabelW : 0;
                Cells.Add(new Cell { Node = s.Node, Parent = s.Parent, Box = new Rect(s.X, s.Y + (s.H - hit) / 2, BarW + (labelW > 0 ? 6 + labelW : 0), hit), Flat = true, Bytes = s.Bytes, Count = s.Count });
                Cells.Add(new Cell { Node = s.Node, Parent = s.Parent, Depth = 1, Box = new Rect(s.X, s.Y, BarW, s.H), Color = s.Color, Bytes = s.Bytes, Count = s.Count });
            }
        }

        /// <summary>Lays the levels out at this many units for a byte; returns how far down the lowest bar reaches.</summary>
        double Run(double scale, long now, bool keep)
        {
            for (int k = 0; k < _next.Length; k++) _next[k] = _top;
            double end = _top;
            Spread(Root, 1, _top, scale, -1, now, keep, ref end);
            return end;
        }

        void Spread(int node, int level, double fromTop, double scale, int branch, long now, bool keep, ref double end)
        {
            if (level > _levels) return;
            long total = BytesOf(node);
            if (total <= 0) return;
            _deepest = Math.Max(_deepest, level);
            double gap = level == 1 ? 8 : level == 2 ? 5 : 3, min = level == 1 ? 2 : 3;
            double x = _x[level], labelW = (level < _levels ? _x[level + 1] : ActualWidth) - x - BarW - 14;
            double from = fromTop;           // where on the folder's own bar the next band leaves
            double y = Math.Max(_next[level], fromTop);
            var entries = EntriesOf(node);
            int c = entries.Count, k = 0;
            // If no band is wide enough, space the first labels out without widening their bands.
            int show = level == 1 && c > 0 && BytesOf(entries[0]) * scale < min
                ? Math.Min(8, (int)((_bottom - _top) / 48)) : 0;
            if (show > 0) gap = 22;
            for (; k < c; k++)
            {
                int ch = entries[k];
                long m = BytesOf(ch);
                if (m <= 0) break;
                double hgt = m * scale;
                if (hgt < min && k >= show) break;
                int br = level == 1 ? entries.Place(k) : branch;
                uint color = ColorOf(ch, br, level - 1, now);
                if (keep)
                {
                    _stops.Add(new Stop { Node = ch, Parent = node, X = x, Y = y, H = hgt, Bytes = m, Color = color, LabelW = labelW, Spaced = show > 0 });
                    _bands.Add(new Band { X0 = _x[level - 1] + BarW, X1 = x, FromTop = from, FromBottom = from + hgt, ToTop = y, ToBottom = y + hgt, Color = color });
                }
                if (Tree.IsDir(ch) && Tree.ChildCount[ch] > 0 && hgt >= 6) Spread(ch, level + 1, y, scale, br, now, keep, ref end);
                end = Math.Max(end, y + hgt);
                from += hgt;
                y += hgt + gap;
            }
            if (k < c)
            {
                long rest = RestOf(entries, k);
                double hgt = rest * scale;
                if (hgt >= 1)
                {
                    if (keep)
                    {
                        _stops.Add(new Stop { Node = -1, Parent = node, Count = c - k, X = x, Y = y, H = hgt, Bytes = rest, Color = Theme.BucketArgb, LabelW = labelW });
                        _bands.Add(new Band { X0 = _x[level - 1] + BarW, X1 = x, FromTop = from, FromBottom = from + hgt, ToTop = y, ToBottom = y + hgt, Color = Theme.BucketArgb });
                    }
                    end = Math.Max(end, y + hgt);
                    y += hgt + gap;
                }
            }
            _next[level] = y;
        }

        protected override void DrawUnder(DrawingContext dc)
        {
            // the bands: see-through, so the card shows and the names on them stay readable
            uint alpha = Theme.IsLight ? 0x70000000u : 0x58000000u;
            foreach (var b in _bands)
            {
                double mid = (b.X0 + b.X1) / 2;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(b.X0, b.FromTop), true, true);
                    ctx.BezierTo(new Point(mid, b.FromTop), new Point(mid, b.ToTop), new Point(b.X1, b.ToTop), true, false);
                    ctx.LineTo(new Point(b.X1, b.ToBottom), true, false);
                    ctx.BezierTo(new Point(mid, b.ToBottom), new Point(mid, b.FromBottom), new Point(b.X0, b.FromBottom), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(BrushFor((Lit.Seen(b.Color) & 0x00FFFFFFu) | alpha), null, g);
            }
        }

        protected override void DrawOver(DrawingContext dc)
        {
            DrawHead(dc, ActualWidth, Words.Get("The wider the band, the more space it leads to"));
            if (!ShowNames) return;
            int budget = 400;
            foreach (var s in _stops)
            {
                if (budget <= 0) break;
                if (s.H < 12 && !s.Spaced || s.LabelW < 30) continue;
                string name = s.Node >= 0 ? NameOf(s.Node) : string.Format(Words.Get("{0} smaller"), s.Count.ToString("N0"));
                double tx = s.X + BarW + 6;
                bool two = s.H >= 30;
                var nameFt = Line(name, s.H < 16 ? 11 : 12, s.Node >= 0 ? Ink : InkSoft, s.LabelW, semibold: s.Node >= 0 && s.H >= 16);
                double ty = s.Y + (s.H - nameFt.Height - (two ? 15 : 0)) / 2;
                dc.Write(nameFt, new Point(tx, ty));
                if (two) dc.Write(Line(Said(s.Bytes), 12, InkSoft, s.LabelW), new Point(tx, ty + nameFt.Height - 1));
                else if (s.LabelW - nameFt.Width > 56)
                    dc.Write(Text(Said(s.Bytes), 11, InkSoft), new Point(tx + nameFt.Width + 7, ty + (nameFt.Height - 14) / 2 + 0.5));
                budget--;
            }
        }
    }
}
