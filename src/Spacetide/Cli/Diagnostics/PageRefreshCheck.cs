using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        internal int GoneCount => _list.Gone;
    }

    public partial class DuplicatesView
    {
        internal void MarkFirstForTest() => MarkByHand(_groups[0], _groups[0].Files[0], true);
        /// <summary>What follows when copies went.</summary>
        internal void ListFoldersAgainForTest()
        {
            ForgetFolders();
            ShowState();
        }
        internal FolderCompare Compared => Comparing && _reading == null ? _compare : null;
    }
}

namespace Spacetide.UI.Controls
{
    internal partial class QueueList
    {
        internal long BatchBytes => _batch.Bytes;
        internal bool SaysGone => Missing.Visibility == Visibility.Visible;
        internal int NumberOf(string path) => Enumerable.Range(0, _items.Count).First(i => _items[i].Path == path);
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --view rename --action refresh-check. On every page Refresh reads again what that page shows, or says why it
        // cannot: files in a folder of its own change behind the lists of Rename, Copy / Move, Delete and Duplicates.
        async Task CheckRefresh(string image)
        {
            string report = image + ".refresh.txt";
            void Check(bool ok, string message)
            {
                File.AppendAllText(report, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
                if (!ok) throw new InvalidOperationException(message);
            }
            string Tip() => RefreshBtn.ToolTip as string ?? "";
            void Press() => RefreshBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            string folder = Path.Combine(Path.GetTempPath(), "refresh-" + Guid.NewGuid().ToString("N"));
            string At(string name) => Path.Combine(folder, name);
            void Fresh()
            {
                Directory.CreateDirectory(At("Album"));
                foreach (string name in new[] { "one.txt", "two.txt", "three.txt", @"Album\four.txt" }) File.WriteAllText(At(name), name);
            }
            string[] Listed() => new[] { At("one.txt"), At("two.txt"), At("three.txt"), At("Album") };
            void Disturb()
            {
                File.Delete(At("one.txt"));
                File.WriteAllText(At("two.txt"), new string('x', 5000));
            }
            try
            {
                Fresh();
                ShowView("rename");
                var rename = GetView<RenameView>("rename");
                Check(await WaitForPage(() => rename.PreviewIdle), "Rename opens.");
                Check(!RefreshBtn.IsEnabled && Tip() == ToolList.NothingToCheck, "With an empty list Refresh is off on Rename and says why.");
                rename.AddPaths(Listed().Take(3).ToArray());
                Check(await WaitForPage(() => rename.PreviewIdle && rename.PreviewCount == 3) && RefreshBtn.IsEnabled && Tip().StartsWith("Refresh the list"),
                    "With names listed Refresh says what it does.");
                Disturb();
                Press();
                Check(await WaitForPage(() => rename.PreviewIdle && rename.GoneCount == 1) && rename.PreviewCount == 3, "Rename marks the listed file that is gone and keeps the others.");
                await Capture(image + ".rename.png");

                foreach (string page in new[] { "copy", "delete" })
                {
                    Fresh();
                    ShowView(page);
                    var view = (FrameworkElement)ViewHost.Content;
                    var list = (QueueList)view.FindName("Picked");
                    bool Idle() => list.CanCheck && !list.Counting;   // (a folder is listed at once and counted meanwhile)
                    Check(!RefreshBtn.IsEnabled && Tip() == ToolList.NothingToCheck, page + ": with an empty list Refresh is off and says why.");
                    var adding = view is CopyView copy ? copy.AddPaths(Listed()) : ((DeleteFilesView)view).AddPaths(Listed());
                    await adding;
                    Check(await WaitForPage(() => Idle() && RefreshBtn.IsEnabled) && list.Total == 4 && list.BatchCount == 4 && Tip().StartsWith("Refresh the list"),
                        page + $": with items listed Refresh says what it does ({list.Total} listed, {list.BatchCount} taken, on: {RefreshBtn.IsEnabled}, \"{Tip()}\").");
                    long before = list.BatchBytes;
                    Press();
                    Check(!list.CanCheck && !RefreshBtn.IsEnabled, page + ": while it looks, Refresh waits.");
                    Check(await WaitForPage(Idle) && list.Total == 4 && list.BatchCount == 4 && list.BatchBytes == before && !list.SaysGone, page + ": nothing changed, and the list is as it was.");
                    Disturb();
                    Press();
                    Check(await WaitForPage(() => Idle() && list.BatchCount == 3) && list.Total == 4 && list.SaysGone && list.BatchBytes > before + 4000,
                        page + ": the file that is gone stays listed, marked, and is not counted; the new size of another is.");
                    var row = list.Files.Items.Cast<QueueRow>().Single(r => r.Path == At("one.txt"));
                    Check(row.Tag == "Gone" && !list.BatchNumbers.Contains(list.NumberOf(At("one.txt"))), page + ": its row says so, and the run leaves it out.");
                    await Capture(image + "." + page + ".png");
                    File.WriteAllText(At("one.txt"), "back");
                    Press();
                    Check(await WaitForPage(() => Idle() && list.BatchCount == 4) && !list.SaysGone, page + ": a file that is there again is an ordinary item again.");
                    File.Delete(At("one.txt"));
                    Press();
                    Check(await WaitForPage(() => Idle() && list.SaysGone), page + ": gone once more.");
                    Find<Button>(list.Missing, b => Equals(b.Content, "Remove from list")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Check(list.Total == 3 && !list.SaysGone, page + ": Remove from list takes off what is gone.");
                }

                // A folder too large to be listed again: the scan that holds it is brought up to date from Windows' record of changes
                Fresh();
                string big = Path.Combine(folder, "Big"), inner = Path.Combine(big, "inner"), gone = Path.Combine(folder, "Goes");
                Directory.CreateDirectory(inner);
                Directory.CreateDirectory(gone);
                foreach (string path in new[] { Path.Combine(big, "a.bin"), Path.Combine(inner, "b.bin"), Path.Combine(gone, "c.bin") }) File.WriteAllBytes(path, new byte[7000]);
                int listFor = QueueList.QuickLook.ListFor;
                var shown = AppState.I.Tree;
                try
                {
                    QueueList.QuickLook.ListFor = 0;
                    foreach (string page in new[] { "copy", "delete" })
                    {
                        Directory.CreateDirectory(gone);
                        File.WriteAllBytes(Path.Combine(gone, "c.bin"), new byte[7000]);
                        File.Delete(Path.Combine(inner, "new.bin"));
                        AppState.I.SetTree(ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
                        ShowView(page);
                        var view = (FrameworkElement)ViewHost.Content;
                        var list = (QueueList)view.FindName("Picked");
                        bool Idle() => list.CanCheck && !list.Counting;
                        if (list.Total > 0) list.ClearList.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        await (view is CopyView copy ? copy.AddPaths(new[] { big, gone }) : ((DeleteFilesView)view).AddPaths(new[] { big, gone }));
                        Check(await WaitForPage(Idle) && list.Total == 2 && list.BatchBytes == 21000, $"{page}: two folders of a scan are listed ({list.Total}, {list.BatchBytes}).");
                        QueueList.QuickLook.Used = 0;
                        Press();
                        Check(await WaitForPage(Idle) && QueueList.QuickLook.Used == 2 && list.BatchBytes == 21000 && !list.SaysGone, $"{page}: with nothing new the scan says the same, and no folder is listed ({QueueList.QuickLook.Used}, {list.BatchBytes}).");
                        File.WriteAllBytes(Path.Combine(inner, "new.bin"), new byte[500]);
                        Directory.Delete(gone, true);
                        QueueList.QuickLook.Used = 0;
                        Press();
                        Check(await WaitForPage(() => Idle() && list.BatchCount == 1) && QueueList.QuickLook.Used == 1 && list.BatchBytes == 14500 && list.SaysGone,
                            $"{page}: a file that came into a folder counts, and a folder that went is marked ({QueueList.QuickLook.Used}, {list.BatchBytes}, {list.SaysGone}).");
                        Check(AppState.I.Tree.FindByPath(Path.Combine(inner, "new.bin")) < 0, page + ": the scan on show is left as it is.");
                    }
                }
                finally
                {
                    QueueList.QuickLook.ListFor = listFor;
                    AppState.I.SetTree(shown);
                }

                // Duplicates: the same search again, with a question only where marks would be lost
                Fresh();
                foreach (string name in new[] { "copy 1.bin", "copy 2.bin", "copy 3.bin" }) File.WriteAllBytes(At(name), new byte[3 << 20]);
                ShowView("dupes");
                var dupes = GetView<DuplicatesView>("dupes");
                Check(!RefreshBtn.IsEnabled && Tip() == "No search yet. Choose Find duplicates.", "Before a search Refresh is off on Duplicates and says why.");
                dupes.SetLocations(folder);
                dupes.SkipSystem.IsChecked = false;
                await dupes.RunSearchForTest();
                Check(dupes.ResultSummary.Text.StartsWith("1 set, 3 files") && RefreshBtn.IsEnabled && Tip().StartsWith("Search again"), "After a search Refresh says that it searches again.");
                dupes.UseExistingScan.IsChecked = true;
                File.WriteAllBytes(At("copy 4.bin"), new byte[3 << 20]);
                Press();
                Check(!RefreshBtn.IsEnabled && Tip() == "A search is running.", "While it searches, Refresh waits.");
                Check(await WaitForPage(() => dupes.CanRefresh, seconds: 10) && dupes.ResultSummary.Text.StartsWith("1 set, 4 files"), "Refresh finds a copy made since, also where scans are reused.");
                dupes.MarkFirstForTest();
                string asked = null;
                var answer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                answer.Tick += (s, e) =>
                {
                    if (OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is not Window question) return;
                    answer.Stop();
                    asked = question.Title;
                    question.Close();
                };
                answer.Start();
                Press();
                answer.Stop();
                Check(asked == "Search again?" && dupes.CanRefresh && dupes.Marks.Marked == 1, "With marks set Refresh asks first, and Cancel keeps them.");
                asked = null;
                answer.Start();
                dupes.SelectTools.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, Key.Delete) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                await WaitForPage(() => asked != null, seconds: 5);
                answer.Stop();
                Check(asked == "Move 1 marked copy to the Recycle Bin?" && dupes.Marks.Marked == 1, "Del is about the marked copies, also where the keyboard is beside the list: " + asked);

                // two folders side by side: read again with Refresh, and when the page is come back to
                string left = At("Alike left"), right = At("Alike right");
                foreach (string side in new[] { left, right })
                {
                    Directory.CreateDirectory(side);
                    for (int i = 0; i < 4; i++) File.WriteAllBytes(Path.Combine(side, i + ".dat"), Enumerable.Repeat((byte)(i + 1), 2 << 20).ToArray());
                }
                File.WriteAllBytes(Path.Combine(left, "missing.dat"), new byte[1 << 20]);
                string pair = Core.ScanSet.Canonical(new[] { left, right });
                var cancelChange = Cli.DeleteFilesPageCheck.AnswerLocationChange(this, false);
                dupes.SetLocations(pair);
                Check(await cancelChange && dupes.Marks.Marked == 1, "Cancel keeps the current results and their marks.");
                var change = Cli.DeleteFilesPageCheck.AnswerLocationChange(this, true);
                dupes.SetLocations(pair);
                Check(await change && !dupes.CanRefresh, "Changing locations clears the old results after confirmation.");
                await dupes.RunSearchForTest();
                dupes.FoldersTab.IsChecked = true;
                Check(await WaitForPage(() => dupes.CompareBtn.IsEnabled && dupes.CompareBtn.IsVisible), "Two folders with the same files are found.");
                dupes.CompareBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(await WaitForPage(() => dupes.Compared != null) && dupes.Compared.AlikeText.Text == "89% alike" && RefreshBtn.IsEnabled && Tip().StartsWith("Compare both folders again"),
                    "Side by side Refresh says that it compares them again.");
                Press();
                Check(!RefreshBtn.IsEnabled && await WaitForPage(() => dupes.Compared != null) && dupes.Compared.List.Items.Count == 5 && RefreshBtn.IsEnabled, "Nothing changed, and the comparison is as it was.");
                File.Copy(Path.Combine(left, "missing.dat"), Path.Combine(right, "missing.dat"));
                Press();
                Check(await WaitForPage(() => dupes.Compared?.AlikeText.Text == "100% alike") && !dupes.Compared.CopyBtn.IsVisible, "After the missing file was copied Refresh finds both the same.");
                dupes.ListFoldersAgainForTest();
                Check(await WaitForPage(() => dupes.CompareBtn.IsEnabled && dupes.CompareBtn.IsVisible), "The list of folders is made anew when copies went.");
                dupes.CompareBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(await WaitForPage(() => dupes.Compared?.AlikeText.Text == "100% alike"), "The new list still knows the file that was copied after the search.");
                ShowView("rename");
                File.Delete(Path.Combine(right, "0.dat"));
                ShowView("dupes");
                Check(await WaitForPage(() => dupes.Compared?.AlikeText.Text == "78% alike") && dupes.Compared.CopyBtn.IsVisible, "What changed while another page was open is there on return.");
                File.Delete(Path.Combine(right, "1.dat"));
                dupes.FilesChanged(new[] { right });
                Check(await WaitForPage(() => dupes.Compared?.AlikeText.Text == "56% alike"), "Files SpaceTide deletes are seen while the comparison is on show.");
                Directory.Delete(right, true);
                Press();
                Check(await WaitForPage(() => dupes.Tabs.IsVisible), "When one of the folders is gone the list of folders comes back.");

                // a set taken off the list of folders
                for (byte set = 1; set < 3; set++)
                    foreach (string side in new[] { "Left ", "Right " })
                    {
                        Directory.CreateDirectory(At(side + set));
                        File.WriteAllBytes(Path.Combine(At(side + set), "same.dat"), Enumerable.Repeat((byte)(set + 50), set << 20).ToArray());
                    }
                change = Cli.DeleteFilesPageCheck.AnswerLocationChange(this, true);
                dupes.SetLocations(folder);
                Check(await change, "Changing location also warns with unmarked results.");
                dupes.UseExistingScan.IsChecked = false;
                await dupes.RunSearchForTest();
                dupes.FoldersTab.IsChecked = true;
                var folders = ((Views.FolderSets)dupes.FolderHost.Content).List;
                Check(await WaitForPage(() => dupes.CompareBtn.IsEnabled && folders.Items.Count == 2), "Two sets of folders are listed: " + folders.Items.Count);
                folders.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, Key.Delete) { RoutedEvent = Keyboard.KeyDownEvent });
                bool off = folders.Items.Count == 1;
                dupes.ListFoldersAgainForTest();
                Check(await WaitForPage(() => dupes.CompareBtn.IsEnabled && folders.Items.Count > 0) && off && folders.Items.Count == 1, "A set taken off the list stays off it when the folders are worked out again.");

                foreach (var (page, says) in new[] { ("log", "Read the log again"), ("scans", "Read the scan history again"), ("errors", "Read the error log again"), ("notifications", "Refresh"), ("settings", "Nothing on this page"), ("about", "Nothing on this page") })
                {
                    ShowView(page);
                    Check(Tip().StartsWith(says) && RefreshBtn.IsEnabled == (page is "log" or "scans" or "errors" or "notifications"), page + ": Refresh says what it reads, or that there is nothing to read.");
                }
                ShowView("home");
                string local = GetView<HomeView>("home").LocalTarget;
                Check(local == null ? !RefreshBtn.IsEnabled && Tip() == "Nothing is scanned yet." :
                    RefreshBtn.IsEnabled && Tip() == $"Refresh the scan of {LocationButton.Label(local)} (F5).",
                    "Overview: Refresh covers the ready local drives, independently of the open scan.");
                Check(RefreshMore.IsEnabled == (local != null), "Overview: the arrow beside Refresh goes with it.");
                await CheckRescan(Path.Combine(folder, "Scan_ned"), Check);
            }
            catch (Exception ex) { File.AppendAllText(report, "FAIL " + ex + Environment.NewLine); }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        /// <summary>Under the arrow beside Refresh, and with Ctrl+F5: everything read again, in the folder that is open or in all of the scan.
        /// Two wrong sizes in the scan that nothing was recorded about show what was read.</summary>
        async Task CheckRescan(string place, Action<bool, string> check)
        {
            string inner = Path.Combine(place, "In_ner"), beside = Path.Combine(place, "Beside");
            string one = Path.Combine(inner, "deep", "one.txt"), other = Path.Combine(beside, "other.txt");
            foreach (string file in new[] { one, other })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, new byte[5000]);
            }
            await StartScanAsync(place, ScanMethod.Enumerate, forceFull: true, resultView: "explore");
            var state = AppState.I;
            string Offers() => string.Join(", ", BuildRefreshMenu().Items.OfType<MenuItem>().Where(item => item.IsEnabled).Select(item => item.Header + " " + item.InputGestureText));
            check(RefreshMore.IsEnabled && Offers() == "Full scan of Scan__ned Ctrl+F5", "At the top of a scan only all of it can be read again: " + Offers());
            check(BuildRefreshMenu().Items[0] is MenuItem { IsEnabled: false, Header: TextBlock note } && note.Text == Words.Get("Reads everything again, not only what changed. Takes longer."),
                "The menu begins with what sets a full scan apart from Refresh.");
            void Mistake()
            {
                foreach (string file in new[] { one, other }) state.Tree.AdjustFile(state.Tree.FindByPath(file), 1, 1);
            }
            string Sizes() => string.Join(", ", new[] { one, other }.Select(file => state.Tree.Size[state.Tree.FindByPath(file)]));
            async Task<string> After(Action act)
            {
                var before = state.Tree;
                act();
                await WaitForPage(() => !IsBusy && state.Tree != before, 20);
                return Sizes();
            }
            state.Navigate(state.Tree.FindByPath(inner));
            check(Offers() == "Full scan of In__ner Ctrl+F5, Full scan of Scan__ned ", "In a folder that folder comes first, then all of the scan: " + Offers());
            Mistake();
            string late = Path.Combine(inner, "late.txt");
            File.WriteAllText(late, "late");
            string sizes = await After(() => Answer("Ctrl+F5", false, false, false));
            check(sizes == "5000, 1" && state.Tree.FindByPath(late) >= 0, "Ctrl+F5 reads the open folder with everything in it, and nothing else: " + sizes);
            check(state.Tree.Target == place && state.Tree.GetPath(state.Folder) == inner && _current == "explore", "The folder stays open in the same scan.");
            check(state.Tree.CheckStructure() == "" && state.Tree.JournalId != 0 == (DirectoryScanner.WhyNotRefreshable(state.Tree.FullIndex, VolumeInfo.ForPath(place)) == null),
                "The scan is sound and can still be refreshed: " + DirectoryScanner.WhyNotRefreshable(state.Tree.FullIndex, VolumeInfo.ForPath(place)));
            Mistake();
            sizes = await After(() => Pick(BuildRefreshMenu(), "Full scan of In__ner"));
            check(sizes == "5000, 1", "The first entry does the same: " + sizes);
            sizes = await After(() => Pick(BuildRefreshMenu(), "Full scan of Scan__ned"));
            check(sizes == "5000, 5000" && state.Tree.GetPath(state.Folder) == inner, "The other entry reads all of the scan: " + sizes);
            foreach (string view in new[] { "files", "types", "changes" })
            {
                ShowView(view);
                check(RefreshMore.IsEnabled && Offers() == "Full scan of Scan__ned Ctrl+F5", view + ": it looks at all of the scan, whatever is open in Explore: " + Offers());
                await OpenLocations(view, inner);
                check(_current == view && Offers() == "Full scan of In__ner Ctrl+F5, Full scan of Scan__ned ", view + ": it looks at one folder, which comes first: " + Offers());
                Mistake();
                sizes = await After(() => Answer("Ctrl+F5", false, false, false));
                check(sizes == "5000, 1" && _current == view && state.Tree.Target == place && state.Tree.GetPath(state.ExploreRoot) == inner,
                    view + ": Ctrl+F5 reads that folder, and the page stays with it: " + sizes);
                await OpenLocations(view, place);
            }
            foreach (string view in new[] { "rename", "copy", "settings" })
            {
                ShowView(view);
                check(!RefreshMore.IsEnabled, view + ": no scan on show, nothing to rescan.");
            }
        }
    }
}
