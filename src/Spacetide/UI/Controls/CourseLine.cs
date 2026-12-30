using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>A small line in a row of a list: how a size came to be what it is.</summary>
    public sealed class CourseLine : FrameworkElement
    {
        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(object), typeof(CourseLine),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(CourseLine),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public CourseLine() => FlowDirection = FlowDirection.LeftToRight;   // (time goes to the right in every language)

        // (as an object: a template cannot set a property that is an array)
        public object Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
        public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            if (Values is double[] { Length: > 1 } values && ActualWidth >= 12 && ActualHeight >= 8)
                FigurePicture.DrawCourse(dc, new Rect(RenderSize), values, new Pen(Ink, 1.6) { LineJoin = PenLineJoin.Round });
        }
    }
}
