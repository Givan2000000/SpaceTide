using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The space an item takes, drawn behind its whole row from the list's edge: a wide bar is a large item, and its colour
    /// says what it is.  The row's words stand on it.  It can be a line under the row or stripes instead (Settings).
    /// </summary>
    public sealed class RowBar : FrameworkElement
    {
        static readonly FrameworkPropertyMetadata Nothing = new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender);

        /// <summary>The item's share of all that is listed, 0 to 1.</summary>
        public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(RowBar), Nothing);
        public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }

        /// <summary>Its share of the folder it is in, drawn fainter behind; 0 where that is not shown.</summary>
        public static readonly DependencyProperty WithinProperty = DependencyProperty.Register(nameof(Within), typeof(double), typeof(RowBar),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Within { get => (double)GetValue(WithinProperty); set => SetValue(WithinProperty, value); }

        public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(RowBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

        /// <summary>The colour it takes while its row is chosen. (Not laid over Ink: what Ink is bound to would not be asked again meanwhile.)</summary>
        public static readonly DependencyProperty PickedInkProperty = DependencyProperty.Register(nameof(PickedInk), typeof(Brush), typeof(RowBar),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush PickedInk { get => (Brush)GetValue(PickedInkProperty); set => SetValue(PickedInkProperty, value); }

        /// <summary>How far into its row a bar can go, the same for all rows of a list; 0 for the whole row.</summary>
        internal static readonly DependencyProperty EndProperty = DependencyProperty.RegisterAttached("End", typeof(double), typeof(RowBar),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.Inherits, Redraw));
        internal static void SetEnd(DependencyObject list, double end) => list.SetValue(EndProperty, end);

        /// <summary>Set on a list whose rows begin with a check box: its bars begin where the column after the boxes does, so that a short one is not hidden under them.</summary>
        public static readonly DependencyProperty PastBoxesProperty = DependencyProperty.RegisterAttached("PastBoxes", typeof(bool), typeof(RowBar),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, Redraw));
        public static void SetPastBoxes(DependencyObject list, bool value) => list.SetValue(PastBoxesProperty, value);
        public static bool GetPastBoxes(DependencyObject list) => (bool)list.GetValue(PastBoxesProperty);
        internal double Start => GetPastBoxes(this) ? GridColumns.RowStart(this) + GridColumns.BoxWidth : 0;

        // (of all that is in the list only the bars: AffectsRender would draw every text in it anew)
        static void Redraw(DependencyObject at, DependencyPropertyChangedEventArgs e) => (at as RowBar)?.InvalidateVisual();

        public RowBar() => IsHitTestVisible = false;

        static readonly Dictionary<Brush, Brush> Striped = new Dictionary<Brush, Brush>();

        static Brush Stripes(Brush ink)
        {
            if (Striped.TryGetValue(ink, out var stripes)) return stripes;
            return Striped[ink] = new DrawingBrush(new GeometryDrawing(ink, null, new RectangleGeometry(new Rect(0, 0, 3, 6))))
            {
                TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 5, 6),
                ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 5, 6)
            };
        }

        protected override void OnRender(DrawingContext dc)
        {
            double share = Share, within = Within;
            var ink = Ink;
            var kind = Settings.Current.RowBars;
            if (ink == null || share <= 0 && within <= 0) return;
            // a row with more columns than the list has room for goes on past its edge; the bar keeps to what is in sight
            double room = GetValue(EndProperty) is double end && end > 0 ? end : ActualWidth;
            if (TemplatedParent is ListViewItem row && ItemsControl.ItemsControlFromItemContainer(row) is ListView list && list.ActualWidth > 0 && list.ActualWidth < room)
                room = list.ActualWidth;
            double start = Start;
            room -= start;
            dc.PushTransform(new TranslateTransform(start, 0));
            Draw(dc, kind, PickedInk ?? ShareBars.Toned(ink, share, full: kind == RowBars.Line), room * share, room * within, ActualHeight - 1);   // a hair of the ground between two rows
            dc.Pop();
        }

        internal static void Draw(DrawingContext dc, RowBars kind, Brush ink, double share, double within, double height)
        {
            if (height <= 0) return;
            double top = 0;
            if (kind == RowBars.Line)
            {
                top = height - 2;
                height = 2;
            }
            else if (kind == RowBars.Stripes) ink = Stripes(ink);
            else if (kind != RowBars.Behind) return;
            if (within > share)
            {
                dc.PushOpacity(0.45);
                dc.DrawRectangle(ink, null, new Rect(0, top, within, height));
                dc.Pop();
            }
            if (share > 0) dc.DrawRectangle(ink, null, new Rect(0, top, System.Math.Max(1, share), height));
        }
    }
}
