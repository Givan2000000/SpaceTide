#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    public partial class RecoverView
    {
        List<RecoverRow> Rows() => _shown.Cast<RecoverRow>().ToList();

        Button StopOfWork => MainWindow.Descendants<Button>(Work).Single(button => ReferenceEquals(button.Style, FindResource("TaskStopWord")));

        /// <summary>
        /// --view recover --action "lab|&lt;an empty folder&gt;": the page's own steps on the made-up NTFS drive of the
        /// fixtures (thirteen deleted files: seven still there, two there in part, two more in a restore point - a
        /// folder next to the one restored into stands in for it) - its list, its check of every file, its restore
        /// into the folder, then its saving of what is left of the two in part - with what each row said, whether
        /// each restored file holds the bytes it should, and whether what is not complete, and what is only as it
        /// was on the day of the restore point, were kept apart; written to &lt;picture&gt;.recover.txt.  No real
        /// drive is read.
        /// </summary>
        internal Task LabForRender { get; private set; } = Task.CompletedTask;

        async Task RunLab(string folder)
        {
            var report = new List<string>();
            try
            {
                var volume = new VolumeInfo { Root = "X:\\", Letter = 'X', FileSystem = "NTFS", Label = Words.Get("Made up"), SeekPenalty = true, Trim = false, IsReady = true };
                var source = new RecoverySource(volume, new[] { volume.Root });
                _sources = new[] { source };
                _target = volume.Root;
                Locations.SetTarget(_target);
                FindBtn.IsEnabled = true;
                source.Bin.Items.Add(new RecycleBinList.Item { Original = @"X:\Old\missing.mp4", Size = 1L << 32 });
                ShowBin.IsChecked = true;
                Rebuild();
                bool binEmpty = _shown.Count == 0 && EmptyNote.Visibility == Visibility.Visible && !RestoreBtn.IsEnabled &&
                    !FindBtn.IsVisible && !LostBtn.IsVisible && !ClearList.IsVisible && !Strip.IsVisible && !ScanPanel.IsVisible;
                source.Bin.Items.Add(new RecycleBinList.Item { Original = @"X:\Old\letter.txt", Size = 12, Present = true });
                source.Bin.Items.Add(new RecycleBinList.Item { Original = @"X:\Old\folder", Size = 30, Present = true, IsFolder = true });
                Rebuild();
                bool binItems = !ClearList.IsVisible && !MarkComplete.IsVisible && _shown.Count == 2 && Rows().All(r => r.BinItem.Present) && RestoreBtn.IsEnabled &&
                                Summary.Text.Contains(Format.Bytes(42));
                report.Add($"Recycle Bin: a leftover record alone shows an empty bin: {binEmpty}. With a file and folder present, both are listed and counted: {binItems}.");
                bool Listed(string text, int kinds, params string[] names)
                {
                    Search.Text = text;
                    _searchDelay.Stop();
                    SetKinds(kinds);
                    return _shown.Count == names.Length && Rows().All(r => names.Contains(r.Name));
                }
                source.Bin.Items.Add(new RecycleBinList.Item { Original = @"X:\Old\album.png\", Present = true, IsFolder = true });
                bool binFilters = Listed("folder:", 0, "folder", "album.png") && Listed("file:", 0, "letter.txt") &&
                    Listed("ext:txt;mp4", 0, "letter.txt") && Listed("video:", 0) && Listed("is:noext", 0) && Listed("pic:", 0) && Listed("", KindFilter.Bit(FileCategory.Images));
                source.Bin.Items.RemoveAt(source.Bin.Items.Count - 1);
                binFilters &= Listed("", 0, "folder", "letter.txt");
                report.Add($"Recycle Bin keeps folders out of file kind and extensionless file filters: {binFilters}.");
                bool FirstSearch() => !FindBtn.IsVisible && !ClearList.IsVisible && !LostBtn.IsVisible && !ScanPanel.IsVisible && RestoreBtn.IsVisible;
                bool binPrompt = FirstSearch();
                List.SelectedIndex = 1;
                string chosen = _shown[1].Name;
                Rebuild(live: true);
                binPrompt &= List.SelectedItem is RecoverRow selected && selected.Name == chosen;
                List.SelectedIndex = 0;
                binPrompt &= FirstSearch() && !HasSearch && _runs == null;
                bool FreeSpaceButton(bool enabled) => LostBtn.IsVisible == enabled && LostBtn.IsEnabled == enabled;
                bool FirstChoices() => CanStartFree && FreeSpaceButton(true) && LostBtn.Parent == InitialSearch && FindBtn.Visibility == Visibility.Visible;
                ShowDeleted.IsChecked = true;
                UpdateLayout();
                bool beforeSearch = FirstChoices() && FindBtn.Style == V.StyleOf("Primary") && FindBtn.Parent == InitialSearch && FindBtn.IsVisible && !HasSearch &&
                    !Notice.IsVisible && !Panes.SideUseful && !List.IsVisible && !ResultsFoot.IsVisible && !ScanPanel.IsVisible && !Strip.IsVisible &&
                    SearchGuide.Children.Count == 3 && !_switching && _work.IsCompleted &&
                    !MainWindow.Descendants<TextBlock>(SearchGuide).Any(t => t.Text.Contains("Recycle Bin"));
                await _main.Capture(folder + ".ready.png");
                ShowBin.IsChecked = true;
                binPrompt &= FirstSearch();
                ShowDeleted.IsChecked = true;
                report.Add($"Recycle Bin hides deleted file searches, also with a row selected and after switching tabs: {binPrompt}.");
                source.Search = DeletedSearch.From(Spacetide.Cli.RestoreFixtures.SampleDrive(out _));
                Rebuild();
                bool afterSearch = FreeSpaceButton(true) && FindBtn.IsVisible && ScanLabel.Text == "Rescan for deleted files" &&
                    FindBtn.IsEnabled && Strip.IsAncestorOf(FindBtn) && Strip.IsAncestorOf(LostBtn) && Strip.IsAncestorOf(RestoreBtn);
                ShowBin.IsChecked = true;
                bool inBin = FreeSpaceButton(false) && FirstSearch();
                ShowDeleted.IsChecked = true;
                var finishCheck = new TaskCompletionSource<bool>();
                _checkTask = finishCheck.Task;
                UpdateBar();
                bool duringCheck = FreeSpaceButton(false) && !FindBtn.IsEnabled && !RestoreBtn.IsEnabled;
                // A drive switch drops the current search even when its last checks are still finishing.
                var dropped = DropSearch();
                bool whileDropping = !dropped.IsCompleted && FreeSpaceButton(false);
                finishCheck.SetResult(true);
                await dropped;
                Rebuild();
                bool afterDrop = FirstChoices();
                report.Add($"free space button with correct state: available for a whole drive before a search {beforeSearch}, after search {afterSearch}, in the bin {inBin}, during checks {duringCheck}, while dropping the search {whileDropping}, available again after dropping it {afterDrop}");

                var scan = Spacetide.Cli.RestoreFixtures.SampleDrive(out var original);
                source.Search = DeletedSearch.From(scan);
                // The restore point: it has the picture whose clusters are another file's now, as it was deleted -
                // and the film the drive erased, as it was ten days before.
                var d = scan.Files;
                int Of(string name) => Enumerable.Range(0, d.Count).First(i => d.NameOf(i) == name);
                string point = folder.TrimEnd('\\') + "-point";
                if (System.IO.Directory.Exists(point)) System.IO.Directory.Delete(point, true);
                var earlier = Spacetide.Cli.SampleFiles.Mp4(91, 30_000);
                Spacetide.Cli.RestoreFixtures.PutInPoint(point, @"Docs\taken.jpg", original["taken.jpg"], d.Modified[Of("taken.jpg")]);
                Spacetide.Cli.RestoreFixtures.PutInPoint(point, @"Docs\clip.mp4", earlier, d.Modified[Of("clip.mp4")] - 10 * 864_000_000_000L);
                var expected = new Dictionary<string, byte[]>(original) { ["clip.mp4"] = earlier };
                var points = new RestorePoints();
                points.Add(point, DateTime.UtcNow.AddDays(-2));
                source.Search.Points = points;
                source.Collect(CancellationToken.None);
                ShowDeleted.IsChecked = true;
                Rebuild();
                report.Add($"listed: {_shown.Count} files, {source.CouldBeWhole} of which could be whole and {source.LostPart} lost part of its space, of {source.Search.Files.Count} deleted");
                report.Add("restore points: " + PointsNote(source));
                bool typeFilter = Listed("video:", 0, "clip.mp4") && Listed("ext:mp4;jpg", KindFilter.Bit(FileCategory.Images), "taken.jpg", "photo.jpg");
                report.Add($"Permanently deleted files accept video and extension filters together with Kind: {typeFilter}.");
                binFilters &= typeFilter;
                Search.Clear();
                _searchDelay.Stop();
                SetKinds(0);
                var png = Rows().Single(r => r.Name == "picture.png");
                List.SelectedItem = png;
                bool pending = PreviewHint.Visibility == Visibility.Visible && PreviewAction.IsEnabled && PartView.Content == null;
                PreviewAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await _checkTask;
                UpdateBar();
                await _previewRead;
                bool preview = pending && source.CheckedCount == 1 && !_automaticChecks && PartView.Content is PartPhoto &&
                               DamagePanel.Visibility == Visibility.Collapsed && Enlarge.IsVisible;
                report.Add($"Check now shows a complete picture without resuming other checks: {preview}.");

                // Exercise the real modal so it closes before the later confirmation tests.
                var previous = Dialogs.PictureIn;
                Dialogs.PictureIn = null;
                try
                {
                    bool shown = false;
                    var close = Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var viewer = _main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
                        if (viewer == null) return;
                        shown = viewer.Title == png.Name && MainWindow.Descendants<PartPhoto>(viewer).Any();
                        viewer.Close();
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                    Enlarge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    close.Abort();
                    report.Add($"Preview opens a larger picture: {shown}.");
                    preview &= shown;
                }
                finally { Dialogs.PictureIn = previous; }

                // A double click opens the file itself; here the program is not started, only what it would be given is noted.
                string opened = null;
                _launch = path => opened = path;
                async Task<string> Opened(RecoverRow row, Func<ListViewItem, object> hit = null)
                {
                    opened = null;
                    List.SelectedItem = row;
                    List.ScrollIntoView(row);
                    UpdateLayout();
                    var item = (ListViewItem)List.ItemContainerGenerator.ContainerFromItem(row);
                    List.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                        { RoutedEvent = Control.MouseDoubleClickEvent, Source = hit?.Invoke(item) ?? item });
                    for (int wait = 0; opened == null && wait < (hit == null ? 200 : 10); wait++) await Task.Delay(25);
                    return opened;
                }
                bool boxOpens = await Opened(png, item => MainWindow.Descendants<CheckBox>(item).First()) != null;
                string copy = await Opened(png);
                bool isCopy = copy != null && System.IO.Path.GetFileName(copy) == png.Name && System.IO.File.ReadAllBytes(copy).SequenceEqual(original["picture.png"]) &&
                    (System.IO.File.GetAttributes(copy) & System.IO.FileAttributes.ReadOnly) != 0 && !IsSourceDrive(copy) && source.Marked == 0 && png.Saved == null && RecoverStates.Complete(png.State);
                bool once = await Opened(png) == copy;
                report.Add($"Double click opens a read-only copy on another drive with the same bytes, without marking or restoring: {isCopy}; again the same copy: {once}; check boxes do not open it: {!boxOpens}.");
                preview &= isCopy && once && !boxOpens;
                List.UnselectAll();
                StartCheck(Rows());
                await _checkTask;
                foreach (var r in Rows().OrderBy(r => r.Name)) report.Add($"checked: {r.Name,-22} {r.StateText}");
                StateWhole.IsChecked = true;
                binFilters &= Listed("ext:png", 0, "picture.png") && Rows().Single().TypeText == "PNG file";
                StateAll.IsChecked = true;
                Search.Clear();
                _searchDelay.Stop();
                Rebuild();
                var all = Rows();
                png = all.Single(r => r.Name == "picture.png");
                report.Add($"Complete files can be narrowed by extension and show their type: {binFilters}.");
                UpdateBar();
                UpdateLayout();
                bool footer = ClearList.IsVisible && ClearList.IsEnabled && MarkComplete.IsVisible && MarkComplete.IsEnabled &&
                    !ClearMarksBtn.IsEnabled && !Strip.IsAncestorOf(ClearMarksBtn) &&
                    MainWindow.Area(MarkComplete, this).Right < MainWindow.Area(ClearMarksBtn, this).Left &&
                    MainWindow.Area(FindBtn, this).Right < MainWindow.Area(RestoreBtn, this).Left && !Strip.IsAncestorOf(ClearList);
                MarkComplete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                footer &= !MarkComplete.IsEnabled && ClearMarksBtn.IsEnabled && all.Any(r => r.Marked) && all.All(r => r.Marked == RecoverStates.Complete(r.State));
                ClearMarksBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                footer &= MarkComplete.IsEnabled && !ClearMarksBtn.IsEnabled && AllMarked().Files == 0 && _shown.Count == all.Count;
                report.Add($"Separate list commands mark only complete files and clear marks without changing results: {footer}.");
                var partly = all.Where(r => r.State == RecoverState.Partly).ToList();
                List.SelectedItem = partly.Single(r => r.Name == "shared.txt");
                await _previewRead;
                bool partialView = PartView.Content == null && DamageMap.IsVisible && !Enlarge.IsVisible && OpenBtn.IsVisible &&
                    System.Text.Encoding.UTF8.GetString(original["shared.txt"]).StartsWith(DamageMap.WordsAt(0).Split('\n')[0].TrimEnd('…'));
                bool checkedMap = DamagePanel.Visibility == Visibility.Visible && _ranges.Length == 1 && _ranges[0].Unavailable &&
                                  _ranges[0].Start == scan.ClusterSize && _ranges[0].End == 2L * scan.ClusterSize;
                List.SelectedItem = all.Single(r => r.Name == "photo.jpg");
                List.SelectedItem = all.Single(r => r.Name == "tiny.txt");
                await _previewRead;
                bool resident = PartView.Content is TextBlock text && text.Text == System.Text.Encoding.UTF8.GetString(original["tiny.txt"]).TrimEnd();
                List.SelectedItem = all.Single(r => r.Name == "taken.jpg");
                await _previewRead;
                bool pointView = PartView.Content is PartPhoto;
                List.SelectedItem = all.Single(r => r.Name == "two pieces.pdf");
                await _previewRead;
                bool unavailable = PartView.Content == null && !PreviewHint.IsVisible && DamageMap.IsVisible && !RangeLine.IsVisible && OpenBtn.IsVisible;
                report.Add($"Partial text: {partialView}, resident text after switching rows: {resident}, restore point: {pointView}, a complete file without a preview is shown as a whole map: {unavailable}.");
                preview &= partialView && resident && pointView && unavailable;
                // other bytes than the check saw: it is not shown as whole any more
                var seen = source.Outcomes[png.File];
                seen.Hash ^= 1;
                List.SelectedItem = png;
                await _previewRead;
                bool changed = PreviewHint.IsVisible && PreviewStatus.Text == Words.Get("Unavailable") && PartView.Content == null && !DamagePanel.IsVisible;
                seen.Hash ^= 1;
                List.SelectedItem = null;
                List.SelectedItem = png;
                await _previewRead;
                bool again = !PreviewHint.IsVisible && PartView.Content is PartPhoto;
                report.Add($"A complete file whose bytes changed since its check is not shown as whole: {changed}; unchanged it shows its picture: {again}.");
                preview &= changed && again;
                string home = _home, partCopy = await Opened(partly.Single(r => r.Name == "shared.txt")), pointCopy = await Opened(all.Single(r => r.Name == "taken.jpg"));
                bool opensRest = partCopy != null && System.IO.Path.GetFileName(partCopy).Contains("shared") && pointCopy != null && System.IO.File.ReadAllBytes(pointCopy).SequenceEqual(original["taken.jpg"]) &&
                    all.All(r => r.Saved == null) && Homes().SequenceEqual(new[] { home });
                DropCopies(new[] { home });
                bool gone = !System.IO.Directory.Exists(home) && Homes().Length == 0;
                // what a SpaceTide that was ended left goes with the next start of the page, also under a very long name; nothing else in there does
                string copies = System.IO.Path.Combine(System.IO.Path.GetTempPath(), CopiesFolder), left = System.IO.Path.Combine(copies, int.MaxValue + "-0123abcd"), own = System.IO.Path.Combine(copies, "my notes");
                string deep = Core.Organize.Organizer.Long(System.IO.Path.Combine(left, "1", new string('d', 120), new string('n', 120) + ".txt"));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(deep));
                System.IO.File.WriteAllText(deep, "left");
                System.IO.File.SetAttributes(deep, System.IO.FileAttributes.ReadOnly);
                System.IO.Directory.CreateDirectory(own);
                await Task.Run(() => DropCopies(LeftBehind()));
                gone &= !System.IO.Directory.Exists(left) && System.IO.Directory.Exists(own);
                System.IO.Directory.Delete(own);
                _copies.Clear();
                report.Add($"What is left of a partial file and a file of a restore point open too, unrestored: {opensRest}; the copies are gone when the page is left: {gone}.");
                preview &= opensRest && gone;
                List.SelectedItem = null;
                // all of them, as "Restore" does with rows that were not asked for in part: only complete files are written
                _partsSeen = new List<string>();
                var restoring = RestoreRows(all, folder, false);
                Rebuild();   // as a filter does meanwhile: other rows stand for the same files then
                var done = await restoring;
                bool told = _shown.Count == all.Count && all.All(r => _listedRows.TryGetValue((r.Source, r.Key), out var listed) && listed.State == r.State);
                report.Add("each row on screen says what became of its file, in a list made again during the restore: " + told + (told ? "" : " - NOT as it should be"));
                UpdateBar();
                report.Add($"restore of all {all.Count}: {done.Restored} restored ({done.Bytes:N0} bytes), {done.Erased} erased, {done.Broken} written over, {done.NotWhole} only in part, {done.Failed} not readable");
                int same = 0;
                foreach (var r in all.Where(r => r.State == RecoverState.Restored).OrderBy(r => r.Name))
                {
                    string path = source.Outcomes[r.File].Path;
                    bool ok = expected.TryGetValue(r.Name, out var bytes) && System.IO.File.ReadAllBytes(path).SequenceEqual(bytes);
                    if (ok) same++;
                    report.Add($"restored: {r.Name,-22} {(ok ? "the bytes it should hold" : "NOT the bytes it should hold")}  ->  {path}");
                }
                bool opensSaved = await Opened(Rows().Single(r => r.Name == "picture.png")) == source.Outcomes[png.File].Path;
                report.Add($"A restored file is opened where it was saved, without another copy: {opensSaved && _copies.Count == 0}.");
                preview &= opensSaved && _copies.Count == 0;
                foreach (var r in all.Where(r => r.State != RecoverState.Restored).OrderBy(r => r.Name)) report.Add($"not restored: {r.Name,-18} {r.StateText}");
                int files = System.IO.Directory.GetFiles(folder, "*", System.IO.SearchOption.AllDirectories).Length;
                report.Add($"files in the folder: {files}");
                // then what is left of the ones in part, as "Save what is left" under "In part" does
                string apart = System.IO.Path.Combine(folder, Recovery.NotCompleteFolder), asOf = System.IO.Path.Combine(folder, Recovery.AsOfPointFolder);
                bool noneYet = !System.IO.Directory.Exists(apart);
                var saved = await RestoreRows(partly, folder, true);
                UpdateBar();
                foreach (var r in partly.OrderBy(r => r.Name)) report.Add($"in part: {r.Name,-23} {r.StateText}  ->  {source.Outcomes[r.File].Path}");
                var inApart = System.IO.Directory.Exists(apart) ? System.IO.Directory.GetFiles(apart, "*", System.IO.SearchOption.AllDirectories) : new string[0];
                int after = System.IO.Directory.GetFiles(folder, "*", System.IO.SearchOption.AllDirectories).Length;
                string Where(string name) => source.Outcomes[all.First(r => r.Name == name).File].Path ?? "";
                bool keptApart = partly.All(r => r.State == RecoverState.SavedInPart && source.Outcomes[r.File].Path.StartsWith(apart + "\\")) &&
                                 all.Where(r => r.State == RecoverState.Restored).All(r => !source.Outcomes[r.File].Path.StartsWith(apart + "\\")) &&
                                 Where("clip.mp4").StartsWith(asOf + "\\") && Where("taken.jpg") == System.IO.Path.Combine(folder, "Docs", "taken.jpg") &&
                                 all.Where(r => r.State == RecoverState.Restored && r.Name != "clip.mp4").All(r => !source.Outcomes[r.File].Path.StartsWith(asOf + "\\"));
                report.Add($"saved in part: {saved.InPart} (of {partly.Count}); files in \"{Recovery.NotCompleteFolder}\": {inApart.Length} (with the note); files in the folder now: {after}; kept apart: {keptApart}");
                // thirteen listed, ten of which could be whole on the drive: seven are (and come back byte for byte); one
                // whose clusters are another file's comes from the restore point as it was deleted, one that was erased
                // comes from it as it was ten days before (apart); one was written over, one is not readable and in no
                // point; two are there in part - written only when asked for, into their own folder
                string said(string name) => all.First(r => r.Name == name).StateTextWhenChecked;
                bool pass = _shown.Count == 13 && source.CouldBeWhole == 10 && source.LostPart == 1 && done.Restored == 9 && same == 9 && done.Erased == 0 && done.Broken == 1 && done.NotWhole == 2 && done.Failed == 1 && files == 9 &&
                            noneYet && partly.Count == 2 && saved.InPart == 2 && inApart.Length == 3 && after == 12 && keptApart &&
                            said("taken.jpg") == "In a restore point" && said("clip.mp4").StartsWith("Version from ") && PointsNote(source).Contains("1 restore point");
                pass &= beforeSearch && afterSearch && inBin && duringCheck && whileDropping && afterDrop;
                pass &= binEmpty && binItems && binFilters && binPrompt && footer && preview;
                // and the long search: the drive's free space holds one picture that no record names any more
                bool background;
                Controls.ToolActivity row;
                lock (scan) // hold the sample drive until the footer receives Stop
                {
                    _ = RunFreeSpace();
                    row = _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Single(a => a.Page == "recover");
                    background = List.IsEnabled && Search.IsEnabled && !LostBtn.IsEnabled && Work.Running && StopOfWork.IsEnabled && !Locations.IsEnabled &&
                        !FindBtn.IsEnabled && !RestoreBtn.IsEnabled && !_main.BusyOverlay.IsVisible;
                    _main.ShowView("about");
                    _main.ActivityButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // the list of tasks opens only when asked
                    _main.UpdateLayout();
                    var stop = MainWindow.Descendants<Button>(row).Single(b => b.IsVisible && Equals(b.Content, "Stop"));
                    background &= row.IsVisible && stop.IsEnabled;
                    stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    background &= !stop.IsEnabled && !LostBtn.IsEnabled && !StopOfWork.IsEnabled;
                    // Leave the task list closed for the next check of the footer.
                    _main.ActivityButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    background &= !ButtonMenu.GetIsOpen(_main.ActivityButton);
                }
                await _work;
                background &= !_main.ToolActivities.Children.Contains(row) && _main.CurrentPage == "about" &&
                    (source.Free == null || source.Free.Stopped);
                _main.ShowView("recover");
                lock (scan)
                {
                    _ = RunFreeSpace();
                    StopOfWork.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    background &= !LostBtn.IsEnabled && !StopOfWork.IsEnabled;
                }
                await _work;
                background &= !Work.Running && FindBtn.IsEnabled && FreeSpaceButton(true);
                _ = RunFreeSpace();
                await _work;
                background &= FindBtn.IsEnabled && FreeSpaceButton(true) && !(_main.ToolActivities.Children.OfType<Controls.ToolActivity>().Any(a => a.Page == "recover"));
                report.Add($"Free-space search: browsed results, stopped from another page and from its own strip, then searched again: {background}");
                pass &= background;
                var lost = Rows().Where(r => r.Found >= 0).ToList();
                foreach (var r in lost) report.Add($"found in free space: {r.Name,-12} {r.SizeText,9}  {r.StateText}");
                List.SelectedItem = lost.Single();
                await _previewRead;
                bool foundPreview = PartView.Content is PartPhoto && !lost[0].Marked;
                report.Add($"Picture found in free space shown before it is saved: {foundPreview}.");
                pass &= foundPreview;
                List.UnselectAll();
                var got = await RestoreRows(lost, folder, false);
                string foundAt = lost.Count == 1 ? source.Outcomes[lost[0].Key].Path : null;
                bool foundOk = lost.Count == 1 && _shown.Count == 14 && lost[0].Name == "Found 0001.png" && lost[0].StateTextWhenChecked == "Complete" && got.Restored == 1 &&
                               foundAt == System.IO.Path.Combine(folder, Recovery.FoundFolder, "Found 0001.png") && System.IO.File.ReadAllBytes(foundAt).SequenceEqual(original["(no record)"]);
                report.Add($"free space: {lost.Count} found, {got.Restored} restored{(foundOk ? " byte for byte, into \"" + Recovery.FoundFolder + "\"" : " - NOT as it should be")}");
                pass &= foundOk;
                // while a file is restored it is shown as a bar: the pieces it lies in, filled in to its end
                bool bars = _partsSeen.Contains("two pieces.pdf|2|1.00") && _partsSeen.Contains("picture.png|1|1.00") && _partsSeen.Contains("Found 0001.png|1|1.00") && _partsSeen.Any(p => p.StartsWith("taken.jpg|"));
                report.Add("shown while restoring (file, pieces, filled): " + string.Join("; ", _partsSeen.Select(p => p.Replace("|", ", "))) + (bars ? "" : " - NOT as it should be"));
                pass &= bars;
                var journal = d.Journal = new DeleteJournal();
                journal.Add(701, 5, 1, false, "older.txt");
                journal.Add(700, 5, DateTime.UtcNow.ToFileTimeUtc(), false, "recent.txt");
                source.Gone = source.Search.Gone();
                Rebuild();
                var expectedOrder = Rows().Select(r => r.Key).ToArray();
                bool ordered = expectedOrder.Length == 16 && _shown[15].Found == 0 && Rows().Take(15).Select(r => r.When).SequenceEqual(Rows().Take(15).Select(r => r.When).OrderByDescending(when => when));
                _sort.Set("size", true);
                Rebuild();
                ordered &= Rows().Select(r => r.Bytes).SequenceEqual(Rows().Select(r => r.Bytes).OrderByDescending(bytes => bytes)) && _shown.Count == 16;
                _sort.Set("folder", false);
                Rebuild();
                ordered &= _shown.Count == 16 && Rows().Count(r => r.Found >= 0) == 1;
                _sort.Set("when", true);
                // a mark stays with its file while a filter hides it, and the button says so
                Rebuild();
                _shown[15].Marked = true;
                Search.Text = "recent.txt";
                _searchDelay.Stop();
                Rebuild();
                ordered &= _shown.Count == 1 && _shown[0].Name == "recent.txt" && source.Marked <= 1 && Marked.Text.Contains("hidden by the filters") == (source.Marked == 1);
                Search.Text = "";
                _searchDelay.Stop();
                ClearMarks();
                ordered &= source.Marked == 0 && Marked.Text.StartsWith("Nothing marked");
                source.Gone.Clear();
                d.Journal = null;
                Rebuild();
                List.SelectedItem = Rows().Single(r => r.Name == "torn.docx");
                long blankStart = original["torn.docx"].Length / scan.ClusterSize / 2 * scan.ClusterSize;
                bool maps = checkedMap && DamagePanel.Visibility == Visibility.Visible && _ranges.Length == 1 && !_ranges[0].Unavailable &&
                            _ranges[0].Start == blankStart && _ranges[0].End == blankStart + scan.ClusterSize;
                List.SelectedItem = Rows().Single(r => r.Name == "shared.txt");
                maps &= DamagePanel.Visibility == Visibility.Visible && _ranges.Length == 1 && _ranges[0].Unavailable &&
                        _ranges[0].Start == scan.ClusterSize && _ranges[0].End == 2L * scan.ClusterSize;
                report.Add($"original byte map: checked and saved partials show the zero range in torn.docx and the unavailable middle range in shared.txt: {maps}. {RangeText.Text}");
                pass &= maps;
                pass &= ordered;
                report.Add($"one list: {expectedOrder.Length} records, journal entries and carved files in order, by date and by size; a mark outlasts a filter: {ordered}");
                pass &= await CheckDates(volume, folder, report);
                pass &= await CheckTwoSources(folder, source, report);
                pass &= await CheckLiveDrives(folder, report);
                report.Add(pass ? "RECOVER PAGE PASSED" : "RECOVER PAGE FAILED");
            }
            catch (Exception ex) { report.Add("RECOVER PAGE FAILED: " + ex); }
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "--render");
            if (at >= 0 && at + 1 < args.Length) System.IO.File.WriteAllLines(args[at + 1] + ".recover.txt", report);
        }
    }
}
#endif
