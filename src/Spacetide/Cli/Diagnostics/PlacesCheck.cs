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
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The window that chooses drives and folders (Places), used the way a person does: part of --location-test.
    public partial class MainWindow
    {
        /// <summary>The window while a check has it open.</summary>
        sealed class OpenPlaces
        {
            internal Window Window;
            internal PickFrame Frame;
            internal ListView Tree, Folders, Drives;
            internal IInputElement Focused => FocusManager.GetFocusedElement(Window);
            internal string Status => Find<PickFoot>(Window, _ => true).Text;

            internal static ListView ListOf(Window window, string name) => Find<ListView>(window, list => AutomationProperties.GetName(list) == name);
            internal IEnumerable<Places.Spot> Rows(ListView list) => list.Items.Cast<Places.Spot>();
            internal Places.Spot Row(ListView list, string path) => Rows(list).FirstOrDefault(spot => spot.Path == path);
            internal CheckBox Box(ListView list, string path)
            {
                list.ScrollIntoView(Row(list, path));
                list.UpdateLayout();
                return Find<CheckBox>(list, box => box.DataContext is Places.Spot spot && spot.Path == path);
            }

            internal async Task Until(Func<bool> done)
            {
                for (int i = 0; i < 250 && !done(); i++) await Task.Delay(20);
                await Dispatcher.CurrentDispatcher.InvokeAsync(Window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            }

            /// <summary>Types words, and waits until everything was looked through.</summary>
            internal async Task Type(string words)
            {
                Frame.Search.Text = words;
                await Task.Delay(400);
                await Until(() => Loading.GetPending(Window) == 0);
            }

            internal void Press(UIElement on, Key key)
            {
                key = Reading.Along(key);
                foreach (var stage in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                {
                    var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), Environment.TickCount, key) { RoutedEvent = stage };
                    on.RaiseEvent(press);
                    if (press.Handled) return;
                }
            }

            internal void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            internal bool Says(string text) => Find<TextBlock>(Window, line => line.IsVisible && line.Text.Contains(text)) != null;
        }

        /// <summary>Opens the window, takes the steps in it and closes it; what it was closed with.</summary>
        async Task<string> InPlaces(string initial, LocationUse use, List<VolumeInfo> drives, Func<OpenPlaces, Task> steps, Func<string, bool> canOpen = null, Task<List<VolumeInfo>> read = null)
        {
            var stepping = Dispatcher.InvokeAsync(async () =>
            {
                var window = OwnedWindows.Cast<Window>().Single();
                try
                {
                    var open = new OpenPlaces
                    {
                        Window = window, Frame = Find<PickFrame>(window, _ => true), Drives = OpenPlaces.ListOf(window, "Drives"),
                        Folders = OpenPlaces.ListOf(window, "Chosen and recent folders"), Tree = OpenPlaces.ListOf(window, "Folders inside")
                    };
                    await open.Until(() => Loading.GetPending(window) == 0);
                    await steps(open);
                }
                finally { if (window.IsVisible) window.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            string chosen = ScanSetDialog.Ask(this, initial, use, drives, canOpen, read);
            await stepping;
            return chosen;
        }

        async Task CheckPlaces(string first, string next, Action<bool, string> check)
        {
            var drives = new List<VolumeInfo> { new VolumeInfo { Root = @"T:\", Letter = 'T', Label = "Test" } };
            string missing = Path.Combine(first, "Missing");
            string chosen = await InPlaces(null, LocationUse.Browse, drives, async places =>
            {
                var search = places.Frame.Search;
                check(!places.Frame.Done.IsEnabled && !places.Frame.Clear.IsVisible && places.Box(places.Drives, @"T:\") != null, "One available drive has a direct choice, and nothing chosen cannot be applied.");
                check(Find<TextBox>(places.Window, box => box.IsVisible && box != search) == null && places.Focused == search, "One box, the search, takes what is typed at once.");
                var bar = Find<RowBar>(places.Drives, _ => true);
                var mark = places.Box(places.Drives, @"T:\");
                double start = bar.TranslatePoint(new Point(bar.Start, 0), places.Drives).X, boxEnd = mark.TranslatePoint(new Point(mark.ActualWidth, 0), places.Drives).X;
                var name = Find<GridViewColumnHeader>(places.Drives, head => head.Column == ((GridView)places.Drives.View).Columns[1]);
                double column = name.TranslatePoint(new Point(), places.Drives).X;
                check(start >= boxEnd && Math.Abs(start - column) <= 2, $"A row's bar begins where the column after the check boxes does, none of it behind a box (bar {start:0.#}, column {column:0.#}, box to {boxEnd:0.#}).");
                int listed = places.Folders.Items.Count;
                await places.Type("Photos");
                places.Press(search, Key.Enter);
                await Task.Delay(200);
                check(!places.Frame.Done.IsEnabled && places.Folders.Items.Count == listed && places.Rows(places.Tree).All(spot => spot.Path.StartsWith(@"T:\")),
                    "A typed word is looked for and never becomes a path.");
                search.Text = first + "; " + missing;
                await places.Until(() => places.Says("Press Enter to choose this folder."));
                check(places.Says("Press Enter to choose this folder.") && !places.Frame.Done.IsEnabled, "Of a whole path the window says that Enter takes it.");
                places.Press(search, Key.Enter);
                await places.Until(() => places.Frame.Done.IsEnabled);
                check(places.Says("There is no folder " + missing) && places.Row(places.Folders, first)?.Marked == true && places.Row(places.Folders, missing) == null && search.Text == "",
                    "Of two typed paths the one that is there is ticked, and the other is named and changes nothing.");
                search.Text = missing;
                places.Press(search, Key.Enter);
                await places.Until(() => !places.Says("Press Enter to choose this folder."));
                check(places.Says("There is no folder " + missing) && !places.Says("Press Enter to choose this folder.") && search.Text == missing, "A typed path that is not there is named, and stays to be put right.");
                search.Clear();
                await places.Until(() => Loading.GetPending(places.Window) == 0);
                check(!places.Says("There is no folder"), "Nothing is said about it any more once the box says something else.");
                places.Frame.Paste(null, missing);
                await places.Until(() => Loading.GetPending(places.Window) == 0);
                check(places.Row(places.Folders, first)?.Marked == true && places.Frame.Total.StartsWith(ScanSet.ShortName(first)), "A pasted path that is not there keeps the choice as it was.");
                places.Frame.Paste(null, "\"" + next + "\"\r\n" + first);
                await places.Until(() => places.Frame.Total.StartsWith("2 folders"));
                check(places.Row(places.Folders, next)?.Marked == true && !places.Says("There is no folder"), "Several pasted paths are all ticked.");
                places.Click(places.Frame.Done);
                await places.Until(() => !places.Window.IsVisible);
            });
            check(chosen == ScanSet.Canonical(new[] { first, next }), "The button takes both pasted folders.");

            drives.Add(new VolumeInfo { Root = @"U:\", Letter = 'U', Label = "Second" });
            await InPlaces(@"T:", LocationUse.Compare, drives, places =>
            {
                double height = places.Window.ActualHeight, y = places.Frame.Done.TranslatePoint(new Point(), places.Window).Y;
                foreach (bool add in new[] { true, false })
                {
                    places.Box(places.Drives, @"U:\").IsChecked = add;
                    places.Window.UpdateLayout();
                    check(places.Says("Hard links") == add && places.Window.ActualHeight == height && places.Frame.Done.TranslatePoint(new Point(), places.Window).Y == y,
                        "The hard-link note " + (add ? "appears" : "disappears") + " without moving the button or resizing the window.");
                }
                return Task.CompletedTask;
            });

            chosen = await InPlaces(@"T:\|U:\", LocationUse.Browse, drives, async places =>
            {
                var pc = places.Box(places.Drives, null);
                check(AutomationProperties.GetName(pc) == "This PC" && pc.IsChecked == true && places.Box(places.Drives, @"T:\").IsChecked == true && places.Box(places.Drives, @"U:\").IsChecked == true,
                    "This PC is ticked when all available drives were selected.");
                check(places.Folders.Items.Count == 0 || places.Rows(places.Folders).All(spot => !ScanSet.IsDriveRoot(spot.Path)), "Chosen drives are not listed among the folders.");
                places.Box(places.Drives, @"U:\").IsChecked = false;
                check(pc.IsChecked == null, "With one drive taken out, This PC is ticked in part.");
                places.Click(places.Frame.Done);
                await places.Until(() => !places.Window.IsVisible);
            }, _ => true);
            check(chosen == @"T:\", "Switching from This PC to one drive returns only that drive.");

            string[] folders = new[] { @"T:\A", @"T:\A\Projects", @"T:\B\Projects" }.Concat(Enumerable.Range(1, 60).Select(i => $@"U:\Folder {i:D2}")).ToArray();
            chosen = await InPlaces(string.Join("|", folders), LocationUse.Browse, drives, async places =>
            {
                var list = places.Folders;
                bool text(string value) => Find<TextBlock>(list, line => line.IsVisible && line.Text == value) != null;
                check(places.Row(list, @"T:\A\Projects") == null && text("Projects") && Find<PathText>(list, line => line.IsVisible && line.Path == @"T:\B") != null && places.Frame.Total == "62 folders", "A folder inside a chosen one is part of it, and each folder shows where it is.");
                var scroll = Find<ScrollViewer>(list, _ => true);
                check(scroll.ScrollableHeight > 0 && list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) == null, "Long folder lists scroll and only create rows near the viewport.");
                places.Box(list, folders.Last()).IsChecked = false;
                check(places.Box(list, folders.Last())?.IsChecked == false && places.Box(list, folders[folders.Length - 2])?.IsChecked == true && scroll.VerticalOffset > 0,
                    "Taking the last folder out leaves it there to be chosen again, and the list where it was.");
                places.Click(places.Frame.Done);
                await places.Until(() => !places.Window.IsVisible);
            }, _ => true);
            check(chosen == ScanSet.Canonical(folders.Take(folders.Length - 1)), "Applying returns exactly the remaining folders.");

            // The drives come while the window is open, or were there first: a drive is never taken for a folder.
            foreach (bool late in new[] { true, false })
            {
                var pending = new TaskCompletionSource<List<VolumeInfo>>();
                if (!late) pending.SetResult(drives);
                chosen = await InPlaces(@"T:\|U:\Docs", LocationUse.Recover, new List<VolumeInfo>(), async places =>
                {
                    bool apart() => places.Rows(places.Folders).All(spot => !ScanSet.IsDriveRoot(spot.Path)) && places.Row(places.Folders, @"U:\Docs") != null && places.Row(places.Drives, @"T:\")?.Marked == true;
                    if (late)
                    {
                        check(apart() && !places.Frame.Done.IsEnabled && places.Frame.Clear.IsVisible, "Before the drives are read a chosen drive stands among the drives, and the button waits.");
                        places.Frame.Paste(null, first);
                        await places.Until(() => places.Row(places.Folders, first) != null);
                        pending.SetResult(drives);
                        await places.Until(() => places.Frame.Done.IsEnabled);
                    }
                    check(apart() && places.Frame.Done.IsEnabled && places.Row(places.Drives, @"T:\").Name == "Test (T:)" && (places.Row(places.Folders, first)?.Marked == true) == late,
                        late ? "When the drives arrive they are named, and what was chosen meanwhile stays." : "With the drives read first no drive is among the folders either.");
                    if (!late)
                    {
                        places.Click(places.Frame.Clear);
                        check(!places.Frame.Done.IsEnabled && !places.Frame.Clear.IsVisible && places.Rows(places.Drives).Concat(places.Rows(places.Folders)).All(spot => spot.Marked == false) && places.Focused == places.Frame.Search,
                            "Clear takes everything out at once, and the keyboard is in the search again.");
                        return;
                    }
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                }, _ => true, pending.Task);
                check(late ? chosen == ScanSet.Canonical(new[] { @"T:\", @"U:\Docs", first }) : chosen == null, late ? "The button returns what was chosen before and after the drives came." : "Closing the window chooses nothing.");
            }
            await InPlaces(@"V:\", LocationUse.Browse, drives, places =>
            {
                check(places.Row(places.Drives, @"V:\") is { Marked: true, Beside: "Not connected" } && places.Row(places.Folders, @"V:\") == null, "A chosen drive that is not there says so among the drives.");
                return Task.CompletedTask;
            });
            // the drives while the window is open: one that is slow to wake, one that is plugged in, one that is taken out
            var (made, later) = (HomeView.FakeDrives, new TaskCompletionSource<VolumeInfo>());
            VolumeInfo Usb(char letter, string name) => new VolumeInfo { Root = letter + @":\", Letter = letter, Label = name, IsReady = true, TotalBytes = 64L << 30, FreeBytes = 9L << 30 };
            HomeView.FakeDrives = drives.ToList();
            DriveWatch.SlowForTest = new Dictionary<string, TaskCompletionSource<VolumeInfo>> { [@"W:\"] = later };
            try
            {
                chosen = await InPlaces(null, LocationUse.Scan, HomeView.FakeDrives, async places =>
                {
                    check(places.Row(places.Drives, @"W:\") is { Beside: "Reading the drive…", Marked: false, Size: "" }, "A drive that is still to answer is listed and says so.");
                    places.Box(places.Drives, null).IsChecked = true;
                    check(places.Rows(places.Drives).All(spot => spot.Marked == true) && places.Frame.Done.IsEnabled, "This PC takes it in.");
                    HomeView.FakeDrives.Add(Usb('W', "Stick"));
                    DriveWatch.SlowForTest = null;
                    later.SetResult(HomeView.FakeDrives.Last());
                    await places.Until(() => places.Row(places.Drives, @"W:\").Beside == null);
                    check(places.Row(places.Drives, @"W:\") is { Name: "Stick (W:)", Marked: true, Size: not "" } && places.Row(places.Drives, null).Marked == true, "It has its name and its free space once it answers.");
                    HomeView.FakeDrives.Add(Usb('X', "Card"));
                    DriveWatch.Tell();
                    await places.Until(() => places.Row(places.Drives, @"X:\") != null);
                    check(places.Rows(places.Drives).All(spot => spot.Marked == true) && places.Row(places.Drives, @"X:\")?.Name == "Card (X:)", "One that is plugged in comes and belongs to This PC.");
                    HomeView.FakeDrives.RemoveAll(drive => drive.Letter == 'W');
                    DriveWatch.Tell();
                    await places.Until(() => places.Row(places.Drives, @"W:\") == null);
                    check(places.Row(places.Drives, @"W:\") == null && places.Row(places.Drives, null).Marked == true, "One that is taken out goes.");
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                }, _ => true);
                check(chosen == ScanSet.Canonical(new[] { @"T:\", @"U:\", @"X:\" }), "The button takes the drives that are there: " + chosen);
                var linux = HomeView.FakeDistros;
                try
                {
                    HomeView.FakeDistros = new List<WslDistro>();
                    await InPlaces(@"T:\", LocationUse.Scan, HomeView.FakeDrives, async places =>
                    {
                        var refresh = Find<Button>(places.Window, b => b.Name == "RefreshDrives");
                        var distro = new WslDistro { Name = "Test-Linux", Version = 2 };
                        HomeView.FakeDistros.Add(distro);
                        HomeView.FakeDrives.Add(Usb('H', "Cloud"));
                        places.Click(refresh);
                        await places.Until(() => places.Row(places.Drives, distro.Root) != null && refresh.IsEnabled);
                        check(places.Row(places.Drives, @"H:\")?.Name == "Cloud (H:)" && places.Row(places.Drives, @"T:\")?.Marked == true,
                            "Refresh finds a new drive without a device notification and keeps the selection.");
                        places.Box(places.Drives, null).IsChecked = true;
                        check(places.Row(places.Drives, distro.Root) is { Category: "Linux (WSL)", Marked: false } && places.Row(places.Drives, @"H:\")?.Marked == true,
                            "Linux has its own group and selecting This PC leaves Linux out.");
                        HomeView.FakeDistros.Clear();
                        HomeView.FakeDrives.RemoveAll(d => d.Letter == 'H');
                        places.Press(places.Frame.Search, Key.F5);
                        await places.Until(() => places.Row(places.Drives, distro.Root) == null && refresh.IsEnabled);
                        check(places.Row(places.Drives, distro.Root) == null && places.Row(places.Drives, @"H:\") == null, "F5 updates both lists while choosing locations.");
                    }, _ => true);
                }
                finally { HomeView.FakeDistros = linux; }
            }
            finally { (HomeView.FakeDrives, DriveWatch.SlowForTest) = (made, null); }
            await InPlaces(@"V:\", LocationUse.Drives, drives, places =>
            {
                check(!places.Frame.Done.IsEnabled && !places.Frame.Search.IsVisible, "A disconnected drive cannot remain selected in the drive-only filter.");
                bool onRow() => places.Focused is ListViewItem { DataContext: Places.Spot spot } && spot == places.Drives.SelectedItem;
                bool begins = onRow();
                places.Press((UIElement)places.Focused, Key.Space);
                bool ticked = places.Frame.Done.IsEnabled;
                places.Click(places.Frame.Clear);
                check(begins && ticked && onRow() && !places.Frame.Done.IsEnabled, "Without a search the keyboard is in the list of drives, also after Clear.");
                return Task.CompletedTask;
            });
            await CheckPlacesSearch(drives, Path.GetDirectoryName(first), check);
        }

        // What a search finds, in a scan and where there is none, with the keyboard.
        async Task CheckPlacesSearch(List<VolumeInfo> drives, string scratch, Action<bool, string> check)
        {
            string deep = Path.Combine(scratch, "Deep"), wanted = Path.Combine(deep, @"One\Two\Three\Four\Harvest 2019"), other = Path.Combine(deep, @"One\Harvest plans"), plain = Path.Combine(scratch, "Unscanned");
            foreach (string folder in new[] { wanted, other, Path.Combine(deep, "Winter"), Path.Combine(plain, @"A\B\C\D\Harvest 2020") }) Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(wanted, "Apples.txt"), "Apples");
            File.WriteAllText(Path.Combine(deep, "Beside.txt"), "Beside");
            RememberToolScan(await Task.Run(() => ScanEngine.Scan(Settings.Current.ScanOptionsFor(deep), new ScanProgress(), default)), save: false);
            string root = Path.GetPathRoot(scratch);
            drives = drives.Concat(new[] { new VolumeInfo { Root = root, Letter = root[0], Label = "Scratch" } }).ToList();
            var made = HomeView.FakeDrives;
            HomeView.FakeDrives = drives;   // (the drives themselves are not gone through)
            try
            {
                string chosen = await InPlaces(null, LocationUse.Scan, drives, async places =>
                {
                    var search = places.Frame.Search;
                    check(Magnifies(search) && HintOf(search) == "Search This PC", "The box is a search and names the place it looks through (" + HintOf(search) + ").");
                    await places.Type("harv 2019");
                    check(places.Rows(places.Tree).Select(spot => spot.Path).SequenceEqual(new[] { wanted }) && places.Row(places.Drives, null) == places.Drives.SelectedItem,
                        "The search finds a folder five levels deep in a scan, in the whole PC.");
                    await places.Type("harvest");
                    check(places.Rows(places.Tree).Count() == 2 && places.Status == "2 matching folders" && places.Row(places.Tree, wanted) is { Files: "1", Where: not "" } found && found.Line.Parts.Any(part => part.Mark > 0 && part.Text == "Harvest"),
                        "What is found shows its size, its files and where it is, with the letters found marked.");
                    places.Press(search, Key.Down);
                    check(places.Focused is ListViewItem && places.Tree.SelectedIndex == 0, "Down goes from the search into the list.");
                    places.Tree.SelectedItem = places.Row(places.Tree, wanted);
                    places.Press((UIElement)places.Tree.ItemContainerGenerator.ContainerFromItem(places.Tree.SelectedItem), Key.Space);
                    check(places.Row(places.Tree, wanted).Marked == true && places.Frame.Total.StartsWith("Harvest 2019, "), "Space ticks the folder.");
                    await places.Type("winter");
                    check(places.Row(places.Tree, wanted) == null && places.Rows(places.Tree).Count() == 1 && places.Frame.Done.IsEnabled, "Another word lists others, and the tick stays.");
                    await places.Type("no such folder here");
                    check(places.Tree.Items.Count == 0 && places.Says("No matching folders."), "Words that find nothing say so.");
                    places.Press(places.Tree, Key.Escape);
                    await places.Until(() => places.Tree.SelectedItem is Places.Spot { Marked: true });
                    check(places.Window.IsVisible && search.Text == "" && places.Focused == search, "Esc clears the search and leaves the window open.");
                    check(places.Row(places.Tree, wanted) == places.Tree.SelectedItem && places.Row(places.Tree, Path.GetDirectoryName(wanted)) is { Opened: true, Marked: null },
                        "Without words the folders are back, open down to what was ticked.");
                    places.Press(places.Tree, Key.Escape);
                    await places.Until(() => !places.Window.IsVisible);
                    check(!places.Window.IsVisible, "Esc then closes the window.");
                });
                check(chosen == null, "Esc chooses nothing.");

                chosen = await InPlaces(deep, LocationUse.Recover, drives, async places =>
                {
                    var shortcut = places.Row(places.Folders, deep);
                    places.Folders.SelectedItem = shortcut;
                    places.Box(places.Drives, root).IsChecked = true;
                    places.Window.UpdateLayout();
                    check(places.Box(places.Folders, deep) is { IsVisible: false } && places.Says("Included in " + root) &&
                        places.Box(places.Tree, deep) is { IsVisible: true, IsChecked: true, IsEnabled: true },
                        "Recover labels a recent folder included by its drive and offers exclusions only in the folder tree.");
                    places.Press(places.Folders, Key.Space);
                    check(places.Row(places.Drives, root).Marked == true && places.Frame.Done.IsEnabled,
                        "Space on the included shortcut keeps the whole drive selected.");
                    places.Box(places.Drives, root).IsChecked = false;
                    check(places.Box(places.Folders, deep) is { IsVisible: true, IsChecked: false } && !places.Says("Included in " + root),
                        "Clearing the drive makes the folder an independent choice again.");
                    places.Box(places.Drives, root).IsChecked = true;
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                });
                check(chosen == root, "Recover returns the drive alone when it includes a recent folder.");

                string destination = Path.Combine(deep, "Winter");
                chosen = await InPlaces(deep, LocationUse.Folder, drives, async places =>
                {
                    await places.Until(() => places.Row(places.Tree, destination) != null);
                    check(places.Frame.Total == deep && places.Box(places.Drives, null) is { IsVisible: false } &&
                        places.Row(places.Tree, destination).Marked == false && !places.Says("Everything in it is included."),
                        "Browse starts at one exact folder. This PC and descendants are not destinations.");
                    places.Box(places.Tree, destination).IsChecked = true;
                    check(places.Row(places.Folders, deep).Marked == false && places.Frame.Total == destination, "A new folder replaces the old one and shows its full path.");
                    places.Folders.SelectedItem = null;
                    places.Folders.SelectedItem = places.Row(places.Folders, deep);
                    check(places.Frame.Total == deep && places.Row(places.Tree, destination).Marked == false, "Clicking a recent folder selects just that folder.");
                    places.Tree.SelectedItem = places.Row(places.Tree, destination);
                    places.Frame.Paste(null, deep + ";" + plain);
                    await places.Until(() => Loading.GetPending(places.Window) == 0);
                    check(places.Frame.Total == destination && places.Says("Choose a folder or enter"), "Pasting several folders cannot silently replace a destination.");
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                });
                check(chosen == destination && Settings.Current.RecentFolders.FirstOrDefault() == destination, "Browse returns and remembers one confirmed destination.");

                chosen = await InPlaces(null, LocationUse.FindFiles, drives, async places =>
                {
                    await places.Until(() => places.Row(places.Folders, destination) != null);
                    check(places.Row(places.Folders, destination)?.Marked == false, "A recent destination is offered again without selecting it.");
                    places.Frame.Paste(null, other);
                    await places.Until(() => places.Row(places.Folders, other)?.Marked == true);
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                });
                check(chosen == other && Settings.Current.RecentFolders.FirstOrDefault() == other, "Use locations remembers a folder without needing a scan.");
                await InPlaces(plain, LocationUse.Folder, drives, async places =>
                {
                    await places.Until(() => places.Row(places.Folders, other) != null);
                    check(places.Row(places.Folders, other)?.Marked == false, "The next Browse offers the folder just chosen in Add.");
                });
                check(Settings.Current.RecentFolders.FirstOrDefault() == other, "Cancel leaves recent folders in order.");

                chosen = await InPlaces(deep, LocationUse.Scan, drives, async places =>
                {
                    string one = Path.Combine(deep, "One"), winter = Path.Combine(deep, "Winter");
                    check(places.Folders.SelectedItem == places.Row(places.Folders, deep), "A scanned folder is looked into where its sizes are known, not in its drive.");
                    await places.Until(() => places.Row(places.Tree, one) != null);
                    check(((GridView)places.Tree.View).Columns.Count(column => column.Header is string said && said.EndsWith(HeaderSort.Down)) == 1, "The heading a scanned folder is sorted by has its arrow.");
                    check(places.Box(places.Tree, one) is { IsChecked: true, IsEnabled: true } && places.Says("Everything in it is included."), "Inside a chosen folder everything is ticked, and can be left out.");
                    places.Tree.SelectedItem = places.Row(places.Tree, one);
                    var row = (UIElement)places.Tree.ItemContainerGenerator.ContainerFromItem(places.Tree.SelectedItem);
                    places.Press(row, Key.Right);
                    await places.Until(() => places.Row(places.Tree, other) != null);
                    check(places.Row(places.Tree, one).Opened, "The arrow toward the children opens a folder.");
                    places.Box(places.Tree, other).IsChecked = false;
                    await places.Until(() => places.Row(places.Tree, other).Marked == false);
                    check(places.Row(places.Tree, winter).Marked == true && places.Row(places.Tree, one).Marked == null && places.Row(places.Tree, Path.Combine(one, "Two")).Marked == true &&
                        places.Row(places.Folders, deep).Marked == null && places.Says("Files directly in " + deep + " are left out."), "One folder left out leaves the others chosen, and says what goes with it.");
                    places.Press((UIElement)places.Tree.ItemContainerGenerator.ContainerFromItem(places.Row(places.Tree, one)), Key.Left);
                    await places.Until(() => places.Row(places.Tree, other) == null);
                    check(!places.Row(places.Tree, one).Opened, "The opposite arrow closes it.");
                    places.Click(places.Frame.Done);
                    await places.Until(() => !places.Window.IsVisible);
                });
                check(chosen == ScanSet.Canonical(new[] { Path.Combine(deep, @"One\Two"), Path.Combine(deep, "Winter") }), "The button takes the folders that are left.");

                await InPlaces(plain, LocationUse.FindFiles, drives, async places =>
                {
                    string found = Path.Combine(plain, @"A\B\C\D\Harvest 2020");
                    places.Folders.SelectedItem = places.Row(places.Folders, plain);
                    await places.Type("harvest");
                    check(places.Tree.Items.Count >= 2, "Typing looks in the whole PC, wherever the window was.");
                    places.Folders.SelectedItem = places.Row(places.Folders, plain);
                    await places.Until(() => places.Row(places.Tree, found) != null);
                    await places.Until(() => Loading.GetPending(places.Window) == 0);
                    check(places.Rows(places.Tree).Select(spot => spot.Path).SequenceEqual(new[] { found }) && places.Status == "1 matching folder", "A place picked on the left narrows it, and without a scan its folders are gone through.");
                    string many = Path.Combine(plain, @"A\B\Long"), middle = Path.Combine(many, "Folder 40");
                    for (int i = 10; i < 70; i++) Directory.CreateDirectory(Path.Combine(many, "Folder " + i));
                    places.Frame.Paste(null, middle);
                    await places.Until(() => (places.Tree.SelectedItem as Places.Spot)?.Path == middle);
                    var scroll = GridColumns.ScrollOf(places.Tree);
                    double y = places.Tree.ItemContainerGenerator.ContainerFromItem(places.Tree.SelectedItem) is ListViewItem row ? row.TranslatePoint(new Point(), scroll).Y : -1;
                    double top = Find<ScrollContentPresenter>(scroll, part => part.Content is ItemsPresenter)?.TranslatePoint(new Point(), scroll).Y ?? -1;
                    check(scroll.VerticalOffset > 0 && top > 0 && Math.Abs(y - top) < 1.5, $"A pasted folder comes to the top of the list ({y:0.#}, the first row is at {top:0.#}).");
                    var heading = Find<GridViewColumnHeader>(places.Tree, header => header.Column?.Header is string said && said.StartsWith("Name"));
                    heading.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, heading));
                    await places.Until(() => scroll.VerticalOffset == 0);
                    check(scroll.VerticalOffset == 0 && places.Rows(places.Tree).Any(spot => spot.Path == middle && spot.Marked == true), "Sorting by a heading goes to the first of that order.");
                });
                await CheckPicker(plain, check);
                await CheckSavedSearch(drives, scratch, check);
            }
            finally { HomeView.FakeDrives = made; }
        }

        // A search has a magnifier, a filter a funnel.
        static bool Magnifies(SearchBox box) => ((System.Windows.Shapes.Path)box.Template.FindName("Sign", box)).Data == box.FindResource("IcSearch");
        static string HintOf(SearchBox box) => ((string)box.Tag).Split('|')[0];

        // A folder only a saved scan has: both windows open that scan, and do not go through the disk for what they look for. What
        // was made on the disk since shows which of the two was read.
        async Task CheckSavedSearch(List<VolumeInfo> drives, string scratch, Action<bool, string> check)
        {
            string kept = Path.Combine(scratch, "Saved"), barn = Path.Combine(kept, @"Fields\Barn 2018");
            Directory.CreateDirectory(barn);
            File.WriteAllText(Path.Combine(barn, "Hay.txt"), "Hay");
            var state = AppState.I;
            string data = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var (disabled, method, reopen, journal) = (Settings.Disabled, Settings.Current.ScanWith, Settings.Current.ReopenLastScan, Settings.Current.JournalRefresh);
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "saved-data"));
            Settings.Current.ScanWith = ScanMethod.Enumerate;
            Settings.Current.ReopenLastScan = true;
            Settings.Current.JournalRefresh = false;   // (else what is new since comes in behind it)
            Settings.Disabled = false;
            try
            {
                await Task.Run(() => ScanCache.Save(ScanEngine.Scan(Settings.Current.ScanOptionsFor(kept), new ScanProgress(), default)));
                Directory.CreateDirectory(Path.Combine(kept, @"Fields\Barn 2021"));
                bool Held() => PlaceFinder.Held(kept).Tree?.FromCache == true;
                void Drop() { foreach (string key in state.Trees.Keys.Where(key => ScanSet.Contains(kept, key)).ToArray()) state.Trees.Remove(key); }
                check(!Held() && PlaceFinder.Held(kept).Tree == null, "Only a saved scan has the folder.");

                await InPlaces(kept, LocationUse.FindFiles, drives, async places =>
                {
                    await places.Until(() => places.Row(places.Tree, Path.Combine(kept, "Fields")) != null);
                    check(Held() && places.Row(places.Tree, Path.Combine(kept, "Fields")) is { Size: not "" } && places.Status.StartsWith("Scanned "),
                        "Looking into a folder opens its saved scan, so its sizes are known (" + places.Status + ").");
                });
                Drop();

                // (as the panels of Commander do that come back together)
                if (Application.Current.MainWindow is MainWindow window)
                {
                    string nowhere = Path.Combine(scratch, "In no saved scan");
                    var asked = await Task.WhenAll(new[] { nowhere, kept, barn, nowhere, barn }.Select(window.HoldSaved));
                    check(asked.SequenceEqual(new[] { false, true, true, false, true }) && Held(), "Several that ask for saved scans at once all get their answer (" + string.Join(", ", asked) + ").");
                    Drop();
                }
                await InPlaces(kept, LocationUse.FindFiles, drives, async places =>
                {
                    Drop();
                    places.Frame.Search.Text = "barn";
                    places.Folders.SelectedItem = places.Row(places.Folders, kept);
                    await places.Until(() => places.Tree.Items.Count > 0 && Loading.GetPending(places.Window) == 0);
                    check(places.Rows(places.Tree).Select(spot => spot.Path).SequenceEqual(new[] { barn }) && places.Status.StartsWith("1 matching folder. Using scan from "),
                        "A search opens the saved scan instead of going through the disk, and says from when it is (" + places.Status + ").");
                    await places.Type("nothing like it");
                    check(places.Tree.Items.Count == 0 && places.Status.StartsWith("Using scan from "), "It says so too when nothing is found (" + places.Status + ").");
                });
                Drop();
                Settings.Current.JournalRefresh = true;
                await InPlaces(kept, LocationUse.FindFiles, drives, async places =>
                {
                    Drop();
                    places.Frame.Search.Text = "barn";
                    places.Folders.SelectedItem = places.Row(places.Folders, kept);
                    await places.Until(() => PlaceFinder.Held(kept).Tree != null);
                    var held = PlaceFinder.Held(kept).Tree;
                    if (held.JournalId == 0) return;   // (Windows keeps no record of changes there)
                    await places.Until(() => places.Tree.Items.Count == 2 && Loading.GetPending(places.Window) == 0);
                    check(places.Tree.Items.Count == 2 && places.Status == "2 matching folders", "What changed since the scan was saved is taken in, and listed without a further key (" + places.Status + ").");
                });
                Drop();
                Settings.Current.JournalRefresh = false;
                await CheckSavedPicker(kept, Path.Combine(scratch, "Unscanned"), barn, check);
                Drop();
                Settings.Current.ReopenLastScan = false;
                await InPlaces(kept, LocationUse.FindFiles, drives, async places =>
                {
                    check(places.Status == "Not scanned yet, so folder sizes are not known.", "Without a scan it says that sizes are not known (" + places.Status + ").");
                    places.Frame.Search.Text = "barn";
                    places.Folders.SelectedItem = places.Row(places.Folders, kept);
                    await places.Until(() => places.Tree.Items.Count > 1 && Loading.GetPending(places.Window) == 0);
                    check(PlaceFinder.Held(kept).Tree == null && places.Tree.Items.Count == 2 && places.Status == "2 matching folders", "With saved scans switched off the disk is gone through (" + places.Status + ").");
                });
            }
            finally
            {
                foreach (string key in state.Trees.Keys.Where(key => ScanSet.Contains(kept, key)).ToArray()) state.Trees.Remove(key);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
                (Settings.Disabled, Settings.Current.ScanWith, Settings.Current.ReopenLastScan, Settings.Current.JournalRefresh) = (disabled, method, reopen, journal);
            }
        }

        // The window that adds files and folders: the same search, keys and pasted paths.
        async Task CheckPicker(string plain, Action<bool, string> check)
        {
            string deep = Path.Combine(plain, @"A\B\C\D\Harvest 2020"), report = Path.Combine(plain, "Harvest report.txt"), missing = Path.Combine(plain, "Missing.txt");
            File.WriteAllText(report, "Report");
            var ignored = IgnoredPaths.Current;
            var picker = ScanSetDialog.AddItems(this, plain, null, deleting: true);
            var steps = Dispatcher.InvokeAsync(async () =>
            {
                var window = OwnedWindows.Cast<Window>().Single();
                try
                {
                    var open = new OpenPlaces { Window = window, Frame = Find<PickFrame>(window, _ => true) };
                    var (frame, search, list) = (open.Frame, open.Frame.Search, Find<RangeList>(window, _ => true));
                    string Name(int i) => list.Items[i].ToString();
                    int Picked() => window.IsVisible ? FindAll(window, "Remove from the items to add") : 0;
                    UIElement Row(int i)
                    {
                        list.SelectedIndex = i;
                        list.UpdateLayout();
                        return (UIElement)list.ItemContainerGenerator.ContainerFromIndex(i);
                    }
                    async Task Listed(params string[] names)
                    {
                        await open.Until(() => list.Items.Count == names.Length && list.Items.Cast<object>().Select(row => row.ToString()).OrderBy(name => name).SequenceEqual(names));
                    }
                    bool Lists(params string[] names) => list.Items.Cast<object>().Select(row => row.ToString()).OrderBy(name => name).SequenceEqual(names);
                    await Listed("A", "Harvest report.txt");
                    check(Magnifies(search) && HintOf(search) == "Search " + ScanSet.ShortName(plain), "The picker's box names the open folder (" + HintOf(search) + ").");
                    check(Lists("A", "Harvest report.txt") && picker.Search.Tree == null && open.Focused == search, "Without a scan the picker lists the folder from the disk, and types into its search.");
                    await open.Type("harvest");
                    check(Lists("Harvest 2020", "Harvest report.txt") && open.Status == "2 matching items" && picker.Search.Tree == null, "The picker's search finds at every depth without a scan, and starts none.");
                    int folder = Name(0) == "Harvest 2020" ? 0 : 1;
                    open.Press(Row(folder), Key.Space);
                    await open.Until(() => frame.Done.IsEnabled);
                    check(Picked() == 1 && frame.Total.StartsWith("1 item"), "Space ticks what the search found.");
                    open.Press(list, Key.Escape);
                    await Listed("A", "Harvest report.txt");
                    check(window.IsVisible && search.Text == "" && Lists("A", "Harvest report.txt") && Picked() == 1, "Esc clears the search, and what was ticked stays.");
                    int a = Name(0) == "A" ? 0 : 1;
                    check(Find<CheckBox>(Row(a), _ => true) is { IsChecked: null, IsEnabled: true } && Find<CheckBox>(Row(1 - a), _ => true).IsChecked == false, "A folder with something ticked inside it shows a dash.");
                    open.Press(Row(a), Key.Enter);
                    await Task.Delay(200);
                    check(Lists("A", "Harvest report.txt") && frame.Done.IsDefault && frame.Done.IsEnabled, "Once something is picked Enter is left to the button.");
                    open.Click(frame.Clear);
                    open.Press(Row(a), Key.Right);
                    await Listed("B");
                    check(Lists("B") && Picked() == 0, "The arrow toward the children opens a folder.");
                    check(HintOf(search) == "Search A", "In another folder the box names that one (" + HintOf(search) + ").");
                    open.Press(Row(0), Key.Left);
                    await Listed("A", "Harvest report.txt");
                    check(Lists("A", "Harvest report.txt"), "The opposite arrow goes back up.");
                    frame.Paste(null, deep + "\r\n" + missing);
                    await open.Until(() => Picked() == 1);
                    await Listed("Harvest 2020");
                    check(Picked() == 1 && open.Says("Couldn't open " + missing) && Lists("Harvest 2020") && list.SelectedIndex == 0, "Of two pasted paths the one that is there is taken and shown in its folder, and the other is named.");
                    search.Text = missing;
                    open.Press(search, Key.Enter);
                    await open.Until(() => !open.Says("Press Enter to add this path."));
                    check(open.Says("Couldn't open " + missing) && !open.Says("Press Enter to add this path."), "Of a typed path that is not there the picker says so, and no longer to press Enter.");
                    search.Text = "Photos";
                    check(!open.Says("Couldn't open"), "It says no more about it once the box says something else.");
                    open.Press(search, Key.Enter);
                    await Task.Delay(400);
                    check(Picked() == 1 && window.IsVisible, "A typed word is looked for and adds nothing.");

                    // A long list with something in it that cannot be deleted, which a short list says in a second line.
                    string many = Path.Combine(plain, "Many"), kept = Path.Combine(many, @"Kept\Ignored");
                    Directory.CreateDirectory(kept);
                    for (int i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(many, "File " + i + ".txt"), "");
                    IgnoredPaths.Current = new IgnoredPaths(new[] { kept });
                    search.Clear();
                    frame.Paste(null, Path.Combine(many, "File 1.txt"));
                    await open.Until(() => list.Items.Count == 1501);
                    window.UpdateLayout();
                    GridColumns.ScrollOf(list)?.ScrollToTop();
                    window.UpdateLayout();
                    await Task.Delay(200);
                    check(list.Items.Count == 1501 && open.Says("Can\u2019t be deleted") && picker.Search.RowsMade < 200, $"A long list makes only the rows that are looked at, also where one cannot be deleted ({picker.Search.RowsMade} of {list.Items.Count}).");

                    // More than is listed, and nobody knows how much more: what is there is put in order, and the looking has an end.
                    string more = Path.Combine(many, "More");
                    Directory.CreateDirectory(more);
                    for (int i = 0; i < PlaceFinder.Most + 200; i++) File.WriteAllText(Path.Combine(more, "Piece " + i + ".txt"), "");
                    await open.Type("piece");
                    check(open.Status.Contains("matching items and more. Only the first"), "When enough is listed without a scan, the count says that there may be more (" + open.Status + ").");
                    check(list.Items.Count == PlaceFinder.Most, "No more is listed than it says (" + list.Items.Count + ").");
                    var heading = Find<GridViewColumnHeader>(list, header => header.Column?.Header is string said && said.StartsWith("Name"));
                    heading.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, heading));
                    await Task.Delay(1500);
                    await open.Until(() => Loading.GetPending(window) == 0);
                    var rows = list.ItemsSource;
                    await Task.Delay(1500);
                    check(list.ItemsSource == rows && Loading.GetPending(window) == 0 && list.Items.Count > 1 && Name(0) == "Piece 0.txt" && Name(1) == "Piece 1.txt", "Sorted by a heading, such a list is put in order, and nothing is looked through again and again.");
                }
                finally
                {
                    IgnoredPaths.Current = ignored;
                    window.Close();
                }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            picker.Show();
            await steps;

            var add = ScanSetDialog.AddItems(this, null, null, deleting: false, copying: true);
            var drives = HomeView.FakeDrives;
            var refreshSteps = Dispatcher.InvokeAsync(async () =>
            {
                var window = OwnedWindows.Cast<Window>().Single();
                try
                {
                    var open = new OpenPlaces { Window = window, Frame = Find<PickFrame>(window, _ => true) };
                    var list = Find<RangeList>(window, _ => true);
                    var refresh = Find<Button>(window, b => b.Name == "RefreshDrives");
                    bool Cloud() => list.Items.Cast<object>().Any(row => row.ToString() == "Cloud (H:)");
                    await open.Until(() => Loading.GetPending(window) == 0);
                    open.Frame.Paste(new[] { report }, null);
                    await open.Until(() => open.Frame.Done.IsEnabled);
                    var withCloud = drives.Concat(new[] { new VolumeInfo { Root = @"H:\", Letter = 'H', Label = "Cloud", IsReady = true } }).ToList();
                    HomeView.FakeDrives = withCloud;
                    open.Click(refresh);
                    await open.Until(Cloud);
                    check(refresh.IsVisible && Cloud() && open.Frame.Done.IsEnabled && FindAll(window, "Remove from the items to add") == 1,
                        "Add items refreshes This PC without losing a picked file.");
                    HomeView.FakeDrives = drives;
                    open.Press(open.Frame.Search, Key.F5);
                    await open.Until(() => !Cloud() && list.Items.Count > 0);
                    check(!Cloud() && list.Items.Count > 0 && open.Frame.Total.StartsWith("1 item"), "F5 refreshes This PC and keeps the basket.");
                    HomeView.FakeDrives = withCloud;
                    await open.Until(Cloud);
                    check(Cloud() && open.Frame.Total.StartsWith("1 item"), "A virtual drive that arrives silently appears even without a manual refresh.");
                }
                finally { HomeView.FakeDrives = drives; window.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            add.Show();
            await refreshSteps;
        }

        // The window that adds files and folders, over two folders of which one has a saved scan: before anything is scanned a search
        // opens that one, and goes through the other on the disk.
        async Task CheckSavedPicker(string kept, string plain, string barn, Action<bool, string> check)
        {
            Directory.CreateDirectory(Path.Combine(plain, "Barn 1999"));
            var picker = ScanSetDialog.AddItems(this, ScanSet.Canonical(new[] { kept, plain }), null, deleting: true);
            var steps = Dispatcher.InvokeAsync(async () =>
            {
                var window = OwnedWindows.Cast<Window>().Single();
                try
                {
                    var open = new OpenPlaces { Window = window, Frame = Find<PickFrame>(window, _ => true) };
                    var list = Find<RangeList>(window, _ => true);
                    await open.Until(() => Loading.GetPending(window) == 0);
                    check(HintOf(open.Frame.Search) == "Search " + LocationButton.Label(picker.Search.Source), "Over several locations the picker's box names them (" + HintOf(open.Frame.Search) + ").");
                    bool unscanned = PlaceFinder.Held(kept).Tree == null && picker.Search.Tree == null;
                    await open.Type("barn");
                    string found = string.Join(", ", list.Items.Cast<object>().Select(row => row.ToString()).OrderBy(name => name));
                    check(unscanned && picker.Search.Tree == null && found == "Barn 1999, " + Path.GetFileName(barn) && open.Status.StartsWith("2 matching items. Using scan from "),
                        "The picker's search opens the saved scan of one location, goes through the other and says from when the scan is (" + found + ": " + open.Status + ").");
                }
                finally { window.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            picker.Show();
            await steps;
        }

        static int FindAll(DependencyObject from, string tip)
        {
            int count = from is Button { ToolTip: string said } && said == tip ? 1 : 0;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(from); i++) count += FindAll(System.Windows.Media.VisualTreeHelper.GetChild(from, i), tip);
            return count;
        }
    }
}
