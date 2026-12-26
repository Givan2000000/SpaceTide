using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A cell of a table that goes on over the columns right after its own that say nothing in its row
    /// (<see cref="SpareProperty">Spare</see>), so that a long name is whole where there is room beside it.
    /// </summary>
    public sealed class WideCell : Decorator
    {
        public static readonly DependencyProperty SpareProperty = DependencyProperty.RegisterAttached("Spare", typeof(bool), typeof(WideCell), new PropertyMetadata(false));
        public static bool GetSpare(DependencyObject column) => (bool)column.GetValue(SpareProperty);
        public static void SetSpare(DependencyObject column, bool value) => column.SetValue(SpareProperty, value);

        public static readonly DependencyProperty GoesOnProperty = DependencyProperty.Register(nameof(GoesOn), typeof(bool), typeof(WideCell),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
        /// <summary>Whether this row leaves those columns empty.</summary>
        public bool GoesOn { get => (bool)GetValue(GoesOnProperty); set => SetValue(GoesOnProperty, value); }

        double Beside()
        {
            if (!GoesOn || !(TemplatedParent is ContentPresenter cell) || !(VisualTreeHelper.GetParent(cell) is GridViewRowPresenter { Columns: { } columns })) return 0;
            int next = 0;
            while (next < columns.Count && columns[next++].CellTemplate != cell.ContentTemplate) { }
            double room = 0;
            for (; next < columns.Count && GetSpare(columns[next]); next++) room += columns[next].ActualWidth;
            return room;
        }

        protected override Size MeasureOverride(Size room)
        {
            Child.Measure(new Size(room.Width + Beside(), room.Height));
            return new Size(Math.Min(room.Width, Child.DesiredSize.Width), Child.DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Child.Arrange(new Rect(0, 0, Math.Max(size.Width, Math.Min(Child.DesiredSize.Width, size.Width + Beside())), size.Height));
            return size;
        }
    }
}
