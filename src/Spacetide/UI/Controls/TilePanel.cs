using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>The items of a list as tiles of one size, side by side.  Only those in sight are made, as the rows of a list are.</summary>
    internal sealed class TilePanel : VirtualizingPanel, IScrollInfo
    {
        /// <summary>The least room of a tile: what is left over of the width is shared among those of a row.</summary>
        internal static readonly DependencyProperty TileProperty = DependencyProperty.Register("Tile", typeof(Size), typeof(TilePanel),
            new FrameworkPropertyMetadata(new Size(100, 100), FrameworkPropertyMetadataOptions.AffectsMeasure));

        /// <summary>What is free before the first of a row: it stands under the head of its column.</summary>
        internal static readonly DependencyProperty InsetProperty = DependencyProperty.Register("Inset", typeof(double), typeof(TilePanel),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        double Inset => (double)GetValue(InsetProperty);

        Size _view, _extent, _tile = new Size(1, 1);
        double _down;
        int _across = 1;

#if TESTS
        internal int Across => _across;
#endif

        /// <summary>The place a key goes to from another; null for one that goes nowhere among tiles.</summary>
        internal int? To(Key key, int from, int count)
        {
            if (count == 0) return null;
            from = Math.Max(0, from);
            int page = Math.Max(1, (int)(_view.Height / _tile.Height)) * _across;
            int Down(int by)
            {
                while (from + by >= count && by > _across) by -= _across;
                return from + by < count ? from + by : from / _across < (count - 1) / _across ? count - 1 : from;
            }
            int Up(int by) => from - by >= 0 ? from - by : from % _across;
            if (key == Reading.Along(Key.Left)) return Math.Max(0, from - 1);
            if (key == Reading.Along(Key.Right)) return Math.Min(count - 1, from + 1);
            return key switch
            {
                Key.Up => Up(_across), Key.Down => Down(_across), Key.PageUp => Up(page), Key.PageDown => Down(page), Key.Home => 0, Key.End => count - 1, _ => (int?)null,
            };
        }

        protected override Size MeasureOverride(Size room)
        {
            var made = InternalChildren;   // (asked for first: before that there is nothing that makes them)
            var maker = (IRecyclingItemContainerGenerator)ItemContainerGenerator;
            var least = (Size)GetValue(TileProperty);
            var list = ItemsControl.GetItemsOwner(this) as RangeList;
            if (list != null) list.Tiles = this;
            int count = list?.Items.Count ?? 0;
            var view = new Size(double.IsInfinity(room.Width) ? least.Width : room.Width, double.IsInfinity(room.Height) ? least.Height : room.Height);
            double wide = Math.Max(1, view.Width - Inset);
            _across = Math.Max(1, (int)(wide / least.Width));
            _tile = new Size(wide / _across, least.Height == least.Width ? wide / _across : least.Height);   // (a square one stays square)
            var extent = new Size(view.Width, (count + _across - 1) / _across * _tile.Height);
            bool other = view != _view || extent != _extent;
            (_view, _extent) = (view, extent);
            double down = Math.Max(0, Math.Min(_down, extent.Height - view.Height));
            other |= down != _down;
            _down = down;
            if (other) ScrollOwner?.InvalidateScrollInfo();

            int first = Math.Min(count, (int)(_down / _tile.Height) * _across), end = Math.Min(count, ((int)((_down + view.Height) / _tile.Height) + 1) * _across);
            for (int i = made.Count - 1; i >= 0; i--)
            {
                var at = new GeneratorPosition(i, 0);
                int item = maker.IndexFromGeneratorPosition(at);
                if (item >= first && item < end || made[i].IsKeyboardFocusWithin) continue;   // (the keyboard stays on its tile)
                maker.Recycle(at, 1);
                RemoveInternalChildRange(i, 1);
            }
            if (first < end)
            {
                var start = maker.GeneratorPositionFromIndex(first);
                int place = start.Offset == 0 ? start.Index : start.Index + 1;
                using (maker.StartAt(start, GeneratorDirection.Forward, true))
                    for (int i = first; i < end; i++, place++)
                    {
                        // (one that is used again is not told to be new)
                        var one = (UIElement)maker.GenerateNext(out _);
                        if (place < made.Count && made[place] == one) continue;
                        if (place < made.Count) InsertInternalChild(place, one);
                        else AddInternalChild(one);
                        maker.PrepareItemContainer(one);
                    }
            }
            foreach (UIElement one in made) one.Measure(_tile);
            return view;
        }

        protected override Size ArrangeOverride(Size size)
        {
            var maker = ItemContainerGenerator;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int item = maker.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                InternalChildren[i].Arrange(new Rect(new Point(Inset + item % _across * _tile.Width, item / _across * _tile.Height - _down), _tile));
            }
            return size;
        }

        // ------------------------------------------------------------------ the list scrolls it

        public ScrollViewer ScrollOwner { get; set; }
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentWidth => _extent.Width;
        public double ExtentHeight => _extent.Height;
        public double ViewportWidth => _view.Width;
        public double ViewportHeight => _view.Height;
        public double HorizontalOffset => 0;
        public double VerticalOffset => _down;
        public void SetHorizontalOffset(double offset) { }

        public void SetVerticalOffset(double offset)
        {
            offset = Math.Max(0, Math.Min(offset, _extent.Height - _view.Height));
            if (offset == _down || double.IsNaN(offset)) return;
            _down = offset;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();
        }

        double Wheel => Math.Max(48, _tile.Height / 2);
        public void LineUp() => SetVerticalOffset(_down - 16);
        public void LineDown() => SetVerticalOffset(_down + 16);
        public void MouseWheelUp() => SetVerticalOffset(_down - Wheel);
        public void MouseWheelDown() => SetVerticalOffset(_down + Wheel);
        public void PageUp() => SetVerticalOffset(_down - _view.Height);
        public void PageDown() => SetVerticalOffset(_down + _view.Height);
        public void LineLeft() { }
        public void LineRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }
        public void PageLeft() { }
        public void PageRight() { }

        protected override void BringIndexIntoView(int index) => Seek(index / _across * _tile.Height);

        public Rect MakeVisible(Visual visual, Rect part)
        {
            if (visual == this || !IsAncestorOf(visual)) return Rect.Empty;
            Seek(visual.TransformToAncestor(this).Transform(new Point()).Y + _down);
            return part;
        }

        void Seek(double top)
        {
            if (top < _down) SetVerticalOffset(top);
            else if (top + _tile.Height > _down + _view.Height) SetVerticalOffset(Math.Min(top, top + _tile.Height - _view.Height));
        }
    }
}
