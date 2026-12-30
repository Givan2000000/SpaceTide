using System;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Icicle chart: the sunburst unrolled.  The shown folder is the strip on the left, every column to the right is
    /// one level deeper, and the height of a block is its share of the space.  Heights are easier to compare than
    /// angles, and names fit in the blocks.
    /// </summary>
    public sealed class IcicleChart : CellChart
    {
        const double RootW = 30;
        internal const int LevelCount = 7;
        internal int LevelsOverride;
        static uint BucketColor => Theme.BucketArgb;
        int _levels = 5, _deepest;
        double _colW;

        protected override void Layout(Size size, long now)
        {
            // Block edges snap to device pixels. At fractional zoom the nearest one
            // can be beyond the last row, so lay out only the whole pixels that fit.
            double w = size.Width, h = Math.Floor(size.Height / Px) * Px;
            long total = Whole;
            Cells.Add(new Cell { Node = UpNode, Parent = Root, Box = new Rect(0, 0, RootW - 3 * Px, h), Color = Theme.ElevatedArgb, Bytes = total });
            if (total <= 0) return;
            // as many levels as fit with room for a name in each (a narrow window shows fewer, wider columns)
            _levels = LevelsOverride > 0 ? LevelsOverride :
                Detail == 0 ? 2 : Detail == 2 ? LevelCount : Math.Max(3, Math.Min(6, (int)((w - RootW) / 96)));
            _colW = (w - RootW) / _levels;
            _deepest = 0;
            LayoutNode(Root, 0, 0, h, -1, now);
            if (_deepest + 1 >= _levels) return;
            // folders that go less deep have the whole width all the same
            Cells.RemoveRange(1, Cells.Count - 1);
            _levels = _deepest + 1;
            _colW = (w - RootW) / _levels;
            LayoutNode(Root, 0, 0, h, -1, now);
        }

        void LayoutNode(int node, int depth, double y0, double y1, int branch, long now)
        {
            if (depth >= _levels) return;
            long total = BytesOf(node);
            if (total <= 0) return;
            _deepest = Math.Max(_deepest, depth);
            double span = y1 - y0;
            // The smallest block worth drawing grows with depth, so the right-hand columns stay calm instead of noisy.
            double min = depth == 0 ? 2 : depth == 1 ? 3 : 4;
            double x = Snap(RootW + depth * _colW);
            double cw = Math.Max(Px, Snap(RootW + (depth + 1) * _colW) - x - 2 * Px);
            double y = y0;
            var entries = EntriesOf(node);
            int c = entries.Count, k = 0;
            for (; k < c; k++)
            {
                int ch = entries[k];
                long m = BytesOf(ch);
                if (m <= 0) break;
                double hgt = span * m / total;
                if (hgt < min) break;
                int br = depth == 0 ? entries.Place(k) : branch;
                Cells.Add(new Cell
                {
                    Node = ch,
                    Parent = node,
                    Depth = depth,
                    Box = Block(x, cw, y, y + hgt),
                    Color = ColorOf(ch, br, depth, now),
                    Bytes = m,
                });
                if (Tree.IsDir(ch) && Tree.ChildCount[ch] > 0 && hgt >= 5) LayoutNode(ch, depth + 1, y, y + hgt, br, now);
                y += hgt;
            }
            // Where even the largest entry is too thin, put a few side by side in one strip.
            // The strip takes their combined height and each keeps its share of the area.
            if (depth == 0 && k == 0 && c > 0)
            {
                int limit = Math.Min(c, Math.Min(24, (int)(cw / 6)));
                long sum = 0;
                for (int i = 0; i < limit; i++) sum += BytesOf(entries[i]);
                double bottom = y + Math.Max(Px, span * sum / total), left = x;
                for (long used = 0; k < limit; k++)
                {
                    int ch = entries[k];
                    long bytes = BytesOf(ch);
                    if (bytes <= 0) break;
                    used += bytes;
                    double right = x + cw * used / sum;
                    Cells.Add(new Cell { Node = ch, Parent = node, Box = Block(left, right - left, y, bottom),
                        Color = ColorOf(ch, entries.Place(k), 0, now), Bytes = bytes });
                    left = right;
                }
                y = bottom;
            }
            if (k < c && y1 - y > 0.75)
            {
                long rest = RestOf(entries, k);
                if (rest > 0)
                    Cells.Add(new Cell { Node = -1, Parent = node, Depth = depth, Box = Block(x, cw, y, Math.Min(y1, y + span * rest / total)), Color = BucketColor, Bytes = rest, Count = c - k });
            }
        }

        /// <summary>A block between two heights, with one pixel of air under it when it is tall enough to spare one.</summary>
        Rect Block(double x, double w, double top, double bottom)
        {
            double t = Snap(top), b = Snap(bottom);
            double h = b - t;
            if (h >= 3 * Px) h -= Px;
            return new Rect(x, t, w, Math.Max(Px, h));
        }

        protected override void DrawOver(DrawingContext dc)
        {
            int budget = 700;
            foreach (var c in Cells)
            {
                if (c.Node == UpNode)
                {
                    DrawRootStrip(dc, c);
                    continue;
                }
                if (budget <= 0) break;
                if (!ShowNames || c.Box.Width < 40 || c.Box.Height < 13) continue;
                var ink = Lit.LettersOn(c.Color);
                string name = c.Node >= 0 ? NameOf(c.Node) : string.Format(Words.Get("{0} smaller"), c.Count.ToString("N0"));
                var nameFt = Line(name, c.Box.Height < 17 ? 11 : 12, ink, c.Box.Width - 12, semibold: c.Node >= 0);
                if (nameFt.Width < 14) continue;
                bool two = c.Box.Height >= 34;
                double textH = nameFt.Height + (two ? 15 : 0);
                double ty = c.Box.Y + (c.Box.Height - textH) / 2;
                dc.Write(nameFt, new Point(c.Box.X + 6, ty));
                if (two)
                {
                    var sizeFt = Line(Said(c.Bytes), 12, ink, c.Box.Width - 12);
                    dc.Write(sizeFt, new Point(c.Box.X + 6, ty + nameFt.Height - 1));
                }
                budget--;
            }
        }

        /// <summary>The shown folder, written bottom to top along the left edge; an arrow says it leads up.</summary>
        void DrawRootStrip(DrawingContext dc, Cell c)
        {
            bool canGoUp = AppState.I.CanGoUpFrom(Tree, Root);
            double cx = c.Box.X + c.Box.Width / 2, cy = c.Box.Y + c.Box.Height / 2;
            double top = canGoUp ? 28 : 8;
            if (canGoUp) DrawIcon(dc, "IcArrowUp", cx - 7, 8, 14, UpBrush);
            var ft = Line(NameOf(Root) + "   " + Said(c.Bytes), 12, Ink, Math.Max(20, c.Box.Height - top - 12));
            double mid = top + (c.Box.Height - top) / 2;
            dc.PushTransform(new RotateTransform(-90, cx, mid));
            dc.Write(ft, new Point(cx - ft.Width / 2, mid - ft.Height / 2));
            dc.Pop();
        }
    }
}
