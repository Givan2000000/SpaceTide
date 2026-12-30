using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    internal sealed partial class FindFilesDialog
    {
        // Use the normal folder loader with a fixture root, without scanning a whole drive.
        internal void OpenSourceForTest(string path) => Load(path);
    }
}

namespace Spacetide.Cli
{
    internal static class DeleteFilesPageCheck
    {
        internal static Task<bool> AnswerLocationChange(Window owner, bool accept) => owner.Dispatcher.InvokeAsync(() =>
        {
            var dialog = owner.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
            if (dialog == null) return false;
            var choice = Children<Button>(dialog).FirstOrDefault(b => Equals(b.Content, accept ? "Change locations" : "Cancel"));
            bool explains = Children<TextBlock>(dialog).Any(t => t.Text.Contains("clear the current results and all marks"));
            if (choice == null) dialog.Close();
            else choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return explains && choice != null;
        }, DispatcherPriority.Loaded).Task;

        sealed class LongResult : Core.IPickedItem
        {
            public string Path { get; set; }
            public string Name => System.IO.Path.GetFileName(Path);
            public bool IsFolder => false;
            public long Bytes => 4096;
            public long FileCount => 1;
            public long Modified => 0;
            public string Contents => null;
        }

        static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) yield return found;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }

        static bool Adding(Window window) => window.IsVisible && window.Title is "Add items to Delete" or "Add items to Rename";

        // The Add window: a row is marked with its check box, and what is marked is listed as the items to add.
        static string RowName(object row) => (string)row.GetType().GetProperty("Name").GetValue(row);

        static CheckBox MarkOf(ListView list, object row)
        {
            list.UpdateLayout();
            return list.ItemContainerGenerator.ContainerFromItem(row) is ListViewItem item ? Children<CheckBox>(item).FirstOrDefault() : null;
        }

        static bool Tick(ListView list, object row, bool on = true)
        {
            var box = MarkOf(list, row);
            if (box == null || !box.IsEnabled) return false;
            box.SetCurrentValue(ToggleButton.IsCheckedProperty, on);
            return true;
        }

        // Rename: what the folders among the items to add give, as the drop-down for all of them has it, or that of the only one.
        // As a click would: it opens, the choice changes, then its handler acts.
        static T Choice<T>(Window window, string label, Func<MenuItem, T> act)
        {
            window.UpdateLayout();
            var asks = Children<Button>(window).Where(b => b.IsVisible).ToArray();
            var button = Array.Find(asks, b => b.Name == "ForAll") ?? Array.Find(asks, b => Equals(b.Tag, "choose"));
            if (button == null) return default;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = button.ContextMenu;
            try { return menu.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, label)) is MenuItem choice ? act(choice) : default; }
            finally { menu.IsOpen = false; }
        }

        static bool? Chose(Window window, string label) => Choice<bool?>(window, label, item => item.IsChecked);

        static void Choose(Window window, string label, bool on) => Choice(window, label, item =>
        {
            if (item.IsChecked == on) return true;
            item.IsChecked = on;
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            return true;
        });

        // A path typed in the picker's search box is added with Enter.
        internal static void TypePath(Window picker, string text)
        {
            var box = Children<UI.Controls.SearchBox>(picker).Single();
            box.Text = text;
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }

        // A whole path typed in the filter of the window for locations is ticked with Enter; then its button takes it.
        static async Task ChooseTyped(Window chooser, string path)
        {
            TypePath(chooser, path);
            var use = Children<Button>(chooser).Single(b => Equals(b.Content, "Use locations"));
            for (int i = 0; i < 250 && !(use.IsEnabled && Children<UI.Controls.SearchBox>(chooser).Single().Text == ""); i++) await Task.Delay(20);
            use.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static int Chosen(Window window)
        {
            window.UpdateLayout();
            return Children<Button>(window).Count(b => Equals(b.ToolTip, "Remove from the items to add"));
        }

        static Button AddButton(Window window) => Children<Button>(window).Single(b => ReferenceEquals(b.Style, V.StyleOf("Primary")));

        // Add stands in the row under the title, which the window makes for each page.
        static Button AddOf(IPageBar page) => (Button)page.Bar.Start;

        static async Task Counted(Button add)
        {
            for (int i = 0; i < 250 && (Equals(add.Content, "Counting…") || Equals(add.Content, "Checking…")); i++) await Task.Delay(20);
        }

        // Add reads a typed path once more before the window closes, so the close is waited for.
        static async Task Accept(Window window)
        {
            var add = AddButton(window);
            await Counted(add);
            if (!add.IsEnabled) return;
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 250 && window.IsVisible; i++) await Task.Delay(20);
        }

        static async Task StartUncached(Window window, Action<bool, string> check)
        {
            var scan = Children<Button>(window).Single(b => Equals(b.Content, "Stop scan") || Equals(b.Content, "Scan now"));
            for (int i = 0; i < 250 && !Equals(scan.Content, "Scan now"); i++) await Task.Delay(20);
            // Until a scan is asked for the open folder is listed from the disk, and nothing below it is read.
            check(scan.IsVisible && scan.IsEnabled && Equals(scan.Content, "Scan now") &&
                Children<TextBlock>(window).Any(t => t.IsVisible && t.Text.StartsWith("Choose Scan now to see folder sizes in ")),
                "opening Add with an uncached location waits for a scan request");
            scan.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 500 && !Equals(scan.Content, "Refresh scan"); i++) await Task.Delay(20);
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            var report = new List<string>();
            // (written as it goes: a check that breaks off says how far it came)
            void Check(bool ok, string what)
            {
                report.Add((ok ? "PASS " : "FAIL ") + what);
                File.WriteAllLines(output + ".delete.txt", report);
            }
            bool AboveList(FrameworkElement control, FrameworkElement list, FrameworkElement pane) =>
                control.IsVisible && list.IsVisible &&
                control.TranslatePoint(new Point(0, control.ActualHeight), pane).Y <= list.TranslatePoint(new Point(), pane).Y;
            void CheckAlignment(FrameworkElement surface, string name)
            {
                surface.UpdateLayout();
                var issues = TextAlignCheck.Find(surface, name);
                Check(issues.Count == 0, name + " text alignment");
                report.AddRange(issues);
            }
            async Task<bool> PressEnter(FrameworkElement focus)
            {
                // the window asks the real keyboard for Shift and Ctrl, and somebody may be typing at this PC meanwhile
                for (int i = 0; i < 500 && Keyboard.Modifiers != ModifierKeys.None; i++) await Task.Delay(20);
                // (a window that has just closed can have the keyboard for a moment longer)
                for (int i = 0; i < 100 && !focus.IsKeyboardFocusWithin; i++)
                {
                    if (i > 0) await Task.Delay(20);
                    focus.Focus();
                }
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.Enter)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                (Keyboard.FocusedElement as UIElement ?? main).RaiseEvent(key);   // (the window sees it first, then what has the keyboard)
                if (!key.Handled) report.Add($"     Enter was not taken: keys held {Keyboard.Modifiers}, focus on {Keyboard.FocusedElement?.GetType().Name ?? "nothing"}, page covered {main.BusyOverlay.IsVisible}");
                return key.Handled;
            }

            void CheckCloseButton(Window dialog)
            {
                var buttons = Children<Button>(dialog).Where(b => b.IsVisible).ToArray();
                Check(buttons.Count(b => Equals(b.ToolTip, "Close (Esc)")) == 1 && !buttons.Any(b => Equals(b.Content, "Cancel")),
                    dialog.Title + " has a single close button without a duplicate footer action");
            }

            void DismissFromBackdrop(Window dialog, string title)
            {
                dialog.UpdateLayout();
                var backdrop = Children<Button>(dialog).SingleOrDefault(b => b.Name == "DialogBackdrop");
                if (backdrop == null)
                {
                    Check(false, title + " has a backdrop");
                    dialog.Close();
                    return;
                }
                var origin = new Point(0, 0);
                var point = backdrop.TranslatePoint(new Point(8, 8), dialog);
                var target = dialog.InputHitTest(point) as DependencyObject;
                Check(backdrop.Background is SolidColorBrush shade && shade.Color.A > 0 && shade.Color.A < 255 &&
                    Math.Abs(backdrop.ActualWidth - dialog.Owner.ActualWidth) <= 1 &&
                    Math.Abs(backdrop.ActualHeight - dialog.Owner.ActualHeight) <= 1 &&
                    (backdrop.PointToScreen(origin) - dialog.Owner.PointToScreen(origin)).Length <= 1.5 &&
                    target != null && (target == backdrop || backdrop.IsAncestorOf(target)), title + " dims the owner and receives outside clicks");
                backdrop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!dialog.IsVisible, title + " closes from the backdrop");
            }

            async Task EditSize(Window owner, UI.Controls.SizePicker size, bool accept, bool minimumOnly = false, bool escape = false)
            {
                string title = minimumOnly ? "Custom minimum size" : "Custom size";
                var answer = owner.Dispatcher.InvokeAsync(async () =>
                {
                    Window editor = null;
                    for (int i = 0; i < 100 && editor == null; i++)
                    {
                        editor = owner.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == title);
                        if (editor == null) await Task.Delay(20);
                    }
                    Check(editor != null, "Custom opens the shared size editor");
                    if (editor == null) return;
                    try
                    {
                        editor.UpdateLayout();
                        var card = Children<LayoutBorder>(editor).First();
                        double height = card.ActualHeight;
                        var match = Children<UI.Controls.Picker>(editor).SingleOrDefault(p => p.Caption == "Match");
                        if (minimumOnly) Check(match == null, "Duplicates edits a minimum with no comparison selector");
                        else match.PickForTest("Between");
                        editor.UpdateLayout();
                        var amounts = Children<TextBox>(editor).Where(box => box.IsVisible).ToArray();
                        Check(Math.Abs(card.ActualHeight - height) <= 1 && amounts.Length == (minimumOnly ? 1 : 2),
                            "the custom editor keeps its height when showing the size range");
                        foreach (var unit in Children<UI.Controls.Picker>(editor).Where(p => p.IsVisible && p.Caption == ""))
                            unit.PickForTest(minimumOnly ? "MB" : "Bytes");
                        var apply = Children<Button>(editor).Single(b => Equals(b.Content, "Apply size"));
                        amounts[0].Text = minimumOnly ? "1" : "170";
                        if (!minimumOnly)
                        {
                            amounts[1].Text = "169";
                            Check(!apply.IsEnabled, "the size editor blocks a reversed range");
                            amounts[1].Text = "172";
                        }
                        Check(apply.IsEnabled, "a valid custom size can be applied");
                        CheckAlignment(editor, title);
                        CheckCloseButton(editor);
                        if (accept) apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        else
                        {
                            amounts[0].Text = "166";
                            if (escape)
                            {
                                amounts[0].RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor), 0, Key.Escape)
                                    { RoutedEvent = Keyboard.KeyDownEvent });
                                Check(!editor.IsVisible, "Esc closes the size editor from the amount field");
                            }
                            else DismissFromBackdrop(editor, "Custom size");
                            Check(owner.IsVisible, "dismissing the nested editor leaves its finder open");
                        }
                    }
                    finally { if (editor.IsVisible) editor.Close(); }
                }, DispatcherPriority.Background).Task.Unwrap();
                ((UI.Controls.Picker)size.Content).PickForTest("Custom…");
                await answer;
            }

            var folder = Path.Combine(Path.GetTempPath(), "SpaceTide-erasure-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string samples = Directory.CreateDirectory(Path.Combine(folder, "Samples")).FullName;
            var files = new[] { Path.Combine(samples, "sample-1.tmp"), Path.Combine(samples, "sample-2.tmp"), Path.Combine(folder, "keep.tmp") };
            foreach (var file in files) File.WriteAllBytes(file, new byte[171]);
            var pane = main.GetView<DeleteFilesView>("delete");
            main.UpdateLayout();
            Check(main.PageLocation.Content == null && !main.ScopeBand.IsVisible && main.BackBtn.IsVisible && main.RefreshBtn.IsVisible,
                "the deletion tool has no location of its own, and Back and Refresh where every page has them");
            Check(Equals(main.NavDelete.Content, "Delete") && pane.EmptyPreview.Visibility == Visibility.Visible &&
                pane.ListTools.IsVisible && !pane.SizeFilter.IsVisible && !Children<UI.Controls.LocationButton>(pane).Any() &&
                Children<Button>(main).Single(b => b.IsVisible && Equals(b.Content, "Add files or folders…")).IsEnabled &&
                AboveList(AddOf(pane), pane.EmptyPreview, main),
                "Delete offers one Add action above the empty queue and no redundant location step");
            await pane.AddPaths(files);
            main.UpdateLayout();
            Check(pane.Filter.IsVisible && pane.Filter.IsEnabled && pane.SizeFilter.IsEnabled &&
                AboveList(pane.Filter, pane.Files, main) && AboveList(pane.SizeFilter, pane.Files, main), "queue filters appear above the populated list");
            pane.SizeFilter.SetCustomForTest(UI.Controls.SizePicker.Comparison.AtLeast, "1");
            main.UpdateLayout();
            Check(pane.SizeFilter.TranslatePoint(new Point(0, pane.SizeFilter.ActualHeight), pane.ListTools).Y <= pane.ListTools.ActualHeight + 1 &&
                pane.SizeFilter.TranslatePoint(new Point(), pane.ListTools).Y >= -1, "the default custom size filter fits in the one line over the list");
            await Task.Delay(250); // Capture the page after its navigation animation.
            await main.Capture(output + ".custom-size.png");
            pane.SizeFilter.SetCustomForTest(UI.Controls.SizePicker.Comparison.Between, "1", "10");
            main.UpdateLayout();
            Check(pane.SizeFilter.TranslatePoint(new Point(0, pane.SizeFilter.ActualHeight), pane.ListTools).Y <= pane.ListTools.ActualHeight + 1 &&
                pane.SizeFilter.TranslatePoint(new Point(), pane.ListTools).Y >= -1, "both ends of the custom size range fit in the one line over the list");
            await main.Capture(output + ".size-range.png");
            pane.SizeFilter.SetPresetForTest(0);
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            var state = AppState.I;
            var previous = state.Tree;
            string previousFolder = state.FolderTarget;
            string other = Directory.CreateDirectory(Path.Combine(folder, "Other")).FullName;
            string outsider = Path.Combine(other, "outside.tmp");
            File.WriteAllBytes(outsider, new byte[999]);
            string unlisted = Path.Combine(folder, "unlisted.tmp");
            File.WriteAllBytes(unlisted, new byte[171]);
            var temp = new CleanRow(new Core.Cleanup.CleanupItem { Title = "Temp selection check", Folders = { folder } });
            var inside = new CleanupFolders();
            var preview = new Window { Content = inside, Owner = main, Width = 620, Height = 420, ShowActivated = false, ShowInTaskbar = false, Background = V.Res("Bg") };
            preview.SourceInitialized += (s, e) => MainWindow.KeepInactive(preview);   // (a click on a row asks for the keyboard)
            preview.Show();
            bool sample = CleanupView.NothingRunningForScreenshots;
            CleanupView.NothingRunningForScreenshots = false;   // (these files are on the disk, not in the made-up scan)
            try
            {
                inside.Show(temp, readOnly: false, alone: true);
                var list = inside.Files;
                for (int i = 0; i < 100 && list.Items.Count != 4; i++) await Task.Delay(20);
                preview.UpdateLayout();
                var boxes = Children<CheckBox>(list).Where(box => box.IsVisible).ToArray();
                Check(list.Items.Count == 4 && list.SelectionMode == SelectionMode.Extended && boxes.Length == 4 && boxes.Count(box => box.IsEnabled) == 2 && boxes.All(box => box.IsChecked == false),
                    "Temp starts unmarked: a box for each folder, and a file goes with its folder");
                list.SelectedIndex = 0;   // (without the keyboard the click itself does not pick it)
                MainWindow.ClickRow((ListViewItem)list.ItemContainerGenerator.ContainerFromIndex(0));
                preview.UpdateLayout();
                bool opened = list.Items.Count == 5;
                MainWindow.ClickRow((ListViewItem)list.ItemContainerGenerator.ContainerFromIndex(0));
                preview.UpdateLayout();
                Check(opened && list.Items.Count == 4, "a click on a Temp folder opens it, and the next one closes it");
                MainWindow.ClickRow((ListViewItem)list.ItemContainerGenerator.ContainerFromIndex(0), 2);
                preview.UpdateLayout();
                Check(list.Items.Count == 5 && temp.Picked.Files == 0 && !temp.Wanted, "opening a Temp folder leaves it out of the cleanup scope");
                list.SelectAll();
                boxes = Children<CheckBox>(list).Where(box => box.IsVisible && box.IsEnabled).ToArray();
                boxes[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(temp.Wanted && temp.Picked.Files == 3 && inside.Says.Text.Contains(" marked, "), "one box of a selected range marks only the files inside its folders");
                boxes[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(!temp.Wanted && temp.Picked.Files == 0, "the same box takes the marks off again");
                CheckAlignment(preview, "Temp folders");

                var parentRow = list.Items[0];
                var childRow = list.Items[1];
                var siblingRow = list.Items[4];
                HeaderSort.GetOf(list).Press("name");
                var ordered = list.Items.Cast<object>().ToArray();
                list.UnselectAll();
                list.SelectedItem = parentRow;
                list.SelectedItems.Add(childRow);
                list.SelectedItems.Add(siblingRow);
                void EnterFolder() => list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(preview), 0, Key.Enter)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                EnterFolder();
                Check(list.Items.Count == 4 && list.SelectedItems.Count == 2 && list.SelectedItems.Contains(parentRow) &&
                    list.SelectedItems.Contains(siblingRow), "closing one Temp folder keeps the other selected rows");
                EnterFolder();
                Check(list.Items.Cast<object>().SequenceEqual(ordered) && list.SelectedItems.Count == 2 && !list.SelectedItems.Contains(childRow),
                    "opening it again preserves the sort without selecting a previously hidden file");
            }
            finally
            {
                CleanupView.NothingRunningForScreenshots = sample;
                preview.Close();
            }
            var tree = await Task.Run(() => Core.Scanning.ScanEngine.Scan(new Core.Scanning.ScanOptions
                { Path = folder, Method = Core.Scanning.ScanMethod.Enumerate },
                new Core.Scanning.ScanProgress(), System.Threading.CancellationToken.None));
            state.SetTree(tree);
            state.OpenExploreLocation(tree.FindByPath(other));

            // Choosing folders is a separate operation. Add has only the path, its folders and Refresh.
            async Task<string> ChooseFolders(string initial, string add, bool clear = false)
            {
                var edit = main.Dispatcher.InvokeAsync(async () =>
                {
                    Window chooser = null;
                    for (int i = 0; i < 500 && chooser == null; i++)
                    {
                        await Task.Delay(20);
                        chooser = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == "Choose locations");
                    }
                    if (chooser == null) { Check(false, "the shared folder chooser opens"); return; }
                    try
                    {
                        CheckAlignment(chooser, "Location chooser");
                        CheckCloseButton(chooser);
                        var chosen = Children<ListView>(chooser).Single(l => AutomationProperties.GetName(l) == "Chosen and recent folders");
                        string[] folders = chosen.Items.Cast<Places.Spot>().Where(spot => spot.Marked == true).Select(spot => spot.Path).ToArray();
                        bool Shows(string text) => Children<TextBlock>(chosen).Any(t => t.IsVisible && t.Text == text);
                        Check(folders.OrderBy(p => p).SequenceEqual(Core.ScanSet.Parts(initial).OrderBy(p => p)) &&
                            folders.All(path => Shows(Path.GetFileName(path)) && Children<UI.Controls.PathText>(chosen).Any(where => where.IsVisible && where.Path == Path.GetDirectoryName(path))),
                            "shared chooser restores the current folder selection");
                        if (add == null) { DismissFromBackdrop(chooser, "Location chooser"); return; }
                        if (clear) Children<Button>(chooser).Single(b => Equals(b.Content, "Clear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await ChooseTyped(chooser, add);
                        for (int i = 0; i < 150 && chooser.IsVisible; i++) await Task.Delay(20);
                    }
                    finally { if (chooser.IsVisible) chooser.Close(); }
                }).Task.Unwrap();
                var selected = await ScanSetDialog.AskAsync(main, initial, LocationUse.FindFiles);
                await edit;
                return selected;
            }

            async Task ChooseSource(Window dialog, FrameworkElement tool, string path)
            {
                var addPicker = Children<FindFilesDialog>(dialog).Single();
                var scan = state.Tree;
                string browsed = state.FolderTarget;
                int listed = tool == pane ? pane.Files.Items.Count : ((RenameView)tool).List.Items.Count;
                if (addPicker.Source != path) addPicker.OpenSourceForTest(path);
                for (int i = 0; i < 250 && Loading.GetPending(dialog) != 0; i++) await Task.Delay(20);
                dialog.UpdateLayout();
                Check(addPicker.Source == path && !addPicker.RefreshDrives.IsVisible && addPicker.Crumbs.IsVisible &&
                    !Children<UI.Controls.LocationButton>(dialog).Any() && state.FolderTarget == browsed && state.Tree == scan &&
                    listed == (tool == pane ? pane.Files.Items.Count : ((RenameView)tool).List.Items.Count),
                    "opening a folder shows its path and leaves the list and Explore alone");
            }

            string selectedFolders = null;
            async Task Pick(FrameworkElement tool, bool subfolder)
            {
                bool deletion = tool == pane;
                main.UpdateLayout();
                await main.Dispatcher.InvokeAsync(tool.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(!Children<UI.Controls.LocationButton>(tool).Any() &&
                    Children<Button>(main).Count(b => Equals(b.Content, "Add files or folders…") && b.IsVisible && b.IsEnabled) == 1,
                    "the tool needs only one Add action");
                var answer = main.Dispatcher.InvokeAsync(async () =>
                {
                    var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                    if (dialog == null) { Check(false, "the tool opened its source picker"); return; }
                    try
                    {
                        var list = Children<ListView>(dialog).Single();
                        var addPicker = Children<FindFilesDialog>(dialog).Single();
                        Check(!Children<UI.Controls.LocationButton>(dialog).Any() &&
                            !Children<Button>(dialog).Any(button => Equals(button.Content, "Choose locations…")),
                            "Add never offers a nested location chooser");
                        CheckCloseButton(dialog);
                        for (int i = 0; i < 150 && list.Items.Count == 0; i++) await Task.Delay(20);
                        Check(Children<GridViewColumnHeader>(list).Any(h => h.Content is string text && text.StartsWith("Size")) &&
                            !Children<GridViewColumnHeader>(list).Any(h => h.Content is string text && text.StartsWith("On disk")), "the picker's sizes are the measure chosen in Explore");
                        var refresh = addPicker.RefreshDrives;
                        Check(addPicker.Source.Length == 0 && addPicker.Tree == null && state.Tree == tree && list.Items.Count > 0 &&
                            refresh.IsVisible && refresh.IsEnabled && AutomationProperties.GetName(refresh) == "Refresh",
                            "Add opens directly at This PC with a drive refresh button");
                        var drives = list.ItemsSource;
                        refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        for (int i = 0; i < 250 && (ReferenceEquals(drives, list.ItemsSource) || list.Items.Count == 0); i++) await Task.Delay(20);
                        Check(list.Items.Count > 0 && !ReferenceEquals(drives, list.ItemsSource) && addPicker.Source.Length == 0 &&
                            addPicker.Tree == null && state.Tree == tree && !dialog.OwnedWindows.OfType<Window>().Any(w => w.IsVisible),
                            "Refresh lists the drives again in the same picker without a scan or a location prompt");
                        await ChooseSource(dialog, tool, subfolder ? other : folder);
                        for (int i = 0; i < 150 && !Children<TextBlock>(dialog).Any(t => t.Text.StartsWith("Using scan from ")); i++) await Task.Delay(20);
                        Check(addPicker.Source == (subfolder ? other : folder) && state.Tree == tree &&
                            Children<TextBlock>(dialog).Any(t => t.Text.StartsWith("Using scan from ")),
                            "a folder chosen there uses the scan already made");
                        var show = Children<UI.Controls.Picker>(dialog).Single(picker => picker.Caption == "Show");
                        Check(show.IsVisible && Children<UI.Controls.SizePicker>(dialog).Single().IsVisible, "the kind and the size to look for stand beside the search");
                        if (deletion) Check(show.Choices.Any(choice => Equals(choice.Content, "Folders")), "Delete finder can search folders");
                        show.Choices.Single(choice => Equals(choice.Content, "Files")).IsChecked = true;
                        int candidates = subfolder ? 1 : 5;
                        for (int i = 0; i < 150 && list.Items.Count != candidates; i++) await Task.Delay(20);
                        Check(list.Items.Count == candidates, "the source picker lists every file of this folder, and of no other");
                        if (subfolder)
                        {
                            await ChooseSource(dialog, tool, selectedFolders);
                            for (int i = 0; i < 150 && list.Items.Count != 3; i++) await Task.Delay(20);
                            dialog.UpdateLayout();
                            Check(list.Items.Count == 3 &&
                                Children<Button>(addPicker.Crumbs).Any(b => b.ToolTip is string summary && summary.Contains(other) && summary.Contains(samples)) &&
                                Children<TextBlock>(dialog).Any(t => t.Text == "3 matching files"),
                                "the folder trail names both chosen folders and the list excludes the unselected file");
                            CheckAlignment(dialog, "File finder");
                        }
                        else
                        {
                            string[] Names()
                            {
                                dialog.UpdateLayout();
                                return Children<TextBlock>(list).Select(TextAlignCheck.Words).Where(name => name.EndsWith(".tmp")).ToArray();
                            }
                            var bySize = Children<UI.Controls.SizePicker>(dialog).Single();
                            bySize.SetCustomForTest(UI.Controls.SizePicker.Comparison.AtMost, "171");
                            for (int i = 0; i < 150 && !Children<TextBlock>(dialog).Any(t => t.Text == "4 matching files"); i++) await Task.Delay(20);
                            Check(Children<TextBlock>(dialog).Any(t => t.Text == "4 matching files") && Names().Length == 4,
                                "the size limit counts and lists all matches");
                            bySize.ClearFilter();
                            for (int i = 0; i < 150 && list.Items.Count != 5; i++) await Task.Delay(20);
                            var every = Names();
                            // Add acts on the items to add, at the window's lower right.
                            var primary = AddButton(dialog);
                            var footer = (FrameworkElement)primary.Parent;
                            Check(primary.IsVisible && !primary.IsEnabled && Equals(primary.Content, "Add items") &&
                                Math.Abs(primary.TranslatePoint(new Point(primary.ActualWidth, 0), footer).X - footer.ActualWidth) < 2 &&
                                primary.TranslatePoint(new Point(), list).Y >= list.ActualHeight + 7,
                                "the Add action is at the right edge, clear of the list over it");
                            Check(every.Length == 5 && every.Distinct().Count() == 5,
                                "all five source names stand in one list, each once, ties too");
                            bool FirstMarked() => list.Items.Count > 0 && MarkOf(list, list.Items[0])?.IsChecked == true;
                            string first = RowName(list.Items[0]);
                            Check(Tick(list, list.Items[0]) && FirstMarked(), "the first row can be marked");
                            bySize.SetCustomForTest(UI.Controls.SizePicker.Comparison.Exactly, "999");
                            for (int i = 0; i < 150 && list.Items.Count != 1; i++) await Task.Delay(20);
                            Check(!FirstMarked() && Chosen(dialog) == 1 && Equals(primary.Content, "Add 1 item"),
                                "a mark stays among the items to add while its row is filtered out");
                            bySize.ClearFilter();
                            for (int i = 0; i < 150 && list.Items.Count != 5; i++) await Task.Delay(20);
                            Check(every.SequenceEqual(Names()) && RowName(list.Items[0]) == first && FirstMarked(), "without the filter the rows are back in their order, with the mark");
                            Tick(list, list.Items[0], false);
                            Check(Chosen(dialog) == 0, "taking the mark off takes the item off the items to add");
                        }
                        var search = Children<UI.Controls.SearchBox>(dialog).Single();
                        search.Text = subfolder ? @"^outside\.tmp$" : @"^sample-\d\.tmp$";
                        Children<ToggleButton>(search).First(t => Equals(t.Content, ".*")).SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                        var size = Children<UI.Controls.SizePicker>(dialog).Single();
                        if (!deletion && !subfolder)
                        {
                            dialog.UpdateLayout();
                            Point position = search.TranslatePoint(new Point(), dialog);
                            double width = search.ActualWidth;
                            await EditSize(dialog, size, accept: true);
                            dialog.UpdateLayout();
                            Check(position == search.TranslatePoint(new Point(), dialog) && width == search.ActualWidth,
                                "a custom size range leaves the finder filter row in place");
                            await EditSize(dialog, size, accept: false);
                            Check(size.TryRange(out long min, out long max) && min == 170 && max == 172,
                                "cancelling a custom edit keeps the applied range");
                            await EditSize(dialog, size, accept: false, escape: true);
                            Check(size.TryRange(out min, out max) && min == 170 && max == 172,
                                "Esc discards the custom size draft");
                        }
                        else size.SetCustomForTest(subfolder ? UI.Controls.SizePicker.Comparison.Exactly : UI.Controls.SizePicker.Comparison.Between,
                            subfolder ? "999" : "170", "172");
                        for (int i = 0; i < 150 && list.Items.Count != (subfolder ? 1 : 2); i++) await Task.Delay(20);
                        Check(list.Items.Count == (subfolder ? 1 : 2), "candidate regex and logical size apply together");
                        Children<CheckBox>(list).Single(b => AutomationProperties.GetName(b) == "Select all")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(Chosen(dialog) == list.Items.Count, "the header check box marks the whole list");
                        await Accept(dialog);
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                Children<Button>(main).First(b => b.IsVisible && Equals(b.Content, "Add files or folders…")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await answer;
            }

            // The picker measures as Explore does. The sizes looked for here are exact bytes, so Explore shows logical sizes meanwhile.
            var measure = state.Tree.Metric;
            state.SetMetric(Core.SizeMetric.Logical);
            var firstFolder = await ChooseFolders(folder, other, clear: true);
            Check(firstFolder == other, "Clear replaces the folder and Enter accepts a direct path");
            selectedFolders = await ChooseFolders(other, samples);
            Check(selectedFolders == Core.ScanSet.Canonical(new[] { samples, other }),
                "the folder chooser accepts both independent locations");
            var cancelledFolders = await ChooseFolders(selectedFolders, null);
            Check(cancelledFolders == null && state.Tree == tree && state.FolderTarget == other && pane.Files.Items.Count == 0,
                "cancelling the folder chooser leaves Explore and the deletion list untouched");
            await Pick(pane, true);
            for (int i = 0; i < 150 && pane.Files.Items.Count == 0; i++) await Task.Delay(20);
            state.OpenExploreLocation(tree.Root);
            Check(pane.Files.Items.Count == 1 && pane.SearchLocation == Core.ScanSet.Canonical(new[] { samples, other }),
                "changing the Browse scans location preserves the deletion list and both search folders");
            await pane.AddPaths(files);
            await pane.AddPaths(new[] { files[0] });
            Check(pane.Files.Items.Count == 4 && pane.ToBin.IsChecked == true && !pane.MethodPicker.IsVisible,
                "files explicitly added from two folders stay in one deduplicated list with Recycle Bin selected");
            main.UpdateLayout();
            var rows = pane.Files.Items.Cast<UI.Controls.QueueRow>().Where(row => files.Take(2).Contains(row.Path)).ToArray();
            pane.Files.Pick(rows.Select(row => row.Place));
            var hit = (ListViewItem)pane.Files.ItemContainerGenerator.ContainerFromItem(rows[0]);
            var opening = (ContextMenuEventArgs)typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(object), typeof(bool), typeof(double), typeof(double) }, null).Invoke(new object[] { hit, true, 4.0, 4.0 });
            opening.RoutedEvent = ContextMenuService.ContextMenuOpeningEvent;
            hit.RaiseEvent(opening);
            var remove = pane.Files.ContextMenu?.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, "Remove from list"));
            if (!opening.Handled) remove?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(!opening.Handled && remove != null && pane.Files.Items.Count == 2 && files.Take(2).All(File.Exists),
                "the row menu takes selected files off the list and leaves them on disk");
            await pane.AddPaths(files.Take(2).ToArray());
            pane.Files.PickOne(0);
            Check(Equals(pane.Review.Content, "Delete 1 file…") && pane.Review.Style == pane.FindResource("Danger"),
                "the red delete action names the selected file count and the Recycle Bin destination");
            pane.Files.Pick(0, -1);
            main.ShowView("rename");
            var rename = main.GetView<RenameView>("rename");
            await Pick(rename, false);
            for (int i = 0; i < 150 && rename.List.Items.Count < 2; i++) await Task.Delay(20);
            state.SetMetric(measure);
            state.OpenExploreLocation(tree.FindByPath(other));
            Check(rename.List.Items.Count == 2 && !main.ScopeBand.IsVisible, "Rename keeps its own selected paths");
            string renameFolder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "SpaceTide-rename-" + Guid.NewGuid().ToString("N"))).FullName;
            string renameFile = Path.Combine(renameFolder, "sample-keyboard.tmp");
            var renameFiles = new[] { renameFile, Path.Combine(renameFolder, "sample-paging-1.tmp"), Path.Combine(renameFolder, "sample-paging-2.tmp") };
            foreach (string path in renameFiles) File.WriteAllText(path, "rename");
            Check(!rename.RuleDetails.IsVisible && rename.RuleList.Items.Count == 0 && !rename.RenameBtn.IsEnabled,
                "Rename starts with an empty rule list and waits for a rule or preset");
            rename.AddStep.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var replace = rename.AddStep.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Replace"));
            rename.AddStep.ContextMenu.IsOpen = false;
            replace.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            rename.Take(renameFiles);
            for (int i = 0; i < 150 && !Children<TextBox>(rename.EditorFields).Any(box => box.IsVisible); i++) await Task.Delay(20);
            var rule = Children<TextBox>(rename.EditorFields).First(box => box.IsVisible);
            CheckAlignment(rename.EditorFields, "Rename Replace rule");
            rule.Text = "sample";
            for (int i = 0; i < 150 && !rename.RenameBtn.IsEnabled; i++) await Task.Delay(20);
            string RowTip(int place) => (string)rename.List.Items[place].GetType().GetProperty("Tip").GetValue(rename.List.Items[place]);
            // The two files picked first are under %TEMP%. Where that is inside AppData, as it is unless someone moved
            // it, Rename leaves them alone and offers the three in Documents. With TEMP anywhere else it offers all five.
            string fullBatch = RenameView.Protect().Files(files[0]) == null ? "Rename 5 files…" : "Rename 3 files…";
            Check(rename.List.Items.Count == 5 && RowTip(2).Contains("→ -keyboard.tmp"), "the Rename list has a row for every file, with its proposed name");
            rename.List.SelectedIndex = 2;
            Check(rename.ExampleName.Text == "sample-keyboard.tmp", "the chosen item supplies the rule example");
            rename.List.UnselectAll();
            rule.Text = "paging";
            Check(rename.ExampleName.Text == "sample-paging-1.tmp", "with nothing chosen the example prefers an item that will change");
            rule.Text = "sample";
            rename.List.SelectedIndex = 3;
            Check(rename.ExampleName.Text == "sample-paging-1.tmp" && Equals(rename.RenameBtn.Content, fullBatch),
                "selecting a file changes the example and keeps the full batch (" + rename.RenameBtn.Content + ")");
            rule.Text = "keyboard";
            Check(rename.ExampleName.Text == "sample-paging-1.tmp", "editing keeps the selected example even when its name stays the same");
            Check(rename.List.SelectedIndex == 3 && RowTip(2).Contains("→ sample-.tmp"), "editing a rule updates the open rows in place");
            rule.Text = "sample";
            rename.NameFilter.Text = "paging";
            for (int i = 0; i < 150 && !(rename.List.Items.Count == 2 && Equals(rename.RenameBtn.Content, "Rename 2 files…")); i++) await Task.Delay(20);
            Check(rename.List.Items.Count == 2 && Equals(rename.RenameBtn.Content, "Rename 2 files…") && rename.RenameBtn.IsEnabled,
                "filtering limits the list and the action to all matches");
            rename.NameFilter.Text = "not-a-listed-file";
            for (int i = 0; i < 150 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
            Check(rename.List.Items.Count == 0 && rename.NoneListed.Heading == "Nothing matches" && !rename.RenameBtn.IsEnabled,
                "a filter with no matches clears the step results");
            rename.NameFilter.Text = "";
            for (int i = 0; i < 150 && !(rename.List.Items.Count == 5 && rename.RenameBtn.IsEnabled); i++) await Task.Delay(20);
            Check(rename.List.Items.Count == 5 && Equals(rename.RenameBtn.Content, fullBatch), "clearing the filter lists and renames every item again");
            CheckAlignment(rename, "Rename preview");
            main.UpdateLayout();
            Check(AboveList(rename.List, rename.RenameBtn, rename), "Rename sits below the preview");
            Check(AboveList(rename.List, rename.Summary, rename) && AboveList(rename.List, rename.ClearBtn, rename), "the count and Clear list stand under the Rename list");
            bool renameReview = false;
            var cancelRename = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            cancelRename.Tick += (s, e) =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title.StartsWith("Rename "));
                if (dialog == null) return;
                renameReview = true;
                Children<Button>(dialog).Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            cancelRename.Start();
            bool renameEnter = await PressEnter(rule);
            for (int i = 0; i < 150 && !(renameReview && rename.NameFilter.IsEnabled); i++) await Task.Delay(20);   // (the page stays as it is while the review is made)
            cancelRename.Stop();
            Check(renameEnter && renameReview && File.Exists(renameFile), "Enter opens Rename's review and Cancel leaves the name in place");
            foreach (string path in renameFiles) File.Delete(path);
            Directory.Delete(renameFolder);
            main.ShowView("delete");
            Check(pane.Files.Items.Count == 4, "returning from Rename preserves the complete deletion list");
            pane.Filter.Text = "Samples";
            Check(pane.Files.Items.Count == 0, "a word in the parent folder alone does not match a listed name");
            pane.Filter.Text = "Sample-?.TMP";
            Check(pane.Files.Items.Count == 2, "a wildcard starts at the name of the file, regardless of its folder");
            pane.Filter.Text = @"^sample-\d\.tmp$";
            pane.UpdateLayout();
            var toggle = Children<ToggleButton>(pane.Filter).First(t => Equals(t.Content, ".*"));
            toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Check(pane.Filter.RegexEnabled && pane.Files.Items.Count == 2, "the actual regex switch filters the review list");
            pane.SizeFilter.SetCustomForTest(UI.Controls.SizePicker.Comparison.Exactly, "172");
            Check(!pane.Review.IsEnabled && pane.Files.Items.Count == 0, "size and regex filters both apply");
            pane.SizeFilter.SetCustomForTest(UI.Controls.SizePicker.Comparison.Between, "170", "172");
            Check(pane.Files.Items.Count == 2, "inclusive size range restores the name matches");
            pane.Filter.Text = "(";
            Check(!pane.Review.IsEnabled && pane.Files.Items.Count == 0, "invalid regex disables deletion");
            pane.Filter.Text = @"^sample-\d\.tmp$";
            await Task.Delay(250); // Capture the settled page after returning from Rename.
            pane.UpdateLayout();
            double listHeight = pane.Files.ActualHeight;
            Check(AboveList(pane.Files, pane.Review, pane) &&
                AboveList(pane.Files, pane.ToBin, pane),
                "the method and the Delete review action sit below the queue");
            Check(AboveList(pane.Files, pane.Status, pane) && AboveList(pane.Files, pane.ClearList, pane), "the count and Clear list stand under the queue");
            var actionOrigin = pane.Review.TranslatePoint(new Point(), pane);
            foreach (var method in Enum.GetValues(typeof(Core.FileErasure.Method)).Cast<Core.FileErasure.Method>())
            {
                pane.Choose(method);
                pane.UpdateLayout();
                Check(Math.Abs(pane.Files.ActualHeight - listHeight) <= 1, "file list stays in place for " + method);
                Check(pane.Review.TranslatePoint(new Point(), pane) == actionOrigin, "review action stays in place for " + method);
                bool bin = method == Core.FileErasure.Method.Recycle;
                Check(pane.MethodPicker.IsVisible == !bin, "methods are offered for deleting permanently only: " + method);
                FrameworkElement last = bin ? pane.ForGood : pane.MethodPicker;
                var methodOrigin = last.TranslatePoint(new Point(), pane);
                Check(methodOrigin.X + last.ActualWidth <= actionOrigin.X && Math.Abs(methodOrigin.Y + last.ActualHeight / 2 - actionOrigin.Y - pane.Review.ActualHeight / 2) <= 1,
                    "method and review action share one row for " + method);
                if (bin)
                    await main.Capture(output + ".recycle.png", pane);
                if (method == Core.FileErasure.Method.Zero)
                    await main.Capture(output + ".zeros.png", pane);
            }
            pane.Choose(Core.FileErasure.Method.Random);
            pane.Verify.IsChecked = false;
            var label = Children<Label>(pane.PassOptions).Single();
            Check(Equals(label.Foreground, pane.FindResource("Text")) && pane.Verify.IsVisible && pane.Verify.IsEnabled,
                "Passes uses the theme text color and random writes allow optional verification");
            await main.Capture(output + ".random.png", pane);
            pane.Choose(Core.FileErasure.Method.ThreePass);
            Check(pane.RequiredVerify.IsVisible && pane.RequiredVerify.Opacity == 1 && !pane.Verify.IsVisible && !pane.PassOptions.IsVisible,
                "three-pass verification is said in words at full contrast, with nothing that looks as if it could be switched off");
            CheckAlignment(pane, "Populated delete page");
            Check(Equals(pane.Review.Content, "Delete 2 files…"), "the action names the filtered batch");
            await main.Capture(output + ".three-pass.png", pane);
            pane.Choose(Core.FileErasure.Method.Random);
            Check(pane.Verify.IsVisible && pane.Verify.IsEnabled && pane.Verify.IsChecked == false,
                "returning to optional verification restores the user's choice");
            pane.Width = 760;
            pane.UpdateLayout();
            var narrow = new ContextMenu();
            pane.OverwriteOptions.FillMenu(narrow.Items);
            MenuItem Entry(ItemsControl menu, string starts) => menu.Items.OfType<MenuItem>().Single(item => item.Header is string text && text.StartsWith(starts));
            Check(pane.OverwriteOptions.More.IsVisible && !pane.Verify.IsVisible && !pane.Passes.IsVisible, "without room for them, passes and verifying are behind one menu");
            Entry(Entry(narrow, "Overwrite passes (1)"), "7").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Entry(narrow, "Verify final write").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(pane.Passes.Text == "7" && pane.Verify.IsChecked == true, "which chooses the same");
            (pane.Width, pane.Passes.Text, pane.Verify.IsChecked) = (double.NaN, "1", false);
            pane.UpdateLayout();
            Check(pane.Verify.IsVisible && pane.Passes.IsVisible, "and with room they are side by side again");
            pane.Choose(Core.FileErasure.Method.ThreePass);
            // What the result in the list's place says about an item that is still there.
            string WhyNot(string path) => pane.Picked.Outcome?.Rows().Cast<UI.Controls.OutcomeRow>().FirstOrDefault(row => row.Path == path)?.Why;

            // The question names what it is about: "Overwrite and delete 2 files?". Its answer says the same.
            async Task Answer(bool confirm, string action, Func<string, bool> matches, bool enter = false, string locked = null, string takenOut = null)
            {
                bool Asks(string title) => action == "Move to Recycle Bin" ? title.StartsWith("Move ") && title.EndsWith(" to Recycle Bin?") :
                    action == "Delete permanently" ? title.StartsWith("Delete ") && title.EndsWith(" permanently?") : title.StartsWith(action + " ") && title.EndsWith("?");
                bool reviewed = false;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
                timer.Tick += (s, e) =>
                {
                    var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && Asks(w.Title));
                    if (dialog == null && reviewed)
                    {
                        var failure = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == "Deletion interrupted");
                        if (failure != null)
                        {
                            Check(false, action + " reported an execution error: " + string.Join(" ", Children<TextBlock>(failure).Select(t => t.Text)));
                            timer.Stop();
                            failure.Close();
                        }
                    }
                    if (dialog == null) return;
                    string body = string.Join(" ", Children<TextBlock>(dialog).Select(t => t.Text).Concat(Children<ListBox>(dialog).SelectMany(l => l.Items.Cast<object>()
                        .Select(item => item is ReviewTable.Row row ? row.Path + " " + row.Detail : item as string))));
                    reviewed = matches(body) && Children<Button>(dialog).Any(b => b.IsDefault && b.IsCancel);
                    Check(!pane.ClearList.IsEnabled && !pane.Files.IsEnabled, "queue actions are disabled during " + action + " review");
                    if (!confirm) DismissFromBackdrop(dialog, "Delete confirmation");
                    else Children<Button>(dialog).First(b => Equals(b.Content, reviewed ? dialog.Title.TrimEnd('?') : "Cancel"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
                timer.Start();
                if (enter)
                {
                    await PressEnter(pane.Filter);
                    for (int i = 0; i < 50 && !pane.Files.IsKeyboardFocusWithin; i++) await Task.Delay(20);
                    Check(!reviewed && pane.Files.IsKeyboardFocusWithin && pane.Files.PickedCount == 0, "Enter in the names filter goes on to the list, and starts nothing");
                    Check(await PressEnter((FrameworkElement)Keyboard.FocusedElement), "Enter in the list opens Delete's review");
                }
                else pane.Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 500 && !pane.ListTools.IsEnabled; i++) await Task.Delay(20);
                timer.Stop();
                Check(reviewed, action + " confirmation includes the reviewed paths and defaults to Cancel");
                if (!confirm) return;
                var outcome = pane.Picked.Outcome;
                string stays = locked ?? takenOut;
                var left = outcome?.Groups.Where(group => group.Trouble).SelectMany(group => group.Items).Select(item => item.Path);
                Check(left != null && left.SequenceEqual(stays == null ? new string[0] : new[] { stays }), action + (stays == null ? " has nothing left over" : " names the one item left over") +
                    (left == null ? ": no result" : string.Concat(left.Select(path => "; " + Path.GetFileName(path) + ": " + WhyNot(path)))));
                Check(pane.Retry.IsVisible == (locked != null) && (locked == null || pane.Retry.Content is string retry && retry.StartsWith("Retry 1 ")),
                    action + " offers to retry what failed, and neither what was taken out nor what was not chosen (" + (pane.Retry.IsVisible ? pane.Retry.Content : "no Retry") + ")");
                if (locked != null)
                    Check(WhyNot(locked)?.Contains("in use") == true && outcome.Title.Contains("2 files") && outcome.Problem.StartsWith("1 not "),
                        action + " says that the item is in use and counts only successes (" + outcome.Title + ", " + outcome.Problem + ", " + WhyNot(locked) + ")");
            }
            bool FileReview(string body) => files.Take(2).All(body.Contains) && !body.Contains(files[2]) &&
                body.Contains("342") && body.Contains("3 full writes") && body.Contains("read back and verify");
            await Answer(false, "Overwrite and delete", FileReview, enter: true);
            Check(files.All(File.Exists) && pane.Files.Items.Count == 2, "cancel leaves all three files intact");
            await Answer(true, "Overwrite and delete", FileReview);
            Check(!File.Exists(files[0]) && !File.Exists(files[1]) && File.Exists(files[2]) && pane.Files.Items.Count == 0,
                "confirmed bulk operation deletes only the matches");
            pane.Filter.Clear();
            Check(pane.Files.Items.Count == 1 && File.Exists(files[2]), "the size filter still applies after clearing the name");
            pane.SizeFilter.SetPresetForTest(0);
            pane.UpdateLayout();
            Check(Children<TextBlock>(pane.Files).Any(t => t.Text == Path.GetFileName(outsider)) && Children<PathText>(pane.Files).Any(t => t.Path == Path.GetDirectoryName(outsider)),
                "each listed file shows its name and its folder");
            Check(pane.Files.Items.Count == 2 && File.Exists(outsider), "both hidden files remain in the queue and on disk");
            pane.Filter.Text = "no match";
            Check(pane.Files.Items.Count == 0 && pane.ClearList.IsEnabled, "Clear list stays available when all queued files are filtered out");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pane.Filter.Clear();
            Check(!pane.ClearList.IsEnabled && !pane.Review.IsEnabled && pane.Files.Items.Count == 0 && File.Exists(files[2]) && File.Exists(outsider),
                "Clear list empties the whole queue and keeps the files on disk");

            // 60,000 results with a reason at one of them are rows of two heights: still only those in sight are made
            var sixty = Enumerable.Range(0, 60000).Select(i => (Core.IPickedItem)new LongResult { Path = Path.Combine(samples, i + ".tmp") }).ToArray();
            // - after a short one too, whose rows were of two heights as well.
            void Result(int count)
            {
                var result = new Outcome { Title = "Deleted" };
                result.Groups.Add(new Outcome.Group("Deleted", $"{count:N0} files", "Deleted", "IcCheck", "Success", false, sixty.Take(count).ToArray(), item => item == sixty[3] ? "in use" : null, item => samples));
                pane.Picked.ShowOutcome(result);
            }
            Result(6);
            pane.Picked.Done.UpdateLayout();
            pane.Picked.ShowOutcome(null);
            Result(60000);
            var results = pane.Picked.Done;
            int Made()
            {
                int made = 0;
                (results.ItemsSource as LazyRows<UI.Controls.OutcomeRow>)?.Each(row => made++);
                return made;
            }
            results.UpdateLayout();
            int atStart = Made();
            results.ScrollIntoView(results.Items[results.Items.Count - 1]);
            results.UpdateLayout();
            bool atEnd = results.ItemContainerGenerator.ContainerFromIndex(results.Items.Count - 1) != null;
            Check(atStart > 0 && atEnd && Made() < 1000, $"a long result makes the rows in sight only ({atStart} rows at its top, {Made()} after going to its end)");

            // A group closed or opened down there: the list and the keyboard stay with its heading.
            var parts = new Outcome { Title = "Deleted" };
            foreach (var (name, first, count) in new[] { ("Not deleted", 0, 3), ("Deleted", 10, 3000), ("Skipped", 5000, 40) })
                parts.Groups.Add(new Outcome.Group(name, $"{count:N0} files", name, "IcCheck", "Success", false, sixty.Skip(first).Take(count).ToArray(), item => null, item => samples));
            pane.Picked.ShowOutcome(parts);
            foreach (int group in new[] { 2, 2, 1, 1 })
            {
                int Heading() => Enumerable.Range(0, results.Items.Count).First(i => ((UI.Controls.OutcomeRow)results.Items[i]).Group == parts.Groups[group]);
                V.GoTo(results, Heading());
                bool open = parts.Groups[group].Open;
                pane.Picked.FoldChosen();
                results.UpdateLayout();
                var row = results.ItemContainerGenerator.ContainerFromIndex(Heading()) as ListViewItem;
                bool inSight = row != null && new Rect(results.RenderSize).Contains(row.TransformToAncestor(results).Transform(new Point(5, 5)));
                Check(parts.Groups[group].Open != open && inSight && results.SelectedIndex == Heading() && row.IsKeyboardFocusWithin,
                    $"\"{parts.Groups[group].Title}\" of a long result {(open ? "closes" : "opens")} under the keyboard, its heading in sight (in sight {inSight}, keyboard on {Keyboard.FocusedElement?.GetType().Name})");
            }
            pane.Picked.ShowOutcome(null);

            string nested = Directory.CreateDirectory(Path.Combine(samples, "Nested")).FullName;
            string topFile = Path.Combine(samples, "top.tmp"), nestedFile = Path.Combine(nested, "nested.tmp");
            File.WriteAllText(topFile, "top");
            File.WriteAllText(nestedFile, "nested");
            var data = new DataObject(DataFormats.FileDrop, new[] { samples, topFile, files[2] });
            DragEventArgs DragEvent(RoutedEvent routed)
            {
                // WPF makes this event only during a shell drag. Raise the same routed event without taking the mouse.
                var args = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy, pane, new Point() }, null);
                args.RoutedEvent = routed;
                return args;
            }
            var drag = DragEvent(DragDrop.DragOverEvent);
            pane.RaiseEvent(drag);
            Check(pane.AllowDrop && drag.Handled && drag.Effects == DragDropEffects.Copy, "Delete accepts a File Explorer drag");
            pane.RaiseEvent(DragEvent(DragDrop.DropEvent));
            for (int i = 0; i < 150 && !pane.IsEnabled; i++) await Task.Delay(20);
            var dropped = pane.Listed.ToArray();
            Check(dropped.Length == 3 && dropped.Any(item => item.Path == samples && item.FileCount == 2 &&
                item.SubfolderCount == 1 && item.Bytes == 9) && dropped.All(item => item.Path != nestedFile) && File.Exists(nestedFile),
                "a mixed drop lists the whole folder with recursive counts and size as one item beside explicit files");
            if (dropped.Length == 3)
            {
                // (the largest first from the start: the first click on Size turns that around)
                pane.Files.PickOne(0);
                string selected = ((UI.Controls.QueueRow)pane.Files.SelectedItem).Path;
                pane.UpdateLayout();
                long[] Sizes() => pane.Files.Items.Cast<UI.Controls.QueueRow>().Select(row => dropped.Single(item => item.Path == row.Path).Bytes).ToArray();
                var before = Sizes();
                Children<GridViewColumnHeader>(pane.Files).Single(header => header.Column == pane.SizeColumn)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(before.SequenceEqual(before.OrderByDescending(size => size)) && Sizes().SequenceEqual(before.OrderBy(size => size)) &&
                    ((UI.Controls.QueueRow)pane.Files.Items[pane.Files.PickedPlaces().Single()]).Path == selected,
                    "the mixed queue starts with the largest, and Size turns the order around and preserves the selection");
            }
            await main.Capture(output + ".folder-queue.png", pane);
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            string movie = Path.Combine(folder, "Movie.mp4");
            try
            {
                using (var file = File.Create(movie)) file.SetLength(6 << 20);
                await CheckMapColors(main, pane, folder, output, Check);
            }
            finally { File.Delete(movie); }

            // The next checks reuse an index of the scratch folder after the files above were replaced.
            var updated = await Task.Run(() => Core.Scanning.ScanEngine.Scan(new Core.Scanning.ScanOptions
                { Path = folder, Method = Core.Scanning.ScanMethod.Enumerate },
                new Core.Scanning.ScanProgress(), System.Threading.CancellationToken.None));
            state.SetTree(updated);

            async Task CheckFinderProtection(bool deletion)
            {
                var picker = ScanSetDialog.AddItems(main, folder, new[] { topFile }, deletion);
                var answer = main.Dispatcher.InvokeAsync(async () =>
                {
                    var finder = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                    if (finder == null) { Check(false, "the protection finder opens"); return; }
                    try
                    {
                        var search = Children<UI.Controls.SearchBox>(finder).Single();
                        search.RegexEnabled = true;
                        search.Text = $"^({System.Text.RegularExpressions.Regex.Escape(Path.GetFileName(samples))}|(?:nested|top)\\.tmp)$";
                        var list = Children<ListView>(finder).Single();
                        var wanted = new HashSet<string> { Path.GetFileName(samples), "nested.tmp", "top.tmp" };
                        for (int i = 0; i < 150 && !(list.Items.Count == 3 && wanted.SetEquals(list.Items.Cast<object>().Select(RowName))); i++)
                            await Task.Delay(20);
                        finder.UpdateLayout();
                        string label = deletion ? "Delete finder" : "Rename finder";
                        string onPage = deletion ? "In Delete" : "In Rename";
                        var listed = Children<TextBlock>(list).FirstOrDefault(t => t.IsVisible && t.Text == onPage);
                        var status = Children<GridViewColumnHeader>(list).FirstOrDefault(h => Equals(h.Content, "Status"));
                        var rows = Children<ListViewItem>(list).Where(row => row.IsVisible).ToArray();
                        Check(status != null && listed?.ToolTip is string note && note == listed.Text &&
                            listed.TranslatePoint(new Point(), status).X >= 0 &&
                            listed.TranslatePoint(new Point(listed.ActualWidth, 0), status).X <= status.ActualWidth,
                            label + " names the current list in the Status column");
                        Check(listed != null && MarkOf(list, listed.DataContext) is { IsVisible: false, IsEnabled: false } &&
                            Children<System.Windows.Shapes.Path>(list).Any(p => p.IsVisible && p.DataContext == listed.DataContext && Equals(p.ToolTip, onPage)) &&
                            Children<PathText>(picker.Search.Listed).Any(p => p.IsVisible && p.Path == topFile),
                            label + " shows the existing path and a checkmark in place of the disabled box");
                        // (Delete says why under what it refuses, so that row is taller)
                        var even = rows.Where(row => row.Content.GetType().GetProperty("Why").GetValue(row.Content) == null).ToArray();
                        Check(rows.Length == 3 && even.Length == (deletion ? 2 : 3) && even.All(row => Math.Abs(row.ActualHeight - even[0].ActualHeight) < 0.5),
                            label + " has equal row heights with and without a status");
                        var icons = Children<UI.Controls.ItemIcon>(list).Where(p => p.IsVisible).ToList();
                        var said = Children<TextBlock>(list).Where(p => p.IsVisible && p.Text == (deletion ? "Can’t be deleted" : "Contents only")).ToList();
                        var held = said.FirstOrDefault();
                        Check(held?.ToolTip is string hint && hint.Contains(deletion ? "can't delete" : "can't rename"),
                            label + " says why in the Status column, before anything is chosen");
                        if (held != null && listed != null && list.Items.Count == 3)
                        {
                            var add = AddButton(finder);
                            var all = Children<CheckBox>(list).Single(b => AutomationProperties.GetName(b) == "Select all");
                            var child = list.Items.Cast<object>().Single(item => !ReferenceEquals(item, held.DataContext) &&
                                !ReferenceEquals(item, listed.DataContext));
                            Check(!Tick(list, listed.DataContext) && !add.IsEnabled && Chosen(finder) == 0, label + " skips an item already in the queue");
                            if (deletion)
                                Check(!Tick(list, held.DataContext) && !add.IsEnabled && Chosen(finder) == 0, label + " skips the protected item itself");
                            Check(Tick(list, child) && add.IsEnabled && Equals(add.Content, "Add 1 item") && Chosen(finder) == 1, "the eligible child can be added");
                            Tick(list, child, false);
                            // Delete leaves the protected folder out. Rename takes it for what is inside, which adds nothing until that is chosen.
                            all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Check(list is UI.Controls.RangeList && MarkOf(list, child)?.IsChecked == true &&
                                MarkOf(list, listed.DataContext)?.IsChecked == false && Chosen(finder) == (deletion ? 1 : 2) &&
                                Equals(add.Content, "Add 1 item"), label + " marks only eligible rows from the header check box");
                            all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Check(Chosen(finder) == 0 && !add.IsEnabled, label + " clears the marks from the header check box");
                            // Every match taken at once follows the rules of rows ticked one by one.
                            var every = Children<Button>(finder).Single(b => Equals(b.Content, "Add all matching"));
                            bool offered = every.IsVisible;
                            every.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            for (int i = 0; i < 150 && Chosen(finder) != 1; i++) await Task.Delay(20);
                            await Counted(add);
                            string taken = deletion ? "Adds 1 item, 1 already in list, 1 protected" : "Adds 1 item, 1 already in list, 1 can’t be renamed";
                            Check(offered && Chosen(finder) == 1 && Equals(add.Content, "Add 1 item") && MarkOf(list, child)?.IsChecked == true &&
                                MarkOf(list, listed.DataContext)?.IsChecked == false && Children<TextBlock>(finder).Any(t => t.IsVisible && t.Text == taken),
                                label + " takes every match as one item and leaves out what can't be added");
                            bool left = Tick(list, child, false);
                            await Counted(add);
                            Check(left && Chosen(finder) == 1 && !add.IsEnabled && MarkOf(list, child)?.IsChecked == false,
                                label + " leaves a single match out of the results it took");
                            Children<Button>(finder).Single(b => Equals(b.ToolTip, "Remove from the items to add")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Check(Chosen(finder) == 0 && MarkOf(list, child)?.IsChecked == false, label + " removes the results it took as one item");
                        }
                        var headers = Children<GridViewColumnHeader>(list).ToList();
                        var name = headers.FirstOrDefault(h => (h.Content as string)?.StartsWith("Name") == true);   // (with the sign of the order)
                        var folderName = Children<TextBlock>(list).FirstOrDefault(t => t.IsVisible && TextAlignCheck.Words(t) == Path.GetFileName(samples));
                        Check(name != null && headers.All(h => !Equals(h.Content, "Protected")) && icons.Count == rows.Length && said.Count == 1 &&
                            folderName != null && ReferenceEquals(folderName.DataContext, held.DataContext) &&
                            MainWindow.Area(held, status).Left >= 0 && MainWindow.Area(held, status).Right <= status.ActualWidth,
                            label + " shows one icon per row and the reason at the restricted folder only");
                        if (!deletion && held != null)
                        {
                            var add = AddButton(finder);
                            var folderRow = (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(held.DataContext);
                            Check(Children<Button>(folderRow).Where(b => b.IsVisible).All(b => Equals(b.ToolTip, "Open folder")),
                                "a folder row carries no menu, only the arrow that opens it");
                            Check(Tick(list, held.DataContext) && Chosen(finder) == 1 && !add.IsEnabled &&
                                Children<TextBlock>(finder).Any(t => t.IsVisible && t.Text == "The folder itself") &&
                                Children<TextBlock>(finder).Any(t => t.IsVisible && t.Text.StartsWith("This folder can’t be renamed.")),
                                "marking a protected folder says what would be added from it, and why that is nothing");
                            Choose(finder, "Files inside", true);
                            Choose(finder, "Include subfolders", true);
                            await Counted(add);
                            var taken = picker.Search.Selected;
                            Check(add.IsEnabled && taken.Contains(updated.FindByPath(nestedFile)) && !taken.Contains(updated.FindByPath(samples)) &&
                                !taken.Contains(updated.FindByPath(topFile)), "Rename offers only the protected folder's contents");
                        }
                        CheckAlignment(list, label + " rows");
                        if (deletion) CapturePicker(picker.Card, finder, output + ".protection.png");
                    }
                    finally { finder.Close(); }
                }).Task.Unwrap();
                picker.Show();
                await answer;
            }
            Core.Safety.Protected.Add(samples);
            try
            {
                await CheckFinderProtection(deletion: true);
                await CheckFinderProtection(deletion: false);
                await CheckRenameDrive(main, Check, output);
                await pane.AddSelection(updated, new[] { updated.FindByPath(samples), updated.FindByPath(nestedFile) });
                main.UpdateLayout();
                bool Explained(string text) => Children<TextBlock>(pane.Picked.Missing).Any(t => t.IsVisible && t.Text == text);
                Check(Explained("1 item was left out") && Explained(Path.GetFileName(samples)) && Explained(Path.GetDirectoryName(samples)) && main.BusyOverlay.Content == null &&
                    pane.Listed.Select(item => item.Path).SequenceEqual(new[] { nestedFile }),
                    "a mixed add names the protected path after review finishes and queues the eligible file");
                pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { Core.Safety.Protected.Remove(samples); }

            pane.Map.ClickForTest(updated.FindByPath(topFile));
            for (int i = 0; i < 200 && pane.Listed.Count() == 0; i++) await Task.Delay(20);
            pane.Map.ClickForTest(updated.FindByPath(topFile));
            pane.Map.ClickForTest(updated.FindByPath(samples));
            await Task.Delay(200);
            Check(pane.Map.IsVisible && pane.Listed.Select(item => item.Path).SequenceEqual(new[] { topFile }) && pane.Files.PickedCount == 1,
                "a click on a file of the map adds it once, and a click on a folder only opens that folder");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            // Refresh cannot extend a selection to a different spelling, nor
            // can a map click take a whole folder in place of a listed file.
            string outer = Directory.CreateDirectory(Path.Combine(folder, "map outer")).FullName;
            string innerMap = Directory.CreateDirectory(Path.Combine(outer, "map inner")).FullName;
            string leaf = Path.Combine(innerMap, "small.tmp"), alias = Path.Combine(innerMap, "SMALL.tmp");
            string sibling = Path.Combine(innerMap, "inside.tmp"), another = Path.Combine(outer, "outer.tmp");
            try
            {
                File.WriteAllText(leaf, "1");
                if (!File.Exists(alias)) File.WriteAllText(alias, "1");
                File.WriteAllText(sibling, "2");
                File.WriteAllText(another, "3");
                pane.Picked.ResetFilters();
                await pane.AddPaths(new[] { leaf, alias });
                pane.Files.Pick(0, 0);
                pane.Picked.Check(main);
                for (int i = 0; i < 500 && pane.Picked.Locked; i++) await Task.Delay(20);
                bool Only(string path) => pane.Files.PickedCount == 1 && pane.Picked.Batch<Core.FileErasure.Target>().Select(item => item.Path).SequenceEqual(new[] { path });
                Check(!pane.Picked.Locked && pane.Picked.Total == 2 && Only(leaf),
                    "Refresh keeps only the selected spelling of a name (" + pane.Files.PickedCount + " of " + pane.Picked.Total + ")");
                Check(pane.Picked.Choose(alias) && Only(alias), "a map pick prefers the exact case of a listed name");
                await pane.AddPaths(new[] { outer, innerMap });
                Check(pane.Picked.Total == 4 && pane.Picked.Items[pane.Picked.ThereNumbers[0]].Path == outer &&
                    pane.Picked.Choose(leaf) && Only(leaf), "a file clicked on the map is selected ahead of its listed parent folder");
                Check(pane.Picked.Choose(sibling) && Only(innerMap), "where only its folders are listed, the closest one is selected");
                pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                main.EndUndo();
            }
            finally
            {
                foreach (string path in new[] { leaf, alias, sibling, another }) if (File.Exists(path)) File.Delete(path);
                Directory.Delete(innerMap);
                Directory.Delete(outer);
            }

            // The picker saw a file where there is now a folder and a folder where there
            // is now a file. Neither may silently acquire the new meaning.
            var expectedFile = Core.FileErasure.Review(nestedFile);
            await pane.AddPaths(new[] { samples, topFile, nestedFile, nestedFile, Path.Combine(samples, "absent.tmp") }, new[] { topFile });
            main.UpdateLayout();
            var reviewedFiles = pane.Listed.ToArray();
            Check(reviewedFiles.Length == 1 && reviewedFiles[0].Path == nestedFile && expectedFile.Same(reviewedFiles[0]) && expectedFile.OnDisk == reviewedFiles[0].OnDisk &&
                Children<TextBlock>(pane.Picked.Missing).Any(t => t.IsVisible && t.Text == "3 items were left out"),
                "Delete rejects both changes of kind and the missing path, keeping the reviewed file with its identity only once");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.EndUndo();

            await pane.AddPaths(new[] { outsider });
            byte[] ListBackground()
            {
                pane.UpdateLayout();
                var frame = new RenderTargetBitmap((int)pane.Files.ActualWidth, (int)pane.Files.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                frame.Render(pane.Files);
                var pixel = new byte[4];
                frame.CopyPixels(new Int32Rect(16, frame.PixelHeight - 24, 1, 1), pixel, 4, 0);
                return pixel;
            }

            async Task CheckReviewControls(bool cancel)
            {
                using var proceed = new ManualResetEventSlim();
                IEnumerable<int> StagedReview()
                {
                    yield return updated.FindByPath(samples);
                    proceed.Wait(TimeSpan.FromSeconds(8));
                    yield return updated.FindByPath(topFile);
                }
                var normalBackground = ListBackground();
                var review = pane.AddSelection(updated, StagedReview());
                UI.Controls.BusyCard card = null;
                try
                {
                    for (int i = 0; i < 100; i++)
                    {
                        card = main.BusyOverlay.Content as UI.Controls.BusyCard;
                        if (card?.BusyValues.Text.Contains("2 files") == true) break;
                        await Task.Delay(25);
                    }
                    Check(card != null && card.BusyProgress.IsIndeterminate && card.BusyValues.Text.Contains("2 files") &&
                        card.BusyValues.Text.Contains("1 folder") && card.BusyValues.Text.Contains(samples) && card.BusyText.Text == "Adding items to delete" &&
                        Equals(card.BusyCancel.Content, "Stop"), "adding to Delete shows live counts, its folder and Stop without guessing a percent");
                    if (card == null) return;
                    if (cancel)
                    {
                        Check(!pane.Files.IsEnabled && ListBackground().SequenceEqual(normalBackground),
                            "the disabled Delete list keeps its background during review");
                        await main.Capture(output + ".review-progress.png");
                    }
                    card.BusyPause.IsChecked = true;
                    if (!cancel)
                    {
                        card.BusyPause.IsChecked = false;
                        await Task.Delay(250);
                        Check(card.BusyProgress.IsIndeterminate, "resuming restores the progress animation before the counts change");
                        card.BusyPause.IsChecked = true;
                    }
                    proceed.Set();
                    await Task.Delay(225);
                    Check(!review.IsCompleted && card.Pause.Paused && Equals(card.BusyPause.Content, "Resume"),
                        "Pause holds the review before the next item");
                    if (cancel)
                    {
                        main.ShowView("home");
                        var row = main.ToolActivities.Children.OfType<UI.Controls.ToolActivity>().SingleOrDefault(a => a.Page == "delete");
                        var stop = row == null ? null : Children<Button>(row).SingleOrDefault(b => Equals(b.Content, "Stop"));
                        Check(stop != null && stop.IsEnabled, "the footer can stop a paused Delete review from another page");
                        if (stop != null) stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        else card.Stop();
                    }
                    else card.BusyPause.IsChecked = false;
                }
                finally
                {
                    proceed.Set();
                    card?.Pause?.Set(false);
                    await review;
                    main.ShowView("delete");
                }
                var paths = pane.Listed.Select(item => item.Path).ToArray();
                Check(pane.IsEnabled && main.BusyOverlay.Content == null && File.Exists(topFile) &&
                    (cancel ? paths.SequenceEqual(new[] { outsider }) : new HashSet<string>(paths).SetEquals(new[] { outsider, samples, topFile })),
                    cancel ? "stopping a review discards the new batch and keeps the previous list" : "resuming a review finishes adding the batch");
            }
            await CheckReviewControls(cancel: true);
            await CheckReviewControls(cancel: false);
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            async Task PickItems(FrameworkElement tool, string mode, params string[] paths)
            {
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);   // (the page may just have come)
                bool deletion = tool == pane;
                int beforeCount = rename.List.Items.Count;
                var answer = main.Dispatcher.InvokeAsync(async () =>
                {
                    Window finder = null;
                    for (int i = 0; i < 150 && finder == null; i++)
                    {
                        await Task.Delay(20);
                        finder = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                    }
                    Check(finder != null, "the shared Add window opens directly");
                    if (finder == null) return;
                    try
                    {
                        string source = Core.ScanSet.Contains(folder, paths[0]) ? folder : Path.GetDirectoryName(paths[0]);
                        await ChooseSource(finder, tool, source);
                        if (source != folder) await StartUncached(finder, Check);
                        var search = Children<UI.Controls.SearchBox>(finder).Single();
                        var list = Children<ListView>(finder).Single();
                        var add = AddButton(finder);
                        double[] RowHeights()
                        {
                            finder.UpdateLayout();
                            return Children<ListViewItem>(list).Where(row => row.IsVisible).Select(row => row.ActualHeight).ToArray();
                        }
                        double[] heights = null;
                        if (mode != null)
                        {
                            string folderName = Path.GetFileName(paths.Single());
                            string fileName = Path.GetFileName(topFile);
                            search.RegexEnabled = true;
                            search.Text = $"^({System.Text.RegularExpressions.Regex.Escape(folderName)}|{System.Text.RegularExpressions.Regex.Escape(fileName)})$";
                            bool Mixed() => list.Items.Count == 2 &&
                                new HashSet<string>(list.Items.Cast<object>().Select(RowName)).SetEquals(new[] { folderName, fileName });
                            for (int i = 0; i < 150 && !Mixed(); i++)
                                await Task.Delay(20);
                            heights = RowHeights();
                            Check(Mixed() && heights.Length == 2 && Math.Abs(heights[0] - heights[1]) <= 0.5, "file and folder rows line up in the same finder page");
                        }
                        foreach (var path in paths)
                        {
                            string name = Path.GetFileName(path);
                            if (mode == null) search.Text = name;
                            object row = null;
                            for (int i = 0; i < 150 && row == null; i++)
                            {
                                await Task.Delay(20);
                                row = list.Items.Cast<object>().FirstOrDefault(item => RowName(item) == name);
                            }
                            Check(row != null, "the finder lists " + name);
                            if (row == null) return;
                            Check(Tick(list, row), "the finder marks " + name);
                        }
                        if (mode != null)
                        {
                            // The folder gives its files at every depth, and not its own name.
                            Choose(finder, "The folder itself", false);
                            Choose(finder, "Files inside", true);
                            Choose(finder, "Folders inside", false);
                            Choose(finder, "Include subfolders", true);
                        }
                        await Counted(add);
                        for (int i = 0; i < 150 && !add.IsEnabled; i++) await Task.Delay(20);
                        if (mode != null)
                        {
                            Check(Equals(add.Content, "Add 1 item"), "folder contents skip the file already in the Rename list");
                            Check(RowHeights().SequenceEqual(heights), "folder selection notes keep the mixed rows at the same height");
                            search.RegexEnabled = false;
                            search.Text = Path.GetFileName(nestedFile);
                            object inner = null;
                            for (int i = 0; i < 150 && inner == null; i++)
                            {
                                await Task.Delay(20);
                                inner = list.Items.Cast<object>().FirstOrDefault(row => RowName(row) == Path.GetFileName(nestedFile));
                            }
                            Check(inner != null && MarkOf(list, inner)?.IsChecked == true &&
                                Children<TextBlock>(list).Any(t => t.IsVisible && t.Text == "Included with " + Path.GetFileName(paths.Single())),
                                "the nested child is already marked in finder results");
                        }
                        CheckAlignment(finder, "File selection");
                        Check(add.IsEnabled, "Add is available for the selected new items");
                        await Accept(finder);
                    }
                    finally { if (finder.IsVisible) finder.Close(); }
                }).Task.Unwrap();
                main.UpdateLayout();   // (the row under the title takes the page's button with the next layout)
                Children<Button>(main).Single(b => b.IsVisible && b.IsEnabled && Equals(b.Content, "Add files or folders…")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await answer;
                for (int i = 0; i < 150 && (deletion ? !pane.IsEnabled : rename.List.Items.Count <= beforeCount); i++) await Task.Delay(20);
            }
            bool QueuedFiles(params string[] paths) => pane.Listed
                .Select(item => item.Path).OrderBy(path => path).SequenceEqual(paths.OrderBy(path => path));

            var mixed = ScanSetDialog.AddItems(main, samples, null, deleting: false);
            var navigation = main.Dispatcher.InvokeAsync(async () =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().Single(Adding);
                try
                {
                    var list = Children<ListView>(dialog).Single();
                    var add = AddButton(dialog);
                    var click = new Func<RoutedEventArgs>(() => new RoutedEventArgs(Button.ClickEvent));
                    async Task WaitForRows(int count)
                    {
                        for (int i = 0; i < 150 && list.Items.Count != count; i++) await Task.Delay(20);
                        dialog.UpdateLayout();
                        Check(list.Items.Count == count, $"the open folder lists {count} entries at this level");
                    }
                    int Marked() => list.Items.Cast<object>().Count(row => MarkOf(list, row)?.IsChecked == true);
                    await WaitForRows(2);
                    Children<CheckBox>(list).Single(b => AutomationProperties.GetName(b) == "Select all").RaiseEvent(click());
                    Check(Chosen(dialog) == 2 && Marked() == 2 && Chose(dialog, "Include subfolders") != null,
                        "the items to add hold a file and a folder together");
                    Children<Button>(list).Single(b => b.IsVisible && Equals(b.ToolTip, "Open folder")).RaiseEvent(click());
                    await WaitForRows(1);
                    Check(Chosen(dialog) == 2 && Marked() == 0, "the open arrow keeps the items to add while another folder is browsed");
                    Check(Tick(list, list.Items[0]) && Chosen(dialog) == 3, "a file inside the opened folder joins the items to add");
                    Children<Button>(dialog).Single(b => AutomationProperties.GetName(b) == "Up one folder").RaiseEvent(click());
                    await WaitForRows(2);
                    Check(Chosen(dialog) == 3 && Marked() == 2, "going up shows the file and folder still marked and keeps the nested file");
                    Children<Button>(dialog).First(b => Equals(b.ToolTip, "Remove from the items to add")).RaiseEvent(click());
                    Check(Chosen(dialog) == 2 && Marked() == 1, "removing an item clears its mark");
                    Children<Button>(dialog).Single(b => b.IsVisible && Equals(b.Content, "Clear")).RaiseEvent(click());
                    Check(Chosen(dialog) == 0 && Marked() == 0 && !add.IsEnabled, "Clear empties the items to add");
                    list.SelectedIndex = 0;
                    list.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog), 0, Key.Enter)
                        { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    await WaitForRows(1);
                    Check(Chosen(dialog) == 0, "opening a folder by keyboard does not queue it");
                    var typed = Children<UI.Controls.SearchBox>(dialog).Single();
                    TypePath(dialog, Path.Combine(nested, "missing"));
                    for (int i = 0; i < 150 && !typed.IsEnabled; i++) await Task.Delay(20);
                    dialog.UpdateLayout();
                    Check(Children<TextBlock>(dialog).Any(t => t.IsVisible && t.Text.StartsWith("Couldn't open ")) && typed.Text.Length > 0 &&
                        Chosen(dialog) == 0 && !add.IsEnabled, "an invalid path stays available to correct without queuing anything");
                }
                finally { dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            Check(!mixed.Show(), "closing the Add window leaves the preview unchanged");
            await navigation;

            async Task AddDirectly(FrameworkElement tool, string mode, params string[] paths)
            {
                bool deleting = tool == pane;
                string Source() => deleting ? pane.SearchLocation : rename.SearchLocation;
                string source = Source();
                var answer = main.Dispatcher.InvokeAsync(async () =>
                {
                    string title = deleting ? "Add items to Delete" : "Add items to Rename";
                    Window dialog = null;   // (it may not be there yet the first time the page has nothing else to do)
                    for (int i = 0; i < 150 && (dialog = main.OwnedWindows.OfType<Window>().SingleOrDefault(w => w.IsVisible && w.Title == title)) == null; i++) await Task.Delay(20);
                    Check(dialog != null, title + " opens");
                    if (dialog == null) return;
                    try
                    {
                        dialog.UpdateLayout();
                        var list = Children<ListView>(dialog).Single();
                        var search = Children<UI.Controls.SearchBox>(dialog).Single();
                        var add = AddButton(dialog);
                        bool Offers(string label) => Chose(dialog, label) != null;
                        async Task Taken()
                        {
                            for (int i = 0; i < 150 && !search.IsEnabled; i++) await Task.Delay(20);
                            dialog.UpdateLayout();
                        }
                        Check(!Children<RadioButton>(dialog).Any(b => b.IsVisible && (Equals(b.Content, "Search") || Equals(b.Content, "Browse"))) &&
                            search.IsVisible && list.IsVisible && Children<TextBox>(dialog).Count(b => b.IsVisible) == 1, "searching, browsing and typed paths share one view and one box");
                        Check(!Offers("Files inside") && !add.IsEnabled && Chosen(dialog) == 0, "the empty list of items to add has no folder options");
                        if (mode == "Folder" || mode == "Files")
                        {
                            TypePath(dialog, Path.GetPathRoot(samples));
                            await Taken();
                            Check(Chosen(dialog) == 1 && !add.IsEnabled, title + " cannot add a drive as an item");
                            if (!deleting)
                            {
                                // What is at the top of the drive is read from the disk and counted before it is added.
                                // (Only its top: with subfolders, the whole drive would be read.)
                                string root = Path.GetPathRoot(samples);
                                int rootFiles = Directory.GetFiles(root).Length, rootFolders = Directory.GetDirectories(root).Length;
                                string Adds(int count) => count == 1 ? "Add 1 item" : $"Add {count:N0} items";
                                bool wasDeep = Chose(dialog, "Include subfolders") == true;
                                Choose(dialog, "Files inside", true);
                                Choose(dialog, "Include subfolders", false);
                                await Counted(add);
                                Check(rootFiles == 0 ? !add.IsEnabled : add.IsEnabled && Equals(add.Content, Adds(rootFiles)),
                                    "a drive can supply files for Rename");
                                int listings = Core.Rename.FolderListing.Listed;
                                Choose(dialog, "Folders inside", true);
                                await Counted(add);
                                Check(rootFolders > 0 && add.IsEnabled && Equals(add.Content, Adds(rootFiles + rootFolders)) &&
                                    Core.Rename.FolderListing.Listed == listings,
                                    "a drive's files and folders are counted from one read of the disk");
                                Choose(dialog, "Folders inside", false);
                                Choose(dialog, "Files inside", false);
                                Choose(dialog, "Include subfolders", wasDeep);
                            }
                            Children<Button>(dialog).Single(b => b.IsVisible && Equals(b.Content, "Clear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        if (mode == "Drop")
                        {
                            list.RaiseEvent(DragEvent(DragDrop.PreviewDropEvent));
                        }
                        else
                        {
                            TypePath(dialog, string.Join("; ", paths));
                        }
                        await Taken();
                        // (for Delete a folder brings everything inside it, so an item under another one picked with it is taken into it)
                        int separate = deleting ? paths.Count(p => !paths.Any(q => q != p && Directory.Exists(q) &&
                            p.StartsWith(q.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) : paths.Length;
                        Check(Chosen(dialog) == separate && search.Text.Length == 0 && !Children<UI.Controls.LocationButton>(dialog).Any() &&
                            Children<FindFilesDialog>(dialog).Single().Source == (source ?? ""), "the items to add list every chosen item for " + mode +
                            (separate < paths.Length ? ", each item inside a chosen folder taken into it" : ""));
                        Check(Offers("Files inside") == (!deleting && paths.Any(Directory.Exists)),
                            "only Rename offers content options for folders among the items to add");
                        if (deleting && paths.Any(Directory.Exists))
                            Check(Children<TextBlock>(dialog).Any(t => t.IsVisible && t.Text == "A folder is added with everything inside it."),
                                "Delete says that a folder brings everything inside it");
                        if (mode == "Files" || mode == "Both")
                        {
                            bool GoesDeep() => Choice(dialog, "Include subfolders", item => item.IsEnabled);
                            Check(Chose(dialog, "The folder itself") == true && Chose(dialog, "Files inside") == false &&
                                Chose(dialog, "Folders inside") == false && !GoesDeep(), "folders start as folder names only");
                            Choose(dialog, "Files inside", true);
                            if (mode == "Files") Choose(dialog, "The folder itself", false);
                            dialog.UpdateLayout();
                            Check(GoesDeep(), "including files offers a subfolder choice");
                            Choose(dialog, "Include subfolders", true);
                        }
                        await Counted(add);
                        CheckAlignment(dialog, "Add items " + mode);
                        CheckCloseButton(dialog);
                        Check(add.IsEnabled && Children<TextBlock>(dialog).Any(t => t.IsVisible &&
                            t.Text == (deleting ? "Nothing is deleted until you confirm in Delete." : "Nothing changes until you rename in the preview.")),
                            title + " says that adding changes nothing yet");
                        await Accept(dialog);
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                Button AddFiles() => Children<Button>(main).SingleOrDefault(b => b.IsVisible && Equals(b.Content, "Add files or folders…"));
                for (int i = 0; i < 100 && AddFiles() == null; i++) await Task.Delay(20);   // (the page was shown a moment ago)
                AddFiles().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await answer;
                for (int i = 0; i < 150 && (deleting ? !pane.IsEnabled || pane.Files.Items.Count == 0 : rename.List.Items.Count == 0); i++)
                    await Task.Delay(20);
                Check(Source() == source, "Adding " + mode + " directly preserves the search locations");
            }
            await AddDirectly(pane, "File", topFile);
            Check(QueuedFiles(topFile), "Delete lists a file added by its path");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await AddDirectly(pane, "Drop", samples, topFile, files[2]);
            Check(QueuedFiles(samples, files[2]) && pane.Listed.Single(t => t.Path == samples).NeedsFolderReview,
                "a mixed drop keeps one reviewed folder, covers its child and retains a separate file");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await AddDirectly(pane, "Folder", samples);
            Check(QueuedFiles(samples) && File.Exists(nestedFile) && pane.Listed.Single().NeedsFolderReview,
                "Delete previews a directly chosen folder from the open scan and keeps the final review");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PickItems(pane, null, topFile);
            Check(QueuedFiles(topFile), "Add queues the selected individual file");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PickItems(pane, null, topFile, nestedFile);
            Check(QueuedFiles(topFile, nestedFile), "Delete can add individual files from both levels without adding their folders");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            main.ShowView("rename");
            rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 150 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
            main.ShowView("explore");
            var folderMenu = main.GetView<ExploreView>("explore").MenuOf(updated.FindByPath(samples));
            var toolMenu = folderMenu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Tools"));
            var additions = toolMenu.Items.OfType<MenuItem>().Take(6).ToArray();
            Check(additions.All(i => i.Icon != null) && additions.Select(i => i.Header).SequenceEqual(new[]
                { "Add to Rename…", "Add files to Rename…", "Add to Copy / Move…", "Add to Delete…", "Add to Duplicates…", "Add to Recover…" }) &&
                !ItemMenu.All(folderMenu).Any(i => Equals(i.Header, "Sort the files in here…") || Equals(i.Header, "Open its files in Rename")), "the folder tools put all six Add commands together with icons");
            var folderQuestion = main.Dispatcher.InvokeAsync(async () =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                if (dialog == null) { Check(false, "the Rename picker opens for the folder"); return; }
                try
                {
                    await Counted(AddButton(dialog));
                    var finder = Children<FindFilesDialog>(dialog).Single();
                    Check(main.ViewHost.Content == rename && Chosen(dialog) == 1 && finder.Picked.Items.Count == 1 &&
                        Equals(finder.Picked.Items[0].GetType().GetProperty("Path").GetValue(finder.Picked.Items[0]), samples) &&
                        finder.Files.IsVisible && rename.List.Items.Count == 0,
                        "Add to Rename opens the full picker with just this folder on the right, leaving the preview alone");
                    Children<Button>(dialog).Single(b => b.IsVisible && Equals(b.Content, "Clear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                finally { dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            additions[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await folderQuestion;
            Check(rename.List.Items.Count == 0 && File.Exists(topFile), "Canceling the folder choice changes neither the list nor its files");
            await AddDirectly(rename, "Files", samples);
            Check(rename.List.Items.Count == 2, "Rename can add files from a folder and its subfolder directly");
            rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 150 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
            await PickItems(rename, null, topFile);
            await PickItems(rename, "Files inside, with subfolders", samples);
            Check(rename.List.Items.Count == 2, "Rename adds the nested file and keeps the already listed file once");
            rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 150 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
            // The normal temporary folder is inside AppData, where Rename protects every folder.
            string eligible = Directory.CreateDirectory(Path.Combine(renameFolder, "Eligible")).FullName;
            try
            {
                await PickItems(rename, null, eligible);
                Check(rename.List.Items.Count == 1, "Rename can add the folder itself from the same chooser");

                // Dropped on the page itself: a file goes straight in, and a folder asks what it stands for.
                async Task Emptied()
                {
                    rename.ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int i = 0; i < 150 && rename.List.Items.Count != 0; i++) await Task.Delay(20);
                }
                Task Drop(string path, Func<Window, Button, Task> answer) => DropAll(new[] { path }, answer);
                async Task DropAll(string[] dropped, Func<Window, Button, Task> answer)
                {
                    var asked = main.Dispatcher.InvokeAsync(async () =>
                    {
                        Window prompt = null;
                        for (int i = 0; i < 150 && (prompt = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding)) == null; i++) await Task.Delay(20);
                        Check(prompt != null, "a folder dropped on Rename asks what to add from it");
                        if (prompt == null) return;
                        try
                        {
                            prompt.UpdateLayout();
                            var add = AddButton(prompt);
                            await Counted(add);
                            await answer(prompt, add);
                        }
                        finally { if (prompt.IsVisible) prompt.Close(); }
                    }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                    rename.TakeDropped(dropped);
                    await asked;
                }
                string[] Renaming()
                {
                    var list = (Core.Rename.RenameList)typeof(RenameView).GetField("_list", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rename);
                    return Enumerable.Range(0, list.Count).Select(list.PathOf).ToArray();
                }
                string dropFile = Path.Combine(eligible, "a.txt"), dropSub = Path.Combine(eligible, "Sub"), dropDeep = Path.Combine(dropSub, "Deeper");
                Directory.CreateDirectory(dropDeep);
                File.WriteAllText(dropFile, "a");
                File.WriteAllText(Path.Combine(dropSub, "b.txt"), "b");
                File.WriteAllText(Path.Combine(dropDeep, "c.txt"), "c");
                try
                {
                    await Emptied();
                    await AddDirectly(rename, "Folder", dropSub, outsider);
                    Check(rename.List.Items.Count == 2, "the default keeps the folder and the separate file without adding folder contents");
                    await Emptied();
                    await AddDirectly(rename, "Both", dropSub, Path.Combine(dropSub, "b.txt"), outsider);
                    Check(rename.List.Items.Count == 4, "Both includes the folder, its files and the outside file without repeating the selected child");
                    await Emptied();
                    rename.TakeDropped(new[] { dropFile });
                    for (int i = 0; i < 150 && rename.List.Items.Count != 1; i++) await Task.Delay(20);
                    Check(rename.List.Items.Count == 1 && !main.OwnedWindows.OfType<Window>().Any(Adding),
                        "a file dropped on Rename is added without a question");
                    await Emptied();
                    int listedBefore = Core.Rename.FolderListing.Listed, listedCounting = 0;
                    await Drop(eligible, async (prompt, add) =>
                    {
                        Check(!Children<ListView>(prompt).Any() && !Children<UI.Controls.SearchBox>(prompt).Any() && Chosen(prompt) == 1 &&
                            Chose(prompt, "The folder itself") == true && Chose(prompt, "Files inside") == false &&
                            Equals(add.Content, "Add 1 item") && add.IsDefault,
                            "the question shows the dropped folder and the choices, with the folder itself chosen");
                        Check(Core.Rename.FolderListing.Listed == listedBefore, "a folder added as itself is not read");
                        Choose(prompt, "Files inside", true);
                        await Counted(add);
                        Check(Equals(add.Content, "Add 2 items") && Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text == "The folder itself and files inside") &&
                            !Children<Button>(prompt).Any(b => b.IsVisible && b.Name == "ForAll"),
                            "Files inside counts the files directly in the dropped folder, whose row says what it adds: for one folder there is no line for all");
                        Choose(prompt, "Include subfolders", true);
                        await Counted(add);
                        Check(Equals(add.Content, "Add 4 items"), "Include subfolders counts the files at every depth");
                        listedCounting = Core.Rename.FolderListing.Listed;
                        Choose(prompt, "Folders inside", true);
                        await Counted(add);
                        Check(Equals(add.Content, "Add 6 items") && Core.Rename.FolderListing.Listed == listedCounting,
                            "Folders inside is counted from what was already read");
                        prompt.UpdateLayout();
                        CapturePicker(Children<LayoutBorder>(prompt).First(), prompt, output + ".dropped.png");
                        await Accept(prompt);
                    });
                    for (int i = 0; i < 150 && rename.List.Items.Count != 6; i++) await Task.Delay(20);
                    // One listing for the folder alone, three for it with its subfolders, and on Add only the
                    // folder the dropped one is in: nothing inside it is read a second time.
                    Check(rename.List.Items.Count == 6 && listedCounting - listedBefore == 4 && Core.Rename.FolderListing.Listed - listedCounting == 1,
                        $"the dropped folder is added from the read that counted it ({listedCounting - listedBefore} folder reads to count, {Core.Rename.FolderListing.Listed - listedCounting} to add)");
                    await Drop(eligible, (prompt, add) =>
                    {
                        Check(Chose(prompt, "Files inside") == true && Chose(prompt, "Folders inside") == true &&
                            Chose(prompt, "Include subfolders") == true, "the next folder dropped is offered the last answer");
                        Check(!add.IsEnabled && Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text.Contains("Everything inside is already in the list.")),
                            "a dropped folder whose items are all listed adds nothing and says so");
                        return Task.CompletedTask;
                    });
                    Check(rename.List.Items.Count == 6, "closing the question adds nothing");
                    await Emptied();

                    // Each folder among the items to add can have a choice of its own, and the line over them chooses for all.
                    string otherFolder = Path.Combine(eligible, "Other");
                    Directory.CreateDirectory(otherFolder);
                    File.WriteAllText(Path.Combine(otherFolder, "d.txt"), "d");
                    File.WriteAllText(Path.Combine(otherFolder, "e.txt"), "e");
                    try
                    {
                        await DropAll(new[] { dropSub, otherFolder }, async (prompt, add) =>
                        {
                            Choose(prompt, "Include subfolders", false);
                            Choose(prompt, "Files inside", false);
                            Choose(prompt, "Folders inside", false);
                            Choose(prompt, "The folder itself", true);
                            await Counted(add);
                            Button Chooser(string path) => Children<Button>(prompt).SingleOrDefault(b => b.IsVisible && Equals(b.Tag, "choose") &&
                                AutomationProperties.GetName(b) == "Choose what to add from " + path);
                            bool Says(string text) => Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text == text);
                            string All() => Children<TextBlock>(prompt).Single(t => t.Name == "ForAllText").Text;
                            MenuItem[] Open(string path)
                            {
                                var button = Chooser(path);
                                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                return button.ContextMenu.Items.OfType<MenuItem>().Where(item => item.Style != V.StyleOf("MenuHeading")).ToArray();
                            }
                            void Pick(MenuItem item, bool on)
                            {
                                if (item.IsCheckable) item.IsChecked = on;
                                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                            }
                            Check(Chosen(prompt) == 2 && Equals(add.Content, "Add 2 items") && Chooser(dropSub) != null && Chooser(otherFolder) != null &&
                                Says("All folders") && All() == "The folder itself", "each folder among the items to add has a button for its choice, and there is one for all");
                            var first = Open(dropSub);
                            Check(first.Select(item => (string)item.Header).SequenceEqual(new[] { "The folder itself", "Files inside", "Folders inside", "Include subfolders" }) &&
                                first[0].IsChecked && !first[1].IsChecked && !first[2].IsChecked && !first[3].IsEnabled,
                                "a folder's own choice starts as the choice of all the folders");
                            Pick(first[1], true);
                            Pick(first[0], false);
                            await Counted(add);
                            Check(Equals(add.Content, "Add 2 items") && Says("Files inside") && Says("The folder itself") && All() == "Different choices" && first[3].IsEnabled,
                                "one folder gives its files while the other gives its own name, and the line for all says that they differ");
                            Pick(first[3], true);
                            await Counted(add);
                            Check(Equals(add.Content, "Add 3 items") && Says("Files inside, with subfolders") && Says("2 items"), "a folder's own choice can take in its subfolders");
                            Chooser(dropSub).ContextMenu.IsOpen = false;
                            var second = Open(otherFolder);
                            Pick(second[1], true);
                            await Counted(add);
                            Check(Equals(add.Content, "Add 5 items") && Says("The folder itself and files inside") && Says("3 items"), "a second folder has another choice of its own");
                            Pick(second[1], false);
                            Chooser(otherFolder).ContextMenu.IsOpen = false;
                            await Counted(add);
                            Check(Equals(add.Content, "Add 3 items") && Says("The folder itself") && Says("Files inside, with subfolders"), "and gives it up again");
                            prompt.UpdateLayout();
                            CapturePicker(Children<LayoutBorder>(prompt).First(), prompt, output + ".own-choice.png");
                            // (what the two have in common is nothing: that is what all start from)
                            Choose(prompt, "Folders inside", true);
                            await Counted(add);
                            Check(All() == "Folders inside" && Children<TextBlock>(prompt).Count(t => t.IsVisible && t.Name == "ChooseText" && t.Text == "Folders inside") == 2,
                                "the line for all chooses for every folder, also for those with a choice of their own");
                            Choose(prompt, "Folders inside", false);
                            Choose(prompt, "The folder itself", true);
                            var again = Open(dropSub);
                            Pick(again[1], true);
                            Pick(again[3], true);
                            Pick(again[0], false);
                            Chooser(dropSub).ContextMenu.IsOpen = false;
                            await Counted(add);
                            Check(Equals(add.Content, "Add 3 items") && Says("The folder itself") && Says("Files inside, with subfolders") && All() == "Different choices",
                                "after that a folder can be given its own again");
                            await Accept(prompt);
                        });
                        for (int i = 0; i < 150 && rename.List.Items.Count != 3; i++) await Task.Delay(20);
                        Check(new HashSet<string>(Renaming(), StringComparer.OrdinalIgnoreCase).SetEquals(new[] { Path.Combine(dropSub, "b.txt"), Path.Combine(dropDeep, "c.txt"), otherFolder }),
                            "Rename takes the files of one folder at every depth and the other folder's own name, as each was chosen");
                        await Emptied();
                        // A folder given as itself, and the folder it is in giving its folders: it comes once.
                        await DropAll(new[] { dropSub, dropDeep }, async (prompt, add) =>
                        {
                            Choose(prompt, "Folders inside", true);
                            await Counted(add);
                            Check(Chose(prompt, "The folder itself") == true && Equals(add.Content, "Add 2 items"),
                                "a folder given as itself is not counted again among the folders inside the one it is in");
                            Choose(prompt, "Folders inside", false);
                            await Counted(add);
                        });
                        await Drop(dropSub, (prompt, add) =>
                        {
                            Check(Chose(prompt, "The folder itself") == true && Chose(prompt, "Files inside") == false &&
                                Chose(prompt, "Include subfolders") == false,
                                "the next folder dropped is offered the choice of all the folders, not one folder's own");
                            return Task.CompletedTask;
                        });
                        // Two files whose names differ only in a dot at the end, which Windows' usual form of a path leaves out.
                        string dotted = dropFile + ".";
                        File.WriteAllText(@"\\?\" + dotted, "with a dot");
                        try
                        {
                            await DropAll(new[] { dotted, dropSub }, (prompt, add) => Accept(prompt));
                            for (int i = 0; i < 150 && rename.List.Items.Count != 2; i++) await Task.Delay(20);
                            Check(new HashSet<string>(Renaming()).SetEquals(new[] { dotted, dropSub }), "a file dropped on Rename together with a folder is the one of exactly that name (" + string.Join(", ", Renaming().Select(Path.GetFileName)) + ")");
                            await Emptied();
                        }
                        finally { File.Delete(@"\\?\" + dotted); }
                    }
                    finally
                    {
                        File.Delete(Path.Combine(otherFolder, "d.txt"));
                        File.Delete(Path.Combine(otherFolder, "e.txt"));
                        Directory.Delete(otherFolder);
                    }

                    // A dropped folder that a scan the app holds knows. A small one is still listed from the disk, so a
                    // file made after the scan counts. A large one is counted from the scan without the disk being read,
                    // and brought up to date when Add is chosen: what joins Rename is what is there then. Where Windows'
                    // record of changes reaches back to the scan, only the folders something happened in are read.
                    string wide = Path.Combine(eligible, "Wide");
                    int many = UI.Views.FindFilesDialog.ScanCountFolders + 4;
                    for (int i = 0; i < many; i++)
                    {
                        string sub = Directory.CreateDirectory(Path.Combine(wide, "f" + i.ToString("000"))).FullName;
                        File.WriteAllText(Path.Combine(sub, "x.txt"), "x");
                    }
                    var heldScans = AppState.I.Trees;
                    Core.FileTree held = null;
                    try
                    {
                        held = await Task.Run(() => Core.Scanning.ScanEngine.Scan(
                            new Core.Scanning.ScanOptions { Path = eligible, KeepRefreshState = false }, new Core.Scanning.ScanProgress(), CancellationToken.None));
                        heldScans[eligible] = held;
                        File.WriteAllText(Path.Combine(dropSub, "later.txt"), "l");
                        File.WriteAllText(Path.Combine(wide, "f000", "later.txt"), "l");
                        File.WriteAllText(Path.Combine(wide, "f001", "later.txt"), "l");
                        File.Delete(Path.Combine(wide, "f002", "x.txt"));
                        await Drop(dropSub, async (prompt, add) =>
                        {
                            Choose(prompt, "The folder itself", false);
                            Choose(prompt, "Files inside", true);
                            Choose(prompt, "Include subfolders", true);
                            await Counted(add);
                            Check(Equals(add.Content, "Add 3 items") && Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text == "Files inside, with subfolders") &&
                                Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text.StartsWith("3 items")),
                                "a small folder that a held scan knows is listed from the disk: a file made after the scan is counted");
                        });
                        await UI.Views.FindFilesDialog.CheckCounting(wide, many, many, many + 1, dropSub, there => { if (there) heldScans[eligible] = held; else heldScans.Remove(eligible); }, Check);
                        int listedHeld = 0, listedOnAdd = 0;
                        await Drop(wide, async (prompt, add) =>
                        {
                            // Its own files are one listing of the folder. Every depth is 261 folders: that is what the scan saves.
                            Choose(prompt, "The folder itself", false);
                            Choose(prompt, "Files inside", true);
                            await Counted(add);
                            listedHeld = Core.Rename.FolderListing.Listed;
                            Choose(prompt, "Include subfolders", true);
                            await Counted(add);
                            Check(Equals(add.Content, $"Add {many:N0} items") && Core.Rename.FolderListing.Listed == listedHeld &&
                                Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text == "Scanned just now") &&
                                Children<TextBlock>(prompt).Any(t => t.IsVisible && t.Text.StartsWith($"About {many:N0} items")),
                                "a large folder that a held scan knows is counted from the scan, and the disk is not read to count it");
                            await Accept(prompt);
                            listedOnAdd = Core.Rename.FolderListing.Listed;
                        });
                        for (int i = 0; i < 250 && rename.List.Items.Count != many + 1; i++) await Task.Delay(20);
                        var taken = new HashSet<string>(Renaming(), StringComparer.OrdinalIgnoreCase);
                        Check(taken.Count == many + 1 && taken.Contains(Path.Combine(wide, "f000", "later.txt")) && taken.Contains(Path.Combine(wide, "f001", "later.txt")) &&
                            !taken.Contains(Path.Combine(wide, "f002", "x.txt")) && listedOnAdd - listedHeld == (held.JournalId != 0 ? 3 : many + 1),
                            $"Add lists from the disk once what changed in that folder, and Rename takes what is there now ({taken.Count:N0} files, {listedOnAdd - listedHeld:N0} folders read)");
                        await Emptied();

                        // New folders in it, and a folder inside it that is given too: a small one, listed from the disk, gives nothing twice.
                        held = await Task.Run(() => Core.Scanning.ScanEngine.Scan(
                            new Core.Scanning.ScanOptions { Path = eligible, KeepRefreshState = false }, new Core.Scanning.ScanProgress(), CancellationToken.None));
                        heldScans[eligible] = held;
                        File.WriteAllText(Path.Combine(wide, "f003", "later.txt"), "l");
                        File.Delete(Path.Combine(wide, "f000", "later.txt"));
                        string fresh = Directory.CreateDirectory(Path.Combine(wide, "g000", "deeper")).FullName;
                        File.WriteAllText(Path.Combine(fresh, "new.txt"), "n");
                        await DropAll(new[] { wide, Path.Combine(wide, "f005") }, async (prompt, add) =>
                        {
                            Choose(prompt, "The folder itself", false);
                            Choose(prompt, "Files inside", true);
                            Choose(prompt, "Include subfolders", true);
                            await Counted(add);
                            listedHeld = Core.Rename.FolderListing.Listed;
                            await Accept(prompt);
                            listedOnAdd = Core.Rename.FolderListing.Listed;
                        });
                        for (int i = 0; i < 250 && rename.List.Items.Count != many + 2; i++) await Task.Delay(20);
                        taken = new HashSet<string>(Renaming(), StringComparer.OrdinalIgnoreCase);
                        // (its top, f000, f003, g000 and what is in that)
                        int expected = held.JournalId != 0 ? 5 : many + 3;
                        Check(taken.Count == many + 2 && rename.List.Items.Count == many + 2 && taken.Contains(Path.Combine(wide, "f003", "later.txt")) && taken.Contains(Path.Combine(fresh, "new.txt")) &&
                            taken.Contains(Path.Combine(wide, "f005", "x.txt")) && !taken.Contains(Path.Combine(wide, "f000", "later.txt")) && listedOnAdd - listedHeld == expected,
                            $"... with the new folders in it, and nothing twice of a folder inside it that is given too ({taken.Count:N0} files, {rename.List.Items.Count:N0} rows, {listedOnAdd - listedHeld:N0} folders read)");
                        await Emptied();
                    }
                    finally
                    {
                        if (held != null && heldScans.TryGetValue(eligible, out var mine) && ReferenceEquals(mine, held)) heldScans.Remove(eligible);
                        File.Delete(Path.Combine(dropSub, "later.txt"));
                        Directory.Delete(wide, true);
                    }
                }
                finally
                {
                    File.Delete(Path.Combine(dropDeep, "c.txt"));
                    File.Delete(Path.Combine(dropSub, "b.txt"));
                    File.Delete(dropFile);
                    Directory.Delete(dropDeep);
                    Directory.Delete(dropSub);
                }
            }
            finally { Directory.Delete(eligible); Directory.Delete(renameFolder); }
            main.ShowView("delete");
            await PickItems(pane, null, samples);
            for (int i = 0; i < 150 && (!pane.IsEnabled || pane.Files.Items.Count == 0); i++) await Task.Delay(20);
            var added = pane.Listed.ToArray();
            Check(added.Length == 1 && added[0].Path == samples && added[0].NeedsFolderReview &&
                added[0].Contents == "2 files, 1 subfolder" && File.Exists(nestedFile),
                "Add queues the indexed folder with recursive counts without scanning its contents again");
            if (added.Length == 1)
            {
                var reviewedFolder = Core.FileErasure.ReviewFolder(added[0].Path, added[0].Stamp);
                File.WriteAllText(Path.Combine(nested, "new.tmp"), "new");
                bool changed = false;
                try { Core.FileErasure.CheckFolder(reviewedFolder, default); }
                catch (IOException) { changed = true; }
                Check(changed, "a folder must be re-reviewed when a nested file arrives");
            }
            await pane.AddPaths(new[] { topFile });
            await Answer(true, "Overwrite and delete", body => body.Contains(samples) && body.Contains("1 folder, 1 subfolder, 3 files") &&
                !body.Contains(topFile));
            Check(!Directory.Exists(samples) && pane.Files.Items.Count == 0 && File.Exists(outsider),
                "confirmed overwrite deletes the entire reviewed folder tree and drops the covered queue row");

            string emptyFolder = Directory.CreateDirectory(Path.Combine(folder, "Empty")).FullName;
            await pane.AddPaths(new[] { emptyFolder });
            pane.Choose(Core.FileErasure.Method.Delete);
            await Answer(true, "Delete permanently", body => body.Contains(emptyFolder) && body.Contains("0 files"));
            Check(!Directory.Exists(emptyFolder), "permanent delete removes a queued empty folder");
            Check(!pane.EmptyBin.IsVisible && !pane.UndoRun.IsVisible, "after a permanent delete there is no bin to empty and nothing to undo");

            string recycle = Directory.CreateDirectory(Path.Combine(folder, "Recycle")).FullName;
            string recycleChild = Path.Combine(Directory.CreateDirectory(Path.Combine(recycle, "Nested")).FullName, "sample.tmp");
            File.WriteAllText(recycleChild, "recycle");
            Settings.Current.LogicalSize = true;   // (seven bytes is what the file holds, not what it takes on the disk)
            var folderFinder = ScanSetDialog.AddItems(main, recycle, null, deleting: true);
            var findFolder = main.Dispatcher.InvokeAsync(async () =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                if (dialog == null) { Check(false, "Folder finder opened"); return; }
                try
                {
                    await StartUncached(dialog, Check);
                    var show = Children<UI.Controls.Picker>(dialog).Single(picker => picker.Caption == "Show");
                    show.Choices.Single(choice => Equals(choice.Content, "Folders")).IsChecked = true;
                    Children<UI.Controls.SizePicker>(dialog).Single().SetCustomForTest(UI.Controls.SizePicker.Comparison.Exactly, "7");
                    var list = Children<ListView>(dialog).Single();
                    for (int i = 0; i < 150 && !(list.Items.Count == 1 && RowName(list.Items[0]) == "Nested"); i++)
                        await Task.Delay(20);
                    dialog.UpdateLayout();
                    Check(list.Items.Count == 1 && Children<TextBlock>(list).Any(t => TextAlignCheck.Words(t) == "Nested"),
                        "the folder finder matches aggregate size and shows the folder");
                    if (list.Items.Count != 1) return;
                    Check(Tick(list, list.Items[0]) && Equals(AddButton(dialog).Content, "Add 1 item"), "the folder that was found can be marked");
                    await Accept(dialog);
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
            bool selectedFolder = folderFinder.Show();
            await findFolder;
            Settings.Current.LogicalSize = false;
            if (selectedFolder) await pane.AddSelection(folderFinder.Search.Tree, folderFinder.Search.Selected);
            Check(selectedFolder && pane.Listed.Any(item =>
                item.Path == Path.GetDirectoryName(recycleChild) && item.Contents == "1 file, 0 subfolders"),
                "a folder found by a search becomes a folder row");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await pane.AddPaths(new[] { recycle });
            pane.Choose(Core.FileErasure.Method.Recycle);
            await Answer(true, "Move to Recycle Bin", body => body.Contains(recycle) && body.Contains("1 subfolder") && body.Contains("1 file"));
            var recycled = Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(recycle)).Items
                .SingleOrDefault(item => item.Present && item.Original == recycle);
            Check(!Directory.Exists(recycle) && recycled.IsFolder && Core.Recover.RecycleBinList.PutBack(recycled, out _) &&
                File.ReadAllText(recycleChild) == "recycle", "Recycle Bin receives the folder as one restorable item");
            main.UpdateLayout();
            Check(pane.EmptyBin.IsVisible && pane.UndoRun.IsVisible && Equals(pane.EmptyBin.Content, "Empty Recycle Bin…") &&
                pane.EmptyBin.TranslatePoint(new Point(pane.EmptyBin.ActualWidth, 0), pane).X < pane.UndoRun.TranslatePoint(new Point(), pane).X,
                "after a move to the Recycle Bin, Delete offers to empty it beside Undo");
            // The button is pressed with every drive left out: no check may empty the real bin.
            string leftOut = Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES");
            try
            {
                Environment.SetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES", "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
                if (Core.VolumeInfo.LocalLetters().Count != 0) throw new InvalidOperationException("Expected no drives");
                string moved = pane.Picked.Outcome.Title, unread = Words.Get("Could not empty the Recycle Bin");
                pane.EmptyBin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool held = !pane.EmptyBin.IsEnabled && !pane.UndoRun.IsEnabled;
                for (int i = 0; i < 200 && !(main.ToastSaid == unread && pane.EmptyBin.IsEnabled); i++) await Task.Delay(20);
                Check(held && main.ToastSaid == unread && pane.EmptyBin.IsVisible && pane.EmptyBin.IsEnabled && pane.UndoRun.IsVisible && pane.UndoRun.IsEnabled &&
                    pane.Picked.Outcome.Title == moved, "a bin that cannot be read is not emptied, and Delete keeps its result and Undo");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES", leftOut); }
            pane.ShowEmptiedForTest();
            main.UpdateLayout();
            var emptiedGroups = pane.Picked.Outcome.Groups;
            Check(!pane.EmptyBin.IsVisible && !pane.UndoRun.IsVisible && pane.Picked.Outcome.Title.StartsWith("Deleted 1 ") &&
                emptiedGroups.Count == 1 && emptiedGroups[0].Items.Count == 1, "once the bin is emptied, the result says deleted and offers no Undo (" + pane.Picked.Outcome.Title + ")");
            if (File.Exists(recycleChild)) File.Delete(recycleChild);
            string recycledNested = Path.GetDirectoryName(recycleChild);
            if (Directory.Exists(recycledNested)) Directory.Delete(recycledNested);
            if (Directory.Exists(recycle)) Directory.Delete(recycle);

            foreach (bool bin in new[] { true, false })
            {
                string[] group = { Path.Combine(folder, "a.tmp"), Path.Combine(folder, "b.tmp"), Path.Combine(folder, "c.tmp") };
                foreach (string path in group) File.WriteAllText(path, "scratch");
                await pane.AddPaths(group);
                pane.Choose(bin ? Core.FileErasure.Method.Recycle : Core.FileErasure.Method.Delete);
                using (File.Open(group[1], FileMode.Open, FileAccess.Read, FileShare.Read))
                    await Answer(true, bin ? "Move to Recycle Bin" : "Delete permanently",
                        body => group.All(body.Contains), locked: group[1]);
                Check(QueuedFiles(group[1]) &&
                    File.Exists(group[1]) && !File.Exists(group[0]) && !File.Exists(group[2]),
                    "a lock leaves only the failed file in the queue and does not stop the rest of the batch");
                pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (bin)
                    foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(folder)).Items)
                        if (item.Present && group.Contains(item.Original)) Check(Core.Recover.RecycleBinList.PutBack(item, out _), "restore recycled test file");
                foreach (string path in group) File.Delete(path);
            }

            // Several items at once: one held back and one removed as the run begins.  The rest go first, then the card
            // says it waits for the held one, which goes once resumed; the removed one stays on the disk and in the list.
            foreach (bool bin in new[] { true, false })
            {
                string[] group = new[] { "hold-a.tmp", "hold-b.tmp", "hold-c.tmp", "hold-d.tmp" }.Select(name => Path.Combine(folder, name)).ToArray();
                foreach (string path in group) File.WriteAllText(path, "scratch");
                await pane.AddPaths(group);
                pane.Choose(bin ? Core.FileErasure.Method.Recycle : Core.FileErasure.Method.Delete);
                bool shown = false, waited = false, resumed = false;
                string counted = null;
                DispatcherTimer watch = null;
                UI.Views.DeleteFilesView.BeforeRunForTests = card =>
                {
                    card.UpdateLayout();
                    Button ButtonOf(string name, string style)
                    {
                        int index = card.BusyItems.Items.Cast<UI.Controls.BusyItem>().ToList().FindIndex(item => item.Name == name);
                        return card.BusyItems.ItemContainerGenerator.ContainerFromIndex(index) is DependencyObject row
                            ? Children<Button>(row).FirstOrDefault(b => b.Style == card.Resources[style]) : null;
                    }
                    var hold = ButtonOf("hold-b.tmp", "ItemPause");
                    var remove = ButtonOf("hold-c.tmp", "ItemRemove");
                    shown = card.BusyItems.Items.Count == 4 && hold != null && remove != null;
                    card.Minimize();
                    Check(main.ViewHost.Content is DeleteFilesView fresh && fresh != pane && !fresh.Picked.Locked &&
                        !fresh.HoldsWork && !main.BusyOverlay.IsVisible && pane.Picked.Locked && main.JobHistory.IsVisible,
                        "minimizing a confirmed deletion leaves a fresh list and keeps the original job");
                    card.Row.Open();
                    main.UpdateLayout();
                    Check(main.ViewHost.Content == pane && main.BusyOverlay.Content == card,
                        "opening the task returns to the same deletion and its own controls");
                    hold?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    remove?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    // Resume a second item exactly between the failed claim and queuing it for later.
                    UI.Views.DeleteFilesView.HeldForTests = name =>
                    {
                        if (name != "hold-d.tmp" || resumed) return;
                        card.Dispatcher.Invoke(() =>
                        {
                            resumed = true;
                            ButtonOf(name, "ItemPause")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        });
                    };
                    ButtonOf("hold-d.tmp", "ItemPause")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var started = System.Diagnostics.Stopwatch.StartNew();
                    watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
                    watch.Tick += (s, e) =>
                    {
                        if (!File.Exists(group[0]) && !File.Exists(group[3]) && card.BusyText.Text == "Waiting for paused items")
                        {
                            waited = File.Exists(group[1]) && File.Exists(group[2]);
                            counted = card.BusyItemsText.Text;
                        }
                        else if (started.ElapsedMilliseconds < 8000) return;
                        watch.Stop();
                        ButtonOf("hold-b.tmp", "ItemPause")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    watch.Start();
                };
                try { await Answer(true, bin ? "Move to Recycle Bin" : "Delete permanently", body => group.All(body.Contains), takenOut: group[2]); }
                finally
                {
                    watch?.Stop();
                    UI.Views.DeleteFilesView.BeforeRunForTests = null;
                    UI.Views.DeleteFilesView.HeldForTests = null;
                }
                Check(resumed && !File.Exists(group[3]), "resuming an item as its turn arrives still processes it");
                var listed = pane.Listed.Select(item => item.Path).ToArray();
                Check(shown && waited && counted == "2 of 4 done, 1 paused, 1 removed" &&
                    !File.Exists(group[0]) && !File.Exists(group[1]) && File.Exists(group[2]) && !File.Exists(group[3]) &&
                    listed.Length == 1 && listed[0] == group[2] && WhyNot(group[2]) == "You removed this item from the list.",
                    (bin ? "Move to Recycle Bin" : "Delete permanently") + ": an item held back goes once resumed after the rest, and one removed stays on the disk and listed" +
                    $" (its buttons {shown}, waited {waited}, counted {counted}, listed {listed.Length}, result {WhyNot(group[2])})");
                pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (bin)
                    foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(folder)).Items)
                        if (item.Present && group.Contains(item.Original)) Check(Core.Recover.RecycleBinList.PutBack(item, out _), "restore recycled test file");
                foreach (string path in group) File.Delete(path);
            }

            await WhatTheBinCannotTake(main, pane, folder, Check);

            // A verification veto aborts the shell batch. Only the unattempted paths may be queued again.
            var reviewed = new[] { "checked.tmp", "changed.tmp", "remaining.tmp" }.Select(name => Path.Combine(folder, name)).ToArray();
            foreach (string path in reviewed) File.WriteAllText(path, "scratch");
            var ok = new List<string>();
            var refused = new List<string>();
            var problem = await Task.Run(() => Core.ShellRecycle.Run(reviewed, IntPtr.Zero,
                (path, recycled) => { if (recycled) ok.Add(path); },
                path => path == reviewed[1] ? throw new IOException("Changed after confirmation.") : true, failed: (path, reason) => refused.Add(path)));
            Check(problem == null && ok.Count == 2 && ok.Contains(reviewed[0]) && ok.Contains(reviewed[2]) &&
                refused.SequenceEqual(new[] { reviewed[1] }) && File.Exists(reviewed[1]),
                "a changed item is refused once and Windows still recycles each remaining verified item once");
            foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(folder)).Items)
                if (item.Present && reviewed.Contains(item.Original)) Check(Core.Recover.RecycleBinList.PutBack(item, out _), "restore verified test file");
            using (var cancelRecycle = new CancellationTokenSource())
            {
                await Task.Run(() => Core.ShellRecycle.Run(reviewed, IntPtr.Zero, null,
                    path => { cancelRecycle.Cancel(); return true; }, failed: (path, reason) => refused.Add(path), stop: cancelRecycle.Token));
                Check(cancelRecycle.IsCancellationRequested && reviewed.All(File.Exists) && refused.Count == 1,
                    "Stop during verification leaves the current and remaining files untouched");
            }
            foreach (string path in reviewed) File.Delete(path);

            void MarkExtra(DuplicatesView page, string keep)
            {
                page.SelectTools.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                page.SelectTools.ContextMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, keep)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                page.SelectTools.ContextMenu.IsOpen = false;
            }
            string duplicatesFolder = Directory.CreateDirectory(Path.Combine(folder, "Copies")).FullName;
            string secondLocation = Directory.CreateDirectory(Path.Combine(folder, "More copies")).FullName;
            string bothLocations = Core.ScanSet.Canonical(new[] { duplicatesFolder, secondLocation });
            var oldDuplicateIndex = await Task.Run(() => Core.Scanning.ScanEngine.Scan(new Core.Scanning.ScanOptions
                { Path = bothLocations, Method = Core.Scanning.ScanMethod.Enumerate }, new Core.Scanning.ScanProgress(), System.Threading.CancellationToken.None));
            state.SetTree(oldDuplicateIndex);
            string[] copies = { Path.Combine(duplicatesFolder, "duplicate-one.txt"), Path.Combine(duplicatesFolder, "duplicate-two.txt") };
            string[] moreCopies = { Path.Combine(secondLocation, "duplicate-three.txt"), Path.Combine(secondLocation, "duplicate-four.txt") };
            foreach (string path in copies)
                using (var file = File.Create(path)) file.SetLength(2 * UI.Controls.SizePicker.Megabyte);
            foreach (string path in moreCopies)
                using (var file = File.Create(path)) file.SetLength(3 * UI.Controls.SizePicker.Megabyte);
            main.ShowView("recover");
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var recover = main.GetView<RecoverView>("recover");
            Rect BoundsOf(FrameworkElement element) => new Rect(element.TranslatePoint(new Point(), main), element.RenderSize);
            var chooseLocation = BoundsOf(recover.ChooseBtn);
            var guideStart = BoundsOf(recover.SearchGuide);
            main.ShowView("dupes");
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var dupes = main.GetView<DuplicatesView>("dupes");
            Check(chooseLocation.Width > 0 && chooseLocation == BoundsOf(dupes.ChooseBtn) && guideStart == BoundsOf(dupes.HowItWorks),
                $"Recover and Duplicates start with the same button and steps at {chooseLocation} / {BoundsOf(dupes.ChooseBtn)}, {guideStart} / {BoundsOf(dupes.HowItWorks)}");
            Check(dupes.ChooseBtn.IsVisible && dupes.ScopeButton.IsVisible && dupes.ScopeButton.Target == null && !dupes.FindBtn.IsEnabled,
                "Duplicates starts with its own empty location picker");
            dupes.SetLocations(duplicatesFolder);
            main.UpdateLayout();
            Check(!dupes.ChooseBtn.IsVisible && dupes.ScopeButton.IsVisible && dupes.ShowOptions.IsVisible && dupes.FindBtn.IsEnabled,
                "Choosing a location enables the search in the compact row");
            Check(dupes.FindBtn.IsVisible && dupes.FindBtn.Style == V.StyleOf("Primary") && dupes.FindTools.Parent == dupes.StartSearch &&
                !main.PaneHeader.IsAncestorOf(dupes.FindBtn), "Find duplicates starts in the center with no search command in the page header");
            dupes.ShowOptions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.UpdateLayout();
            var options = dupes.ShowOptions.ContextMenu.Items.OfType<MenuItem>().ToArray();
            var sizes = Children<UI.Controls.SizePicker>(dupes).Single().Choices.Select(choice => (string)choice.Content).ToArray();
            var switches = options.Skip(sizes.Length).ToArray();
            Check(options.Take(sizes.Length).Select(item => ((string)item.Header).Split(':')[0]).SequenceEqual(sizes) &&
                switches.Select(item => (string)item.Header).SequenceEqual(new[] { "Compare full contents", "Skip system folders", "Use existing scan" }) &&
                switches.All(item => item.IsCheckable) && switches.Select(item => item.IsChecked).SequenceEqual(new[] {
                    !Settings.Current.DuplicatesSamples, dupes.SkipSystem.IsChecked == true, dupes.UseExistingScan.IsChecked == true }) && dupes.LeastSize.Text.Length > 0,
                "the smallest size (" + dupes.LeastSize.Text + ") shows beside the location, and the menu has the sizes and all three search options with their settings");
            dupes.ShowOptions.ContextMenu.IsOpen = false;
            var minimumSize = Children<UI.Controls.SizePicker>(dupes).Single();
            await EditSize(main, minimumSize, accept: true, minimumOnly: true);
            Check(minimumSize.TryRange(out long threshold, out _) && threshold == UI.Controls.SizePicker.Megabyte,
                "Duplicates uses the applied custom minimum");
            Check(new UI.Controls.SizePicker(minimumOnly: true) { Saved = Settings.Current.DuplicatesLeast }.TryRange(out long again, out _) && again == threshold, "and has it again the next time SpaceTide starts");
            dupes.SetLocations(duplicatesFolder);
            dupes.SkipSystem.IsChecked = false; // The generated copies are under AppData on a default Windows installation.
            dupes.Main.Focusable = true;
            Check(await PressEnter(dupes.Main) && !dupes.ScopeButton.IsEnabled, "Enter starts the Duplicate files search");
            for (int i = 0; i < 250 && !dupes.ScopeButton.IsEnabled; i++) await Task.Delay(20);
            Check(dupes.ScopeButton.IsEnabled, "Duplicate files completes the keyboard-started search");
            main.UpdateLayout();   // the final list replaces the live rows when the search finishes
            Check(dupes.ResultSummary.Text.StartsWith("1 set, 2 files") &&
                Children<TextBlock>(dupes).Any(t => t.IsVisible && t.Text == Core.Format.Bytes(2 * UI.Controls.SizePicker.Megabyte)),
                "Duplicate files finds new copies in the first selected location without an Explore refresh");
            Check(AboveList(dupes.SelectTools, dupes.Results, dupes) && AboveList(dupes.Results, dupes.ResultSummary, dupes) && AboveList(dupes.Results, dupes.ClearList, dupes),
                "marking tools above, summary and Clear list below the results");
            Check(AboveList(dupes.Results, dupes.Marked, dupes), "what is marked is said below the results");
            var byKind = dupes.Kinds.Choices.OfType<CheckBox>().First(b => (int)b.Tag == KindFilter.Bit(Core.FileCategory.Video));
            byKind.IsChecked = true;
            Check(dupes.Filters.IsVisible && dupes.Results.Items.Count == 0, "Filtering duplicate sets by kind leaves out unmatched sets.");
            dupes.KindAll.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            dupes.FilterBox.Text = "ext:txt";
            Check(dupes.Results.Items.Count == 3 && dupes.Results.Items.OfType<DupRow>().Count(r => r.TypeText == "TXT file") == 2,
                "The Type column and extension filter show both matching copies together.");
            dupes.FilterBox.Text = "duplicate";
            var declined = AnswerLocationChange(main, false);
            dupes.SetLocations(bothLocations);
            Check(await declined && dupes.Results.Items.Count > 0 && dupes.FilterBox.Text == "duplicate" && dupes.ScopeButton.Target == duplicatesFolder,
                "changing locations warns even without marks, and Cancel preserves the filter, results and location");
            var allowed = AnswerLocationChange(main, true);
            dupes.SetLocations(bothLocations);
            Check(await allowed, "the new locations are accepted only after explaining that the results will be cleared");
            main.UpdateLayout();
            Check(dupes.Results.Items.Count == 0 && !dupes.ClearList.IsVisible && dupes.FindBtn.IsVisible && !dupes.Strip.IsVisible &&
                dupes.FilterBox.Text == "" && !dupes.Panes.SideUseful, "New locations start with an empty duplicate search and no stale filter");
            await dupes.RunSearchForTest();
            Check(dupes.ResultSummary.Text.StartsWith("2 sets, 4 files") &&
                state.Trees.TryGetValue(bothLocations, out var sharedDuplicateIndex) &&
                sharedDuplicateIndex.FindByPath(moreCopies[1]) >= 0 && ReferenceEquals(state.Tree, oldDuplicateIndex),
                "Duplicate files publishes a complete multi-location scan without replacing Explore");

            string laterCopy = Path.Combine(duplicatesFolder, "duplicate-later.txt");
            using (var file = File.Create(laterCopy)) file.SetLength(2 * UI.Controls.SizePicker.Megabyte);
            using (var file = File.OpenWrite(moreCopies[1])) file.WriteByte(1);
            dupes.UseExistingScan.IsChecked = true;
            await dupes.RunSearchForTest();
            Check(dupes.ResultSummary.Text.StartsWith("1 set, 2 files") &&
                dupes.SourceNote.Text.Contains("Using scan from") &&
                state.Trees.TryGetValue(bothLocations, out var reusedDuplicates) && reusedDuplicates.FindByPath(laterCopy) < 0,
                "Duplicate files reuses both cached locations, shows the scan date and checks current contents");
            dupes.UseExistingScan.IsChecked = false;
            string leastBefore = minimumSize.Saved;
            string[] tiny = Enumerable.Range(1, 4).Select(i => Path.Combine(duplicatesFolder, $"tiny-{i}.txt")).ToArray();
            for (int i = 0; i < tiny.Length; i++) File.WriteAllText(tiny[i], i < 2 ? "seven b" : "");
            await dupes.RunSearchForTest();
            Check(dupes.ResultSummary.Text.StartsWith("1 set, 3 files"), "copies under the smallest size are left out");
            dupes.ShowOptions.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var anySize = dupes.ShowOptions.ContextMenu.Items.OfType<MenuItem>().First();
            Check(Equals(anySize.Header, "Any size"), "the menu's first size is Any size");
            anySize.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            dupes.ShowOptions.ContextMenu.IsOpen = false;
            Check(dupes.LeastSize.Text == "Any size" && ((string)dupes.ShowOptions.ToolTip).StartsWith("Any size.") && minimumSize.TryRange(out long none, out _) && none == 0,
                "Any size is chosen in the menu and shown beside the location (" + dupes.LeastSize.Text + ", " + dupes.ShowOptions.ToolTip + ")");
            Check(new UI.Controls.SizePicker(minimumOnly: true) { Saved = Settings.Current.DuplicatesLeast }.TryRange(out none, out _) && none == 0,
                "Any size is there again the next time SpaceTide starts (" + Settings.Current.DuplicatesLeast + ")");
            await dupes.SearchAsChosenForTest();
            Check(dupes.ResultSummary.Text.StartsWith("2 sets, 5 files"), "with Any size the smallest copies are found, and empty files are none (" + dupes.ResultSummary.Text + ")");
            foreach (string path in tiny) File.Delete(path);
            minimumSize.Saved = Settings.Current.DuplicatesLeast = leastBefore;

            await dupes.RunSearchForTest();
            Check(dupes.ResultSummary.Text.StartsWith("1 set, 3 files") &&
                !dupes.SourceNote.Text.Contains("Using scan from"),
                "the current-files search includes a copy added after the shared scan");
            File.Delete(laterCopy);
            using (var file = File.OpenWrite(moreCopies[1])) file.WriteByte(0);
            if (dupes.ResultHeader.IsVisible)
            {
                CheckBox[] Marks() => Children<CheckBox>(dupes.Results).Where(box => box.IsVisible).ToArray();
                dupes.UpdateLayout();
                var marks = Marks();
                Check(!dupes.RemoveBtn.IsEnabled && !dupes.LinkBtn.IsEnabled && marks.Length == 3 && marks.All(box => box.IsChecked == false &&
                    box.DataContext is DupRow row && row.File != null), "only individual copies have checkboxes and actions wait for a mark");
                if (marks.Length == 3)
                {
                    var copy = (DupRow)marks[0].DataContext;
                    marks[0].SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                    dupes.Results.SelectedItem = marks[1].DataContext;
                    Check(copy.Marked && marks[1].IsChecked == false && dupes.RemoveBtn.IsEnabled && dupes.LinkBtn.IsEnabled,
                        "browsing another row leaves the checked copy marked");
                    var header = Children<GridViewColumnHeader>(dupes.Results).Single(h => h.Column == dupes.PathColumn);
                    header.RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
                    dupes.UpdateLayout();
                    marks = Marks();
                    Check(marks.Count(box => box.IsChecked == true && box.DataContext is DupRow row && row.File == copy.File) == 1,
                        "sorting keeps the same copy checked");
                    foreach (var box in marks) box.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                    dupes.UpdateLayout();
                    var kept = marks.Where(box => box.IsChecked == false).ToArray();
                    Check(dupes.RemoveBtn.IsEnabled && kept.Length == 1 && !kept[0].IsEnabled && marks.Count(box => box.IsEnabled) == 2 &&
                        kept[0].DataContext is DupRow keptRow && !keptRow.Marked && keptRow.Status == "Keep" &&
                        dupes.Results.Items.OfType<DupRow>().Count(row => row.File != null && row.Status == "Keep") == 1 &&
                        dupes.Marked.Text.StartsWith("2 copies marked") && dupes.Marked.Text.EndsWith(Core.Format.Bytes(4 * UI.Controls.SizePicker.Megabyte) + " Frees"),
                        "checking every copy leaves the last one unchecked, marked keep and locked, so a checked copy never says keep");
                    var freed = marks.First(box => box.IsChecked == true);
                    freed.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
                    dupes.UpdateLayout();
                    Check(freed.IsEnabled && kept[0].IsEnabled && marks.All(box => box.IsEnabled),
                        "unchecking another copy frees the kept one, to keep that one instead");
                    Check(dupes.ClearMarks.IsVisible && !dupes.Strip.IsAncestorOf(dupes.ClearMarks) &&
                        MainWindow.Area(dupes.ClearMarks, dupes).Right <= MainWindow.Area(dupes.Results, dupes).Right,
                        "Clear marks fits below the list");
                    dupes.ClearMarks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(marks.All(box => box.IsChecked == false) && !dupes.RemoveBtn.IsEnabled && !dupes.LinkBtn.IsEnabled && !dupes.ClearMarks.IsVisible, "Clear marks unchecks the copies and disables their actions");
                    dupes.Results.PickOne(1);
                    ((UIElement)dupes.Results.ItemContainerGenerator.ContainerFromIndex(1)).RaiseEvent(
                        new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    Check(((DupRow)dupes.Results.Items[1]).Marked && dupes.RemoveBtn.IsEnabled, "Space marks the copy the keyboard is on");
                    dupes.ClearMarks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                MarkExtra(dupes, "Newest");
                Check(dupes.RemoveBtn.IsEnabled && dupes.LinkBtn.IsEnabled && Marks().Count(box => box.IsChecked == true) == 2,
                    "the keep rule checks extra copies and enables both actions");
                dupes.UpdateLayout();
                Check(AboveList(dupes.Results, dupes.RemoveBtn, dupes) && AboveList(dupes.Results, dupes.LinkBtn, dupes),
                    "Duplicate removal and hard-link actions sit below the results");
                Check(dupes.FindTools.Parent == dupes.FileSearch && AboveList(dupes.Results, dupes.FindBtn, dupes) && dupes.FindBtn.IsVisible &&
                    MainWindow.Area(dupes.FindBtn, dupes).Right < MainWindow.Area(dupes.RemoveBtn, dupes).Left &&
                    Equals(dupes.FindBtn.Content, "Rescan for duplicates") && dupes.FindBtn.Style == V.StyleOf("ScanAction") && dupes.RemoveBtn.Style == V.StyleOf("Danger"),
                    "the results footer offers Rescan for duplicates beside Delete copies");
                CheckAlignment(dupes, "Marked duplicates");
                await main.Capture(output + ".duplicates.png");
                double previousWidth = main.Width;
                main.Width = main.MinWidth;
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                dupes.ClearMarks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(dupes.SelectTools.IsVisible && dupes.ResultSummary.IsVisible && Math.Abs(dupes.ResultHeader.ActualHeight - UI.Controls.ListTop.Line - UI.Controls.ListTop.BoxLine) < 1 &&
                    Math.Abs(Middle(dupes.SelectTools) - Middle(dupes.Tabs)) <= 2 && dupes.SelectTools.TranslatePoint(new Point(), dupes.Tabs).X >= dupes.Tabs.ActualWidth && AboveList(dupes.Results, dupes.ResultSummary, dupes),
                    "the tabs and the marking tools share one line at minimum width, the count stands under the list");
                double Middle(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), dupes).Y;
                MarkExtra(dupes, "Oldest");
                main.Width = previousWidth;
                await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Check(dupes.Results.Items.OfType<DupRow>().First().Status == "Keep oldest" && Marks().Count(box => box.IsChecked == true) == 2 &&
                    dupes.RemoveBtn.IsEnabled && dupes.LinkBtn.IsEnabled, "the compact marking menu applies the chosen rule and keeps it across resizing");
                bool cancelled = false;
                _ = main.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault();
                    if (dialog == null) return;
                    var cancel = Children<Button>(dialog).FirstOrDefault(b => Equals(b.Content, "Cancel"));
                    if (cancel == null) { dialog.Close(); return; }
                    cancelled = true;
                    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }), DispatcherPriority.Loaded);
                dupes.SetLocations(secondLocation);
                Check(cancelled && Marks().Count(box => box.IsChecked == true) == 2 && dupes.RemoveBtn.IsEnabled,
                    "cancelling a change of locations preserves both marks and the original results");
                dupes.ClearMarks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                dupes.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(dupes.Results.Items.Count == 0 && !dupes.RemoveBtn.IsEnabled && !dupes.LinkBtn.IsEnabled &&
                    copies.All(File.Exists) && moreCopies.All(File.Exists),
                    "Clear list discards duplicate results and selection while preserving the copies on disk");
            }
            dupes.SetLocations(secondLocation);
            await dupes.RunSearchForTest();
            main.UpdateLayout();
            var selectedPaths = dupes.Results.Items.OfType<DupRow>().Where(row => row.File != null).Select(row => row.File.Path);
            Check(selectedPaths.OrderBy(p => p).SequenceEqual(moreCopies.OrderBy(p => p)) && dupes.ResultSummary.Text.StartsWith("1 set, 2 files") &&
                Children<TextBlock>(dupes).Any(t => t.IsVisible && t.Text == Core.Format.Bytes(3 * UI.Controls.SizePicker.Megabyte)),
                "switching locations searches the new selection and discards the first selection's results");
            allowed = AnswerLocationChange(main, true);
            dupes.SetLocations(bothLocations);
            Check(await allowed, "adding another location warns before clearing results");
            await dupes.RunSearchForTest();
            Check(dupes.ResultSummary.Text.StartsWith("2 sets, 4 files") && ReferenceEquals(state.Tree, oldDuplicateIndex),
                "adding a location searches both selections without changing Explore's index");

            MarkExtra(dupes, "Newest");
            var marked = dupes.Results.Items.OfType<DupRow>().Where(row => row.File?.Selected == true).Select(row => row.File.Path).ToArray();
            var generated = copies.Concat(moreCopies).ToArray();
            if (marked.Length != 2 || !marked.All(generated.Contains)) throw new InvalidOperationException("Expected two generated test copies.");
            var answerCopies = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            answerCopies.Tick += (sender, args) =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible);
                if (dialog == null) return;
                if (dialog.Title == "Move 2 marked copies to the Recycle Bin?" &&
                    Children<ListView>(dialog).SelectMany(l => l.Items.OfType<GoingCopy>()).Select(c => c.Path).OrderBy(p => p).SequenceEqual(marked.OrderBy(p => p)))
                    Children<Button>(dialog).Single(b => Equals(b.Content, "Move 2 copies to Recycle Bin")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else dialog.Close();
            };
            answerCopies.Start();
            try
            {
                using (File.Open(marked[0], FileMode.Open, FileAccess.Read, FileShare.None)) await dupes.RecycleForTest();
            }
            finally { answerCopies.Stop(); }
            dupes.UpdateLayout();
            Check(dupes.BackToList.IsVisible && !dupes.Panes.SideShown && !dupes.ClearMarks.IsVisible && dupes.Map.Lighting.IsCompleted,
                "duplicate results use the full width with a way back to the list");
            var told = Children<ListView>(dupes.DoneHost).Single().Items.OfType<GoingCopy>().ToArray();
            bool warned = told.Length == 2 && told[0].Path == marked[0] && told[0].Result.Contains("in use") && told[1].Path == marked[1] && told[1].Done == "Recycled" && told[1].Recycled &&
                dupes.DoneTitle.Text.StartsWith("Moved 1 copy to the Recycle Bin") && dupes.DoneTitle.Text.Contains("1 was skipped");
            var resultFilter = dupes.ResultHeader.Box;
            string originalFilter = dupes.FilterBox.Text;
            resultFilter.Text = Path.GetFileName(marked[0]);
            await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var filtered = Children<ListView>(dupes.DoneHost).Single().Items.OfType<GoingCopy>().ToArray();
            Check(dupes.BackToList.IsVisible && filtered.Length == 1 && filtered[0].Path == marked[0],
                "the results filter narrows the completed run without leaving it");
            dupes.BackToList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(dupes.ResultHeader.Box == dupes.FilterBox && dupes.FilterBox.Text == originalFilter,
                "Back restores the list's own filter");
            Check(dupes.Results.Items.OfType<DupRow>().Count(row => row.File != null) == 2, "going back lists the set whose copy was skipped, without the one that is gone");
            Check(warned && generated.All(path => File.Exists(path) == (path != marked[1])),
                "Duplicates identifies the locked copy and recycles just the verified copy in the other group");
            foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(folder)).Items)
                if (item.Present && marked.Contains(item.Original)) Check(Core.Recover.RecycleBinList.PutBack(item, out _), "restore recycled duplicate");

            dupes.ClearMarks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await FoldersSideBySide(main, folder, Check);

            // The menu of a file in the action log opens its folders first (each greyed out once its folder is gone), then copies its paths.
            Core.ErrorLog.Seen();   // (with new errors it opens the error log)
            main.NavLogs.IsChecked = true;
            var log = main.GetView<LogView>("log");
            string logMenu = await log.ItemMenuForTest();
            Check(main.StatusBar.IsAncestorOf(main.NavLogs) && main.NavLogs.IsVisible && log.IsVisible, "the status line opens the action log");
            Check(!logMenu.StartsWith("wrong", StringComparison.Ordinal),
                "a file's menu in the action log opens the original and the other folder before copying paths: " + logMenu);
            main.ShowView("delete");

            await FinderScans(main, folder, Check);
            await PickNamesFromLinux(main, Check);
            state.SetTree(previous, previousFolder);
            if (File.Exists(topFile)) File.Delete(topFile);
            if (File.Exists(nestedFile)) File.Delete(nestedFile);
            if (Directory.Exists(nested)) Directory.Delete(nested);
            File.Delete(outsider);
            File.Delete(unlisted);
            foreach (string path in copies) File.Delete(path);
            Directory.Delete(duplicatesFolder);
            foreach (string path in moreCopies) File.Delete(path);
            Directory.Delete(secondLocation);
            Directory.Delete(other);
            foreach (string path in files) if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(samples)) Directory.Delete(samples);
            if (Directory.Exists(emptyFolder)) Directory.Delete(emptyFolder);
            Directory.Delete(folder);
            bool passed = !report.Any(s => s.StartsWith("FAIL"));
            report.Add(passed ? "DELETE PANE PASSED" : "DELETE PANE FAILED");
            File.WriteAllLines(output + ".delete.txt", report);
            return passed;
        }

        internal static void CapturePicker(FrameworkElement card, Window finder, string path)
        {
            var dpi = VisualTreeHelper.GetDpi(card);
            var transform = card.TransformToAncestor(finder);
            var size = transform.TransformBounds(new Rect(card.RenderSize)).Size;
            var visual = new DrawingVisual();
            using (var drawing = visual.RenderOpen())
                drawing.DrawRectangle(new VisualBrush(card), null, new Rect(size));
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX),
                (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY,
                PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(path)) png.Save(file);
        }

        // With a tiny file selected, zooming back out should leave a map to pick the next file from.
        static async Task CheckMapColors(MainWindow main, DeleteFilesView pane, string folder, string output, Action<bool, string> check)
        {
            var builder = new Core.TreeBuilder(8, 256, false);
            int root = builder.AddNode(-1, folder, Core.NodeFlags.Directory);
            int samples = builder.AddNode(root, "Samples", Core.NodeFlags.Directory);
            int small = builder.AddNode(samples, "top.tmp", Core.NodeFlags.None);
            int large = builder.AddNode(root, "Movie.mp4", Core.NodeFlags.None);
            int other = builder.AddNode(root, "Pictures.zip", Core.NodeFlags.None);
            builder.Size[small] = builder.Alloc[small] = new FileInfo(Path.Combine(folder, "Samples", "top.tmp")).Length;
            builder.Size[large] = builder.Alloc[large] = new FileInfo(Path.Combine(folder, "Movie.mp4")).Length;
            builder.Size[other] = builder.Alloc[other] = 4 << 20;
            var scan = Core.FileTree.Build(builder, root, folder);
            AppState.I.SetTree(scan);
            var map = pane.Map;
            var chart = map.ChartForTest;
            async Task Draw()
            {
                await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await chart.Lighting;
                await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            // Replacing a scan queues a map update. Changing pages in the same turn must leave that work
            // for the next time Delete is visible, even with a long list of paths to look up.
            main.ShowView("home");
            await Draw();
            check(!pane.IsVisible && map.Tree != scan, "a queued map refresh waits while Delete is hidden");
            main.ShowView("delete");
            await Draw();
            check(pane.IsVisible && map.Tree == scan, "returning to Delete draws the new scan");
            map.ClickForTest(large);
            for (int i = 0; i < 200 && pane.Files.Items.Count != 1; i++) await Task.Delay(20);
            await Draw();
            map.Open(samples);
            map.ClickForTest(small);
            for (int i = 0; i < 200 && pane.Files.Items.Count != 2; i++) await Task.Delay(20);
            await Draw();
            check(chart.Zoomed && chart.LeafArea(small) > 0.9 && map.Title == "Where the listed items are",
                "the selected file is highlighted inside its folder");
            map.Open(root);
            await Draw();
            await main.Capture(output + ".map.png", pane);
            check(!chart.Zoomed && chart.LeafArea(large) > 0.4 && chart.ShowsLight && map.Title == "Add from the map" &&
                pane.Picked.Batch<Core.FileErasure.Target>().Select(item => item.Path).SequenceEqual(new[] { scan.GetPath(small) }),
                "zooming out past the selected file keeps the map in color without changing the deletion selection");
            map.RestForTest = false;
            await Draw();
            check(chart.LeafArea(small) > 0.9 && chart.LeafArea(large) == 0 && map.Title == "Where the listed items are",
                "hiding everything else still isolates the selected file");
            map.RestForTest = true;
            await Draw();
            map.ClickForTest(large);
            await Draw();
            check(map.Title == "Where the listed items are" && chart.ShowsLight && pane.Files.Items.Count == 2 &&
                pane.Picked.Batch<Core.FileErasure.Target>().Select(item => item.Path).SequenceEqual(new[] { scan.GetPath(large) }),
                "clicking a visible tile restores highlighting without adding a duplicate");
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            // The map follows the list into its folder, and out again with the last item; a folder opened by hand it leaves open.
            bool Whole() => map.ZoomFolderForTest == root && !chart.Zoomed && chart.ShowsLight && map.Title == "Add from the map";
            async Task Remove(string path)
            {
                pane.Picked.Choose(path);
                pane.Files.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), 0, Key.Delete) { RoutedEvent = Keyboard.KeyDownEvent });
                await Draw();
            }
            await Draw();
            map.Open(samples);
            var (way, instead) = pane.ToBin.IsChecked == true ? (pane.ToBin, pane.ForGood) : (pane.ForGood, pane.ToBin);
            foreach (var choice in new[] { instead, way })
            {
                choice.IsChecked = true;   // (the page works out its figures and the map anew)
                await Draw();
            }
            check(chart.Zoomed && map.ZoomFolderForTest == samples, "with nothing listed the map stays in the folder that was opened on it");
            map.Open(root);
            await pane.AddPaths(new[] { scan.GetPath(small) });
            await Draw();
            bool followed = map.ZoomFolderForTest == samples;
            await Remove(scan.GetPath(small));
            await main.Capture(output + ".map-empty.png", pane);
            check(followed && pane.Picked.Total == 0 && Whole(), "removing the last item shows the whole map again");
            await pane.AddPaths(new[] { scan.GetPath(small) });
            await Draw();
            followed = map.ZoomFolderForTest == samples;
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Draw();
            check(followed && Whole(), "Clear list shows the whole map again");
            string later = Path.Combine(folder, "Later.txt");
            File.WriteAllText(later, "not in the scan");
            try
            {
                await pane.AddPaths(new[] { scan.GetPath(small), later });
                await Draw();
                pane.Picked.Choose(later);
                await Draw();
                check(pane.Picked.Total == 2 && map.ZoomFolderForTest == samples, "choosing an item that is not in the scan leaves the map where it is");
                await Remove(scan.GetPath(small));
                check(pane.Picked.Total == 1 && Whole(), "with only items left that are not in the scan the whole map is shown again");
            }
            finally { File.Delete(later); }
            pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static async Task CheckRenameDrive(MainWindow main, Action<bool, string> check, string output)
        {
            const string drive = @"Q:\", other = @"R:\", target = drive + "|" + other;
            const Core.NodeFlags dir = Core.NodeFlags.Directory;
            var builder = new Core.TreeBuilder(12, 256, false);
            int root = builder.AddNode(-1, drive, dir);
            builder.AddNode(root, "$RECYCLE.BIN", dir);
            builder.AddNode(root, "System Volume Information", dir);
            builder.AddNode(root, "Linked", dir | Core.NodeFlags.Junction);
            int system = builder.AddNode(root, "System", dir | Core.NodeFlags.System);
            builder.AddNode(system, "Child", dir);
            builder.AddNode(root, "Photos", dir);
            builder.AddNode(root, "Music", dir);
            int file = builder.AddNode(root, "sample.txt", Core.NodeFlags.None);
            builder.Size[file] = builder.Alloc[file] = 100;
            var first = Core.FileTree.Build(builder, root, drive);
            builder = new Core.TreeBuilder(1, 32, false);
            int second = builder.AddNode(-1, other, dir);
            var tree = Core.FileTree.Combine(new[] { (first, root, drive), (Core.FileTree.Build(builder, second, other), second, other) },
                target, Core.SizeMetric.OnDisk, 30);
            var scans = AppState.I.Trees;
            scans.TryGetValue(target, out var previous);
            scans[target] = tree;
            try
            {
                foreach (bool listed in new[] { false, true })
                {
                    var picker = ScanSetDialog.AddItems(main, target, listed ? new[] { drive + "Music" } : null, deleting: false);
                    var answer = main.Dispatcher.InvokeAsync(async () =>
                    {
                        var window = main.OwnedWindows.OfType<Window>().Single(Adding);
                        try
                        {
                            var list = Children<ListView>(window).Single();
                            for (int i = 0; i < 150 && list.Items.Count == 0; i++) await Task.Delay(20);
                            window.UpdateLayout();
                            var add = AddButton(window);
                            var row = list.Items.Cast<object>().Single(item => RowName(item) == drive);
                            var container = (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(row);
                            check(Children<UI.Controls.ItemIcon>(container).Single().Symbol.Shape == Visuals.Icon("ItemDrive") &&
                                Children<TextBlock>(container).Any(t => t.IsVisible && t.Text == "Contents only"),
                                "a drive keeps its kind and offers only its contents for renaming");
                            // A drive stands for what is in it: its files at first, without a word about what can't be done.
                            bool ticked = Tick(list, row);
                            await Counted(add);
                            window.UpdateLayout();
                            string[] Warnings() => Children<TextBlock>(window).Where(t => t.IsVisible && t.Name == "Detail" && t.Text.Length > 0 && Equals((t.Foreground as SolidColorBrush)?.Color, (window.TryFindResource("Text") as SolidColorBrush)?.Color)).Select(t => t.Text).ToArray();
                            check(ticked && Chosen(window) == 1 && Equals(add.Content, "Add 1 item") && add.IsEnabled && Chose(window, "The folder itself") == null &&
                                Chose(window, "Files inside") == true && Chose(window, "Include subfolders") == true && Warnings().Length == 0,
                                "a drive adds the files on it, has no choice for the drive itself and no warning");
                            Choose(window, "Files inside", false);
                            await Counted(add);
                            check(!add.IsEnabled && Chose(window, "Files inside") == false && Warnings().SequenceEqual(new[] { "Nothing is chosen for this drive." }),
                                "with every choice of a drive unticked it adds nothing and says so");
                            string mode = listed ? "Folders inside with subfolders" : "Folders inside";
                            Choose(window, "Folders inside", true);
                            Choose(window, "Include subfolders", listed);
                            await Counted(add);
                            for (int i = 0; i < 150 && !add.IsEnabled; i++) await Task.Delay(20);
                            check(add.IsEnabled && Equals(add.Content, "Add 2 items"), mode + " counts only eligible folders");
                            window.UpdateLayout();
                            if (!listed) CapturePicker(picker.Card, window, output + ".drive.png");
                            await Accept(window);
                        }
                        finally { if (window.IsVisible) window.Close(); }
                    }).Task.Unwrap();
                    picker.Show();
                    await answer;
                    var paths = picker.Search.Selected.Select(tree.GetPath);
                    check(new HashSet<string>(paths).SetEquals(new[] { drive + "Photos", listed ? drive + @"System\Child" : drive + "Music" }),
                        "drive contents skip protected and listed folders, retaining eligible children");
                }
            }
            finally
            {
                if (previous == null) scans.Remove(target);
                else scans[target] = previous;
            }
        }

        // Linux takes any character but "/" in a name. No path call does, and ticking such a row must not fail over it.
        static async Task PickNamesFromLinux(MainWindow main, Action<bool, string> check)
        {
            const string drive = @"Q:\";
            var builder = new Core.TreeBuilder(8, 256, false);
            int root = builder.AddNode(-1, drive, Core.NodeFlags.Directory);
            int folder = builder.AddNode(root, "what \"else\"", Core.NodeFlags.Directory);
            foreach (var (parent, name) in new[] { (folder, "a|b.txt"), (folder, "plain.txt"), (root, "c<d>.txt") })
            {
                int file = builder.AddNode(parent, name, Core.NodeFlags.None);
                builder.Size[file] = builder.Alloc[file] = 100;
            }
            var tree = Core.FileTree.Build(builder, root, drive);
            var scans = AppState.I.Trees;
            scans.TryGetValue(drive, out var previous);
            scans[drive] = tree;
            try
            {
                foreach (bool deleting in new[] { false, true })
                {
                    var picker = ScanSetDialog.AddItems(main, drive, null, deleting);
                    var answer = main.Dispatcher.InvokeAsync(async () =>
                    {
                        var window = main.OwnedWindows.OfType<Window>().Single(Adding);
                        try
                        {
                            var list = Children<ListView>(window).Single();
                            for (int i = 0; i < 150 && list.Items.Count == 0; i++) await Task.Delay(20);
                            window.UpdateLayout();
                            bool ticked = list.Items.Count == 2 && list.Items.Cast<object>().ToArray().All(row => Tick(list, row));
                            var add = AddButton(window);
                            await Counted(add);
                            check(ticked && Chosen(window) == 2 && Equals(add.Content, "Add 2 items"),
                                (deleting ? "Delete" : "Rename") + " takes a folder and a file whose names only Linux writes from the list (" + add.Content + ")");
                            var search = Children<UI.Controls.SearchBox>(window).Single();
                            search.Text = "b.txt";
                            for (int i = 0; i < 150 && list.Items.Count != 1; i++) await Task.Delay(20);
                            object found = list.Items.Count == 1 ? list.Items[0] : null;
                            check(found != null && RowName(found) == "a|b.txt" && Equals(found.GetType().GetProperty("Where").GetValue(found), "what \"else\""),
                                "... and a search finds what is in that folder, and says so");
                        }
                        finally { if (window.IsVisible) window.Close(); }
                    }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                    picker.Show();
                    await answer;
                }
            }
            finally
            {
                if (previous == null) scans.Remove(drive);
                else scans[drive] = previous;
            }
        }

        /// <summary>Two folders with the same files: found, compared, and the copies of one of them handed to Delete.</summary>
        static async Task FoldersSideBySide(MainWindow main, string scratch, Action<bool, string> check)
        {
            var page = main.GetView<DuplicatesView>("dupes");
            var delete = main.GetView<DeleteFilesView>("delete");
            string first = Directory.CreateDirectory(Path.Combine(scratch, "Alike first")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(scratch, "Alike second")).FullName;
            foreach (string place in new[] { first, second })
                foreach (int size in new[] { 4, 5 })
                    using (var file = File.Create(Path.Combine(place, size + ".bin"))) file.SetLength(size * UI.Controls.SizePicker.Megabyte);
            using (var file = File.Create(Path.Combine(first, "alone.bin"))) file.SetLength(UI.Controls.SizePicker.Megabyte);
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 250 && !done(); i++) await Task.Delay(20);
                return done();
            }

            main.ShowView("dupes");
            var replace = AnswerLocationChange(main, true);
            page.SetLocations(Core.ScanSet.Canonical(new[] { first, second }));
            check(await replace, "a completed run with no marks still asks before moving on to different folders");
            await page.RunSearchForTest();
            var all = page.Results.Items.Cast<DupRow>().Select(row => (row.Group, row.File)).ToArray();
            page.FilterBox.Text = "5.bin";
            var five = all.Where(row => row.Group.Size == 5L * UI.Controls.SizePicker.Megabyte).ToArray();
            check(all.Length == 6 && five.Length == 3 && page.Results.Items.Cast<DupRow>().Select(row => (row.Group, row.File)).SequenceEqual(five),
                "a name in one set shows just its heading and both copies");
            page.FilterBox.Clear();
            check(page.Results.Items.Cast<DupRow>().Select(row => (row.Group, row.File)).SequenceEqual(all),
                "clearing the filter restores every set and copy in the same order");
            page.FoldersTab.IsChecked = true;
            check(await Until(() => page.CompareBtn.IsEnabled && page.CompareBtn.IsVisible) && page.ResultSummary.Text.StartsWith("1 set, 2 folders, " + Core.Format.Bytes(9 * UI.Controls.SizePicker.Megabyte)),
                "the tab Folders lists two folders with the same files as one set, with what one of them takes");
            page.CompareBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => Children<FolderCompare>(page).Any(view => view.IsVisible));
            var compare = Children<FolderCompare>(page).Single();
            string[] states = compare.List.Items.OfType<FolderCompare.Line>().Select(line => line.State).ToArray();
            check(compare.AlikeText.Text == "90% alike" && states.Length == 3 && states[0].StartsWith("Only ") && states.Skip(1).All(state => state == "Same"),
                "comparing them lists every file of both, what differs first");
            page.FilterBox.Text = "size:>3mb";
            check(await Until(() => compare.List.Items.Count == 2) && compare.List.Items.Cast<FolderCompare.Line>().All(line => line.State == "Same"),
                "a size range selects the two shared files");
            page.FilterBox.Text = "ext:bin size:<2mb";
            check(await Until(() => compare.List.Items.Count == 1) && ((FolderCompare.Line)compare.List.Items[0]).State.StartsWith("Only "),
                "a file extension and a size together select the file on one side");
            page.FilterBox.Text = "/^" + System.Text.RegularExpressions.Regex.Escape(Core.Format.Bytes(4L * UI.Controls.SizePicker.Megabyte)) + "$/";
            check(await Until(() => compare.List.Items.Count == 1 && ((FolderCompare.Line)compare.List.Items[0]).Left == "4.bin"),
                "an expression also matches the size as shown");
            page.FilterBox.Clear();
            check(await Until(() => compare.List.Items.Count == 3), "clearing the filter brings all the compared files back");
            compare.DeleteMenu().Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            string right = compare.RightPath.Path;
            bool listed = await Until(() => delete.IsVisible && delete.Files.Items.Count == 2);
            check(listed && delete.Files.Items.Cast<UI.Controls.QueueRow>().All(row => Core.ScanSet.Contains(right, row.Path)) && Directory.GetFiles(first).Length + Directory.GetFiles(second).Length == 5,
                "the same files of one folder go to the list of Delete, and nothing is deleted yet");
            delete.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            page.FilesTab.IsChecked = true;
            Directory.Delete(first, true);
            Directory.Delete(second, true);
        }

        /// <summary>An item whose path is too long for the Recycle Bin stays where it is, on the page and in a scan, until its
        /// permanent deletion is confirmed.</summary>
        static async Task WhatTheBinCannotTake(MainWindow main, DeleteFilesView pane, string folder, Action<bool, string> check)
        {
            string easy = Path.Combine(folder, "easy.tmp"), deep = Path.Combine(folder, new string('a', 120)), hard = Path.Combine(deep, new string('b', 120), "hard.tmp");
            Directory.CreateDirectory(@"\\?\" + Path.GetDirectoryName(hard));
            foreach (string path in new[] { easy, hard }) File.WriteAllText(@"\\?\" + path, "scratch");
            string told = null;
            var answers = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            answers.Tick += (s, e) =>
            {
                var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
                if (dialog == null) return;
                var yes = Children<Button>(dialog).FirstOrDefault(b => Equals(b.Content, "Move 2 files to Recycle Bin"));
                if (yes != null) { yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return; }
                told = dialog.Title + " " + string.Join(" ", Children<TextBlock>(dialog).Select(t => t.Text));
                dialog.Close();
            };
            bool OnlyHardLeft()
            {
                bool left = !File.Exists(easy) && File.Exists(@"\\?\" + hard);
                foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(folder)).Items)
                    if (item.Present && item.Original == easy) left &= Core.Recover.RecycleBinList.PutBack(item, out _);
                return left && File.Exists(easy);
            }
            var earlier = (AppState.I.Tree, AppState.I.FolderTarget);
            answers.Start();
            try
            {
                await pane.AddPaths(new[] { easy, hard });
                pane.Choose(Core.FileErasure.Method.Recycle);
                pane.Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 500 && File.Exists(easy); i++) await Task.Delay(20);
                for (int i = 0; i < 500 && (main.HasActiveWork || !pane.Retry.IsVisible); i++) await Task.Delay(20);
                var row = pane.Picked.Outcome?.Rows().Cast<UI.Controls.OutcomeRow>().FirstOrDefault(one => one.Path == hard);
                var listed = pane.Listed.Select(item => item.Path).ToArray();
                string why = $" (asked {told ?? "nothing"}; listed {listed.Length}; button {pane.Retry.Content}; reason {row?.Why})";
                check(OnlyHardLeft() && told == null && listed.Length == 1 && listed[0] == hard && row?.Why == Core.ShellRecycle.TooLong &&
                    pane.Retry.Content is string retry && retry.StartsWith("Delete 1 "), "Delete keeps what the Recycle Bin cannot take, with the reason" + why);
                pane.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                told = null;
                var scan = await Task.Run(() => Core.Scanning.ScanEngine.Scan(new Core.Scanning.ScanOptions
                    { Path = folder, Method = Core.Scanning.ScanMethod.Enumerate }, new Core.Scanning.ScanProgress(), CancellationToken.None));
                AppState.I.SetTree(scan);
                int gone = scan.FindByPath(easy), stays = scan.FindByPath(hard);
                Actions.Recycle(main, scan, new[] { gone, stays }, ask: false);
                for (int i = 0; i < 500 && told == null; i++) await Task.Delay(20);
                await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                check(OnlyHardLeft() && told != null && told.StartsWith("Delete 1 file permanently?") && told.Contains(Core.ShellRecycle.TooLong) && !scan.IsAlive(gone) && scan.IsAlive(stays),
                    "a scan keeps what the Recycle Bin cannot take, and nothing is deleted without a yes (asked " + (told ?? "nothing") + ")");
            }
            finally
            {
                answers.Stop();
                AppState.I.SetTree(earlier.Tree, earlier.FolderTarget);
                File.Delete(easy);
                Directory.Delete(@"\\?\" + deep, true);
            }
        }

        static async Task FinderScans(MainWindow main, string scratch, Action<bool, string> check)
        {
            var state = AppState.I;
            var original = state.Tree;
            string originalFolder = state.FolderTarget;
            string first = Directory.CreateDirectory(Path.Combine(scratch, "Finder first")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(scratch, "Finder second")).FullName;
            string target = Core.ScanSet.Canonical(new[] { first, second });
            string absent = Path.Combine(scratch, "Finder missing");
            string withMissing = Core.ScanSet.Canonical(new[] { first, second, absent });
            string one = Path.Combine(first, "one.txt");
            string two = Path.Combine(second, "two.txt");
            string later = Path.Combine(second, "later.txt");
            var tied = Enumerable.Range(0, 41).Select(i => Path.Combine(first, $"tied-{i}.tmp")).ToArray();
            File.WriteAllText(one, "one");
            File.WriteAllText(two, "two");

            string data = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            bool disabled = Settings.Disabled;
            var method = Settings.Current.ScanWith;
            bool reopen = Settings.Current.ReopenLastScan;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "finder-data"));
            Settings.Disabled = false;
            Settings.Current.ScanWith = Core.Scanning.ScanMethod.Enumerate;
            Settings.Current.ReopenLastScan = true;

            async Task<Core.FileTree> Find(Func<Window, FindFilesDialog, Task> interact)
            {
                var picker = ScanSetDialog.AddItems(main, target, null, deleting: false);
                var interaction = main.Dispatcher.InvokeAsync(async () =>
                {
                    var window = main.OwnedWindows.OfType<Window>().FirstOrDefault(Adding);
                    if (window == null) { check(false, "the multi-location finder opens"); return; }
                    try { await interact(window, picker.Search); }
                    finally { window.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                picker.Show();
                await interaction;
                return picker.Search.Tree;
            }

            async Task WaitFor(Func<bool> done)
            {
                for (int i = 0; i < 250 && !done(); i++) await Task.Delay(20);
            }

            try
            {
                var options = Settings.Current.ScanOptionsFor(target);
                var parts = new[] { first, second };
                foreach (var path in parts)
                {
                    var part = Settings.Current.ScanOptionsFor(path);
                    var indexed = await Task.Run(() => Core.Scanning.ScanEngine.Scan(part, new Core.Scanning.ScanProgress(), default));
                    state.Trees[path] = indexed;
                    if (path == first)
                    {
                        var partial = await ToolFileSource.OpenIndex(options, null, saved: false, default);
                        check(partial.Missing == second && partial.Parts.Count == 1 && partial.Parts[0].Tree == indexed,
                            "only the unscanned location needs a disk read");
                        var supplement = Settings.Current.ScanOptionsFor(partial.Missing);
                        var fresh = await Task.Run(() => partial.Scan(target, supplement, new Core.Scanning.ScanProgress(), default));
                        check(fresh.Target == second && partial.Tree.FindByPath(one) >= 0 && partial.Tree.FindByPath(two) >= 0,
                            "one new scan completes the selection without relabeling the older results");
                    }
                }
                var incomplete = Core.FileTree.Combine(parts.Select(path => (state.Trees[path], state.Trees[path].Root, path)).ToArray(),
                    withMissing, options.Metric, options.RecentDays);
                incomplete.MissingParts = new[] { absent };
                state.SetTree(incomplete);
                var add = ScanSetDialog.AddItems(main, withMissing, null, deleting: false);
                var dismiss = main.Dispatcher.InvokeAsync(async () =>
                {
                    var window = main.OwnedWindows.OfType<Window>().Single(Adding);
                    try
                    {
                        await WaitFor(() => Children<Button>(window).Any(b => b.IsVisible && Equals(b.Content, "Scan now")));
                        check(add.Search?.Source == withMissing && Children<TextBlock>(window).Any(t => t.IsVisible &&
                            t.Text.Contains("Scan now") && t.Text.Contains("Finder missing")),
                            "locations scanned but for one offer to read only that one");
                        Children<Button>(window).Single(b => Equals(b.ToolTip, "Close (Esc)")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        check(!window.IsVisible, "the header closes Add without starting a scan");
                    }
                    finally { if (window.IsVisible) window.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                add.Show();
                await dismiss;
                state.SetTree(original, originalFolder);
                state.Trees.Remove(withMissing);
                File.WriteAllText(later, "after both scans");
                await Find(async (window, finder) =>
                {
                    await WaitFor(() => finder.Tree != null && Children<ListView>(window).Single().Items.Count > 0);
                    check(finder.Tree?.FindByPath(one) >= 0 && finder.Tree.FindByPath(two) >= 0 && finder.Tree.FindByPath(later) < 0 &&
                        Children<TextBlock>(window).Any(t => t.IsVisible && t.Text.StartsWith("Oldest scan from ")),
                        "the finder joins independent scans without another disk scan and displays their oldest date");
                });
                File.Delete(later);
                foreach (var path in parts) state.Trees.Remove(path);

                using (var let = new System.Threading.ManualResetEventSlim())
                {
                    bool reached = false;
                    Core.Scanning.ScanEngine.StartedForTests = path => { if (path == second && !let.IsSet) { reached = true; let.Wait(10_000); } };
                    await Find(async (window, finder) =>
                    {
                        Button Reads(string words) => Children<Button>(window).SingleOrDefault(b => b.IsVisible && b.IsEnabled && Equals(b.Content, words));
                        await WaitFor(() => Reads("Scan now") != null);
                        Reads("Scan now").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await WaitFor(() => reached);
                        Reads("Stop scan").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        let.Set();
                        await WaitFor(() => Reads("Scan now") != null);
                        check(finder.Tree == null && state.Trees.TryGetValue(target, out var kept) && kept.MissingParts.SequenceEqual(new[] { second }) && kept.FindByPath(one) >= 0 &&
                            Children<TextBlock>(window).Any(t => t.IsVisible && t.Text.StartsWith("Choose Scan now") && t.Text.Contains("Finder second")),
                            "a stopped read of two locations keeps the finished one and offers to read the other");
                        Reads("Scan now").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await WaitFor(() => finder.Tree != null);
                        check(finder.Tree?.FindByPath(one) >= 0 && finder.Tree.FindByPath(two) >= 0 && state.Trees.ContainsKey(second),
                            "reading on after a stop reads only what was missing");
                    });
                    Core.Scanning.ScanEngine.StartedForTests = null;
                    // (they are saved one after another behind the page: the last one is there once all of them are)
                    await WaitFor(() => File.Exists(Core.ScanCache.FileFor(second)));
                    foreach (var path in new[] { second, target }) state.Trees.Remove(path);
                    foreach (var path in new[] { second, target }) File.Delete(Core.ScanCache.FileFor(path));
                }

                var scanned = await Find(async (window, finder) =>
                {
                    check(finder.Tree == null, "nothing is scanned until it is asked for");
                    await StartUncached(window, check);
                    var list = Children<ListView>(window).Single();
                    await WaitFor(() => finder.Tree != null && list.Items.Count > 0);
                    check(finder.Tree?.FindByPath(one) >= 0 && finder.Tree.FindByPath(two) >= 0,
                        "the finder scans both uncached locations");
                });
                check(scanned != null && state.Trees.TryGetValue(target, out var cached) && ReferenceEquals(cached, scanned) &&
                    ReferenceEquals(state.Tree, original) && state.FolderTarget == originalFolder,
                    "the scan enters the shared cache without moving Explore");

                File.WriteAllText(later, "new");
                var refreshed = await Find(async (window, finder) =>
                {
                    var list = Children<ListView>(window).Single();
                    await WaitFor(() => finder.Tree != null && list.Items.Count > 0);
                    check(scanned != null && ReferenceEquals(scanned, finder.Tree) && finder.Tree.FindByPath(later) < 0,
                        "reopening the finder reuses the cached set");
                    var refresh = Children<Button>(window).Single(b => Equals(b.Content, "Refresh scan"));
                    Children<UI.Controls.SearchBox>(window).Single().Text = Path.GetFileName(one);
                    await WaitFor(() => list.Items.Count == 1 && RowName(list.Items[0]) == Path.GetFileName(one));
                    bool marked = list.Items.Count == 1 && Tick(list, list.Items[0]);
                    refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    check(Equals(refresh.Content, "Stop scan") && Loading.GetShowBar(window),
                        "refresh starts a stoppable scan with an activity indicator");
                    await WaitFor(() => Equals(refresh.Content, "Refresh scan") && list.Items.Count > 0);
                    // What was marked is found again by its path, so no pick points into the scan that was replaced.
                    check(marked && finder.Tree?.FindByPath(later) >= 0 && !ReferenceEquals(finder.Tree, scanned) && Chosen(window) == 1 &&
                        finder.Selected.SequenceEqual(new[] { finder.Tree.FindByPath(one) }),
                        "a full refresh discovers new files and finds the items to add again in the new scan");
                });
                await main.OpenLocations("explore", target);
                check(refreshed != null && ReferenceEquals(state.Tree, refreshed), "Explore opens the scan from the finder without scanning again");

                Core.FileTree saved = null;
                await WaitFor(() =>
                {
                    saved = Core.ScanCache.LoadComplete(target, refreshed?.Metric ?? Core.SizeMetric.OnDisk, Settings.Current.RecentDays);
                    return saved?.FindByPath(later) >= 0;
                });
                check(saved?.FindByPath(later) >= 0, "the refreshed set is saved to disk");

                File.Delete(later);
                state.SetTree(original, originalFolder);
                state.Trees.Remove(target);
                var childOptions = Settings.Current.ScanOptionsFor(second);
                var child = await Task.Run(() => Core.Scanning.ScanEngine.Scan(childOptions, new Core.Scanning.ScanProgress(), default));
                var setTime = saved?.ScannedAt ?? DateTime.Now;
                child.ScannedAt = setTime.AddMinutes(-1);
                var remembered = state.Trees.ToArray();
                try
                {
                    state.SetTree(child);
                    state.Trees[second] = child;
                    state.Trees[target] = saved;
                    var latest = ToolFileSource.FindIndexed(second, null, out int[] latestRoots);
                    check(latest == saved && saved != null && latestRoots.SequenceEqual(new[] { saved.FindByPath(second) }) &&
                        latest.FindByPath(later) >= 0 && await ToolFileSource.Read(second, default) == saved,
                        "a newer open scan of the set takes precedence over an older scan of a single folder");
                    check(ToolFileSource.FindIndexed(second, child, out _) == child,
                        "the finder keeps its own scan when moving within it");
                    child.ScannedAt = setTime;
                    check(ToolFileSource.FindIndexed(second, null, out _) == child,
                        "the exact scan wins when both open scans have the same date");
                }
                finally
                {
                    // SetTree remembers a folder under its drive too.
                    state.SetTree(original, originalFolder);
                    state.Trees.Clear();
                    foreach (var pair in remembered) state.Trees[pair.Key] = pair.Value;
                }
                child.ScannedAt = setTime.AddMinutes(-1);
                Core.ScanCache.Save(child);
                var disabledCache = await ToolFileSource.OpenIndex(childOptions, null, saved: false, default);
                var savedParent = await ToolFileSource.OpenIndex(childOptions, null, saved: true, default);
                check(savedParent.Tree?.Target == target && savedParent.Tree.FindByPath(later) >= 0,
                    "a newer scan of the set takes precedence over an older scan of one folder");
                check(disabledCache.Tree == null && savedParent.Tree?.FromCache == true &&
                    savedParent.Roots.SequenceEqual(new[] { savedParent.Tree.FindByPath(second) }) && savedParent.Tree.FindByPath(later) >= 0,
                    "saved scan reuse respects the setting and limits a wider scan to the chosen folder");
                child.ScannedAt = setTime.AddMinutes(1);
                Core.ScanCache.Save(child);
                var savedChild = await ToolFileSource.OpenIndex(childOptions, null, saved: true, default);
                check(savedChild.Tree?.FromCache == true && savedChild.Tree.Target == second &&
                    savedChild.Roots.SequenceEqual(new[] { savedChild.Tree.Root }) && savedChild.Tree.FindByPath(later) < 0,
                    "a newer scan of just that folder wins when the saved set is older");
                File.Delete(Core.ScanCache.FileFor(second));
                await Find(async (window, finder) =>
                {
                    var list = Children<ListView>(window).Single();
                    await WaitFor(() => finder.Tree != null && list.Items.Count > 0);
                    var refresh = Children<Button>(window).Single(b => Equals(b.Content, "Refresh scan"));
                    var scanTime = Children<TextBlock>(window).FirstOrDefault(t => t.IsVisible &&
                        t.Text.StartsWith("Using scan from ", StringComparison.Ordinal));
                    check(finder.Tree?.FromCache == true && finder.Tree.FindByPath(later) >= 0 && scanTime != null &&
                        ReferenceEquals(scanTime.Parent, refresh.Parent) &&
                        scanTime.TranslatePoint(new Point(scanTime.ActualWidth, 0), refresh).X <= 0,
                        "the finder reopens the saved scan and shows its date beside Refresh scan");
                });
                state.Trees.Remove(target);
                await main.OpenLocations("explore", target);
                check(state.Tree?.FromCache == true && state.Tree.FindByPath(later) >= 0,
                    "Explore reopens the saved finder scan after the memory cache is cleared");
                await Find(async (window, finder) =>
                {
                    var refresh = Children<Button>(window).Single(b => Equals(b.Content, "Refresh scan"));
                    var beforeStop = finder.Tree;
                    refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitFor(() => Equals(refresh.Content, "Refresh scan"));
                    check(beforeStop != null && ReferenceEquals(finder.Tree, beforeStop) &&
                        state.Trees.TryGetValue(target, out var kept) && ReferenceEquals(kept, beforeStop),
                        "stopping a refresh restores the previous finder results and keeps the shared scan");
                });

                await Find(async (window, finder) =>
                {
                    await WaitFor(() => finder.Tree != null);
                    var list = Children<ListView>(window).Single();
                    var refresh = Children<Button>(window).Single(b => Equals(b.Content, "Refresh scan"));
                    var before = finder.Tree;
                    // both folders gone for the moment, as on a drive that was unplugged
                    foreach (string path in parts) Directory.Move(path, path + " away");
                    try
                    {
                        refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await WaitFor(() => Equals(refresh.Content, "Refresh scan") || Equals(refresh.Content, "Scan now"));
                    }
                    finally { foreach (string path in parts) Directory.Move(path + " away", path); }
                    await WaitFor(() => list.Items.Count > 0);
                    string why = Children<TextBlock>(window).FirstOrDefault(t => t.IsVisible && t.Text.Contains("Finder first"))?.Text;
                    check(before != null && ReferenceEquals(finder.Tree, before) && list.Items.Count > 0 && Equals(refresh.Content, "Refresh scan"),
                        "a refresh that cannot read the locations keeps what was found before (" + why + ")");
                });

                // The on-disk file has already gone. A search reads the scan as it is now, so one that has
                // changed since the last opening gives the new count.
                await Find(async (window, finder) =>
                {
                    await WaitFor(() => finder.Tree != null);
                    Children<UI.Controls.SearchBox>(window).Single().Text = ".txt";
                    await WaitFor(() => Children<TextBlock>(window).Any(t => t.Text == "3 matching items"));
                    check(Children<TextBlock>(window).Any(t => t.Text == "3 matching items"), "a search counts every match below the locations");
                    finder.Tree.Remove(finder.Tree.FindByPath(later));
                });
                await Find(async (window, finder) =>
                {
                    await WaitFor(() => finder.Tree != null);
                    Children<UI.Controls.SearchBox>(window).Single().Text = ".txt";
                    await WaitFor(() => Children<TextBlock>(window).Any(t => t.Text == "2 matching items"));
                    check(Children<TextBlock>(window).Any(t => t.Text == "2 matching items"),
                        "a changed tree is searched as it is now when Add opens again");
                });

                var info = Core.ScanCache.Find(target);
                if (info == null) check(false, "the saved scan is available for cache validation");
                else
                {
                    Core.ScanCache.SaveFile(original, info.File, rememberBlocks: false);
                    check(Core.ScanCache.LoadComplete(target, original.Metric, original.RecentDays) == null,
                        "the shared cache rejects a scan saved under the wrong location");
                    File.WriteAllText(info.File, "Damaged test cache");
                    check(Core.ScanCache.LoadComplete(target, original.Metric, original.RecentDays) == null,
                        "the shared cache skips a damaged scan");
                }

                foreach (string path in tied) File.WriteAllText(path, "a");
                state.Trees[target] = await Task.Run(() => Core.Scanning.ScanEngine.Scan(options, new Core.Scanning.ScanProgress(), default));
                state.SetTree(state.Trees[target]);
                await Find(async (window, finder) =>
                {
                    var list = Children<ListView>(window).Single();
                    var search = Children<UI.Controls.SearchBox>(window).Single();
                    search.Text = "tied-";
                    await WaitFor(() => Children<TextBlock>(window).Any(t => t.Text == "41 matching items"));
                    var add = AddButton(window);
                    Children<Button>(window).Single(b => Equals(b.Content, "Add all matching")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitFor(() => Chosen(window) == 1);
                    await Counted(add);
                    check(Chosen(window) == 1 && Equals(add.Content, "Add 41 items") && finder.Selected.Distinct().Count() == 41,
                        "Add all matching takes every result as one item to add");
                    bool one = Tick(list, list.Items[0], false);
                    await Counted(add);
                    check(one && Equals(add.Content, "Add 40 items") && finder.Selected.Length == 40, "a row can be left out of the results taken whole");
                    var seen = list.Items.Cast<object>().Select(RowName).ToArray();
                    check(seen.Length == 41 && seen.Distinct().Count() == 41, "one long list has every size tie exactly once");
                });
            }
            finally
            {
                Settings.Disabled = disabled;
                Settings.Current.ScanWith = method;
                Settings.Current.ReopenLastScan = reopen;
                state.Trees.Remove(target);
                state.Trees.Remove(withMissing);
                state.Trees.Remove(first);
                state.Trees.Remove(second);
                state.SetTree(original, originalFolder);
                main.ShowView("delete");
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
                File.Delete(one);
                File.Delete(two);
                File.Delete(later);
                foreach (string path in tied) File.Delete(path);
                Directory.Delete(first);
                Directory.Delete(second);
                string testData = Path.Combine(scratch, "finder-data");
                if (Directory.Exists(testData)) Directory.Delete(testData, recursive: true);
            }
        }
    }
}
