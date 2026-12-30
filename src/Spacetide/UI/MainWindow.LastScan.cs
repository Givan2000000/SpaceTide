using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    internal sealed class PreloadedScan
    {
        public ScanCache.Info Info;
        public FileTree Tree;
        public Exception Error;
        public int RecentDays;
    }

    internal static class StartupPreload
    {
        static Task<PreloadedScan> _task;

        public static bool IsPending => Volatile.Read(ref _task) != null;

        /// <summary>Starts discovering and loading the last saved scan in the background before MainWindow initializes.</summary>
        public static void Begin(int recentDays)
        {
            Volatile.Write(ref _task, Task.Run(() =>
            {
                var p = new PreloadedScan { RecentDays = recentDays };
                try
                {
                    p.Info = BackgroundTasks.LastSaved();
                    if (p.Info != null) p.Tree = ScanCache.Load(p.Info.File, recentDays);
                }
                catch (Exception ex)
                {
                    p.Error = ex;
                }
                return p;
            }));
        }

        public static Task<PreloadedScan> Take() => Interlocked.Exchange(ref _task, null);
    }

    // The main window: opening with the last scan, and bringing it up to date behind the page.
    public partial class MainWindow
    {
        // ------------------------------------------------------------------ the page it opens on

        /// <summary>The pages it can open on, in the order their tabs come in.</summary>
        static readonly string[] Pages = { "home", "explore", "commander", "files", "types", "changes", "rename", "copy", "delete", "clean", "dupes", "apps", "recover", "drives" };

        internal (string Label, string Key)[] StartPages()
        {
            EnsureNavMap();
            return PagesInOrder().Select(key => ((string)_navMap[key].Content, key)).Append((Words.Get("Last page used"), "last")).ToArray();
        }

        static string StartPage
        {
            get
            {
                string page = Settings.Current.StartPage == "last" ? Settings.Current.LastPage : Settings.Current.StartPage;
                return Array.IndexOf(Pages, page) < 0 ? "home" : page;
            }
        }

        static bool ShowsScan(string page) => page is "explore" or "files" or "types" or "changes";

        string _firstPage;   // the page that shows the last scan once it is open; null is Explore

        /// <summary>The first page.  One that shows a scan waits for the last one to be open; without one, the Overview is shown.</summary>
        void ShowFirstPage()
        {
            string page = App.OneMore != null ? "commander" : StartPage;
            if (!ShowsScan(page)) { OpenAt(page); return; }
            if (page != "explore") _firstPage = page;
            if (StartupPreload.IsPending) _current = "home";
            else ShowView("home");
        }

        // ------------------------------------------------------------------ saved last scan

        WeakReference<FileTree> _savedTree;
        int _savedVersion;

        async Task OpenLastScanAtStartup()
        {
            (ViewHost.Content as HomeView)?.LoadInitialDrives();
            _opening = OpenLastScan();
            await _opening;
            if (!IsClosed && _current == "home")
            {
                if (ViewHost.Content == null) ShowView("home");
                GetView<HomeView>("home").LoadInitialDrives();
            }
        }

        string _askedPage;

        /// <summary>Opens a page asked for from outside the window: the last scan, still being opened, comes to it instead of opening Explore.</summary>
        internal void OpenAt(string page)
        {
            ShowView(page);
            if (_current != "explore" && AppState.I.Tree == null) _askedPage = _current;
        }

        async Task OpenLastScan()
        {
            var preloadTask = StartupPreload.Take();
            if (preloadTask != null)
            {
                if (!preloadTask.IsCompleted && _askedPage == null) GetView(_firstPage ?? "explore");   // build the page while the preloaded cache finishes unpacking
                var pre = await preloadTask;
                if (pre.Info != null)
                {
                    await OpenSavedScan(pre.Info, atStart: true, preloaded: pre.RecentDays == Settings.Current.RecentDays ? pre : null);
                    return;
                }
                if (pre.Error == null) return;
            }
            var info = BackgroundTasks.LastSaved();   // what was on screen last time
            if (info != null) await OpenSavedScan(info, atStart: true);
        }

        /// <summary>
        /// Opens a saved scan (the last one at start, or one picked on Overview).  At start it is then brought up to date
        /// behind the page, when the settings say so.
        /// </summary>
        public Task OpenSavedScan(ScanCache.Info info, bool atStart = false) => OpenSavedScan(info, atStart, preloaded: null);

        async Task OpenSavedScan(ScanCache.Info info, bool atStart, PreloadedScan preloaded)
        {
            if (info == null || BusyOverlay.Visibility == Visibility.Visible || (atStart && IsBusy)) return;
            int request = ++_locationRequest;
            string page = _current;
            bool behind = page == _askedPage;   // (that page can be used meanwhile)
            using var indicator = atStart && !behind ? null : Loading.Begin(ViewHost.Content as DependencyObject ?? this, Words.Get("Opening saved scan results"), delayBar: true);
            using var busy = !atStart || behind ? null : ShowBusy(page, string.Format(Words.Get("Opening your last scan of {0}…"), info.RootPath), minimize: false);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            FileTree t = null;
            if (preloaded != null)
            {
                // The cache was already loaded during window startup; still ensure ExploreView exists before showing it.
                if (!behind) GetView(_firstPage ?? "explore");
                if (preloaded.Error != null)
                {
                    App.WriteCrash("open saved scan", preloaded.Error);
                    if (preloaded.Error is InvalidDataException || preloaded.Error is EndOfStreamException)
                        try { File.Delete(info.File); } catch { }
                }
                else t = preloaded.Tree;
            }
            else
            {
                var loading = Task.Run(() => ScanCache.Load(info.File, Settings.Current.RecentDays));
                // the main thread is free while the file loads: make the page now (most of what the first showing costs)
                if (!behind) GetView(_firstPage ?? "explore");
                try { t = await loading; }
                catch (Exception ex)
                {
                    App.WriteCrash("open saved scan", ex);
                    // only a file that is damaged goes: one held by another SpaceTide saving it, a PC short of memory for
                    // a big scan or a fault in this version leave it for the next start
                    if (ex is InvalidDataException || ex is EndOfStreamException)
                        try { File.Delete(info.File); } catch { }
                }
            }
            if (IsClosed || request != _locationRequest) return;
            if (t == null)
            {
                RefreshOverview();   // (a damaged one is gone from it)
                Toast(string.Format(Words.Get("The saved scan of {0} could not be opened."), Words.Label(info.Target)), Words.Get("Scan again"), () => StartScan(info.Target), kind: NoteKind.Failure);
                return;
            }
            // The person opened another page meanwhile, or asked for one (in the icon's menu): that one stays, with this scan when it has none.
            bool stays = page != _current || _current == _askedPage;
            _askedPage = null;
            if (stays && !(atStart && AppState.I.Tree == null))
            {
                AppState.I.Remember(t);
                RefreshOverview();
                return;
            }
            var metric = Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk;
            if (t.Metric != metric) t.SortChildren(metric);
            string age = Words.Age(t.ScannedAt.ToUniversalTime().ToFileTimeUtc());

            // Show the saved results at once.  The overlay stays until the page has been drawn: the first drawing of a
            // large scan takes a moment, and a still window with no word of what it is doing looks hung.
            Mark("loaded");
            _savedTree = new WeakReference<FileTree>(t);
            _savedVersion = t.Version;
            _openSave = null;
            AppState.I.SetTree(t);
            Mark("set");
            if (stays)
            {
                (ViewHost.Content as IActivatable)?.Activated();
                UpdateStatus();
            }
            else if (atStart && _firstPage != null) ShowView(_firstPage);
            else ShowSavedExplore(AppState.I.ExploreRoot);
            _firstPage = null;
            Mark("shown");
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
            Mark("drawn");
            busy?.Dispose();
            _shownAfterMs = sw.ElapsedMilliseconds;
            if (atStart) StartWarmUp();

            bool viaChanges = t.ChecksByListing;
            bool viaFastScan = !viaChanges && FastScanOn && Format.ScanName(t.ScanMethod) == "Fast scan";
            // a scan that reaches into a Linux distro starts it: only when asked (F5), never by opening the app
            if (Wsl.Touches(t.Target)) viaChanges = viaFastScan = false;
#if TESTS
            if (FullUpdateForTest) { viaChanges = false; viaFastScan = true; }   // as with Fast scan on: the whole scan again
#endif
            // the saved scan tells the next Fast scan of this drive how much room it needs
            if ((t.ScanMethod ?? "").StartsWith("NTFS MFT", StringComparison.Ordinal) && !t.IsSet) Spacetide.Core.Scanning.NtfsMftScanner.Hint(t.VolumeRoot, t.Count, t.Names.Length);
            var mode = Settings.Current.UpdateAtStart;
#if TESTS
            if (FullUpdateForTest) mode = StartUpdate.Background;
#endif
            // The schedule has been here since, and left the saved scan as it was: Windows' record of changes brings it there at once.
            if (info.CheckedAt > t.ScannedAt && !Wsl.Touches(t.Target))
            {
                await UpdateBehindThePage(t, age, fastScan: !viaChanges);
                return;
            }
            if (!atStart || mode == StartUpdate.Off || (!viaChanges && !viaFastScan))
            {
                // A scan an earlier version saved (two bytes a letter) is saved again in this format behind the page, so
                // the next start need not narrow its names: on a whole C: drive that took 90 ms and some 100 MB more. An
                // update at start saves the updated scan instead.
                if (t.SavedInOlderFormat)
                {
                    RememberScan(t);
                    TidyUpLater();
                }
                if ((_current == "home" || ShowsScan(_current)) && !(atStart && await OfferScanAtStart(t, age)))
                    Toast(string.Format(Words.Get("Showing the scan of {0} from {1}. Press F5 to refresh."), t.RootPath, age) +
                        (t.MissingParts.Length == 0 ? "" : " " + string.Format(Words.Get("Not scanned: {0}"), PlaceNames(t.MissingParts))), kind: t.MissingParts.Length == 0 ? NoteKind.Info : NoteKind.Problem);
                return;
            }
            if (mode == StartUpdate.Visible)
            {
                Rescan(full: !viaChanges && !(Settings.Current.JournalRefresh && (t.CanCheckChanges || t.IsSet)));
                return;
            }
            await UpdateBehindThePage(t, age, viaFastScan);
        }

#if TESTS
        /// <summary>--reopen-test --full: bring the saved scan up to date by scanning it all again, as Fast scan does.</summary>
        internal static bool FullUpdateForTest;
        /// <summary>When the steps of opening a scan happened (ms since the first), for --reopen-test.</summary>
        internal static readonly List<string> StartMarks = new List<string>();
        static readonly System.Diagnostics.Stopwatch StartClock = System.Diagnostics.Stopwatch.StartNew();
#endif
        [System.Diagnostics.Conditional("TESTS")]
        static void Mark(string what)
        {
#if TESTS
            StartMarks.Add($"{what} {StartClock.ElapsedMilliseconds:N0}");
#endif
        }

        /// <summary>Once the first page is drawn, the code of what has not been opened yet is compiled while the window
        /// is idle (<see cref="WarmUp"/>). Picture and timing runs leave it out, as they time first openings.</summary>
        void StartWarmUp()
        {
            if (Settings.Disabled) return;
#if TESTS
            if (Arg("--record-openings") != null) return;   // (what is compiled ahead is not seen to be used)
#endif
            WarmUp.Start(Dispatcher);
            WarmUp.Behind(ViewHost.Content as FrameworkElement);
        }

        long _shownAfterMs;
        bool _quietUpdate;      // the shown scan is being brought up to date in the background
        bool _quietAsked;       // ... because someone asked for it: the strip of a scan says so, and the sign "Updating" need not
        FileTree _quietTree;
        CancellationTokenSource _quietCts;
        ScanProgress _quietProgress;
        bool _quietStopped;
        System.Windows.Threading.DispatcherTimer _updatingTimer;

        /// <summary>The "Updating" sign was clicked: what it is doing, how far it is, and a way to stop it.</summary>
        void Updating_Click(object sender, RoutedEventArgs e)
        {
            if (ButtonMenu.JustClosed(UpdatingChip)) return;
            var t = AppState.I.Tree;
            UpdatingWhat.Text = t == null ? "" : string.Format(Words.Get("Checking what changed on {0}. You can explore your previous results while this runs."), t.RootPath);
            ShowUpdatingProgress();
            UpdatingPopup.IsOpen = true;
            if (_updatingTimer == null)
            {
                _updatingTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _updatingTimer.Tick += (s, a) =>
                {
                    if (!UpdatingPopup.IsOpen || !_quietUpdate) { _updatingTimer.Stop(); UpdatingPopup.IsOpen = _quietUpdate && UpdatingPopup.IsOpen; return; }
                    ShowUpdatingProgress();
                };
            }
            _updatingTimer.Start();
        }

        readonly ProgressEstimate _refreshEstimate = new ProgressEstimate();

        void ShowUpdatingProgress()
        {
            var p = _quietProgress;
            if (p == null) return;
            double f = p.Fraction;
            UpdatingBar.IsIndeterminate = f < 0;
            UpdatingBar.Value = Math.Max(0, Math.Min(1, f));
            UpdatingPercent.Text = f < 0 ? "" : Format.Done(UpdatingBar.Value);
            Loading.SetHeld(UpdatingBar, p.Pause?.Paused == true || _quietStopped);
            string time = _refreshEstimate.Update(f, Loading.GetHeld(UpdatingBar), p.Phase);
            if (time.Length > 0) UpdatingPercent.Text += ", " + string.Format(Words.Get("{0} in this step"), time);
            UpdatingDetail.Text = p.Drives.Length > 0 ? p.Drives
                : string.Format(Words.Get("{0} ({1} files so far)"), ScanProgress.Said(p.Phase, Words.Get), Interlocked.Read(ref p.Files).ToString("N0"));
        }

        void StopUpdate_Click(object sender, RoutedEventArgs e)
        {
            UpdatingPopup.IsOpen = false;
            StopQuietUpdate();
        }

        void NoUpdateAtStart_Click(object sender, RoutedEventArgs e)
        {
            UpdatingPopup.IsOpen = false;
            Settings.Current.UpdateAtStart = StartUpdate.Off;
            Settings.Current.Save();
            Toast(Words.Get("Startup refresh is off. Press F5 in scan results to refresh."));
        }

        Task _quietFinished = Task.CompletedTask;

        // A drive's history can be viewed immediately, but a combined view still
        // shows the previous set until all of its drives have been refreshed.
        internal Task UpdatingSet(FileTree tree) => tree == _quietTree && tree.IsSet ? _quietFinished : Task.CompletedTask;

        Task UpdateBehindThePage(FileTree t, string age, bool fastScan, ScanOptions manualOptions = null, bool scheduled = false) =>
            _quietFinished = RunSavedScanUpdate(t, age, fastScan, manualOptions, scheduled);

        async Task RunSavedScanUpdate(FileTree t, string age, bool fastScan, ScanOptions manualOptions, bool scheduled)
        {
            using var turn = manualOptions == null ? ScheduleWork("home", string.Format(Words.Get("Check {0}"), Words.Label(t.Target)), resource: WorkResource.LiveBrowser, reads: t.Target) : null;
            if (turn != null && (!await turn.Ready || !ReferenceEquals(t, AppState.I.Tree) || IsClosed)) return;
            _quietTree = t;
            _quietAsked = manualOptions != null;
            _refreshing = true;                 // F5 waits until this is done
            _quietUpdate = true;
            UpdateStatus();
            int versionBefore = t.Version;
            var opts = manualOptions ?? Settings.Current.ScanOptionsFor(!scheduled && !string.IsNullOrEmpty(t.RequestedPath)
                ? t.RequestedPath : t.Target);
            if (manualOptions == null) opts.UseSavedDriveIndex = t.IsSet && Settings.Current.ReopenLastScan;
#if TESTS
            if (FullUpdateForTest) opts.UseSavedDriveIndex = false;
#endif
            opts.HistoryName = scheduled ? null : manualOptions == null ? "Background drive check" : ScanHistory.Again;
            bool due = opts.ChangedPaths == null && ScanEngine.FastScanDue(t, opts.Method);
            fastScan |= due;
            using var run = scheduled ? new ScanHistory.BackgroundRun(ScanHistory.Scheduled, t.Target) : null;
            if (t.IsSet || opts.ChangedPaths != null) opts.PreviousSet = t;
            opts.Background = true;   // the window stays first in line for the processor
            FileTree fresh = null;
            string unavailable = null;
            using var cts = _quietCts = new CancellationTokenSource();   // a scan the user starts stops this one
            _refreshEstimate.Reset();
            var progress = _quietProgress = new ScanProgress { Pause = new WorkPause() };
            if (manualOptions != null)
            {
                if (t.IsSet && opts.ChangedPaths == null) progress.Live = CreateLiveScan(t.Target, trackFolders: false);
                BeginCheckFooter(t, progress, () => { _quietStopped = true; cts.Cancel(); }, journal: opts.ChangedPaths != null, opts.Rescan);   // (StopShownScan says what is kept)
            }
            else ShowToolActivity(GetView("home"), "home", string.Format(Words.Get("Checking {0}"), Words.Label(t.Target)), () =>
            {
                progress.KeepFinished = _quietStopped = true;
                cts.Cancel();
            }, operation: "saved-check", pause: progress.Pause);
            _quietStopped = false;
            try
            {
                // Paint the saved results and their progress card before starting the per-drive checks.
                if (manualOptions != null && t.IsSet)
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                fresh = await Task.Run(() =>
                {
                    if (!fastScan) return ScanEngine.Refresh(t, opts, progress, cts.Token, out _);
                    if (opts.KeepRefreshState && !due && (opts.Rescan != null || opts.ChangedPaths == null)) t.OpenRefreshStart();
                    bool tryFastRefresh = t.CheckFrom.Mft != null;
#if TESTS
                    if (FullUpdateForTest) tryFastRefresh = false;
#endif
                    if (opts.KeepRefreshState && (opts.Rescan != null || opts.ChangedPaths == null && !t.IsSet && (tryFastRefresh ||
                        ((manualOptions != null || scheduled) && t.CheckFrom.FileId != null && t.CheckFrom.JournalId != 0 && !due))))
                    {
                        var updated = ScanEngine.Refresh(t, opts, progress, cts.Token, out _);
                        if (updated != null) return updated;
                    }
                    cts.Token.ThrowIfCancellationRequested();
                    return ScanEngine.Scan(opts, progress, cts.Token);
                }, cts.Token);
            }
            catch (OperationCanceledException) { }
            catch (ScanUnavailableException ex) { unavailable = ex.Message; }
            catch (ScanException ex) when (opts.Rescan != null) { unavailable = ex.Message; }   // (a folder that cannot be opened)
            catch (Exception ex) { App.WriteCrash("refresh saved scan", ex); }
            if (run != null)
            {
                string result = cts.IsCancellationRequested ? "Stopped" : unavailable != null ? "Unavailable" :
                    fresh == null ? "Failed" : fresh.MissingParts.Length > 0 ? "Partial" : "Completed";
                await run.FinishAsync(result, fresh != null ? ScanHistory.Summary(fresh) : unavailable ?? progress.Phase);
            }
            EndCheckFooter(progress);
            if (manualOptions == null) ShowToolActivity(GetView("home"), "home", null, operation: "saved-check");
            Mark("rescanned");
            // never replace the scan under a running operation (a delete in progress keeps its overlay up)
            while (HoldingResults && ReferenceEquals(AppState.I.Tree, t)) await Task.Delay(200);
            if (!ReferenceEquals(_quietCts, cts)) return;
            _quietCts = null;
            _quietTree = null;
            if (cts.IsCancellationRequested && !progress.KeepFinished) fresh = null;   // (else the drives that were done, with the rest as it was)
            _quietEnded = _quietStopped || !cts.IsCancellationRequested;
            _refreshing = false;
            _quietUpdate = false;
            if (scheduled && ReferenceEquals(fresh, t) && t.Version == versionBefore) t.ScannedAt = DateTime.Now;
            if (fresh != null && fresh.StoppedParts == null && t.Version == versionBefore) QueueScanHistory(fresh, progress.Live, t);
            if (manualOptions == null && fresh?.MissingParts.Length > 0 && t.MissingParts.Length == 0)
            {
                unavailable = string.Format(Words.Get("Could not check {0}."), string.Join(", ", fresh.MissingParts));
                fresh = null;   // completed locations have their own history; keep the complete group on screen
            }
            if (AppState.I.IsScanning || !ReferenceEquals(AppState.I.Tree, t))
            {
                if (!AppState.I.IsScanning && fresh?.IsSet == true && t.Version == versionBefore)
                {
                    AppState.I.Remember(fresh);
                    RememberScan(fresh, fileChange: manualOptions?.ChangedPaths != null);
                    if (_current == "home") (GetView("home") as HomeView)?.RefreshDriveCards();
                }
                UpdateStatus();                 // the user already started something else
                return;
            }
            if (fresh == null)
            {
                UpdateStatus();
                Toast(unavailable != null ? ScanException.Said(unavailable, Words.Get) + " " + string.Format(Words.Get("Showing your results from {0}."), age)
                    : _quietStopped ? string.Format(Words.Get("Refresh stopped. Showing the scan of {0} from {1}. Press F5 to try again."), t.RootPath, age)
                    : manualOptions != null ? string.Format(Words.Get("Could not refresh this scan. Showing your results from {0}."), age)
                    : string.Format(Words.Get("Showing the scan of {0} from {1}. Press F5 to refresh."), t.RootPath, age),
                    kind: unavailable != null || manualOptions != null && !_quietStopped ? NoteKind.Problem : NoteKind.Info);
                return;
            }
            if (t.Version != versionBefore)
            {
                // An action edited the shown tree while the drive was being checked.
                UpdateStatus();
                return;
            }
            if (ReferenceEquals(fresh, t))
            {
                t.FromCache = false;            // checked against Windows' record of changes just now
                UpdateStatus();
                RememberScan(t, mayWait: scheduled && BackgroundTasks.Often);   // keeps the position that was just checked
                Toast(string.Format(Words.Get("No changes in {0}, checked in {1}"), opts.Rescan ?? Words.Label(t.Target), Format.Duration(Took(t))), kind: NoteKind.Done);
                return;
            }
            fresh.FromCache = false;
            PutInPlace(t, fresh, fileChange: manualOptions?.ChangedPaths != null, mayWait: scheduled && BackgroundTasks.Often);
            if (fresh.StoppedParts != null)
            {
                Toast(StoppedNote(fresh));
                return;
            }
            if (opts.ChangedPaths != null && opts.Rescan == null) return;   // after a tool, which already said what it did
            Toast(manualOptions != null
                ? string.Format(Words.Get(fresh.IsSet || fresh.LastRefreshElapsed.HasValue ? "{0} refreshed in {1}" : "{0} refreshed in {1} (full scan)"),
                    opts.Rescan != null && (fresh.IsSet || fresh.LastRefreshElapsed.HasValue) ? opts.Rescan : Words.Label(fresh.Target), Format.Duration(Took(fresh))) + MissingNote(fresh)
                : fresh.IsSet
                ? string.Format(Words.Get("Scanned again in {0}"), Format.Duration(fresh.Elapsed)) + MissingNote(fresh)
                : !fresh.LastRefreshElapsed.HasValue && fastScan && (fresh.FastScanFailed || Format.ScanName(fresh.ScanMethod) == "Fast scan")
                ? (fresh.FastScanFailed
                    ? string.Format(Words.Get("Updated in {0} using a standard scan. Fast scan could not read this drive."), Format.Duration(fresh.Elapsed))
                    : string.Format(Words.Get("Updated with Fast scan in {0}"), Format.Duration(fresh.Elapsed)))
                : RefreshedNote(fresh), kind: fresh.MissingParts.Length > 0 ? NoteKind.Problem : NoteKind.Done);
        }

        /// <summary>A newer scan of what is on screen, at the same place in it.</summary>
        void PutInPlace(FileTree t, FileTree fresh, bool fileChange = false, bool mayWait = false)
        {
            string folder = AppState.I.Folder >= 0 && AppState.I.Folder < t.Count ? t.GetPath(AppState.I.Folder) : null;
            string selected = AppState.I.Selected >= 0 && AppState.I.Selected < t.Count ? t.GetPath(AppState.I.Selected) : null;
            var metric = Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk;
            if (fresh.Metric != metric) fresh.SortChildren(metric);
            AppState.I.SetTree(fresh, folder, selected);
            Mark("fresh set");

            (GetView(_current) as IActivatable)?.Activated();
            RememberScan(fresh, fileChange: fileChange, mayWait: mayWait);
            (GetView("home") as HomeView)?.Refresh();
            TidyUpLater();
        }

        /// <summary>
        /// The schedule scanned a drive of what is on screen, or the drive around it, while this one stayed as it was: what it found
        /// is taken from the saved scan, so that Disk changes has it too.  Nothing is read from the drives.
        /// </summary>
        /// <returns>Null: something else is at work with the scan, which can bring it up to date itself.</returns>
        internal async Task<bool?> TakeNewerScans(FileTree t)
        {
            bool Free() => !IsClosed && !IsBusy && !Settings.Disabled && ReferenceEquals(AppState.I.Tree, t);
            if (!Free()) return null;
            SaveNow();
            if (_saving is { IsCompleted: false } saving) await saving;
            int version = t.Version;
            FileTree fresh = null;
            try { fresh = await Task.Run(() => ScanEngine.FromNewerScans(t)); }
            catch (Exception ex) { App.WriteCrash("take newer scans", ex); }
            if (!Free() || t.Version != version) return null;
            if (fresh == null) return false;
            PutInPlace(t, fresh);
            return true;
        }

        /// <summary>A scan was made and recorded that is not the one on screen.</summary>
        internal void RecordedElsewhere(string target)
        {
            if (!IsClosed && _views.TryGetValue("changes", out var view)) ((GrowthView)view).HistorySaved(target, _current == "changes");
        }

        Task _openingSaved;
        readonly HashSet<string> _unsaved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folders no saved scan has

        /// <summary>Whether a scan is held that has this folder: a saved one is opened for it, once, and stays for the other pages too.</summary>
        internal async Task<bool> HoldSaved(string folder)
        {
            for (; ; await _openingSaved)
                if (PlaceFinder.Held(folder).Tree != null) return true;
                else if (_openingSaved == null) break;
            // (the one that is opened with the window tells when it is there)
            if (Settings.Disabled || !Settings.Current.ReopenLastScan || StartupPreload.IsPending || IsClosed || !_unsaved.Add(folder)) return false;
            var metric = Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk;
            int days = Settings.Current.RecentDays;
            var opened = new TaskCompletionSource<bool>();
            _openingSaved = opened.Task;
            try
            {
                var tree = await Task.Run(() => ScanCache.LoadCovering(folder, metric, days));
                if (tree == null || IsClosed) return false;
                _unsaved.Clear();
                tree = IgnoredPaths.Current.Apply(tree);
                RememberToolScan(tree, save: false);
                tree.TrimWorkingSet();
                return PlaceFinder.Held(folder).Tree != null;
            }
            finally
            {
                // (in this order: another panel that waits for it must find the scan held and nothing to wait for, or it asks for ever)
                _openingSaved = null;
                opened.SetResult(true);
            }
        }

        internal void RememberToolScan(FileTree tree, bool save)
        {
            var trees = AppState.I.Trees;
            // A folder scan must not evict a scan of its entire drive.
            if (trees.TryGetValue(tree.Target, out var previous) &&
                (previous.ScannedAt > tree.ScannedAt || tree.MissingParts.Length > 0 && previous.MissingParts.Length == 0)) return;
            if (save && tree.StoppedParts == null) QueueScanHistory(tree);
            trees[tree.Target] = tree;
            if (save) RememberScan(tree, trackOpen: false);
        }

        /// <param name="mayWait">It is written when the window closes, or after some hours (<see cref="ScanCache.SaveOrWait"/>).</param>
        void RememberScan(FileTree tree, bool trackOpen = true, bool fileChange = false, bool mayWait = false)
        {
            if (Settings.Disabled || !Settings.Current.ReopenLastScan) return;
            if (trackOpen)
            {
                _savedTree = new WeakReference<FileTree>(tree);
                _savedVersion = tree.Version;
            }
            // one save at a time, in the order they were asked for
            var before = _saving;
            // The history first: it may compare the new scan with the one that is still saved. On large drives this also
            // finishes its walk before the cache builds its name table, and leaves the history writer's buffers free.
            lock (_historyLock) before = before == null ? _historyWrites : Task.WhenAll(before, _historyWrites);
            // Consecutive file operations replace the same reopenable scan. Drop an older
            // request only while it is waiting. History still records each change.
            var save = new ScanSave(tree, mayWait);
            if (trackOpen) _openSave = save;
            if (fileChange) _pendingEdit?.Supersede(tree.Target);
            SaveNow();
            _pendingEdit = fileChange ? save : null;
            before ??= Task.CompletedTask;
            _saving = (fileChange ? Task.WhenAll(before, HoldSave()) : before).ContinueWith(save.Write, TaskScheduler.Default);
        }

        /// <summary>One file deleted, then the next: the whole scan is written again once they pause, not for each of them.</summary>
        static readonly TimeSpan BetweenChanges = TimeSpan.FromSeconds(4);

        Task HoldSave()
        {
            var held = _heldSave = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task.Delay(BetweenChanges).ContinueWith(_ => held.TrySetResult(true), TaskScheduler.Default);
            return held.Task;
        }

        /// <summary>A save that waits for more changes is written now: something needs it, or comes after it.</summary>
        void SaveNow()
        {
            _heldSave?.TrySetResult(true);
            _heldSave = null;
        }

        /// <summary>The saved scans are being deleted: one that waits is not written after that.</summary>
        internal void DropHeldSave()
        {
            _pendingEdit?.Drop();
            SaveNow();
        }

        Task _saving;
        ScanSave _pendingEdit, _openSave;   // (the second: the last one of the scan on screen)
        TaskCompletionSource<bool> _heldSave;

        sealed class ScanSave
        {
            FileTree _tree;
            readonly bool _mayWait;

            internal ScanSave(FileTree tree, bool mayWait) => (_tree, _mayWait) = (tree, mayWait);

            internal void Supersede(string target)
            {
                if (string.Equals(Volatile.Read(ref _tree)?.Target, target, StringComparison.OrdinalIgnoreCase)) Drop();
            }

            internal void Drop() => Interlocked.Exchange(ref _tree, null);

            internal void Write(Task previous)
            {
                if (Interlocked.Exchange(ref _tree, null) is not { } tree) return;
                Skipped = AppData.WritesHeld;
                if (!_mayWait) ScanCache.TrySave(tree);
                else if (ScanCache.SaveOrWait(tree)) Skipped = true;
            }

            /// <summary>Nothing was written, as Recover looks for deleted files or it can wait: it is done when the window closes.</summary>
            internal volatile bool Skipped;
        }

        bool OpenScanNeedsSave(FileTree tree)
        {
            if (tree == null || !Settings.Current.ReopenLastScan) return false;
            if (_openSave?.Skipped != true && _savedTree != null && _savedTree.TryGetTarget(out var saved) && ReferenceEquals(tree, saved) && tree.Version == _savedVersion) return false;
            return !AppState.I.Trees.TryGetValue(tree.Target, out var newer) || newer.MissingParts.Length != 0 || newer.ScannedAt <= tree.ScannedAt;
        }

        /// <summary>On exit, save in-session changes (deletions) so the reopened scan matches the disk.</summary>
        void SaveScanOnExit()
        {
            // A save that is still being written is finished first: the program must not end in the middle of it.
            // (or the one made as the window was closed to the notification area)
            SaveNow();
            foreach (var saving in new[] { _saving, _hiddenSave })
            {
                if (saving is { IsCompleted: false }) Hide();   // the window goes at once; only the process lingers
                try { saving?.Wait(15000); } catch { }
            }
            var t = AppState.I.Tree;
            if (Settings.Disabled || AppState.I.IsScanning || !OpenScanNeedsSave(t)) return;
            Hide();
            ScanCache.TrySave(t);
        }
    }
}
