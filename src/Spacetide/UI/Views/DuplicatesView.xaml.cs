using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The Duplicates page: the sets of equal files a search found, each with its copies, which of them are marked, and what
    /// taking the marked ones away gives back to each drive.  Here: where it looks, and the search.
    /// </summary>
    public partial class DuplicatesView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable, IHoldsWork
    {
        readonly MainWindow _main;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        string _target;
        FileTree _searchTree;   // the scan the shown sets were found in: their entry numbers are of it
        List<DuplicateGroup> _groups = new List<DuplicateGroup>();
        CancellationTokenSource _cts;
        WorkPause _pause;
        DupProgress _progress;
        ScanProgress _scanProgress;
        string _searchLocations;
        string _scanSourceNote, _unread;   // which list was used; how many files could not be read
        LiveResults _live;
        readonly SizePicker _size = new SizePicker(minimumOnly: true);
        readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        /// <summary>What the sets shown were searched with: another choice since then asks for another search.</summary>
        (string Target, long Least, bool Skip) _searched;
        TimeSpan _took;
        bool _stoppedEarly;
        /// <summary>What the page says in place of the list.</summary>
        (string Title, string Text) _notice;
        /// <summary>Why the sets shown are no longer all there is, when that is not to be seen from the choices.</summary>
        string _stale;

        /// <summary>The marks on the sets shown, and their sums.</summary>
        internal CopyMarks Marks { get; private set; } = new CopyMarks(null, new List<DuplicateGroup>());

        public PageBar Bar { get; }

        public DuplicatesView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            RowOnChart.Follow(Results, row => row is DupRow copy && _place >= 0 ? NodeOnMap(copy.Group, copy.File) : -1, Map.Point);
            DriveLabel.Follow(this, (root, label) =>
            {
                if (!_volumes.TryGetValue(root, out var volume)) return;
                volume.Label = label;
                ShowFigures();
            });
            Bar = new PageBar { Start = PlaceRow, Top = ResultHeader, Undo = () => _done?.Undo };
            BoxAnswers();
            ScopeButton.UseInHeader();
            ScopeButton.SetTarget(null);
            Unseen.Children.Add(_size);   // (in the page, its window for another size knows whose it is)
            _size.Saved = Settings.Current.DuplicatesLeast;
            _size.Changed += (s, e) =>
            {
                Settings.Current.DuplicatesLeast = _size.Saved;
                Settings.Current.Save();
                ShowState();
            };
            SkipSystem.Click += (s, e) => ShowState();
            _columns = new GridColumns(Results, "dupes")
                .Marks(MarkColumn).Add(PathColumn, "path", min: 190).Add(ReclaimableColumn, "reclaimable", min: 86, longest: GridColumns.LongSize).Add(EachColumn, "each", min: 86, longest: GridColumns.LongSize)
                .Add(ModifiedColumn, "modified", min: 96, max: 212, texts: ExploreView.LongestChanges).Add(CopiesColumn, "copies", min: 62).Add(StatusColumn, "status", min: 110).Fill(PathColumn, StatusColumn).GiveWay(EachColumn, ModifiedColumn).BarsTo(ReclaimableColumn);
            ButtonMenu.Under(ColumnsButton, () => (OnFolders ? _folderList.Columns : _columns).Menu());
            ButtonMenu.Under(ShowOptions, SearchMenu);
            ButtonMenu.Under(SelectTools, MarkMenu);
            _sort = new HeaderSort(Results, (key, descending) =>
            {
                if (_cts == null && _groups.Count > 0) ListSets();
            }).Column(PathColumn, "path", descendingFirst: false)
                .Column(ReclaimableColumn, "reclaimable", descendingFirst: true)
                .Column(EachColumn, "each", descendingFirst: true)
                .Column(ModifiedColumn, "modified", descendingFirst: true)
                .Column(CopiesColumn, "copies", descendingFirst: true)
                .Column(StatusColumn, "status", descendingFirst: true);
            _sort.Set("reclaimable", true);
            _columns.Choose(_sort, PathColumn, column => column != CopiesColumn);
            foreach (var column in new[] { PathColumn, ReclaimableColumn, EachColumn, CopiesColumn })
                ((INotifyPropertyChanged)column).PropertyChanged += (s, e) => { if (e.PropertyName == nameof(GridViewColumn.ActualWidth)) RoomForPaths(); };
            ((GridView)Results.View).Columns.CollectionChanged += (s, e) => RoomForPaths();
            foreach (var figure in new[] { _first, _second, _third }) Figures.Children.Add(figure);
            Results.PicksChanged += PicksChanged;
            FilterBox.LeadsTo(Results, () => _filtering.Working);
            Main.PreviewKeyDown += Files_KeyDown;   // (Space is the list's own key once it gets there)
            PathCopy.Keys(Results, PickedPaths, files: true);
            Results.FilesDragged = () => FileDrag.Start(Results, PickedPaths().ToList(), 0);
            SetUpMap();
            _timer.Tick += (s, e) => UpdateProgress();
            SizeChanged += (s, e) => FitNote();
            ClearResults();
        }

        /// <summary>The scan was replaced (rescan or refresh): keep looking at the same folder, found again by path.
        /// Results stay usable because files are always addressed by path, never by their position in a scan.</summary>
        public bool HoldsWork => _groups.Count > 0 || _done != null;

        public void Detach()
        {
            _main.ShowToolActivity(this, "dupes", null);
            _cts?.Cancel();
            _columns.Detach();
            _folding?.Cancel();
            StopReading();
            _folderList?.Detach();
            _compare?.Detach();
            FolderKinds.Ready -= KindsReady;
        }

        public void Activated()
        {
            _ = ReadAgain(asked: false);
            if (_format == Settings.Current.Written) return;
            _format = Settings.Current.Written;
            _columns.ContentChanged();
            _folderList?.UnitsChanged();
            _compare?.UnitsChanged();
            if (_cts == null && _groups.Count > 0) ShowResults();   // (a search writes them anew at its end)
        }

        (int, FileDateStyle) _format = Settings.Current.Written;

        public void SetFolder(int node, bool add = false)
        {
            var t = AppState.I.Tree;
            if (t == null || node < 0 || add && Searching) return;
            string target = node == t.Root && t.IsSet ? t.Target : t.GetPath(t.IsDir(node) ? node : t.Parent[node]);
            SetLocations(add ? ScanSet.Canonical(ScanSet.Parts(_target).Concat(ScanSet.Parts(target))) : target);
        }

        /// <summary>Where to look.  The sets found elsewhere stay until the next search: they are still true, and may be marked.</summary>
        internal void SetLocations(string target)
        {
            if (string.Equals(_target, target, StringComparison.OrdinalIgnoreCase) && _target != null) return;
            _cts?.Cancel();
            CloseCompare();
            _target = target;
            ScopeButton.SetTarget(target);
            string[] parts = ScanSet.Parts(target);
            if (parts.Length == 2 || parts.Length == 3)
                ScopeButton.SetSummary(string.Format(Words.Get(parts.Length == 2 ? "{0} and {1}" : "{0}, {1} and {2}"), parts), ScopeButton.ToolTip as string);
            if (_cts != null || _groups.Count == 0) ClearResults();
            else ShowState();
        }

        internal void ExclusionsChanged(IgnoredPaths previous)
        {
            var rules = IgnoredPaths.Current;
            if (_cts != null)
            {
                var roots = ScanSet.Parts(_target);
                if (!rules.Paths.Any(p => !previous.Hides(p) &&
                    roots.Any(root => ScanSet.Contains(root, p) || ScanSet.Contains(p, root)))) return;
                _cts.Cancel();
                ClearResults(Words.Get("Ignore list changed"), Words.Get("Choose Find duplicates to search again with the new exclusions."));
                return;
            }
            if (_groups.Count == 0) return;
            BeforeChangingSets();
            foreach (var group in _groups) group.Files.RemoveAll(file => rules.Hides(file.Path));
            ForgetFolders();
            KeepSets();
        }

        /// <summary>Lists what is left after copies went: a set of one copy is none.</summary>
        void KeepSets()
        {
            _groups.RemoveAll(group => group.Files.Count < 2);
            Marks = new CopyMarks(_searchTree, _groups);
            if (_groups.Count == 0) ClearResults();
            else ShowResults();
        }

        void ClearResults(string title = null, string text = null)
        {
            _groups = new List<DuplicateGroup>();
            _found = _groups;
            ForgetFolders();
            Marks = new CopyMarks(null, _groups);
            _live = null;
            _searchTree = null;
            _later.Clear();
            _offList.Clear();
            _searched = default;
            _stoppedEarly = false;
            _took = TimeSpan.Zero;
            _scanSourceNote = _unread = null;
            _notice = (title, text);
            _done = null;
            _stale = null;
            DoneHost.Content = OtherStrip.Content = null;
            ClearRows();
            FoundPlaces(null);
            ShowState();
        }

        async void ChangeScope_Click(object sender, RoutedEventArgs e)
        {
            await ChooseLocations();
        }

        async Task<bool> ChooseLocations()
        {
            string target = await ScanSetDialog.AskAsync(Window.GetWindow(this), _target, LocationUse.Compare);
            if (target == null) return false;
            SetLocations(target);
            return true;
        }

        async void Find_Click(object sender, RoutedEventArgs e)
        {
            if (_cts != null) return;
            if ((!string.IsNullOrEmpty(_target) || await ChooseLocations()) && MarksMayGo()) _ = Search();
        }

        /// <summary>A new search starts without marks: asked first where there are some, however it is started.</summary>
        bool MarksMayGo() => Marks.Marked == 0 || Dialogs.Confirm(Window.GetWindow(this), Words.Get("Search again?"),
            string.Format(Words.Get(Marks.Marked == 1 ? "{0} copy is marked. A new search starts without marks. No files change." : "{0} copies are marked. A new search starts without marks. No files change."), Marks.Marked.ToString("N0")),
            Words.Get("Search again"));

        // ---- Refresh and F5: the same search again

        public bool CanRefresh => NoRefresh() == null;
        public string RefreshTip => NoRefresh() ?? Words.Get(Comparing ? "Compare both folders again" : "Search again for duplicates in the same locations") + " (F5)";

        string NoRefresh() => _cts != null ? Words.Get("A search is running.") : Comparing ? _reading != null || _checking ? Words.Get("Comparing folders…") : null
            : _searched.Target == null || !FindBtn.IsEnabled ? Words.Get("Nothing was searched yet. Choose Find duplicates.") : null;

        public void Refresh()
        {
            if (!CanRefresh) return;
            if (Comparing) _ = ReadAgain(asked: true);
            else if (MarksMayGo()) _ = Search(again: true);
        }

        /// <summary>The strip while the search waits for its turn: that word alone, and nothing moves.</summary>
        void ShowQueued()
        {
            StageText.Text = Words.Get("Queued");
            ResultSummary.Text = "";
            SearchingIn.Text = TimeLeft.Text = "";
            SearchDetail.Visibility = Visibility.Collapsed;
            _searchEstimate.Reset();
            Loading.SetHeld(Progress, false);
            (Progress.IsIndeterminate, Progress.Value) = (false, 0);
            ShowPercent("");
        }

        internal void DefaultAction()
        {
            if (_folderList?.IsKeyboardFocusWithin == true && _folderList.Match != null) OpenCompare();
            else if (_cts == null && FindBtn.IsEnabled && !Comparing && !Results.IsKeyboardFocusWithin) Find_Click(null, null);   // (a new search would lose the marks)
        }

        void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (_pause == null || _cts?.IsCancellationRequested != false) return;
            _pause.Set(!_pause.Paused);
            UpdateProgress();
        }

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>Used by the smoke test (--render-all).</summary>
        public Task RunSearchForTest()
        {
            _size.SetPresetForTest(100 * SizePicker.Kilobyte);
            SkipSystem.IsChecked = false;
            return Search();
        }

        internal Task RecycleForTest() => Remove(hardLink: false);

        internal Func<CancellationToken, Task> WaitForTest;
#endif

        /// <param name="again">The folders are read again too, whatever the option about scans says: they may have changed since.</param>
        async Task Search(bool again = false)
        {
            if (_cts != null || string.IsNullOrEmpty(_target)) return;
            if (!_size.TryRange(out long min, out _))
            {
                Dialogs.Info(Window.GetWindow(this), Words.Get("Check the custom size"), Words.Get("Enter a number of zero or more, such as 1.5. The size must be below 8 EB."));
                return;
            }
            _searched = (_target, min, SkipSystem.IsChecked == true);
            using var history = new ScanHistory.BackgroundRun("Duplicate search", _target);
            _searchError = null;
            var result = await SearchLocations(_target, min, again);
            await history.FinishAsync(result.Status, result.Detail);
            // (said when its turn is over: what waits behind the search does not wait for the answer)
            if (_searchError != null && !_main.IsClosed) Dialogs.Error(Window.GetWindow(this), Words.Get("Duplicate search failed"), _searchError);
        }

        string _searchError;

        async Task<(string Status, string Detail)> SearchLocations(string target, long min, bool again)
        {
            string[] paths = ScanSet.Parts(target).Where(path => !IgnoredPaths.Current.Hides(path)).ToArray();
            if (paths.Length == 0)
            {
                _main.Toast(Words.Get(IgnoredPaths.Reason), kind: NoteKind.Problem);
                return ("Stopped", IgnoredPaths.Reason);
            }
            target = string.Join("|", paths);
            var scan = Settings.Current.ScanOptionsFor(target);
            bool useSaved = Settings.Current.ReopenLastScan;
            scan.UseSavedDriveIndex = useSaved;
            scan.HistoryName = "Index locations for duplicates";
            bool useExisting = UseExistingScan.IsChecked == true && !again;
            bool skip = SkipSystem.IsChecked == true, driveReads = Settings.Current.DuplicatesFromDrive;
            _cts = new CancellationTokenSource();
            var pause = _pause = new WorkPause();
            _progress = new DupProgress();
            var token = _cts.Token;
            var progress = _progress;
            using var button = new RunningButton(StopBtn, _cts, Words.Get("Stop"), StopSearchNow);
            var live = _live = new LiveResults();
            _groups = new List<DuplicateGroup>();
            ForgetFolders();
            Marks = new CopyMarks(null, _groups);
            _searchTree = null;
            _later.Clear();
            _offList.Clear();
            _scanSourceNote = _unread = null;
            _took = TimeSpan.Zero;
            _done = null;
            _stale = null;
            DoneHost.Content = OtherStrip.Content = null;
            FoundPlaces(null);
            ShowLive(live.Rows);
            _searchLocations = ScanSet.Describe(target);
            _scanProgress = new ScanProgress { Pause = pause };   // the locations read first pause with the search
            var scanProgress = _scanProgress;
            progress.Stage = "Checking installed app folders";   // (in English: it is compared, and put into words where it shows)
            using var turn = _main.ScheduleWork("dupes", string.Format(Words.Get("Find duplicates in {0}"), _searchLocations), token);
            ShowState();
            SearchDetail.Visibility = Visibility.Visible;
            bool waited = turn.Waiting;
            if (waited) ShowQueued();
            var sw = _clock = new System.Diagnostics.Stopwatch();
            FileTree newIndex = null;
            int version = 0;
            try
            {
                if (!await turn.Ready) throw new OperationCanceledException();
                token.ThrowIfCancellationRequested();
                if (waited) ShowState();
                sw.Start();
                _timer.Start();
                UpdateProgress();
#if TESTS
                var appsLoading = WaitForTest?.Invoke(token) ?? AppState.I.AppsLoading;
#else
                var appsLoading = AppState.I.AppsLoading;
#endif
                if (appsLoading != null && !appsLoading.IsCompleted)
                {
                    var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using (token.Register(() => stopped.TrySetResult(true)))
                        await Task.WhenAny(appsLoading, stopped.Task);
                }
                token.ThrowIfCancellationRequested();
                if (appsLoading != null) await appsLoading;
                var programFolders = AppState.I.Apps.All.SelectMany(a => new[] { a.DiskFolder, a.Folder }).Where(p => !string.IsNullOrEmpty(p))
                    .ToArray();
                // A saved tree is a dated list. The regular search checks the drive for current files.
                progress.Stage = "Checking existing scans";
                var index = useExisting ? await ToolFileSource.OpenIndex(scan, null, useSaved, token)
                    : new ToolFileSource.Index { Missing = target };
                token.ThrowIfCancellationRequested();
                if (index.Tree == null)
                {
                    progress.Stage = "Reading the selected locations";
                    scan.Path = index.Missing;
                    newIndex = await Task.Run(() =>
                    {
                        if (ScanSet.IsSet(scan.Path)) scanProgress.Live = new LiveScan(scan.Path, trackFolders: false);
                        try { return index.Scan(target, scan, scanProgress, token); }
                        finally { scanProgress.Live = null; }
                    }, token);
                    token.ThrowIfCancellationRequested();
                }
                var tree = index.Tree;
                var scopes = paths.Select(tree.FindByPath).ToArray();
                var missing = paths.Where((_, i) => scopes[i] < 0 || !tree.IsDir(scopes[i]) || !tree.IsAlive(scopes[i])).ToArray();
                if (missing.Length > 0) throw new IOException(Words.Get("Could not read these locations:") + "\n" + string.Join("\n", missing));
                if (tree != newIndex) _scanSourceNote = index.DateLabel;
                if (newIndex != null || tree.FromCache) _main.RememberToolScan(newIndex ?? tree, save: false);
                _searchTree = tree;
                Marks = new CopyMarks(tree, _groups);
                FoundPlaces(tree, paths, scopes);
                version = tree.Version;
                var all = await Task.Run(() => WorkPause.Run(pause, () =>
                {
                    if (tree != newIndex)
                        foreach (string path in paths)
                        {
                            token.ThrowIfCancellationRequested();
                            if (!Directory.Exists(Core.Organize.Organizer.Long(path))) throw ScanUnavailableException.ForPath(path);
                        }
                    var volumes = paths.GroupBy(VolumeInfo.GetVolumeRoot, StringComparer.OrdinalIgnoreCase).Select(g => VolumeInfo.ForPath(g.First()));
                    var opt = DupOptions.For(volumes, min, skip);
                    opt.ReadFromDrive = driveReads;
                    var safety = new DuplicateSafety(programFolders.Concat(DuplicateFinder.SystemFolders()));
                    bool firstMatch = true;
                    opt.MatchFound = (first, copy, newSet) =>
                    {
                        live.Found(first, copy, newSet, safety, tree);
                        if (!firstMatch) return;
                        firstMatch = false;
                        // Paint the first pair promptly even if hundreds more have arrived before this callback.
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (_live == live) UpdateProgress(firstPair: true); }));
                    };
                    return DuplicateFinder.Find(tree, scopes, opt, progress, token);
                }), token);
                if (version != tree.Version) return ScanChanged();
                if (_live == live)
                {
                    _groups = all;
                    Finished(stopped: false);
                }
                string found = $"{all.Sum(g => g.Files.Count):N0} files, {Format.Bytes(all.Sum(g => g.Wasted))} in extra copies";
                return ("Completed", (all.Count == 0 ? "No duplicates found" : all.Count == 1 ? "1 set containing " + found : $"{all.Count:N0} sets containing " + found) +
                    $". {progress.Done - progress.Unread:N0} of {progress.Candidates:N0} files checked" +
                    (progress.Unread == 0 ? "" : progress.Unread == 1 ? ". 1 file could not be read" : $". {progress.Unread:N0} files could not be read") + (_scanSourceNote == null ? "" : ". " + _scanSourceNote));
            }
            catch (OperationCanceledException)
            {
                if (_live == live && _searchTree != null && _searchTree.Version != version) return ScanChanged();
                if (_live == live)
                {
                    live.Drain(this, finishing: true);
                    Finished(stopped: true);
                }
                return ("Stopped", (progress.Stage.Length > 0 ? progress.Stage + ". " : "") + $"{progress.Done:N0} of {progress.Candidates:N0} files checked");
            }
            catch (Exception ex)
            {
                if (_live == live)
                {
                    live.Drain(this, finishing: true);
                    if (_groups.Count > 0) Finished(stopped: true);
                    else ClearResults(Words.Get("Search interrupted"), Words.Get("Press Find duplicates to try again."));
                    _searchError = CopyStatus.Reason(ex.Message);
                }
                return ("Failed", ex.Message);
            }
            finally
            {
                if (newIndex != null && !_main.IsClosed) _main.RememberToolScan(newIndex, save: true);
                _timer.Stop();
                _cts.Dispose();
                _cts = null;
                _pause = null;
                _live = null;
                _progress = null;
                _scanProgress = null;
                LocationDetails.Show(null);
                _main.ShowToolActivity(this, "dupes", null);
                ShowState();
            }

            (string Status, string Detail) ScanChanged()
            {
                const string message = "The scan changed while finding duplicates. Start the search again.";
                if (_live == live) ClearResults(Words.Get("Scan changed"), Words.Get(message));
                return ("Interrupted", message);
            }

            void Finished(bool stopped)
            {
                Marks = new CopyMarks(_searchTree, _groups);
                live.KeepMarks(_groups, Marks);
                _found = _groups.ToList();
                _took = pause.Without(sw.Elapsed);
                _unread = progress.Unread == 0 ? null : Copies(progress.Unread, "1 file could not be read", "{0} files could not be read");
                _stoppedEarly = stopped;
                if (!stopped) LastFound.Note(LastFound.Copies, Marks.Bytes);
                ShowResults();
            }
        }

        System.Diagnostics.Stopwatch _clock;

        void StopSearchNow()
        {
            _cts?.Cancel();
            if (_timer.IsEnabled) UpdateProgress();
            else StageText.Text = Words.Get("Stopping search…");
        }

        readonly ProgressEstimate _searchEstimate = new ProgressEstimate();

        void UpdateProgress(bool firstPair = false)
        {
            var p = _progress;
            if (p == null) return;
            string stage = p.Stage;
            var file = p.CurrentFile;
            bool scanning = stage == "Reading the selected locations";
            string shown = Words.Get(stage);
            string doing = file == null ? shown : shown + " (" + Format.Bytes(file.Size) + ")";
            if (scanning && _scanProgress.Live == null && _scanProgress.Phase != "Starting")
                doing += ", " + ScanProgress.Said(_scanProgress.Phase, Words.Get);
            bool stopping = _cts.IsCancellationRequested, paused = _pause?.Paused == true;
            StageText.Text = stopping ? Words.Get("Stopping search…") : paused ? string.Format(Words.Get("Paused. {0}"), doing) : doing;
            SearchingIn.Text = string.Format(Words.Get("Finding duplicates in {0}"), _searchLocations) + (scanning || _scanSourceNote == null ? "" : ", " + _scanSourceNote);
            SoFar.Show(_pause.Without(_clock.Elapsed));
            SearchDetail.Visibility = Visibility.Visible;
            ToolList.ShowPause(PauseBtn, paused);
            PauseBtn.IsEnabled = !stopping;
            long candidates = Interlocked.Read(ref p.Candidates);
            double fraction = scanning ? _scanProgress.Fraction : p.Fraction;
            Progress.IsIndeterminate = scanning ? fraction < 0 : candidates == 0;
            Progress.Value = Math.Max(0, Math.Min(1, fraction));
            ShowPercent(Progress.IsIndeterminate ? "" : Format.Done(Progress.Value));
            bool held = paused || stopping;
            Loading.SetHeld(Progress, held);
            if (paused) Progress.SetResourceReference(ForegroundProperty, "Warning");
            else Progress.ClearValue(ForegroundProperty);
            string time = _searchEstimate.Update(Progress.IsIndeterminate ? -1 : fraction, held, scanning ? _scanProgress.Phase : stage);
            TimeLeft.Text = time.Length == 0 ? "" : string.Format(Words.Get("{0} in this step"), time);
            LocationDetails.Show(scanning ? _scanProgress.Live : null);
            string path = scanning ? _scanProgress.CurrentPath : stage == "Grouping files by size" ? p.GroupingPath : file?.Path;
            SearchPath.Path = path ?? "";
            ProgressText.Text = scanning ? string.Format(Words.Get("{0} files listed"), Interlocked.Read(ref _scanProgress.Files).ToString("N0"))
                : candidates > 0 ? string.Format(Words.Get("{0} sampled, {1} of {2} files checked, {3} read"), Interlocked.Read(ref p.Sampled).ToString("N0"),
                    Interlocked.Read(ref p.Done).ToString("N0"), candidates.ToString("N0"), Format.Bytes(Interlocked.Read(ref p.BytesHashed)))
                : "";
            ProgressText.Visibility = ProgressText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _main.ShowToolActivity(this, "dupes", shown, StopSearchNow, stopping, fraction: Progress.IsIndeterminate ? -1 : Progress.Value,
                pause: _pause, done: ProgressText.Text, now: path, time: time);
            if (!stopping) _live?.Drain(this, limit: firstPair ? 1 : 256);
        }

        void ShowPercent(string text)
        {
            ProgressPercent.Text = text;
            ProgressPercent.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // (what follows it starts at the edge then)
        }
    }
}
