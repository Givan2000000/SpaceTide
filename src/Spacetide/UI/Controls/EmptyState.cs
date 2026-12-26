using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>What a page shows where its results will be: the tool's sign (style EmptySign), a heading (EmptyTitle) and a
    /// line of help (EmptyText). In a low window the sign gives way, so that the words stay whole.</summary>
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
            sign.Visibility = Visibility.Visible;
            var size = base.MeasureOverride(available);
            if (size.Height <= available.Height) return size;
            sign.Visibility = Visibility.Collapsed;
            return base.MeasureOverride(available);
        }
    }
}
