using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Spacetide.UI.Controls
{
    /// <summary>A line of a list's row that is as wide as the list is seen, whatever its columns take: it asks for no width of its own, so the list never scrolls sideways for it.</summary>
    public sealed class SeenWide : Decorator
    {
        static readonly DependencyProperty RoomProperty = DependencyProperty.Register("Room", typeof(double), typeof(SeenWide),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        double Room => (double)GetValue(RoomProperty);

        public SeenWide() => SetBinding(RoomProperty, new Binding(nameof(ScrollViewer.ViewportWidth)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1) });

        protected override Size MeasureOverride(Size available)
        {
            Child.Measure(new Size(Room, double.PositiveInfinity));
            return new Size(0, Child.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            Child.Arrange(new Rect(0, 0, Math.Max(Room, Child.DesiredSize.Width), final.Height));
            return final;
        }
    }
}
