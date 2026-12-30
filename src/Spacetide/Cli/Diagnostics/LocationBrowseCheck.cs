using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Into one drive of a combined scan and back to both, first with the drives open, then with a folder of 150,000
        /// files open on each: Explore's list then lists that drive alone, and both again (with what was open) on the
        /// way back.
        /// </summary>
        async Task<string> TimeDriveSwitch()
        {
            const int count = 150000;
            string target = @"T:\|U:\";
            var b = new TreeBuilder(2 * count + 8, 2 * count * 12, false);
            int root = b.AddNode(-1, ScanSet.Label(target), NodeFlags.Directory);
            int[] drives = new int[2];
            for (int d = 0; d < 2; d++)
            {
                drives[d] = b.AddNode(root, d == 0 ? @"T:\" : @"U:\", NodeFlags.Directory);
                int folder = b.AddNode(drives[d], "Files", NodeFlags.Directory);
                for (int i = 0; i < count; i++)
                {
                    int file = b.AddNode(folder, i + ".txt", NodeFlags.None);
                    b.Size[file] = b.Alloc[file] = 4096;
                }
            }
            var tree = FileTree.Build(b, root, ScanSet.Label(target));
            tree.Parts = ScanSet.Parts(target);
            tree.RequestedPath = target;
            AppState.I.SetTree(tree);
            ShowView("explore");
            var page = GetView<ExploreView>("explore");
            double Median(List<double> times) { times.Sort(); return (times[3] + times[4]) / 2; }
            async Task<string> Switch(int depth)
            {
                await page.ChangeDepth(depth);
                page.UpdateLayout();
                int both = page.TreeList.Items.Count, one = 0;
                var into = new List<double>();
                var back = new List<double>();
                var intoLayout = new List<double>();
                var backLayout = new List<double>();
                for (int i = 0; i < 9; i++)
                {
                    foreach (bool going in new[] { true, false })
                    {
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var clock = Stopwatch.StartNew();
                        if (going) AppState.I.Open(drives[0]);
                        else AppState.I.GoUp();
                        double moved = clock.Elapsed.TotalMilliseconds;
                        page.UpdateLayout();
                        clock.Stop();
                        if (going) one = page.TreeList.Items.Count;
                        else if (page.TreeList.Items.Count != both) throw new InvalidOperationException("Back to both drives lost open folders.");
                        if (i == 0) continue;
                        (going ? into : back).Add(clock.Elapsed.TotalMilliseconds);
                        (going ? intoLayout : backLayout).Add(clock.Elapsed.TotalMilliseconds - moved);
                    }
                }
                return $"into one drive of two {Median(into):F2} ms ({one:N0} rows listed; window layout {Median(intoLayout):F2} ms of it), " +
                       $"back to both {Median(back):F2} ms ({both:N0} rows; layout {Median(backLayout):F2} ms)";
            }
            string closed = await Switch(2);
            string open = await Switch(3);
            return $"Drives open, big folders closed: {closed}. With the {count:N0} files open on each: {open}. Median of 8, with the charts.";
        }

        async Task<string> TimeExploreRows()
        {
            string drives = await TimeDriveSwitch();
            const int count = 300000;
            var b = new TreeBuilder(count + 2, count * 12, false);
            int root = b.AddNode(-1, @"T:\", NodeFlags.Directory);
            int folder = b.AddNode(root, "Files", NodeFlags.Directory);
            for (int i = 0; i < count; i++)
            {
                int file = b.AddNode(folder, i + ".txt", NodeFlags.None);
                b.Size[file] = b.Alloc[file] = 4096;
            }
            var tree = FileTree.Build(b, root, @"T:\");
            AppState.I.SetTree(tree);
            ShowView("explore");
            var page = GetView<ExploreView>("explore");
            var row = page.TreeList.Items.Cast<TreeRow>().Single(r => r.Node == folder);
            var opens = new List<double>();
            var closes = new List<double>();
            for (int i = 0; i < 9; i++)
            {
                foreach (bool open in new[] { true, false })
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var item = (ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(row);
                    var button = Find<Button>(item, child => child.DataContext == row);
                    var clock = Stopwatch.StartNew();
                    button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
                    page.UpdateLayout();
                    clock.Stop();
                    if (row.IsExpanded != open || page.TreeList.Items.Count != (open ? count + 2 : 2))
                        throw new InvalidOperationException("The chevron did not change the expected rows.");
                    if (i > 0) (open ? opens : closes).Add(clock.Elapsed.TotalMilliseconds);
                }
            }
            double Median(List<double> times) { times.Sort(); return (times[3] + times[4]) / 2; }
            string report = $"Expand {Median(opens):F2} ms, collapse {Median(closes):F2} ms ({count:N0} files, median of 8, including window layout).";
            var itemAtTop = (ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(row);
            var toggle = Find<Button>(itemAtTop, child => child.DataContext == row);
            toggle.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            page.UpdateLayout();
            foreach (int index in new[] { 0, 249, 250, count / 2, count - 1 })
            {
                var child = (TreeRow)page.TreeList.Items[index + 2];
                if (child.Node != tree.ChildList[tree.ChildStart[folder] + index])
                    throw new InvalidOperationException($"Incorrect file at {index}.");
                page.TreeList.ScrollIntoView(child);
                await Dispatcher.InvokeAsync(page.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (page.TreeList.ItemContainerGenerator.ContainerFromItem(child) == null)
                    throw new InvalidOperationException($"Scrolling did not reach file {index}.");
            }
            int last = tree.ChildList[tree.ChildStart[folder] + count - 1];
            AppState.I.Select(last);
            await Dispatcher.InvokeAsync(page.UpdateLayout, DispatcherPriority.ApplicationIdle);   // the list follows once the chart is drawn
            if ((page.TreeList.SelectedItem as TreeRow)?.Node != last || page.CreatedRows > 1000)
                throw new InvalidOperationException("Revealing the final file lost selection or materialized the folder.");
            report += $" Scrolled to the final file with {page.CreatedRows:N0} row objects.";
            AppState.I.Select(folder);
            await Dispatcher.InvokeAsync(page.UpdateLayout, DispatcherPriority.ApplicationIdle);   // let the list follow the selection back up too
            itemAtTop = (ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(row);
            if (itemAtTop == null || !itemAtTop.IsSelected) throw new InvalidOperationException("The selected folder did not come back into view.");
            toggle = Find<Button>(itemAtTop, child => child.DataContext == row);
            var clockDeep = Stopwatch.StartNew();
            toggle.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            page.UpdateLayout();
            if (page.TreeList.Items.Count != 2) throw new InvalidOperationException("Collapse left descendants visible.");
            report += $" Collapse after scrolling: {clockDeep.Elapsed.TotalMilliseconds:F2} ms.";
            bool hide = Settings.Current.HideEmptyFolders;
            try
            {
                Settings.Current.HideEmptyFolders = true;
                var header = Find<GridViewColumnHeader>(page.TreeList, h => h.Column == page.NameColumn);
                var sorts = new List<double>();
                for (int i = 0; i < 9; i++)
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var clock = Stopwatch.StartNew();
                    header.RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
                    page.UpdateLayout();
                    clock.Stop();
                    if (page.TreeList.Items.Count != 2 || !((TreeRow)page.TreeList.Items[1]).HasChildren)
                        throw new InvalidOperationException("Sorting lost or expanded the collapsed folder.");
                    if (i > 0) sorts.Add(clock.Elapsed.TotalMilliseconds);
                }
                report += $" Sort by name with the wide folder collapsed and empty folders hidden: {Median(sorts):F2} ms.";
            }
            finally { Settings.Current.HideEmptyFolders = hide; }
            return report + " " + drives;
        }

        async Task<string> CheckLocationSwitch(string scratch)
        {
            if (Directory.Exists(scratch)) throw new IOException("The location check needs a new scratch folder.");
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            void CheckLocationButton(FrameworkElement page, Button locations, string view)
            {
                Check(locations.IsVisible && locations.ActualWidth > 0 && locations.ActualHeight > 0 &&
                    (PageLocation.Content == locations) && ScopeBand.IsVisible &&
                    Find<Button>(page, button => Equals(button.Content, "This PC") && button.IsVisible) == null,
                    $"{view} has one location picker with no duplicate This PC shortcut.");
            }

            // The drive letters exist only in this tree. The real scans below read new scratch folders.
            var b = new TreeBuilder(5, 4096, false);
            string target = @"D:\|G:\";
            int root = b.AddNode(-1, ScanSet.Label(target), NodeFlags.Directory);
            int d = b.AddNode(root, @"D:\", NodeFlags.Directory), g = b.AddNode(root, @"G:\", NodeFlags.Directory);
            int file = b.AddNode(d, "D-file.txt", NodeFlags.None);
            int nested = b.AddNode(d, "Nested", NodeFlags.Directory);
            int other = b.AddNode(g, "G-file.txt", NodeFlags.None);
            b.Size[file] = b.Alloc[file] = b.Size[other] = b.Alloc[other] = 4096;
            var tree = FileTree.Build(b, root, ScanSet.Label(target));
            tree.Parts = ScanSet.Parts(target);
            tree.RequestedPath = target;
            AppState.I.SetTree(tree);
            await OpenLocations("explore", @"G:\");
            await OpenLocations("explore", @"D:\");
            var page = GetView<ExploreView>("explore");
            page.UpdateLayout();
            CheckLocationButton(page, page.Locations, "Explore");
            var rows = page.TreeList.Items.Cast<TreeRow>().ToList();
            async Task<ListViewItem> Item(int node)
            {
                var row = rows.First(r => r.Node == node);
                page.TreeList.ScrollIntoView(row);
                await page.Dispatcher.InvokeAsync(page.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                return (ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(row);
            }
            Check(AppState.I.Folder == d && AppState.I.Selected == d && rows.Single(r => r.Node == d).IsExpanded &&
                rows[0].Node == d && rows.All(r => tree.IsAncestorOrSelf(d, r.Node)) &&
                UpBtn.IsEnabled && AppState.I.PageBack != "explore" && AutomationProperties.GetName(page.Locations).EndsWith(@"D:\"),
                "Selecting D after G shows only D and its files; Up leads out to both drives.");
            var folderItem = await Item(d);
            bool folderHand = folderItem?.Cursor == Cursors.Hand;
            var fileItem = await Item(file);
            Check(folderHand && fileItem != null && fileItem.Cursor != Cursors.Hand,
                $"The folder and file rows use their expected cursors (folder {folderItem?.Cursor?.ToString() ?? "default"}, file {(fileItem == null ? "unavailable" : fileItem.Cursor?.ToString() ?? "default")}).");
            ShowView("changes");
            var changes = GetView<GrowthView>("changes");
            Check(AutomationProperties.GetName(changes.Locations).EndsWith(@"D:\") && ReferenceEquals(AppState.I.Tree, tree),
                "Disk changes uses the selected drive within the combined scan.");
            ShowView("rename");
            var rename = GetView<RenameView>("rename");
            Check(!ScopeBand.IsVisible && PageLocation.Content == null && rename.EmptyPreview.Visibility == Visibility.Visible,
                "Rename starts with an empty preview and no shared location.");
            string sample = Path.GetTempFileName();
            try
            {
                rename.AddPaths(new[] { sample });
                for (int i = 0; i < 100 && rename.List.Items.Count == 0; i++) await Task.Delay(20);
                await OpenLocations("explore", @"G:\");
                ShowView("rename");
                Check(!ScopeBand.IsVisible && rename.List.Items.Count == 1 && Equals(rename.List.Items[0].GetType().GetProperty("Folder").GetValue(rename.List.Items[0]), Path.GetDirectoryName(sample)),
                    "An explicit Rename preview keeps its source when Explore moves to another drive.");
                rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 100 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
                Check(!ScopeBand.IsVisible && AppState.I.Folder == g && rename.EmptyPreview.Visibility == Visibility.Visible,
                    "Clearing Rename empties only its worklist and preserves the browsed drive.");
            }
            finally { File.Delete(sample); }
            await OpenLocations("explore", @"D:\Nested");
            Check(AppState.I.Folder == nested && page.TreeList.Items.Count == 1 && StatusLeft.Text.StartsWith(@"D:\Nested"),
                "A folder chosen on its own is listed on its own, also in the status bar.");
            AppState.I.GoUp();
            Check(AppState.I.Folder == d && AppState.I.Selected == d && AppState.I.ExploreRoot == d && UpBtn.IsEnabled, "Up opens the parent as the new location.");
            await OpenLocations("explore", @"D:\Nested");
            // (an hour ago the drive was scanned, with 2 MB in the folder and 3 MB beside it)
            var past = new TreeBuilder(4, 4096, false);
            int pastDrive = past.AddNode(-1, "D:", NodeFlags.Directory), pastNested = past.AddNode(pastDrive, "Nested", NodeFlags.Directory);
            past.Alloc[past.AddNode(pastNested, "inside.bin", NodeFlags.None)] = 2 << 20;
            past.Alloc[past.AddNode(pastDrive, "beside.bin", NodeFlags.None)] = 3 << 20;
            var hourAgo = DateTime.Now.AddHours(-1);
            Snapshots.Save(FileTree.Build(past, pastDrive, @"D:\"), hourAgo, true);
            ShowView("changes");
            UpdateLayout();
            CheckLocationButton(changes, changes.Locations, "Disk changes");
            for (int i = 0; i < 100 && changes.EarlierPointsForTest.Count == 0; i++) await Task.Delay(20);   // (its scans are read meanwhile)
            var before = changes.EarlierPointsForTest;
            Check(AutomationProperties.GetName(changes.Locations).EndsWith(@"D:\Nested") && AppState.I.Folder == nested &&
                before.Count == 1 && before[0].Time == hourAgo && before[0].Alloc == 2 << 20 && Find<TextBlock>(changes, text => text.Text == @"G:\") == null,
                $"Disk changes uses the nested folder in the header, and what a scan of the drive knew of it as its history ({AutomationProperties.GetName(changes.Locations)}, {AppState.I.Folder == nested}, {string.Join(", ", before.Select(point => point.Time + ": " + point.Alloc))}).");
            Snapshots.DeleteDrive(@"D:\");
            var checkDialog = Dispatcher.InvokeAsync(async () =>
            {
                for (int i = 0; i < 200 && OwnedWindows.Count == 0; i++) await Task.Delay(20);
                var dialog = OwnedWindows.Cast<Window>().SingleOrDefault();
                try
                {
                    var list = dialog == null ? null : Find<ItemsControl>(dialog, c => AutomationProperties.GetName(c) == "Chosen and recent folders");
                    var ticked = list == null ? null : Find<CheckBox>(list, b => b.IsVisible && b.DataContext is Places.Spot spot && spot.Path == @"D:\Nested");
                    Check(ticked?.IsChecked == false && Find<TextBlock>(list, t => t.Text == "Nested" && t.Parent is FrameworkElement p && Equals(p.ToolTip, @"D:\Nested")) != null &&
                        Find<TextBlock>(list, t => t.Text == "Open now") != null && !Find<Button>(dialog, b => b.IsDefault).IsEnabled,
                        "Change location marks the nested folder as open now and ticks nothing.");
                    Check(Find<Controls.SearchBox>(dialog, _ => true) == FocusManager.GetFocusedElement(dialog), "The filter takes what is typed at once.");
                    if (ticked != null)
                    {
                        ticked.IsChecked = true;
                        Check(Find<Button>(dialog, b => b.IsDefault).IsEnabled, "Ticking it allows the primary action.");
                        ticked.IsChecked = false;
                        Check(ticked.IsVisible && !Find<Button>(dialog, b => b.IsDefault).IsEnabled,
                            "Taking the only folder out leaves it listed and disables the primary action.");
                    }
                }
                finally { dialog?.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            ((Button)PageLocation.Content).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pick(((Button)PageLocation.Content).ContextMenu, "Choose drives and folders…");
            await checkDialog;
            await OpenLocations("changes", target);
            Check(AutomationProperties.GetName(changes.Locations).EndsWith(Controls.LocationButton.Label(target)) &&
                AppState.I.Folder == root && ReferenceEquals(AppState.I.Tree, tree),
                "Disk changes can switch back to the combined history using the same scan.");
            await OpenLocations("explore", target);
            Check(AppState.I.Folder == root && page.TreeList.Items.Cast<TreeRow>().Count(r => r.Node == d || r.Node == g) == 2,
                "Choosing the combined location restores both drives.");

            // Each map remembers its zoom separately. Only the explicit location command
            // in the map menu changes the scope of the list and the other pages.
            var largest = GetView<LargestFilesView>("files");
            var types = GetView<FileTypesView>("types");
            foreach (var (view, map, location) in new[] { ("files", largest.Map, largest.Locations), ("types", types.Map, types.Locations) })
            {
                ShowView(view);
                await WaitForPage(() => map.Tree == tree && map.RootForTest == root);
                map.Open(d);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(map.ZoomFolderForTest == d && map.RootForTest == root && location.Target == target &&
                    AppState.I.Folder == root && AppState.I.ExploreRoot == root && !UpBtn.IsEnabled && !ShowAll.IsVisible,
                    view + " zooms its map without changing the list, location or Explore zoom.");
                var menu = map.MenuOf(d);
                Check(AppState.I.ExploreRoot == root, view + " keeps the same location when opening the chart menu.");
                Pick(menu, "Show only this drive");
                await WaitForPage(() => map.RootForTest == d && ShowAll.IsVisible);
                Check(_current == view && location.Target == @"D:\" && AppState.I.ExploreRoot == d && UpBtn.IsEnabled &&
                    map.ZoomFolderForTest == d && map.RootForTest == d && page.TreeList.Items.Cast<TreeRow>().First() is { Node: var top, IsExpanded: true } && top == d,
                    view + " changes the shared location and opens the new tree root on request.");
                map.Open(g);
                Check(map.ZoomFolderForTest == d, view + " cannot zoom to a stale tile outside this drive.");
                ShowAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitForPage(() => map.RootForTest == root && AppState.I.ExploreRoot == root);
                Check(location.Target == target && map.ZoomFolderForTest == root && _current == view,
                    view + " restores the combined location and resets its map.");
            }
            ShowView("explore");
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);

            // A click on a drive in the list only opens and closes it, whatever chart stands beside it.
            var usual = Settings.Current.Chart;
            foreach (var kind in Charts.All.Select(chart => chart.Kind).ToList())
            {
                page.ShowChart(kind);
                page.UpdateLayout();
                var row = page.TreeList.Items.Cast<TreeRow>().First(r => r.Node == d);
                bool open = row.IsExpanded, stays = true;
                for (int click = 0; click < 2; click++)
                {
                    ClickRow((ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(page.TreeList.Items.Cast<TreeRow>().First(r => r.Node == d)));
                    await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                    var now = page.TreeList.Items.Cast<TreeRow>().ToList();
                    stays &= now.FirstOrDefault(r => r.Node == d)?.IsExpanded == (click == 0 ? !open : open) && now.Any(r => r.Node == g) && now[0].Node == root &&
                        AppState.I.Folder == root && AppState.I.ExploreRoot == root && AppState.I.Selected == d;
                }
                Check(stays, $@"With {kind} a click on D:\ opens or closes it and keeps both drives listed.");
            }
            page.ShowChart(usual);

            // Overview: the drive list replaces the header picker and leaves the shared folder alone.
            var made = HomeView.FakeDrives;
            var sets = Settings.Current.ScanSets.ToList();
            HomeView.FakeDrives = new[] { 'D', 'G' }.Select(letter => new VolumeInfo { Root = letter + @":\", Letter = letter, Label = "Drive " + letter, FileSystem = "NTFS",
                Kind = DriveKind.Fixed, IsReady = true, TotalBytes = 1L << 30, FreeBytes = 1L << 29 }).ToList();
            Settings.Current.ScanSets.Clear();
            Settings.Current.ScanSets.Add(target);
            ShowView("home");
            var home = GetView<HomeView>("home");
            home.PrepareForRender(null);
            await WaitForPage(() => home.Places.Items.Count == 4);
            foreach (string place in new[] { @"D:\", @"G:\", target, @"G:\", target })
            {
                await OpenLocations("home", place);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(_current == "home" && home.Location == place && PageLocation.Content == null && !ScopeBand.IsVisible && RefreshBtn.IsEnabled && home.LocalTarget == target &&
                    home.Map.RootForTest == (place == target ? root : place[0] == 'D' ? d : g) && AppState.I.Tree == tree && AppState.I.Folder == root && AppState.I.ExploreRoot == root,
                    $"Choosing {place} on Overview shows it on Overview and leaves the other pages where they are ({home.Location}, {_current}).");
            }
            Settings.Current.ScanSets.Clear();
            home.Map.ClickForTest(file);
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(_current == "home" && AppState.I.Tree == tree && AppState.I.ExploreRoot == root && AppState.I.Folder == root,
                "A click in the Overview map stays on the same page and leaves Explore alone.");
            home.Refresh();
            await OpenLocations("home", @"D:\");
            await OpenLocations("home", target);
            Check(home.Location == target && Settings.Current.ScanSets.SequenceEqual(new[] { target }), "Drives scanned together that were taken off the list are back on it when they are chosen.");
            await OpenLocations("home", @"D:\Nested");
            Check(_current == "explore" && AppState.I.Folder == nested, "A folder chosen on Overview opens in Explore, which lists folders.");
            // "This PC" in the path shows all drives on the page one is on, from a drive scanned alone and from a folder in it.
            var alone = new TreeBuilder(3, 4096, false);
            int c = alone.AddNode(-1, @"D:\", NodeFlags.Directory), inside = alone.AddNode(c, "Nested", NodeFlags.Directory);
            alone.Size[alone.AddNode(inside, "D-file.txt", NodeFlags.None)] = 4096;
            var single = FileTree.Build(alone, c, @"D:\");
            foreach (string view in new[] { "explore", "files", "types", "changes" })
                foreach (int from in new[] { c, inside })
                {
                    ShowView(view);
                    AppState.I.SetTree(single);
                    AppState.I.Open(from);
                    await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                    bool offered = ThisPc.IsVisible;
                    ThisPc.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitForPage(() => AppState.I.Tree == tree);
                    await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                    Check(offered && _current == view && AppState.I.Tree == tree && AppState.I.Folder == root,
                        $"This PC in the path of {view} shows all drives and stays there, from {single.GetPath(from)} ({_current}, {AppState.I.Tree?.Target}).");
                }
            HomeView.FakeDrives = made;
            Settings.Current.ScanSets.Clear();
            Settings.Current.ScanSets.AddRange(sets);
            await OpenLocations("explore", target);

            // A reveal and a chart zoom leave the chosen location alone. Only the explicit
            // folder command replaces it, and Up restores the other drives and their folds.
            page.UpdateLayout();
            var dChevron = Find<Button>(page.TreeList, b => AutomationProperties.GetName(b) == @"Expand or collapse D:\");
            if (page.TreeList.Items.Cast<TreeRow>().All(r => r.Node != nested)) dChevron?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            bool dOpen = page.TreeList.Items.Cast<TreeRow>().Any(r => r.Node == nested);
            Actions.ShowInExplore(g);
            UpdateLayout();
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var inG = page.TreeList.Items.Cast<TreeRow>().ToList();
            Check(dOpen && AppState.I.Folder == g && AppState.I.ExploreRoot == root && inG[0].Node == root &&
                inG.Any(r => r.Node == nested) && inG.Any(r => r.Node == g && r.IsExpanded) && !UpBtn.IsEnabled &&
                !ShowAll.IsVisible && page.ChartPath.IsVisible && page.Locations.Target == target,
                @"Revealing G:\ opens it in the combined tree and shows its path by the chart, leaving both drives in the header.");
            foreach (var location in new[] { ("files", GetView<LargestFilesView>("files").Locations), ("types", GetView<FileTypesView>("types").Locations), ("changes", changes.Locations) })
            {
                ShowView(location.Item1);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(location.Item2.Target == target && !ShowAll.IsVisible && !UpBtn.IsEnabled, location.Item1 + " keeps the combined location while Explore is zoomed.");
            }
            ShowView("explore");
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(page.MenuOf(root).Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Show only this folder") && i.IsEnabled),
                "The combined root offers the same location command as a drive.");
            page.MenuOf(g).Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Show only this drive")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            inG = page.TreeList.Items.Cast<TreeRow>().ToList();
            Check(AppState.I.ExploreRoot == g && inG[0].Node == g && inG[0].IsExpanded &&
                inG.All(r => tree.IsAncestorOrSelf(g, r.Node)) && UpBtn.IsEnabled && page.Locations.Target == @"G:\" && !page.ChartPath.IsVisible &&
                Find<Button>(ScopeTrail, button => button.IsVisible && Find<TextBlock>(button, t => t.Text == @"G:\") != null) != null,
                @"Show only this drive sets the path and expanded tree root to G:\.");
            ExploreScope.I.GoUp();
            ExploreScope.I.Navigate(nested);
            Check(AppState.I.ExploreRoot == g && AppState.I.Folder == g && !ExploreScope.I.CanGoUp,
                "Chart zoom stops at the chosen root and cannot jump into a different drive.");
            ShowDuplicatesFor(d);
            ShowDuplicatesFor(g);
            ShowDuplicatesFor(d);
            Check(GetView<DuplicatesView>("dupes").ScopeButton.Target == target && AppState.I.ExploreRoot == g,
                "Add to Duplicates collects both locations once and keeps the Explore root.");
            ShowView("explore");
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool told = ShowAll.IsVisible && ShowAllText.Text == string.Format(Words.Get("Show all of {0}"), Controls.LocationButton.Label(tree.Target)) &&
                ShowAll.TranslatePoint(new Point(), PaneHeader).X >= ScopeTrail.TranslatePoint(new Point(ScopeTrail.ActualWidth, 0), PaneHeader).X;
            foreach (string view in new[] { "files", "types", "changes", "home", "explore" })
            {
                ShowView(view);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                told &= ShowAll.IsVisible == (view != "home");
            }
            Check(told, "Inside a drive a button after the path offers all of the location, on each page that shows the open folder.");
            ShowAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            Check(AppState.I.Folder == root && !ShowAll.IsVisible && page.TreeList.Items.Cast<TreeRow>().First().Node == root, "It shows all of the location again, and is gone.");
            void Click(int node)
            {
                var row = page.TreeList.Items.Cast<TreeRow>().First(r => r.Node == node);
                page.TreeList.ScrollIntoView(row);
                page.TreeList.UpdateLayout();
                ClickRow((ListViewItem)page.TreeList.ItemContainerGenerator.ContainerFromItem(row));
            }
            if (page.TreeList.Items.Cast<TreeRow>().First(r => r.Node == d).IsExpanded) Click(d);
            foreach (bool open in new[] { false, true })
            {
                if (open) Click(d);
                AppState.I.Open(d);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                bool shown = page.TreeList.Items.Cast<TreeRow>().First() is { IsExpanded: true } only && only.Node == d;
                UpBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(shown && page.TreeList.Items.Cast<TreeRow>().First(r => r.Node == d).IsExpanded == open && AppState.I.Folder == root,
                    $"Back from a drive that was {(open ? "open" : "closed")} in the list, it is {(open ? "open" : "closed")} there again.");
            }
            AppState.I.Open(g);
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            UpBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var back = page.TreeList.Items.Cast<TreeRow>().ToList();
            Check(AppState.I.Folder == root && back.Count > 0 && back[0].Node == root && back.Any(r => r.Node == g) && back.Any(r => r.Node == nested),
                "Up from that drive lists both drives again, with the folder opened before still open.");
            page.TreeList.SelectedItem = back.First(r => r.Node == file);
            Check(AppState.I.Folder == root && AppState.I.Selected == file && page.TreeList.Items.Cast<TreeRow>().Any(r => r.Node == g),
                "Selecting a file keeps both drives listed.");
            if (Settings.Current.Chart != ChartKind.Treemap) Actions.ShowInExplore(file);
            else
            {
                await WaitForPage(() => !page.Treemap.BoundsForTest(file).IsEmpty);   // (laid out as it is drawn)
                var tile = page.Treemap.BoundsForTest(file);
                page.WheelAt(120, new Point(tile.X + tile.Width / 2, tile.Y + tile.Height / 2));
            }
            // Selection follows after the chart has drawn.
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var inD = page.TreeList.Items.Cast<TreeRow>().ToList();
            Check(AppState.I.Folder == d && AppState.I.Selected == file &&
                AppState.I.ExploreRoot == root && inD[0].Node == root && inD.Any(r => r.Node == g) &&
                page.Locations.Target == target && page.ChartPath.IsVisible && (page.TreeList.SelectedItem as TreeRow)?.Node == file,
                @"Zooming to D:\ keeps both drives in the tree and leaves the shared location alone.");
            BackBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(AppState.I.Folder == root && page.TreeList.Items.Cast<TreeRow>().Any(r => r.Node == g),
                "Back returns to both drives.");

            string first = Directory.CreateDirectory(Path.Combine(scratch, "First")).FullName;
            string next = Directory.CreateDirectory(Path.Combine(scratch, "Next")).FullName;
            string last = Directory.CreateDirectory(Path.Combine(scratch, "Last")).FullName;
            var scanning = StartScanAsync(first, ScanMethod.Enumerate);
            await OpenLocations("explore", @"G:\");
            bool switched = ViewHost.Content == page && AppState.I.Folder == g;
            await scanning;
            Check(switched && ViewHost.Content == page && AppState.I.Tree == tree && AppState.I.Folder == g,
                "Opening existing results leaves the live preview and its completion keeps the chosen drive open.");
            var again = StartScanAsync(first, ScanMethod.Enumerate, forceFull: true);
            var second = OpenLocations("explore", next);
            var latest = OpenLocations("explore", last);
            await Task.WhenAll(again, second, latest);
            for (int i = 0; i < 300 && _scansBehind.Count > 0; i++) await Task.Delay(10);
            Check(ViewHost.Content == page && AppState.I.Tree?.Target == last && !AppState.I.IsScanning && AppState.I.Trees.ContainsKey(first),
                "Two rapid switches away from a running scan finish on the last requested location, and that scan goes on.");
            again = StartScanAsync(first, ScanMethod.Enumerate, forceFull: true);
            var chosen = OpenExplorerFolder(next);
            await Task.WhenAll(again, chosen);
            for (int i = 0; i < 300 && _scansBehind.Count > 0; i++) await Task.Delay(10);
            Check(ViewHost.Content == page && AppState.I.Tree.GetPath(AppState.I.Folder) == next && AppState.I.Trees.ContainsKey(first),
                "A folder chosen in File Explorer while another scan is at work is shown, and that scan goes on.");
            await OpenLocations("explore", last);
            await CheckPlaces(first, next, Check);
            string absent = Path.Combine(scratch, "Unavailable");
            await StartScanAsync(absent, ScanMethod.Enumerate);
            Check(!AppState.I.IsScanning && AppState.I.Tree.Target == last && ScanError.IsVisible &&
                ScanErrorText.Text.Contains(absent) && OwnedWindows.Count == 0,
                "A failed scan keeps the previous results and names the unavailable folder in the window.");
            DismissScanError_Click(this, null);
            await StartScanAsync(ScanSet.Canonical(new[] { first, next }), ScanMethod.Enumerate);
            await OpenLocations("explore", next);
            await RescanAsync(full: true);
            Check(AppState.I.Tree.Target == next && AppState.I.ExploreRoot == AppState.I.Tree.Root,
                "Refreshing a selected part of a combined scan reads only the selected folder.");
            var found = SearchFor("refresh-toolbar");
            string added = Path.Combine(next, "refresh-toolbar.txt");
            File.WriteAllText(added, "New since the previous scan");
            Check(RefreshBtn.IsEnabled, "Refresh is available while Explore shows what a search found.");
            RefreshBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 400 && (AppState.I.IsScanning || _refreshing || AppState.I.Tree.FindByPath(added) < 0); i++)
                await Task.Delay(20);
            Check(_current == "explore" && page.Searching && AppState.I.Tree.FindByPath(added) >= 0 && await WaitForPage(() => found.TotalForTest == 1),
                "Refresh updates the scan, keeps the search open and lists what is new.");
            SearchFor("");
            File.Delete(added);
            await StartScanAsync(ScanSet.Canonical(new[] { next, absent }), ScanMethod.Enumerate);
            Check(AppState.I.Tree.MissingParts.Length == 1 && AppState.I.Tree.GetPath(AppState.I.ExploreRoot) == next &&
                page.TreeList.Items.Count == 1,
                "A combined scan with only one available location opens directly on that location.");
            ShowView("commander");
            var files = GetView<CommanderView>("commander");
            var panel = files.PanelsForTest[0];
            panel.Open(next);
            await files.Settled();
            panel.ChoosePlace();
            string NameOf(MenuItem item) => item.Header as string ?? (item.Header as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
            MenuItem[] places = null;
            bool listed = await WaitForPage(() => (places = panel.Place.ContextMenu.Items.OfType<MenuItem>().ToArray()).Any(item => NameOf(item) == "This PC"));
            string offers = string.Join(", ", places.Select(NameOf));
            panel.Place.ContextMenu.IsOpen = false;
            if (listed) places.First(item => NameOf(item) == "This PC").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await files.Settled();
            Check(listed && panel.Folder == null && NameOf(places.Last()) == "Enter a path…" && !offers.Contains("Choose"),
                "The locations of a panel in File manager open This PC in it and end with a path to enter, with no window to choose a folder in: " + offers);
            report.Add(report.Any(line => line.StartsWith("FAIL")) ? "LOCATION SWITCH FAILED" : "LOCATION SWITCH PASSED");
            return string.Join(Environment.NewLine, report);
        }
    }
}
