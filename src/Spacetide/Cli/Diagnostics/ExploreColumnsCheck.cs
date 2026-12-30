#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        async Task CheckExploreIcons(ExploreView page, Action<bool, string> check, string output)
        {
            const string target = @"T:\|U:\|V:\|X:\|Y:\";
            var parts = ScanSet.Parts(target);
            var b = new TreeBuilder(48, 640, false);
            int root = b.AddNode(-1, ScanSet.Label(target), NodeFlags.Directory | NodeFlags.Virtual);
            var drives = parts.Select(path => b.AddNode(root, path, NodeFlags.Directory)).ToArray();
            void Add(int parent, string name, int size, NodeFlags flags = NodeFlags.None)
            {
                int node = b.AddNode(parent, name, flags);
                b.Size[node] = b.Alloc[node] = size * 1024L;
            }
            for (int i = 1; i < drives.Length; i++) Add(drives[i], "notes.txt", 5 - i);
            int drive = drives[0];
            Add(b.AddNode(drive, "Pictures", NodeFlags.Directory), "photo.png", 50);
            Add(b.AddNode(drive, "Recovery", NodeFlags.Directory), "backup.wim", 45);
            int size = 40;
            foreach (string file in new[] { "Clip.mp4", "Song.flac", "Photo.JPG", "Notes.pdf", "Backup.zip", "Setup.exe",
                "Main.cs", "Index.db", "pagefile.sys", "Readme", "Draft.txt", "Letter.docx", "Form.PDF", "Book.xlsx", "Budget.XLSM",
                "Accounts.xlsb", "Names.tsv", "Slides.pptx", "Deck.pps", "Show.PPSX" }) Add(drive, file, size--);
            Add(drive, "Shortcut", 0, NodeFlags.Directory | NodeFlags.Junction);
            Add(drive, "Unreadable", 0, NodeFlags.Directory | NodeFlags.Denied);
            var tree = FileTree.Build(b, root, ScanSet.Label(target));
            tree.Parts = parts;
            tree.RequestedPath = target;
            AppState.I.SetTree(tree);
            await Capture(Path.ChangeExtension(output, ".drives.png"), page.TreeList);
            var rows = page.TreeList.Items.Cast<TreeRow>().ToArray();
            check(rows.Length == 6 && rows[0].Icon.Shape == Visuals.Icon("ItemLocations") && rows[0].Tag == null &&
                rows.Skip(1).All(r => r.Icon.Shape == Visuals.Icon("ItemDrive") && r.Tag == null),
                "A combined scan has a computer icon and its five drives have protected disk icons.");
            AppState.I.Navigate(drive);
            await Capture(Path.ChangeExtension(output, ".icons.png"), page.TreeList);
            var items = page.TreeList.Items.Cast<TreeRow>().ToDictionary(r => r.Name);
            var files = items.Values.Where(r => !r.CanOpen).ToArray();
            // beside a chart the signs have its colors; without one those of the kinds, the same for each of a kind
            var signs = files.Select(r => r.Icon.Shape).ToArray();
            bool chart = page.ListColorsForTest != null;
            page.ChartsForTest(false);
            check(page.ListColorsForTest == null && files.Select(r => r.Icon.Shape).SequenceEqual(signs), "The colors of a chart change none of the symbols.");
            check(files.All(r => !r.Icon.Shape.IsEmpty() && r.Icon.Fill != null) &&
                files.Select(r => r.Icon.Shape).Distinct().Count() == FileTypes.All.Length + 3 &&
                items["Letter.docx"].Icon == items["Draft.txt"].Icon && items["Readme"].Icon.Shape == Visuals.Icon("ItemOther"),
                "Every file kind has a distinct symbol, with three extra document symbols and a plain page for unknown types.");
            bool Paper(string icon, params string[] names) => names.All(name => FileTypes.OfName(name) == FileCategory.Documents &&
                items[name].Icon == items[names[0]].Icon && items[name].Icon.Shape == Visuals.Icon(icon));
            check(Paper("ItemPdf", "Notes.pdf", "Form.PDF") && Paper("ItemTable", "Book.xlsx", "Budget.XLSM", "Accounts.xlsb", "Names.tsv") &&
                Paper("ItemSlides", "Slides.pptx", "Deck.pps", "Show.PPSX"), "PDFs, tables and slides share their symbols across extensions and letter cases.");
            page.ChartsForTest(true);
            check(page.ListColorsForTest != null == chart, "With the chart they have its colors again.");
            check(items["Pictures"].Icon.Shape == items["Recovery"].Icon.Shape && items["Pictures"].Icon.Shape == Visuals.Icon("ItemFolder") && items["Pictures"].Tag == null &&
                items["Recovery"].Tag == "System" && items["Shortcut"].Icon.Shape == Visuals.Icon("ItemLink") &&
                items["Unreadable"].Icon.Shape == Visuals.Icon("ItemAlert"),
                "Protection leaves the folder symbol intact and link and unreadable markers remain distinct.");
        }

        /// <summary>The short menu of Disk usage, entry by entry; and File manager offers the same Tools for the same items, in the same words and order and
        /// with the same icons, whether they are taken from the scan or told by their paths.</summary>
        void CheckMenusAlike(ExploreView page, FileTree t, Action<bool, string> check)
        {
            string Said(ItemsControl menu) => string.Join("|", menu.Items.Cast<object>().Select(item => item is MenuItem entry ? (string)entry.Header : "-"));
            void Is(ItemsControl menu, string of, string wanted) => check(Said(menu) == wanted, $"Disk usage's menu of {of}: {Said(menu)}");
            int At(string path) => t.FindByPath(path);
            ContextMenu Map(params string[] paths) => paths.Length == 1 ? page.MenuOf(At(paths[0]), keys: true)
                : ItemMenu.For(this, t, Array.ConvertAll(paths, At), map: true);
            Is(Map(@"T:\Tool"), "a folder", "Open in File manager|Show only this folder|Open in File Explorer|-|Copy path|Pin folder|Hide in Disk usage|-|Tools|-|Uninstall Tool Suite…|Move to Recycle Bin|Delete permanently…|-|Properties");
            Is(Map(@"T:\notes.txt"), "a file", "Open in File manager|Open|Open in File Explorer|-|Copy path|Hide in Disk usage|-|Tools|-|Move to Recycle Bin|Delete permanently…|-|Properties");
            Is(Map(@"T:\"), "a drive", "Open in File manager|Show only this drive|Open in File Explorer|-|Copy path|Pin drive|Add to ignore list|-|Tools|-|Move to Recycle Bin|Delete permanently…|-|Properties");
            Is(Map(@"T:\notes.txt", @"T:\Tool"), "several items", "Open in File manager|Open in File Explorer|-|Copy 2 paths|Add to ignore list|-|Tools|-|Move 2 to Recycle Bin|Delete 2 permanently…");

            var fileMenu = ItemMenu.For(this, t, new[] { At(@"T:\notes.txt") });
            var top = fileMenu.Items.OfType<MenuItem>().ToList();
            var more = top.Single(i => Equals(i.Header, "More"));
            var deletion = top.Single(i => Equals(i.Header, "Delete"));
            check(top.Count <= 15 && top.All(i => i.Icon != null) && top.Any(i => Equals(i.Header, "Cut") && i.InputGestureText == "Ctrl+X") &&
                Said(deletion) == "Move to Recycle Bin|Delete permanently…" && more.Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Copy as")) &&
                ItemMenu.All(fileMenu).Count(i => Equals(i.Header, "Open")) == 1, "The scanned file menu keeps one Open, icons, clipboard keys and both delete choices: " + Said(fileMenu));

            IEnumerable<string> Lines(ItemsControl menu) => menu.Items.Cast<object>().SelectMany(item => item is not MenuItem entry ? new[] { "-" } : Lines(entry)
                .Prepend($"{entry.Header} [{entry.InputGestureText}] {(entry.IsEnabled ? "on" : "off")} {((entry.Icon as FrameworkElement)?.Tag ?? (entry.Icon as System.Windows.Shapes.Path)?.Data)}"));
            foreach (var paths in new[] { new[] { @"T:\Tool" }, new[] { @"T:\notes.txt" }, new[] { @"T:\" }, new[] { @"T:\notes.txt", @"T:\Tool" }, new[] { @"T:\Tool", @"T:\Big" } })
            {
                var files = paths.Where(path => !t.IsDir(At(path))).ToArray();
                var menu = new ContextMenu();
                ItemMenu.AddTools(new PageMenu(menu.Items), this, paths, paths.Length - files.Length, () => files, keys: true);
                var map = Lines(Map(paths).Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Tools"))).ToArray();
                var panel = Lines((MenuItem)menu.Items[0]).ToArray();
                check(map.Length > 5 && map.SequenceEqual(panel), $"Disk usage and File manager have the same Tools for {string.Join(" + ", paths)}: " +
                    (map.SequenceEqual(panel) ? map.Length + " entries" : string.Join(" ; ", map.Except(panel).Select(line => "only in Disk usage: " + line).Concat(panel.Except(map).Select(line => "only in Files: " + line)))));
            }
        }

        /// <summary>
        /// Explore's columns: chosen from the Columns menu, remembered with their order, kept in view once chosen, an
        /// installed app in its own column beside its folder, a column that would repeat the measure left out.  And what
        /// the item details used to say that no column shows: on the rows' names and in their menus.
        /// </summary>
        async Task CheckExploreColumnChoice(ExploreView page, Action<bool, string> check, string output)
        {
            await CheckExploreIcons(page, check, output);
            var s = Settings.Current;
            var state = AppState.I;
            var apps = state.Apps;
            double width = Width;
            var b = new TreeBuilder(16, 256, false);
            int root = b.AddNode(-1, @"T:\", NodeFlags.Directory);
            int big = b.AddNode(root, "Big", NodeFlags.Directory);
            int tool = b.AddNode(root, "Tool", NodeFlags.Directory);
            void AddFile(int parent, string name, long size, long alloc)
            {
                int id = b.AddNode(parent, name, NodeFlags.None);
                b.Size[id] = size;
                b.Alloc[id] = alloc;
            }
            AddFile(big, "big.bin", 5L << 30, 6L << 30);
            AddFile(tool, "tool.exe", 1L << 30, 1L << 30);
            AddFile(b.AddNode(tool, "Data", NodeFlags.Directory), "data.db", 200L << 20, 210L << 20);
            AddFile(root, "pagefile.sys", 4096, 4096);
            AddFile(root, "notes.txt", 10L << 20, 10L << 20);
            AddFile(b.AddNode(root, "Cloud", NodeFlags.Directory), "film.mp4", 3L << 30, 4096);   // only its name on this PC
            var t = FileTree.Build(b, root, @"T:\");
            // a drive of 20 GB, half of it free: what the files take leaves some 2.8 GB that no scanned file accounts for
            t.VolumeRoot = @"T:\";
            t.VolumeTotalBytes = 20L << 30;
            t.VolumeFreeBytes = 10L << 30;
            state.SetTree(t);
            // no uninstaller registered: it cannot be uninstalled from here
            state.SetAppsForTest(InstalledApps.ForTest(new InstalledApp
            {
                Name = "Tool Suite", Publisher = "Example Ltd", Version = "2.1", InstallLocation = @"T:\Tool", DiskFolder = @"T:\Tool", FoundBy = "install location",
                InstallDate = new DateTime(2025, 3, 4),
            }));
            var measureChoice = new[] { page.MetricSize, page.MetricDisk, page.MetricFiles, page.MetricPercent }.First(r => r.IsChecked == true);
            page.MetricDisk.IsChecked = true;
            var place = s.ExploreChartPosition;
            var bars = s.RowBars;
            s.ExploreChartPosition = ChartPosition.Bottom;   // give the list the whole width
            s.RowBars = RowBars.Column;
            page.ApplyPaneLayout();
            page.ResetColumns();
            Width = 2300;   // room for every column in the picture
            async Task Settle() => await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            await Settle();

            var list = page.TreeList;
            var cols = ((GridView)list.View).Columns;
            bool Has(GridViewColumn c) => cols.Contains(c);
            bool Usual() => cols.SequenceEqual(new[] { page.NameColumn, page.BarColumn, page.SizeColumn, page.ParentShareColumn, page.FilesColumn, page.ChangedColumn });
            check(Usual() && s.ExploreColumns == "", "A wide folder list starts with the five basic columns and the requested bar");
            foreach (string extra in new[] { "logical", "totalPercent", "folders", "recent", "type", "app" }) page.ToggleColumn(extra);
            await Settle();
            check(Has(page.NameColumn) && cols.All(c => !Equals(c.Header, "Protected")) && Has(page.BarColumn) &&
                Has(page.SizeColumn) && Has(page.PercentColumn) && Has(page.FilesColumn) && Has(page.ChangedColumn) && Has(page.AppColumn) && !Has(page.DiskColumn) && Has(page.LogicalColumn) && Has(page.FoldersColumn) &&
                Has(page.TypeColumn) && cols.IndexOf(page.LogicalColumn) == cols.IndexOf(page.SizeColumn) + 1, "The extra columns appear on request, including Installed app where the location has an app.");

            TreeRow Row(string path) => list.Items.OfType<TreeRow>().First(r => r.Node == t.FindByPath(path));
            double Left(GridViewColumn column) =>
                Find<GridViewColumnHeader>(list, h => h.Column == column).TranslatePoint(new Point(0, 0), list).X;
            ItemIcon Icon(string path) => Find<ItemIcon>((ListViewItem)list.ItemContainerGenerator.ContainerFromItem(Row(path)),
                p => p.IsVisible);
            bool Says(string path, string key, string word, string tip)
            {
                var icon = Icon(path);
                var item = Row(path);
                var row = (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(item);
                var name = Find<TextBlock>(row, x => x.Text == item.Name);
                var tag = Find<TextBlock>(row, x => x.Text == word && x.IsVisible);
                double left = icon?.TranslatePoint(new Point(), list).X ?? -1;
                return icon != null && name != null && left >= Left(page.NameColumn) && left + icon.ActualWidth <= name.TranslatePoint(new Point(), list).X &&
                    icon.Symbol.Shape == Visuals.Icon(key) && item.Tag == word && tag != null && Equals(tag.ToolTip, tip) &&
                    tag.TranslatePoint(new Point(), list).X >= name.TranslatePoint(new Point(name.ActualWidth, 0), list).X &&
                    tag.TranslatePoint(new Point(tag.ActualWidth, 0), list).X <= Left(page.NameColumn) + page.NameColumn.ActualWidth;
            }
            var notes = Icon(@"T:\notes.txt");
            check(Icon(@"T:\")?.Symbol.Shape == Visuals.Icon("ItemDrive") && Row(@"T:\").Tag == null &&
                Says(@"T:\pagefile.sys", "ItemSystem", "System", "Part of Windows. SpaceTide does not delete or rename it.") &&
                notes?.Symbol.Shape == Visuals.Icon("ItemDocuments") && Row(@"T:\notes.txt").Tag == null && Icon(@"T:\Big")?.Symbol.Shape == Visuals.Icon("ItemFolder"),
                "Drive, folder and file icons are distinct. Only what belongs to Windows has the word System after its name, with what that means.");
            var toolItem = (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(Row(@"T:\Tool"));
            var badge = Find<TextBlock>(toolItem, x => x.Text == "Tool Suite");
            double at = badge.TranslatePoint(new Point(0, 0), list).X;
            check(at >= Left(page.AppColumn) - 0.5 && Left(page.AppColumn) >= Left(page.NameColumn) + page.NameColumn.ActualWidth - 0.5 &&
                Equals(((FrameworkElement)badge.Parent).ToolTip, "Installed app: Tool Suite, Example Ltd, v2.1, installed " + Format.Day(new DateTime(2025, 3, 4))),
                "An installed app is named in its own column, not over the folder's name, with its publisher, version and install date on hover.");

            List<MenuItem> Menu() => page.ColumnsMenu().Items.OfType<MenuItem>().ToList();
            MenuItem Item(string header) => Menu().SingleOrDefault(i => Equals(i.Header, header));
            void Toggle(string header) => Item(header).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var measure = Item("On disk (what the tree measures)");
            check(measure != null && !measure.IsEnabled && measure.IsChecked && Item("On disk") == null && Item("Size")?.IsChecked == true &&
                Item("Protected") == null &&
                Item("Folders")?.IsChecked == true && Item("Type")?.IsChecked == true && Item("Installed app")?.IsChecked == true &&
                Item("Reset columns") != null && Item("Sort by")?.HasItems == true &&
                Menu().Where(i => !Equals(i.Header, "Reset columns") && !Equals(i.Header, "Sort by")).All(i => i.IsCheckable && i.StaysOpenOnClick),
                "The Columns menu lists every figure once, the measure as always shown, and stays open for several changes.");

            s.ExploreColumns = "name,protection,bar,size,totalPercent,ofFolder,files,changed,recent,app";
            Toggle("Folders");
            Toggle("Type");
            Toggle("% of folder");
            await Settle();
            const string chosen = "name,bar,size,totalPercent,files,folders,changed,recent,type,app";
            check(s.ExploreColumns == chosen && Has(page.FoldersColumn) && Has(page.TypeColumn) && !Has(page.ParentShareColumn) &&
                cols.IndexOf(page.FoldersColumn) == cols.IndexOf(page.FilesColumn) + 1 && cols.IndexOf(page.TypeColumn) == cols.IndexOf(page.RecentColumn) + 1,
                "A column turned on takes its usual place, one turned off leaves, and the choice is saved: " + s.ExploreColumns);
            string type = FileTypes.Name(FileTypes.Of(t, t.FindByPath(@"T:\notes.txt"))).Split(',')[0];
            toolItem = (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(Row(@"T:\Tool"));
            check(list.Items.OfType<TreeRow>().First(r => r.Node == t.Root).FoldersText == t.Dirs[t.Root].ToString("N0") && Row(@"T:\notes.txt").TypeText == type && type.Length > 0 &&
                Row(@"T:\Tool").TypeText == "" && Find<TextBlock>(toolItem, x => x.Text == t.Dirs[tool].ToString("N0")) != null,
                "Folders counts a folder's folders and Type names a file's kind.");

            // what only the item details said: a row's name tells it on hover, and its menu offers what the details' buttons did
            string driveTip = Row(@"T:\").Tip ?? "";
            long unaccounted = (10L << 30) - t.Alloc[t.Root];
            check(driveTip.StartsWith(Format.Percent(t.Alloc[t.Root] / (double)(20L << 30)) + " of the drive. " + Format.Bytes(10L << 30) + " free. ") &&
                driveTip.Contains(Format.Bytes(unaccounted) + " is in use outside the scanned files"),
                "The drive's name tells its share of the drive, the free space and the space no scanned file accounts for: " + driveTip);
            check((Row(@"T:\Cloud").Tip ?? "").Contains("Cloud-only or compressed") && Row(@"T:\Big").Tip == null,
                "A folder far larger than the space it takes says why; one that is not says nothing.");
            var inApp = new TreeRow { Node = t.FindByPath(@"T:\Tool\Data"), Depth = 2 };
            inApp.Refresh(t);
            check(inApp.Tip == "Part of the installed app Tool Suite." && Row(@"T:\Tool").Tip == null,
                "A folder inside an installed app's folder names the app; the app's own folder has it in its column.");
            var toolMenu = page.TreemapMenu(tool, new Point());
            var uninstall = toolMenu.Items.OfType<MenuItem>().SingleOrDefault(i => Equals(i.Header, "Uninstall Tool Suite…"));
            check(uninstall != null && !uninstall.IsEnabled && uninstall.ToolTip is string why && why.Length > 0 && ToolTipService.GetShowOnDisabled(uninstall) &&
                !toolMenu.Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Item details")) &&
                new[] { "Open in File manager", "Open in File Explorer", "Copy path", "Pin folder", "Largest files in this folder", "Kinds of files in this folder", "Show only this folder", "Add to Rename…", "Add files to Rename…", "Add to Copy / Move…", "Add to Delete…", "Add to Duplicates…", "Add to Recover…", "Move to Recycle Bin" }
                    .All(name => ItemMenu.All(toolMenu).Any(i => Equals(i.Header, name))),
                "A folder's menu has every action the item details had, and Uninstall greyed out with the reason where it cannot run.");
            CheckMenusAlike(page, t, check);
            await Capture(Path.ChangeExtension(output, ".column-choice.png"), page.ListCard);

            page.MetricFiles.IsChecked = true;
            await Settle();
            check(Item("On disk")?.IsChecked == false && Item("File count (what the tree measures)") != null, "Measured by file count, On disk can be added.");
            Toggle("On disk");
            await Settle();
            bool shown = Has(page.DiskColumn) && Row(@"T:\Big").DiskText == Format.Bytes(6L << 30);
            page.MetricDisk.IsChecked = true;
            await Settle();
            check(shown && !Has(page.DiskColumn) && s.ExploreColumns.Split(',').Contains("disk") && Item("On disk") == null,
                "On disk shows while the tree counts files and steps aside, still chosen, while the measure shows the same.");

            cols.Move(cols.IndexOf(page.FilesColumn), 1);
            await Settle();
            check(s.ExploreColumns.StartsWith("name,files,bar,size,disk,") && cols.IndexOf(page.FilesColumn) == 1,
                "A header dragged to a new place is remembered there, with the columns out of view for now: " + s.ExploreColumns);

            Find<GridViewColumnHeader>(list, h => h.Column == page.AppColumn).RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
            await Settle();
            bool appsFirst = s.ExploreSort == "app" && !s.ExploreDescending && list.Items.Count > 1 && ((TreeRow)list.Items[1]).Node == tool;
            Find<GridViewColumnHeader>(list, h => h.Column == page.SizeColumn).RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
            await Settle();
            check(appsFirst && s.ExploreSort == "size" && s.ExploreDescending && ((TreeRow)list.Items[1]).Node == big, "A click on Installed app puts the app folders first; the measure puts the largest first again.");

            var wideWidths = cols.Select(c => c.ActualWidth).ToArray();
            Width = 900;
            await Settle();
            bool Whole(TextBlock text)
            {
                var probe = new TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return text.ActualWidth + 0.5 >= probe.DesiredSize.Width;
            }
            var numbers = Row(@"T:\Big");
            check(Find<ScrollViewer>(list, _ => true).ScrollableWidth == 0 && cols[0].ActualWidth == 150 &&
                new[] { numbers.SizeText, numbers.FilesText }.All(value => Whole(Find<TextBlock>(list, text => text.Text == value))),
                "A narrower window shortens long headings before the list has to scroll sideways, and every number stays whole.");
            Width = 780;
            await Settle();
            check(cols[0].ActualWidth >= 150 && cols.Select((c, i) => c == page.BarColumn ? c.ActualWidth < wideWidths[i] : i == 0 || c.ActualWidth == wideWidths[i]).All(same => same) &&
                Find<ScrollViewer>(list, _ => true).ScrollableWidth > 0,
                $"Chosen columns keep the same widths in a narrow window, where the names and the bars give up room first, and can be reached by scrolling sideways ({string.Join(" ", wideWidths.Select(w => w.ToString("0")))}; {string.Join(" ", cols.Select(c => c.ActualWidth.ToString("0")))}).");

            check(Has(page.AppColumn) && cols.IndexOf(page.AppColumn) == cols.Count - 1, "Installed app is at the end while the location has an app.");
            state.SetAppsForTest(InstalledApps.ForTest());
            await Settle();
            check(!Has(page.AppColumn) && Item("Installed app") is { IsChecked: false, IsEnabled: false, ToolTip: not null }, "Without an app here, Installed app takes no room, is not ticked and says when it shows.");

            page.ResetColumns();
            await Settle();
            check(cols[0].ActualWidth >= 150 && Has(page.SizeColumn) && Find<ScrollViewer>(list, _ => true).ScrollableWidth == 0,
                $"In a narrow window the usual columns make room for the names, and nothing is out of sight ({string.Join(" ", cols.Select(c => c.ActualWidth.ToString("0")))}).");
            Width = 2300;
            await Settle();
            check(s.ExploreColumns == "" && Usual() && ColumnFit.Load("explore").Count == 0,
                "Reset columns restores the default widths and widening the pane does not add extra columns.");
            s.RowBars = RowBars.Behind;
            page.BarsMoved();
            await Settle();
            check(cols.SequenceEqual(new[] { page.NameColumn, page.SizeColumn, page.ParentShareColumn, page.FilesColumn, page.ChangedColumn }),
                "With bars behind rows, even a wide pane shows just five columns");
            s.RowBars = RowBars.Column;
            page.BarsMoved();
            await Settle();
            await CheckDefaultSort(page, big, tool, check, Settle, Item);
            s.ExploreChartPosition = place;
            s.RowBars = bars;
            page.ApplyPaneLayout();
            page.BarsMoved();
            state.SetAppsForTest(apps);
            measureChoice.IsChecked = true;
            Width = width;
            await Settle();
        }

        /// <summary>Another location opens in the default order; the order chosen stays where it was chosen, or everywhere once it is maintained.
        /// The column of the default order cannot be hidden.</summary>
        async Task CheckDefaultSort(ExploreView page, int big, int tool, Action<bool, string> check, Func<Task> settle, Func<string, MenuItem> item)
        {
            var s = Settings.Current;
            var state = AppState.I;
            var list = page.TreeList;
            int root = state.Tree.Root;
            string before = s.ExploreDefaultSort;
            bool kept = s.ExploreKeepSort;
            async Task Click(GridViewColumn column)
            {
                Find<GridViewColumnHeader>(list, h => h.Column == column).RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
                await settle();
            }
            async Task Open(int node)
            {
                state.Open(node);
                await settle();
            }
            string Shown() => string.Join(",", list.Items.Cast<TreeRow>().Where(r => r.Depth == 1).Select(r => r.Name));
            string Arrow() => string.Join(",", ((GridView)list.View).Columns.Select(c => c.Header as string).Where(h => h != HeaderSort.Title(h)));
            void Default(string key)
            {
                s.ExploreDefaultSort = key;
                page.DefaultSortChanged();
            }
            try
            {
                s.ExploreKeepSort = false;
                Default("size");
                await Open(root);
                string bySize = Shown();
                await Click(page.NameColumn);
                string byName = Shown();
                state.SetTree(state.Tree);
                await settle();
                check(byName != bySize && byName.StartsWith("Big,Cloud,notes.txt") && Shown() == byName && s.ExploreSort == "name", "The order chosen stays while the same location is read again: " + byName);
                await Open(tool);
                check(s.ExploreSort == "size" && s.ExploreDescending && Arrow() == "On disk" + HeaderSort.Down && Shown().StartsWith("tool.exe,"), "Showing only one folder starts in the default order: " + Shown() + "; " + Arrow());
                await Click(page.NameColumn);
                await Open(root);
                check(Shown() == bySize && s.ExploreSort == "size", "So does the way back: " + Shown());

                s.ExploreKeepSort = true;
                await Click(page.NameColumn);
                await Open(tool);
                check(s.ExploreSort == "name" && !s.ExploreDescending && Shown() == "Data,tool.exe", "With Maintain sorting the order chosen goes along: " + Shown());
                await Open(root);
                check(Shown() == byName, "And back again: " + Shown());

                s.ExploreKeepSort = false;
                page.ToggleColumn("changed");
                await settle();
                bool hidden = !((GridView)list.View).Columns.Contains(page.ChangedColumn);
                Default("changed");
                await settle();
                page.ToggleColumn("changed");
                await settle();
                check(hidden && ((GridView)list.View).Columns.Contains(page.ChangedColumn) && item("Last change") is { IsEnabled: false, IsChecked: true, ToolTip: string why } && why.Length > 0 &&
                    Arrow() == "Last change" + HeaderSort.Down, "The default order brings its hidden column back, and it cannot be hidden: " + Arrow());
                Width = 780;
                page.ResetColumns();
                await settle();
                check(((GridView)list.View).Columns.Contains(page.ChangedColumn), "Nor does it make room in a narrow window.");
                Width = 2300;
                Default("name");
                await Open(big);
                await Open(root);
                check(Shown() == byName && s.ExploreSort == "name" && !s.ExploreDescending, "Sorted by name from the start: " + Shown());
                await Click(page.NameColumn);
                string chosen = Shown();
                await Open(big);
                await Open(root);
                check(chosen != byName && chosen.StartsWith("Tool,") && Shown() == byName && Arrow() == "Name" + HeaderSort.Up, "The order chosen over a default of names goes too: " + Shown() + "; " + Arrow());
                var rows = new TreeRowList { Order = page.SortOrder("name", true) };
                string Inside() => string.Join(",", rows.Rows.Where(r => r.Depth == 2).Select(r => r.Name));
                rows.Reset(state.Tree);
                rows.Expand(rows.Find(tool));
                string opened = Inside();
                rows.Toggle(rows.Find(tool));
                rows.Order = page.SortOrder("name", false);
                rows.Reroot(big);
                rows.Reroot(root);
                rows.Expand(rows.Find(tool));
                check(opened == "tool.exe,Data" && Inside() == "Data,tool.exe", "A folder opened in the order before follows the new one: " + opened + " then " + Inside());
                Default("files");
                await settle();
                page.MetricFiles.IsChecked = true;
                await settle();
                check(Arrow() == "File count" + HeaderSort.Down, "Where the list counts files already, the default order goes by that column: " + Arrow());
                page.MetricDisk.IsChecked = true;
                await settle();
            }
            finally
            {
                s.ExploreKeepSort = kept;
                Default(before);
                page.ResetColumns();
                await Open(root);
            }
        }
    }
}
#endif
