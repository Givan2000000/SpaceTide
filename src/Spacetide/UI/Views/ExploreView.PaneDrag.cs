using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        Point _gripStart;
        ChartPosition _dropEdge;
        bool _arranging;
        MovePreview _paneDrag;
        DragWay _paneWay;

        void UpdateArrangement()
        {
            bool page = _arranging && _room == ChartRoom.Page && Splitter.Visibility != HeightSplitter.Visibility;
            TreeGrip.Visibility = ChartGrip.Visibility = page ? Visibility.Visible : Visibility.Collapsed;
            Place(TreeGrip, Grid.GetColumn(ListCard), Grid.GetRow(ListCard), Grid.GetColumnSpan(ListCard), Grid.GetRowSpan(ListCard));
            Place(ChartGrip, Grid.GetColumn(ChartCard), Grid.GetRow(ChartCard), Grid.GetColumnSpan(ChartCard), Grid.GetRowSpan(ChartCard));
            if (!page) StopPanePreview();
            ChartGrip.Tag = _panels.Count > 0 ? Words.Get("All charts") : Words.Get("Chart");
            _chartMoves?.Show(_arranging && _room != ChartRoom.Screen);
        }

        void ResetLayout()
        {
            var settings = Settings.Current;
            settings.ExploreChartPosition = Settings.DefaultChartPosition;
            settings.ExploreTreeWidth = Settings.DefaultTreeWidth;
            settings.ExploreTreeVisible = settings.ExploreChartVisible = true;
            settings.TreemapHeightPercent = 50;
            foreach (string key in settings.SectionLayouts.Keys.Where(k => k.StartsWith("Charts.")).ToArray())
                settings.SectionLayouts.Remove(key);
            ApplyPaneLayout();
            ArrangePanels();
        }

        void PaneGrip_Started(object sender, DragStartedEventArgs e)
        {
            StopPanePreview();
            var grip = (SectionHandle)sender;
            _gripStart = grip.TranslatePoint(new Point(e.HorizontalOffset, e.VerticalOffset), Body);
            _paneWay = new DragWay(_gripStart);
            grip.Focus();
            _chartMoves?.HideHandles();
            _paneDrag = new MovePreview(Body, grip == TreeGrip ? ListCard : ChartCard, (string)grip.Tag,
                new[] { true, true, true, true }, DockPreview, DockGuides);
        }

        void StopPanePreview()
        {
            _paneDrag?.Close();
            _paneDrag = null;
        }

        void PaneGrip_KeyDown(object sender, KeyEventArgs e)
        {
            if (((Thumb)sender).IsDragging) return;
            switch (Reading.Along(e.Key))
            {
                case Key.Left: DockPane(sender, ChartPosition.Left); break;
                case Key.Right: DockPane(sender, ChartPosition.Right); break;
                case Key.Up: DockPane(sender, ChartPosition.Top); break;
                case Key.Down: DockPane(sender, ChartPosition.Bottom); break;
                default: return;
            }
            e.Handled = true;
        }

        /// <summary>Where the list or the chart would come to; null where it stays: the upper and the lower part of the page, over both of
        /// them, or the left and the right one where they stand over each other; and the other one, to change places with it.</summary>
        ChartPosition? EdgeAt(SectionHandle grip, Point pointer, Rect bounds)
        {
            if (_paneDrag.GuideAt(pointer) is { } guide) return guide;
            var chart = Settings.Current.ExploreChartPosition;
            var here = grip == ChartGrip ? chart : Opposite(chart);
            static ChartPosition Of(Dock side) => (ChartPosition)(((int)side + 2) % 4);
            var found = DragWay.Side(bounds, pointer, side => Of(side) == here || !_paneWay.Towards(side, pointer) ? DragWay.Never :
                Of(side) == Opposite(here) ? DragWay.Beyond : DragWay.Outer);
            if (found is { } edge) return Of(edge);
            var other = grip == ChartGrip ? ListCard : ChartCard;
            var inside = DragWay.Into(bounds, pointer);
            return new Rect(other.TranslatePoint(new Point(), Body), other.RenderSize).Contains(inside) ? Opposite(here) : inside == pointer ? null : here;
        }

        void PaneGrip_Moved(object sender, DragDeltaEventArgs e)
        {
            if (_paneDrag == null || _room != ChartRoom.Page) return;
            var grip = (SectionHandle)sender;
            var pointer = new Point(_gripStart.X + e.HorizontalChange, _gripStart.Y + e.VerticalChange);
            var bounds = new Rect(Body.RenderSize);
            _paneWay.To(pointer);
            if (!MovePreview.Moved(e) || bounds.Width <= 0 || bounds.Height <= 0 || EdgeAt(grip, pointer, bounds) is not { } edge)
            {
                _paneDrag.Select(-1, pointer);
                return;
            }
            if (edge == _dropEdge && DockPreview.IsVisible) return;
            _dropEdge = edge;
            var chart = grip == ChartGrip ? _dropEdge : Opposite(_dropEdge);
            var current = Settings.Current.ExploreChartPosition;
            string hint = chart == current ? Words.Get("Already on this side") : chart == Opposite(current)
                ? string.Format(Words.Get("Release to swap {0} and {1}"), TreeGrip.Tag, ChartGrip.Tag)
                // "Release to place {0} at the right" ... "at the top"
                : string.Format(Words.Get("Release to place {0} at the " + Reading.Side(_dropEdge).ToString().ToLowerInvariant()), grip.Tag);
            if (!_paneDrag.Select((int)_dropEdge, pointer, _dropEdge, hint)) return;

            // Project the saved proportions and minimums for the destination orientation.
            bool stacked = chart == ChartPosition.Top || chart == ChartPosition.Bottom;
            double gap = (double)FindResource("Divider.explore");
            double room = Math.Max(0, (stacked ? bounds.Height : bounds.Width) - gap);
            var (treeMin, chartMin) = PaneMinimums(room, stacked);
            double share = stacked ? Settings.Current.TreemapHeightPercent : 100 - Settings.Current.ExploreTreeWidth;
            double chartSize = Math.Max(chartMin, Math.Min(room - treeMin, Math.Round(room * share / 100)));
            bool first = chart == ChartPosition.Left || chart == ChartPosition.Top;
            Rect Slot(double offset, double length) => stacked ? new Rect(0, offset, bounds.Width, length) : new Rect(offset, 0, length, bounds.Height);
            var chartBox = Slot(first ? 0 : room - chartSize + gap, chartSize);
            var treeBox = Slot(first ? chartSize + gap : 0, room - chartSize);
            _paneDrag.Cover(bounds);
            _paneDrag.Place(ChartCard, (string)ChartGrip.Tag, chartBox, grip == ChartGrip, chart);
            _paneDrag.Place(ListCard, (string)TreeGrip.Tag, treeBox, grip == TreeGrip, Opposite(chart));
        }

        static ChartPosition Opposite(ChartPosition edge) => (ChartPosition)(((int)edge + 2) % 4);

        void PaneGrip_Ended(object sender, DragCompletedEventArgs e)
        {
            bool drop = !e.Canceled && DockPreview.IsVisible && _room == ChartRoom.Page && Body.IsVisible;
            StopPanePreview();
            if (drop) DockPane(sender, _dropEdge);
            else UpdateArrangement();
        }

        void DockPane(object sender, ChartPosition position)
        {
            SetChartPosition(sender == TreeGrip ? Opposite(position) : position);
        }
    }
}
