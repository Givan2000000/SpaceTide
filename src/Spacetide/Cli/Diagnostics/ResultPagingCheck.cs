using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        internal static ContextMenu SelectionMenu(FrameworkElement list)
        {
            var opening = (ContextMenuEventArgs)typeof(ContextMenuEventArgs).GetConstructor(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
                new[] { typeof(object), typeof(bool), typeof(double), typeof(double) }, null).Invoke(new object[] { list, true, -1.0, -1.0 });
            opening.RoutedEvent = ContextMenuService.ContextMenuOpeningEvent;
            list.RaiseEvent(opening);
            return opening.Handled ? null : list.ContextMenu;
        }

        async Task CheckResultPaging(Action<bool, string> check)
        {
            static bool KeepsPage(int[] page, params int[] matches)
            {
                var first = page.ToList();
                var all = matches.ToList();
                NameSearch.KeepFirst(first, all);
                return first.SequenceEqual(page) && all.SequenceEqual(page.Concat(matches.Except(page)));
            }
            check(KeepsPage(Array.Empty<int>(), 2, 1) && KeepsPage(new[] { 2, 1 }, 2, 1, 3) &&
                KeepsPage(new[] { 2, 1 }, 1, 2) && KeepsPage(new[] { 2, 1 }, 32769, 1, 0, 2, 3, 4),
                "First rows scattered across tied results keep their order and the order of all other matches.");
            check(KeepsPage(new[] { 2, 1 }, 4, 1, 3) && KeepsPage(new[] { 2, 1 }, 4, 3) && KeepsPage(new[] { 2, 1 }),
                "A limited file picker result keeps earlier rows even if some or all fell outside its limit.");

            const int count = 1031;
            var settings = Settings.Current;
            var modified = DateTime.Today.AddDays(-2).AddHours(12).ToFileTimeUtc();
            Rect Bounds(FrameworkElement element)
            {
                UpdateLayout();
                return Area(element, ViewHost);   // from the edge a line begins at
            }
            try
            {
                ShowView("settings");
                var view = GetView<SettingsView>("settings");
                void SetDivider(string section, string label)
                {
                    ShowView("settings");
                    view.ShowCategory("layout");   // where Divider size is
                    UpdateLayout();
                    var adjust = Find<Button>(view, b => Equals(b.Content, "Adjust dividers"));
                    adjust.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var menu = adjust.ContextMenu;
                    var item = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, section));
                    var option = item.Items.OfType<MenuItem>().Single(i => Equals(i.Header, label));
                    menu.IsOpen = false;
                    option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                SetDivider("All sections", "Wide");
                SetDivider("Disk usage", "Extra wide");
                ShowView("explore");
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                var explore = GetView<ExploreView>("explore");
                var grip = Find<Thumb>(explore.TreeList, t => t.Name == "PART_HeaderGripper" && t.IsHitTestVisible);
                TwoPanes Panes()
                {
                    var made = new TwoPanes();
                    made.BeginInit();
                    (made.Key, made.LeastList, made.LeastSide) = ("files", 200, 200);
                    made.EndInit();
                    made.Measure(new Size(1000, 400));
                    made.Arrange(new Rect(0, 0, 1000, 400));
                    made.UpdateLayout();
                    return made;
                }
                double Share(TwoPanes made) => made.ListColumn.ActualWidth / (made.ListColumn.ActualWidth + made.ColumnDefinitions[2].ActualWidth);
                var pair = Panes();
                var split = Find<GridSplitter>(pair, _ => true);
                // Wide and Extra wide draw 8 and 16 pixels, with a grab area on either side of the line.
                double wide = DividerSizes.Whole(8), extra = DividerSizes.Whole(16);
                check(grip?.Width == extra && explore.Splitter.Width == extra && explore.HeightSplitter.Height == extra &&
                    split?.Width == wide,
                    "Changing divider size updates existing headers and pane handles and lets the other pages inherit the default " +
                    $"(headers {grip?.Width}, Explore {explore.Splitter.Width} and {explore.HeightSplitter.Height}, Largest files {split?.Width}).");
                if (split != null)
                {
                    var panes = ColumnFit.Load("panes");
                    double start = pair.ListColumn.ActualWidth, initial = Share(pair);
                    split.RaiseEvent(new DragStartedEventArgs(0, 0));
                    split.RaiseEvent(new DragDeltaEventArgs(48, 0));
                    pair.UpdateLayout();
                    bool moved = Math.Abs(pair.ListColumn.ActualWidth - start - 48) <= 1;
                    split.RaiseEvent(new DragCompletedEventArgs(48, 0, false));
                    double chosen = Share(pair), reopened = Share(Panes());
                    check(moved && chosen > initial && Math.Abs(reopened - chosen) < 0.002,
                        "A list and the pane beside it resize during a drag and reopen at the chosen split " +
                        $"(from {start:0} to {pair.ListColumn.ActualWidth:0}, chosen {chosen:0.000}, reopened {reopened:0.000}).");
                    // Only a drag chooses a size: the usual one is never written down, so it can follow a better default.
                    pair.SideOpen = false;
                    pair.UpdateLayout();
                    pair.SideOpen = true;
                    pair.UpdateLayout();
                    split.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                    check(Math.Abs(Share(pair) - chosen) < 0.002 && Math.Abs(Share(Panes()) - chosen) < 0.002, "Closing and opening a pane, or a click on the divider, keeps the chosen split.");
                    pair.ResetPlace();
                    pair.SideOpen = false;
                    bool closed = !Panes().SideOpen;
                    pair.SideOpen = true;
                    pair.UpdateLayout();
                    split.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                    check(closed && !ColumnFit.Load("panes").ContainsKey("files") && Math.Abs(Share(Panes()) - initial) < 0.002,
                        "A pane closed at the usual split stays closed, and back open nothing of it is written down.");
                    // a page that serves for several (the logs) gives its name after it is made
                    ColumnFit.Save("panes", new Dictionary<string, double> { ["log"] = 1300, ["files"] = 300 });
                    TwoPanes Late(string key, double width, double whole)
                    {
                        var made = new TwoPanes();
                        made.BeginInit();
                        (made.LeastList, made.LeastSide, made.WholeList) = (200, 200, whole);
                        made.EndInit();
                        made.Key = key;
                        made.Measure(new Size(width, 400));
                        made.Arrange(new Rect(0, 0, width, 400));
                        made.UpdateLayout();
                        return made;
                    }
                    check(!Late("log", 1000, 0).SideOpen && Math.Abs(Share(Late("files", 1000, 700)) - 0.3) < 0.002, "A page named after it is made has its own split again, and a chosen one is kept as it is.");
                    double[] shares = new[] { 2000.0, 1250, 1000 }.Select(width => Share(Late("other", width, 700))).ToArray();
                    check(Math.Abs(shares[0] - 0.5) < 0.002 && Math.Abs(shares[1] - 0.56) < 0.004 && Math.Abs(shares[2] - 0.625) < 0.002,
                        $"A list of many columns has half of a wide window and up to five eighths of a small one ({string.Join(", ", shares.Select(share => share.ToString("0.000")))}).");
                    // the same for two parts over each other
                    ColumnFit.Save("panes", new Dictionary<string, double> { ["stack"] = 700 });
                    var stack = new SideStack();
                    stack.BeginInit();
                    (stack.Key, stack.LeastUpper, stack.LeastLower) = ("stack", 100, 100);
                    stack.EndInit();
                    void Lay()
                    {
                        stack.Measure(new Size(400, 1000));
                        stack.Arrange(new Rect(0, 0, 400, 1000));
                        stack.UpdateLayout();
                    }
                    Lay();
                    double upper = stack.RowDefinitions[0].ActualHeight;
                    for (int i = 0; i < 3; i++)
                    {
                        stack.LowerOpen = false;
                        Lay();
                        stack.LowerOpen = true;
                        Lay();
                    }
                    check(upper > 600 && Math.Abs(stack.RowDefinitions[0].ActualHeight - upper) <= 1 && ColumnFit.Load("panes")["stack"] == 700,
                        $"Opening and closing the lower of two parts keeps their heights ({upper:0}, then {stack.RowDefinitions[0].ActualHeight:0}).");
                    ColumnFit.Save("panes", panes);
                }
                SetDivider("Disk usage", "Use default");
                ShowView("explore");
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                check(explore.Splitter.Width == wide && grip?.Width == wide, $"A section returns to the current default divider size (headers {grip?.Width}, Explore {explore.Splitter.Width}).");
                SetDivider("All sections", "Standard");

                var b = new TreeBuilder(count + 1, 20 * count, false);
                int root = b.AddNode(-1, @"T:\", NodeFlags.Directory);
                for (int i = 0; i < count; i++)
                {
                    string suffix = i % 4 == 3 ? "-a-long-file-name-for-the-first-page" : "";
                    int file = b.AddNode(root, $"report-{i:D4}{suffix}.txt", NodeFlags.None);
                    b.Modified[file] = modified;
                    b.Size[file] = b.Alloc[file] = 4096 + i % 4; // ties cross every page boundary
                }
                AppState.I.SetTree(FileTree.Build(b, root, @"T:\"));
                bool Can(params Button[] actions) => actions.All(action => action.IsVisible && action.IsEnabled);
                bool Cannot(params Button[] actions) => actions.All(action => action.IsVisible && !action.IsEnabled);
                bool Offers(ContextMenu menu, string show, bool single)
                {
                    if (menu == null) return false;
                    var names = ItemMenu.All(menu).Where(i => i.IsEnabled).Select(i => i.Header as string).ToList();
                    return names.Contains(show) == single && names.Contains("Open in File Explorer") &&
                        names.Contains("Add to Rename…") && names.Contains("Add to Copy / Move…") && names.Contains("Add to Delete…");
                }
                AppState.I.Select(-1);
                var search = SearchFor("report");
                // Gather yields once before ordering the rest. A selection can
                // already include those rows, even though they have no node yet.
                search.List.Pick(0, 0);
                bool firstReady = search.PickedNodes().Count == 1 && Offers(search.ChosenMenu(), "Show in folders", true);
                search.List.Pick(0, count - 1);
                bool waits = search.PickedNodes().Count == 0 && search.ChosenMenu() == null;
                check(firstReady && waits, "While Search orders the rest, early rows are usable but a selection is never offered in part.");
                search.List.Pick(count - 1, count - 1);
                check(search.ChosenMenu() == null,
                    "A pending search row cannot act on the previously chosen file.");
                await search.GatheringForTest;
                int lastNode = ((SearchView.Row)search.List.Items[count - 1]).Node;
                check(lastNode > 0 && AppState.I.Selected == lastNode && search.PickedNodes().SequenceEqual(new[] { lastNode }) &&
                    Offers(search.ChosenMenu(), "Show in folders", true), "The pending row becomes the selected file when Search finishes.");
                search.List.Pick(0, count - 1);
                check(search.PickedNodes().SequenceEqual(search.List.Items.Cast<SearchView.Row>().Select(row => row.Node)) &&
                    Offers(search.ChosenMenu(), "Show in folders", false), "Search hands off every selected result in order.");
                search.List.SelectedIndex = -1;
                search.List.Pick(0, -1);
                search.List.Invert();
                search.List.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(search.List), 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                check(search.List.PickedCount == 0 && search.PickedNodes().Count == 0,
                    "Escape after inverting without a current row leaves no file picked.");
                search.List.Pick(0, -1);
                AppState.I.Select(-1);
                string Strip() => explore.FullInfo.Text;
                var searchBounds = Bounds(search.List);
                check(explore.Searching && !explore.FolderPane.IsVisible && search.List.Items.Count == count && search.FoundText == $"{count:N0} found" &&
                    Can(explore.AllMatches) && search.ChosenMenu() == null,
                    "What a search finds takes the place of the folders, all of it in one list. All matches is separate from what is chosen.");
                search.List.SelectedIndex = 0;
                bool one = Offers(search.ChosenMenu(), "Show in folders", true) &&
                    Strip().Contains(((SearchView.Row)search.List.Items[0]).Name) && AppState.I.Selected == ((SearchView.Row)search.List.Items[0]).Node;
                search.List.Pick(0, 2);
                check(one && Strip().StartsWith("3 selected") && Offers(search.ChosenMenu(), "Show in folders", false) &&
                    search.PickedNodes().Count == 3 && Bounds(search.List) == searchBounds,
                    "The strip describes one result and several, with actions on their menus and no movement of the list.");
                explore.ShowFolders();
                check(explore.FolderPane.IsVisible && !search.IsVisible && explore.Find.Text == "report" && explore.BackToFound.IsVisible &&
                    Equals(explore.BackToFound.Content, search.FoundText), "Back to the folders keeps the search in its box and offers what it found.");
                explore.BackToFound.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(explore.Searching && search.IsVisible && search.PickedNodes().Count == 3, "What the search found comes back as it was left.");
                search.List.UnselectAll();
                await CheckActions(explore.AllMatches, count, "explore");
                // The previous list can already have its largest row first. Wait for
                // the header click to publish a new list before awaiting its full order.
                int beforeSort = search.ListsShown;
                Find<GridViewColumnHeader>(search.List, header => header.Column == search.SizeColumn).RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
                check(await WaitForPage(() => search.ListsShown > beforeSort && search.ShowsResultsFor("report")),
                    "Sorting Search by size finishes a new search for the same words.");
                await search.GatheringForTest;
                check(search.List.Items.Count == count && ((SearchView.Row)search.List.Items[1]).Node > 0 &&
                    AppState.I.Tree.MetricOf(((SearchView.Row)search.List.Items[0]).Node) >= AppState.I.Tree.MetricOf(((SearchView.Row)search.List.Items[count - 1]).Node),
                    "The ordered search has a second row and the end is no larger than the start.");
                await CheckWholeList("Search", search.List, explore.AllMatches, row => ((SearchView.Row)row).Node, row => ((SearchView.Row)row).AgeText,
                    () => search.Follow(AppState.I.Folder), fromSearch: true);
                SearchFor("report-1030.txt");
                check(search.List.Items.Count == 1 && search.FoundText == "1 found" && Bounds(search.List) == searchBounds,
                    "A search with one result keeps the list in its place.");
                var toggle = (ToggleButton)explore.Find.Template.FindName("PART_Regex", explore.Find);
                var alert = (FrameworkElement)explore.Find.Template.FindName("PART_PatternAlert", explore.Find);
                search.List.SelectedIndex = 0;
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                explore.Find.Text = "[";
                check(explore.Find.RegexEnabled && search.List.Items.Count == 0 && Cannot(explore.AllMatches) && alert.IsVisible && Equals(alert.ToolTip, search.HintText.Text),
                    "An invalid expression immediately removes what was found before and explains the error.");
                explore.Find.Text = "absent|";
                check(await WaitForPage(() => search.List.Items.Count == count && (search.Summary.ToolTip as string)?.Contains("empty text") == true) &&
                    alert.IsVisible, "Search explains matches from an empty alternative.");
                explore.Find.Text = @"^report-1030\.txt$";
                check(await WaitForPage(() => search.List.Items.Count == 1) && !alert.IsVisible && ((SearchView.Row)search.List.Items[0]).Name == "report-1030.txt",
                    "A corrected expression clears the warning and shows only matching names.");
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
                SearchFor("no-such-name");
                check(Bounds(search.List) == searchBounds && search.List.Items.Count == 0 && search.Hint.IsVisible && Cannot(explore.AllMatches),
                    "Search keeps its list in the same place for many, one and no results.");
                SearchFor("report size:>1kb");
                search.Choose(SearchView.FilesOnly);
                Button Chip(string filter) => Find<Button>(search.ActiveFilters, b => AutomationProperties.GetName(b) == $"Remove {filter} filter");
                string larger = "More than " + Format.Limit(1024);
                bool said = await WaitForPage(() => Chip("Files only") != null && Chip(larger) != null && search.List.Items.Count == count);
                Chip("Files only")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool removed = said && await WaitForPage(() => Chip("Files only") == null && Chip(larger) != null);
                search.ActiveFilters.ShowAllForTest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(removed && await WaitForPage(() => explore.Find.Text == "report" && search.ActiveFilters.IsVisible && search.ActiveFilters.Title == "Found:" &&
                    search.ActiveFilters.ChipsForTest.Children.OfType<Border>().Count() == 1 && search.Time.IsVisible && search.List.Items.Count == count),
                    "Search says its filters in words, takes one off, and Clear filters keeps only the name searched for.");
                explore.ShowChart(ChartKind.Treemap);
                await WaitForPage(() => explore.Treemap.NodeAt(new Point(explore.Treemap.ActualWidth / 2, explore.Treemap.ActualHeight / 2)) >= 0);
                var over = (ListBoxItem)search.List.ItemContainerGenerator.ContainerFromIndex(0);
                int pointed = ((SearchView.Row)over.Content).Node;
                over.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
                bool outlined = await WaitForPage(() => explore.Treemap.PointedForTest is int at && at > 0 && AppState.I.Tree.GetPath(pointed).StartsWith(AppState.I.Tree.GetPath(at)));
                search.List.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                check(outlined && explore.Treemap.PointedForTest < 0, "The row that the mouse rests on is outlined on the chart, until the mouse leaves the list.");
                explore.ShowChart(ChartKind.Sunburst);
                SearchFor("report size:>1kb video");
                explore.Find.CaretIndex = explore.Find.Text.Length;
                var terms = explore.Find.Terms;
                bool offered = await WaitForPage(() => terms.PlatesForTest == 1 && terms.MeantForTest == Words.Get("Video"));
                bool taken = offered && terms.TakeMeant() && await WaitForPage(() => explore.Find.Text == "report size:>1kb video: " && terms.PlatesForTest == 2 && terms.MeantForTest == null);
                SearchFor("\"report video");
                explore.Find.CaretIndex = explore.Find.Text.Length;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                check(taken && terms.MeantForTest == null, "The box marks its filters, and Tab takes the filter that the last word stands for, but not inside quotes.");
                explore.Find.Text = "";
                check(explore.FolderPane.IsVisible && !search.IsVisible && !explore.BackToFound.IsVisible && !explore.AllMatches.IsVisible, "An empty box shows the folders again.");

                ShowView("files");
                var largest = GetView<LargestFilesView>("files");
                largest.Search.Text = "";
                bool ready = await WaitForPage(() => largest.IsReady && largest.List.Items.Count > 0);
                if (ready)
                {
                    string Said() => largest.Chosen.Text;
                    // nothing is chosen: the strip has the place that is listed, and how to choose several
                    bool SaysPlace() => Said().StartsWith(AppState.I.Tree.GetName(AppState.I.Tree.Root), StringComparison.Ordinal) && Said().EndsWith("Hold Ctrl or Shift and click to choose several", StringComparison.Ordinal);
                    check(largest.List.Items.Count == count && Can(largest.MatchActions) &&
                        SaysPlace() && SelectionMenu(largest.List) == null,
                        "Largest files lists every file at once. What can be done with all of them is separate from selected files.");
                    largest.List.PickOne(0);
                    bool oneChosen = Offers(SelectionMenu(largest.List), "Show in Disk usage", true) && Said().StartsWith(((FileRow)largest.List.Items[0]).Name, StringComparison.Ordinal);
                    largest.List.Pick(new[] { 0, 2 });
                    var menu = SelectionMenu(largest.List);
                    check(oneChosen && Said().StartsWith("2 selected") && Offers(menu, "Show in Disk usage", false),
                        "Largest files describes one file or several and offers their commands on right-click.");
                    var paths = menu == null ? null : ItemMenu.All(menu).SingleOrDefault(item => Equals(item.Header, "Copy 2 paths"));
                    check(paths?.IsEnabled == true, "The menu offers an enabled command to copy both selected paths.");
                    largest.List.Pick(0, -1);
                    check(SaysPlace() && SelectionMenu(largest.List) == null && Can(largest.MatchActions),
                        "Clearing a selection keeps the actions for all matches.");
                    await CheckActions(largest.MatchActions, count, "files");
                    largest.List.PickOne(0);
                    ItemMenu.All(SelectionMenu(largest.List)).Single(item => Equals(item.Header, "Add to Copy / Move…")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    var mover = GetView<CopyView>("copy");
                    check(_current == "copy" && mover.Files.Items.Count == 1, "Copy / Move opens with only the selected file.");
                    mover.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ShowView("files");
                    largest.List.PickOne(0);
                    menu = SelectionMenu(largest.List);
                    ItemMenu.All(menu).Single(item => Equals(item.Header, "Move or sort…")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    check(_current == "copy" && mover.Files.Items.Count == 1 && mover.MoveMode.IsChecked == true, "Move or sort opens only the selected file on Copy / Move.");
                    mover.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ShowView("files");
                    largest.List.Pick(0, -1);
                    await CheckWholeList("Largest files", largest.List, largest.MatchActions, row => ((FileRow)row).Node, row => ((FileRow)row).AgeText, largest.Activated);
                    var unfilteredBounds = Bounds(largest.List);
                    bool noFilterRow = largest.ActiveFilters.Visibility == Visibility.Collapsed;
                    largest.PrepareForRender("report-1030.txt");
                    bool single = await WaitForPage(() => largest.IsReady && largest.List.Items.Count == 1);
                    var filteredBounds = Bounds(largest.List);
                    check(single && largest.ActiveFilters.Title == "Found:" && largest.ActiveFilters.Summary == $"1 of {count:N0} files" &&
                        largest.SearchTime.IsVisible && largest.SearchTime.HorizontalAlignment == HorizontalAlignment.Right, "Largest files shows both counts and the search time.");
                    largest.Search.RegexEnabled = true;
                    largest.Search.Text = "*.txt";
                    check(largest.List.Items.Count == 0 && SelectionMenu(largest.List) == null && !largest.MatchActions.IsEnabled &&
                        largest.Hint.IsVisible && largest.Search.PatternProblem != null && largest.Hint.Text == Words.Get(largest.Search.PatternProblem),
                        "Largest files clears stale results immediately when a wildcard is invalid in regex mode, and says what is wrong in their place.");
                    largest.Search.RegexEnabled = false;
                    check(noFilterRow && single && filteredBounds.Top > unfilteredBounds.Top &&
                        Math.Abs(filteredBounds.Bottom - unfilteredBounds.Bottom) <= 1,
                        "Largest files reserves the filter row only when filters are active and keeps the end of the list in place.");
                    largest.PrepareForRender("old+" + new string('x', 400));
                    bool empty = await WaitForPage(() => largest.IsReady && largest.List.Items.Count == 0);
                    var clear = largest.ActiveFilters.ShowAllForTest;
                    check(empty && clear.IsVisible && Bounds(largest.ActiveFilters).Contains(Bounds(clear)) &&
                        largest.ActiveFilters.ChipsForTest.Children.Cast<FrameworkElement>().All(part => Bounds(largest.ActiveFilters).Contains(Bounds(part))) &&
                        largest.ActiveFilters.Title == "Found:" && largest.ActiveFilters.Summary == $"0 of {count:N0} files",
                        "Largest files shows all of its filters, how many files pass them and Show all with long filters and zero results.");
                }
                else check(false, "Largest files loaded the generated results.");

                var filters = new TreeBuilder(9, 128, false);
                int filterRoot = filters.AddNode(-1, @"T:\", NodeFlags.Directory);
                var now = DateTime.UtcNow;
                foreach (var (name, days) in new[]
                {
                    ("recent.mp4", -1), ("recent.pdf", -3), ("recent.jpg", -5),
                    ("old.mp4", -800), ("old.pdf", -1460), ("unknown.mp4", 0), ("future.mp4", 1)
                })
                {
                    int file = filters.AddNode(filterRoot, name, NodeFlags.None);
                    filters.Size[file] = filters.Alloc[file] = 4096;
                    filters.Modified[file] = days == 0 ? 0 : now.AddDays(days).ToFileTimeUtc();
                }
                AppState.I.SetTree(FileTree.Build(filters, filterRoot, @"T:\"));
                largest.ActiveFilters.ShowAllForTest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool HasFiles(params string[] names) => names.OrderBy(name => name)
                    .SequenceEqual(largest.List.Items.Cast<FileRow>().Select(row => row.Name).OrderBy(name => name));
                string video = largest.Filters.PickForTest("Kind", "Video", closes: false);
                string docs = largest.Filters.PickForTest("Kind", "Documents", closes: false);
                check(video == "Kind (Video)" && docs == "Kind (2 selected)" &&
                    await WaitForPage(() => HasFiles("recent.mp4", "recent.pdf", "old.mp4", "old.pdf", "unknown.mp4", "future.mp4")),
                    "Largest files keeps the menu of the filters open for another kind and includes files of either checked kind.");

                largest.Filters.PickForTest("Last change", "Last 7 days", closes: true);
                check(await WaitForPage(() => HasFiles("recent.mp4", "recent.pdf")),
                    "The recent age filter combines with Kind and excludes missing and future timestamps.");
                check((await ExportPaths(largest.MatchActions)).OrderBy(s => s).SequenceEqual(new[] { @"T:\recent.mp4", @"T:\recent.pdf" }),
                    "Largest files CSV respects combined kind and date filters.");
                largest.Filters.PickForTest("Kind", "Video", closes: false);
                check(await WaitForPage(() => HasFiles("recent.pdf")), "Unchecking a kind keeps the other kind and date filter.");
                largest.Filters.PickForTest("Kind", "All", closes: true);
                check(await WaitForPage(() => HasFiles("recent.mp4", "recent.pdf", "recent.jpg")),
                    "All clears the Kind selections and leaves the recent age filter in place.");
                largest.Filters.PickForTest("Last change", "Older than 1 year", closes: true);
                check(await WaitForPage(() => HasFiles("old.mp4", "old.pdf")),
                    "The older age filter uses the last-modified date and excludes missing timestamps.");
                largest.ShowExtension("jpg");
                check(await WaitForPage(() => HasFiles("recent.jpg")), "Opening an extension from File types clears the age and kind filters.");

                var mixed = new TreeBuilder(count + 3, 32 * count, false);
                int group = mixed.AddNode(-1, @"T:\", NodeFlags.Directory);
                int folder = mixed.AddNode(group, "matching", NodeFlags.Directory);
                mixed.AddNode(group, "unrelated.txt", NodeFlags.None);
                for (int i = 0; i < count; i++)
                {
                    int id = mixed.AddNode(folder, $"matching-{i:D4}.txt", NodeFlags.None);
                    mixed.Size[id] = mixed.Alloc[id] = i + 1;
                }
                var tree = FileTree.Build(mixed, group, @"T:\");
                AppState.I.SetTree(tree);
                largest.PrepareForRender("matching");
                var expectedPaths = Enumerable.Range(3, count).Select(tree.GetPath).ToArray();
                check(await WaitForPage(() => largest.ShowsResultsFor("matching") && largest.List.Items.Count == count) &&
                    (await ExportPaths(largest.MatchActions)).SequenceEqual(expectedPaths.Reverse()),
                    "Largest files CSV includes every filtered file, largest first, and excludes unrelated files.");
                UpdateLayout();
                var header = Find<GridViewColumnHeader>(largest.List, h => h.Column == largest.NameColumn);
                header?.RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
                bool byName = header != null && await WaitForPage(() => largest.IsReady);
                check(byName && (await ExportPaths(largest.MatchActions)).SequenceEqual(expectedPaths),
                    "Largest files CSV follows the selected column over the whole list.");
                SearchFor("matching");
                await search.GatheringForTest;
                var matches = await ExportPaths(explore.AllMatches);
                check(matches.Length == count + 1 && new HashSet<string>(matches).SetEquals(expectedPaths.Concat(new[] { tree.GetPath(folder) })),
                    "Search CSV includes every matching file and folder and leaves out what does not match.");
            }
            finally
            {
                SearchFor("");
                settings.Save();
            }

            async Task CheckActions(Button button, int expected, string view)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu = button.ContextMenu;
                var labels = new[] { "Rename matching files…", "Move matching files…", "Export current view to CSV…" };
                check(button.IsVisible && menu?.IsOpen == true && menu.Items.OfType<MenuItem>().Select(i => i.Header).SequenceEqual(labels),
                    view + " offers Rename and Move, with CSV only for All matches (" + button.Content + ").");
                menu.IsOpen = false;
                menu.Items.OfType<MenuItem>().ElementAt(1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var copy = GetView<CopyView>("copy");
                bool ready = await WaitForPage(() => _current == "copy" && copy.Files.Items.Count == expected && copy.SortInto.IsVisible);
                check(ready && copy.MoveMode.IsChecked == true && !copy.Go.IsEnabled &&
                    copy.Files.Items.Cast<QueueRow>().Select(row => ((CopyView.Item)row.Item).Node).Distinct().Count() == expected,
                    view + " sends exactly " + expected + " distinct files to Move without starting a transfer." +
                    $" (page {_current}, {copy.Files.Items.Count} rows, sorting visible {copy.SortInto.IsVisible})");
                copy.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ShowView(view);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);

                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                menu = button.ContextMenu;
                menu.IsOpen = false;
                menu.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var rename = GetView<RenameView>("rename");
                check(await WaitForPage(() => _current == "rename" && rename.Summary.Text.Contains($"{expected:N0} files") &&
                    rename.List.Items.Count > 0 && !rename.RenameBtn.IsEnabled),
                    view + " sends " + expected + " files to the Rename preview without changing names.");
                rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForPage(() => rename.List.Items.Count == 0);
                ShowView(view);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }

            // One list of everything: its order, its export, its dates and its widths, over the whole of it.
            async Task CheckWholeList(string name, ListView list, Button all, Func<object, int> node, Func<object, string> age, Action activate, bool fromSearch = false)
            {
                var tree = AppState.I.Tree;
                int[] Rows() => list.Items.Cast<object>().Select(node).ToArray();
                var rows = Rows();
                check(rows.OrderBy(id => id).SequenceEqual(Enumerable.Range(1, count)) &&
                    (fromSearch ? rows.Zip(rows.Skip(1), (one, next) => tree.MetricOf(one) >= tree.MetricOf(next)).All(ordered => ordered)
                        : rows.SequenceEqual(Enumerable.Range(1, count).OrderByDescending(id => tree.MetricOf(id)).ThenBy(id => id))),
                    name + " lists every file once, the largest first" + (fromSearch ? "." : " and equal ones in the order of the scan."));
                var columns = ((GridView)list.View).Columns;
                double[] Widths()
                {
                    UpdateLayout();
                    return columns.Select(c => c.Width).ToArray();
                }
                var widths = Widths();
                // A row includes the theme's padding and WPF's two pixels beyond the final column.
                double outside = ((Thickness)list.FindResource("RowPadding")).Left + 2;
                var scroll = Find<ScrollViewer>(list, _ => true);
                scroll?.ScrollToBottom();
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                check(scroll != null && scroll.ScrollableHeight > 0 && scroll.VerticalOffset == scroll.ScrollableHeight &&
                    Rows().SequenceEqual(rows) && Widths().SequenceEqual(widths) &&
                    Math.Abs(widths.Sum() + outside - scroll.ViewportWidth) <= 1,
                    name + " scrolls to its end without adding or replacing results or moving its columns.");
                list.SelectedIndex = 0;
                check((await ExportPaths(all)).SequenceEqual(rows.Select(tree.GetPath)) && Rows().SequenceEqual(rows),
                    name + " exports everything listed in its order, ignoring row selection.");
                list.UnselectAll();
                var shown = list.ItemsSource;
                var original = settings.FileDates;
                string Changed() => age(list.Items[0]);
                string oldDate = Changed();
                try
                {
                    settings.FileDates = original == FileDateStyle.Seconds ? FileDateStyle.Date : FileDateStyle.Seconds;
                    activate();
                    check(ReferenceEquals(shown, list.ItemsSource) && Changed() != oldDate && Changed() == settings.LastChange(modified),
                        name + " updates Last change without replacing its list.");
                }
                finally
                {
                    settings.FileDates = original;
                    activate();
                }
                columns[0].Width -= 12;
                var resized = Widths();
                scroll?.ScrollToTop();
                check(resized[0] < widths[0] && Widths().SequenceEqual(resized) && (Math.Abs(resized.Sum() + outside - scroll.ViewportWidth) <= 1 ||
                    fromSearch && resized   /* (only the names have room to give or take) */ .Skip(1).SequenceEqual(widths.Skip(1))),
                    name + $" keeps a column at the width it was dragged to and fills the list with the others ({string.Join(" ", widths.Select(w => w.ToString("0")))}; {string.Join(" ", resized.Select(w => w.ToString("0")))} in {scroll.ViewportWidth:0}).");
            }
        }

        // Exercise the actual menu and asynchronous writer, substituting only the native Save As dialog.
        static async Task<string[]> ExportPaths(Button button, params string[] choice)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = button.ContextMenu;
            ItemsControl within = menu;
            foreach (string text in choice.Length > 0 ? choice : new[] { "Export current view to CSV…" }) within = within.Items.OfType<MenuItem>().Single(i => Equals(i.Header, text));
            var action = (MenuItem)within;
            menu.IsOpen = false;
            string path = Path.Combine(Path.GetTempPath(), "spacetide-view-" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                ExploreView.CsvPathForTest = path;
                if (!action.IsEnabled) return Array.Empty<string>();
                action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (!await WaitForPage(() => File.Exists(path))) return Array.Empty<string>();
                return File.ReadAllLines(path).Skip(1).Select(line => line.Split(',')[0]).ToArray();
            }
            finally
            {
                ExploreView.CsvPathForTest = null;
                File.Delete(path);
            }
        }

        static async Task<bool> WaitForPage(Func<bool> condition, int seconds = 2)
        {
            for (int i = 0; i < seconds * 50 && !condition(); i++) await Task.Delay(20);
            return condition();
        }
    }
}
