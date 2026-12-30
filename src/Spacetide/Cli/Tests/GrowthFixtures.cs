using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
            TideChart.CheckSpan(check);
            TideChart.CheckBars(check);
            TideChart.CheckTicks(check);
            TideChart.CheckZoom(check);
            var view = new GrowthView(null);
            var start = new DateTime(2026, 1, 1);
            var points = new List<TideChart.Pt>();
            for (int i = 0; i < 6; i++)
            {
                DateTime taken = start.AddDays(i);
                points.Add(new TideChart.Pt { Time = taken, IsNow = i == 5 });
                if (i < 5) view._snaps.Add(new Snapshots.Moment { Time = taken });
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
            check(view.Chart.From == 4 && view.Chart.To == 5 && view.Chart.IsPointVisible(4) && !view.Chart.IsPointVisible(3),
                "Day shows and compares from the scan a day ago to the current one");
            view.SetComparison(2, 3);
            check(view.Context.Text.Contains("outside the chart range"), "Scans picked by hand stay picked, and the page says that the chart does not show them");
            view.SpanButton(TideChart.DaySpan).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            check(view.Chart.From == 4 && view.Chart.To == 5 && view.Context.Text.Length == 0, "A click on the range that is chosen already goes back to all of it");
            view._calendar.FromEnd.IsChecked = true;
            view.PickHistoryPoint(3);
            var lookedBack = view.Spans.Children.Cast<RadioButton>().ToList();
            bool AsFar(int point) => lookedBack.FindIndex(span => span.IsChecked == true) is var at && TideChart.StartOf(view.Chart.Points, (TimeSpan?)lookedBack[at].Tag) <= point &&
                (at == 0 || TideChart.StartOf(view.Chart.Points, (TimeSpan?)lookedBack[at - 1].Tag) > point);
            check(AsFar(3) && view.Chart.IsPointVisible(3) && view.Chart.IsPointVisible(5) &&
                view.Chart.From == 3 && view.Chart.To == 5 && view.Context.Text.Length == 0,
                "Picking an earlier calendar date in Scan history shows both ends on the chart, which looks back no further than that");
            view.SpanButton(TideChart.DaySpan).IsChecked = true;
            view.OnPointPicked(0, false);
            check(AsFar(0) && view.Chart.IsPointVisible(0) && view.Chart.From == 0 && view.Chart.To == 5 && view.Context.Text.Length == 0,
                "So does the first scan, picked in the menu of From");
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
            card.SetScans(new[] { new ScanCalendar.Scan { Time = start }, new ScanCalendar.Scan { Time = start.AddHours(1), Kept = false }, now });
            Show(0, 1, true);
            check(Buttons(card.Saved).Count(button => button.Visibility == Visibility.Visible) == 1, "A scan known from the drive around the folder is not deleted from the folder's history");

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
                changes.Add(new Snapshots.Change { Path = path, Node = tree.FindByPath(path), Folder = true, Now = (count + 10 - i) * mb });
            }
            return tree;
        }

        /// <summary>The list of what was written recently: small files beside a huge one, thousands alike, and more than anyone reads.</summary>
        internal static void CheckRecent(Action<bool, string> check)
        {
            FileTree Made(int count, long size, long large)
            {
                using var builder = new TreeBuilder(count + 4, 20 * count + 80, false);
                int root = builder.AddNode(-1, "T:", NodeFlags.Directory), folder = builder.AddNode(root, "Added", NodeFlags.Directory);
                void Add(int parent, string name, long bytes, DateTime written)
                {
                    int file = builder.AddNode(parent, name, NodeFlags.None);
                    (builder.Size[file], builder.Alloc[file], builder.Modified[file]) = (bytes, bytes, written.ToFileTimeUtc());
                }
                if (large > 0) Add(root, "large.bin", large, DateTime.UtcNow);
                Add(root, "old.bin", 1L << 30, DateTime.UtcNow.AddYears(-1));
                for (int i = 0; i < count; i++) Add(folder, "file-" + i, size, DateTime.UtcNow);
                var tree = FileTree.Build(builder, root, @"T:\");
                tree.ComputeRecent(30);
                return tree;
            }
            int Files(FileTree tree) => HotItems(tree, tree.Root).Count(node => !tree.IsDir(node));
            check(Files(Made(3, 28 << 10, 100L << 30)) == 4, "Recently written names 28 KB files beside one of 100 GB, and leaves out what is old");
            check(Files(Made(4000, 4096, 0)) == 4000, "Recently written lists every one of 4,000 small files of the same size");
            check(Files(Made(250_000, 4096, 0)) is int many && many >= 5000 && many <= 100_000, "Of 250,000 files of the same size Recently written lists some, and not all");
            check(Files(Made(0, 0, 0)) == 0, "Recently written is empty where only old files are");

            var scoped = Made(3, 4096, 1048576);
            int added = scoped.Children(scoped.Root).Single(scoped.IsDir);
            int first = scoped.Children(added).First();
            int large = scoped.Children(scoped.Root).Single(node => scoped.GetName(node) == "large.bin");
            var here = RecentFiles(scoped, added, null, scoped.RecentCutoff, default).ToArray();
            check(here.Length == 3 && here.All(node => scoped.Parent[node] == added), "The recent map of one folder leaves the other locations out");
            var picked = RecentFiles(scoped, scoped.Root, new[] { first, large }, scoped.RecentCutoff, default);
            check(picked.SequenceEqual(new[] { first, large }), "The recent map keeps the filtered files in order");
            scoped.Remove(added);
            check(RecentFiles(scoped, scoped.Root, null, scoped.RecentCutoff, default).SequenceEqual(new[] { large }) &&
                !RecentFiles(scoped, scoped.Root, new[] { first, added }, scoped.RecentCutoff, default).Any(),
                "Removing a folder also removes its children from the recent map");
            bool stopped = false;
            try { RecentFiles(scoped, scoped.Root, null, long.MaxValue, new System.Threading.CancellationToken(true)).Any(); }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped, "A map with no recent matches can be stopped");

            using (var deep = new TreeBuilder(320, 4096, false))
            {
                int top = deep.AddNode(-1, "T:", NodeFlags.Directory);
                int parent = deep.AddNode(top, "test", NodeFlags.Directory), at = parent;
                for (int i = 0; i < 270; i++) at = deep.AddNode(at, "a", NodeFlags.Directory);
                int leaf = deep.AddNode(at, "deep.jpg", NodeFlags.None);
                deep.Size[leaf] = deep.Alloc[leaf] = 4096;
                var scan = FileTree.Build(deep, top, @"T:\");
                var lit = MapPane.Gather(scan, parent, new[] { leaf });
                check(lit.Kinds.Length == 1 && lit.Folders.Files(parent) == 1, "A file deeper than 256 folders still contributes its type to the map");
            }
            using (var crowd = new TreeBuilder(60010, 600000, false))
            {
                int top = crowd.AddNode(-1, "T:", NodeFlags.Directory);
                for (int i = 0; i < 60000; i++)
                {
                    int small = crowd.AddNode(top, "s" + i + ".txt", NodeFlags.None);
                    crowd.Size[small] = crowd.Alloc[small] = 1;
                }
                int film = crowd.AddNode(top, "film.mp4", NodeFlags.None);
                crowd.Size[film] = crowd.Alloc[film] = 1 << 30;
                var scan = FileTree.Build(crowd, top, @"T:\");
                var files = Enumerable.Range(0, scan.Count).Where(id => !scan.IsDir(id)).OrderBy(id => scan.Size[id]).ToArray();
                var lit = MapPane.Gather(scan, scan.Root, files);
                check(files.Length == 60001 && lit.Kinds.Length == 2 && lit.Kinds[0] == FileCategory.Video, "The largest kind is named under the map when 60,000 smaller files are listed before it");
            }

            var tree = Made(4000, 4096, 0);
            var view = new GrowthView(null) { _tree = tree, _scope = tree.Root, _target = tree.RootPath };
            view.Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = DateTime.Today, IsNow = true } }, -1, 0);
            view.Panes.SideOpen = true;
            view.Measure(new Size(1400, 850));
            view.Arrange(new Rect(0, 0, 1400, 850));
            view.UpdateLayout();
            view.FindRecent();
            view.ShowKind();
            view.Refilter();
            int[] original = view._hotItems.ToArray();
            view.Search.Text = "file-13";
            view.Refilter();
            var matches = original.Where(id => tree.GetName(id).StartsWith("file-13", StringComparison.Ordinal)).ToArray();
            check(matches.Length == 111 && view._hotItems.SequenceEqual(matches), "Recently written keeps all matches of equal size in order");
            view.RecentList.SelectedIndex = 8;
            int selected = view._hotItems[8];
            var lighting = view.Map.Lighting;
            view._recentSort.SortBy(view.RecentName);
            check(view._hotItems.SequenceEqual(matches.OrderBy(tree.GetName, StringComparer.CurrentCultureIgnoreCase)) &&
                view.RecentList.SelectedItem is WrittenItem row && row.Node == selected &&
                view.Map.Tree == tree && view.Map.Lighting == lighting,
                "Sorting the filtered list by name keeps its selected file and does not start the map again");
            view.ChooseOnMap(tree.Parent[selected]);
            view._recentSort.SortBy(view.RecentFolder);
            check(view._hotItems.SequenceEqual(matches) && view.Picked().Single().Node == tree.Parent[selected],
                "Files of one folder keep their order and sorting keeps a folder chosen only on the map");
            view.Search.Text = "";
            view._recentSort.Set("written", true);
            view.Refilter();
            check(view._hotItems.SequenceEqual(original), "Clearing the filter brings back the original rows in order");
            view.Detach();

            var set = FileTree.Combine(new[] { (tree, tree.Root, @"D:\Work\Zebra"), (tree, tree.Root, @"Z:\Work\Alpha") },
                "Folders", SizeMetric.OnDisk, 30);
            var roots = set.Children(set.Root).ToArray();
            check(roots.Length == 2 &&
                SortRecent(set, roots, "name", false).Select(i => set.GetPath(i)).SequenceEqual(new[] { @"Z:\Work\Alpha", @"D:\Work\Zebra" }) &&
                SortRecent(set, roots, "folder", false).Select(i => set.GetPath(i)).SequenceEqual(new[] { @"D:\Work\Zebra", @"Z:\Work\Alpha" }),
                "Name sorts the top folders of a set by the visible name and Folder by their actual parent");
        }

        internal static void CheckList(Action<bool, string> check)
        {
            const int total = 5000;
            var view = new GrowthView(null);
            view._tree = FoldersIn(total, view._changes);
            view._scope = view._tree.Root;
            view._target = @"T:\";
            view.Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = new DateTime(2026, 1, 1) }, new TideChart.Pt { Time = new DateTime(2026, 1, 2), IsNow = true } }, 0, 1);
            view._filesSince = new DateTime(2026, 1, 2);
            view.Refilter();
            string PathAt(int i) => @"T:\Generated\folder-" + i.ToString("D4");
            ChangedItem Row(int i) => (ChangedItem)view.List.Items[i];
            check(view.List.Items.Count == total && Row(0).Path == PathAt(0) && Row(total - 1).Path == PathAt(total - 1) && Row(0).Proportion == 1 &&
                Math.Abs(Row(total - 1).Proportion - 11.0 / (total + 10)) < 0.001, "Disk changes lists every folder that changed, the largest change first, with bars for the whole comparison");

            view.Measure(new Size(1040, 640));
            view.Arrange(new Rect(0, 0, 1040, 640));
            view.UpdateLayout();
            var scroll = GridColumns.ScrollOf(view.List);
            double widths = ((GridView)view.List.View).Columns.Sum(c => c.ActualWidth);
            // The active layout pads the first column. WPF adds two more pixels after the last.
            double outside = (view.List.TryFindResource("RowPadding") is Thickness padding ? padding.Left : 4) + 2;
            check(scroll != null && scroll.ScrollableWidth == 0 && scroll.ScrollableHeight > total / 2 &&
                scroll.ViewportWidth - widths >= outside && scroll.ViewportWidth - widths < outside + 1,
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
            check(view.Search.Text.Length == 0 && view.ShrankWay.IsChecked == true && view.ActiveFilters.Visibility == Visibility.Collapsed && view.Hint.Heading == "No folder shrank by 1 MB or more.",
                "Show all takes off every filter and stays in the open tab, which is none (" + view.Hint.Heading + ")");
            view.GrewWay.IsChecked = true;
            check(view.List.Items.Count == 0 && view.Hint.Heading == "No folder grew by 1 MB or more.", "Grew leaves out what was not there before (" + view.Hint.Heading + ")");
            view.NewWay.IsChecked = true;
            check(view.List.Items.Count == total && Row(0).Path == PathAt(0) && view.ActiveFilters.Visibility == Visibility.Collapsed, "A tab that holds everything lists everything");
            view.AllWays.IsChecked = true;

            view.List.SelectedIndex = 3;
            check(view.PickedNodes().Single() == Row(3).Node && view.ChosenMenu() == null && view.Chosen.Text.Contains("folder-0003"),
                "Nothing can be done with a folder of a scan that is not open any more");
            AppState.I.SetTree(view._tree);
            view.UpdateBar();
            var commands = view.ChosenMenu().Items.OfType<MenuItem>().Where(item => item.IsEnabled).ToList();
            var deletion = commands.SingleOrDefault(item => Equals(item.Header, Words.Get("Delete")));
            check(commands.Any(item => Equals(item.Header, Words.Get("Show in Disk usage"))) &&
                deletion != null && deletion.Items.OfType<MenuItem>().Any(item => item.IsEnabled && Equals(item.Header, Words.Get("Move to Recycle Bin"))),
                "A folder of the open scan can be shown in Explore and deleted from its right-click menu");
            AppState.I.SetTree(null);
            AppState.I.Forget(view._tree.Target);
            view.ClearChanges();
            check(view.List.Items.Count == 0, "A previous comparison cannot show rows while the next one loads");
            CheckCounting(check);
            CheckRoom(check);
        }

        /// <summary>A page with one comparison of a made-up drive: a folder with a file that grew, a small new one and a folder that
        /// shrank in it, a file written again at the same size, and a folder that is gone.</summary>
        static GrowthView Compared()
        {
            const long mb = 1L << 20;
            using var builder = new TreeBuilder(20, 400, false);
            int root = builder.AddNode(-1, @"T:\", NodeFlags.Directory), work = builder.AddNode(root, "Work", NodeFlags.Directory);
            void File(int folder, long size, string name = "data.bin")
            {
                int file = builder.AddNode(folder, name, NodeFlags.None);
                builder.Size[file] = builder.Alloc[file] = size;
            }
            File(work, 300 * mb);
            File(work, 28 << 10, "note.txt");
            int middle = builder.AddNode(work, "Middle", NodeFlags.Directory);
            File(builder.AddNode(middle, "Less", NodeFlags.Directory), 100 * mb);
            File(builder.AddNode(root, "Small", NodeFlags.Directory), 50 * mb);
            File(builder.AddNode(root, "Same", NodeFlags.Directory), 70 * mb);
            var view = new GrowthView(null);
            var tree = view._tree = FileTree.Build(builder, root, @"T:\");
            (view._scope, view._target) = (tree.Root, @"T:\");
            view.Chart.SetPoints(new List<TideChart.Pt> { new TideChart.Pt { Time = new DateTime(2026, 1, 1) }, new TideChart.Pt { Time = new DateTime(2026, 1, 2), IsNow = true } }, 0, 1);
            view._snaps.Add(new Snapshots.Moment { Time = new DateTime(2026, 1, 1) });
            void Changed(string path, long then, long now, bool folder = false) => view._changes.Add(new Snapshots.Change
            {
                Path = path, Then = then, Now = now, ThenSize = then, NowSize = now, Folder = folder, Exact = true, Before = then > 0, After = now > 0, When = new DateTime(2026, 1, 2),
            });
            Changed(@"T:\Work\data.bin", 200 * mb, 300 * mb);
            Changed(@"T:\Work", 340 * mb, 400 * mb + (28 << 10), folder: true);
            Changed(@"T:\Work\Middle\Less\data.bin", 140 * mb, 100 * mb);
            Changed(@"T:\Gone\old.zip", 20 * mb, 0);
            Changed(@"T:\Small\data.bin", 45 * mb, 50 * mb);
            Changed(@"T:\Work\note.txt", 0, 28 << 10);
            Changed(@"T:\Same\data.bin", 70 * mb, 70 * mb);
            view.Measure(new Size(1300, 900));
            view.Arrange(new Rect(0, 0, 1300, 900));
            view.UpdateLayout();
            view.Refilter();
            return view;
        }

        /// <summary>The list, its tabs and filters and the map tell of the same changes, and none is too small for them.</summary>
        static void CheckCounting(Action<bool, string> check)
        {
            const long mb = 1L << 20;
            var view = Compared();
            var tree = view._tree;
            string Listed() => string.Join(", ", view.List.Items.Cast<ChangedItem>().Select(row => row.Path.Substring(3)));
            long Sum(ChangeTree.Kind kind) => view.Map.Changes.Sums[(int)kind];
            check(view.List.Items.Count == 7 && view.Counted.Text == "7 items" && view.ActiveFilters.Visibility == Visibility.Collapsed &&
                view.List.Items.Cast<ChangedItem>().Any(row => row.Path == @"T:\Work\note.txt" && row.ChangeText == "+28.0 KB" && row.BeforeText == "New" && row.Icon == ItemSymbol.For(tree, row.Node, row.Name)),
                "Every file that changed is listed by itself, a new one of 28 KB too (" + Listed() + ")");
            check(Sum(ChangeTree.Kind.Grew) == 105 * mb && Sum(ChangeTree.Kind.Shrank) == 40 * mb && Sum(ChangeTree.Kind.New) == 28 << 10 && Sum(ChangeTree.Kind.Deleted) == 20 * mb,
                "The map counts each change once, a folder with nothing but what is listed in it not again");
            var allRows = view.Map.Changes;
            view.Search.Text = "*";
            view.Refilter();
            check(view.Map.Changes == allRows && view.List.Items.Count == 7 && view.Counted.Text == "7 items",
                "a search matching all the same changes keeps their map and counts");
            view.Search.Text = "note";
            view.Refilter();
            var single = view.Map.Changes;
            view.Search.Text = "note.txt";
            view.Refilter();
            check(view.Map.Changes == single && Listed() == @"Work\note.txt" && Sum(ChangeTree.Kind.New) == 28 << 10,
                "narrowing the words without changing the matching rows retains their map");
            view.Search.Text = "old.zip";
            view.Refilter();
            check(view.Map.Changes != single && Listed() == @"Gone\old.zip" && Sum(ChangeTree.Kind.Deleted) == 20 * mb,
                "another file with the same result count replaces the map");
            var everyKind = view.Map.Changes;
            view.GoneWay.IsChecked = true;
            check(view.Map.Changes != everyKind && Listed() == @"Gone\old.zip", "a different tab recalculates folder changes even with identical rows");
            view.AllWays.IsChecked = true;
            view.Search.Text = "";
            view.Refilter();
            void Tab(RadioButton tab, string paths, string text)
            {
                tab.IsChecked = true;
                var shown = view.List.Items.Cast<ChangedItem>().Select(row => row.Path).ToList();
                var map = view.Map.Changes;
                check(Listed() == paths && view.ActiveFilters.Visibility == Visibility.Collapsed && Equals(view.Directions.Label, tab.Content) &&
                    shown.All(path => map.PathOf(map.NodeOf(path)) == path) && map.Counts.Sum() == shown.Count, $"{text} ({Listed()})");
            }
            Tab(view.NewWay, @"Work\note.txt", "New lists what was not there before, and the map only that");
            Tab(view.GrewWay, @"Work\data.bin, Work, Small\data.bin", "Grew lists what was there and is larger");
            Tab(view.ShrankWay, @"Work\Middle\Less\data.bin", "Shrank lists what is still there and is smaller");
            Tab(view.GoneWay, @"Gone\old.zip", "Deleted lists what is not there any more, and the map keeps its place");
            var gone = (ChangedItem)view.List.Items[0];
            check(gone.Node == -1 && gone.AfterText == "Gone" && gone.ChangeText == "-20.0 MB", "What is gone says so, and is not looked for in the scan");
            view.AllWays.IsChecked = true;

            view.KindChoice(NameSearch.Kind.Folders).IsChecked = true;
            check(Listed() == "Work" && view.Counted.Text == "1 folder" && view.ActiveFilters.Visibility == Visibility.Visible, "Folders alone are a filter, and it says so");
            check(Sum(ChangeTree.Kind.Grew) == 60 * mb + (28 << 10), "A folder listed without its files stands on the map for all of its change");
            view.KindChoice(NameSearch.Kind.Files).IsChecked = true;
            check(view.List.Items.Count == 6 && view.Counted.Text == "6 files", "Files alone are listed without the folders around them");
            view.LeastChoice(100L << 20).IsChecked = true;
            check(Listed() == @"Work\data.bin" && view.ActiveFilters.Visibility == Visibility.Visible, "A smallest change leaves out what changed by less");
            view.ClearFilters();
            check(view.List.Items.Count == 7 && view.ActiveFilters.Visibility == Visibility.Collapsed, "Every change is back once the filters are off");

            var part = ChangeTree.Of(new List<Snapshots.Change>
            {
                new Snapshots.Change { Path = @"T:\Work", Then = 340 * mb, Now = 400 * mb, Folder = true }, new Snapshots.Change { Path = @"T:\Work\Middle\Less", Then = 140 * mb, Now = 100 * mb, Folder = true },
            }, tree, tree.Root, all: true, memory: false, default);
            int work = part.NodeOf(@"T:\Work"), rest = Enumerable.Range(0, part.Tree.Count).Single(node => part.Tree.GetName(node) == "Everything else");
            check(part.In(work) == (100 * mb, 40 * mb) && part.Says(work) == "+100 MB  -40.0 MB" && part.PathOf(rest) == @"T:\Work" && part.Sums[(int)ChangeTree.Kind.Grew] == 100 * mb,
                "A folder that shrank inside one that grew counts by itself, and the rest of that one is a box of its own (" + part.Says(work) + ")");

            var windows = new List<Snapshots.Change>
            {
                new Snapshots.Change { Path = @"T:\pagefile.sys", Then = 100 * mb, Now = 900 * mb }, new Snapshots.Change { Path = @"T:\hiberfil.sys", Then = 300 * mb, Now = 200 * mb },
                new Snapshots.Change { Path = @"T:\Work\data.bin", Then = 10 * mb, Now = 30 * mb },
            };
            ChangeTree OfWindows(IReadOnlyList<Snapshots.Change> rows, bool memory) => ChangeTree.Of(rows, tree, tree.Root, all: true, memory, default);
            var aside = OfWindows(windows, false);
            var with = OfWindows(windows, true);
            check(aside.Memory == 700 * mb && !aside.MemoryShown && aside.Tree.FindByPath(@"T:\pagefile.sys") < 0 && aside.Tree.FindByPath(@"T:\hiberfil.sys") < 0 && aside.Tree.FindByPath(@"T:\Work\data.bin") >= 0,
                "The files Windows keeps memory in step aside on the map, and it says by how much they changed");
            check(with.Memory == 700 * mb && with.MemoryShown && with.Tree.FindByPath(@"T:\pagefile.sys") >= 0 && with.Tree.FindByPath(@"T:\hiberfil.sys") >= 0, "Asked for, they are on it");
            check(OfWindows(windows.Take(2).ToList(), false) is { Memory: null } alone && alone.Tree.FindByPath(@"T:\pagefile.sys") >= 0 && OfWindows(windows.Skip(2).ToList(), false).Memory == null,
                "With nothing else to show they stay, and without them nothing is said");
            check(FileTypes.IsMemoryFile(@"c:\PAGEFILE.SYS") && FileTypes.IsMemoryFile(@"D:\swapfile.sys") && !FileTypes.IsMemoryFile(@"C:\Old\pagefile.sys") && !FileTypes.IsMemoryFile(@"C:\pagefile.sys.bak") && !FileTypes.IsMemoryFile("pagefile.sys"),
                "Only those at the top of a drive are the ones Windows uses");
            check(GrowthView.FullIn(1) == Words.Get("at this pace full in a week") && GrowthView.FullIn(6.4) == string.Format(Words.Get("at this pace full in {0} weeks"), "6") && GrowthView.FullIn(105) == null && GrowthView.FullIn(double.PositiveInfinity) == null,
                "When a drive is full is said up to two years ahead");

            var changes = view.Map.Changes;
            view.ChooseOnMap(changes.NodeOf(@"T:\Work\Middle"));
            check(view.List.SelectedItems.Count == 0 && view.PickedNodes().Single() == tree.FindByPath(@"T:\Work\Middle") && view.Chosen.Text.Contains("Middle") && view.Chosen.Text.Contains("-40.0 MB"),
                "A click on a folder that only holds what changed chooses that folder, with what it comes to (" + view.Chosen.Text + ")");
            view.ChooseOnMap(changes.NodeOf(@"T:\Small\data.bin"));
            check(view.List.SelectedItems.Count == 1 && view.PickedNodes().Single() == tree.FindByPath(@"T:\Small\data.bin"), "A click on a file that is listed chooses its row");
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
        static TideChart Sized(int width, int height)
        {
            if (Theme.Muted == null) Theme.Apply(Theme.Mode);
            var chart = new TideChart();
            chart.Measure(new Size(width, height));
            chart.Arrange(new Rect(0, 0, width, height));
            return chart;
        }

        DrawingGroup Drawn()
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) OnRender(dc);
            return visual.Drawing;
        }

        static IEnumerable<string> Labels(Drawing drawing)
        {
            if (drawing is GlyphRunDrawing glyph) yield return new string(glyph.GlyphRun.Characters.ToArray());
            else if (drawing is DrawingGroup group)
                foreach (string label in group.Children.SelectMany(Labels)) yield return label;
        }

        /// <summary>The same with where they stand.</summary>
        static IEnumerable<(string Text, Rect Box)> Dates(Drawing drawing)
        {
            if (drawing is GlyphRunDrawing glyph) yield return (new string(glyph.GlyphRun.Characters.ToArray()), glyph.Bounds);
            else if (drawing is DrawingGroup group)
                foreach (var label in group.Children.SelectMany(Dates)) yield return label;
        }

        /// <summary>A range begins with the scan nearest to it, and scans stand at their own times.</summary>
        internal static void CheckSpan(Action<bool, string> check)
        {
            var now = new DateTime(2026, 12, 8, 13, 18, 0);
            List<Pt> At(params double[] hoursAgo) => hoursAgo.Select(hours => new Pt { Time = now.AddHours(-hours), Value = 500L << 30, IsNow = hours == 0 }).ToList();
            var day = DaySpan;
            check(StartOf(At(0), day) == 0 && StartOf(At(50, 0), day) == 0 && StartOf(At(500, 400, 90, 0), day) == 2, "A range without a scan of its own goes back to the last one before it");
            check(StartOf(At(30, 24.4, 23.6, 5, 0), day) == 1 && StartOf(At(30, 24.6, 23.6, 5, 0), day) == 2, "A range begins with the scan nearest to it");
            check(StartOf(At(2000, 20, 5, 0), day) == 1, "One of long ago is not taken for the start of a day that has scans");
            check(StartOf(At(12, 5, 0), day) == 0 && StartOf(At(90, 80, 0), null) == 0, "A history shorter than the range, and All, begin with the first scan");

            var chart = Sized(1000, 200);
            chart.SetPoints(At(24, 12, 0), 0, 2);
            chart.Drawn();
            check(chart._xy.Count == 3 && chart._xy[0].X == chart._plot.Left && Math.Abs((chart._xy[1].X - chart._plot.Left) / chart._plot.Width - 0.5) < 0.000001 &&
                chart._xy[0].Y == chart._xy[2].Y, "Scans stand at their times, and unchanged ones are a flat line");
            chart.SetPoints(At(1000, 0.02, 0.01, 0), 0, 3);
            chart.Drawn();
            check(chart._xy[3].X - chart._xy[2].X >= 7.9 && chart._xy[2].X - chart._xy[1].X >= 7.9 && chart._xy[3].X <= chart._plot.Right + 0.01, "Scans taken one right after another can still be told apart");
        }

        /// <summary>The bars: which scans are in which, what was added and what was freed, and one that is far higher than the others.</summary>
        internal static void CheckBars(Action<bool, string> check)
        {
            const long gb = 1L << 30;
            var start = new DateTime(2026, 12, 1);   // a Tuesday
            TideChart Made(IEnumerable<double> hours, Func<int, long> folder, Func<int, long> rest)
            {
                var chart = Sized(1000, 260);
                var times = hours.ToArray();
                var points = times.Select((hour, i) => new Pt { Time = start.AddHours(hour), Value = folder(i) + rest(i), IsNow = i == times.Length - 1 }).ToList();
                chart.Shape = TideShape.Changes;
                chart.SetPoints(points, 0, points.Count - 1);
                chart.SetLayers(new[]
                {
                    new Layer { Name = "Everything else", Node = -1, Sizes = points.Select((p, i) => rest(i)).ToArray() },
                    new Layer { Name = "Videos", Path = "T:\\Videos", Sizes = points.Select((p, i) => folder(i)).ToArray() },
                }, Array.Empty<Jump>());
                chart.Drawn();
                return chart;
            }

            // one folder grows 2 GB an hour and is emptied at noon, while something else grows a little
            var day = Made(Enumerable.Range(0, 25).Select(i => (double)i), i => (i < 12 ? i * 2 : (i - 12) * 2) * gb, i => 100 * gb + i * (gb / 4));
            var noon = day._slots.Single(slot => slot.AllFreed != 0);
            check(day._slots.Count == 24 && day._slots.All(slot => slot.First == slot.Last && slot.End - slot.Start == TimeSpan.FromHours(1)) && noon.Freed[1] == -22 * gb && noon.Added[0] == gb / 4 && noon.Added[1] == 0,
                $"A day of hourly scans has a bar for each hour, with what was added apart from what was freed ({day._slots.Count} bars)");
            check(noon.Down.Top == noon.Up.Bottom && noon.Down.Height > noon.Up.Height * 10 && day._slots.All(slot => slot.Up.Left >= day._plot.Left && slot.Up.Right <= day._plot.Right), "Added goes up from the line and freed goes down, all of it inside the chart");
            var (added, freed) = day.Flowed();
            check(added == 11 * 2 * gb + 12 * 2 * gb + 6 * gb && freed == -22 * gb && added + freed == day._all[24].Value - day._all[0].Value, "What was added less what was freed is the change of the size");

            var month = Made(Enumerable.Range(0, 30 * 24 + 1).Select(i => (double)i), i => i * gb / 24, i => 0);
            check(month._slots.Count >= 30 && month._slots.Count <= 31 && month._slots.All(slot => slot.Start.TimeOfDay == TimeSpan.Zero && slot.End - slot.Start == TimeSpan.FromDays(1)) &&
                month._slots.Zip(month._slots.Skip(1), (a, b) => b.First == a.Last + 1).All(ok => ok) && month._slots.Sum(slot => slot.AllAdded) == 30 * gb,
                $"A month of hourly scans has a bar for each day, and no scan is left out or counted twice ({month._slots.Count} bars)");
            // a week with a few scans, the last two of them minutes apart, and a week that goes on after the last scan
            var week = Made(new[] { 0, 50.0, 98, 146, 170, 170.2 }, i => i * gb, i => 0);
            check(week._slots.All(slot => slot.End - slot.Start == TimeSpan.FromDays(1)), $"A week has bars of a day, however seldom it was scanned ({string.Join(", ", week._slots.Select(slot => (slot.End - slot.Start).TotalDays + " d"))})");
            var look = Settings.Current.Tide(TideShape.Changes);
            var before = look.Bars;
            look.Bars = TideBars.Week;
            week.Reset();
            var dates = Dates(week.Drawn()).Where(at => at.Box.Top > week._plot.Bottom).ToList();
            look.Bars = before;
            check(week._slots.Count == 2 && dates.Count == 2 && week._slots.Zip(dates, (slot, at) => Math.Abs(at.Box.X + at.Box.Width / 2 - slot.Up.X - slot.Up.Width / 2) < 3).All(ok => ok),
                $"Each bar has its date under it, the last one too ({week._slots.Count} bars, {string.Join(", ", dates.Select(at => at.Text))})");
            check(new[] { day, month, week }.All(chart => chart._slots.All(slot => chart._xy[slot.First - 1].X <= slot.Up.Left + 0.5 && chart._xy[slot.Last].X >= slot.Up.Right - 0.5)),
                "What is compared begins before its first bar and ends after its last one");
            var mixed = Labels(Made(new[] { 0, 30.0, 60 }, i => i * 13 * (gb / 4), i => i * 3 * (gb / 2)).Drawn()).ToList();
            check(mixed.Contains(Format.SignedBytes(13 * (gb / 4))) && !mixed.Contains(Format.SignedBytes(19 * (gb / 4))), "A folder named at a bar has its own size there, not that of the whole bar");
            var years = Made(Enumerable.Range(0, 3 * 365).Select(i => i * 24.0), i => i * gb, i => 0);
            check(years._slots.All(slot => slot.Start.Day == 1) && years._slots.Count == 36, $"Three years have a bar for each month ({years._slots.Count} bars)");
            var few = Made(new[] { 0, 90.0, 200, 700 }, i => i * gb, i => 0);
            check(few._slots.Count == 3 && few._slots[1].Start == start.AddHours(90) && few._slots[1].End == start.AddHours(200), "Few scans have a bar between each of them and the one before");
            var two = Made(new[] { 0, 90.0 }, i => i * gb, i => 0);
            check(two._slots.Count == 1 && two._slots[0].Up.Width <= MostBar && Math.Abs(two._slots[0].Up.X + two._slots[0].Up.Width / 2 - (two._plot.X + two._plot.Width / 2)) < 2, "Two scans have one bar, between them");

            int picked = -1, until = -1;
            month.SlotPicked += (from, to) => (picked, until) = (from, to);
            var tenth = month._slots[10];
            check(month.SlotAt(tenth.Up.X + tenth.Up.Width / 2) == 10 && tenth.First - 1 == month._slots[9].Last, "The bar under the pointer is found, and begins where the one before it ends");

            var spiky = Made(Enumerable.Range(0, 25).Select(i => (double)i), i => i * gb + (i > 5 ? 4000 * gb : 0), i => 0);
            var highest = spiky._slots.OrderByDescending(slot => slot.AllAdded).First();
            check(spiky.Reach() < 3 * gb && highest.Up.Top >= spiky._plot.Top && highest.Up.Height < spiky._plot.Height && spiky._slots[0].Up.Height > 20 && Labels(spiky.Drawn()).Any(text => text.Contains(Format.SignedBytes(4001 * gb))),
                "One bar many times as high as the others is cut off with its number on it, so that the others can still be seen");
            var still = Made(Enumerable.Range(0, 25).Select(i => (double)i), i => 5 * gb, i => 0);
            check(still._slots.All(slot => slot.Up.IsEmpty && slot.Down.IsEmpty) && still.SlotAt(500) == -1, "Where nothing changed there are no bars");
            var empty = Made(new[] { 0.0 }, i => gb, i => 0);
            check(empty._slots.Count == 0, "A single scan has no bars");
        }

        /// <summary>The times under the chart are round ones, as many as have room.</summary>
        internal static void CheckTicks(Action<bool, string> check)
        {
            string[] Ticks(int width, TimeSpan span, string region = "en-US") => Cli.RegionFixtures.In(region, () =>
            {
                var chart = Sized(width, 200);
                var now = new DateTime(2026, 12, 8, 13, 18, 0);
                chart.SetPoints(new List<Pt> { new Pt { Time = now - span, Value = 500L << 30 }, new Pt { Time = now, Value = 600L << 30, IsNow = true } }, -1, -1);
                var levels = new HashSet<string>(Labels(chart.Drawn()).Where(text => text.Contains("B")));
                return Labels(chart.Drawn()).Where(text => !levels.Contains(text) && text != "0").ToArray();
            });
            var day = Ticks(1000, TimeSpan.FromDays(1));
            check(day.Contains("Dec 8") && day.Contains("6:00 PM") && day.Contains("8:00 AM") && day.All(text => text.EndsWith(":00 AM") || text.EndsWith(":00 PM") || text == "Dec 8"),
                "A day has full hours, and the date at midnight (" + string.Join(", ", day) + ")");
            var german = Ticks(1000, TimeSpan.FromDays(1), "de-DE");
            check(german.Contains("18:00") && german.Contains("08:00"), "Hours are written as the region writes them (" + string.Join(", ", german) + ")");
            var week = Ticks(1000, TimeSpan.FromDays(7));
            check(week.Length == 7 && week.Contains("Mon Dec 7"), "A week has its days (" + string.Join(", ", week) + ")");
            var month = Ticks(1000, TimeSpan.FromDays(31));
            check(month.Length >= 4 && month.All(text => text.StartsWith("Nov ") || text.StartsWith("Dec ")), "A month has some of its days (" + string.Join(", ", month) + ")");
            var years = Ticks(1000, TimeSpan.FromDays(5 * 365));
            check(years.Length >= 5 && years.Length <= 12, "Years have a few months or years (" + string.Join(", ", years) + ")");
            check(Ticks(300, TimeSpan.FromDays(1)).Length >= 2 && Ticks(300, TimeSpan.FromDays(1)).Length <= 4, "A narrow chart has fewer times (" + string.Join(", ", Ticks(300, TimeSpan.FromDays(1))) + ")");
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
