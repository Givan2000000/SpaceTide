using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        Action _checkCancel;
        /// <summary>What the card's buttons stop and pause: "the scan" or "the check".</summary>
        string _scanTask = "the scan";
        readonly ProgressEstimate _scanEstimate = new ProgressEstimate();

        void CancelScan_Click(object sender, RoutedEventArgs e) => StopShownScan(keep: true);

        /// <summary>Ends the scan or check in view. <paramref name="keep"/>: of several drives those that are done are kept
        /// (<see cref="ScanProgress.KeepFinished"/>); without it something else takes its place.</summary>
        void StopShownScan(bool keep)
        {
            if (_progress != null) _progress.KeepFinished = keep;
            StopScan.IsEnabled = PauseScan.IsEnabled = false;
            StopScan.Content = Words.Get("Stopping…");
            if (_checkCancel != null) _checkCancel();
            else _scanCts?.Cancel();
            UpdateScanProgress();
        }

        /// <summary>Holds the scan or check of the card where it is (what was read so far stays open to browse), or
        /// carries it on.  (Checked and Unchecked rather than Click: a screen reader toggles it without a click.)</summary>
        void PauseScan_Toggled(object sender, RoutedEventArgs e)
        {
            var pause = _progress?.Pause;
            if (pause == null || pause.Paused == (PauseScan.IsChecked == true)) return;
            pause.Set(PauseScan.IsChecked == true);
            ShowPaused();
            UpdateScanProgress();
            UpdateStatus();
            RefreshActivityCounts();
        }

        /// <summary>The card's Stop and Pause buttons, for a new scan or check of <see cref="_progress"/>.</summary>
        void ResetScanControls(string task, ScanMethod method, string fileSystem = "")
        {
            _scanTask = task;
            _scanMethod = method;
            _knownVolumes = 0;
            _scanWhySlow = method == ScanMethod.Enumerate ? Words.Get("Fast scan is switched off") : null;
            _scanHasNtfsHardDisk = false;
            _scanFileSystem = fileSystem ?? "";
            _scanModeShown = null;
            ScanModeBadge.Visibility = Visibility.Visible;
            SwitchToInstant.Visibility = Visibility.Collapsed;
            _scanEstimate.Reset();
            ShowScanFraction(-1);
            _noticeBeforePause = null;   // the notice of the new scan or check, set just before
            _titleBeforePause = null;
            StopScan.IsEnabled = PauseScan.IsEnabled = true;
            StopScan.Content = Words.Get("Stop " + task);   // "Stop the scan", "Stop the check"
            ShowPaused();
        }

        string _noticeBeforePause;
        string _titleBeforePause;

        /// <summary>Paused, the card says so three ways, in amber: a pause sign where the spinner turned, a
        /// Paused badge before the title, and the notice under it.</summary>
        void ShowPaused()
        {
            bool paused = _progress?.Pause?.Paused == true;
            PauseScan.IsChecked = paused;
            PauseScan.Content = Words.Get((paused ? "Resume " : "Pause ") + _scanTask);   // "Pause the scan", "Resume the check" and so on
            ScanSpinner.Visibility = paused ? Visibility.Hidden : Visibility.Visible;
            ScanPausedMark.Visibility = ScanPausedBadge.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            if (paused)
            {
                _titleBeforePause ??= ScanTitle.Text;
                var target = ActiveScan?.Target ?? AppState.I.Tree?.Target;
                if (target != null) ScanTitle.Text = Words.Label(target);
                _noticeBeforePause ??= LiveNotice.Text;
                LiveNotice.Text = Words.Get($"Paused. Nothing more is read until you resume {_scanTask}.");
            }
            else if (_noticeBeforePause != null)
            {
                ScanTitle.Text = _titleBeforePause;
                _titleBeforePause = null;
                LiveNotice.Text = _noticeBeforePause;
                _noticeBeforePause = null;
            }
        }

        /// <param name="rescan">The folder of it that is read again from the start.</param>
        void BeginCheckFooter(FileTree tree, ScanProgress progress, Action cancel, bool journal = false, string rescan = null)
        {
            if (progress.Live == null && !tree.IsSet)
            {
                progress.Live = new LiveScan(tree.Target, trackFolders: false);
                progress.Live.Parts[0].Progress = progress;
                progress.Live.Parts[0].Checking = true;
            }
            _checkCancel = cancel;
            LiveNotice.Text = journal ? Words.Get("Looking for changes. You can go on working meanwhile.")
                : Words.Get("Rescanning the drives. Each drive shows its previous results until its scan is done.");
            progress.Pause ??= new WorkPause();
            _progress = progress;
            // A journal check can finish without enumerating a single volume.
            // Keep the saved filesystem label, but wait for the current worker's method.
            ResetScanControls("the check", Settings.Current.ScanWith, tree.FileSystem);
            _liveStatus = null;
            ScanTitle.Text = rescan != null ? string.Format(Words.Get("Full scan of {0}"), rescan) : string.Format(Words.Get("Refreshing {0}"), Words.Label(tree.Target));
            ScanFooter.Visibility = Visibility.Visible;
            TrackScan(_current);
            UpdateScanProgress();
            _scanTimer.Start();
        }

        void EndCheckFooter(ScanProgress progress)
        {
            if (_progress != progress) return;
            _scanTimer.Stop();
            _checkCancel = null;
            _progress = null;
            UpdateChangesLocations();
            if (_current == "home") (GetView("home") as HomeView)?.RefreshDriveCards();
            ScanLocationsProgress.Show(null);
            ScanFooter.Visibility = Visibility.Collapsed;
            TrackScan(null);
        }

        string _scanPath = "";
        internal void ShowSavedExplore(int root)
        {
            ++_locationRequest;
            _browseLive = false;
            AppState.I.OpenExploreLocation(root);
            ShowView("explore");
            GetView<ExploreView>("explore").ExpandCurrentFolder();
        }
        bool _browseLive;
        string _liveStatus;
        internal LiveScan ActiveScan => _progress?.Live;
        FileTree _liveTree;
        Task _publishing = Task.CompletedTask;
        DateTime _nextPublication;
        long _publishedEntries;
        int _publishedReady;
        Task _folderRead = Task.CompletedTask;
        CancellationTokenSource _folderCancel;
        int _folderRequest;
        bool UsingResults => HoldingResults || !IsEnabled || System.Windows.Input.Mouse.Captured != null;

        Task RequestLiveFolder(string path, bool refresh = false)
        {
            var scan = ActiveScan;
            if (_scanCts == null || _scanCts.IsCancellationRequested || scan == null || !_browseLive || AppState.I.Tree != _liveTree)
                return Task.CompletedTask;
            var part = scan.For(path);
            if (part == null) path = null;
            if (!refresh && string.Equals(scan.PreferredPath, path, StringComparison.OrdinalIgnoreCase) &&
                (!_folderRead.IsCompleted || part == null || part.Unavailable || _liveTree.FindByPath(path) >= 0)) return _folderRead;
            scan.PreferredPath = path;
            int request = ++_folderRequest;
            _folderCancel?.Cancel();
            _folderCancel = null;
            _publishedReady = -1;
            if (part == null || part.Unavailable) return _folderRead = Task.CompletedTask;
            var cancel = _folderCancel = CancellationTokenSource.CreateLinkedTokenSource(_scanCts.Token);
            return _folderRead = Read();

            async Task Read()
            {
                try { await PublishAsync(scan, path, _liveTree.Metric, _liveTree.RecentDays, cancel.Token, request, refresh); }
                finally
                {
                    if (_folderCancel == cancel) _folderCancel = null;
                    cancel.Dispose();
                }
            }
        }

        const int PreviewIntervalMs = 900;

        // A second preview copies every published MFT column just as the final index needs the most
        // memory. If reading should finish within one preview interval, let the final tree take its
        // place. A stalled read can defer at most one interval. Explicit folder requests never wait.
        internal static bool WaitForFinalIndex(double fraction, double elapsedMs, double overdueMs, bool paused) =>
            !paused && fraction > 0 && overdueMs < PreviewIntervalMs &&
            elapsedMs * (1 - fraction) < PreviewIntervalMs * fraction;

        void PublishAvailable(ScanProgress progress)
        {
            var current = AppState.I.Tree;
            var scan = progress.Live;
            if (!_browseLive || current != _liveTree || current == null || scan == null || !_publishing.IsCompleted || !_folderRead.IsCompleted ||
                UsingResults || _scanCts == null || _scanCts.IsCancellationRequested) return;
            int ready = scan.Parts.Count(part => part.Ready != null || part.Unavailable);
            if (ready == scan.Parts.Length) return;
            if (current.LiveSession == null && ready == 0) return;
            long entries = Interlocked.Read(ref progress.Files) + Interlocked.Read(ref progress.Dirs);
            long added = entries - _publishedEntries;
            if (ready == _publishedReady)
            {
                double overdue = (DateTime.UtcNow - _nextPublication).TotalMilliseconds;
                if (overdue < 0 || added == 0 || (added < _publishedEntries / 10 && overdue < 5000)) return;
                if (scan.Parts.Length == 1 && scan.Parts[0].Progress?.Records != null &&
                    WaitForFinalIndex(progress.Fraction, progress.Clock.Elapsed.TotalMilliseconds, overdue, progress.Pause?.Paused == true)) return;
            }
            _publishedEntries = entries;
            _publishedReady = ready;
            _publishing = PublishAsync(scan, null, current.Metric, current.RecentDays, _scanCts.Token, _folderRequest);
        }

        async Task PublishAsync(LiveScan scan, string focus, SizeMetric metric, int days, CancellationToken token, int request, bool refresh = false)
        {
            try
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var tree = await Task.Run(() => scan.Snapshot(metric, days, focus, token, refresh: refresh), token);
                while (focus != null && UsingResults && request == _folderRequest && !IsClosed)
                    await Task.Delay(30, token);
                if (token.IsCancellationRequested || ActiveScan != scan || request != _folderRequest || IsClosed) return;
                _nextPublication = DateTime.UtcNow.AddMilliseconds(Math.Max(PreviewIntervalMs, timer.ElapsedMilliseconds * 3));
                var state = AppState.I;
                var old = state.Tree;
                if (!_browseLive || old != _liveTree || UsingResults)
                { _publishedReady = -1; return; }
                if (old.Metric != metric || old.RecentDays != days)
                {
                    _publishedReady = -1;
                    if (focus != null) await PublishAsync(scan, focus, old.Metric, old.RecentDays, token, request, refresh);
                    return;
                }
                string folder = old.GetPath(state.Folder), selection = old.GetPath(state.Selected);
                scan.ApplyEdits(tree);
                _liveTree = tree;
                state.SetTree(tree, folder, selection);
                // A freshly listed folder is already a live preview. Give the MFT reader
                // one normal publication interval before copying its partially built index.
                if (focus != null && scan.Parts.Length == 1 && scan.Parts[0].Progress?.Records != null)
                {
                    _publishedReady = 0;
                    _publishedEntries = 0;
                }
                if (old != null && old != tree && old.LiveSession == scan) old.TrimWorkingSet();
                ActivateLivePage();
                UpdateStatus();
            }
            catch (OperationCanceledException) { }
            catch (ScanUnavailableException) { }   // (a drive or folder that is gone: the scan itself says so)
            catch (Exception ex) { App.WriteCrash("live index", ex); }
        }

        void ActivateLivePage()
        {
            // Search, Largest files, Apps and Explore already subscribe to tree replacements.
            if (_current == "types" || _current == "clean")
                (GetView(_current) as IActivatable)?.Activated();
        }

        void UpdateChangesLocations()
        {
            if (_current == "changes" && _views.TryGetValue("changes", out var view))
                ((GrowthView)view).ShowLiveLocations(ActiveScan);
        }

        internal bool BrowseLocation(string path, bool chooseRoot = true)
        {
            var scan = ActiveScan;
            if (scan == null || path == null || (path != scan.Target && scan.For(path) == null)) return false;
            var tree = _liveTree ?? AppState.I.Tree;
            if (tree == null || (path != tree.Target && tree.FindByPath(path) < 0)) return false;
            if (tree != AppState.I.Tree) AppState.I.SetTree(tree);
            ShowScanLocation("explore", tree, path, chooseRoot);
            return true;
        }

        // (the row of a scan shows it, as the rows of the other tasks do)
        void BrowseScan_Click(object sender, RoutedEventArgs e)
        {
            var state = AppState.I;
            bool resume = state.Tree == _liveTree && _liveTree != null && state.Folder != _liveTree.Root;
            BrowseLocation(resume ? _liveTree.GetPath(state.Folder) : ActiveScan?.Target, chooseRoot: !resume);
        }

        ScanMethod _scanMethod;
        int _knownVolumes;

        void UpdateScanVolumes(LiveScan scan)
        {
            int known = scan.Parts.Count(p => p.Volume != null || Wsl.IsBridgePath(p.Path));
            if (known == _knownVolumes) return;
            _knownVolumes = known;
            var parts = scan.Parts.Where(p => p.Volume != null).ToArray();
            SwitchToInstant.Visibility = _checkCancel == null && !Elevation.IsAdministrator && parts.Any(p =>
                !ScanEngine.ListsFolder(p.Path, p.Volume) && ScanEngine.CanFastScanIfElevated(p.Volume)) ? Visibility.Visible : Visibility.Collapsed;
            _scanWhySlow = parts.Select(p => ScanEngine.ListsFolder(p.Path, p.Volume) ? ScanEngine.FolderReason
                : ScanEngine.WhyNotFast(p.Volume, _scanMethod, say: Words.Get)).FirstOrDefault(s => s != null);
            _scanHasNtfsHardDisk = parts.Any(p => p.Volume.IsNtfs && p.Volume.SeekPenalty == true && !ScanEngine.ListsFolder(p.Path, p.Volume));
            _scanFileSystem = string.Join(", ", scan.Parts.Select(p => Wsl.IsBridgePath(p.Path) ? "WSL" : p.Volume?.FileSystemName)
                .Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase));
            _scanModeShown = null;
        }

        /// <summary>Places of a set by name, the first three of many.</summary>
        internal static string PlaceNames(System.Collections.Generic.ICollection<string> places)
        {
            var names = places.Take(places.Count > 4 ? 3 : 4).Select(p => p.TrimEnd('\\'));
            return places.Count <= 4 ? string.Join(", ", names)
                : string.Format(Words.Get("{0} and {1} more"), string.Join(", ", names), (places.Count - 3).ToString("N0"));
        }

        /// <summary>What was stopped, and which places are therefore not in <paramref name="t"/>, or as they were before.</summary>
        internal static string StoppedNote(FileTree t)
        {
            var before = NotRefreshed(t);
            if (t.Unanswered) return Words.Get("The drive did not answer") + " - " + string.Format(Words.Get(before.Length == 0 ? "Not scanned: {0}" : "Not refreshed: {0}"), PlaceNames(t.StoppedParts));
            return before.Length == 0 ? string.Format(Words.Get("Scan stopped. Not scanned: {0}"), PlaceNames(t.StoppedParts))
                : string.Format(Words.Get("Refresh stopped. Not refreshed: {0}"), PlaceNames(before)) + MissingNote(t);
        }

        /// <summary>The places that a stopped scan shows as the one before found them.</summary>
        static string[] NotRefreshed(FileTree t) =>
            t.StoppedParts?.Except(t.MissingParts, StringComparer.OrdinalIgnoreCase).ToArray() ?? Array.Empty<string>();

        /// <summary>What a toast adds when folders of a set were not there.</summary>
        static string MissingNote(FileTree t) =>
            t.MissingParts.Length == 0 ? ""
            // (a saved scan does not say why)
            : t.StoppedParts != null || t.FromCache ? " - " + string.Format(Words.Get("Not scanned: {0}"), PlaceNames(t.MissingParts))
            : " - " + string.Format(Words.Get(t.MissingParts.Length == 1 ? "{0} was not available, so this scan is not compared with the others on the Disk changes page"
                : "{0} were not available, so this scan is not compared with the others on the Disk changes page"), string.Join(", ", t.MissingParts));

        /// <summary>The scan card's line of what has been read so far.</summary>
        void ShowScanCounts(long files, long folders, long bytes) =>
            ScanCounts.Text = Views.ToolList.Read(files, folders, bytes, n => Format.Count(n));

        string _waitsFor;   // what the scan is called, while its line says which drive it waits for

        void UpdateScanProgress()
        {
            var p = _progress;
            if (p == null) return;
            if (p.ReadingTarget is string reading && reading.Length > 0 && p.Pause?.Paused != true && _waitsFor == null)
            {
                ScanTitle.Text = string.Format(Words.Get(_checkCancel == null ? "Scanning {0}" : "Refreshing {0}"), Words.Label(reading));
                p.ReadingTarget = null;
            }
            ScanLocationsProgress.Show(p.Live);
            if (_checkCancel == null) PublishAvailable(p);
            bool away = _checkCancel == null && (_current != "explore" || AppState.I.Tree != _liveTree);
            BrowseScan.Visibility = away ? Visibility.Visible : Visibility.Collapsed;
            ScanFooter.Cursor = away ? Cursors.Hand : null;
            if (p.Live != null) UpdateScanVolumes(p.Live);
            ShowScanCounts(Interlocked.Read(ref p.Files), Interlocked.Read(ref p.Dirs), Interlocked.Read(ref p.Bytes));
            ShowScanMode(p.Method);
            ShowScanFraction(p.Fraction);
            if (p.Live?.Parts.Any(part => part.Status == "No answer") == true && p.Phase.StartsWith(ScanProgress.NoAnswer.Substring(0, 8), StringComparison.Ordinal))
                _waitsFor ??= ScanTitle.Text;
            else if (_waitsFor != null) (ScanTitle.Text, _waitsFor) = (_waitsFor, null);
            if (_waitsFor != null) ScanTitle.Text = ScanProgress.Said(p.Phase, Words.Get);
            ScanPath.Text = p.Drives.Length > 0 ? p.Drives
                          : p.Phase == "Scanning folders" ? p.CurrentPath : ScanProgress.Said(p.Phase, Words.Get) + "…";
            if (p.Live != null)
            {
                string status = string.Join(", ", p.Live.Parts.Select(part => ScanSet.ShortName(part.Path) + " " + part.Status));
                if (p.Live.Parts.Length > 1 && p.Drives.Length == 0) ScanPath.Text = ScanProgress.Said(p.Phase, Words.Get);
                if (_liveStatus != status)
                {
                    _liveStatus = status;
                    if (AppState.I.Tree?.LiveSession == p.Live && _views.TryGetValue("explore", out var page))
                        ((ExploreView)page).UpdateScanStates();
                    if (_current == "home") (GetView("home") as HomeView)?.RefreshDriveCards();
                    UpdateChangesLocations();
                }
            }
            // said on this line, which never wraps, so that the card keeps its height and its buttons their place
            if (!StopScan.IsEnabled) ScanPath.Text = Words.Get("Stopping…");
            else if (p.Pause?.Paused == true) ScanPath.Text = "";
        }

        /// <summary>Why the scan being started will be a standard one (<see cref="ScanEngine.WhyNotFast"/>); null when
        /// it should be a Fast scan.</summary>
        string _scanWhySlow;
        string _scanFileSystem = "";
        bool _scanHasNtfsHardDisk;
        string _scanModeShown;

        void ShowScanFraction(double fraction)
        {
            bool held = _progress?.Pause?.Paused == true || !StopScan.IsEnabled;
            ScanMeter.IsIndeterminate = fraction < 0;
            ScanMeter.Value = Math.Max(0, Math.Min(1, fraction));
            Loading.SetHeld(ScanMeter, held);
            string time = _scanEstimate.Update(fraction, held, _progress?.Phase);
            ScanTime.Text = time.Length == 0 ? "" : string.Format(Words.Get("{0} in this step"), time);
            ScanPct.Text = Format.Done(fraction);
            // no gap before the title when there is no percentage, so that it starts where the lines under it do
            ScanPct.Visibility = fraction >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_peek == null) ShowPeek();
        }

        /// <summary>
        /// The line of the scan card that says which way the drive is read - made so that it cannot be misread.
        /// Fast scan: green, with a gauge.  A standard scan: amber, with a clock, called slow, and the reason under
        /// it.  A scan that will be slow says so from the start; one that should be fast waits for the scan's own
        /// word (<paramref name="method"/>, empty until then) before it says "Fast scan".
        /// </summary>
        void ShowScanMode(string method)
        {
            bool known = method.Length > 0;
            bool journal = method == "Change journal";
            bool mixed = method == ScanEngine.MixedMethod;   // several drives, some of them by a standard scan
            bool linux = known && Format.ScanName(method) == WslScanner.Name;   // a Linux distro, listing itself: neither fast nor slow
            bool fast = known && !mixed && !linux && Format.ScanName(method) == "Fast scan";
            bool slow = !journal && !linux && (mixed || (known ? !fast : _scanWhySlow != null));
            string shown = fast ? "fast" : journal ? "journal" : linux ? "linux" : mixed ? "mixed" : slow ? "slow" : "";
            if (shown == _scanModeShown) return;   // (asked several times a second while a scan runs)
            _scanModeShown = shown;

            // what stands behind a slow scan: the reason known beforehand, or - Fast scan was expected - that it failed
            string why = !slow ? null
                : _scanWhySlow ?? Words.Get(mixed ? "Fast scan cannot read every drive of this scan" : "Fast scan could not read this drive");
            string colour = fast ? "Success" : slow ? "Warning" : linux || journal ? "Text" : "Text2";
            string label = fast ? "Fast scan" : journal ? "Quick refresh" : linux ? WslScanner.Name :
                mixed ? "Fast and standard scans" : "Standard scan";
            ScanModeBadge.Visibility = shown.Length > 0 ? Visibility.Visible : Visibility.Collapsed;   // not known yet
            ScanMethodText.Text = _scanFileSystem.Length > 0 ? string.Format(Words.Get(label + " on {0}"), _scanFileSystem) : Words.Get(label);
            ScanMethodText.Foreground = Theme.Live(Visuals.OfWords(colour));
            ScanMethodIcon.Data = Visuals.Icon(fast ? "IcSpeed" : journal ? "IcHistory" : linux ? "IcTerminal" : "IcClock");
            ScanMethodIcon.Fill = Theme.Live(colour);
            ScanModeBadge.Background = fast ? Theme.Live("SuccessSoft") : slow ? Theme.Live("WarningSoft") : linux || journal ? Theme.Live("HoverOverlay") : Brushes.Transparent;
            ScanMethodWhy.Text = journal ? Words.Get("Looking for changes. You can go on working meanwhile.")
                : linux ? Words.Get(Wsl.ReadOnlyNote)
                : fast && _scanHasNtfsHardDisk ? Words.Get("Reading the full file index can take longer on a hard disk.")
                : !slow ? ""
                : why == ScanEngine.FolderReason ? Words.Get(ScanEngine.FolderReason)
                : why + ". " + Words.Get(mixed ? "Fast scan reads supported drives. Other drives are scanned folder by folder."
                    : SwitchToInstant.Visibility == Visibility.Visible ? "Fast scan is much quicker. SpaceTide restarts as administrator for it."
                    : Settings.Current.ScanWith == ScanMethod.Enumerate ? "Turn on Fast scan in Settings, under Scanning."
                    : "This drive is scanned folder by folder.");
            ScanMethodWhy.Visibility = ScanMethodWhy.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
