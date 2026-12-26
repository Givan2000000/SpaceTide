using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Parts side by side on one line, always.  Where the room is short, the parts that can be missed are left out, the one with
    /// the highest <see cref="DropProperty">Drop</see> first, instead of a second line or words cut in half; a group that can
    /// (<see cref="OverflowGroup"/>) folds to its menu before that.  Parts aligned right stand at the end of the line.
    /// </summary>
    public class OneLine : Panel
    {
        /// <summary>How soon a part is left out: 0 never, else the higher the sooner.</summary>
        public static readonly DependencyProperty DropProperty = DependencyProperty.RegisterAttached("Drop", typeof(int), typeof(OneLine), new PropertyMetadata(0));
        public static int GetDrop(DependencyObject part) => (int)part.GetValue(DropProperty);
        public static void SetDrop(DependencyObject part, int value) => part.SetValue(DropProperty, value);

        /// <summary>The Drop of the part this one stands in for, being shorter: it is there only while that one is left out.</summary>
        public static readonly DependencyProperty InsteadProperty = DependencyProperty.RegisterAttached("Instead", typeof(int), typeof(OneLine), new PropertyMetadata(0));
        public static int GetInstead(DependencyObject part) => (int)part.GetValue(InsteadProperty);
        public static void SetInstead(DependencyObject part, int value) => part.SetValue(InsteadProperty, value);

        /// <summary>What stands between two parts at the least, on every such line; their own margins count.</summary>
        internal double Gap { get; set; } = 8;

        /// <summary>A command without a plate: two of them may stand close, as each has room of its own around its words.</summary>
        public static readonly DependencyProperty FlatProperty = DependencyProperty.RegisterAttached("Flat", typeof(bool), typeof(OneLine), new PropertyMetadata(false));
        public static bool GetFlat(DependencyObject part) => (bool)part.GetValue(FlatProperty);
        public static void SetFlat(DependencyObject part, bool value) => part.SetValue(FlatProperty, value);

        double Close => TryFindResource("CommandGap") is double close ? close : Gap;
        internal static bool IsCommand(UIElement part) => GetFlat(part) || part is Picker or OverflowGroup or ContentControl { Content: Picker };

        /// <summary>How much further in a line over a list begins that opens with words: where the signs of its menus are.</summary>
        double WordsIn => Over != null ? ListTop.Start - ListTop.Before : 0;
        ListTop Over => Parent as ListTop ?? (Parent as Panel)?.Parent as ListTop;

        /// <summary>Room that is kept after the parts at the left for something that is not in this line, and where it begins.</summary>
        internal double Tail { get => _tail; set { if (value != _tail) { _tail = value; InvalidateMeasure(); } } }
        double _tail;
        internal double TailAt { get; private set; }
        double Kept => _tail > 0 ? _tail + Math.Min(Gap, Close) : 0;

        static bool Says(UIElement part) => part is FrameworkElement one && part.DesiredSize.Width > one.Margin.Left + one.Margin.Right;

        double Between(UIElement one, UIElement next) => one is FrameworkElement a && next is FrameworkElement b
            ? Math.Max(0, (IsCommand(one) && IsCommand(next) ? Math.Min(Gap, Close) : Gap) - a.Margin.Right - b.Margin.Left) : 0;

        /// <summary>How wide these are side by side.</summary>
        double Row(IEnumerable<UIElement> parts)
        {
            double width = 0;
            UIElement last = null;
            foreach (var part in parts)
            {
                width += part.DesiredSize.Width;
                if (!Says(part)) continue;
                if (last != null) width += Between(last, part);
                last = part;
            }
            return width;
        }

        /// <summary>How wide what always stays is, with nothing of it cut.</summary>
        internal double Least { get; private set; }

        /// <summary>How wide all of it is, with nothing left out.</summary>
        internal double Whole { get; private set; }

        int _dropped = int.MaxValue;   // parts from this Drop on are left out
        double _leave;

        /// <summary>Width that the parts that can be missed leave to what stands beside this line.</summary>
        internal double Leave { get => _leave; set { if (value != _leave) { _leave = value; InvalidateMeasure(); } } }

        /// <summary>The part that stands for those left out, only while there are any.</summary>
        protected UIElement Rest { get; set; }

        protected int FirstLeft => _dropped;

        /// <summary>There is no room for this part now.</summary>
        internal bool LeavesOut(UIElement part) => part.Visibility == Visibility.Visible && Left(part);

        bool Left(UIElement part) => part == Rest ? _dropped == int.MaxValue : GetDrop(part) >= _dropped || GetInstead(part) is int longer && longer > 0 && longer < _dropped;

        static readonly DependencyProperty KeylessProperty = DependencyProperty.RegisterAttached("Keyless", typeof(bool), typeof(OneLine));

        /// <summary>What is left out is no stop of the Tab key either.</summary>
        static void Keyless(UIElement part, bool left)
        {
            part.SetValue(KeylessProperty, left);
            if (left)
            {
                System.Windows.Input.KeyboardNavigation.SetTabNavigation(part, System.Windows.Input.KeyboardNavigationMode.None);
                System.Windows.Input.KeyboardNavigation.SetIsTabStop(part, false);
                return;
            }
            part.ClearValue(System.Windows.Input.KeyboardNavigation.TabNavigationProperty);
            part.ClearValue(System.Windows.Input.KeyboardNavigation.IsTabStopProperty);
        }

        protected override Size MeasureOverride(Size room)
        {
            double inset = InternalChildren.OfType<FrameworkElement>().FirstOrDefault(part => part.Visibility == Visibility.Visible && part.HorizontalAlignment != HorizontalAlignment.Right) is TextBlock ? WordsIn : 0;
            var available = new Size(Math.Max(0, room.Width - Kept - inset), room.Height);
            var group = InternalChildren.OfType<OverflowGroup>().FirstOrDefault();
            foreach (UIElement part in InternalChildren) if (part != group) part.Measure(new Size(double.PositiveInfinity, available.Height));
            var parts = InternalChildren.Cast<UIElement>().ToArray();
            if (group != null)
            {
                // (the group itself, and room before and after it)
                group.Folded = Row(parts.Where(part => part != group)) + group.Whole + 2 * Gap > available.Width - Leave;
                group.Measure(new Size(double.PositiveInfinity, available.Height));
            }
            Least = Row(parts.Where(part => GetDrop(part) == 0 && GetInstead(part) == 0));
            Whole = Row(parts.Where(part => part != Rest && GetInstead(part) == 0));
            double Room() => Row(parts.Where(part => !Left(part)));
            _dropped = int.MaxValue;
            while (Room() > available.Width - Leave && parts.Where(part => !Left(part)).Select(GetDrop).DefaultIfEmpty().Max() is int next && next > 0) _dropped = next;
            double over = Room() - available.Width;
            // what has to stay and is still too long: the first text of it ends in dots, or goes where only the dots had room; without a
            // text its first part (never the sign for the rest)
            bool Stays(UIElement part) => !Left(part) && part.DesiredSize.Width > 0;
            if (over > 0 && (parts.FirstOrDefault(part => Stays(part) && part is TextBlock) ?? parts.FirstOrDefault(part => Stays(part) && part != Rest)) is UIElement first)
            {
                double left = Math.Max(0, first.DesiredSize.Width - over);
                if (first is TextBlock text && left < text.Margin.Left + text.Margin.Right + 1.5 * text.FontSize) left = 0;
                first.Measure(new Size(left, available.Height));
            }
            return new Size(Math.Min(Room(), available.Width) + Kept + inset, parts.Where(part => !Left(part)).Select(part => part.DesiredSize.Height).DefaultIfEmpty().Max());
        }

        protected override Size ArrangeOverride(Size final)
        {
            double start = 0, end = final.Width;
            // (a part that opens the line because the ones before it are left out or say nothing begins where they would)
            var parts = InternalChildren.OfType<FrameworkElement>().Where(part => part.DesiredSize.Width > 0);
            var first = parts.FirstOrDefault(part => !Left(part) && part.DesiredSize.Width > part.Margin.Left + part.Margin.Right);
            if (first != null && first.HorizontalAlignment != HorizontalAlignment.Right)
            {
                if (first != parts.First())
                {
                    start = -first.Margin.Left;
                    foreach (var silent in parts.TakeWhile(part => part != first)) if (!Left(silent)) start -= silent.DesiredSize.Width;
                }
                if (first is TextBlock) start += WordsIn;
            }
            UIElement before = null, after = null;
            foreach (UIElement part in InternalChildren)
            {
                double width = part.DesiredSize.Width;
                bool left = Left(part);
                if (left != (bool)part.GetValue(KeylessProperty)) Keyless(part, left);
                if (left) { part.Arrange(new Rect(0, -10000, width, part.DesiredSize.Height)); continue; }
                bool last = part is FrameworkElement { HorizontalAlignment: HorizontalAlignment.Right };
                if (Says(part))
                {
                    if (last)
                    {
                        if (after != null) end -= Between(part, after);
                        after = part;
                    }
                    else
                    {
                        if (before != null) start += Between(before, part);
                        before = part;
                    }
                }
                part.Arrange(new Rect(last ? end -= width : start, 0, width, final.Height));
                if (!last) start += width;
            }
            double tail = before == null ? 0 : start + Math.Max(0, (IsCommand(before) ? Close : Gap) - ((FrameworkElement)before).Margin.Right);
            if (tail != TailAt)
            {
                TailAt = tail;
                Over?.InvalidateArrange();   // (what stands there moves too when only this line was laid out again)
            }
            return final;
        }
    }
}
