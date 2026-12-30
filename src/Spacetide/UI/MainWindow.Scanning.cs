using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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
    // The main window: scanning, refreshing, and the overlays shown meanwhile.
    public partial class MainWindow
    {
        // ------------------------------------------------------------------ scanning

        /// <summary>Rescans what is currently shown and returns to the same folder and selection.</summary>
        bool _refreshing;
        bool _choosingRefresh;
        TaskCompletionSource<bool> _foregroundFinished;
        string _lastRefresh = "";

        /// <summary>True while a scan, refresh or modal operation is using the current results.</summary>
        public bool IsBusy => _refreshing || AppState.I.IsScanning || HoldingResults;

        /// <summary>
        /// Brings the scan up to date.  When Windows' change journal still covers everything since the scan, only the
        /// folders that changed are listed again (typically well under a second); otherwise - or with
        /// <paramref name="full"/> - the whole root is scanned again.  Returns to the same folder and selection.
        /// </summary>
        public async void Rescan(bool full = false) => await RescanAsync(full, interactive: true);

        readonly HashSet<string> _changedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _changedTrees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool _anyChanged, _takingChanges;
        TaskCompletionSource<bool> _changesApplied;
        internal Task PendingFileChanges => _takingChanges
            ? (_changesApplied ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)).Task
            : Task.CompletedTask;
        DateTime _changedSince;

        /// <summary>After a tool changed files: the scan on screen, the others that are held and then the lists of the tools are
        /// brought up to date behind the page. Given the paths it changed, a scan of several locations checks only those affected.
        /// The others keep what the last check found. A check started here says nothing when it goes
        /// well: the tool already said what it did.</summary>
        internal async void RefreshAfterFileChanges(IEnumerable<string> changed = null, IEnumerable<string> changedTrees = null)
        {
            var paths = changed?.Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (paths?.Count == 0) return;
            if (!_anyChanged && _changedFiles.Count == 0) _changedSince = DateTime.Now;
            if (paths == null) _anyChanged = true;
            else _changedFiles.UnionWith(paths);
            if (changedTrees != null) _changedTrees.UnionWith(changedTrees);
            // (the panels read the disk, not a scan: they need not wait for one that is running)
            if (paths != null && _views.TryGetValue("commander", out var panels)) ((Views.CommanderView)panels).FilesChanged(paths);
            // one check after another: what another tool does while one runs is taken in by the next, and never lost
            if (_takingChanges) return;
            _takingChanges = true;
            try
            {
                while (!IsClosed && (_anyChanged || _changedFiles.Count > 0))
                {
                    if (_foregroundFinished != null) await _foregroundFinished.Task;
                    if (_quietUpdate) await _quietFinished;
                    if (AppState.I.IsScanning || _refreshing || _choosingRefresh) { await Task.Delay(200); continue; }
                    var these = _anyChanged ? null : _changedFiles.ToArray();   // (without the paths, every drive of a scan is checked, as one it changed)
                    var recursive = _changedTrees.Count == 0 ? null : _changedTrees.ToArray();
                    _changedTrees.Clear();
                    var listings = these == null ? null : new DirectoryScanner.FolderListings(recursive);
                    var since = _changedSince;
                    _anyChanged = false;
                    _changedFiles.Clear();
                    if (_views.TryGetValue("dupes", out var dupes)) ((Views.DuplicatesView)dupes).FilesChanged(these);
                    var current = AppState.I.Tree;
                    if (current != null && Concerns(current, these))
                    {
                        int version = current.Version;
                        await RescanAsync(changed: these, listings: listings);
                        // An in-place removal can supersede a snapshot while the changed folders are being read.
                        if (these != null && current == AppState.I.Tree && version != current.Version)
                        {
                            _changedFiles.UnionWith(these);
                            if (recursive != null) _changedTrees.UnionWith(recursive);
                        }
                    }
                    await RefreshHeld(these, listings);
                    if (these != null && !IsClosed) AppState.I.TellChanged(these, since);
                }
            }
            finally
            {
                _takingChanges = false;
                _changesApplied?.TrySetResult(true);
                _changesApplied = null;
            }
        }

        /// <summary>A scan a page shows is asked to take in what changed on the disk: the one on screen as with F5, another without a word.</summary>
        internal async Task UpdateScan(FileTree tree)
        {
            if (tree == AppState.I.Tree) await RescanAsync(interactive: true);
            else if (LeftToScan(tree.Target) is string left) await RefreshHeld(ScanSet.Parts(left));
        }

        /// <summary>The scan on screen can always be read again; one held beside it takes in what Windows recorded of the changes.</summary>
        internal bool CanUpdate(FileTree tree) => tree == AppState.I.Tree || QuickToUpdate(tree);

        /// <summary>The same without a word, and only where that is quick: for the sizes of the folders in a list.  A scan at work there has newer ones soon.</summary>
        internal Task UpdateIfQuick(FileTree tree) => !QuickToUpdate(tree) || BeingScanned(tree.Target) ? Task.CompletedTask
            : tree == AppState.I.Tree ? RefreshAsync(quiet: true) : RefreshHeld(ScanSet.Parts(tree.Target));

        static bool QuickToUpdate(FileTree tree) => Settings.Current.JournalRefresh && tree.CanCheckChanges;

        /// <summary>As <see cref="RefreshAfterFileChanges"/>, with a reusable local scan or journal. What would have to be read
        /// again from the start waits for F5.</summary>
        internal void RefreshIfQuick(IEnumerable<string> changed)
        {
            if (AppState.I.Tree is { } tree && (tree.FullIndex.FactsByDrive != null && tree.MissingParts.Length == 0 || QuickToUpdate(tree))) RefreshAfterFileChanges(changed);
        }

        // Windows moves recycled items into a per-user folder. Use the open scans to locate
        // it, without probing other drives. When emptying, only visit bins with known contents.
        internal static IEnumerable<string> ChangedBins(IEnumerable<string> recycled = null)
        {
            var roots = recycled == null ? null : new HashSet<string>(recycled.Select(Path.GetPathRoot), StringComparer.OrdinalIgnoreCase);
            string sid = Core.Recover.RecycleBinList.UserSid();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tree in AppState.I.Trees.Values)
            {
                var scan = tree.FullIndex;
                if (scan.FactsByDrive == null) continue;
                foreach (var pair in scan.FactsByDrive)
                {
                    if (pair.Value.External || roots != null && !roots.Contains(pair.Key)) continue;
                    string bin = Path.Combine(pair.Key, "$Recycle.Bin");
                    if (sid != null && pair.Value.FileSystems.Contains("NTFS", StringComparer.OrdinalIgnoreCase)) bin = Path.Combine(bin, sid);
                    if (!Concerns(scan, new[] { bin })) continue;
                    int node = scan.FindByPath(bin);
                    if (roots == null && (node < 0 || scan.ChildCount[node] == 0)) continue;
                    if (seen.Add(bin)) yield return bin;
                }
            }
        }

        static bool Concerns(FileTree tree, string[] paths) => paths == null ||
            ScanSet.Parts(tree.Target).Any(part => paths.Any(path => ScanSet.Contains(part, path) || ScanSet.Contains(path, part)));

        /// <summary>The scans held beside the one on screen - of other places, or made by a tool - take in what was changed too: a
        /// page that opens or lists something from them has the numbers of now.  One that Windows keeps no record of changes for
        /// stays as old as it is.</summary>
        async Task RefreshHeld(string[] paths, DirectoryScanner.FolderListings listings = null)
        {
            bool any = false;
            foreach (var held in AppState.I.Trees.ToList())
            {
                var tree = held.Value;
                if (tree == AppState.I.Tree || tree.LiveSession != null || listings == null && !CanUpdate(tree) || !Concerns(tree, paths)) continue;
                int version = tree.Version;
                FileTree fresh = null;
                try
                {
                    var options = Settings.Current.ScanOptionsFor(tree.Target);
                    options.ChangedPaths = paths;
                    options.Listings = listings;
                    fresh = await Task.Run(() => listings != null
                        ? ScanEngine.UpdateFolders(tree, options, new ScanProgress(), CancellationToken.None)
                        : ScanEngine.Refresh(tree, options, new ScanProgress(), CancellationToken.None, out _));
                }
                catch (ScanException) { }   // (it stays as it is: whoever opens it is told)
                catch (Exception ex) { App.WriteCrash("refresh", ex); }
                if (IsClosed) return;
                if (fresh == null || fresh == tree || tree.Version != version || !AppState.I.Trees.TryGetValue(held.Key, out var now) || now != tree || tree == AppState.I.Tree) continue;
                QueueScanHistory(fresh, before: tree);
                AppState.I.Trees[held.Key] = fresh;
                any = true;
            }
            if (any) TidyUpLater();
        }

        /// <summary>Reads one folder again with everything in it. The rest of the scan stays, or is brought up to date where that is quick.</summary>
        async Task RescanFolder(string folder)
        {
            if (LeftToScan(folder) == null) return;
            var state = AppState.I;
            string PathOf(int node) => node >= 0 && node < state.Tree.Count ? state.Tree.GetPath(node) : null;
            await StartScanAsync(state.Tree.Target, restoreFolder: PathOf(state.Folder), restoreSelection: PathOf(state.Selected),
                changedPaths: new[] { folder }, listings: new DirectoryScanner.FolderListings(new[] { folder }), rescan: folder);
        }

        /// <param name="whole">All that was scanned, also while the page shows a part of it.</param>
        async Task RescanAsync(bool full = false, bool interactive = false, string[] changed = null, DirectoryScanner.FolderListings listings = null, bool whole = false)
        {
            if (_choosingRefresh) return;
            var t = AppState.I.Tree;
            if (AppState.I.IsScanning || _refreshing)
            {
                if (interactive) await InterruptForRefresh(full);
                return;
            }
            if (t == null) return;
            string PathOf(int node) => node >= 0 && node < t.Count ? t.GetPath(node) : null;
            // Drives that another scan is reading are not read again beside it.
            if (interactive && LeftToScan(!whole && ShowsFolder ? PathOf(AppState.I.ExploreRoot) ?? t.Target : t.Target, whole: true) == null) return;
            // A tool names the changed locations even when Windows has no usable journal.
            if (changed != null && !full)
            {
                await StartScanAsync(t.Target, restoreFolder: PathOf(AppState.I.Folder), restoreSelection: PathOf(AppState.I.Selected), changedPaths: changed, listings: listings);
                return;
            }
            // A drive that was scanned without administrator rights is read by Fast scan once there are some, and refreshed like that from then on.
            if (!full && interactive && ScanEngine.FastScanDue(t, Settings.Current.ScanWith))
            {
                await StartScanAsync(t.Target, restoreFolder: PathOf(AppState.I.Folder), restoreSelection: PathOf(AppState.I.Selected), resultView: _current);
                return;
            }
            if (!full && Settings.Current.JournalRefresh && await RefreshAsync(quiet: changed != null))
            {
                // (files were deleted from the scan while it was checked: what F5 asked for is still to be done)
                if (interactive && _lastRefresh == "superseded" && ReferenceEquals(AppState.I.Tree, t)) await RefreshAsync();
                return;
            }
            if (AppState.I.IsScanning || !ReferenceEquals(AppState.I.Tree, t)) return;
            // (another folder can have been opened while the changes were read)
            string folder = PathOf(AppState.I.Folder), selected = PathOf(AppState.I.Selected);
            int scope = !whole && ShowsFolder && (interactive || _current == "explore") ? AppState.I.ExploreRoot : t.Root;
            if (scope != t.Root)
            {
                await StartScanAsync(t.GetPath(scope), ScanMethod.Auto, folder, selected,
                    forceFull: full, resultView: _current);
                return;
            }
            string why = full ? null : !Settings.Current.JournalRefresh
                    ? string.Format(Words.Get("A full scan was performed because “{0}” is switched off in Settings."), Words.Get("Refresh changed folders"))
                : _lastRefresh.StartsWith("declined: ") ? Words.Get(ScanEngine.WhyFull(_lastRefresh.Substring(10)))
                : !t.IsSet ? Words.Get(ScanEngine.FullForRecord) : null;
            // Always the scan root: rescanning only the current folder would silently shrink the view.
            await StartScanAsync(t.Target, ScanMethod.Auto, folder, selected, forceFull: full || why != null, fullScanReason: why, changedPaths: changed);
        }

        async Task InterruptForRefresh(bool full)
        {
            var state = AppState.I;
            var tree = state.Tree;
            var page = _current;
            string target = (AppState.ShowsFolder(page) ? state.BrowseTarget : tree?.Target)
                ?? ActiveScan?.Target ?? _quietTree?.Target;
            if (target == null) return;
            string folder = tree != null && state.Folder >= 0 ? tree.GetPath(state.Folder) : null;
            string selected = tree != null && state.Selected >= 0 ? tree.GetPath(state.Selected) : null;
            var foreground = _foregroundFinished;
            var quiet = _quietFinished;
            int request = _locationRequest;
            bool superseded() => IsClosed || request != _locationRequest ||
                (_foregroundFinished != null && _foregroundFinished != foreground) || _quietFinished != quiet;
            _choosingRefresh = true;
            try
            {
                string action = full ? Words.Get("Stop and rescan") : Words.Get("Stop and refresh");
                int choice = Dialogs.Choose(this, Words.Get("Scan in progress"),
                    string.Format(Words.Get("Restart the scan of {0}, or choose fewer locations to skip a slow drive."), Words.Label(target)) + " " +
                    Words.Get("Stopping ends this run and leaves any previous results available."),
                    new[] { action, Words.Get("Choose locations…"), Words.Get("Stop scan"), Words.Get("Keep scanning") }, dismissWhen: foreground?.Task ?? quiet);
                if (choice < 0 || superseded()) return;
                if (choice == 1)
                {
                    string picked = await ScanSetDialog.AskAsync(this, target);
                    if (picked == null || superseded()) return;
                    if (!string.Equals(picked, target, StringComparison.OrdinalIgnoreCase)) { folder = null; selected = null; }
                    target = picked;
                }
                if (foreground != null && foreground == _foregroundFinished) StopShownScan(keep: choice == 2);
                if (_quietUpdate) StopQuietUpdate(keep: choice == 2);
                if (ScanFooter.IsVisible) ScanTitle.Text = Words.Get("Stopping scan…");
                if (foreground != null) await foreground.Task;
                await quiet;
                if (choice == 2 || superseded()) return;
            }
            finally { _choosingRefresh = false; }

            await StartScanAsync(target, restoreFolder: folder ?? target, restoreSelection: selected,
                forceFull: full || !Settings.Current.JournalRefresh, resultView: page);
        }

        /// <summary>Refreshes the shown scan from the change journal (a standard scan: the changed folders are listed
        /// again; a Fast scan: the changed index records are read again).  False when that was not possible and a
        /// full scan is needed.</summary>
        internal async Task<bool> RefreshAsync(bool quiet = false)
        {
            var t = AppState.I.Tree;
            _lastRefresh = "not possible";
            // a standard scan with a place in Windows' record of changes, or a Fast scan that kept what a refresh needs
            bool refreshable = t?.CanCheckChanges == true;
            if (!refreshable || _refreshing || AppState.I.IsScanning) return false;
            using var turn = ScheduleWork(_current, string.Format(Words.Get("Refresh {0}"), Words.Label(t.Target)), resource: WorkResource.LiveBrowser);
            turn.WorksOn = t.Target;
            if (!await turn.Ready || IsClosed || !ReferenceEquals(AppState.I.Tree, t)) return true;
            _refreshing = true;
            var finished = _foregroundFinished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            BackgroundTasks.YieldToUser(t.Target);   // F5 goes first; a check of another scan running without the window waits
            using var cts = new CancellationTokenSource();
            int version = t.Version;
            var progress = new ScanProgress();
            BeginCheckFooter(t, progress, cts.Cancel, journal: true);
            var opts = Settings.Current.ScanOptionsFor(t.Target);
            opts.HistoryName = "Scan refresh";
            FileTree fresh = null;
            string why = null;
            string unavailable = null;
            bool cancelled = false;
            try
            {
                fresh = await Task.Run(() =>
                {
                    var r = ScanEngine.Refresh(t, opts, progress, cts.Token, out string w);
                    why = w;
                    return r;
                });
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (ScanUnavailableException ex) { unavailable = ex.Message; }
            catch (Exception ex) { App.WriteCrash("refresh", ex); }
            while (HoldingResults && !cts.IsCancellationRequested) await Task.Delay(100);
            EndCheckFooter(progress);
            _refreshing = false;
            _foregroundFinished = null;
            finished.SetResult(!cancelled && !cts.IsCancellationRequested && unavailable == null && t.Version == version);
            if (unavailable != null)
            {
                _lastRefresh = "unavailable";
                Toast(ScanException.Said(unavailable, Words.Get), kind: NoteKind.Problem);
                return true;
            }
            if (cancelled || cts.IsCancellationRequested || t.Version != version)
            {
                _lastRefresh = cancelled || cts.IsCancellationRequested ? "stopped" : "superseded";
                if (cts.IsCancellationRequested) Toast(Words.Get("Refresh stopped"));
                return true;
            }
            if (fresh == null || !ReferenceEquals(AppState.I.Tree, t))
            {
                _lastRefresh = "declined: " + (why ?? "unknown");
                return false;
            }
            // Disk changes reads history as soon as SetTree publishes this refresh.
            // Let it await the new entry instead of comparing the previous history first.
            QueueScanHistory(fresh, before: t);
            fresh.FromCache = false;
            if (ReferenceEquals(fresh, t))
            {
                UpdateStatus();
                _lastRefresh = "no changes";
                if (!quiet) Toast(string.Format(Words.Get("No changes in {0}, checked in {1}"), Words.Label(fresh.Target), Format.Duration(Took(fresh))), kind: NoteKind.Done);
            }
            else
            {
                string folder = t.GetPath(AppState.I.Folder);
                string selected = AppState.I.Selected >= 0 ? t.GetPath(AppState.I.Selected) : null;
                AppState.I.SetTree(fresh, folder, selected);

                (GetView(_current) as IActivatable)?.Activated(); // pages that only look at the scan when opened
                _lastRefresh = "updated: " + fresh.RefreshNote;
                if (!quiet) Toast(RefreshedNote(fresh), kind: NoteKind.Done);
            }
            RememberScan(fresh);
            TidyUpLater();
            if (_views.TryGetValue("home", out var home)) ((HomeView)home).Refresh();
            return true;
        }

        /// <summary>How long the last check of a scan took, or the scan itself: the same in the note and in the status line.</summary>
        static TimeSpan Took(FileTree t) => t.LastRefreshElapsed ?? t.Elapsed;

        /// <summary>"C:\ refreshed in 66 ms (3 folders had changed)"</summary>
        static string RefreshedNote(FileTree fresh) => string.Format(Words.Get("{0} refreshed in {1}"), Words.Label(fresh.Target), Format.Duration(Took(fresh))) +
            (fresh.RefreshFolders == 0 ? "" : " (" + Words.Unended(FoldersChanged(fresh.RefreshFolders).Trim()) + ")");

        static string FoldersChanged(int count) => count == 0 ? "" :
            " " + string.Format(Words.Get(count == 1 ? "{0} folder had changed." : "{0} folders had changed."), count.ToString("N0"));

        public async void StartScan(string path, ScanMethod method = ScanMethod.Auto, string restoreFolder = null, string restoreSelection = null) =>
            await StartRequestedScan(path, method, restoreFolder, restoreSelection);

        /// <summary>Where the time between "scan asked for" and "results on screen" went, last time (for the timing hook).</summary>
        string _scanTimings = "";

        internal async void OpenThisPc(string view = "explore")
        {
            int request = ++_locationRequest;
            string all;
            using (Loading.Begin(ViewHost.Content as DependencyObject ?? this, Words.Get("Reading available drives"), delayBar: true))
                all = await Task.Run(() => ScanSet.Canonical(DriveWatch.List().Select(d => d.Root)));
            if (IsClosed || request != _locationRequest) return;
            if (all.Length > 0) await OpenLocations(view, all);
            else Toast(Words.Get("No local drives are ready"));
        }

        internal async void ChooseLocations(string view, string initial)
        {
            string target = await ScanSetDialog.AskAsync(this, null, LocationUse.Browse, canOpen: path =>
                AvailableTree(view, path) != null || ActiveScan != null && (ActiveScan.Target == path || ActiveScan.For(path) != null), open: initial);
            if (target != null) await OpenLocations(view, target);
        }

        int _locationRequest;
        FileTree _beforeSwitch;
        string _beforeSwitchScope;
        /// <summary>Pages that find a place inside a scan: the open folder of most, on Overview the drive chosen in its list.</summary>
        static bool SharesFolder(string view) => view is "explore" or "files" or "types" or "changes" or "home";

        internal static FileTree AvailableTree(string view, string target)
        {
            bool Covers(FileTree tree)
            {
                if (tree == null) return false;
                if (string.Equals(tree.Target, target, StringComparison.OrdinalIgnoreCase)) return tree.MissingParts.Length == 0;
                int node = SharesFolder(view) ? tree.FindByPath(target) : -1;
                return node >= 0 && tree.IsDir(node) && tree.IsAlive(node);
            }
            var state = AppState.I;
            var current = state.Tree;
            if (state.Trees.TryGetValue(target, out var exact) && exact.MissingParts.Length == 0 &&
                string.Equals(exact.Target, target, StringComparison.OrdinalIgnoreCase) &&
                (current == null || exact.ScannedAt >= current.ScannedAt)) return exact;
            return Covers(current) ? current : state.Trees.Values.Where(Covers).OrderByDescending(tree => tree.ScannedAt).FirstOrDefault();
        }

        internal static Dictionary<string, FileTree> RefreshDriveBaselines()
        {
            var baselines = new Dictionary<string, FileTree>(StringComparer.OrdinalIgnoreCase);
            // (one can be older than the scan that has it: SpaceTide's own changes went into that)
            void Take(string drive, FileTree tree)
            {
                if (!baselines.TryGetValue(drive, out var other) || other.ScannedAt <= tree.ScannedAt) baselines[drive] = tree;
            }
            foreach (var prior in AppState.I.Trees.Values.OrderBy(t => t.ScannedAt))
            {
                if (prior.CheckFrom.Mft != null) Take(prior.VolumeRoot, prior.CheckFrom);
                if (prior.RefreshDrives != null)
                    foreach (var drive in prior.RefreshDrives) Take(drive.Key, drive.Value);
            }
            return baselines;
        }

        /// <summary>The scans that Windows' record of changes can bring up to date, the newest first: of a scan of several drives the
        /// ones it was put together from.  Each with the place it covers.</summary>
        internal static List<(string Path, FileTree Tree, ScanOptions Options)> QuickScans()
        {
            var scans = new List<(string, FileTree, ScanOptions)>();
            void Take(string path, FileTree tree)
            {
                if (tree == null || tree.LiveSession != null || tree.IsSet || !QuickToUpdate(tree)) return;
                var options = Settings.Current.ScanOptionsFor(tree.Target);
                options.HistoryName = null;   // (a part of what is done, no scan of its own in the log)
                scans.Add((path, tree, options));
            }
            foreach (var tree in AppState.I.Trees.Values.Append(AppState.I.Tree).Where(t => t != null).Distinct().OrderByDescending(t => t.ScannedAt))
            {
                Take(tree.Target, tree);
                if (tree.RefreshDrives != null)
                    foreach (var drive in tree.RefreshDrives) Take(drive.Key, drive.Value);
            }
            return scans;
        }

        internal async Task OpenLocations(string view, string target)
        {
            int request = ++_locationRequest;
            if (view == "home" && !ScanSet.IsSet(target) && !ScanSet.IsDriveRoot(target)) view = "explore";   // (Overview lists no folders)
            var scan = ActiveScan;
            bool canBrowseFolder = SharesFolder(view);
            if (scan != null && _scanCts?.IsCancellationRequested != true)
            {
                var part = scan.For(target);
                if (_liveTree != null && (string.Equals(target, scan.Target, StringComparison.OrdinalIgnoreCase) ||
                    (canBrowseFolder && (view != "changes" || part?.Ready == null) && _liveTree.FindByPath(target) >= 0)))
                {
                    if (AppState.I.Tree != _liveTree) AppState.I.SetTree(_liveTree);
                    ShowScanLocation(view, _liveTree, target);
                    return;
                }
                if (part?.Ready != null)
                {
                    // The combined scan may still be copying this drive. Pages that can edit a scan get their own tree.
                    var source = part.Ready;
                    string page = _current;
                    using var loading = Loading.Begin(ViewHost.Content as DependencyObject ?? this, Words.Get("Opening scan results"), delayBar: true);
                    var scope = await Task.Run(() =>
                    {
                        int root = source.FindByPath(target);
                        return root >= 0 && source.IsDir(root) ? FileTree.FolderFromScan(source, root, target) : null;
                    });
                    if (request != _locationRequest || page != _current || IsClosed) return;
                    if (ActiveScan != scan && ActiveScan != null) return;
                    if (ActiveScan != scan && canBrowseFolder)
                    {
                        var finished = AppState.I.Tree;
                        if (finished != null && finished.FindByPath(target) >= 0)
                        {
                            ShowScanLocation(view, finished, target);
                            return;
                        }
                    }
                    if (scope != null)
                    {
                        scope.Elapsed = source.Elapsed;
                        if (scan.Parts.Length > 1) scope.ScannedAt = scan.SetStarted;
                        AppState.I.SetTree(scope);
                        ShowScanLocation(view, scope, target);
                        return;
                    }
                }
                if (view == "explore" && BrowseLocation(target)) return;
                if (canBrowseFolder && part != null && _liveTree != null && _liveTree.FindByPath(target) < 0)
                {
                    if (AppState.I.Tree != _liveTree) AppState.I.SetTree(_liveTree);
                    _browseLive = true;
                    ShowView(view);
                    using var loading = Loading.Begin(ViewHost.Content as DependencyObject ?? this, string.Format(Words.Get("Opening {0}"), target), delayBar: true);
                    var read = RequestLiveFolder(target);
                    if (_foregroundFinished != null) await Task.WhenAny(read, _foregroundFinished.Task);
                    else await read;
                    if (request != _locationRequest || IsClosed || _current != view ||
                        !string.Equals(scan.PreferredPath, target, StringComparison.OrdinalIgnoreCase)) return;
                    var current = AppState.I.Tree;
                    if ((current?.FindByPath(target) ?? -1) >= 0) ShowScanLocation(view, current, target);
                    else Toast(string.Format(Words.Get("Could not open {0}"), target), kind: NoteKind.Problem);
                    return;
                }
            }
            // A saved group must not hide an overlapping live refresh when returning to an earlier selection.
            if (scan != null && view == "explore" && !_oneAtATime && scan.Parts.Length > 1 && ScanSet.IsSet(target) &&
                !string.Equals(scan.Target, target, StringComparison.OrdinalIgnoreCase) &&
                ScanSet.Parts(target).Any(path => scan.For(path) != null))
            {
                await ShowScan(view, target);
                return;
            }
            var t = AppState.I.Tree;
            var available = AvailableTree(view, target);
            if (available != null)
            {
                if (available != t) AppState.I.SetTree(available);
                ShowScanLocation(view, available, target);
                return;
            }
            if (view == "explore" && !IsBusy && Settings.Current.ReopenLastScan)
            {
                string page = _current;
                using var loading = Loading.Begin(ViewHost.Content as DependencyObject ?? this, Words.Get("Opening saved scan results"), delayBar: true);
                var options = Settings.Current.ScanOptionsFor(target);
                var saved = await Task.Run(() => ScanCache.LoadComplete(target, options.Metric, options.RecentDays));
                if (IsClosed || request != _locationRequest || page != _current || IsBusy) return;
                available = AvailableTree(view, target) ?? saved;
                if (available != null)
                {
                    if (available != AppState.I.Tree) AppState.I.SetTree(available);
                    ShowScanLocation(view, available, target);
                    return;
                }
            }
            await ShowScan(view, target);
        }

        static bool OverlappingScans(LiveScan current, LiveScan next)
        {
            foreach (var a in current.Parts)
                foreach (var b in next.Parts)
                    if (ScanSet.Contains(a.Path, b.Path) || ScanSet.Contains(b.Path, a.Path)) return true;
            return false;
        }

        /// <summary>Changing the selection in Explore keeps work on shared drives. Independent scans continue in Tasks.</summary>
        async Task ShowScan(string view, string target)
        {
            int request = ++_locationRequest;
            var t = AppState.I.Tree;
            string folder = null;
            // (a scan of more than this has it already: that one is shown, at this place)
            if (!_scansBehind.TryGetValue(target, out var behind) && (behind = _scansBehind.Values.FirstOrDefault(run => !run.Ended && run.Progress.Live.For(target) != null)) != null)
                (folder, target) = (target, behind.Progress.Live.Target);
            if (behind != null && (behind.Scan == null || _oneAtATime))
            {
                Toast(Words.Get("This scan is already listed under Tasks"));
                return;
            }
            LiveScan next = behind?.Progress.Live;
            bool changingCheck = Refreshes && view == "explore" && ScanSet.IsSet(target) && ActiveScan?.Parts.Length > 1;
            if ((_foregroundFinished != null || changingCheck) && !_oneAtATime)
            {
                var finished = _foregroundFinished?.Task ?? _quietFinished;
                if (t?.LiveSession == null)
                {
                    _beforeSwitch = t;
                    _beforeSwitchScope = t?.GetPath(AppState.I.ExploreRoot);
                }
                next ??= CreateLiveScan(target);
                var pending = next.Snapshot(t?.Metric ?? SizeMetric.OnDisk, t?.RecentDays ?? 30, null, CancellationToken.None, shell: true);
                AppState.I.SetTree(pending);
                ShowScanLocation(view, pending, target);
                if (_shownScan == null || (behind == null && view == "explore" && OverlappingScans(_shownScan.Progress.Live, next)))
                {
                    if (behind == null && view == "explore" && next.Parts.Length > 1 && _scanCts?.IsCancellationRequested != true &&
                        _quietCts?.IsCancellationRequested != true)
                        ActiveScan?.PassDrives(next, Settings.Current.ScanOptionsFor(target));
                    StopShownScan(keep: false);
                }
                else _shownScan.LetGo();
                await finished;
                if (IsClosed || request != _locationRequest)
                {
                    if (behind == null) next.Drives.Release();
                    return;
                }
            }
            if (behind != null)
            {
                behind.WantedBy = request;
                behind.LetGo();
                await behind.Behind;
                if (IsClosed || request != _locationRequest)
                {
                    if (behind.WantedBy == request) PutBack(behind);
                    return;
                }
                if (behind.Ended) behind = null;   // (it was just being stopped: it is read anew)
                next = behind?.Progress.Live;
            }
            try
            {
                await StartScanAsync(target, forceFull: t?.MissingParts.Length > 0 && string.Equals(t.Target, target, StringComparison.OrdinalIgnoreCase),
                    restoreFolder: behind == null ? null : folder, resultView: view, switching: next, run: behind,
                    extend: next == null && view == "explore" && t?.FactsByDrive != null && !t.FromCache && t.StoppedParts == null &&
                        t.MissingParts.Length == 0 && t.LiveSession == null && ScanSet.IsSet(target) ? t : null);
            }
            finally { if (next != null && !next.Drives.Claimed) next.Drives.Release(); }
        }

        void ShowScanLocation(string view, FileTree tree, string target, bool chooseRoot = true)
        {
            _browseLive = tree.LiveSession != null || _scanCts != null && !_scanCts.IsCancellationRequested && tree == _liveTree;
            if (_browseLive && tree.LiveSession == null) ActiveScan.PreferredPath = ActiveScan.For(target) == null ? null : target;
            view ??= "explore";
            int node = tree.FindByPath(target);
            if (node < 0) node = tree.Root;
            if (view == "dupes")
            {
                if (chooseRoot) GetView<DuplicatesView>(view).SetFolder(node);   // (a scan brought up to date does not change where it looks)
            }
            else if (view == "home")
            {
                ShowView(view);
                if (chooseRoot) GetView<HomeView>(view).Choose(target);   // (its own choice: the folder of the other pages stays)
                return;
            }
            else if (chooseRoot && SharesFolder(view)) AppState.I.OpenExploreLocation(node);
            else if (view is "explore" or "files" or "types") AppState.I.Navigate(node);
            ShowView(view);
            if (view == "explore" && ViewHost.Content is ExploreView explore) explore.ExpandCurrentFolder();
        }

        // A single explicit path is known after the settings, permissions and instance checks.
        // Start its normal foreground job while WPF loads the theme and constructs the window.
        // Sets wait for the window so their per-location history hooks are attached first.
        internal sealed class OpeningScan : RunningScan
        {
            internal Task FirstLayout;

            internal OpeningScan(string path) : base(OptionsFor(path), new LiveScan(path)) => Start();

            static ScanOptions OptionsFor(string path)
            {
                ScanEngine.DeferTidyUp = true;
                var options = Settings.Current.ScanOptionsFor(path);
                options.UseSavedDriveIndex = Settings.Current.ReopenLastScan;
                return options;
            }
        }

        internal OpeningScan Opening;

        // A small folder may already be complete before Loaded. Show its tree once, with
        // no temporary scan shell, progress timer or redundant directory enumeration.
        internal async Task ShowFinishedScan(OpeningScan opening)
        {
            var tree = await opening.Scan;
            opening.Stop.Dispose();
            string reason = ScanEngine.ListsFolder(tree.RootPath, opening.Progress.Live.For(tree.RootPath)?.Volume) ? ScanEngine.FolderReason
                : opening.Options.Method == ScanMethod.Enumerate ? Words.Get("Fast scan is switched off") : null;
            opening.Progress.Live.Clear();
            // Release cold enumeration and startup pages before laying out the chart.
            tree.TrimWorkingSet();
            TrimWorkingSet();
            QueueScanHistory(tree);
            AppState.I.SetTree(tree);
            ShowScanLocation("explore", tree, opening.Options.Path);
            Toast(ScannedNote(tree, reason) + MissingNote(tree), kind: tree.MissingParts.Length > 0 ? NoteKind.Problem : NoteKind.Done);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (IsClosed || !ReferenceEquals(AppState.I.Tree, tree)) return;
            RememberScan(tree);
            await TidyAfterSave(false);
        }

        async Task StartScanAsync(string path, ScanMethod method = ScanMethod.Auto, string restoreFolder = null, string restoreSelection = null, bool forceFull = false, string resultView = null, string fullScanReason = null, LiveScan switching = null, RunningScan run = null,
            string[] changedPaths = null, FileTree extend = null, DirectoryScanner.FolderListings listings = null, string rescan = null)
        {
            if (AppState.I.IsScanning && !_oneAtATime)
            {
                PutBack(run);
                await OpenLocations(resultView ?? "explore", path);
                return;
            }
            if (_refreshing && !_quietUpdate && !_oneAtATime)
            {
                PutBack(run);
                return;
            }
            if (_quietUpdate && !_oneAtATime) _quietCts?.Cancel();
            string requestedFrom = _current;
            int locationRequest = _locationRequest;
            string scanPage = resultView ?? (restoreFolder == null ? "explore" : requestedFrom);
            string asked = ScanSet.Canonical(path);
            // Places that a scan behind this one reads stay as they are in the results at hand. Without any, this one waits for it.
            string[] places = ScanSet.Parts(asked), leaveOut = run == null && switching == null && CanLeaveOut(asked) ? places.Where(place => ReaderOf(place, behind: true) != null).ToArray() : null;
            if (leaveOut?.Length == 0 || leaveOut?.Length == places.Length) leaveOut = null;
            // (after SpaceTide changed files only their folders are listed: that need not wait)
            string reads = rescan ?? (changedPaths != null ? null : leaveOut == null ? asked : ScanSet.Canonical(places.Except(leaveOut)));
            BackgroundTasks.YieldToUser(asked);   // (a check without the window may be reading the same drive)
            using var turn = ScheduleWork(scanPage, string.Format(Words.Get("Scan {0}"), Words.Label(path)), operation: asked, resource: WorkResource.LiveBrowser, reads: reads, from: run?.Slot);
            if (run != null) run.Slot = null;
            turn.WorksOn = asked;
            bool queued = turn.Waiting;
            if (queued && Reader(turn) is { GivesWay: false }) SayWaits(turn);
            if (!await turn.Ready || IsClosed)
            {
                run?.Drop();   // (taken off the list while it waited to be shown)
                return;
            }
            // What SpaceTide changed is put into the scan on screen, whatever page is open by now, as soon as no task needs that scan as it is.
            while (changedPaths != null && HoldingResults && !IsClosed) await Task.Delay(100);
            if (IsClosed) return;
            bool update = changedPaths != null && AppState.I.Tree is { } onScreen && string.Equals(onScreen.Target, asked, StringComparison.OrdinalIgnoreCase);
            bool openResults = update || !HoldingResults && (!queued || (_current == requestedFrom && _locationRequest == locationRequest));
            ScanError.Visibility = Visibility.Collapsed;
            var clock = run?.Clock ?? System.Diagnostics.Stopwatch.StartNew();
            BackgroundTasks.YieldToUser(asked);   // and so does a check of another scan running without the window
            var opts = run?.Options ?? Settings.Current.ScanOptionsFor(path, method == ScanMethod.Auto ? (ScanMethod?)null : method);
            if (run == null)
                opts.UseSavedDriveIndex = !forceFull && rescan == null && method == ScanMethod.Auto && Settings.Current.ReopenLastScan;
            if (run == null) opts.LeaveOut = leaveOut;
            FileTree previous = null;
            if (run == null && !forceFull && method == ScanMethod.Auto)
            {
                string target = ScanSet.Canonical(path);
                if (!_quietUpdate && ScanSet.IsSet(target) && opts.KeepRefreshState)
                {
                    // Changing the selected drives need not force another full read of a slow disk.
                    // ScanGroup validates the journal and volume before reusing these records.
                    opts.PreviousDrives = RefreshDriveBaselines();
                }
                extend ??= switching?.Drives.KeptFrom;
                if (extend != null && (switching != null || extend.MissingParts.Length > 0 || !string.Equals(extend.Target, target, StringComparison.OrdinalIgnoreCase)))
                {
                    opts.PreviousSet = extend;
                    opts.ExtendSelection = true;
                }
                // A legacy drive index can have a folder as its starting location.
                // Only reuse it for a scan of the actual drive.
                previous = changedPaths != null && AppState.I.Tree is { } current && string.Equals(current.Target, target, StringComparison.OrdinalIgnoreCase)
                    ? current : AppState.I.Trees.Values.FirstOrDefault(t => string.Equals(t.Target, target, StringComparison.OrdinalIgnoreCase));
            }
            if (previous != null && openResults && switching?.Drives.Pause == null)
            {
                bool checking = _quietUpdate && ReferenceEquals(previous, _quietTree);
                if (!ReferenceEquals(previous, AppState.I.Tree)) AppState.I.SetTree(previous, restoreFolder, restoreSelection, path);
                if (restoreFolder == null) ShowScanLocation(resultView, previous, path);
                else if (resultView != null && _current != resultView) ShowView(resultView);
                if (checking) return;
                _quietCts?.Cancel();
                string age = Format.Age(previous.ScannedAt.ToUniversalTime().ToFileTimeUtc());
                opts.ChangedPaths = changedPaths;
                opts.Listings = listings;
                opts.Rescan = rescan;
                opts.ExtendSelection = extend == previous && previous.MissingParts.Length > 0;
                await UpdateBehindThePage(previous, age, fastScan: true, manualOptions: opts);
                return;
            }
            _quietCts?.Cancel();
            _checkCancel = null;
            if (run == null && AppState.I.Trees.TryGetValue(ScanSet.Canonical(path), out var earlier)) opts.EarlierSet = earlier;
            AppState.I.IsScanning = true;
            var finished = _foregroundFinished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var opening = run as OpeningScan;
            _shownScan = run ??= new RunningScan(opts, switching ?? CreateLiveScan(path));
            _scanCts = run.Stop;
            var displayed = AppState.I.Tree;
            var original = displayed?.LiveSession == null ? displayed : _beforeSwitch;
            string originalScope = original == displayed ? original?.GetPath(AppState.I.ExploreRoot) : _beforeSwitchScope;
            _beforeSwitch = original;
            _beforeSwitchScope = originalScope;
            string originalFolder = original == displayed ? original?.GetPath(AppState.I.Folder) : originalScope;
            string originalSelection = original == displayed ? original?.GetPath(AppState.I.Selected) : originalFolder;
            int originalVersion = original?.Version ?? 0;
            string originalPage = _current;
            _progress = run.Progress;
            // Reuse results for previously indexed drives while a wider scope is filling in.
            var indexedTrees = AppState.I.Trees.Values.OrderByDescending(t => t.ScannedAt).ToArray();
            foreach (var part in _progress.Live.Parts)
            {
                if (part.Ready != null || part.Progress != null) continue;
                foreach (var indexed in indexedTrees)
                {
                    int node = indexed.FindByPath(part.Path);
                    if (node < 0 || !indexed.IsDir(node) || !indexed.IsAlive(node)) continue;
                    part.Previous = indexed;
                    part.PreviousRoot = node;
                    break;
                }
            }
            LiveNotice.Text = Words.Get("Scan in progress. Files, sizes, and charts are still updating.");
            UpdateStatus();
            ScanTitle.Text = string.Format(Words.Get(forceFull ? "Full scan of {0}" : "Scanning {0}"), Words.Label(path));
            ShowScanCounts(0, 0, 0);
            ScanPath.Text = "";
            _scanPath = path;
            ResetScanControls("the scan", opts.Method);
            ShowScanMode("");
            ScanFooter.Visibility = Visibility.Visible;
            TrackScan(scanPage);
            _scanTimer.Start();
            var progress = _progress;
            var token = _scanCts.Token;
            FileTree done = null;
            bool elsewhere = false;
            bool Keeps() => token.IsCancellationRequested && progress.KeepFinished;
            bool Dropped() => IsClosed || token.IsCancellationRequested && !progress.KeepFinished;
            try
            {
                _publishedReady = -1;
                _publishedEntries = -1;
                _nextPublication = DateTime.MinValue;
                _folderRead = Task.CompletedTask;
                bool same = original == displayed && string.Equals(original?.Target, progress.Live.Target, StringComparison.OrdinalIgnoreCase);
                _liveTree = same ? original : switching != null && displayed?.LiveSession == switching ? displayed :
                    progress.Live.Snapshot(opts.Metric, opts.RecentDays, null, token, shell: true);
                if (openResults && _liveTree != displayed) AppState.I.SetTree(_liveTree);
                string page = scanPage;
                _browseLive = openResults;
                progress.Live.FolderRequested = folder => _ = RequestLiveFolder(folder);
                string start = restoreFolder ?? progress.Live.Target;
                var firstListing = same || !openResults || run.Scan?.IsCompleted == true ? Task.CompletedTask : RequestLiveFolder(start);
                var scanning = run.Start();
                bool restoreWhenListed = restoreFolder != null && _liveTree.FindByPath(restoreFolder) < 0;
                if (openResults)
                {
                    if (restoreWhenListed) ShowView(page);
                    else ShowScanLocation(page, _liveTree, start, chooseRoot: restoreFolder == null);
                    _browseLive = true;
                    // Let Explore and Stop appear before a fast scan can replace the live results.
                    if (originalPage != page && progress.Live.Parts.Length > 1)
                        await Dispatcher.Yield(DispatcherPriority.Loaded);
                }
                if (restoreWhenListed && await Task.WhenAny(firstListing, scanning) == firstListing &&
                    _browseLive && AppState.I.Tree == _liveTree && _current == page &&
                    string.Equals(progress.Live.PreferredPath, start, StringComparison.OrdinalIgnoreCase) && _liveTree.FindByPath(start) >= 0)
                    ShowScanLocation(page, _liveTree, start, chooseRoot: false);
                await Task.WhenAny(scanning, run.Wanted);
                if (!Keeps() && (elsewhere = run.Leaves())) return;   // (once stopped it is about to end here)
                var tree = await scanning;
                if (opening != null) { tree.TrimWorkingSet(); TrimWorkingSet(); }
                if (_browseLive && ReferenceEquals(AppState.I.Tree, _liveTree) && _liveTree != null)
                {
                    var metric = _liveTree.Metric;
                    int days = _liveTree.RecentDays;
                    if (tree.Metric != metric || tree.RecentDays != days)
                        await Task.Run(() =>
                        {
                            if (tree.Metric != metric) tree.SortChildren(metric);
                            if (tree.RecentDays != days) tree.ComputeRecent(days);
                        });
                }
                // (only what is on screen is replaced under somebody's hands: another scan is put away and named below)
                while (_browseLive && ReferenceEquals(AppState.I.Tree, _liveTree) && UsingResults && !Dropped()) await Task.Delay(100);
                if (Dropped()) throw new OperationCanceledException(token);
                long tScan = clock.ElapsedMilliseconds;
                UpdateScanProgress();
                progress.Live.ApplyEdits(tree);
                if (tree.StoppedParts == null) QueueScanHistory(tree, progress.Live, original);   // (what a stopped one finished has its own history)
                if ((original?.Version ?? 0) != originalVersion && ReferenceEquals(original, AppState.I.Tree))
                {
                    Toast(Words.Get("The open results changed during the scan. Your current results are still open."));
                    return;
                }
                if (!ReferenceEquals(_liveTree, AppState.I.Tree) || !_browseLive)
                {
                    KeepScan(tree);
                    return;
                }
                if (AppState.I.Folder != _liveTree.Root || restoreFolder == null)
                    restoreFolder = _liveTree.GetPath(AppState.I.Folder);
                if (AppState.I.Selected != _liveTree.Root || restoreSelection == null)
                    restoreSelection = _liveTree.GetPath(AppState.I.Selected);
                _browseLive = false;
                string scope = AppState.I.ExploreRoot == _liveTree.Root ? null : _liveTree.GetPath(AppState.I.ExploreRoot);
                AppState.I.SetTree(tree, restoreFolder, restoreSelection, scope);
                long tSet = clock.ElapsedMilliseconds;
                long tBefore = clock.ElapsedMilliseconds;
                (GetView(_current) as IActivatable)?.Activated();
                long tShown = clock.ElapsedMilliseconds;
                _scanTimings = $"scan engine {tree.Elapsed.TotalMilliseconds:N0} ms; scan returned after {tScan:N0} ms; set tree {tSet - tScan:N0} ms ({AppState.I.LastSetTreeInfo}); " +
                               $"restore place {tBefore - tSet:N0} ms; show Explore {tShown - tBefore:N0} ms";
                // the technical reason for a full scan stays in the refresh log; the toast only says what happened -
                // and always which kind of scan it was
                // (after a change SpaceTide itself made, that change is the news)
                if (tree.StoppedParts != null) Toast(StoppedNote(tree));
                else if (changedPaths == null || tree.MissingParts.Length > 0) Toast(Words.Unended(ScannedNote(tree, _scanWhySlow)) +
                      (fullScanReason == null ? "" : ". " + (tree.MissingParts.Length > 0 ? Words.Unended(fullScanReason) : fullScanReason)) + MissingNote(tree), kind: tree.MissingParts.Length > 0 ? NoteKind.Problem : NoteKind.Done);
                done = tree;
            }
            catch (OperationCanceledException) { if (!IsClosed && !progress.Live.Drives.Passed) Toast(Words.Get("Scan stopped")); }
            catch (Exception ex)
            {
                if (!IsClosed && !token.IsCancellationRequested)
                {
                    ScanErrorText.Text = string.Format(Words.Get("Couldn’t finish the scan of {0}."), Words.Label(path)) + " " + ScanException.Said(ex.Message, Words.Get);
                    ScanError.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                _scanTimer.Stop();
                ScanLocationsProgress.Show(null);
                ScanFooter.Visibility = Visibility.Collapsed;
                TrackScan(null);
                progress.Live.FolderRequested = null;
                if (elsewhere) _folderCancel?.Cancel();
                else run.End();
                _scanCts = null;
                _shownScan = null;
                _progress = null;
                _liveStatus = null;
                UpdateChangesLocations();
                _browseLive = false;
                if (!IsClosed && AppState.I.Tree?.LiveSession == progress.Live)
                {
                    AppState.I.SetTree(original, originalFolder, originalSelection, originalScope);
                    if (original == null && _current == "explore") ShowView(originalPage);
                    (GetView(_current) as IActivatable)?.Activated();
                }
                if (!elsewhere) progress.Live.Clear();
                _liveTree = null;
                if (AppState.I.Tree?.LiveSession == null) _beforeSwitch = null;
                AppState.I.IsScanning = false;
                _foregroundFinished = null;
                if (elsewhere) run.Slot = turn;
                else turn.HasRead();
                finished.SetResult(done != null);
                if (elsewhere && !IsClosed)
                {
                    PutBack(run, scanPage);
                    Toast(string.Format(Words.Get("{0} is still being scanned. It is listed under Tasks."), Words.Label(run.Progress.Live.Target)));
                }
                UpdateStatus();
                if (done == null && _current == "home" && !IsClosed) (GetView("home") as HomeView)?.RefreshDriveCards();
            }

            // Saving the reopenable scan and updating Overview can wait for the first paint.
            if (done != null)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                _scanTimings += $"; results painted {clock.ElapsedMilliseconds:N0} ms after the click";
            }
            if (done?.IsSet == true && ReferenceEquals(AppState.I.Tree, done)) Settings.Current.RememberSet(done.Target);
            RefreshOverview();
            if (done != null && ReferenceEquals(AppState.I.Tree, done))
            {
                RememberScan(done);
                if (opening == null) TidyUpLater();
                else await TidyAfterSave(false);
            }
        }

        void DismissScanError_Click(object sender, RoutedEventArgs e) => ScanError.Visibility = Visibility.Collapsed;

        bool _compactPending;

        readonly object _historyLock = new object();
        Task _historyWrites = Task.CompletedTask;
        /// <summary>Every scan made until now is in the history once this is done.</summary>
        internal (Task Written, long Number) HistoryWritten { get { lock (_historyLock) return (_historyWrites, _historyNumber); } }
        long _historyNumber;

        LiveScan CreateLiveScan(string target, bool trackFolders = true)
        {
            EndScanOffer();
            var scan = new LiveScan(target, trackFolders);
            if (scan.Parts.Length > 1 && Snapshots.Enabled)
            {
                var earlier = EarlierScans();
                scan.PartFinished = (tree, node, path, taken) =>
                    QueueHistory(path, () => Snapshots.SavePart(tree, node, path, taken, earlier));
#if TESTS
                scan.PartFinished += _holdHistoryPartForTest;
#endif
            }
            return scan;
        }

        /// <summary>Records a scan or refresh, whatever asked for it.  Before the scan is put in the place of the one it follows,
        /// so that the two can be compared.</summary>
        /// <param name="before">The scan it was made from, if any.</param>
        void QueueScanHistory(FileTree tree, LiveScan scan = null, FileTree before = null)
        {
            if (!Snapshots.Enabled) return;
            var taken = tree.ScannedAt;
            bool includeParts = scan?.PartFinished == null;
            var earlier = EarlierScans(before);
            QueueHistory(tree.Target, () => Snapshots.Save(tree, taken, includeParts, earlier));
        }

        Snapshots.Earlier EarlierScans(FileTree before = null) =>
            new Snapshots.Earlier(AppState.I.Trees.Values.Append(AppState.I.Tree).Append(_beforeSwitch).Append(before));

        internal void RefreshImportedHistory()
        {
            if (_views.TryGetValue("changes", out var view))
                ((GrowthView)view).HistoryImported(_current == "changes");
        }

        void QueueHistory(string target, Func<string> save)
        {
            if (!Snapshots.Enabled) return;
            lock (_historyLock)
            {
                long number = ++_historyNumber;
                _historyWrites = _historyWrites.ContinueWith(_ =>
                {
                    try
                    {
                        var work = save;
                        save = null;   // drop the captured FileTree as soon as the snapshot starts/finishes
                        if (!Snapshots.Enabled || work == null || work() == null || Dispatcher.HasShutdownStarted) return;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (_views.TryGetValue("changes", out var view))
                                ((GrowthView)view).HistorySaved(target, _current == "changes", number);
                        }));
                    }
                    catch (Exception ex) { App.WriteCrash("save scan history", ex); }
                    finally { save = null; }
                }, TaskScheduler.Default);
            }
        }

        int _tidySeq;

        /// <summary>
        /// After results are painted and background cache and history saves complete, release snapshot caches,
        /// compact the managed heap, unlock file-backed arenas, and trim cold pages from the process working set so
        /// post-scan RAM returns below baseline.
        /// </summary>
        internal void TidyUpLater() => _ = TidyAfterSave(true);

        Task TidyAfterSave(bool debounce, long idleMargin = 0)
        {
            int turn = _restTurn;
            _compactPending = true;
            int seq = Interlocked.Increment(ref _tidySeq);
            var saving = _saving;
            Task historyWrites;
            lock (_historyLock) historyWrites = _historyWrites;
            var trees = SnapshotTrees();
            return Task.Run(async () =>
            {
                try { if (saving != null) await saving; } catch { }
                try { if (historyWrites != null) await historyWrites; } catch { }
                if (debounce) await Task.Delay(500);
                bool Superseded() => seq != Volatile.Read(ref _tidySeq) || AppState.I.IsScanning;
                bool Interrupted() => Superseded() || turn != Volatile.Read(ref _restTurn);
                if (Superseded()) return;
                _compactPending = false;
                await TrimAndCollect(trees, idleMargin > 0 ? Interrupted : (Func<bool>)null, idleMargin);
            });
        }

        static WeakReference<FileTree>[] SnapshotTrees()
        {
            var seen = new List<FileTree>(AppState.I.Trees.Count + 1);
            if (AppState.I.Tree != null) seen.Add(AppState.I.Tree);
            foreach (var t in AppState.I.Trees.Values)
                if (t != null && !seen.Contains(t)) seen.Add(t);
            var weak = new WeakReference<FileTree>[seen.Count];
            for (int i = 0; i < seen.Count; i++) weak[i] = new WeakReference<FileTree>(seen[i]);
            return weak;
        }

        static void TrimTrees(WeakReference<FileTree>[] trees)
        {
            if (trees == null) return;
            for (int i = 0; i < trees.Length; i++)
                if (trees[i].TryGetTarget(out var t)) t.TrimWorkingSet();
        }

        static async Task TrimAndCollect(WeakReference<FileTree>[] trees, Func<bool> interrupted = null, long idleMargin = 0)
        {
            if (interrupted?.Invoke() == true) return;
            Snapshots.TrimStateCache();
            TrimTrees(trees);
            if (interrupted == null) Collect();
            else await CollectAtRest(idleMargin, interrupted);
            if (interrupted?.Invoke() == true) return;
            GC.WaitForPendingFinalizers();
            if (interrupted == null) Collect();
            else await CollectAtRest(idleMargin, interrupted);
            if (interrupted?.Invoke() == true) return;
            if (!AppState.I.IsScanning)
            {
                TrimTrees(trees);
                TrimWorkingSet();
            }
            _ownAtRest = Controls.MemoryReadout.Read(out _);
        }

        /// <summary>A scan that finished moments before the window closed still goes into the history.</summary>
        /// <param name="ending">The program ends: the window goes at once, and what holds the history is waited for only so long.</param>
        void SaveHistoryNow(bool ending = false)
        {
            Task writes;
            lock (_historyLock) writes = _historyWrites;
            if (ending && !writes.IsCompleted)
            {
                Hide();
                Task.WaitAny(new[] { writes }, 15000);
                if (!writes.IsCompleted) return;
            }
            writes.GetAwaiter().GetResult();
        }

        void TidyUpNow()
        {
            var trees = SnapshotTrees();
            bool compact = _compactPending;
            _compactPending = false;
            Task.Run(async () =>
            {
                if (compact) await TrimAndCollect(trees);
                else TrimTrees(trees);
            });
        }

        bool _updatingShown;

        /// <summary>The "Updating" sign in the status line, turning while the shown scan is brought up to date.</summary>
        void ShowUpdating(bool on)
        {
            if (on == _updatingShown) return;
            _updatingShown = on;
            UpdatingChip.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) UpdatingPopup.IsOpen = false;
            FitStatus();
        }

        /// <summary>The facts at the end of the status line give way before an Undo or a sign in it is cut.</summary>
        void FitStatus()
        {
            double room = 0;
            foreach (var part in new UIElement[] { _undoNote, IgnoredBtn, UpdatingChip })
            {
                part?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                room += part?.DesiredSize.Width ?? 0;
            }
            StatusCommands.Leave = room;
        }

        /// <summary>What a toast says about the scan that was just made: how many files in how long, always which kind
        /// of scan it was, and for a standard scan why it was not a Fast scan.</summary>
        internal static string ScannedNote(FileTree tree, string whySlow)
        {
            bool one = tree.Files[tree.Root] == 1;
            string Say(string english) => string.Format(Words.Get(english), tree.Files[tree.Root].ToString("N0"), Format.Duration(tree.Elapsed));
            if (tree.FastScanFailed) return Say("Scanned {0} files in {1}. Fast scan could not read this drive, so this was a standard scan.");
            if (Format.ScanName(tree.ScanMethod) == WslScanner.Name) return Say("Scanned {0} files in {1}, listed by the distro itself");
            if (Format.ScanName(tree.ScanMethod) == "Fast scan") return Say(one ? "Scanned 1 file in {1} with Fast scan" : "Scanned {0} files in {1} with Fast scan");
            return Say(tree.ScanMethod == ScanEngine.MixedMethod ? "Scanned {0} files in {1}, partly with a standard scan" :
                one ? "Scanned 1 file in {1} with a standard scan" : "Scanned {0} files in {1} with a standard scan") +
                (whySlow is null or ScanEngine.FolderReason ? "" : ". " + Words.Unended(Words.Get(whySlow)));
        }

        // ------------------------------------------------------------------ overlays

        Action _toastAct;
        NotificationSource _notifications;
        internal NotificationSource Notifications => _notifications ??= new NotificationSource();

        /// <summary>What the note says, whole.</summary>
        internal string ToastSaid { get; private set; } = "";

        /// <summary>Says for a moment what was just done; it stays as long as the pointer is on it.</summary>
        /// <param name="action">What can still be done about it, such as "Show": it then stays longer.  An "Undo" does not run away
        /// (see <see cref="OfferUndo"/>).</param>
        /// <param name="gone">For an Undo: called when it is given up unused.</param>
        /// <param name="kind">Its sign: a tick for what is done, a warning for what did not work.</param>
        public void Toast(string text, string action = null, Action act = null, Action gone = null, NoteKind kind = NoteKind.Info)
        {
            string page = _current != null && _navMap.ContainsKey(TabOf(_current)) ? NameOf(_current) : "SpaceTide";
            Notifications.Add(page, text, kind);
            if (_current == "notifications" && _sheet is LogView visible) visible.Reload();
            if (kind == NoteKind.Failure)
            {
                Core.ErrorLog.Add(_current, text);
                kind = NoteKind.Problem;
            }
            if (act != null && action == Words.Get("Undo"))
            {
                OfferUndo(text, act, gone);
                if (StatusBar.Visibility == Visibility.Visible) return;
                act = Undo;   // (a chart fills the window: said over it, and in the status line when that is back)
            }
            ToastSaid = text;
            (ToastTitle.Text, ToastMore.Text) = Words.Parted(Words.Unbroken(text));
            ToastMore.Visibility = ToastMore.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            string ink = kind == NoteKind.Done ? "Success" : kind == NoteKind.Problem ? "Warning" : "Text2";
            ToastSign.Data = Visuals.Icon(kind == NoteKind.Done ? "IcCheck" : kind == NoteKind.Problem ? "IcAlert" : "IcInfo");
            ToastSign.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, ink);
            ToastTile.SetResourceReference(Border.BackgroundProperty, kind == NoteKind.Done ? "SuccessSoft" : kind == NoteKind.Problem ? "WarningSoft" : "HoverOverlay");
            bool acts = action != null && act != null;
            _toastAct = acts ? act : null;
            ToastAction.Content = action;
            ToastAction.Visibility = acts ? Visibility.Visible : Visibility.Collapsed;
            ToastHost.Visibility = Visibility.Visible;
            if (Settings.Current.Animations)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                ToastHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Settings.Current.Moves(200))));
                ToastSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(Settings.Current.Moves(260))) { EasingFunction = ease });
            }
            else
            {
                ToastHost.BeginAnimation(OpacityProperty, null);
                ToastHost.Opacity = 1;
                ToastSlide.BeginAnimation(TranslateTransform.YProperty, null);
                ToastSlide.Y = 0;
            }
            // long enough to read: a short line 4 seconds, a long one up to 9
            _toastTimer.Stop();
            _toastTimer.Interval = TimeSpan.FromSeconds(acts ? 10 : Math.Min(9, 4 + Math.Max(0, text.Length - 40) * 0.05));
            if (!ToastHost.IsMouseOver) _toastTimer.Start();
        }

        /// <summary>Takes a note back that no longer holds.</summary>
        internal void EndToast(string text)
        {
            if (ToastHost.IsVisible && ToastSaid == text) ToastClose_Click(null, null);
        }

        void ToastAction_Click(object sender, RoutedEventArgs e)
        {
            var act = _toastAct;
            ToastClose_Click(sender, e);
            act?.Invoke();
        }

        void ToastClose_Click(object sender, RoutedEventArgs e)
        {
            _toastAct = null;
            _toastTimer.Stop();
            ToastHost.BeginAnimation(OpacityProperty, null);
            ToastHost.Visibility = Visibility.Collapsed;
        }

        static string InFiles(string size, long files) => files == 1 ? string.Format(Words.Get("{0} in {1}"), size, Views.ToolList.Count(1, "file", "files"))
            : string.Format(Words.Get("{0} in {1} files"), size, files.ToString("N0"));

        /// <summary>
        /// One calm line: what was scanned, how big it is and how fresh the numbers are.  Everything else (folder count,
        /// scan method, Windows version) is in the tooltip for the people who want it.
        /// </summary>
        int StatusScope(FileTree t) => AppState.ShowsFolder(_current) ? AppState.I.ExploreRoot : t?.Root ?? -1;

        void UpdateStatus()
        {
            var t = AppState.I.Tree;
            StatusTook.Text = DrivesTook.Text = StatusSize.Text = StatusNote.Text = "";
            IgnoredText.Text = Ignored;
            IgnoredBtn.Visibility = IgnoredText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(IgnoredBtn, IgnoredText.Text);
            UpdateBrowseLocation();
            UpdateNavigation();
            bool separateSource = _current is "apps" or "drives" or "dupes" or "recover" or "rename" or "delete" or "copy" or "commander" or "clean";
            // a long path may end in "…"; that Explore has another scan, or beside a sign, it is only worth saying in full.  An Undo is cut last
            OneLine.SetDrop(StatusLeft, _undo != null ? 2 : separateSource || IgnoredText.Text.Length > 0 ? 1 : 0);
            OneLine.SetDrop(IgnoredBtn, _undo != null ? 1 : 0);
            StatusFacts.InvalidateMeasure();
            FitStatus();
            string Of(string text) => separateSource ? string.Format(Words.Get("Disk usage scan of {0}"), text) : text;
            if (t == null)
            {
                StatusLeft.Text = ActiveScan != null ? string.Format(Words.Get("Live scan of {0}"), Words.Label(ActiveScan.Target))
                    : separateSource ? Words.Get("No scan in Disk usage yet") : Words.Get("Nothing scanned yet");
                StatusLeft.ToolTip = null;
                return;
            }
            int scope = _statusOf = StatusScope(t);
            if (t.LiveSession != null)
            {
                var parts = t.LiveSession.Parts;
                if (_current == "explore") StatusNote.Text = Words.Get("Folders fill in as they are counted");
                var part = scope == t.Root && parts.Length == 1 ? parts[0] : scope != t.Root ? t.LiveSession.For(t.GetPath(scope)) : null;
                if (part != null)
                {
                    StatusLeft.Text = Of(string.Format(Words.Get("{0} ({1}), {2} files available"), t.GetPath(scope), Words.Get(part.Status), t.Files[scope].ToString("N0")));
                    StatusLeft.ToolTip = null;
                    return;
                }
                StatusLeft.Text = Of(string.Format(Words.Get("{0} ({1} of {2} locations ready), {3} files available"), Words.Label(t.Target),
                    parts.Count(part => part.Ready != null), parts.Length, t.Files[t.Root].ToString("N0")));
                StatusLeft.ToolTip = string.Join(Environment.NewLine, parts.Select(part => part.Path + "  " + Words.Get(part.Status)));
                return;
            }
            var at = t.ScannedAt;
            string taken = at.Date == DateTime.Today ? Format.Clock(at)
                : (at.Year == DateTime.Today.Year ? Format.MonthDay(at) : Format.ShortDay(at)) + ", " + Format.Clock(at);
            bool refreshed = t.RefreshCount > 0;   // the numbers come from a refresh: only changed folders were read
            ShowUpdating(_quietUpdate && !_quietAsked);
            // which kind of scan made the numbers is always in sight: a slow one is not taken for a fast one afterwards either
            string kind = Words.Get(Format.ScanName(t.ScanMethod));
            string old = _quietUpdate ? string.Format(Words.Get("results from {0}, checking what changed…"), taken)
                : t.FromCache && (_current == "home" || ShowsScan(_current)) ? string.Format(Words.Get("saved results from {0} (F5 to update)"), taken) : null;
            string fresh = old ?? (refreshed || t.LastRefreshElapsed.HasValue ? string.Format(Words.Get("refreshed in {0}"), Format.Duration(Took(t)))
                : string.Format(Words.Get("{0} in {1}"), kind, Format.Duration(t.Elapsed)));
            // (a scan from a while ago that nobody checked since says from when it is)
            string from = old == null && DateTime.Now - at > TimeSpan.FromMinutes(2) ? string.Format(Words.Get("Using scan from {0}"), Format.Moment(at)) : null;
            var (space, free) = _current == "explore" ? t.WholeCapacity() : default;
            string left = space <= 0 ? null : t.IsSet || scope == t.Root ? string.Format(Words.Get("{0} free"), Format.Bytes(free)) : string.Format(Words.Get("{0} free on {1}"), Format.Bytes(free), t.RootPath);
            var stopped = NotRefreshed(t);
            if (scope != t.Root)
            {
                // (after a stopped refresh only the places it had not come to are from before)
                if (stopped.Length > 0 && !stopped.Any(place => ScanSet.Contains(place, t.GetPath(scope)))) from = null;
                // (of a set that one place is left of, Explore shows that place: the others are named here)
                string absent = t.MissingParts.Length > 0 && t.Parts.Length == 1 ? string.Format(Words.Get("Not scanned: {0}"), PlaceNames(t.MissingParts)) : null;
                StatusNote.Text = Facts(left, absent, from);
                StatusLeft.Text = t.GetPath(scope);
                StatusSize.Text = InFiles(Format.Bytes(t.Alloc[scope]), t.Files[scope]);
                StatusLeft.ToolTip = string.Format(Words.Get("From the scan of {0}, {1}"), ScanSet.Describe(t.Target), fresh) + MissingNote(t);
                return;
            }
            string unread = t.DeniedCount > 0 ? Views.ToolList.Say(t.DeniedCount, "1 folder could not be read", "{0} folders could not be read") : null;
            string fileSystem = string.IsNullOrEmpty(t.FileSystem) ? "" : $" ({t.FileSystem})";
            string before = stopped.Length > 0 ? string.Format(Words.Get("Not refreshed: {0}"), PlaceNames(stopped)) : null;
            string size = Format.Bytes(t.Alloc[t.Root]);
            if (t.MissingParts.Length > 0) size = string.Format(Words.Get("{0} of {1} locations ready, {2}"), t.Parts.Length, t.Parts.Length + t.MissingParts.Length, size);
            StatusLeft.Text = Of(t.RootPath + fileSystem);
            StatusSize.Text = InFiles(size, t.Files[t.Root]);
            StatusNote.Text = Facts(left, unread, before, old, from);
            if (old == null) (t.DriveTimes?.Length > 1 ? DrivesTook : StatusTook).Text = Words.Alone(fresh);
            string nl = Environment.NewLine;
            StatusLeft.ToolTip =
                (t.IsSet ? string.Join(nl, t.Parts) + (t.MissingParts.Length > 0 ? nl + string.Format(Words.Get("Not scanned: {0}"), string.Join(", ", t.MissingParts)) : "") +
                    (stopped.Length > 0 ? nl + string.Format(Words.Get("Not refreshed: {0}"), string.Join(", ", stopped)) : "") : t.RootPath) + nl +
                Views.ToolList.Read(t.Files[t.Root], t.Dirs[t.Root], t.Alloc[t.Root], n => n.ToString("N0")) + nl +
                (t.LastRefreshElapsed.HasValue ? string.Format(Words.Get("Checked at {0} in {1}"), taken, Format.Duration(t.LastRefreshElapsed.Value)) + (t.RefreshFolders > 0 ? "." : "") + FoldersChanged(t.RefreshFolders)
                 : refreshed ? string.Format(Words.Get("Brought up to date at {0} in {1}"), taken, Format.Duration(t.Elapsed))
                           : string.Format(Words.Get("Scanned at {0} in {1} ({2})"), taken, Format.Duration(t.Elapsed), Words.Get(Format.ScanName(t.ScanMethod)))) +
                (unread == null ? "" : nl + (Elevation.IsAdministrator ? unread : Views.ToolList.Say(t.DeniedCount,
                    "1 folder could not be read. Run as administrator to include it.", "{0} folders could not be read. Run as administrator to include them.")));
        }

        /// <summary>Facts beside each other, each of its own: apart like the ones around them.</summary>
        static string Facts(params string[] facts) => string.Join("    ", facts.Where(fact => fact != null).Select(Words.Alone));

        void ScanTimes_Click(object sender, RoutedEventArgs e)
        {
            var tree = AppState.I.Tree;
            if (tree?.DriveTimes == null || tree.LiveSession != null) return;
            var lines = new List<string> { Words.Get("Total elapsed time") + "   " + Format.Duration(tree.Elapsed), "" };
            var (ways, all, whyAll) = ScanHistory.Ways(tree);
            string Said(string way, string why) => Words.Get(way) + (why == null ? "" : ". " + Views.ScanSource.Say(why, Words.Get));
            foreach (var drive in ways.OrderByDescending(d => d.Elapsed))
                lines.Add($"{drive.Drive}    {Format.Duration(drive.Elapsed)}" + (all == null ? "    " + Said(drive.Way, drive.Why) : ""));
            lines.Add("\n" + (all == null ? "" : Words.Unended(Said(all, whyAll)) + ". ") + Words.Get("The drives are scanned at the same time."));
            if (tree.MissingParts.Length > 0) lines.Add("\n" + string.Format(Words.Get("Not scanned: {0}"), string.Join(", ", tree.MissingParts)));
            var stopped = NotRefreshed(tree);
            if (stopped.Length > 0) lines.Add("\n" + string.Format(Words.Get("Not refreshed: {0}"), string.Join(", ", stopped)));
            Dialogs.Info(this, Words.Get("Scan times"), string.Join("\n", lines), review: true);
        }
    }
}
