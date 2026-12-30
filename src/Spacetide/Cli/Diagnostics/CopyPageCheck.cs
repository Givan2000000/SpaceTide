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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view copy --action copy-check</c>: the Copy / Move page in the real window, on files made
    /// for the purpose - adding, copying, a taken name left and replaced (with its question), and a move.  Writes
    /// <c>x.png.copy.txt</c>, ending COPY PAGE PASSED or COPY PAGE FAILED.
    /// </summary>
    internal static class CopyPageCheck
    {
        static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) yield return found;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }

        // Exercise the actual warning, including its safe Enter key default, on both desktop surfaces.
        internal static bool ChooseBackgroundWrites(CheckBox box, bool allow)
        {
            var owner = Window.GetWindow(box);
            bool reviewed = false;
            var answer = box.Dispatcher.InvokeAsync(() =>
            {
                var dialog = owner.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == Words.Get("Allow background writes?"));
                if (dialog == null) return;
                var buttons = Children<Button>(dialog).ToArray();
                reviewed = Children<TextBlock>(dialog).Any(t => t.Text == Words.Get(Settings.BackgroundWriteWarning)) &&
                    buttons.Any(b => b.IsCancel && b.IsDefault) && !buttons.Any(b => !b.IsCancel && b.IsDefault);
                var choice = buttons.FirstOrDefault(b => Equals(b.Content, Words.Get(allow ? "Turn on" : "Leave off")));
                if (choice == null) dialog.Close();
                else choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }, DispatcherPriority.ApplicationIdle);
            box.IsChecked = true;
            answer.Abort();
            return reviewed && box.IsChecked == allow;
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            var report = new List<string>();
            var tree = AppState.I.Tree;
            // (written as it goes too: where a run stands still, the last line says how far it came)
            File.Delete(output + ".copy.txt");
            void Check(bool ok, string what)
            {
                report.Add((ok ? "PASS " : "FAIL ") + what);
                try { File.AppendAllText(output + ".copy.txt", report[report.Count - 1] + Environment.NewLine); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
            // The default temporary directory is under AppData, where Move is deliberately blocked: Documents, then.
            string place = Path.GetTempPath(), appData = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            if (place.StartsWith(appData, StringComparison.OrdinalIgnoreCase)) place = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string root = Path.Combine(place, "spacetide-copy-page-" + Guid.NewGuid().ToString("N"));
            try
            {
                string from = Path.Combine(root, "from"), album = Path.Combine(from, "album"), to = Path.Combine(root, "to");
                Directory.CreateDirectory(Path.Combine(album, "inner"));
                for (int i = 0; i < 40; i++)
                    File.WriteAllBytes(Path.Combine(album, i % 2 == 0 ? "" : "inner", $"p{i}.bin"), Bytes(3000 + i * 977, i));
                string big = Path.Combine(from, "big.bin"), note = Path.Combine(from, "note.txt");
                File.WriteAllBytes(big, Bytes(5 << 20, 99));
                File.WriteAllText(note, "a note");

                main.ShowView("copy");
                var page = main.GetView<CopyView>("copy");
                // In a narrow window use the actual menu and check its choices against the controls.
                bool Offered(ContentControl choice)
                {
                    if (choice.IsVisible) return true;
                    var button = (choice == page.InPlace || choice == page.KeepFolders) && page.SortOptions.More.IsVisible
                        ? page.SortOptions.More : page.Options.More;
                    if (!button.IsVisible || !button.IsEnabled) return false;
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (button.ContextMenu is not { IsOpen: true } menu) return false;
                    try
                    {
                        var entries = menu.Items.OfType<MenuItem>();
                        if (choice is UI.Controls.Picker picker)
                            return entries.Any(item => item.IsEnabled && item.Items.OfType<MenuItem>().Select(i => i.Tag).SequenceEqual(picker.Choices));
                        return entries.Any(item => Equals(item.Header, choice.Content) && item.IsEnabled == choice.IsEnabled &&
                            (choice is not CheckBox box || item.IsCheckable && item.IsChecked == box.IsChecked && !item.StaysOpenOnClick));
                    }
                    finally { menu.IsOpen = false; }
                }
                await Idle(main);
                Check(Equals(main.NavCopy.Content, "Copy / Move") && page.EmptyPreview.IsVisible && page.Go.IsVisible && !page.Go.IsEnabled && !page.Files.IsVisible,
                    "the page opens with nothing listed and no action to press");
                var issues = TextAlignCheck.Find(page, "Copy / Move");
                Check(issues.Count == 0, "the empty page's text lines up");
                report.AddRange(issues);

                // Writes under Documents would otherwise refresh the caller's scan.
                // Even a sample C: drive would trigger a real scan of the entire volume.
                if (tree != null) AppState.I.SetTree(null);
                await ParallelTransfers(main, page, root, output, Check);
                await BulkFiles(main, page, root, Check);
                await page.AddPaths(new[] { album, big, note });
                await Idle(main);
                Check(page.Files.Items.Count == 3 && page.Go.IsVisible && !page.Go.IsEnabled && Equals(page.Go.Content, "Copy 3 items") &&
                      Equals(page.To.Tag, "Choose a folder") && page.To.Text == "" && Equals(page.Go.ToolTip, "Choose a destination."),
                    "three added items are listed, and the action waits for a destination (" + page.Go.Content + "; " + page.Go.ToolTip + ")");
                page.To.Text = to;
                Check(page.Go.IsEnabled && Offered(page.Verify) && page.Verify.IsChecked == false && page.Verify.IsEnabled, "with a destination the action can be pressed, and Verify is opt-in");
                string destination = Path.Combine(root, "to 2");
                Directory.CreateDirectory(Path.Combine(destination, "deeper"));
                page.To.Text = root;
                var browse = main.Dispatcher.InvokeAsync(async () =>
                {
                    var dialog = main.OwnedWindows.OfType<Window>().Single();
                    try
                    {
                        var picker = Children<UI.Controls.PickFrame>(dialog).Single();
                        Check(dialog.Title == "Choose where the items go" && picker.Total == root && Children<Places>(dialog).Any(),
                            "Browse opens the shared folder picker at the current destination");
                        var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main), Environment.TickCount, Key.A)
                            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                        page.To.RaiseEvent(key);
                        Check(key.Handled && dialog.IsVisible, "the window behind Browse cannot receive keyboard input");
                        picker.Paste(null, destination);
                        for (int i = 0; i < 150 && picker.Total != destination; i++) await Task.Delay(20);
                        picker.Done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        for (int i = 0; i < 150 && dialog.IsVisible; i++) await Task.Delay(20);
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                page.Browse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await browse;
                Check(page.To.Text == destination, "Browse replaces the destination with the one folder confirmed");
                async Task<string> Inside(string folder)
                {
                    page.Steps.OpenForTest(folder);
                    for (int i = 0; i < 200 && (page.Steps.Folder != folder || page.Steps.Nothing.Text.Length == 0 && page.Steps.InsideForTest.Count == 0); i++) await Task.Delay(20);
                    return page.To.Text + ": " + string.Join(", ", page.Steps.InsideForTest.Select(inner => inner.Name)) + page.Steps.Nothing.Text;
                }
                string insideRoot = await Inside(root);
                Check(insideRoot == root + ": " + string.Join(", ", Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(name => name, Organizer.LogicalComparer.Instance)) && page.Steps.IsVisible,
                    "the folders inside the destination are listed under its drive (" + insideRoot.Substring(root.Length) + ")");
                Check(await Inside(Path.Combine(root, "to 2")) == Path.Combine(root, "to 2") + ": deeper", "a click goes into one, and the destination follows");
                Check((await Inside(Path.Combine(root, "to 2", "deeper"))).EndsWith("deeper: No folders"), "a folder without folders says so");
                Directory.CreateDirectory(Path.Combine(root, "to 2", "deeper", "new"));
                AppState.I.TellChanged(new[] { Path.Combine(root, "to 2", "deeper", "new") }, DateTime.Now);
                for (int i = 0; i < 250 && page.Steps.InsideForTest.Count != 1; i++) await Task.Delay(20);
                Check(page.Steps.InsideForTest.Count == 1 && page.Steps.InsideForTest[0].Name == "new", "one that SpaceTide makes in it is there at once");
                Directory.Delete(Path.Combine(root, "to 2", "deeper", "new"));
                Check((await Inside(to)).EndsWith("to: This folder is created when you start."), "a folder that is not there yet says when it is made");
                Directory.Delete(Path.Combine(root, "to 2"), true);
                await Idle(main);
                Check(page.FastCopy.Visibility == Visibility.Collapsed, "Copies finish early by default, so Fast copy is not offered");
                // (one who chose in Settings to wait for the drive is offered Fast copy for one copy)
                Settings.Current.CopyWaitForDrive = true;
                CopyView.OfferFastCopy(page.FastCopy);
                await Idle(main);
                Check(Offered(page.FastCopy) && page.FastCopy.IsChecked == false, "Fast copy starts off when copies wait for the drive");
                Check(Offered(page.FastCopy) && page.FastCopy.IsEnabled, "An unchecked copy can opt into background writes");
                Check(ChooseBackgroundWrites(page.FastCopy, false), "Declining the warning keeps background writes off");
                Check(ChooseBackgroundWrites(page.FastCopy, true), "Background writes require explicit approval");
                page.Verify.IsChecked = true;
                await Idle(main);
                Check(page.FastCopy.Visibility == Visibility.Collapsed, "Re-enabling verification hides fast copy");
                page.FastCopy.IsChecked = false;
                issues = TextAlignCheck.Find(page, "Copy / Move with items");
                Check(issues.Count == 0, "the page's text lines up with items listed");
                report.AddRange(issues);

                var filters = page.QueueTools;
                filters.Names.Text = "*.bin";
                filters.Sizes.SetPresetForTest(UI.Controls.SizePicker.Megabyte);
                await Idle(main);
                Check(filters.Names.IsVisible && filters.Sizes.IsVisible && page.Files.Items.Count == 1 && Equals(page.Go.Content, "Copy 1 file") &&
                    page.Picked.Filtered.IsVisible && page.Picked.Filtered.Summary == "1 of 3 shown", "name and size together limit the batch, and the strip over the list says so");
                filters.Names.Clear();
                Check(page.Files.Items.Count == 1, "a size filter excludes an unmeasured folder");
                filters.Sizes.ClearFilter();
                filters.Names.RegexEnabled = true;
                filters.Names.Text = "(";
                Check(!page.Go.IsEnabled && page.Files.Items.Count == 0 && page.Empty.Text == filters.Names.PatternProblem,
                    "an invalid pattern cannot start a copy");
                filters.Names.RegexEnabled = false;
                filters.Names.Text = "*.txt";
                string limited = Path.Combine(root, "limited");
                page.To.Text = limited;
                await Press(main, page);
                Check(Directory.GetFileSystemEntries(limited).Length == 1 && Same(note, Path.Combine(limited, "note.txt")) &&
                    page.Files.Items.Count == 0 && page.Picked.Done.IsVisible && page.Picked.Outcome?.Problem == null && page.Picked.Outcome.Title.StartsWith("Copied 1 file"),
                    "Copy includes only matching rows, says what it did in the place of the list and keeps the rest queued");
                Check(!filters.Names.IsVisible && page.Picked.ResultsTitle.IsVisible && page.Picked.ResultsTitle.Text == "Results" &&
                    page.Picked.BackToList.IsVisible && page.After.IsVisible && page.OpenTarget.IsVisible && !page.Before.IsVisible,
                    "the results header and return button replace the list controls after Copy");
                Check(page.Panes.SideOpen && !page.Panes.SideShown && !page.Route.IsVisible && page.Picked.ActualWidth >= page.Panes.ActualWidth - 4,
                    "results take the full width without closing Destination");
                await main.Capture(output + ".results.png");
                filters.Names.Clear();
                Check(page.Files.Items.Count == 2, "clearing the filters brings the other items back");
                await page.AddPaths(new[] { note });
                page.To.Text = to;
                await Press(main, page);
                Check(SameTree(album, Path.Combine(to, "album")) && Same(big, Path.Combine(to, "big.bin")) && File.ReadAllText(Path.Combine(to, "note.txt")) == "a note" &&
                      Directory.Exists(album) && File.Exists(big),
                    "Copy makes every file at the destination, in a folder that was not there, and the originals stay");
                Check(page.Files.Items.Count == 0 && page.Picked.Done.IsVisible && page.Picked.BackToList.IsVisible, "what was copied leaves the list, and its result stands there");
                int finishedNumber = page.JobNumber;
                var finishedResult = page.Picked.Outcome;
                page.Picked.BackToList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle(main);
                Check(page.EmptyPreview.IsVisible && !page.Picked.Done.IsVisible, "Back to the list shows the empty list again");
                Check(page.Panes.SideShown && page.Route.IsVisible && page.To.Text == to && filters.Names.IsVisible && page.Before.IsVisible &&
                    !page.After.IsVisible && !page.Picked.ResultsTitle.IsVisible && !page.Picked.BackToList.IsVisible,
                    "Back to the list restores Destination, the folder and the list controls");

                main.JobHistory.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle(main);
                var history = main.JobHistory.ContextMenu;
                var jobs = history.Items.OfType<MenuItem>().ToArray();
                var finishedEntry = jobs.SingleOrDefault(entry => entry.Header is string text && text == "Copy #" + finishedNumber + "    " + finishedResult.Title);
                Check(finishedEntry != null && jobs.All(entry => entry.InputGestureText != "Not started"), "History keeps the completed copy after Back without a phantom job");
                history.IsOpen = false;
                if (finishedEntry != null)
                {
                    bool reopened = false;
                    using (Answer(main, "Copy #" + finishedNumber + ",", false, window =>
                    {
                        var report = Children<UI.Controls.QueueList>(window).SingleOrDefault();
                        reopened = report?.Outcome == finishedResult && report.Done.IsVisible && report.Done.Items.Count > 0 && !report.Listed.IsVisible;
                        window.Close();
                    }))
                        finishedEntry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Check(reopened && page.Picked.Outcome == null && page.EmptyPreview.IsVisible && page.To.Text == to, "History opens the completed result rows without replacing the working list");
                }

                // a name that is taken: left, then - once the question is answered - replaced
                File.WriteAllText(Path.Combine(to, "note.txt"), "theirs");
                await page.AddPaths(new[] { note });
                await Press(main, page);
                Check(page.JobNumber > finishedNumber, "a second run in the same list receives its own history number");
                var skipped = page.Picked.Outcome?.Groups.SingleOrDefault(group => group.Title == "Skipped");
                Check(File.ReadAllText(Path.Combine(to, "note.txt")) == "theirs" && page.Picked.Outcome?.Problem == null && page.Picked.Said.Text == "Skipped 1 file to keep the existing files." &&
                    skipped != null && !skipped.Trouble && !skipped.Open && skipped.Items.Single().Path == note && !page.Retry.IsVisible,
                    "Skip it: a file that is already there is left as it is, and the result says so in one calm line (" + page.Picked.Said.Text + ")");
                await page.AddPaths(new[] { note });
                Check(page.Picked.Outcome == null && page.Panes.SideShown && page.To.Text == to && page.Listed.Single().Path == note,
                    "adding from results goes straight to the working list at the same destination");
                ((RadioButton)page.ClashPicker.Choices[1]).IsChecked = true;
                bool asked = false;
                string question = null;
                using (Answer(main, "Replace ", ok: false, dialog => { asked = true; question = Children<TextBlock>(dialog).Select(t => t.Text).FirstOrDefault(t => t.Contains("Recycle Bin")); }))
                    await Press(main, page);
                Check(asked && question != null && question.Contains("1 file") && File.ReadAllText(Path.Combine(to, "note.txt")) == "theirs" && page.Files.Items.Count == 1,
                    "Replace it: the question says how many files are replaced, and Cancel replaces nothing (" + question + ")");
                using (Answer(main, "Replace ", ok: true, null))
                    await Press(main, page);
                Check(File.ReadAllText(Path.Combine(to, "note.txt")) == "a note" && !Directory.EnumerateFiles(to, "*.spacetide-part").Any(),
                    "Replace it, confirmed: the copy takes the file's place");

                // of a folder only the files that were not done are tried again, asked about and counted
                string shelf = Directory.CreateDirectory(Path.Combine(from, "shelf")).FullName;
                for (int i = 0; i < 6; i++) File.WriteAllText(Path.Combine(shelf, "page " + i + ".txt"), "page " + i);
                await page.AddPaths(new[] { shelf });
                await Press(main, page);
                for (int i = 0; i < 6; i++) File.WriteAllText(Path.Combine(to, "shelf", "page " + i + ".txt"), "older");
                await page.AddPaths(new[] { shelf });
                using (Answer(main, "Replace 6 files?", ok: true, null))
                using (File.Open(Path.Combine(shelf, "page 2.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                using (File.Open(Path.Combine(shelf, "page 4.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    await Press(main, page);
                var inUse = page.Picked.Outcome.Groups[0];
                Check(Equals(page.Retry.Content, "Retry 2 files") && page.Picked.Outcome.Problem == "2 not copied" && inUse.Reason != null &&
                    page.Picked.Done.Items.Cast<UI.Controls.OutcomeRow>().Count(row => row.Why != null) == 1,
                    "two files of a folder that were in use are offered to retry, and their one reason is said once (" + page.Retry.Content + "; " + inUse.Reason + ")");
                File.WriteAllText(Path.Combine(to, "shelf", "page 0.txt"), "changed since");
                bool two = false;
                using (Answer(main, "Replace 2 files?", ok: true, dialog => two = true))
                {
                    page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int i = 0; i < 3000 && page.Running; i++) await Task.Delay(20);
                    await Idle(main);
                }
                Check(two && File.ReadAllText(Path.Combine(to, "shelf", "page 0.txt")) == "changed since" && File.ReadAllText(Path.Combine(to, "shelf", "page 4.txt")) == "page 4" &&
                    page.Picked.Outcome.Title.StartsWith("Copied 2 files") && page.Picked.Total == 0 && !page.Retry.IsVisible,
                    "Retry asks about those two, copies them and leaves the others alone (" + page.Picked.Outcome.Title + ")");

                ((RadioButton)page.ClashPicker.Choices[0]).IsChecked = true;
                await FolderNoScanKnows(main, page, root, Check);
                string usual = page.To.Text;
                bool verifies = page.Verify.IsChecked == true, moves = page.MoveMode.IsChecked == true;
                await WithRights(main, page, root, Check);
                (moves ? page.MoveMode : page.CopyMode).IsChecked = true;
                page.Verify.IsChecked = verifies;
                page.To.Text = usual;

                // a move
                page.Verify.IsChecked = false;
                Check(ChooseBackgroundWrites(page.FastCopy, true), "Re-enabling background writes asks again");
                page.MoveMode.IsChecked = true;
                await page.AddPaths(new[] { album, note });
                await Idle(main);
                Check(Equals(page.Go.Content, "Move 2 items") && Offered(page.RequiredVerify) && page.Verify.Visibility == Visibility.Collapsed &&
                    Equals(page.RequiredVerify.Content, "Every move is verified"),
                    "Move: verification starts on and is controlled in Settings (" + page.Go.Content + (page.Options.Folded ? $"; behind the menu: {page.ActualWidth} wide, {page.Options.Whole} needed, {page.Space.Text}" : "") + ")");
                Check(page.FastCopy.Visibility == Visibility.Collapsed, "Move never offers fast copy");
                page.FastCopy.IsChecked = false;
                Settings.Current.CopyWaitForDrive = false;
                CopyView.OfferFastCopy(page.FastCopy);
                page.Verify.IsChecked = true;
                string moved = Path.Combine(root, "moved");
                page.To.Text = moved;
                await Press(main, page);
                Check(!Directory.Exists(album) && !File.Exists(note) && SameTree(Path.Combine(to, "album"), Path.Combine(moved, "album")) &&
                      File.ReadAllText(Path.Combine(moved, "note.txt")) == "a note" && page.Files.Items.Count == 0,
                    "Move takes the items to the destination, and they leave where they were and the list");

                // something that is not there is said, and the rest is added
                await page.AddPaths(new[] { big, Path.Combine(from, "not there.txt") });
                await Idle(main);
                bool told = LeftOut(page).Contains("1 item was left out") && LeftOut(page).Contains("not there.txt");
                Check(told && page.Files.Items.Count == 1, "an item that is not there is said, and the others are added");
                Check(main.RefreshBtn.IsEnabled, "Refresh can be pressed once they are");
                page.CopyMode.IsChecked = true;

                // Retry takes what the run was given and did not do, never rows that were not chosen for it
                string held = Path.Combine(from, "held.bin"), free = Path.Combine(from, "free.bin"), again = Path.Combine(root, "again");
                File.WriteAllBytes(held, Bytes(4000, 5));
                File.WriteAllBytes(free, Bytes(3000, 6));
                await page.AddPaths(new[] { held, free });
                page.To.Text = again;
                async Task CopyOnly(string path)
                {
                    page.Files.PickOne(Enumerable.Range(0, page.Files.Items.Count).Single(i => ((UI.Controls.QueueRow)page.Files.Items[i]).Path == path));
                    await Press(main, page);
                }
                page.Panes.SideOpen = false;
                await CopyOnly(free);
                Check(Directory.GetFiles(again).Length == 1 && page.Picked.Outcome?.Problem == null && page.Picked.Left == null && !page.Retry.IsVisible && page.Picked.Total == 2,
                    "after a run on a chosen row that went well nothing is offered to retry, and the other rows stay listed");
                page.Picked.BackToList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle(main);
                Check(!page.Panes.SideOpen && !page.Route.IsVisible && page.Panes.SideUseful && page.To.Text == again && page.Files.Items.Count == 2,
                    "returning keeps an already closed Destination closed and the unchosen items listed");
                page.Panes.SideOpen = true;
                using (File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None)) await CopyOnly(held);
                Check(page.Retry.IsVisible && Equals(page.Retry.Content, "Retry 1 file") && page.Picked.Total == 2, "a chosen file in use is offered to retry, alone (" + page.Retry.Content + ")");
                var done = page.Picked.Done;
                int rows = done.Items.Count;
                done.SelectedIndex = 0;
                done.UpdateLayout();
                ((UIElement)done.ItemContainerGenerator.ContainerFromIndex(0)).RaiseEvent(
                    new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(done), 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Check(rows > 1 && done.Items.Count < rows && done.SelectedIndex == 0, "Space folds the group whose heading is chosen, and the keyboard stays on it");
                page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 3000 && page.Running; i++) await Task.Delay(20);
                await Idle(main);
                Check(Same(held, Path.Combine(again, "held.bin")) && !File.Exists(Path.Combine(again, "big.bin")) && page.Picked.Total == 1 && !page.Retry.IsVisible,
                    "Retry copies the file that did not go and leaves the row that was not chosen alone");
                page.Picked.BackToList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle(main);

                // the picker the page opens: the one Rename and Delete use, and what a deletion refuses can be copied
                string drive = Path.GetPathRoot(root), hint = null, seen = null;
                bool opened = false, offered = false;
                var click = new RoutedEventArgs(Button.ClickEvent);
                var picking = main.Dispatcher.InvokeAsync(async () =>
                {
                    Window dialog = null;
                    for (int i = 0; i < 150 && dialog == null; i++)
                    {
                        dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == "Add items to Copy / Move");
                        if (dialog == null) await Task.Delay(20);
                    }
                    if (dialog == null) return;
                    opened = true;
                    try
                    {
                        hint = Children<TextBlock>(dialog).Select(t => t.Text).FirstOrDefault(t => t.Contains("until you"));
                        var picker = Children<FindFilesDialog>(dialog).Single();
                        var add = Children<Button>(dialog).Single(b => ReferenceEquals(b.Style, V.StyleOf("Primary")));
                        bool ShowsExisting() => picker.ListedTitle.IsVisible && picker.ListedTitle.Text == "In Copy / Move" &&
                            picker.Listed.Items.Count == 1 && Children<UI.Controls.PathText>(picker.Listed).Any(p => p.IsVisible && p.Path == big);
                        Check(ShowsExisting() && picker.Picked.Items.Count == 0 && !add.IsEnabled,
                            "the existing Copy / Move item is visible separately, with nothing pending");
                        DeleteFilesPageCheck.TypePath(dialog, drive);
                        for (int i = 0; i < 250 && !(Equals(add.Content, "Add 1 item") && add.IsEnabled); i++) await Task.Delay(20);
                        Check(ShowsExisting() && picker.Picked.Items.Count == 1 && Equals(add.Content, "Add 1 item") && add.IsEnabled,
                            "only the new drive counts toward Add");
                        picker.Whole.Clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Idle(main);
                        Check(ShowsExisting() && picker.Picked.Items.Count == 0 && !add.IsEnabled,
                            "Clear empties only Items to add");
                        DeleteFilesPageCheck.TypePath(dialog, drive);
                        for (int i = 0; i < 250 && !(Equals(add.Content, "Add 1 item") && add.IsEnabled); i++) await Task.Delay(20);
                        offered = Equals(add.Content, "Add 1 item") && add.IsEnabled;
                        if (!offered) seen = add.Content + " | " + string.Join(" | ", Children<TextBlock>(dialog).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text));
                        if (offered) add.RaiseEvent(click);
                        for (int i = 0; i < 250 && dialog.IsVisible; i++) await Task.Delay(20);
                    }
                    finally { if (dialog.IsVisible) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                Children<Button>(main).Single(b => b.IsVisible && Equals(b.Content, "Add files or folders…")).RaiseEvent(click);
                await picking;
                for (int i = 0; i < 500 && page.Running; i++) await Task.Delay(20);
                await Idle(main);
                Check(opened && hint != null && hint.Contains("Nothing is copied or moved until you start it."),
                    "Add files or folders… opens the picker for Copy / Move, which says nothing is copied yet (" + hint + ")");
                var names = page.Listed.Select(item => item.Path).ToList();
                Check(offered && names.Count == 2 && names.Contains(drive) && names.Contains(big),
                    "a whole drive typed there, which Delete refuses, is offered and joins the list (" + string.Join(", ", names) + ")" + (seen == null ? "" : " - the picker showed: " + seen));
                page.ClearList.RaiseEvent(click);
                await Idle(main);
                Check(page.Files.Items.Count == 0 && page.EmptyPreview.IsVisible, "Clear list empties the page");

                // a file whose name only Linux writes, picked from a scan: said, and the others are added
                var linux = new TreeBuilder(4, 64, trackFileIds: false);
                int linuxRoot = linux.AddNode(-1, @"Q:\", NodeFlags.Directory);
                var both = new[] { linux.AddNode(linuxRoot, "a|b.txt", NodeFlags.None), linux.AddNode(linuxRoot, "plain.txt", NodeFlags.None) };
                page.AddSelection(FileTree.Build(linux, linuxRoot, @"Q:\"), both);
                for (int i = 0; i < 150 && page.Running; i++) await Task.Delay(20);
                await Idle(main);
                Check(LeftOut(page).Contains("a|b.txt") && page.Listed.Select(item => item.Name).SequenceEqual(new[] { "plain.txt" }),
                    "a file whose name Windows cannot open is said, and the others are added");
                page.ClearList.RaiseEvent(click);
                await Idle(main);

                ItemCollection RowMenu()
                {
                    page.UpdateLayout();
                    var hit = (ListViewItem)page.Files.ItemContainerGenerator.ContainerFromIndex(0);
                    var opening = (ContextMenuEventArgs)typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new[] { typeof(object), typeof(bool), typeof(double), typeof(double) }, null).Invoke(new object[] { hit, true, 4.0, 4.0 });
                    opening.RoutedEvent = ContextMenuService.ContextMenuOpeningEvent;
                    hit.RaiseEvent(opening);
                    return page.Files.ContextMenu.Items;
                }
                string Entries(System.Collections.IEnumerable of) => string.Join(" / ", of.Cast<object>().Select(o => o is MenuItem m ? m.Header + (m.InputGestureText is { Length: > 0 } key ? $" ({key})" : "") : "-"));

                // "Add to Copy / Move…" on a list of the open scan: the item comes with what the scan knows of it
                if (tree != null)
                {
                    AppState.I.SetTree(tree);
                    int folder = tree.Children(tree.Root).First(n => tree.IsAlive(n) && tree.IsDir(n));
                    main.AddToCopy(tree, new[] { folder });
                    await Idle(main);
                    var listed = page.Listed.SingleOrDefault(item => item.Path == tree.GetPath(folder));
                    Check(ReferenceEquals(main.GetView<CopyView>("copy"), page) && listed != null && listed.IsFolder && listed.Bytes == tree.Size[folder] &&
                          listed.Contents.EndsWith(tree.Dirs[folder] == 1 ? "subfolder" : "subfolders"),
                        "a folder of the open scan added from a list arrives with its size and counts (" + listed?.Bytes + ", " + listed?.Contents + ")");
                    RowMenu();
                    string offers = Entries(ItemMenu.All(page.Files.ContextMenu));
                    Check(new[] { "Remove from list (Del)", "Show in Disk usage", "Add to Copy / Move… (Already in list)", "Add to Delete…", "Move to Recycle Bin", "Delete permanently…", "Properties (Alt+Enter)" }
                            .All(words => (" / " + offers + " / ").Contains(" / " + words + " / ")),
                        "an item of the open scan has the menu every file and folder has, and Del stays with Remove from list: " + offers);
                    await page.AddPaths(new[] { big });
                    tree.RemoveMany(new[] { folder });
                    AppState.I.NotifyDataChanged();
                    await Idle(main);
                    Check(page.Listed.Select(item => item.Path).SequenceEqual(new[] { big }), "what that menu deletes leaves the list, and the rest stays");
                    page.ClearList.RaiseEvent(click);
                    await Idle(main);
                    AppState.I.SetTree(null);
                }
                else report.Add("NOTE no scan is open, so adding from a list was not tried (pass --sample-data or --scan)");

                await page.AddPaths(new[] { big, Path.Combine(moved, "note.txt") });
                filters.Names.Text = "big.bin";
                page.MoveMode.IsChecked = true;
                page.To.Text = limited;
                await Press(main, page);
                filters.Names.Clear();
                Check(!File.Exists(big) && File.Exists(Path.Combine(limited, "big.bin")) && File.Exists(Path.Combine(moved, "note.txt")) &&
                    page.Files.Items.Count == 1 && page.Listed.First().Name == "note.txt",
                    "Move leaves a hidden file in place and on the list");

                // rows leave the list as they do on every page of this kind: Remove from list on a right-click, and Del;
                // first the page's own action (in the button's words once the menu opens) and a line
                var items = RowMenu();
                var formats = items.OfType<MenuItem>().Single(m => Equals(m.Header, "Copy as"));
                Check(items[0] is MenuItem { IsEnabled: true } action && action.FontWeight == FontWeights.SemiBold && Equals(action.Header, page.Go.Content) &&
                    Entries(items).EndsWith(" / Remove from list (Del) / - / Open / Open with… / Open in File manager / Open in File Explorer / PowerShell here / - / Copy (Ctrl+C) / Copy path / Copy as / Add to ignore list / - / Properties") &&
                    Entries(formats.Items) == "Quoted paths (Ctrl+Shift+C) / Names only / Containing folders",
                    "a row no scan holds offers the page's action first, then Remove from list, opening it, PowerShell in its folder, Copy, Copy path and all three formats with their keys, and Add to ignore list: " + Entries(items));
                page.Files.PickOne(0);
                page.Files.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(page.Files), 0, Key.Delete)
                    { RoutedEvent = Keyboard.KeyDownEvent });
                await Idle(main);
                Check(page.Files.Items.Count == 0 && page.EmptyPreview.IsVisible && File.Exists(Path.Combine(moved, "note.txt")),
                    "Del takes the selected row off the list, and the file stays on the disk");

                var savedRules = Settings.Current.Exclusions;
                string ignore = Path.Combine(moved, "note.txt");
                await page.AddPaths(new[] { ignore });
                page.Files.PickOne(0);
                RowMenu().OfType<MenuItem>().Single(m => Equals(m.Header, "Add to ignore list")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle(main);
                Check(Settings.Current.Exclusions.Hides(ignore) && page.Files.Items.Count == 0 && File.Exists(ignore),
                    "the ignore command removes a queued file without touching it on disk");
                main.SetExclusions(savedRules);

                string source = Path.Combine(root, "sort"), sorted = Path.Combine(root, "sorted");
                Directory.CreateDirectory(source);
                string photo = Path.Combine(source, "photo.jpg"), doc = Path.Combine(source, "note.txt");
                File.WriteAllText(photo, "photo");
                File.WriteAllText(doc, "note");
                var changed = new DateTime(2022, 6, 15, 12, 0, 0, DateTimeKind.Local);
                File.SetLastWriteTime(photo, changed);
                await page.AddPaths(new[] { photo, doc });
                page.SortInto.Choices[1].IsChecked = true;
                page.InPlace.IsChecked = true;
                await Idle(main);
                Check(Offered(page.SortInto) && Offered(page.InPlace) && Offered(page.KeepFolders) && !page.KeepFolders.IsEnabled &&
                    !page.To.IsEnabled && !page.Browse.IsEnabled && page.Go.IsEnabled && Offered(page.MoveClash) &&
                    page.ClashPicker.Visibility == Visibility.Collapsed && Equals(page.Go.Content, "Review move…"),
                    "sorting in the current folders needs no destination and offers only safe name handling");
                bool preview = false;
                using (Answer(main, "Review move", false, w => preview = Children<ListBox>(w).Any(list => list.Items.Count == 2)))
                    await Press(main, page);
                Check(preview && File.Exists(photo) && File.Exists(doc) && page.Files.Items.Count == 2,
                    "the review lists both destinations and Cancel moves nothing");
                using (Answer(main, "Review move", true, null)) await Press(main, page);
                Check(File.Exists(Path.Combine(source, "Images", "photo.jpg")) && File.Exists(Path.Combine(source, "Documents", "note.txt")) &&
                    page.Files.Items.Count == 0, "Move groups files by kind in the current folder");
                page.InPlace.IsChecked = false;
                page.SortInto.Choices[3].IsChecked = true;
                page.KeepFolders.IsChecked = true;
                page.To.Text = sorted;
                await page.AddPaths(new[] { source });
                using (Answer(main, "Review move", true, null)) await Press(main, page);
                Check(File.Exists(Path.Combine(sorted, "Images", "2022", "06", "photo.jpg")) && Directory.Exists(source) &&
                    page.Files.Items.Count == 0, "Move can group a folder's files by year and month and keep relative folders");

                // a folder's own files, sorted where they are and put back
                string mixed = Path.Combine(root, "mixed"), inside = Path.Combine(mixed, "inside");
                Directory.CreateDirectory(inside);
                foreach (string name in new[] { "one.jpg", "two.txt", "three.zip", @"inside\four.jpg" })
                {
                    File.WriteAllText(Path.Combine(mixed, name), name);
                    File.SetLastWriteTime(Path.Combine(mixed, name), changed);
                }
                List<string> Listing() => Directory.EnumerateFileSystemEntries(mixed, "*", SearchOption.AllDirectories)
                    .Select(p => p + " " + (File.Exists(p) ? new FileInfo(p).Length + " " + File.GetLastWriteTimeUtc(p).Ticks : "")).OrderBy(p => p, StringComparer.Ordinal).ToList();
                var before = Listing();
                var completed = page;
                main.SortFolder(mixed);
                page = main.GetView<CopyView>("copy");
                filters = page.QueueTools;
                Check(page != completed && completed.Picked.Outcome != null, "sorting a folder opens a fresh list and keeps the previous result in History");
                for (int i = 0; i < 500 && page.Files.Items.Count != 3; i++) await Task.Delay(20);
                await Idle(main);
                Check(page.Listed.Count() == 3 && page.InPlace.IsChecked == true && Equals(page.SortInto.Choices.First(c => c.IsChecked == true).Tag, "kind") &&
                    page.Go.IsEnabled && page.Picked.Missing.IsVisible, "a folder's own files are listed to be sorted where they are, and its subfolder is offered");
                Children<Button>(page.Picked.Missing).Single(b => Equals(b.Content, "Add to the list")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int i = 0; i < 500 && page.Running; i++) await Task.Delay(20);
                await Idle(main);
                Check(page.Listed.Any(item => item.Path == inside && item.IsFolder), "the subfolder joins the list when it is asked for");
                using (Answer(main, "Review move", true, null)) await Press(main, page);
                Check(File.Exists(Path.Combine(mixed, "Images", "one.jpg")) && File.Exists(Path.Combine(inside, "Images", "four.jpg")) &&
                    page.UndoRun.IsVisible, "every file goes into a folder of its kind beside it");
                using (Answer(main, "Restore 4 files?", true, null))
                {
                    page.UndoRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int i = 0; i < 500 && (!page.UndoRun.IsEnabled || page.UndoRun.IsVisible); i++) await Task.Delay(20);
                }
                await Idle(main);
                Check(Listing().SequenceEqual(before), "Undo puts every file back as it was, and the folders made for them are gone");
                Check(page.Picked.Outcome == null && page.Listed.Count() == 4 && page.Listed.Any(item => item.Path == inside), "and lists again what the move had taken off the list");
                page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                var builder = new TreeBuilder(70010, 1500000, false);
                int rootNode = builder.AddNode(-1, source, NodeFlags.Directory);
                var matches = new List<int>();
                for (int i = 0; i < 70000; i++)
                {
                    var flags = i == 0 || i == 69999 ? NodeFlags.None : NodeFlags.Hidden | NodeFlags.System;
                    int node = builder.AddNode(rootNode, $"entry{i:D5}.txt", flags);
                    builder.Size[node] = builder.Alloc[node] = i + 1;
                    matches.Add(node);
                }
                var scan = FileTree.Build(builder, rootNode, source);
                AppState.I.SetTree(scan);
                main.MoveFiles(scan, matches);
                await Idle(main);
                Check(page.Files.Items.Count == matches.Count && ((UI.Controls.QueueRow)page.Files.Items[0]).Name == "entry69999.txt" &&
                    page.To.Text.Length == 0 && page.MoveMode.IsChecked == true && page.SortInto.Choices[0].IsChecked == true,
                    "a move opens every match beyond 50,000 and does not reuse a prior destination or folder rule");
                for (int i = 0; i < 250 && page.Route.Left.Count != 1; i++) await Task.Delay(20);
                Check(page.Route.Left.Count == 1 && page.Route.Left[0].Name == "sort" && page.Route.Left[0].Bytes == 70000L * 70001 / 2,
                    "the picture draws all of them as the one folder they are in (" + string.Join(", ", page.Route.Left.Select(box => box.Name + " " + box.Bytes)) + ")");
                // (made up: the last run to this drive copied 1 GB in a second)
                page.RunsForTest = new List<CopyHistory.Entry> { new CopyHistory.Entry { Files = 10, Bytes = 1L << 30, Took = TimeSpan.FromSeconds(1), Source = source, Target = Path.GetPathRoot(source) } };
                page.CopyMode.IsChecked = true;
                page.To.Text = Path.Combine(source, "to");
                string expected = "10 s, " + Words.Alone(string.Format(Words.Get("most of it for {0}"), ToolList.Count(70000, "file", "files")));
                for (int i = 0; i < 250 && page.ExpectedForTest != expected; i++) await Task.Delay(20);
                Check(page.ExpectedForTest == expected, "the expected time reckons with the number of files too (" + page.ExpectedForTest + ")");
                page.RunsForTest = null;
                page.To.Text = "";
                page.MoveMode.IsChecked = true;
                await Idle(main);
                filters.Names.Text = "entry69999";
                Check(page.Files.Items.Count == 1 && page.Listed.First().Bytes == 70000,
                    "the queue filters even the last matching file");
                page.Files.PickOne(0);
                var before70000 = page.Picked.Items;   // (as the picture beside the list reads it, away from the window)
                page.Files.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(page.Files), 0, Key.Delete)
                    { RoutedEvent = Keyboard.KeyDownEvent });
                filters.Names.Clear();
                Check(page.Files.Items.Count == 69999 && matches.Count == 70000, "removing a queue item leaves the original results intact");
                Check(before70000.Count == 70000 && before70000[69999].Name == "entry69999.txt" && page.Picked.Items.Count == 69999,
                    "whoever still reads the list from before finds every item in it");
                string extra = Path.Combine(root, "after results.txt");
                File.WriteAllBytes(extra, Array.Empty<byte>());
                page.Files.Focus();
                await page.AddPaths(new[] { extra });
                await Idle(main);
                Check(page.Files.Items.Count == 70000 && page.Files.PickedCount == 0 &&
                    page.Files.ItemContainerGenerator.ContainerFromIndex(69999) is ListViewItem added && added.IsKeyboardFocusWithin &&
                    added.Content is UI.Controls.QueueRow newRow && newRow.Path == extra,
                    "adding a file after scan results focuses its row without picking it");
                filters.Names.Text = "enTry0000?.TXT";
                Check(page.Files.Items.Count == 10, "a wildcard filters the scan names in a mixed list");
                filters.Names.Text = "*results.txt";
                Check(page.Files.Items.Count == 1 && page.Listed.First().Path == extra, "a wildcard also finds the file added by path");
                filters.Names.Clear();
                page.ClearList.RaiseEvent(click);
                string real = Path.Combine(source, "entry00000.txt");
                File.WriteAllText(real, "entry");
                await page.AddPaths(new[] { real });
                ApplicationCommands.Undo.Execute(null, page);
                await Idle(main);
                Check(page.Files.Items.Count == 70000 && page.Picked.Scanned?.FromScan == 69998 &&
                    page.Listed.Count(item => item.Path == real) == 1 && page.Listed.Single(item => item.Path == real).Bytes == 5 &&
                    page.Listed.Count(item => item.Path == extra) == 1 && before70000.Count == 70000 && matches.Count == 70000,
                    "Undo after clearing mixed results keeps a newly added path once, with its current size, and leaves the original results intact");
                page.ClearList.RaiseEvent(click);
                string last = Path.Combine(source, "entry69999.txt");
                File.WriteAllText(last, "last");
                main.MoveFiles(scan, matches);
                page.SortInto.Choices[4].IsChecked = true;
                page.Pattern.Text = @"Archive\{kind}\{n}";
                page.To.Text = sorted;
                string archive = Path.Combine(sorted, "Archive", "Documents");
                using (Answer(main, "Review move", true, null)) await Press(main, page);
                // (numbers follow the list, which has the largest file first)
                Check(File.Exists(Path.Combine(archive, "00001", "entry69999.txt")) && !File.Exists(last) &&
                    File.Exists(Path.Combine(archive, "70000", "entry00000.txt")) && !File.Exists(real) &&
                    page.Listed.Count() == 69998,
                    "a custom pattern numbers across move groups and leaves protected files on the list");
                page.ClearList.RaiseEvent(click);
                AppState.I.SetTree(null);
                page.CopyMode.IsChecked = true;

                // one look: Rename, Copy / Move and Delete have the same parts wherever they do the same thing
                var parts = new List<string>();
                foreach (string key in new[] { "rename", "copy", "delete" })
                {
                    main.ShowView(key);
                    await Idle(main);
                    // (Add and the filter stand in the window's row under the title, the rest in the page)
                    var add = Children<Button>(main).Where(b => b.IsVisible && Equals(b.Content, "Add files or folders…")).ToList();
                    var clear = Children<Button>(main.GetView<FrameworkElement>(key)).Where(b => Equals(b.Content, "Clear list")).ToList();
                    var filter = Children<UI.Controls.SearchBox>(main).Where(box => box.IsVisible && Equals(box.Tag, UI.Controls.SearchBox.OfFiles)).ToList();
                    int hints = Children<TextBlock>(main).Count(t => t.IsVisible && t.Text == "Drop files or folders here, or paste with Ctrl+V.");
                    parts.Add(add.Count != 1 || clear.Count != 1 || filter.Count != 1 || hints != 1
                        ? $"{key} has {add.Count} Add, {clear.Count} Clear list, {filter.Count} filter, {hints} hint"
                        : $"{add[0].ToolTip} | {add[0].ActualHeight:0} | {filter[0].ToolTip} | {clear[0].ToolTip}");
                }
                Check(parts.Distinct().Count() == 1 && parts[0].Contains(" | "),
                    "Rename, Copy / Move and Delete have the same Add button, filter box, drop hint and Clear list (" + string.Join(" / ", parts.Distinct()) + ")");
                string incoming = Path.Combine(root, "Explorer selection Ω");
                Directory.CreateDirectory(incoming);
                string chosen = Path.Combine(incoming, "Sample.txt");
                File.WriteAllText(chosen, "selected");
                await main.OpenExplorerItem(incoming);
                await Idle(main);
                var explore = main.GetView<ExploreView>("explore");
                Check(main.ViewHost.Content == explore && AppState.I.Tree.FindByPath(incoming) == AppState.I.Folder,
                    "Explorer folder opens in Explore");
                await main.OpenExplorerItem(chosen);
                await Idle(main);
                Check(main.ViewHost.Content == explore && AppState.I.Selected == AppState.I.Tree.FindByPath(chosen) &&
                    AppState.I.Selected >= 0 && page.EmptyList, "Explorer file is highlighted without queuing a transfer");
                chosen = Path.Combine(incoming, "Added after the scan.txt");
                Check(!main.IsBusy && AppState.I.Tree.FindByPath(chosen) < 0,
                    "Explore has finished scanning before the new file is added");
                File.WriteAllText(chosen, "selected");
                await main.OpenExplorerItem(chosen);
                await Idle(main);
                Check(AppState.I.Selected >= 0 && AppState.I.Selected == AppState.I.Tree.FindByPath(chosen) && page.EmptyList,
                    "A newly pasted file missing from the open scan is selected in Explore");
                ItemMenu.All(MainWindow.SelectionMenu(explore.TreeList)).Single(i => Equals(i.Header, "Add to Copy / Move…")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle(main);
                Check(main.ViewHost.Content == page && page.Files.Items.Count == 1 && page.Listed.First().Path == chosen &&
                    File.ReadAllText(chosen) == "selected", "Explore sends the highlighted file to Copy / Move only on request");
                page.ClearList.RaiseEvent(click);
                await main.CheckLivePaste(root, Check);
                main.ShowView("copy");
                await Idle(main);
            }
            catch (Exception ex) { Check(false, "the check ran through (" + ex.GetType().Name + ": " + ex.Message + ")"); }
            finally
            {
                AppState.I.SetTree(tree);
                try { Directory.Delete(root, true); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }
            Check(_notExpected.Count == 0, "no other question than those expected" + string.Concat(_notExpected.Select(said => "\n     " + said.Replace("\n", " "))));
            bool passed = !report.Any(s => s.StartsWith("FAIL"));
            report.Add(passed ? "COPY PAGE PASSED" : "COPY PAGE FAILED");
            File.WriteAllLines(output + ".copy.txt", report);
            return passed;
        }

        /// <summary>What the page says of a folder no scan knows, before it is copied and after: its size, what cannot work, what was left.</summary>
        static async Task FolderNoScanKnows(MainWindow main, CopyView page, string root, Action<bool, string> check)
        {
            string folder = Path.Combine(root, "uncounted"), inner = Path.Combine(folder, "inner"), target = Path.Combine(root, "to");
            Directory.CreateDirectory(inner);
            for (int i = 0; i < 5; i++) File.WriteAllBytes(Path.Combine(inner, "file " + i + ".bin"), Bytes(5000, i));
            async Task Counted()
            {
                await Idle(main);
                for (int i = 0; i < 500 && page.Picked.Counting; i++) await Task.Delay(20);
                await Idle(main);
            }
            string[] three = { inner, Path.Combine(root, "uncounted 3"), Path.Combine(root, "uncounted 2") };
            foreach (string path in three) Directory.CreateDirectory(path);
            await page.AddPaths(three);
            await Counted();
            var order = Enumerable.Range(0, page.Picked.Items.Count).Select(i => page.Picked.Items[i].Path).ToList();
            check(order.SequenceEqual(three), "folders counted once they are listed keep the order they were added in (" + string.Join(", ", order.Select(Path.GetFileName)) + ")");
            page.ClearList.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Idle(main);
            await page.AddPaths(new[] { folder });
            await Counted();
            check(page.Listed.Single().Bytes == 25000 && page.Listed.Single().FileCount == 5, "a folder no scan knows is counted once it is listed (" + page.Listed.Single().Bytes + ")");
            File.WriteAllBytes(Path.Combine(folder, "late.bin"), Bytes(1000, 9));
            page.Picked.Check(main);
            for (int i = 0; i < 500 && page.Picked.Locked; i++) await Task.Delay(20);
            await Counted();
            check(page.Listed.Single().Bytes == 26000 && page.Listed.Single().FileCount == 6, "Refresh takes over what came into it since (" + page.Listed.Single().Bytes + ")");

            async Task To(string path)
            {
                page.To.Text = path;
                await Idle(main);
                for (int i = 0; i < 250 && !(page.Route.To == Path.GetFileName(path)); i++) await Task.Delay(20);
                await Idle(main);
            }
            await To(inner);
            check(!page.Go.IsEnabled && page.Space.IsVisible && page.Space.Text.Length > 0 && Equals(page.Go.ToolTip, page.Space.Text) && page.Route.Blocked,
                "a folder into itself: the reason stands beside the button before it is pressed (" + page.Space.Text + ")");
            await To(target);
            check(page.Go.IsEnabled && !page.Route.Blocked && page.Route.Left.Single().Bytes == 26000 && !page.Route.Left.Single().Unknown, "any other destination makes it ready again");

            // the window made small and large again, with the folders of the destination under its drive
            var (wide, high) = (main.Width, main.Height);
            foreach (bool move in new[] { false, true })
            {
                page.MoveMode.IsChecked = move;
                foreach (double height in new[] { high, 640, 1000, 640 })
                {
                    main.Width = height == 640 ? 1040 : wide;
                    main.Height = height;
                    main.UpdateLayout();
                    await Idle(main);
                }
                double end = page.Go.TranslatePoint(new Point(page.Go.ActualWidth, 0), page).X;
                check(page.Steps.IsVisible && page.Steps.ActualHeight < page.Route.ActualHeight && page.To.ActualWidth >= 130 && end <= page.ActualWidth,
                    (move ? "Move" : "Copy") + " in a small window: the picture, the folders and all of the strip have room (" + page.Route.ActualHeight + ", " + page.To.ActualWidth + ")");
            }
            page.CopyMode.IsChecked = true;
            main.Width = wide;
            main.Height = high;
            await Idle(main);

            await Press(main, page);
            var copied = page.Picked.Outcome;
            check(copied.Groups.Single().Title == "Copied" && copied.Bytes == 26000, "the folder is copied (" + copied.Title + ")");
            bool Takes(int click)
            {
                var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent };
                typeof(System.Windows.Input.MouseButtonEventArgs).GetField("_count", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(press, click);
                page.OpenTarget.RaiseEvent(press);
                return !press.Handled;
            }
            check(page.OpenTarget.IsVisible && Takes(1) && !Takes(2), "a double click on Copy does not press the button that takes its place");
            await page.AddPaths(new[] { folder });
            await Counted();
            await Press(main, page);
            var left = page.Picked.Outcome;
            check(left.Groups.Single().Title == "Skipped" && left.Title == "Nothing was copied" && left.Bytes == 0 && !page.Retry.IsVisible && page.Picked.Total == 0,
                "a folder whose files are all there already is not said to be copied (" + string.Join(", ", left.Groups.Select(group => group.Title)) + ")");

            // a folder that changes places in one step counts as well
            string beside = Path.Combine(root, "beside.bin");
            File.WriteAllBytes(beside, Bytes(700, 3));
            await page.AddPaths(new[] { folder, beside });
            await Counted();
            await To(Path.Combine(root, "moved to"));
            page.MoveMode.IsChecked = true;
            await Idle(main);
            await Press(main, page);
            var both = page.Picked.Outcome;
            check(page.Picked.ResultsTitle.IsVisible && page.Picked.BackToList.IsVisible && !page.Route.IsVisible,
                "Move shows the same results header and return button as Copy");
            check(both.Bytes == 26700 && both.Amount == ToolList.Items(2, 1) && both.Title.Contains(both.Amount) && Directory.Exists(Path.Combine(root, "moved to", "uncounted")),
                "a folder moved whole and a file beside it are said to be moved, both of them (" + both.Title + ")");
            var logged = OrganizeRun.HistoryFiles().OrderByDescending(file => file).Select(file => OrganizeRun.ReadHistoryRun(file)).FirstOrDefault();
            check(logged != null && logged.Files == 1 && logged.Folders == 1 && LogView.TitleOf(logged).Contains(both.Amount), "the log counts the folder as one (" + (logged == null ? "" : LogView.TitleOf(logged)) + ")");

            // Undo from the Action log while Move still shows its results. A new file at the
            // original path must not become part of the next batch, even after a partial Undo.
            File.WriteAllText(beside, "replacement");
            int back;
            bool explained = false;
            using (Answer(main, "Restore 1 item?", false, dialog =>
            {
                explained = Children<TextBlock>(dialog).Any(t => t.Text.Contains("Cannot be restored: 1 item")) &&
                    Children<ListBox>(dialog).Any(rows => rows.Items.Count == 1 && rows.Items[0] is ReviewTable.Row row &&
                        row.Name == "beside.bin" && !string.IsNullOrEmpty(row.Why));
            }))
                back = await UndoRuns.Moved(main, "log", logged.File, LogView.TitleOf(logged), 2, folders: 1, ask: false);
            check(explained && back == -1 && !Directory.Exists(folder) && File.ReadAllText(beside) == "replacement" &&
                page.Picked.Outcome == both, "partial Undo explains the blocked file before moving anything and Cancel keeps the result");
            using (Answer(main, "Restore 1 item?", true, null))
                back = await UndoRuns.Moved(main, "log", logged.File, LogView.TitleOf(logged), 2, folders: 1, ask: false);
            await Idle(main);
            check(back == 1 && Directory.Exists(folder) && File.ReadAllText(beside) == "replacement" &&
                page.Picked.Outcome == null && !page.UndoRun.IsVisible && page.Listed.Select(item => item.Path).SequenceEqual(new[] { folder }),
                "Undo from the log closes Move results and lists only what came back");
            page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            File.Delete(beside);
            back = await UndoRuns.Moved(main, "log", logged.File, LogView.TitleOf(logged), 1, folders: 0, ask: false);
            await Idle(main);
            check(back == 1 && File.ReadAllBytes(beside).SequenceEqual(Bytes(700, 3)) && page.Picked.Total == 0,
                "retry restores the original bytes without reopening a dismissed result");

            // one that cannot, for a file in it is open, stays to be tried again and says why
            string open = Path.Combine(root, "open"), free = Path.Combine(root, "free");
            foreach (string path in new[] { open, free })
            {
                Directory.CreateDirectory(path);
                File.WriteAllBytes(Path.Combine(path, "one.bin"), Bytes(900, 4));
            }
            await page.AddPaths(new[] { open, free });
            await Counted();
            using (File.Open(Path.Combine(open, "one.bin"), FileMode.Open, FileAccess.Read, FileShare.Read)) await Press(main, page);
            var stays = page.Picked.Outcome;
            var row = stays.Groups[0].Row(0, 1, 0);
            check(Equals(page.Retry.Content, "Retry 1 folder") && page.Listed.Single().Path == open && stays.Left.SetEquals(new[] { open }) && !stays.LacksRights &&
                row.Path == open && row.Size == Format.Bytes(900) && row.Why == "This folder could not be moved: another program has it open.",
                "a folder with an open file in it stays in the list, and Retry takes it (" + page.Retry.Content + "; " + row.Size + "; " + row.Why + ")");
            page.Retry.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            for (int i = 0; i < 500 && page.Running; i++) await Task.Delay(20);
            await Idle(main);
            check(File.Exists(Path.Combine(root, "moved to", "open", "one.bin")) && !Directory.Exists(open) && page.Picked.Total == 0, "once it is closed Retry moves it");
            page.CopyMode.IsChecked = true;
            await Idle(main);

            // more items than are drawn one by one stand together by the folders they are in
            string many = Path.Combine(root, "many");
            var files = new List<string>();
            foreach (string place in new[] { "", "a", @"a\deep", "b" })
                for (int i = 0; i < 4; i++)
                {
                    Directory.CreateDirectory(Path.Combine(many, place));
                    files.Add(Path.Combine(many, place, "file " + i + ".bin"));
                    File.WriteAllBytes(files.Last(), Bytes(place == "b" ? 300 : 100, i));
                }
            Directory.CreateDirectory(Path.Combine(many, "c"));
            files.Add(Path.Combine(many, "c", "alone.bin"));
            File.WriteAllBytes(files.Last(), Bytes(50, 9));
            await page.AddPaths(files.ToArray());
            await Counted();
            for (int i = 0; i < 250 && page.Route.Left.Count != 4; i++) await Task.Delay(20);
            string drawn = string.Join(", ", page.Route.Left.Select(box => box.Name + " " + box.Bytes));
            check(drawn == "b 1200, a 800, many 400, alone.bin 50", "seventeen files are drawn as the folders they are in, the only one of its folder by its name (" + drawn + ")");
            page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle(main);
        }

        static async Task BulkFiles(MainWindow main, CopyView page, string root, Action<bool, string> check)
        {
            // Same leaf names on both sides, with different sizes. Include ties in the size sort.
            string a = Directory.CreateDirectory(Path.Combine(root, "batch a")).FullName;
            string b = Directory.CreateDirectory(Path.Combine(root, "batch b")).FullName;
            var paths = Enumerable.Range(0, 256).Select(i => Path.Combine(i % 2 == 0 ? a : b, $"sample {i / 2}.bin")).ToArray();
            for (int i = 0; i < paths.Length; i++) File.WriteAllBytes(paths[i], Bytes(1 + i % 37, i));

            var details = new (long Size, long Modified)[paths.Length];
            var found = FindFilesDialog.CheckPaths(paths, CancellationToken.None, dropped: false, details: details).Found;
            check(Enumerable.Range(0, paths.Length).All(i => found[i] == (paths[i], false) && details[i].Size == 1 + i % 37 &&
                details[i].Modified == File.GetLastWriteTimeUtc(paths[i]).ToFileTimeUtc()), "the picker matches sizes and dates by folder and exact name");

            File.WriteAllBytes(paths[8], Bytes(99, 1));
            await page.AddPaths(paths.Concat(new[] { paths[1], Path.Combine(a, "gone.bin") }).ToArray());
            await Idle(main);
            var items = page.Picked.Items;
            check(items.Count == paths.Length && Enumerable.Range(0, paths.Length).All(i => items[i].Path == paths[i] &&
                items.Bytes(i) == (i == 8 ? 99 : 1 + i % 37) && items.Modified(i) == File.GetLastWriteTimeUtc(paths[i]).ToFileTimeUtc()) &&
                LeftOut(page).Contains("gone.bin"), "a large drop uses fresh details, keeps the first path and reports the missing item");
            check(page.Listed.Select(item => item.Path).SequenceEqual(paths.OrderByDescending(path => new FileInfo(path).Length)),
                "a large list is ordered by size, keeping drop order for equal sizes");
            async Task Again()
            {
                page.Picked.Check(main);
                for (int i = 0; i < 500 && page.Picked.Locked; i++) await Task.Delay(20);
                await Idle(main);
            }
            page.Picked.Files.Pick(0, 0);
            File.WriteAllBytes(paths[8], Bytes(2, 8));
            File.WriteAllBytes(paths[9], Bytes(100, 9));
            string away = Path.Combine(a, "aside.bin");
            File.Move(paths[10], away);
            await Again();
            check(!page.Picked.Locked && page.Picked.Items.Bytes(8) == 2 && page.Picked.Items.Bytes(9) == 100 &&
                page.Picked.Items.Gone(10) && page.Picked.BatchNumbers.SequenceEqual(new[] { 8 }) &&
                page.Picked.ThereNumbers[0] == 9, "Refresh reads a large drop again, keeps the selection across a size change and marks missing files");
            File.Move(away, paths[10]);
            await Again();
            check(!page.Picked.Locked && !page.Picked.Items.Gone(10) && page.Picked.ThereNumbers.Length == paths.Length &&
                page.Picked.BatchNumbers.SequenceEqual(new[] { 8 }), "Refresh returns a missing file to the list without selecting it");
            page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.EndUndo();
            await Idle(main);

            await page.AddPaths(new[] { paths[8], paths[9], paths[10] });
            File.Move(paths[10], away);
            try
            {
                await Again();
                // Only two files still exist. The two highlighted rows include
                // the missing file, so the picture must light up just one.
                page.Picked.Files.Pick(1, 2);
                for (int i = 0; i < 250 && (page.Route.Left.Count != 2 || page.Route.Left.Count(box => !box.Dim) != 1); i++) await Task.Delay(20);
                check(page.Picked.BatchSum is { Count: 1, Folders: 0, Files: 1, Bytes: 2, More: false },
                    "a selection including a missing file counts only the file still there");
                check(page.Picked.BatchNumbers.SequenceEqual(new[] { 0 }) && page.Route.Left.Count == 2 &&
                    page.Route.Left.Where(box => !box.Dim).Select(box => box.Path).SequenceEqual(new[] { paths[8] }),
                    "a selection including a missing file lights only the file being copied");
            }
            finally { File.Move(away, paths[10]); }
            page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.EndUndo();
            await Idle(main);

            var rules = IgnoredPaths.Current;
            try
            {
                IgnoredPaths.Current = new IgnoredPaths(new[] { paths[1] });
                await page.AddPaths(new[] { paths[8] });
                await page.AddPaths(new[] { paths[1], paths[0] });
                await page.AddPaths(new[] { paths[37] });
                check(page.Listed.Select(item => item.Path).SequenceEqual(new[] { paths[8], paths[0], paths[37] }),
                    "a later add stays after an equal-size file even when ignoring something left a gap");
            }
            finally { IgnoredPaths.Current = rules; }
            page.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.EndUndo();
            await Idle(main);
        }

        static async Task ParallelTransfers(MainWindow main, CopyView first, string root, string output, Action<bool, string> check)
        {
            string copy = Path.Combine(root, "Draft.txt"), move = Path.Combine(root, "Receipt.txt");
            string target = Path.Combine(root, "Archive");
            File.WriteAllText(copy, "keep");
            File.WriteAllText(move, "move");
            Directory.CreateDirectory(target);
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // Pause as soon as the progress card can pause, before even a tiny file can finish.
            var content = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(
                ContentControl.ContentProperty, typeof(ContentControl));
            async Task<UI.Controls.BusyCard> Start(CopyView page, string path, bool moving)
            {
                UI.Controls.BusyCard reading = null;
                void Hold()
                {
                    if (main.BusyOverlay.Content is not UI.Controls.BusyCard card || card.Pause == null) return;
                    if (reading != null) reading.Changed -= Hold;
                    check(card == reading && card.BusyPause.IsEnabled && card.BusyPause.Visibility == Visibility.Visible &&
                        card.BusyCancel.IsEnabled, "the card that read the list can now pause and stop the " + (moving ? "move" : "copy"));
                    card.BusyPause.IsChecked = true;
                }
                void Watch(object sender, EventArgs args)
                {
                    if (main.BusyOverlay.Content is not UI.Controls.BusyCard card) return;
                    if (card.Pause != null) Hold();
                    else
                    {
                        reading = card;
                        reading.Changed += Hold;
                    }
                }
                await page.AddPaths(new[] { path });
                page.To.Text = target;
                if (moving) page.MoveMode.IsChecked = true;
                await Idle(main);
                content.AddValueChanged(main.BusyOverlay, Watch);
                try
                {
                    Click(page.Go);
                    for (int i = 0; i < 200; i++)
                    {
                        if (main.BusyOverlay.Content is UI.Controls.BusyCard card && card.Pause?.Paused == true) return card;
                        await Task.Delay(15);
                    }
                    throw new InvalidOperationException("The transfer did not get an independent progress card.");
                }
                finally
                {
                    content.RemoveValueChanged(main.BusyOverlay, Watch);
                    if (reading != null) reading.Changed -= Hold;
                }
            }
            async Task Finish(CopyView page, UI.Controls.BusyCard card)
            {
                card.BusyPause.IsChecked = false;
                for (int i = 0; i < 300 && page.Running; i++) await Task.Delay(15);
                await Idle(main);
            }

            // A copy from Explore or Compare folders can reuse a cleared Move page.
            first.Move(true);
            main.CopyTo(new[] { copy }, target);
            for (int i = 0; i < 300 && first.Running; i++) await Task.Delay(15);
            await Idle(main);
            check(!first.Running && first.CopyMode.IsChecked == true && first.MoveMode.IsChecked == false &&
                first.Listed.Single().Path == copy && first.To.Text == target,
                "a copy into an empty Move list resets the action to Copy");
            Click(first.ClearList);
            first.To.Clear();
            var a = await Start(first, copy, false);
            try
            {
                check(main.NewTransfer.IsVisible && main.NewTransfer.IsEnabled, "a running copy offers another transfer");
                Click(main.NewTransfer);
                var second = main.GetView<CopyView>("copy");
                check(first != second && second.EmptyList && main.ViewHost.IsEnabled, "new transfer gets a separate list");
                var b = await Start(second, move, true);
                try
                {
                    check(first.Running && second.Running && a != b && a.Pause.Paused && b.Pause.Paused &&
                        main.ToolActivities.Children.OfType<UI.Controls.ToolActivity>().Count(r => r.Page == "copy") == 2,
                        "independent copy and move have separate active workers and pause controls");
                    main.ActivityButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    main.UpdateLayout();
                    check(main.BusyOverlay.Content == b && b.Row.IsVisible && a.Row.IsVisible && b.Row.Paused && a.Row.Paused,
                        "both transfer rows stay visible in Tasks while the current progress card is open");
                    main.ActivityButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    b.Minimize();
                    var draft = main.ViewHost.Content as CopyView;
                    check(!main.BusyOverlay.IsVisible && b.Row.Paused && b.Pause.Paused && draft != null && draft != first &&
                        draft != second && draft.EmptyList && !draft.Picked.Locked && draft.Picked.Outcome == null,
                        "minimizing preserves the same paused transfer and leaves a fresh editable list");
                    b.Row.Open();
                    check(main.BusyOverlay.Content == b && b.Pause.Paused && a.Pause.Paused, "opening a task restores its own paused card");
                    await main.Capture(output + ".parallel.png");
                    using var undo = main.ScheduleWork("settings", "Undo", resource: MainWindow.WorkResource.FileChanges);
                    check(undo.Waiting, "undo waits for both file transfers");
                }
                finally { await Finish(second, b); }
                check(!second.Running && first.Running && a.Pause.Paused && !File.Exists(move) &&
                    File.ReadAllText(Path.Combine(target, "Receipt.txt")) == "move" && !File.Exists(Path.Combine(target, "Draft.txt")),
                    "resuming the move leaves the other job paused");
                await second.AddPaths(new[] { copy });
                Click(second.Go);
                await Idle(main);
                check(!second.Running && second.Files.Items.Count == 1 && first.Running && a.Pause.Paused &&
                    File.ReadAllText(copy) == "keep" && !File.Exists(Path.Combine(target, "Draft.txt")),
                    "a move cannot take the source or output of an active copy and stays listed for review");
                Click(second.ClearList);
                Click(main.PickTransfer);
                MainWindow.Pick(main.PickTransfer.ContextMenu, "Close list");
                check(main.ViewHost.Content is CopyView blank && blank.EmptyList && blank.Picked.Outcome == null,
                    "closing the second job returns to the empty list");
                Click(main.PickTransfer);
                MainWindow.Pick(main.PickTransfer.ContextMenu, "Close list");
                check(main.ViewHost.Content == first && main.BusyOverlay.Content == a, "return to the original paused copy");
            }
            finally { await Finish(first, a); }
            check(!first.Running && File.ReadAllText(copy) == File.ReadAllText(Path.Combine(target, "Draft.txt")) &&
                !main.NewTransfer.IsVisible && !main.PickTransfer.IsVisible, "the remaining copy finishes and the transfer controls clear");
            first.To.Clear();
        }

        /// <summary>What the bar at the foot of the list says could not be added, and why; empty while there is none.</summary>
        static string LeftOut(CopyView page) => !page.Picked.Missing.IsVisible ? "" :
            string.Join("\n", Children<TextBlock>(page.Picked.Missing).Where(t => t.IsVisible).Select(t => t.Text));

        static async Task Idle(MainWindow main) => await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

        /// <summary>Only administrators may change this from here on, and everyone may read it; or both as before.</summary>
        internal static void Shut(string path, bool on)
        {
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var item = Directory.Exists(path) ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
            var rights = new System.Security.AccessControl.DirectorySecurity();
            rights.SetAccessRuleProtection(true, false);
            void Allow(System.Security.Principal.SecurityIdentifier who, System.Security.AccessControl.FileSystemRights what) =>
                rights.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(who, what, item is DirectoryInfo
                    ? System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit
                    : System.Security.AccessControl.InheritanceFlags.None, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            Allow(new System.Security.Principal.SecurityIdentifier("S-1-5-32-544"), System.Security.AccessControl.FileSystemRights.FullControl);
            Allow(user, on ? System.Security.AccessControl.FileSystemRights.ReadAndExecute | System.Security.AccessControl.FileSystemRights.ChangePermissions : System.Security.AccessControl.FileSystemRights.FullControl);
            if (item is DirectoryInfo folder) folder.SetAccessControl(rights);
            else
            {
                var own = new System.Security.AccessControl.FileSecurity();
                own.SetSecurityDescriptorSddlForm(rights.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access), System.Security.AccessControl.AccessControlSections.Access);
                ((FileInfo)item).SetAccessControl(own);
            }
        }

        /// <summary>What needs administrator rights: the page asks for them, once, and what was left is done with them.</summary>
        static async Task WithRights(MainWindow main, CopyView page, string root, Action<bool, string> check)
        {
            const string question = "Needs administrator rights.";
            string source = Path.Combine(root, "for rights"), target = Path.Combine(root, "with rights"), sorted = Path.Combine(root, "sorted with rights");
            string set = Path.Combine(source, "set"), shut = Path.Combine(target, "set", "shut"), closed = Path.Combine(target, "closed"), images = Path.Combine(sorted, "Images");
            foreach (string folder in new[] { Path.Combine(set, "shut"), shut, closed, images }) Directory.CreateDirectory(folder);
            string one = Path.Combine(set, "one.bin"), two = Path.Combine(set, "shut", "two.bin"), three = Path.Combine(source, "three.bin"),
                photo = Path.Combine(source, "photo.jpg"), note = Path.Combine(source, "note.txt"), mine = Path.Combine(source, "protected", "mine.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(mine));
            foreach (string file in new[] { one, two, three, photo, note, mine }) File.WriteAllBytes(file, Bytes(3000 + file.Length, file.Length));

            // (only administrators may change these)
            string place = Path.Combine(root, "sorted in place"), held = Path.Combine(place, "held.jpg");
            string pair = Path.Combine(source, "pair"), halves = Path.Combine(root, "in halves"), first = Path.Combine(halves, "pair", "first"), second = Path.Combine(halves, "pair", "second");
            foreach (string folder in new[] { Path.Combine(place, "Images"), Path.Combine(pair, "first"), Path.Combine(pair, "second"), first, second }) Directory.CreateDirectory(folder);
            foreach (string file in new[] { held, Path.Combine(pair, "first", "a.bin"), Path.Combine(pair, "second", "b.bin") }) File.WriteAllBytes(file, Bytes(2000 + file.Length, file.Length));
            var all = new[] { shut, closed, images, Path.GetDirectoryName(mine), mine, place, held, first, second };
            foreach (string path in all) Shut(path, true);
            if (new UI.ExplorerFolder(closed).NeedsAdministrator(() => new[] { three }, false) == null)
            {
                check(Core.Elevation.IsAdministrator, "a folder only administrators may change is noticed, unless this is one");
                foreach (string path in all.Where(path => Directory.Exists(path) || File.Exists(path))) Shut(path, false);
                return;
            }

            // Where Windows gives the rights without asking anyone and the program that pastes is there, it is done for real.
            bool real = !Core.Elevation.WindowsAsks && PasteHere.CanAsk(new[] { three }, closed);
            int asked = 0;
            string keptShut = null;   // (what stays closed even to the rights)
            Action meanwhile = null;
            var did = new List<long>();
            Func<string, bool> byHand = null;   // (what is skipped in the window of the program with the rights)
            (bool, Core.Copy.CopyPlan.Report) Simulated(string[] paths, string folder, bool move, Core.Copy.CopyPlan.Earlier earlier)
            {
                asked++;
                meanwhile?.Invoke();
                foreach (string path in all.Where(path => path != keptShut && (Directory.Exists(path) || File.Exists(path)))) Shut(path, false);
                earlier?.MakeFolders();
                var plan = Core.Copy.CopyPlan.Make(paths, folder, Core.Copy.CopyClash.Skip, 4, CancellationToken.None, move: move, earlier: earlier);
                var skips = new Core.Copy.CopyItems(plan);
                for (int d = 0; byHand != null && d < plan.Folders; d++)
                    for (int i = plan.First[d], end = i + plan.Count[d]; i < end; i++)
                        if (byHand(plan.Parts[plan.PartOf[d]].Name(i))) skips.Skip(plan.PartOf[d], i);
                var result = Core.Copy.CopyRun.Run(plan, new Core.Copy.CopyOptions { Move = move, Items = skips }, CancellationToken.None);
                did.Add(result.Files + result.Moved);
                foreach (string path in all.Where(path => Directory.Exists(path) || File.Exists(path))) Shut(path, true);
                return (result.Failed + result.Skipped + result.Kept + result.TakenOff == 0, Core.Copy.CopyPlan.Report.Last(new MemoryStream(plan.Told(result, paths, skips).Saved())));
            }
            if (!real) PasteHere.WithRights = Simulated;
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 750 && !done(); i++) await Task.Delay(20);
                await Idle(main);
                return done();
            }
            string Said() => string.Join(" | ", Children<TextBlock>(page).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text));
            try
            {
                page.SortInto.Choices[0].IsChecked = true;
                page.CopyMode.IsChecked = true;
                page.To.Text = target;
                await page.AddPaths(new[] { set });
                string told = null;
                using (Answer(main, question, ok: false, dialog => told = string.Join(" ", Children<TextBlock>(dialog).Select(t => t.Text))))
                {
                    await Press(main, page);
                    await Until(() => told != null);
                }
                check(told?.Contains(shut) == true && Same(one, Path.Combine(target, "set", "one.bin")) && !File.Exists(Path.Combine(shut, "two.bin")) && page.Files.Items.Count == 1 && asked == 0,
                    "a folder inside that takes nothing without the rights is named once the rest is copied; No leaves it in the list: " + told);
                using (Answer(main, question, ok: true, null))
                {
                    page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(Same(two, Path.Combine(shut, "two.bin")) && page.Files.Items.Count == 0 && !page.Retry.IsVisible && !page.AsAdmin.IsVisible,
                    "Retry asks again, and Yes copies what was left" + (real ? ", with the rights Windows gave" : "") + ": " + Said());

                page.To.Text = closed;
                await page.AddPaths(new[] { three });
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(Same(three, Path.Combine(closed, "three.bin")) && page.Files.Items.Count == 0, "a target only administrators may change is asked about before the copy");

                page.MoveMode.IsChecked = true;
                page.To.Text = target;
                await page.AddPaths(new[] { mine });
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(!File.Exists(mine) && File.Exists(Path.Combine(target, "mine.bin")) && page.Files.Items.Count == 0, "an original only administrators may take away is moved");

                page.SortInto.Choices[1].IsChecked = true;
                page.To.Text = sorted;
                await page.AddPaths(new[] { photo, note });
                using (Answer(main, "Review move", ok: true, null))
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(!File.Exists(photo) && File.Exists(Path.Combine(images, "photo.jpg")) && File.Exists(Path.Combine(sorted, "Documents", "note.txt")) && page.Files.Items.Count == 0,
                    "sorting moves the files it may not move with the rights, each to its own folder: " + Said());

                page.InPlace.IsChecked = true;
                await page.AddPaths(new[] { held });
                using (Answer(main, "Review move", ok: true, null))
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(!File.Exists(held) && File.Exists(Path.Combine(place, "Images", "held.jpg")) && page.Files.Items.Count == 0,
                    "sorting inside its own folder moves a file that needs the rights too: " + Said());
                page.InPlace.IsChecked = false;
                page.SortInto.Choices[0].IsChecked = true;

                page.CopyMode.IsChecked = true;
                string fresh = Path.Combine(closed, "new", "deeper");
                page.To.Text = fresh;
                await page.AddPaths(new[] { three });
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(Same(three, Path.Combine(fresh, "three.bin")) && page.Files.Items.Count == 0, "a folder that is not there yet is made where only administrators may: " + Said());

                // Two folders that take nothing, and the rights open only one of them at first.
                PasteHere.WithRights = Simulated;
                keptShut = second;
                did.Clear();
                bool offered = false;
                meanwhile = () => main.Dispatcher.Invoke(() => offered |= page.Retry.IsEnabled && page.Retry.IsVisible || page.Go.IsEnabled);
                page.To.Text = halves;
                await page.AddPaths(new[] { pair });
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => did.Count == 1 && page.Retry.IsVisible && page.Retry.IsEnabled);
                }
                check(did.SequenceEqual(new long[] { 1 }) && !offered && page.Picked.Outcome.Title.StartsWith("Copied 1 file") && page.Picked.Outcome.Problem == "1 not copied" && page.Files.Items.Count == 1 && page.Retry.IsVisible && File.Exists(Path.Combine(first, "a.bin")) && !File.Exists(Path.Combine(second, "b.bin")),
                    "while the rights are at work nothing else can be started, and what they did not do stays to be tried again: " + Said());
                keptShut = null;
                using (Answer(main, question, ok: true, null))
                {
                    page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(did.SequenceEqual(new long[] { 1, 1 }) && Same(Path.Combine(pair, "second", "b.bin"), Path.Combine(second, "b.bin")) && page.Files.Items.Count == 0,
                    "Retry then does only what was left (" + string.Join(", ", did) + "): " + Said());
                meanwhile = null;

                // Several items at once: one is skipped in the window of that program, one stays unread even then.
                string mixed = Path.Combine(source, "mixed"), unread = Path.Combine(mixed, "unread"), locks = Path.Combine(root, "mixed there");
                string alpha = Path.Combine(mixed, "alpha.bin"), beta = Path.Combine(mixed, "beta.bin"), box = Path.Combine(mixed, "box");
                foreach (string folder in new[] { unread, box, locks }) Directory.CreateDirectory(folder);
                foreach (string file in new[] { alpha, beta, Path.Combine(unread, "hidden.bin"), Path.Combine(box, "c.bin"), Path.Combine(box, "d.bin") }) File.WriteAllBytes(file, Bytes(1000 + file.Length, file.Length));
                var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
                void Unread(bool on)
                {
                    var rights = new DirectoryInfo(unread).GetAccessControl();
                    if (on) rights.AddAccessRule(deny); else rights.RemoveAccessRule(deny);
                    new DirectoryInfo(unread).SetAccessControl(rights);
                }
                Directory.CreateDirectory(Path.Combine(locks, "box"));
                all = all.Append(Path.Combine(locks, "box")).ToArray();
                Shut(Path.Combine(locks, "box"), true);
                Unread(true);
                did.Clear();
                byHand = name => name == "d.bin";
                string Listed() => string.Join(", ", page.Files.Items.Cast<UI.Controls.QueueRow>().Select(row => row.Name).OrderBy(name => name));
                try
                {
                    page.To.Text = locks;
                    await page.AddPaths(new[] { alpha, beta, unread, box });
                    using (Answer(main, question, ok: true, null))
                    {
                        await Press(main, page);
                        await Until(() => did.Count == 1 && page.Retry.IsVisible && page.Retry.IsEnabled);
                    }
                    check(page.Files.Items.Count == 2 && page.Picked.Outcome.Title.StartsWith("Copied 3 files") && File.Exists(Path.Combine(locks, "box", "c.bin")) && !File.Exists(Path.Combine(locks, "box", "d.bin")) &&
                        page.Picked.Outcome.Groups.Any(group => group.Title == "Copied in part" && group.Items.Single().Name == "box") && page.Picked.Outcome.Problem == "1 not copied" && Said().Contains("Retry 2 folders |"),
                        "a file skipped by hand and a folder still unread stay in the list, and are not said to be copied (" + Listed() + "): " + Said());
                }
                finally { Unread(false); }
                byHand = null;
                using (Answer(main, question, ok: true, null))
                {
                    page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(did.SequenceEqual(new long[] { 1, 2 }) && page.Files.Items.Count == 0 && page.Picked.Outcome.Title.StartsWith("Copied 5 files") && page.Picked.Outcome.Problem == null &&
                    File.Exists(Path.Combine(locks, "box", "d.bin")) && File.Exists(Path.Combine(locks, "unread", "hidden.bin")),
                    "... and Retry does those two alone (" + string.Join(", ", did) + "), and counts them with the rest: " + Said());
                check(!Said().Contains("so not copied"), "... and says of no file that it was left out");

                // Sorted, with two folders that take nothing, of which the rights open one at first.
                string sorts = Path.Combine(root, "sorted in halves"), pictures = Path.Combine(sorts, "Images"), papers = Path.Combine(sorts, "Documents");
                foreach (string folder in new[] { pictures, papers }) Directory.CreateDirectory(folder);
                all = all.Append(pictures).Append(papers).ToArray();
                Shut(pictures, true);
                Shut(papers, true);
                var three3 = new[] { "p.jpg", "q.txt", "r.mp3" }.Select(name => Path.Combine(mixed, name)).ToArray();
                foreach (string file in three3) File.WriteAllBytes(file, Bytes(1500 + file.Length, file.Length));
                page.MoveMode.IsChecked = true;
                page.SortInto.Choices[1].IsChecked = true;
                page.To.Text = sorts;
                keptShut = papers;
                did.Clear();
                await page.AddPaths(three3);
                using (Answer(main, "Review move", ok: true, null))
                using (Answer(main, question, ok: true, null))
                {
                    await Press(main, page);
                    await Until(() => did.Count == 1 && page.Retry.IsVisible && page.Retry.IsEnabled);
                }
                check(File.Exists(Path.Combine(pictures, "p.jpg")) && File.Exists(three3[1]) && Listed() == "q.txt" && page.Picked.Outcome.Title.StartsWith("Moved 2 files") && page.Picked.Outcome.Problem == "1 not moved",
                    "sorting that is done in part with the rights says so, and keeps the rest (" + Listed() + "): " + Said());
                keptShut = null;
                using (Answer(main, question, ok: true, null))
                {
                    page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(() => page.Files.Items.Count == 0);
                }
                check(File.Exists(Path.Combine(papers, "q.txt")) && did.SequenceEqual(new long[] { 1, 1 }) && page.Files.Items.Count == 0 && page.Picked.Outcome.Title.StartsWith("Moved 3 files") && page.Picked.Outcome.Problem == null,
                    "... and Retry moves that too: " + Said());
                page.SortInto.Choices[0].IsChecked = true;

                // A move whose original could not go: Retry puts it over the copy that move made, and asks nothing.
                string own = Path.Combine(root, "own copy"), stuck = Path.Combine(mixed, "stuck.bin");
                Directory.CreateDirectory(own);
                File.WriteAllBytes(stuck, Bytes(5000, 5));
                page.To.Text = own;
                await page.AddPaths(new[] { stuck });
                bool other = Core.Copy.CopyPlan.OtherDriveForTests, asks = false;
                Core.Copy.CopyPlan.OtherDriveForTests = true;
                try
                {
                    using (File.Open(stuck, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        await Press(main, page);
                        await Until(() => page.Retry.IsVisible && page.Retry.IsEnabled);
                    }
                    string stayed = page.Picked.Outcome.Problem;
                    using (Answer(main, "Replace ", ok: false, _ => asks = true))
                    {
                        page.Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Until(() => page.Files.Items.Count == 0 || asks);
                    }
                    check(stayed == "1 copied, original kept" && !asks && !File.Exists(stuck) && Bytes(5000, 5).SequenceEqual(File.ReadAllBytes(Path.Combine(own, "stuck.bin"))) && page.Picked.Outcome.Problem == null,
                        "a move is finished over its own copy, without asking whether to replace it (" + stayed + (asks ? ", asked" : "") + "): " + Said());
                }
                finally { Core.Copy.CopyPlan.OtherDriveForTests = other; }
                page.CopyMode.IsChecked = true;

                await ManyRefused(main, page, root, Shut, check);
            }
            finally
            {
                PasteHere.WithRights = null;
                foreach (string path in all.Where(path => Directory.Exists(path) || File.Exists(path))) Shut(path, false);
                page.SortInto.Choices[0].IsChecked = true;
            }
        }

        /// <summary>A thousand files with long names that this account may not read or take away: one question, and what tells
        /// of them stays small.</summary>
        static async Task ManyRefused(MainWindow main, CopyView page, string root, Action<string, bool> shut, Action<bool, string> check)
        {
            const string question = "Needs administrator rights.";
            const int count = 1000;
            string many = Path.Combine(root, "many refused"), few = Path.Combine(root, "few allowed"), into = Path.Combine(root, "many to");
            foreach (string folder in new[] { many, few, into }) Directory.CreateDirectory(folder);
            string name = string.Concat(Enumerable.Repeat("a long name ", 9));
            for (int i = 0; i < count; i++) File.WriteAllText(Path.Combine(many, name + i + ".txt"), "refused " + i);
            for (int i = 0; i < 3; i++) File.WriteAllText(Path.Combine(few, "allowed " + i + ".txt"), "allowed " + i);
            var picked = Directory.GetFiles(many).Concat(Directory.GetFiles(few)).ToArray();
            var user = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var rights = new System.Security.AccessControl.DirectorySecurity();
            rights.SetAccessRuleProtection(true, false);
            // (the folder can be listed; its files are the administrators' alone)
            rights.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(new System.Security.Principal.SecurityIdentifier("S-1-5-32-544"), System.Security.AccessControl.FileSystemRights.FullControl,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow));
            rights.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(user,
                System.Security.AccessControl.FileSystemRights.ReadAndExecute | System.Security.AccessControl.FileSystemRights.ChangePermissions, System.Security.AccessControl.AccessControlType.Allow));
            new DirectoryInfo(many).SetAccessControl(rights);
            var sizes = new List<string>();
            double tallest = 0;
            int questions = 0;
            void Seen(Window dialog)
            {
                questions++;
                // (the window lies over the whole app: its card is what is seen)
                var card = Children<ScrollViewer>(dialog).Select(text => text.Parent as FrameworkElement).First(stack => stack is StackPanel);
                tallest = Math.Max(tallest, card.ActualHeight);
                sizes.Add((int)card.ActualWidth + " x " + (int)card.ActualHeight);
            }
            try
            {
                double before = main.ActualHeight;
                page.CopyMode.IsChecked = true;
                page.To.Text = into;
                await page.AddPaths(picked);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                using (Answer(main, question, ok: false, Seen))
                {
                    await Press(main, page);
                    for (int i = 0; i < 500 && questions == 0; i++) await Task.Delay(20);
                    await Idle(main);
                }
                long took = watch.ElapsedMilliseconds;
                page.Picked.Done.UpdateLayout();
                int rows = Children<ListViewItem>(page.Picked.Done).Count();
                check(questions == 1 && tallest < 300 && main.ActualHeight == before && rows > 0 && rows < 100 && page.Files.Items.Count == count && Directory.GetFiles(into).Length == 3,
                    count + " files that need the rights: one question (" + string.Join(", ", sizes) + "), the others are copied, and the list scrolls (" + rows + " rows made, " + took + " ms)");

                foreach (bool move in new[] { false, true })
                {
                    string there = Path.Combine(into, move ? "moved" : "copied");
                    Directory.CreateDirectory(there);
                    sizes.Clear();
                    questions = 0;
                    tallest = 0;
                    using (Answer(main, question, ok: false, Seen))
                    using (Answer(main, "1,000 items could not be", ok: !move, Seen))
                        await TransferHere.Run(main, "commander", picked, there, move);
                    check(questions == 2 && tallest < 560 && Directory.GetFiles(there).Length == 3,
                        "a paste of them in the app " + (move ? "after Cut " : "") + "asks once, and what it says at the end is no taller than " + (int)tallest + " (" + string.Join(", ", sizes) + ")");
                }
            }
            finally
            {
                shut(many, false);
                page.Picked.Refresh();
                page.Picked.ClearList.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle(main);
            }
        }

        /// <summary>Presses the page's action and waits until the run it starts is over.</summary>
        static async Task Press(MainWindow main, CopyView page)
        {
            await Idle(main);
            page.Go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 3000 && page.Running; i++) await Task.Delay(20);
            await Idle(main);
        }

        static readonly List<string> _notExpected = new List<string>();

        /// <summary>Answers the message window whose title starts with <paramref name="title"/> when it opens.</summary>
        static IDisposable Answer(MainWindow main, string title, bool ok, Action<Window> seen)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            bool answered = false;
            Window other = null;
            var open = new System.Diagnostics.Stopwatch();
            timer.Tick += (s, e) =>
            {
                var shown = main.OwnedWindows.OfType<Window>().Where(w => w.IsVisible).ToList();
                var dialog = answered ? null : shown.FirstOrDefault(w => w.Title.StartsWith(title));
                var button = dialog == null ? null : Children<Button>(dialog).SingleOrDefault(b => ok ? !b.IsCancel && b.Content is string : b.IsCancel);
                if (button != null)
                {
                    answered = true;
                    seen?.Invoke(dialog);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                // another question than the one expected: noted with what it says, and closed, or the check would stand still
                var question = System.Windows.Interop.ComponentDispatcher.IsThreadModal ? shown.LastOrDefault() : null;
                if (question != other) open.Restart();
                other = question;
                if (question == null || open.ElapsedMilliseconds < 5000) return;
                _notExpected.Add((answered ? "after the answer to" : "instead of") + " \"" + title + "\": " + question.Title + " | " +
                    string.Join(" | ", Children<TextBlock>(question).Select(t => t.Text).Where(text => text.Length > 0)));
                question.Close();
            };
            timer.Start();
            return new Stopper(timer);
        }


        sealed class Stopper : IDisposable
        {
            readonly DispatcherTimer _timer;
            internal Stopper(DispatcherTimer timer) => _timer = timer;
            public void Dispose() => _timer.Stop();
        }

        static byte[] Bytes(int size, int seed)
        {
            var data = new byte[size];
            new Random(seed).NextBytes(data);
            return data;
        }

        static bool Same(string a, string b) => File.Exists(b) && OrganizeRun.SameContents(a, b, CancellationToken.None);

        static bool SameTree(string a, string b)
        {
            if (!Directory.Exists(b)) return false;
            var here = Directory.EnumerateFiles(a, "*", SearchOption.AllDirectories).Select(p => p.Substring(a.Length)).ToList();
            var there = Directory.EnumerateFiles(b, "*", SearchOption.AllDirectories).Select(p => p.Substring(b.Length)).ToList();
            return here.Count == there.Count && here.All(name => Same(a + name, b + name));
        }
    }
}
