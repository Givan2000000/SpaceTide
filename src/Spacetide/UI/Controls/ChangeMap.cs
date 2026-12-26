using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The folders of a scan as blocks of their size, and where it changed, in the colors of the list: a folder that grew is
    /// red, from below by as much of it as is new, one that shrank is green with an outline, by as much of it as is gone, and
    /// the rest is dark.  A saved scan knows folders and not files, so the map shows no more than that.
    /// </summary>
    public sealed class ChangeMap : FrameworkElement, IKeyChart
    {
        const double Gap = 5, Least = 14;   // between blocks, and the smallest one worth drawing
        const double Edge = 3;              // room for the line around a chosen block
        const double Side = 3;              // of a folder's box, left, right and below what is in it
        const int Deepest = 4;

        readonly ToolTip _tip = new ToolTip { Placement = PlacementMode.Mouse };
        readonly DispatcherTimer _wait;
        readonly List<(int Node, Rect Box)> _blocks = new List<(int, Rect)>();   // a folder before those in it
        FileTree _tree;
        int _root = -1, _chosen = -1, _hover = -1;
        Func<int, (long Change, long Of)> _change;
        bool _written;
        DrawingGroup _still;
        (Size Size, Brush Ink, double Dpi) _stillFor;

        internal event Action<int> Picked;
        /// <summary>The menu of a folder that was right-clicked.</summary>
        internal Func<int, ContextMenu> MenuOf;
        internal MapZoom Zoom { get; }

        public ChangeMap()
        {
            Zoom = new MapZoom(() =>
            {
                _root = Zoom.At;
                PointAt(-1);
                Redraw();
            });
            ClipToBounds = true;
            FlowDirection = FlowDirection.LeftToRight;
            Margin = new Thickness(8, 0, 8, 0);
            _tip.PlacementTarget = this;
            _wait = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(ToolTipService.GetInitialShowDelay(this)) };
            _wait.Tick += (s, e) =>
            {
                _wait.Stop();
                _tip.IsOpen = _hover >= 0;
            };
            Unloaded += (s, e) => PointAt(-1);
            var keys = new ChartKeys(this, tell => _blocks.ForEach(block => tell(block.Node, block.Box)))
            {
                Within = node => _tree.Parent[node],
                Chosen = () => _chosen,
                Show = node =>
                {
                    int block = node < 0 ? -1 : BlockOf(node);
                    PointAt(block, byKey: true);
                    return block < 0 ? default : new Point((_blocks[block].Box.Left + _blocks[block].Box.Right) / 2, (_blocks[block].Box.Top + _blocks[block].Box.Bottom) / 2);
                },
                Enter = node => Picked?.Invoke(node),
                In = node => Zoom.In(node),
                Out = () => Zoom.Up(),
                Menu = (node, at) => Zoom.Offer(MenuOf?.Invoke(node), node, this, at),
            };
            ItemMenu.SetPicked(this, () => (_tree, keys.At));
        }

        /// <param name="change">How much a folder grew or shrank, and the size that is a part of: after it grew, or before it shrank.</param>
        /// <param name="written">How much was written in it instead, of its size.</param>
        internal void Show(FileTree tree, int root, Func<int, (long Change, long Of)> change, bool written)
        {
            Zoom.Start(tree, root);
            (_tree, _root, _change, _written) = (tree, Zoom.At, change, written);
            PointAt(-1);
            Redraw();
        }

        /// <summary>Lets go of the scan it shows: whoever has its figures has none of them any more.</summary>
        internal void Forget()
        {
            if (_tree == null) return;
            PointAt(-1);
            _blocks.Clear();
            (_tree, _change) = (null, null);
            Redraw();
        }

        internal void Redraw()
        {
            _still = null;
            InvalidateVisual();
        }

        /// <summary>Marks a folder, or the block it is in; -1 for none.</summary>
        internal void Choose(int node)
        {
            _chosen = node;
            Zoom.See(node);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            if (_tree == null || ActualWidth < 60 || ActualHeight < 60) return;
            var style = (RenderSize, Theme.Muted, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (_still == null || style != _stillFor)
            {
                // (the blocks are others now: none of them is pointed at until the mouse moves)
                _wait.Stop();
                _tip.IsOpen = false;
                _hover = -1;
                _blocks.Clear();
                _still = new DrawingGroup();
                using (var still = _still.Open()) DrawInside(still, _root, new Rect(Edge, Edge, ActualWidth - 2 * Edge + Gap, ActualHeight - 2 * Edge + Gap), 0);
                _still.Freeze();
                _stillFor = style;
            }
            dc.DrawDrawing(_still);
            if (_hover >= 0) LayoutMetrics.DrawBox(dc, Theme.Live("HoverOverlay"), _blocks[_hover].Box, 2, new Pen(Theme.Text2, 1));
            int chosen = BlockOf(_chosen);
            if (chosen < 0) return;
            var box = _blocks[chosen].Box;
            LayoutMetrics.DrawBox(dc, null, Rect.Inflate(box, 2, 2), 2, new Pen(Theme.Live("PickEdge"), 2));
            LayoutMetrics.DrawBox(dc, null, Rect.Inflate(box, 0.5, 0.5), 1, new Pen(Theme.Live("Bg"), 1));
        }

        /// <summary>The block of a folder, or of the nearest one around it that has its own.</summary>
        int BlockOf(int node)
        {
            for (; node >= 0 && node != _root; node = _tree.Parent[node])
            {
                int block = _blocks.FindIndex(b => b.Node == node);
                if (block >= 0) return block;
            }
            return -1;
        }

        /// <summary>The folders in one that are at least so large, the largest first, as the scan keeps them.</summary>
        List<int> FoldersIn(int node, double least)
        {
            var folders = new List<int>();
            for (int k = 0, start = _tree.ChildStart[node]; k < _tree.ChildCount[node]; k++)
            {
                int child = _tree.ChildList[start + k];
                if (_tree.MetricOf(child) < least) break;
                if (_tree.IsDir(child)) folders.Add(child);
            }
            return folders;
        }

        void DrawInside(DrawingContext dc, int node, Rect room, int depth)
        {
            double all = Math.Max(1, _tree.MetricOf(node)), scale = room.Width * room.Height / all;
            var shown = FoldersIn(node, Least * Least * 2 / scale);
            if (depth == 0 && shown.Count == 0)   // (nothing but files: the folder itself)
            {
                DrawFolder(dc, node, new Rect(room.X, room.Y, room.Width - Gap, room.Height - Gap), Deepest);
                return;
            }
            var areas = shown.ConvertAll(folder => _tree.MetricOf(folder) * scale);
            // the files right in the folder, and the folders too small to draw, are one dark block
            double rest = room.Width * room.Height - areas.Sum();
            int at = -1;
            if (rest > Least * Least * 2)
            {
                at = areas.FindIndex(area => area < rest);
                if (at < 0) at = areas.Count;
                areas.Insert(at, rest);
                shown.Insert(at, -1);
            }
            var boxes = new Rect[areas.Count];
            TreemapChart.Squarify(areas, room, boxes);
            for (int i = 0; i < boxes.Length; i++)
            {
                var box = boxes[i];
                box = new Rect(Math.Round(box.X), Math.Round(box.Y), Math.Max(0, Math.Round(box.Width) - Gap), Math.Max(0, Math.Round(box.Height) - Gap));
                if (box.Width < 2 || box.Height < 2) continue;
                if (i == at) dc.DrawRectangle(Theme.Track, null, box);
                else DrawFolder(dc, shown[i], box, depth + 1);
            }
        }

        void DrawFolder(DrawingContext dc, int folder, Rect box, int depth)
        {
            // folders that hold nothing but one folder have one block, with the way through them
            int inner = folder;
            var names = new List<string> { _tree.ShownName(folder) };
            const double whole = 0.94;
            for (List<int> only; names.Count < 9 && (only = FoldersIn(inner, Math.Max(1, _tree.MetricOf(inner) * whole))).Count == 1;)
            {
                inner = only[0];
                names.Add(_tree.GetName(inner));
            }
            var (change, of) = ChangeOf(folder);
            bool open = depth < Deepest && box.Width >= 150 && box.Height >= 110 && SaysMore(inner, change, Math.Max(1, _tree.MetricOf(inner) * (1 - whole)));
            double head = box.Width < 48 || box.Height < 40 ? 0 : open && depth == 1 ? 25 : 20;
            var body = box;
            if (head > 0)
            {
                // the folder's box, with its name in the title bar, as in the treemap
                dc.DrawRectangle(new SolidColorBrush(Visuals.FromArgb(Theme.MapBox(depth - 1))), null, box);
                DrawName(dc, names, change, new Rect(box.X + 5, box.Y + 1, box.Width - 10, box.Height), open && depth == 1 ? 15 : 12.5);
                body = new Rect(box.X + Side, box.Y + head, box.Width - 2 * Side, box.Height - head - Side);
            }
            _blocks.Add((folder, box));
            if (open) DrawInside(dc, inner, new Rect(body.X, body.Y, body.Width + Gap, body.Height + Gap), depth);
            else DrawChange(dc, change, of, body);
        }

        (long Change, long Of) ChangeOf(int folder) => _change?.Invoke(folder) ?? default;

        /// <summary>The folders in one show where it is, or where it changed: without theirs the change is that of the folder itself.</summary>
        bool SaysMore(int folder, long change, double least)
        {
            if (change == 0) return FoldersIn(folder, least).Count > 0;
            long inside = 0;
            for (int k = 0, start = _tree.ChildStart[folder]; k < _tree.ChildCount[folder]; k++)
                if (_tree.IsDir(_tree.ChildList[start + k])) inside += Math.Abs(ChangeOf(_tree.ChildList[start + k]).Change);
            return inside >= Math.Abs(change) / 4;
        }

        void DrawName(DrawingContext dc, List<string> names, long change, Rect box, double size)
        {
            FormattedText Text(string text, double points, Brush ink, FontWeight weight) =>
                Reading.Drawn(text, new Typeface(Reading.Font, FontStyles.Normal, weight, FontStretches.Normal), points, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            FormattedText Title(string text) => Text(text, size, change == 0 ? Theme.Text2 : Theme.Text, change == 0 ? FontWeights.Normal : FontWeights.SemiBold);
            var amount = change == 0 ? null : Text(_written ? Format.Bytes(change) : Format.SignedBytes(change), 12, Theme.Text2, FontWeights.Normal);
            var title = Title(TreemapChart.Fitting(names, box.Width - (amount == null ? 0 : amount.Width + 8), text => Title(text).Width));
            if (amount != null && title.Width + 8 + amount.Width > box.Width && box.Width < 170) amount = null;
            title.MaxTextWidth = box.Width - (amount == null ? 0 : amount.Width + 8);
            title.MaxLineCount = 1;
            title.Trimming = TextTrimming.CharacterEllipsis;
            dc.Write(title, new Point(box.X + 1, box.Y));
            if (amount != null) dc.Write(amount, new Point(box.X + 9 + title.Width, box.Y + title.Baseline - amount.Baseline));
        }

        // (the theme's own brush, not the live one: the finished drawing is frozen, and with it all it is drawn with)
        Brush InkOf(long change) => (Brush)FindResource(_written ? "Water" : change > 0 ? "DangerBrush" : "Success");

        void DrawChange(DrawingContext dc, long change, long of, Rect box)
        {
            if (change == 0)
            {
                dc.DrawRectangle(Theme.Track, null, box);
                return;
            }
            var ink = InkOf(change);
            dc.DrawRectangle(Theme.Track, null, box);
            dc.PushOpacity(0.3);
            dc.DrawRectangle(ink, null, box);
            dc.Pop();
            double lit = Math.Min(box.Height, Math.Max(4, Math.Round(box.Height * Math.Min(1, Math.Abs(change) / (double)Math.Max(1, of)))));
            dc.DrawRectangle(ink, null, new Rect(box.X, box.Bottom - lit, box.Width, lit));
            if (change < 0) dc.DrawRectangle(null, new Pen(ink, 2), Rect.Inflate(box, -1, -1));
        }

        // ------------------------------------------------------------------ the mouse

        int BlockAt(Point at) => _blocks.FindLastIndex(block => block.Box.Contains(at));

        /// <summary>Outlines what the mouse rests on in the list; -1 for nothing.</summary>
        internal void Point(int node) => PointAt(BlockOf(node), fromList: true);

        void PointAt(int block, bool fromList = false, bool byKey = false)
        {
            if (_hover == block) return;
            _hover = block;
            _wait.Stop();
            _tip.IsOpen = false;
            Cursor = block < 0 ? null : Cursors.Hand;
            InvalidateVisual();
            if (block < 0 || fromList) return;   // (the list says what it is)
            int node = _blocks[block].Node;
            var (change, of) = ChangeOf(node);
            long size = change == 0 ? _tree.MetricOf(node) : change > 0 ? of : of + change;
            _tip.Content = _tree.GetPath(node) + "\n" + Format.Bytes(size) + (change == 0 ? "" : ", " +
                (_written ? string.Format(Words.Get("{0} recently written"), Format.Bytes(change)) : Format.SignedBytes(change)));
            _tip.Placement = byKey ? PlacementMode.Bottom : PlacementMode.Mouse;
            _tip.PlacementRectangle = byKey ? _blocks[block].Box : Rect.Empty;
            _wait.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e) => PointAt(BlockAt(e.GetPosition(this)));

        protected override void OnMouseLeave(MouseEventArgs e) => PointAt(-1);

        int NodeAt(Point at) => BlockAt(at) is int block && block >= 0 ? _blocks[block].Node : -1;

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            int node = NodeAt(e.GetPosition(this));
            if (e.ChangedButton == MouseButton.Middle) Zoom.Reset();
            else if (e.ChangedButton != MouseButton.Left || node < 0) return;
            else if (e.ClickCount == 2) Zoom.In(node);
            else Picked?.Invoke(node);
            e.Handled = true;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            e.Handled = true;
            Zoom.Turn(e.Delta, () => NodeAt(e.GetPosition(this)));
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            int node = NodeAt(e.GetPosition(this));
            if (node >= 0) Picked?.Invoke(node);
            Zoom.Offer(node < 0 ? null : MenuOf?.Invoke(node), node, this);
        }

#if TESTS
        internal int NodeAtForTest(Point at) => NodeAt(at);
        internal void PointAtForTest(int node) => PointAt(node < 0 ? -1 : BlockOf(node));
#endif
    }
}
