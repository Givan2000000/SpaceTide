using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>What a page shows where its results will be: the tool's sign (style EmptySign), a heading (EmptyTitle) and a
    /// line of help (EmptyText). In a low window the sign gives way, then the help, so that the words stay whole.</summary>
    public class EmptyState : StackPanel
    {
        public EmptyState()
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            MaxWidth = 500;
        }

        protected override Size MeasureOverride(Size available)
        {
            var sign = Children[0];
            var help = Children.Count > 2 ? Children[2] as TextBlock : null;
            sign.Visibility = Visibility.Visible;
            help?.ClearValue(MaxHeightProperty);
            var size = base.MeasureOverride(available);
            if (size.Height <= available.Height) return size;
            sign.Visibility = Visibility.Collapsed;
            size = base.MeasureOverride(new Size(available.Width, double.PositiveInfinity));
            if (size.Height <= available.Height || help == null) return base.MeasureOverride(available);
            help.MaxHeight = 0;
            return base.MeasureOverride(available);
        }
    }
}
