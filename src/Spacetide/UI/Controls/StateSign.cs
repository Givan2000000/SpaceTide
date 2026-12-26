using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>What a <see cref="StateSign"/> shows in its square.</summary>
    public enum SignMark
    {
        /// <summary>Nothing is known yet.</summary>
        Empty,
        /// <summary>All is well: whole, complete.</summary>
        Full,
        /// <summary>A part of it is there.</summary>
        Part,
        /// <summary>Half filled: at work.</summary>
        Half,
        /// <summary>Needs a look.</summary>
        Dot,
        /// <summary>Needs something to be done.</summary>
        Alarm,
        /// <summary>Gone.</summary>
        Cross,
    }

    /// <summary>
    /// A state as a small square, beside the words that say it: the health of a drive, how much of a deleted file is left.  Each
    /// one has a shape of its own, so that it is told apart without its colour too.
    /// </summary>
    public sealed class StateSign : FrameworkElement
    {
        public static readonly DependencyProperty MarkProperty = DependencyProperty.Register(nameof(Mark), typeof(SignMark), typeof(StateSign),
            new FrameworkPropertyMetadata(SignMark.Empty, FrameworkPropertyMetadataOptions.AffectsRender));
        public SignMark Mark { get => (SignMark)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(StateSign),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

        public StateSign()
        {
            Width = Height = 12;
            VerticalAlignment = VerticalAlignment.Center;
            SnapsToDevicePixels = true;
            FlowDirection = FlowDirection.LeftToRight;
        }

        protected override void OnRender(DrawingContext dc) => Draw(dc, Mark, Ink, new Rect(0, 0, ActualWidth, ActualHeight));

        /// <summary>The same square inside a picture that has many of them.</summary>
        internal static void Draw(DrawingContext dc, SignMark mark, Brush ink, Rect box)
        {
            if (ink == null || box.Width < 1 || box.Height < 1) return;
            double side = box.Width, line = side < 10 ? 1 : 1.5;
            void Fill(double left, double top, double width, double height) =>
                dc.DrawRectangle(ink, null, new Rect(box.X + left * side, box.Y + top * side, width * side, height * side));
            if (mark == SignMark.Full)
            {
                dc.DrawRectangle(ink, null, box);
                return;
            }
            var pen = new Pen(ink, line);
            dc.DrawRectangle(null, pen, new Rect(box.X + line / 2, box.Y + line / 2, box.Width - line, box.Height - line));
            switch (mark)
            {
                case SignMark.Part: Fill(0, 0.5, 1, 0.5); break;
                case SignMark.Half: Fill(0, 0, 0.5, 1); break;
                case SignMark.Dot: Fill(1 / 3.0, 1 / 3.0, 1 / 3.0, 1 / 3.0); break;
                case SignMark.Alarm:
                    Fill(5 / 12.0, 0.25, 1 / 6.0, 0.29);
                    Fill(5 / 12.0, 0.625, 1 / 6.0, 0.125);
                    break;
                case SignMark.Cross:
                    var (from, to) = (0.25 * side, 0.75 * side);
                    dc.DrawLine(pen, new Point(box.X + from, box.Y + from), new Point(box.X + to, box.Y + to));
                    dc.DrawLine(pen, new Point(box.X + to, box.Y + from), new Point(box.X + from, box.Y + to));
                    break;
            }
        }
    }
}
