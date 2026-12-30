using System;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>Draws size proportions across the available column width.</summary>
    public sealed class FolderShareBar : FrameworkElement
    {
        public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(nameof(Fraction),
            typeof(double), typeof(FolderShareBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
        public static readonly DependencyProperty TotalFractionProperty = DependencyProperty.Register(nameof(TotalFraction),
            typeof(double), typeof(FolderShareBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
        public double TotalFraction { get => (double)GetValue(TotalFractionProperty); set => SetValue(TotalFractionProperty, value); }
        /// <summary>The row's level in the tree: it picks the colour when bars are coloured by level.</summary>
        public static readonly DependencyProperty DepthProperty = DependencyProperty.Register(nameof(Depth),
            typeof(int), typeof(FolderShareBar), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
        public int Depth { get => (int)GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

        /// <summary>What the item is: it picks the colour when bars are coloured by kind.</summary>
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind),
            typeof(FileCategory), typeof(FolderShareBar), new FrameworkPropertyMetadata(FileCategory.Folder, FrameworkPropertyMetadataOptions.AffectsRender));
        public FileCategory Kind { get => (FileCategory)GetValue(KindProperty); set => SetValue(KindProperty, value); }

        /// <summary>When the item last changed: it picks the colour when bars are coloured by age.</summary>
        public static readonly DependencyProperty ChangedProperty = DependencyProperty.Register(nameof(Changed),
            typeof(long), typeof(FolderShareBar), new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));
        public long Changed { get => (long)GetValue(ChangedProperty); set => SetValue(ChangedProperty, value); }

        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill),
            typeof(Brush), typeof(FolderShareBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

        // Other lists supply a single proportion, some of them with their own fill.
        public bool CompareFolders { get; set; }

        internal double SolidFraction => CompareFolders && Settings.Current.CompareBars == BarComparison.Parent ? Fraction : TotalFraction;

        protected override void OnRender(DrawingContext dc)
        {
            bool classic = Settings.Current.WindowsTheme && CompareFolders;
            double height = classic ? 11 : 7;
            double top = (ActualHeight - height) / 2;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // the whole cell accepts the tooltip
            if (classic) dc.DrawRectangle(Theme.Line, null, new Rect(0, top - 1, ActualWidth, height + 2));
            LayoutMetrics.DrawBox(dc, Theme.Live("Track"), new Rect(0, top, ActualWidth, height), height / 2);
            if (Fraction > 0 && (!CompareFolders || Settings.Current.CompareBars == BarComparison.Both))
            {
                if (Fill != null) dc.PushOpacity(0.34);
                LayoutMetrics.DrawBox(dc, Fill ?? ShareBars.Share(Depth, Kind),
                    new Rect(0, top, ActualWidth * Fraction, height), height / 2);
                if (Fill != null) dc.Pop();
            }
            double solid = SolidFraction;
            if (solid > 0)
            {
                double width = ActualWidth * solid;
                if (!CompareFolders) width = Math.Min(ActualWidth, Math.Max(2, width));
                LayoutMetrics.DrawBox(dc, ShareBars.Toned(Fill ?? ShareBars.Fill(Depth, Kind, Changed), solid, full: true),
                    new Rect(0, top, width, height), height / 2);
            }
        }
    }
}
