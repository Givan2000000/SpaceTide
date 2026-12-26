using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class GrowthView
    {
        internal static void CheckEndpoints(Action<bool, string> check)
        {
            TideChart.CheckPointerSelection(check);
            TideChart.CheckDayView(check);
            TideChart.CheckZoom(check);
            var view = new GrowthView(null);
            var start = new DateTime(2026, 1, 1);
            var points = new List<TideChart.Pt>();
            for (int i = 0; i < 6; i++)
            {
                DateTime taken = start.AddDays(i);
                points.Add(new TideChart.Pt { Time = taken, IsNow = i == 5 });
                if (i < 5) view._snaps.Add(new Snapshots.Info { Taken = taken });
            }
            view.Chart.SetPoints(points, 1, 5);
            view._calendar.SetScans(points.Select(point => new ScanCalendar.Scan { Time = point.Time }).ToList());

            view.SelectEndpoint(true);
            check(view._pickTo && !view._historyPopup.IsOpen && view.Chart.From == 1 && view.Chart.To == 5,
                "Selecting To makes it the active end without opening Scan history or moving either date");
            view.Chart.StepEndpoint(-1);
            view.OnPointPicked(3, true);
            check(view.Chart.From == 1 && view.Chart.To == 3, "Moving To with an arrow or a scan selection leaves From in place");
            view.OnPointPicked(0, true);
            view.OnPointPicked(3, false);
            view.OnPointPicked(4, false);
            check(view.Chart.From == 1 && view.Chart.To == 3, "Scans on or across the other endpoint leave both dates in place");
            view._from.On.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!view._pickTo && view.Chart.From == 2 && view.Chart.To == 3 && !view._from.On.IsEnabled && view._from.Back.IsEnabled,
                "The arrows beside From make it the active end, move it alone and stop at To");
            view.OnPointPicked(5, true);
            check(view.Chart.From == 2 && view.Chart.To == 5, "To can be set back to the current scan explicitly");

            view._historyFrom = 2;
            view._historyTo = 5;
            view.UpdateHistoryPicker(center: true);
            view.PickHistoryPoint(1);
            check(!view._historyPickingTo && view._calendar.FromEnd.IsChecked == true && view.Chart.From == 1 && view.Chart.To == 5,
                "Picking a start scan in Scan history keeps From selected");
            view.PickHistoryPoint(0);
            check(!view._historyPickingTo && view.Chart.From == 0 && view.Chart.To == 5,
                "A second start pick corrects From and leaves To in place");
            view._calendar.ToEnd.IsChecked = true;
            view.PickHistoryPoint(3);
            check(view._historyPickingTo && view.Chart.From == 0 && view.Chart.To == 3,
                "Switching to To and choosing a scan updates only the end of the comparison");
            view._calendar.FromEnd.IsChecked = true;
            view.PickHistoryPoint(4);
            check(!view._historyPickingTo && view._historyTo == -1 && view.Chart.From == 0 && view.Chart.To == 3,
                "A new start after the old end waits for a new end scan");
            view.PickHistoryPoint(2);
            check(view._historyTo == 3 && view.Chart.From == 2 && view.Chart.To == 3,
                "Correcting a start beyond the end restores the still-valid end scan");
            view.PickHistoryPoint(4);
            view._calendar.ToEnd.IsChecked = true;
            view.PickHistoryPoint(4);
            check(view._historyTo == -1 && view.Chart.From == 2 && view.Chart.To == 3,
                "Scan history requires a distinct end scan");
            view.PickHistoryPoint(5);
            check(view.Chart.From == 4 && view.Chart.To == 5, "Scan history can compare a later start to the current scan");

            CheckCalendar(start, check);

            view.SpanButton(TideChart.DaySpan).IsChecked = true;
            check(view.Chart.From == 4 && view.Chart.To == 5 && view.Context.Text.Contains("Only one scan on this day") &&
                view.Context.Text.Contains("From is outside the chart range"),
                "Day explains a single scan and an off-chart comparison while keeping the chosen endpoints");
            view._calendar.FromEnd.IsChecked = true;
            view.PickHistoryPoint(3);
            check(view.SpanButton(null).IsChecked == true && !view.Chart.VisibleDay.HasValue &&
                view.Chart.From == 3 && view.Chart.To == 5 && view.Context.Text.Length == 0,
                "Picking an earlier calendar date in Scan history shows both ends on the chart");
        }

        /// <summary>The card a scan is picked in: its months, its days and the list beside them.</summary>
        static void CheckCalendar(DateTime start, Action<bool, string> check)
        {
            var card = new ScanCalendar();
            int requested = -1, picked = -1;
            card.DeleteRequested += index => requested = index;
            card.Picked += index => picked = index;
            void Show(int from, int to, bool pickingTo)
            {
                card.SetSelection(from, to, pickingTo, center: true);
                card.Measure(new Size(1000, 500));
                card.Arrange(new Rect(0, 0, 1000, 500));
                card.UpdateLayout();
            }
            IEnumerable<Button> Buttons(DependencyObject parent)
            {
                if (parent is Button button) yield return button;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                    foreach (var nested in Buttons(VisualTreeHelper.GetChild(parent, i))) yield return nested;
            }
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var now = new ScanCalendar.Scan { Time = start.AddHours(2) };
            card.SetScans(new[] { new ScanCalendar.Scan { Time = start }, new ScanCalendar.Scan { Time = start.AddHours(1) }, now });
            Show(0, 1, true);
            string deleteName = "Delete saved scan from " + Format.Moment(start.AddHours(1), seconds: true);
            var bin = Buttons(card.Saved).Single(button => Equals(button.ToolTip, deleteName));
            Click(bin);
            check(requested == 1 && picked == -1, "The delete button targets its exact scan without picking it as an endpoint");
            check(Buttons(card.Saved).Count(button => button.IsVisible || button.Visibility == Visibility.Visible) == 2, "The scan on screen has no delete button");

            var earlier = new DateTime(2024, 2, 29);
            card.SetScans(new[] { new ScanCalendar.Scan { Time = earlier }, new ScanCalendar.Scan { Time = start }, new ScanCalendar.Scan { Time = start.AddHours(1) }, now });
            Show(0, 1, true);
            var months = card.Months.Children.OfType<DateNavigator>().ToArray();
            DateNavigator first = months[0], second = months[1];
            Button[] Choices(DateNavigator month) => month.Tiles.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible && b.IsEnabled).ToArray();
            check(Equals(Choices(first).Single().Tag, earlier) && Equals(Choices(second).Single().Tag, start) && !first.Previous.IsEnabled && !second.Next.IsEnabled,
                "The scan calendar skips empty months and only enables days with scans");
            Click(Choices(first).Single());
            check(picked == -1, "Picking To on the From day cannot choose the same scan");
            Click(second.Year);
            second.YearNumber.Text = "2025";
            check(!second.Go.IsEnabled, "The year jump cannot enter a year without scans");
            second.YearNumber.Text = "2024";
            Click(second.Go);
            Click(Choices(second).Single());
            check(Equals(Choices(second).Single().Tag, earlier) && Choices(first).Length == 0 && second.Next.IsEnabled, "A jump to another year takes the month beside it along");
            Click(second.Next);
            check(Equals(Choices(first).Single().Tag, earlier) && Equals(Choices(second).Single().Tag, start), "The next month with scans brings the one before it back");
            Click(Choices(second).Single());
            check(picked == -1 && Buttons(card.Saved).Any(b => Equals(b.ToolTip, deleteName)),
                "A day with multiple scans leaves the time choice open, in the list beside it");
            Show(0, 1, false);
            Click(Choices(months[0]).Single());
            check(picked == 0, "A day with one eligible scan picks the exact endpoint");
        }

        /// <summary>A scan with this many folders, the largest change first, as a comparison lists them.</summary>
        static FileTree FoldersIn(int count, List<Snapshots.Change> changes)
        {
            const long mb = 1L << 20;
            using var builder = new TreeBuilder(2 * count + 2, 40 * count, false);
            int root = builder.AddNode(-1, @"T:\", NodeFlags.Directory), parent = builder.AddNode(root, "Generated", NodeFlags.Directory);
            for (int i = 0; i < count; i++)
            {
                int folder = builder.AddNode(parent, "folder-" + i.ToString("D4"), NodeFlags.Directory);
                int file = builder.AddNode(folder, "data.bin", NodeFlags.None);
                builder.Size[file] = builder.Alloc[file] = (count + 10 - i) * mb;
            }
            var tree = FileTree.Build(builder, root, @"T:\");
            for (int i = 0; i < count; i++)
            {
                string path = @"T:\Generated\folder-" + i.ToString("D4");
                changes.Add(new Snapshots.Change { Path = path, Node = tree.FindByPath(path), Now = (count + 10 - i) * mb });
            }
            return tree;
        }

        internal static void CheckList(Action<bool, string> check)
        {
            const int total = 5000;
            var view = new GrowthView(null);
            view._tree = FoldersIn(total, view._changes);
            view._scope = view._tree.Root;
            view._target = @"T:\";
            view.Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = new DateTime(2026, 1, 1) }, new TideChart.Pt { Time = new DateTime(2026, 1, 2), IsNow = true } }, 0, 1);
            view.LeastChoice(1L << 20).IsChecked = true;
            string PathAt(int i) => @"T:\Generated\folder-" + i.ToString("D4");
            ChangedFolder Row(int i) => (ChangedFolder)view.List.Items[i];
            check(view.List.Items.Count == total && Row(0).Path == PathAt(0) && Row(total - 1).Path == PathAt(total - 1) && Row(0).Proportion == 1 &&
                Math.Abs(Row(total - 1).Proportion - 11.0 / (total + 10)) < 0.001, "Changes lists every folder that changed, the largest change first, with bars for the whole comparison");

            view.Measure(new Size(1040, 640));
            view.Arrange(new Rect(0, 0, 1040, 640));
            view.UpdateLayout();
            var scroll = GridColumns.ScrollOf(view.List);
            double widths = ((GridView)view.List.View).Columns.Sum(c => c.ActualWidth);
            check(scroll != null && scroll.ScrollableWidth == 0 && scroll.ScrollableHeight > total / 2 && scroll.ViewportWidth - widths >= 6 && scroll.ViewportWidth - widths < 7,   // (4 before the first column, 2 after the last)
                $"The list of changes scrolls in its pane and fills its width (columns {widths:0} of {scroll?.ViewportWidth:0}, scrolls {scroll?.ScrollableHeight:0} down and {scroll?.ScrollableWidth:0} across)");

            view._sort.SortBy(view.NameColumn);
            check(view._sort.Key == "name" && !view._sort.Descending && Row(0).Path == PathAt(0), "The Name header sorts the whole list from A");
            view._sort.SortBy(view.AfterColumn);
            check(Row(0).Path == PathAt(0) && Row(total - 1).Path == PathAt(total - 1), "The On disk header sorts the whole list, the largest first");
            view._sort.Set("change", false);
            view.ShowRows();
            check(Row(0).Path == PathAt(total - 1) && Math.Abs(Row(0).Proportion - 11.0 / (total + 10)) < 0.001, "The smallest change first keeps the scale of the bars");
            view._sort.Set("change", true);

            view.Search.Text = "folder-005";
            view.Refilter();
            check(view.List.Items.Count == 10 && Enumerable.Range(0, 10).All(i => Row(i).Path == PathAt(50 + i)) && Row(0).Proportion == 1 && view.ActiveFilters.Visibility == Visibility.Visible,
                "Typing a filter lists what it finds and measures the bars again");
            view.ShrankWay.IsChecked = true;
            check(view.List.Items.Count == 0 && view.Hint.Visibility == Visibility.Visible, "Shrank leaves out what grew and says that nothing is left");
            view.ActiveFilters.ShowAllForTest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.LeastChoice(1L << 20).IsChecked = true;
            check(view.Search.Text.Length == 0 && view.ShrankWay.IsChecked == true && view.ActiveFilters.Visibility == Visibility.Collapsed && view.Hint.Heading == "No folder shrank by 1 MB or more.",
                "Show all takes off every filter and stays in the open tab, which is none (" + view.Hint.Heading + ")");
            view.GrewWay.IsChecked = true;
            check(view.List.Items.Count == total && Row(0).Path == PathAt(0) && view.ActiveFilters.Visibility == Visibility.Collapsed, "A tab that holds everything lists everything");
            view.AllWays.IsChecked = true;

            view.List.SelectedIndex = 3;
            check(view.PickedNodes().Single() == Row(3).Node && view.ChosenMenu() == null && view.Chosen.Text.Contains("folder-0003"),
                "Nothing can be done with a folder of a scan that is not open any more");
            AppState.I.SetTree(view._tree);
            view.UpdateBar();
            var commands = view.ChosenMenu().Items.OfType<MenuItem>().Where(item => item.IsEnabled).Select(item => item.Header).ToList();
            check(commands.Contains(Words.Get("Show in Explore")) && commands.Contains(Words.Get("Move to Recycle Bin")),
                "A folder of the open scan can be shown in Explore and deleted from its right-click menu");
            AppState.I.SetTree(null);
            AppState.I.Forget(view._tree.Target);
            view.ClearChanges();
            check(view.List.Items.Count == 0, "A previous comparison cannot show rows while the next one loads");
            CheckCounting(check);
            CheckRoom(check);
        }

        /// <summary>A page with one comparison of a made-up drive: a folder that grew, with one in it that shrank, some small changes and a folder that is gone.</summary>
        static GrowthView Compared()
        {
            const long mb = 1L << 20;
            using var builder = new TreeBuilder(20, 400, false);
            int root = builder.AddNode(-1, @"T:\", NodeFlags.Directory), work = builder.AddNode(root, "Work", NodeFlags.Directory);
            void File(int folder, long size)
            {
                int file = builder.AddNode(folder, "data.bin", NodeFlags.None);
                builder.Size[file] = builder.Alloc[file] = size * mb;
            }
            File(work, 300);
            int middle = builder.AddNode(work, "Middle", NodeFlags.Directory);
            File(builder.AddNode(middle, "Less", NodeFlags.Directory), 100);
            File(builder.AddNode(root, "Small", NodeFlags.Directory), 50);
            File(builder.AddNode(root, "Same", NodeFlags.Directory), 70);
            var view = new GrowthView(null);
            var tree = view._tree = FileTree.Build(builder, root, @"T:\");
            (view._scope, view._target) = (tree.Root, @"T:\");
            view.Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = new DateTime(2026, 1, 1) }, new TideChart.Pt { Time = new DateTime(2026, 1, 2), IsNow = true } }, 0, 1);
            void Changed(string path, long then, long now)
            {
                int node = tree.FindByPath(path);
                if (path != @"T:\Work\Middle") view._changes.Add(new Snapshots.Change { Path = path, Node = node, Then = then * mb, Now = now * mb });
                if (node >= 0) view._byNode[node] = (then * mb, now * mb);
            }
            Changed(@"T:\Work", 340, 400);
            Changed(@"T:\Work\Middle", 140, 100);   // (what changed in it is the folder below: it is no row)
            Changed(@"T:\Work\Middle\Less", 140, 100);
            Changed(@"T:\Gone", 20, 0);
            Changed(@"T:\Small", 45, 50);
            view.FitLeast(1L << 40);
            view.Refilter();
            return view;
        }

        /// <summary>The list, its figures, the key and the map count the same changes, and those left out are told.</summary>
        static void CheckCounting(Action<bool, string> check)
        {
            const long mb = 1L << 20;
            var view = Compared();
            var tree = view._tree;
            (long, long) Map(string path) => view.ChangeOf(tree.FindByPath(path));
            Button all = view.ShowSmaller;
            string told = all.Content + ": " + all.ToolTip;
            check(view.List.Items.Count == 3 && all.Visibility == Visibility.Visible && told.StartsWith("Show 1 smaller change: ") && view.Counted.Text == "3 folders" && told.Contains("1 folder changed by less than 10 MB and is not listed.") && view.ActiveFilters.Visibility == Visibility.Collapsed,
                $"On a large drive a line under the list tells the changes too small for it ({told})");
            check(view._grew == 100 * mb && view._shrank == 60 * mb && Map(@"T:\Small") == (0, 50 * mb),
                $"A folder that shrank inside one that grew counts by itself, as the map shows it (grew {view._grew / mb}, shrank {view._shrank / mb})");
            check(Map(@"T:\Work") == (60 * mb, 400 * mb) && Map(@"T:\Work\Middle\Less") == (-40 * mb, 140 * mb) && Map(@"T:\Work\Middle") == (-40 * mb, 140 * mb),
                "The map fills a folder by what is new of its size now, or by what is gone of its size before");
            all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(view.List.Items.Count == 4 && all.Visibility == Visibility.Collapsed && view.Counted.Text == "4 folders" && view.ActiveFilters.Visibility == Visibility.Collapsed && view._grew == 105 * mb && Map(@"T:\Small") == (5 * mb, 50 * mb),
                "One click lists them too, and nothing is said to be filtered");
            view.LeastChoice(100L << 20).IsChecked = true;
            check(view.List.Items.Count == 0 && view.ActiveFilters.Visibility == Visibility.Visible && all.Visibility == Visibility.Collapsed && view._grew == 0, "A larger limit chosen by hand is a filter");
            view.ClearFilters();
            view.ShrankWay.IsChecked = true;
            check(view.ActiveFilters.Visibility == Visibility.Collapsed, "What a tab leaves out is not said to be filtered");
            check(view.List.Items.Count == 2 && view._grew == 0 && view._shrank == 60 * mb && Map(@"T:\Work") == (-40 * mb, 440 * mb), "Only what shrank: the folder around it shows that part of its change");
            view.AllWays.IsChecked = true;
            view._ownLeast = false;
            view.FitLeast(1L << 30);
            view.Refilter();
            check(view.List.Items.Count == 4 && all.Visibility == Visibility.Collapsed, "On a small drive or folder every change is listed from the start");

            view.ChooseFolder(tree.FindByPath(@"T:\Same"));
            check(view.List.SelectedItems.Count == 0 && view.PickedNodes().Single() == tree.FindByPath(@"T:\Same") && view.Chosen.Text.Contains("Same"), "A click on a folder of the map that did not change chooses that folder");
            view.ChooseFolder(tree.FindByPath(@"T:\Small"));
            check(view.List.SelectedItems.Count == 1 && view.PickedNodes().Single() == tree.FindByPath(@"T:\Small"), "A click on one that is listed chooses its row");
            view._snaps.Clear();
        }

        static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                yield return child;
                foreach (var inner in Descendants(child)) yield return inner;
            }
        }

        /// <summary>Where the window is too low for the map and the chart over time, one of them gives way as a whole.</summary>
        static void CheckRoom(Action<bool, string> check)
        {
            var view = Compared();
            view._snaps.Add(new Snapshots.Info { Taken = new DateTime(2026, 1, 1) });
            void Lay(double height)
            {
                view.Measure(new Size(1040, height));
                view.Arrange(new Rect(0, 0, 1040, height));
                view.UpdateLayout();
            }
            view._timeOpen = true;
            view.ShowParts();
            Lay(900);
            double usual = view.TimePane.ActualHeight;
            Lay(560);
            check(view.TimeOpen && usual == UsualHeight && view.TimePane.ActualHeight >= LeastHeight && view.TimePane.ActualHeight < usual && view.Map.ActualHeight >= 80,
                $"In a low window the chart over time is lower and the map keeps its room (chart {view.TimePane.ActualHeight:0}, map {view.Map.ActualHeight:0})");
            Lay(480);
            check(!view.TimeOpen && view.Map.ActualHeight > 200, $"With less room the chart gives way to the map as a whole (map {view.Map.ActualHeight:0})");
            view.Panes.SideOpen = false;
            Lay(480);
            check(view.TimeOpen && view.TimePane.ActualHeight >= LeastHeight, "With the map closed the chart has its room again");
            view.Panes.SideOpen = true;
            view.ShowParts();
            Lay(480);
            view.TimeOpen = true;
            Lay(480);
            check(view.TimeOpen && !view.Panes.SideOpen, "Asked for there, the chart takes the place of the map");
            view.Panes.SideOpen = true;
            Lay(900);
            check(view.TimeOpen && view.TimePane.ActualHeight == usual && view.Panes.SideShown, "In a high window both are back, the chart as high as before");
        }
    }
}

namespace Spacetide.UI.Controls
{
    public sealed partial class TideChart
    {
        internal static void CheckDayView(Action<bool, string> check)
        {
            if (Theme.Muted == null) Theme.Apply(Theme.Mode);
            var chart = new TideChart();
            chart.Measure(new Size(1000, 200));
            chart.Arrange(new Rect(0, 0, 1000, 200));
            var date = new DateTime(2026, 12, 8);
            var older = new Pt { Time = date.AddMinutes(-1), Value = 500L << 30 };
            var current = new Pt { Time = date.AddMinutes(78), Value = 600L << 30, IsNow = true };
            chart.SetSpan(DaySpan);

            DrawingGroup Render()
            {
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) chart.OnRender(dc);
                return visual.Drawing;
            }

            // what stands still is a drawing of its own, and what is compared a part of that
            IEnumerable<GeometryDrawing> Shapes(Drawing drawing) => drawing is GeometryDrawing shape ? new[] { shape }
                : drawing is DrawingGroup group ? group.Children.SelectMany(Shapes) : Enumerable.Empty<GeometryDrawing>();

            IEnumerable<string> Labels(Drawing drawing)
            {
                if (drawing is GlyphRunDrawing glyph) yield return new string(glyph.GlyphRun.Characters.ToArray());
                else if (drawing is DrawingGroup group)
                    foreach (string label in group.Children.SelectMany(Labels)) yield return label;
            }

            chart.SetPoints(new List<Pt> { new Pt { Time = date, Value = current.Value }, current }, 0, 1);
            Render();
            check(chart._xy.Count == 2 && chart._xy[0].X < chart._xy[1].X && chart._xy[0].Y == chart._xy[1].Y,
                "two unchanged scans at different times draw a flat line");
            chart.SetPoints(new List<Pt> { older, current }, 0, 1);
            var single = Render();
            check(chart.VisibleDay == date && chart._shown.SequenceEqual(new[] { 1 }) && chart._fromLabel.IsEmpty && !chart._toLabel.IsEmpty &&
                Shapes(single).All(drawing => !(drawing.Geometry is StreamGeometry)),
                "Day excludes the previous date and draws a lone scan as a dot with no line");
            var ticks = Cli.RegionFixtures.In("de-DE", () => Labels(Render()).ToList());
            var twelve = Cli.RegionFixtures.In("en-US", () => Labels(Render()).ToList());
            check(new[] { "00:00", "03:00", "06:00", "09:00", "12:00", "15:00", "18:00", "21:00", "23:59" }.All(ticks.Contains) &&
                new[] { "12:00 AM", "3:00 AM", "6:00 AM", "9:00 AM", "12:00 PM", "3:00 PM", "6:00 PM", "9:00 PM", "11:59 PM" }.All(twelve.Contains),
                "Day labels midnight, the three-hour marks and 23:59 with the region's clock (" + string.Join(", ", ticks) + "; " + string.Join(", ", twelve) + ")");

            var midnight = new Pt { Time = date, Value = 550L << 30 };
            var shortlyBefore = new Pt { Time = date.AddMinutes(74), Value = 575L << 30 };
            chart.SetPoints(new List<Pt> { older, midnight, shortlyBefore, current }, 1, 3);
            var sameDay = Render();
            check(chart._shown.SequenceEqual(new[] { 1, 2, 3 }) && chart._xy[0].X == chart._plot.Left &&
                Math.Abs((chart._xy[2].X - chart._plot.Left) / chart._plot.Width - 78.0 / 1440) < 0.000001 &&
                Math.Abs((chart._xy[2].X - chart._xy[1].X) / chart._plot.Width - 4.0 / 1440) < 0.000001 &&
                Shapes(sameDay).Any(drawing => drawing.Geometry is StreamGeometry) && !chart._fromLabel.IsEmpty,
                "Midnight is included and the line connects only scans at their actual clock times");
        }

        /// <summary>The wheel shows fewer scans or more of them round the pointer, and a drag of the lit part moves both ends.</summary>
        internal static void CheckZoom(Action<bool, string> check)
        {
            if (Theme.Muted == null) Theme.Apply(Theme.Mode);
            var chart = new TideChart();
            chart.Measure(new Size(1000, 200));
            chart.Arrange(new Rect(0, 0, 1000, 200));
            var day = new DateTime(2026, 1, 1);
            chart.SetPoints(Enumerable.Range(0, 40).Select(i => new Pt { Time = day.AddDays(i), Value = (100L + i) << 30 }).ToList(), 10, 20);
            void Render()
            {
                using var dc = new DrawingVisual().RenderOpen();
                chart.OnRender(dc);
            }
            Render();
            bool told = false;
            chart.Zoomed += () => told = true;
            double at = chart._xy[30].X;
            chart.ZoomAt(at, closer: true);
            Render();
            check(told && chart._shown.Count == 30 && chart._shown.Contains(30) && !chart.IsPointVisible(0) && chart.IsPointVisible(30), "The wheel shows fewer scans, with the one under the pointer among them");
            for (int i = 0; i < 20; i++) chart.ZoomAt(500, closer: true);
            Render();
            check(chart._shown.Count == 3, "The wheel stops at three scans");
            for (int i = 0; i < 40; i++) chart.ZoomAt(500, closer: false);
            Render();
            check(chart._shown.Count == 40, "The wheel goes back out to all of them");
            chart._drag = Drag.Both;
            chart._pressOrigin = new Point(chart._xy[15].X, 100);
            check(chart.IsLit(chart._xy[15].X) && !chart.IsLit(chart._xy[25].X) && chart.DragShift(chart._xy[18].X) == 3 && chart.DragShift(chart._xy[0].X - 500) == -10,
                "Dragging the lit part moves both ends by as many scans, and no further than the first one");
        }

        internal static void CheckPointerSelection(Action<bool, string> check)
        {
            var chart = new TideChart();
            var day = new DateTime(2026, 1, 1);
            chart.SetPoints(Enumerable.Range(0, 4).Select(i => new Pt { Time = day.AddDays(i) }).ToList(), 0, 3);
            chart._plot = new Rect(0, 0, 200, 100);
            chart._shown.AddRange(new[] { 0, 1, 2, 3 });
            chart._xy.AddRange(new[] { new Point(20, 70), new Point(70, 65), new Point(120, 35), new Point(170, 30) });
            var dot = new Point(70, 65);
            var emptySpace = new Point(70, 20);
            int picked = -1;
            chart.PointPicked += (index, _) => picked = index;

            check(!chart.Focusable && !chart.BeginPointPress(emptySpace, false) && !chart.FinishPointPress(emptySpace, false) && picked == -1,
                "Empty chart space aligned with a scan neither picks it nor focuses the whole chart");
            chart.BeginPointPress(emptySpace, false);
            check(!chart.FinishPointPress(dot, false) && picked == -1,
                "Dragging from empty chart space onto a scan does not pick it");
            chart.BeginPointPress(dot, false);
            chart.CancelPointPressIfMoved(emptySpace);
            check(!chart.FinishPointPress(dot, false) && picked == -1,
                "Dragging away from a scan and back is not a click");
            check(chart.BeginPointPress(dot, false) && chart.FinishPointPress(new Point(70.25, 65.25), false) && picked == 1,
                "Pressing and releasing near the same scan picks it");

            chart._fromLabel = new Rect(25, 5, 30, 14);
            chart._dragTo = true;
            chart._dragPreview = 3;
            check(chart.EndpointAt(new Point(30, 10)) == 0 && chart.EndpointAt(new Point(170, 30)) == 3 && chart.DragPoint(120) == 2,
                "Endpoint labels and markers remain interactive, and dragging To snaps to another scan");
        }
    }
}
