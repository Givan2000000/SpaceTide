#if TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Spacetide.Cli;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class RecoverView
    {
        // Hold each generated drive after its records have been decoded. Drive completion, failure and cancellation
        // can then be delivered in a known order while the window keeps accepting input.
        async Task<bool> CheckLiveDrives(string folder, List<string> report)
        {
            FixtureWorkspace.IsolateDriveHolds();
            var labels = new[] { "System", "Projects", "Archive", "Photos", "Backup" };
            var locations = "HIJKL".Select((letter, index) =>
            {
                var volume = new VolumeInfo { Letter = letter, Root = letter + @":\", FileSystem = "NTFS", Label = labels[index] };
                return new RecoverySource(volume, new[] { volume.Root });
            }).ToArray();
            var image = MftBench.Make(36_000, out _, deleted: true);
            var gates = locations.Select(s => new ManualResetEventSlim()).ToArray();
            int readers = NtfsMftScanner.WorkersOverride;
            NtfsMftScanner.WorkersOverride = 1;
            _openDrive = (VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress) =>
            {
                why = null;
                int index = volume.Letter - 'H';
                void WaitForDrive()
                {
                    if (!gates[index].Wait(TimeSpan.FromSeconds(30), token)) throw new TimeoutException();
                }
                if (index > 0)
                    progress.IndexBlockForTest = () => { if (progress.Read.Fraction >= index / 5.0) WaitForDrive(); };
                var scan = NtfsMftScanner.FindDeletedInImage(image, null, 0, progress, token);
                try
                {
                    scan.Files.Root = volume.Letter + ":";
                    for (int i = 0; i < scan.Files.Count; i++) scan.Files.Modified[i] += i * 5L + index;
                    if (index == 0) WaitForDrive();
                    if (index == 2) { why = "Drive disconnected"; scan.Dispose(); return null; }
                    return DeletedSearch.From(scan);
                }
                catch { scan.Dispose(); throw; }
            };
            _locations = locations;
            _target = ScanSet.Canonical(locations.Select(s => s.Volume.Root));
            ShowSearchTarget();
            _work = FindFiles();
            int held = 0;
            try
            {
                await Until(() => _runs != null && Rows().Any() && _runs.Select((r, i) => r.Progress.Read.Fraction >= (i == 0 ? 0.999 : i / 5.0)).All(reached => reached));
                bool preview = !ClearList.IsEnabled && !_work.IsCompleted && !HasSearch && Rows().All(r => r.State == RecoverState.FoundRecord) &&
                    DriveProgress.RowDefinitions.Count == 5 && DriveHeadings.IsVisible && ScanPanel.IsVisible && List.IsEnabled && !CheckBtn.IsEnabled &&
                    Work.IsVisible && Work.Running && StopOfWork.IsEnabled && !FindBtn.IsEnabled &&
                    !FindBtn.IsVisible && !LostBtn.IsVisible && ScanTitle.Text == Words.Get("Drives searched");
                DateFilter.PickForTest("Custom range");
                DateFrom.SelectedDate = DateTime.Today.AddYears(5);
                preview &= _shown.Count == 0;
                DateFilter.PickForTest("Any time");
                preview &= _shown.Count > 0;
                while (held < CheckSlots) { await _checkSlots.WaitAsync(); held++; }
                bool footer = _main.TaskSummary == "1 recovery task across 5 active drives";
                int atOnce = Settings.Current.TasksAtOnce;
                try
                {
                    Settings.Current.TasksAtOnce = 1;
                    _main.ApplyWorkMode();
                    using var behind = _main.ScheduleWork("about", "Wait for recovery");
                    gates[0].Set();
                    await Until(() => _shown.Count > 0 && _shown[0].File >= 0);
                    footer &= behind.Waiting && _main.TaskSummary == "1 recovery task across 5 active drives, 1 queued";
                }
                finally { Settings.Current.TasksAtOnce = atOnce; _main.ApplyWorkMode(); }
                await Until(() => _main.TaskSummary == "1 recovery task across 5 active drives");
                using (var other = _main.ShowBusy("about", "Reading file details", holdsResults: false))
                    footer &= _main.TaskSummary == "1 recovery task across 5 active drives, 1 other running";
                await _main.Capture(Path.Combine(folder, "live-five-drives.png"));
                await _main.Capture(Path.Combine(folder, "drive-progress.png"), ScanPanel);
                ScanDetails.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                bool folded = ScanTable.Visibility == Visibility.Collapsed && _shown.Count >= _sources[0].Candidates.Count;
                ScanDetails.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                folded &= ScanTable.Visibility == Visibility.Visible;
                var firstSearch = _sources[0].Search;
                var scroll = GridColumns.ScrollOf(List);
                int Top() => (int)(scroll.VerticalOffset / LazyRows.RowIn(scroll, _shown.Count));
                scroll.ScrollToVerticalOffset(500);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var anchor = Identity(_shown[Top()]);
                List.SelectedItem = _shown[Top() + 2];
                var picked = Identity((RecoverRow)List.SelectedItem);
                bool startedOnReady = !_work.IsCompleted && !_sources[0].CheckTask.IsCompleted;
                var job = _checkTask;
                var checks = _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Single(r => r.Key == "recover");
                var hold = MainWindow.Descendants<ToggleButton>(Work).Single();
                hold.IsChecked = true;
                hold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Until(() => checks.Paused && Equals(hold.Content, "Resume"));
                footer &= _checkTask == job && !job.IsCompleted && !_checking.IsCancellationRequested &&
                    _main.ToolActivities.Children.Contains(checks) && _searchPause.Paused && _checkPause == _searchPause && StopOfWork.IsVisible && !FindBtn.IsVisible && !LostBtn.IsVisible;
                checks.PauseToggle.IsChecked = false;
                await Until(() => Equals(hold.Content, "Pause"));
                checks.PauseToggle.IsChecked = true;
                await Until(() => Equals(hold.Content, "Resume"));
                hold.IsChecked = false;
                hold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                footer &= !checks.Paused && !job.IsCompleted && _checkTask == job && !_checking.IsCancellationRequested;
                report.Add($"Pausing and resuming from each end keeps a single task for searches and file checks: {footer}.");
                StopChecks();   // isolate priority checks below, exercise both combined stop commands in CheckCombinedStop
                await _checkTask;
                _checkSlots.Release(held);
                held = 0;
                gates[1].Set();
                await Until(() => Rows().Any(r => r.Source.Volume.Letter == 'I'));
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                bool stayed = Identity(_shown[Top()]) == anchor &&
                    List.SelectedItem is RecoverRow still && Identity(still) == picked;
                _runs[0].DriveButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                string warning = string.Join(" ", MainWindow.Descendants<System.Windows.Controls.TextBlock>(Notice).Select(t => t.Text));
                UpdateLayout();
                footer &= locations.All(s => warning.Contains(s.Volume.Root)) && Notice.IsVisible &&
                    Notice.TranslatePoint(new Point(0, Notice.ActualHeight), this).Y <= Work.TranslatePoint(new Point(), this).Y;
                bool paused = _sources.Take(2).All(s => s.CheckedCount == 0 && s.CheckTask.IsCompleted);
                footer &= _main.TaskSummary == "1 recovery task across 3 active drives";
                var run = _runs[0];
                var meter = MainWindow.Descendants<System.Windows.Controls.ProgressBar>(DriveProgress).First();
                double Track()
                {
                    run.Show();
                    DriveProgress.UpdateLayout();
                    return meter.ActualWidth;
                }
                double emptyTrack = Track();
                bool checkingNames = run.Latest.Text == Format.Unknown;
                var timed = Rows().Take(300).ToList();
                List.SelectRows(timed);
                var clock = Stopwatch.StartNew();
                Check_Click(CheckBtn, null);
                await _checkTask;
                report.Add($"First 300 resident files: {clock.ElapsedMilliseconds} ms; {timed.Count(r => r.State == RecoverState.Whole)} whole.");
                double partialTrack = Track();
                checkingNames &= timed.Any(row => row.Name == run.Latest.Text) && Equals(run.Latest.ToolTip, run.Latest.Text);
                bool step = !meter.IsIndeterminate && meter.Value == 300.0 / (run.Source.Candidates.Count + run.Source.Gone.Count);
                bool checkedWhileSearching = !_work.IsCompleted && timed.All(r => r.State == RecoverState.Whole) &&
                    _sources[0].CheckedCount == 300 && firstSearch != null;
                List.SelectedItem = null;
                int count = _shown.Count;
                bool filter = count == _sources[0].Candidates.Count + _sources[0].Gone.Count && count > 20_000 && Rows().All(r => r.Source.Volume.Letter == 'H');
                // Ask for a file at the end of the list while the automatic queue is active.
                // Record its completion position on the dispatcher before regular work can catch up.
                var requested = Rows().Last();
                int priorityPosition = 0;
                requested.PropertyChanged += (sender, args) =>
                {
                    if (priorityPosition == 0 && requested.State == RecoverState.Whole)
                        priorityPosition = requested.Source.CheckedCount;
                };
                while (held < CheckSlots) { await _checkSlots.WaitAsync(); held++; }
                // Arrange an active queue with all readers held, to test the selected file's priority.
                _automaticChecks = true;
                foreach (var source in _sources) if (source.Search != null) StartSourceChecks(source);
                List.SelectedItem = requested;
                Check_Click(CheckBtn, null);
                _checkSlots.Release(held);
                held = 0;
                var completeTime = Stopwatch.StartNew();
                await Until(() => priorityPosition > 0);
                bool priority = priorityPosition < 300 + 64 * CheckSlots + 1;
                ChooseResultDrive(locations[3].Volume.Root);
                filter &= _shown.Count > 0 && Rows().All(r => r.Source.Volume.Letter == 'K' && r.State == RecoverState.FoundRecord);
                // Keep browsing a drive whose scan is still blocked while the other drives check
                // every record, including those outside this filter.
                await _checkTask;
                double fullTrack = Track();
                step &= emptyTrack > 0 && emptyTrack == partialTrack && partialTrack == fullTrack && meter.Value == 1;
                report.Add($"Per-drive checks: latest checked name and tooltip {checkingNames}, fixed track with matching progress {step} ({emptyTrack}, {partialTrack}, {fullTrack}).");
                bool exhausted = !_work.IsCompleted && _sources.Take(2).All(src =>
                    src.CheckedCount == src.Candidates.Count + src.Gone.Count &&
                    src.Candidates.All(src.HasOutcome) && src.Gone.All(i => src.HasOutcome(-2 - i)));
                report.Add($"Background checks: {_sources.Take(2).Sum(src => src.CheckedCount):N0} files on two ready drives, {completeTime.ElapsedMilliseconds} ms after resume. Started on first ready drive {startedOnReady}, stop held across second drive {paused}, selected file checked first {priority} (file {priorityPosition:N0}), all files checked while browsing a different drive {exhausted}.");
                ChooseResultDrive(null);
                gates[2].Set();
                await Until(() => _runs[2].Phase.Text == "Failed" &&
                    MainWindow.Descendants<System.Windows.Controls.TextBlock>(DriveNotes).Any(note => note.Text.Contains("J:\\ could not be searched: Drive disconnected.")));
                footer &= _main.TaskSummary == "1 recovery task across 2 active drives";
                bool stopInPlace = StopOfWork.IsVisible && StopOfWork.IsEnabled && !FindBtn.IsEnabled;
                StopOfWork.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                stopInPlace &= !FindBtn.IsEnabled && !StopOfWork.IsEnabled;
                await _work;
                footer &= _main.ActivityTotal.Visibility == Visibility.Collapsed;
                ChooseResultDrive(locations[0].Volume.Root);
                if (Panes.SideShown && Panes.ActualWidth > Panes.LeastList + Panes.LeastSide + 90)
                {
                    var splitter = Panes.Children.OfType<System.Windows.Controls.GridSplitter>().Single();
                    UpdateLayout();
                    double width = Panes.ListColumn.ActualWidth;
                    double move = width < Panes.ActualWidth / 2 ? 52 : -52;
                    var middle = new Point(splitter.ActualWidth / 2, splitter.ActualHeight / 2);
                    bool Hit(double x) => V.Above<System.Windows.Controls.GridSplitter>(
                        V.Seen(InputHitTest(splitter.TranslatePoint(new Point(x, middle.Y), this)))) == splitter;
                    bool grab = Hit(middle.X) && Hit(1) && Hit(splitter.ActualWidth - 1);
                    splitter.RaiseEvent(new DragStartedEventArgs(0, 0));
                    splitter.RaiseEvent(new DragDeltaEventArgs(move, 0));
                    UpdateLayout();
                    UpdateBar();
                    UpdateLayout();
                    splitter.RaiseEvent(new DragCompletedEventArgs(move, 0, false));
                    UpdateLayout();
                    bool resized = Math.Abs(Panes.ListColumn.ActualWidth - width - move) <= 1;
                    report.Add($"Recover divider hit at center and edges {grab}, dragged from {width} to {Panes.ListColumn.ActualWidth}: {resized}.");
                    footer &= grab && resized;
                }
                bool kept = count == _shown.Count && ReferenceEquals(firstSearch, _sources[0].Search) &&
                    _runs.Count(r => r.Source.Search != null) == 2 && _runs.Count(r => r.Error != null) == 1 &&
                    _runs.All(r => r.Done) && stopInPlace && ClearList.IsEnabled && FindBtn.IsVisible && FindBtn.IsEnabled && !Work.IsVisible &&
                    Rows().All(r => r.State == RecoverState.Whole);
                ChooseResultDrive(null);
                bool all = Rows().Any(r => r.Source.Volume.Letter == 'I') && Rows().All(r => r.File >= 0);
                ChooseResultDrive(locations[1].Volume.Root);
                bool retainedOnFilter = _resultDrive == locations[1].Volume.Root && _shown.Count == _sources[1].Candidates.Count + _sources[1].Gone.Count &&
                    _sources.Length == 5 && ReferenceEquals(_sources[0].Search, firstSearch) &&
                    ScanActions.IsVisible && FindBtn.IsVisible;
                ChooseResultDrive(null);
                retainedOnFilter &= Rows().Any(r => r.Source.Volume.Letter == 'H');
                var bar = scroll.Template.FindName("PART_VerticalScrollBar", scroll) as ScrollBar;
                var track = bar?.Track;
                bool positions = track != null;
                foreach (double fraction in new[] { 0.0, 0.5, 1.0 })
                {
                    scroll.ScrollToVerticalOffset(scroll.ScrollableHeight * fraction);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (track == null) continue;
                    double distance = track.ActualHeight - track.Thumb.ActualHeight;
                    double y = track.Thumb.TranslatePoint(new Point(), track).Y;
                    positions &= Math.Abs(y - distance * fraction) < 1 && track.Thumb.ActualHeight >= 24;
                }
                report.Add($"Five live drives: early records {preview}, details collapse {folded}, selection and scroll anchor kept {stayed}, drive filter {filter}, " +
                    $"checked before completion {checkedWhileSearching}, drive filter retained results {retainedOnFilter}, completed drives retained after failure and cancellation {kept}, all drives restored by the filter {all}, scrollbar top/middle/end {positions}.");
                report.Add($"Recovery footer counts searching and checking drives across queueing, pausing, a failed drive, concurrent work and cancellation: {footer}.");
                // The merged results of all drives are one list, newest first, each file once.
                var merged = Rows();
                bool pages = merged.Count == _sources.Sum(s => s.Candidates.Count + s.Gone.Count) && merged.Select(r => (r.Source, r.Key)).Distinct().Count() == merged.Count;
                for (int i = 1; i < merged.Count; i++) pages &= merged[i - 1].When >= merged[i].When;
                report.Add($"{merged.Count:N0} results of two drives in one list, newest first, each once: {pages}.");
                bool cleared = await CheckClearResults(report);
                // A whole-drive free-space request can begin without an earlier search.
                // Use only the generated drive, even for its allocation map and raw bytes.
                _openDrive = (VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress) =>
                {
                    why = null;
                    var disk = RestoreFixtures.SampleDrive(out _);
                    disk.Files.Root = volume.Root.TrimEnd('\\');
                    return DeletedSearch.From(disk);
                };
                var drive = locations[0].Volume;
                SetSearchLocations(drive.Root, new[] { new RecoverySource(drive, new[] { drive.Root }) });
                await (_work = FindFiles());
                await Until(() => !_collecting && _checkTask.IsCompleted);
                UpdateBar();
                bool unmarked = FoundCount > 0 && AllMarked().Files == 0 && ClearList.IsEnabled;
                var oldOutcomes = _sources[0].Outcomes;
                bool hadChecks = oldOutcomes.Count > 0;
                ClearList.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await _work;
                unmarked &= !HasSearch && FoundCount == 0 && _target == drive.Root &&
                    (!hadChecks || !ReferenceEquals(oldOutcomes, _sources[0].Outcomes));
                report.Add($"Unmarked results clear immediately and release check storage: {unmarked}.");
                cleared &= unmarked;
                var sub = drive.Root + "No such folder";
                // This folder has no records, even though the drive does.
                SetSearchLocations(sub, new[] { new RecoverySource(drive, new[] { sub }) });
                bool folderOnly = !CanStartFree && !LostBtn.IsVisible && FindBtn.IsEnabled;
                await (_work = FindFiles());
                await Until(() => !_collecting && _checkTask.IsCompleted);
                UpdateBar();
                var emptyRun = _runs.Single();
                ClearList.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                folderOnly &= HasSearch && _target == sub && FoundCount == 0 && !ClearList.IsVisible && !ClearList.IsEnabled &&
                    !MarkComplete.IsVisible && FindBtn.IsEnabled && ScanLabel.Text == "Rescan for deleted files" &&
                    emptyRun.Phase.Text == "No matching files" && !MainWindow.Descendants<System.Windows.Controls.ProgressBar>(DriveProgress).Any(p => p.IsVisible);
                report.Add($"No files in the selected folder: retained search and rescan, no empty progress or Clear list: {folderOnly}.");
                await ClearResults();
                SetSearchLocations(drive.Root, new[] { new RecoverySource(drive, new[] { drive.Root }) });
                bool firstChoice = folderOnly && LostBtn.IsEnabled && FindBtn.IsEnabled && !HasSearch && !Notice.IsVisible;
                LostBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await _work;
                await Until(() => _freeStop == null);
                firstChoice &= _sources[0].Free?.Count == 1 && !Work.Running && _checkTask.IsCompleted && ClearList.IsEnabled && FindBtn.IsVisible && FindBtn.IsEnabled;
                // Use the actual confirmation, not the renderer's static picture of a dialog.
                var picture = Dialogs.PictureIn;
                Dialogs.PictureIn = null;
                try
                {
                    var decline = DeleteFilesPageCheck.AnswerLocationChange(_main, false);
                    firstChoice &= !await ResetForLocations() && await decline && _sources[0].Free?.Count == 1;
                    firstChoice &= LostBtn.IsEnabled && LostBtn.IsVisible;
                    var accept = DeleteFilesPageCheck.AnswerLocationChange(_main, true);
                    if (!await ResetForLocations() || !await accept) throw new InvalidOperationException("The new location was not confirmed");
                }
                finally { Dialogs.PictureIn = picture; }
                SetSearchLocations(sub, new[] { new RecoverySource(drive, new[] { sub }) });
                firstChoice &= !HasSearch && _runs == null && FindBtn.IsVisible && !ClearList.IsVisible && !LostBtn.IsVisible;
                report.Add($"Direct free-space search on a whole drive, unavailable for a folder: {firstChoice}.");
                cleared &= firstChoice;
                var pair = locations.Take(2).ToArray();
                bool slow = await CheckSlowDrive(pair, folder, report);
                bool stopActive = await CheckCombinedStop(pair, false, report);
                bool stopQueued = await CheckCombinedStop(pair, true, report);
                return step && checkingNames && pages && cleared && footer && priority && slow && stopActive && stopQueued && startedOnReady && paused && exhausted && preview && folded && stayed && filter && kept && all && positions && checkedWhileSearching && retainedOnFilter;
            }
            finally
            {
                if (held > 0) _checkSlots.Release(held);
                foreach (var gate in gates) gate.Set();
                await _work;
                await _checkTask;
                foreach (var gate in gates) gate.Dispose();
                _openDrive = DeletedSearch.Open;
                NtfsMftScanner.WorkersOverride = readers;
            }
        }

        async Task<bool> CheckClearResults(List<string> report)
        {
            bool ClickClear(bool confirm)
            {
                bool answered = false;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = _main.OwnedWindows.OfType<Window>().FirstOrDefault();
                    if (dialog == null) return;
                    var button = MainWindow.Descendants<System.Windows.Controls.Button>(dialog)
                        .FirstOrDefault(b => Equals(b.Content, confirm ? "Clear list" : "Cancel"));
                    if (button == null) { dialog.Close(); return; }
                    answered = true;
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }), DispatcherPriority.Loaded);
                // The render lab normally draws a question without opening it. Exercise the actual modal here.
                var picture = Dialogs.PictureIn;
                Dialogs.PictureIn = null;
                try { ClearList.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
                finally { Dialogs.PictureIn = picture; }
                return answered;
            }

            var locations = _locations;
            var target = _target;
            var held = _writeHold;
            var item = new RecycleBinList.Item { Original = locations[0].Volume.Root + "letter.txt", Present = true };
            locations[0].Bin.Items.Add(item);
            MarkComplete.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            int marked = AllMarked().Files;
            Search.Text = "nothing matches this";
            _searchDelay.Stop();
            Rebuild();
            await Until(() => !_collecting);
            bool hidden = marked > 0 && _shown.Count == 0 && ClearList.IsEnabled;
            bool cancel = ClickClear(false) && HasSearch && AllMarked().Files == marked;
            bool clear = ClickClear(true) && !HasSearch && _runs == null && _shown.Count == 0 && AllMarked().Files == 0 &&
                _target == target && _sources == locations && _writeHold == held && !ScanPanel.IsVisible &&
                !ClearList.IsVisible && !MarkActions.IsVisible && !RestoreBtn.IsVisible && FindBtn.IsVisible && LostBtn.IsVisible == CanStartFree &&
                Search.Text.Length == 0 && FindBtn.Parent == InitialSearch && FindBtn.IsEnabled;
            ShowBin.IsChecked = true;
            bool bin = Rows().Any(row => row.BinItem.Original == item.Original && row.BinItem.Present) && !ClearList.IsVisible;
            ShowDeleted.IsChecked = true;
            report.Add($"Clear list with {marked} hidden marks {hidden}: Cancel keeps the search {cancel}, Clear returns to the selected location {clear}, Recycle Bin unchanged {bin}.");
            return hidden && cancel && clear && bin;
        }

        static async Task Until(Func<bool> condition)
        {
            var clock = Stopwatch.StartNew();
            while (!condition() && clock.ElapsedMilliseconds < 10000) await Task.Delay(20);
            if (!condition()) throw new InvalidOperationException("Timed out waiting for recovery results");
        }

        async Task<bool> CheckCombinedStop(RecoverySource[] locations, bool queuedChecks, List<string> report)
        {
            int heldSlots = 0;
            using var reading = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            _openDrive = (VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress) =>
            {
                why = null;
                if (volume == locations[1].Volume && !release.Wait(TimeSpan.FromSeconds(20), token)) throw new TimeoutException();
                var scan = RestoreFixtures.SampleDrive(out _);
                scan.Files.Root = volume.Root.TrimEnd('\\');
                var bits = scan.BitsNow;
                scan.BitsNow = (first, buffer) =>
                {
                    reading.Set();
                    if (!release.Wait(TimeSpan.FromSeconds(20))) throw new TimeoutException();
                    return bits(first, buffer);
                };
                return DeletedSearch.From(scan);
            };
            int atOnce = Settings.Current.TasksAtOnce;
            try
            {
                Settings.Current.TasksAtOnce = queuedChecks ? 1 : 0;
                if (queuedChecks) while (heldSlots < CheckSlots) { await _checkSlots.WaitAsync(); heldSlots++; }
                _main.ApplyWorkMode();
                _locations = locations;
                _work = FindFiles();
                await Until(() => _runs[0].Done && !_sources[0].CheckTask.IsCompleted && (queuedChecks ? _checkSlots.CurrentCount == 0 && !reading.IsSet : reading.IsSet));
                var found = _sources[0].Search;
                int checkedBefore = _sources[0].CheckedCount;
                var checkToken = _checking.Token;
                bool controls = StopOfWork.IsEnabled && !FindBtn.IsEnabled &&
                    !FindBtn.IsVisible && !LostBtn.IsVisible && StopOfWork.IsVisible && _checkPause == _searchPause &&
                    _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Count(r => r.Page == "recover") == 1;
                if (queuedChecks)
                {
                    _main.ShowView("about");
                    _main.ActivityButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));   // the list of tasks opens only when asked
                    _main.UpdateLayout();
                    var row = _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Single(r => r.Key == "recover");
                    var stop = MainWindow.Descendants<System.Windows.Controls.Button>(row)
                        .Single(b => b.IsVisible && Equals(b.Content, "Stop search and checks"));
                    stop.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                else StopOfWork.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                bool cancelled = _scanStop.IsCancellationRequested && checkToken.IsCancellationRequested && !_automaticChecks &&
                    !FindBtn.IsEnabled && !StopOfWork.IsEnabled && !CanStartCheck;
                await Until(() => _runs[1].Done);
                if (!queuedChecks) cancelled &= !_work.IsCompleted && !FindBtn.IsEnabled;
                release.Set();
                await Until(() => _work.IsCompleted && _checkTask.IsCompleted);
                if (heldSlots > 0) { _checkSlots.Release(heldSlots); heldSlots = 0; }
                _main.ShowView("recover");
                await Until(() => ClearList.IsEnabled && FindBtn.IsVisible && FindBtn.IsEnabled && !_automaticChecks);
                bool retained = _sources[0].Search == found && _sources[1].Search == null && _sources[0].CheckedCount >= checkedBefore &&
                    _sources[0].CheckedCount < _sources[0].Candidates.Count && _sources[0].Checking.Count == 0 &&
                    _main.ActivityTotal.Visibility == Visibility.Collapsed;
                StartCheck(Rows().Where(row => row.State == RecoverState.NotChecked).ToList());
                await _checkTask;
                bool resumed = _sources[0].Candidates.All(_sources[0].HasOutcome) && _sources[1].Search == null;
                report.Add($"Stop search and checks from the {(queuedChecks ? "footer with queued checks" : "pane during a file read")}: controls {controls}, both stages stopped {cancelled}, partial results retained {retained}, remaining files checked on explicit request {resumed}.");
                return controls && cancelled && retained && resumed;
            }
            finally
            {
                if (heldSlots > 0) _checkSlots.Release(heldSlots);
                release.Set();
                await _work;
                await _checkTask;
                Settings.Current.TasksAtOnce = atOnce;
                _main.ApplyWorkMode();
            }
        }

        async Task<bool> CheckSlowDrive(RecoverySource[] locations, string folder, List<string> report)
        {
            using var reading = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            int large = -1;
            _openDrive = (VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress) =>
            {
                why = null;
                bool slow = volume == locations[0].Volume;
                if (!slow && !reading.Wait(TimeSpan.FromSeconds(15), token)) throw new TimeoutException();
                var scan = RestoreFixtures.SampleDrive(out _);
                var files = scan.Files;
                files.Root = volume.Root.TrimEnd('\\');
                if (slow)
                {
                    // The initialized prefix is one cluster of erased data. The unwritten tail
                    // reads as zeros and takes the file past both former automatic byte limits.
                    large = Enumerable.Range(0, files.Count).Single(i => files.NameOf(i) == "clip.mp4");
                    files.Size[large] = (2L << 30) + scan.ClusterSize;
                    files.Written[large] = scan.ClusterSize;
                    files.Modified[large] = DateTime.UtcNow.ToFileTimeUtc();
                    var bits = scan.BitsNow;
                    scan.BitsNow = (first, buffer) =>
                    {
                        reading.Set();
                        if (!release.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException();
                        return bits(first, buffer);
                    };
                }
                var search = DeletedSearch.From(scan);
                files.Journal = new DeleteJournal();
                files.Journal.Add(701, 5, 1, false, "journal-only.txt");
                search.Points.Add(folder, DateTime.UtcNow);
                return search;
            };
            _locations = locations;
            _work = FindFiles();
            try
            {
                await _work;
                var first = _sources[0];
                var other = _sources[1];
                await other.CheckTask;
                ChooseResultDrive(other.Volume.Root);
                bool independent = reading.IsSet && !first.CheckTask.IsCompleted && other.Gone.Count == 1 &&
                    other.CheckedCount == other.Candidates.Count + other.Gone.Count &&
                    Rows().Any(r => r.Deletion >= 0 && r.State == RecoverState.NameOnly);
                // Check the transition from a scan name to a regular file and then a journal-only name.
                var sample = new RecoverySource(other.Volume, other.Paths) { Search = other.Search, Candidates = other.Candidates, Gone = other.Gone };
                var row = new DriveSearch(sample);
                row.Progress.LatestName = "index.txt";
                row.Show();
                bool names = row.Latest.Text == "index.txt";
                row.Done = true;
                int key = other.Candidates[0];
                sample.RememberCheck(key, other.ListedOutcome(key));
                row.Show();
                names &= row.Latest.Text == NameOf(other, key);
                int journal = -2 - other.Gone.Single();
                sample.RememberCheck(journal, other.ListedOutcome(journal));
                row.Show();
                names &= row.Latest.Text == "journal-only.txt" && Equals(row.Latest.ToolTip, row.Latest.Text);
                sample.ClearChecks();
                row.Show();
                names &= row.Latest.Text == Format.Unknown;
                report.Add($"Per-drive latest file follows records, checks and journal names, then clears: {names}.");
                if (!ScanFolded) ScanDetails.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                int done = _sources.Sum(s => s.CheckedCount), total = _sources.Sum(s => s.Candidates.Count + s.Gone.Count);
                bool progress = _main.TaskSummary == "1 recovery task on 1 active drive" &&
                    !ScanTable.IsVisible && !Work.IsVisible &&
                    CheckProgress.IsVisible && !CheckProgress.IsIndeterminate &&
                    CheckCounts.Text.Contains($"{done:N0} of {total:N0}") && CheckProgress.Value == done / (double)total;
                await _main.Capture(Path.Combine(folder, "checking-folded.png"));
                var job = _checkTask;
                var task = _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Single(r => r.Key == "recover");
                if (Panes.SideShown && Panes.ActualWidth > Panes.LeastList + Panes.LeastSide + 180)
                {
                    var grip = Panes.Children.OfType<System.Windows.Controls.GridSplitter>().Single();
                    var down = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                        Environment.TickCount, System.Windows.Input.MouseButton.Left)
                        { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
                    double before = Panes.ListColumn.ActualWidth;
                    grip.RaiseEvent(down);
                    bool held = down.Handled && grip.IsMouseCaptured && Panes.DragForTest(-100, false);
                    UpdateLayout();
                    double left = Panes.ListColumn.ActualWidth;
                    RefreshChecks();
                    UpdateLayout();
                    bool stable = Panes.ListColumn.ActualWidth == left;
                    bool moved = Panes.DragForTest(80, true);
                    UpdateLayout();
                    double right = Panes.ListColumn.ActualWidth;
                    bool drag = held && stable && moved && !grip.IsMouseCaptured && left < before - 20 && right > before + 20;
                    report.Add($"During file checks the grip captures, moves both ways and survives refresh: {drag} ({before}, {left}, {right}).");
                    progress &= drag;
                }
                _main.ActivityButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await _main.Capture(Path.Combine(folder, "checking-task.png"));
                double Middle(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), task).Y;
                var message = MainWindow.Descendants<System.Windows.Controls.TextBlock>(task).First(line => line.Text.StartsWith("Checking deleted files"));
                bool aligned = task.IsVisible && Math.Abs(Middle(message) - Middle(task.StopButton)) < 2 &&
                    Math.Abs(Middle(message) - Middle(task.PauseToggle)) < 2;
                report.Add($"File check message and task buttons line up: {aligned} ({Middle(message)}, {Middle(task.StopButton)}).");
                progress &= aligned;
                _main.ActivityButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var hold = MainWindow.Descendants<ToggleButton>(FileChecks).Single();
                var stop = MainWindow.Descendants<System.Windows.Controls.Button>(FileChecks).Single();
                progress &= FileChecks.IsVisible && hold.IsVisible && stop.IsVisible && stop.IsEnabled && !Strip.IsVisible &&
                    !FindBtn.IsEnabled && !RestoreBtn.IsEnabled && !Locations.IsEnabled && !ClearList.IsEnabled;
                hold.IsChecked = true;
                hold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Until(() => task.Paused && CheckCounts.Text.StartsWith("File checks paused"));
                progress &= _checkTask == job && !job.IsCompleted && !_checking.IsCancellationRequested && task.StopButton.IsEnabled;
                task.PauseToggle.IsChecked = false;
                await Until(() => hold.IsChecked == false);
                task.PauseToggle.IsChecked = true;
                await Until(() => hold.IsChecked == true);
                progress &= _checkTask == job && _main.ToolActivities.Children.Contains(task) && !Strip.IsVisible;
                progress &= Notice.IsVisible && Notice.TranslatePoint(new Point(0, Notice.ActualHeight), this).Y <=
                    FileChecks.TranslatePoint(new Point(), this).Y;
                double checkHeight = FileChecks.ActualHeight;
                await _main.Capture(Path.Combine(folder, "checks-paused.png"));
                task.StopButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                progress &= _checking.IsCancellationRequested && !stop.IsEnabled && !hold.IsEnabled;
                release.Set();
                await _checkTask;
                bool stopped = !first.HasOutcome(large) && first.Checking.Count == 0;
                ChooseResultDrive(first.Volume.Root);
                UpdateLayout();
                progress &= checkHeight == Strip.ActualHeight && !CheckProgress.IsVisible && CheckCounts.Text.StartsWith("Stopped") && ClearList.IsEnabled &&
                    !FileChecks.IsVisible && Strip.IsVisible && FindBtn.IsVisible && FindBtn.IsEnabled && !_main.ToolActivities.Children.Contains(task);
                StateOpen.IsChecked = true;
                bool visibleBeforeResume = Rows().Any(row => row.File == large);
                StartCheck(Rows().Where(row => row.State == RecoverState.NotChecked).ToList());
                await _checkTask;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                bool liveFilter = visibleBeforeResume && _shown.Count == 0;
                StateAll.IsChecked = true;
                bool resumed = first.ListedOutcome(large)?.Proof == Proof.Erased &&
                    first.CheckedCount == first.Candidates.Count + first.Gone.Count;
                progress &= !CheckProgress.IsVisible && FindBtn.IsVisible && LostBtn.IsVisible == CanStartFree && CheckCounts.Text == "All files checked";
                report.Add($"Check progress: global count and bar with drive details folded, paused and complete states: {progress}.");
                report.Add($"Slow drive: the later drive finished automatically, including its journal-only file, while the first drive was reading {independent}. Stop interrupted the pending read {stopped}. An explicit check read the file larger than 2 GiB and every remaining record {resumed}. The unchecked filter emptied automatically {liveFilter}.");
                return names && independent && stopped && resumed && liveFilter && progress;
            }
            finally
            {
                release.Set();
                await _work;
                await _checkTask;
            }
        }

        internal async Task<bool> CheckManyDriveLayout(string[] paths, string image)
        {
            FixtureWorkspace.IsolateDriveHolds();
            _madeUp = true;
            _demo = false;
            ShowDeleted.IsChecked = true;
            using var hold = new ManualResetEventSlim();
            _locations = paths.Select(path => new RecoverySource(new VolumeInfo { Root = path, Letter = path[0], FileSystem = "NTFS" }, new[] { path })).ToArray();
            _target = ScanSet.Canonical(paths);
            _openDrive = (VolumeInfo volume, CancellationToken token, out string why, DeletedSearchProgress progress) =>
            {
                why = null;
                if (volume.Root == paths.Last()) hold.Wait(token);
                var scan = RestoreFixtures.SampleDrive(out _);
                scan.Files.Root = volume.Letter + ":";
                progress.Found(scan.Files, 0);
                return DeletedSearch.From(scan);
            };
            _work = FindFiles();
            try
            {
                var clock = Stopwatch.StartNew();
                while ((_runs == null || _runs.Count(r => r.Done) < paths.Length - 1 || _shown.Count == 0) &&
                       clock.Elapsed < TimeSpan.FromSeconds(20)) await Task.Delay(30);
                bool compact = ScanFolded == !ScanTable.IsVisible && _shown.Count > 0 && List.IsEnabled;
                _main.ShowView("about");
                _main.ActivityButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));   // the list of tasks opens only when asked
                _main.UpdateLayout();
                var activity = _main.ToolActivities.Children.OfType<Controls.ToolActivity>().Single(row => row.Key == "recover");
                var link = MainWindow.Descendants<System.Windows.Controls.Button>(activity)
                    .Single(b => Equals(b.Content, "Recover"));
                compact &= activity.IsVisible;
                link.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                compact &= _main.ViewHost.Content == this && _main.ToolActivities.Children.Contains(activity) && _main.BusyOverlay.Visibility != Visibility.Visible;
                if (ScanFolded) ScanDetails.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                UpdateLayout();
                DriveScroll.ScrollToEnd();
                UpdateLayout();
                var last = _runs.Last().DriveButton;
                double lastBottom = last.TranslatePoint(new Point(0, last.ActualHeight), DriveScroll).Y;
                double panelBottom = last.TranslatePoint(new Point(0, last.ActualHeight), ResultsArea).Y;
                bool bounded = ScanPanel.ActualWidth >= Panes.ActualWidth - 1 && ScanPanel.ActualHeight <= ResultsArea.ActualHeight * 0.76 && DriveScroll.ScrollableHeight > 0 &&
                    panelBottom >= last.ActualHeight && panelBottom <= ResultsArea.ActualHeight + 1 &&
                    lastBottom >= last.ActualHeight && lastBottom <= DriveScroll.ActualHeight + 1 && List.ActualHeight >= 75;
                bool identified = _runs.All(run =>
                    MainWindow.Descendants<System.Windows.Controls.TextBlock>(run.DriveButton).Any(text =>
                        text.IsVisible && text.Text.Contains(run.Source.Volume.Letter + ":") &&
                        MainWindow.Area(text, run.DriveButton).Top >= -1 &&
                        MainWindow.Area(text, run.DriveButton).Right <= run.DriveButton.ActualWidth + 1)) &&
                    MainWindow.Descendants<System.Windows.Controls.ProgressBar>(DriveProgress).Count(bar => bar.IsVisible && bar.ActualWidth >= 24) == _runs.Length;
                await Task.Delay(180);
                await _main.Capture(image);
                last.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                return compact && bounded && identified && _resultDrive == paths.Last();
            }
            finally
            {
                hold.Set();
                await _work;
                await _checkTask;
                _openDrive = DeletedSearch.Open;
            }
        }

    }
}
#endif
