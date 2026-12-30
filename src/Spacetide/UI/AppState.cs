using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.Core.Scanning;

namespace Spacetide.UI
{
    public enum ColorMode { Folder, Type, Age }

    /// <summary>Process-wide UI state shared by all views (current scan, folder, selection, installed apps).</summary>
    public sealed partial class AppState
    {
        public static readonly AppState I = new AppState();

        public FileTree Tree { get; private set; }
        // The charts can look inside the location without changing the lists or their shared path.
        public int Folder { get; private set; } = -1;
        public int ExploreRoot { get; private set; } = -1;
        internal string BrowseTarget => Tree == null ? null : ExploreRoot >= 0 && ExploreRoot != Tree.Root ?
            Tree.GetPath(ExploreRoot) : Tree.Target;
        internal string FolderTarget => Tree == null ? null : Folder >= 0 && Folder != Tree.Root ? Tree.GetPath(Folder) : Tree.Target;
        internal int NavigationVersion { get; private set; }
        internal bool CanGoUpFrom(FileTree tree, int node) => tree != null && node >= 0 && node != tree.Root && (tree.Source != Tree || node != ExploreRoot);
        public int Selected { get; private set; } = -1;
        public readonly Dictionary<string, FileTree> Trees = new Dictionary<string, FileTree>(StringComparer.OrdinalIgnoreCase);

        public InstalledApps Apps { get; private set; } = InstalledApps.Empty;
        public Task AppsLoading { get; private set; }

        public event Action TreeChanged;
        public event Action FolderChanged;
        public event Action SelectionChanged;
        public event Action DataChanged;      // sizes changed (deletions, metric switch)
        public event Action AppsChanged;

        public bool IsScanning { get; set; }

        AppListWatcher _appListWatcher;
        readonly object _watcherLock = new object();
        int _appsRead;

        void EnsureAppListWatcher()
        {
            if (Volatile.Read(ref _appListWatcher) != null) return;
            lock (_watcherLock)
            {
                if (_appListWatcher != null) return;
                var w = AppListWatcher.ForInstalledApps();
                w.Changed += () => Application.Current?.Dispatcher.BeginInvoke(new Action(LoadAppsAsync));
                w.Start();
                Volatile.Write(ref _appListWatcher, w);
            }
        }

        /// <summary>
        /// Reads the installed apps (in the background).  The first call also starts watching that list, so an app
        /// installed or uninstalled anywhere - Steam, Windows' Settings, its own uninstaller - is read again without a
        /// restart; one that left the list is handed to <see cref="UninstallWatcher.Noticed"/>, which updates the scan
        /// once its folder is gone.  Call on the UI thread.
        /// </summary>
        public void LoadAppsAsync()
        {
            int read = ++_appsRead;
#if TESTS
            if (_appsMadeUp)
            {
                AppsLoading ??= Task.CompletedTask;
                return;
            }
#endif
            AppsLoading = Task.Run(() =>
            {
                EnsureAppListWatcher();
                return InstalledApps.Load();
            }).ContinueWith(t =>
            {
                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (read != _appsRead || t.Status != TaskStatus.RanToCompletion) return;   // a newer read is on its way
                    var before = Apps;
                    Apps = t.Result;
                    if (Tree != null) Apps.Attach(Tree);
                    AppsChanged?.Invoke();
                    if (before.All.Count > 0)
                        foreach (var gone in InstalledApps.Gone(before, Apps)) UninstallWatcher.Noticed(gone);
                    // The list that was replaced lets go of the scan.  The very first is the empty one every start begins
                    // with, which lives as long as the app does: a scan opened before the apps were read stayed in
                    // memory through it while the window waited in the notification area.
                    before.Attach(null);
                }));
            });
        }

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>Apps described by hand in place of the installed ones, matched to the scan on screen.</summary>
        internal void SetAppsForTest(InstalledApps apps)
        {
            // (they stay: when an app of this PC changed meanwhile, the real list came in, every made-up app counted as
            // uninstalled, and its folder left the scan in the middle of a check)
            _appsMadeUp = true;
            _appsRead++;
            Apps = apps;
            if (Tree != null) Apps.Attach(Tree);
            AppsChanged?.Invoke();
        }
        bool _appsMadeUp;
#endif

        /// <summary>Diagnostics: where the time of the last <see cref="SetTree"/> went.</summary>
        public string LastSetTreeInfo = "";

        /// <summary>
        /// Lets go of every scan (the app waits in the notification area and should take little memory); the saved
        /// scan is opened again when the window is shown.
        /// </summary>
        /// <summary>
        /// A copy of a scan kept from earlier in this session (not the one on screen) is out of date, because the scan
        /// was done again without the window: let go of it, so that Overview opens the newer saved one.
        /// </summary>
        public void Forget(string target)
        {
            foreach (var key in Trees.Where(kv => kv.Value != Tree && string.Equals(kv.Value.Target.TrimEnd('\\'), (target ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                                     .Select(kv => kv.Key).ToList())
                Trees.Remove(key);
        }

        public void Release()
        {
            Trees.Clear();
            Apps.Attach(null);
            SetTree(null);
        }

        /// <summary>
        /// Listens to the scan's events and returns what stops it again: a page that is replaced (a theme switch, the
        /// window closed to the notification area) must not stay reachable through these events, with its scan.
        /// </summary>
        public Action Watch(Action onTree = null, Action onData = null, Action onApps = null)
        {
            if (onTree != null) TreeChanged += onTree;
            if (onData != null) DataChanged += onData;
            if (onApps != null) AppsChanged += onApps;
            return () =>
            {
                if (onTree != null) TreeChanged -= onTree;
                if (onData != null) DataChanged -= onData;
                if (onApps != null) AppsChanged -= onApps;
            };
        }

        public void SetTree(FileTree tree, string folder = null, string selection = null, string exploreLocation = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            tree = IgnoredPaths.Current.Apply(tree);
            var previous = Tree;
            (folder, selection, exploreLocation) = (Now(tree, folder), Now(tree, selection), Now(tree, exploreLocation));
            string scope = previous != null && ExploreRoot >= 0 && ExploreRoot != previous.Root &&
                tree != null && string.Equals(previous.Target, tree.Target, StringComparison.OrdinalIgnoreCase)
                ? previous.GetPath(ExploreRoot) : null;
            bool same = previous != null && tree != null && (previous.FullIndex == tree.FullIndex ||
                previous.LiveSession != null && (tree.LiveSession == previous.LiveSession || tree.Target == previous.Target));
            Tree = tree;
            if (same) FollowFolders(previous, tree);
            else ForgetFolders();
            if (tree != null)
            {
                // Keep only the most recent set's extra drive indexes, even when Overview remembers several sets.
                if (tree.RefreshDrives != null)
                    foreach (var other in Trees.Values)
                        if (other != tree) other.RefreshDrives = null;
                if (tree.LiveSession == null) Remember(tree);
                if (previous != null && previous != tree) previous.TrimWorkingSet();
                foreach (var other in Trees.Values)
                    if (other != tree) other.TrimWorkingSet();
                // the scan to open with next time: written to the settings once the page is drawn, not before
                string shown = tree.Target;
                if (tree.LiveSession == null && !Settings.Disabled)
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() => Settings.Current.NoteShown(shown)), DispatcherPriority.ApplicationIdle);
                Apps.Attach(tree);
                int Nearest(string path)   // where it is gone, the nearest folder above that is still there
                {
                    int at = -1;
                    if (ScanSet.IsSet(path)) return at;     // (several drives are the scan itself, not the first of them)
                    for (; path != null && (at = tree.FindByPath(path)) < 0; path = FileTree.Above(path)) { }
                    return at;
                }
                int start = folder == null ? tree.FindByPath(tree.RequestedPath) : Nearest(folder);
                Folder = start >= 0 && tree.IsDir(start) ? start : tree.Root;
                string location = exploreLocation ?? Now(tree, scope);
                int root = location == null ? tree.FindByPath(tree.RequestedPath) : Nearest(location);
                if (root < 0 && tree.IsSet && tree.Parts.Length == 1 && tree.ChildCount[tree.Root] == 1)
                {
                    root = tree.ChildList[tree.ChildStart[tree.Root]];
                    if (Folder == tree.Root) Folder = root;
                }
                ExploreRoot = root >= 0 && tree.IsDir(root) ? root : tree.Root;
                if (ExploreRoot != tree.Root && !tree.IsAncestorOrSelf(ExploreRoot, Folder)) Folder = ExploreRoot;
            }
            else ExploreRoot = Folder = -1;
            int picked = selection == null || tree == null ? -1 : tree.FindByPath(selection);
            Selected = picked >= 0 && (ExploreRoot == tree.Root || tree.IsAncestorOrSelf(ExploreRoot, picked)) ? picked : Folder;
            long tApps = sw.ElapsedMilliseconds, tTree, tFolder;
            Renewing = true;
            try
            {
                TreeChanged?.Invoke();
                tTree = sw.ElapsedMilliseconds;
                FolderChanged?.Invoke();
                tFolder = sw.ElapsedMilliseconds;
                SelectionChanged?.Invoke();
            }
            finally { Renewing = false; }
            LastSetTreeInfo = $"apps {tApps} ms, tree handlers {tTree - tApps} ms, folder handlers {tFolder - tTree} ms, selection handlers {sw.ElapsedMilliseconds - tFolder} ms";
        }

        /// <summary>A scan takes the place of the one on show: what is chosen then is what was chosen before, and nobody's new choice.</summary>
        internal bool Renewing { get; private set; }

        (string From, string To) _renamed;

        /// <summary>One item got another name: the next scan of it shows the open folder and the selection under that name.</summary>
        internal void Follow(string from, string to) => _renamed = (from, to);

        string Now(FileTree tree, string path) => path != null && tree != null && _renamed.From != null && PathScope.IsUnder(path, _renamed.From) &&
            tree.FindByPath(path) < 0 ? _renamed.To + path.Substring(_renamed.From.Length) : path;

        /// <summary>An item of an earlier scan in this one, also under the name it was just given; -1 where it is gone.</summary>
        internal int Find(FileTree tree, string path) => tree.FindByPath(Now(tree, path));

        /// <summary>For a menu or a path left open: finds this item again in the scan on show then, which numbers its items anew when it
        /// was read again; -1 where it is gone.</summary>
        internal static Func<FileTree, int> Again(FileTree tree, int node)
        {
            string target = tree.Target, path = node == tree.Root ? null : tree.GetPath(node);
            return now => now == null || now.Target != target ? -1 : path == null ? now.Root : I.Find(now, path);
        }

        internal void ApplyExclusions()
        {
            var rules = IgnoredPaths.Current;
            var tree = Tree;
            foreach (var key in Trees.Keys.ToArray())
                if (Trees[key] != tree) Trees[key] = rules.Apply(Trees[key]);
            if (tree == null) { TreeChanged?.Invoke(); return; }
            string Nearest(int id)
            {
                while (id >= 0 && id != tree.Root && rules.Hides(tree.GetPath(id))) id = tree.Parent[id];
                return id < 0 ? null : tree.GetPath(id);
            }
            SetTree(tree, Nearest(Folder), Nearest(Selected), Nearest(ExploreRoot));
        }

        internal void Remember(FileTree tree)
        {
            tree = IgnoredPaths.Current.Apply(tree);
            Trees[tree.IsSet ? tree.Target : tree.VolumeRoot.Length > 0 ? tree.VolumeRoot : tree.RootPath] = tree;
            if (tree != Tree) tree.TrimWorkingSet();
        }

        /// <summary>Tools changed files at these paths, and the scans held here have taken that in as far as they can: a scan as
        /// new as the time given knows of it.</summary>
        internal event Action<IReadOnlyCollection<string>, DateTime> FilesChanged;

        internal void TellChanged(IReadOnlyCollection<string> paths, DateTime since) => FilesChanged?.Invoke(paths, since);

        /// <summary>Takes what a tool deleted off every scan held here, the folders it was in getting smaller at once.</summary>
        internal async Task TakeOff(IReadOnlyCollection<string> paths)
        {
            if (paths.Count == 0) return;
            // (a scan of a deleted folder itself has nothing left to show)
            foreach (var held in Trees.Where(held => held.Value != Tree && !held.Value.IsSet && held.Value.RootPath is string root &&
                paths.Any(path => path.Length <= root.Length && PathScope.IsUnder(root, path))).ToList())
                Trees.Remove(held.Key);
            foreach (var tree in Trees.Values.Append(Tree).Where(tree => tree != null && tree.LiveSession == null).Distinct().ToList())
            {
                // (very many are looked up beside the window's thread, and again if the scan changed meanwhile)
                List<int> went;
                int version;
                do
                {
                    version = tree.Version;
                    went = paths.Count < 5000 ? NodesOf(tree, paths) : await Task.Run(() => NodesOf(tree, paths));
                }
                while (version != tree.Version);
                if (went.Count == 0) continue;
                tree.RemoveMany(went);
                if (tree == Tree) NotifyDataChanged();
            }
            TellChanged(paths, DateTime.Now);
        }

        /// <summary>The paths a scan has, each once: an item inside another of them goes with it.</summary>
        static List<int> NodesOf(FileTree tree, IReadOnlyCollection<string> paths)
        {
            var ids = new HashSet<int>(paths.Select(tree.FindByPath).Where(id => id >= 0 && id != tree.Root && tree.IsAlive(id)));
            return ids.Where(id =>
            {
                for (int a = tree.Parent[id]; a >= 0; a = a == tree.Root ? -1 : tree.Parent[a])
                    if (ids.Contains(a)) return false;
                return true;
            }).ToList();
        }

        internal void RequestFolder(int node)
        {
            var tree = Tree;
            if (tree?.LiveSession == null || node < 0 || !tree.IsDir(node) || tree.Has(node, NodeFlags.Junction)) return;
            tree.LiveSession.FolderRequested?.Invoke(tree.IsSet && node == tree.Root ? null : tree.GetPath(node));
        }

        internal void OpenExploreLocation(int root)
        {
            if (root == Tree.Root && Tree.IsSet && Tree.Parts.Length == 1 && Tree.ChildCount[root] == 1)
                root = Tree.ChildList[Tree.ChildStart[root]];
            RequestFolder(root);
            NavigationVersion++;
            if (ExploreRoot == root && Folder == root && Selected == root && !KnowsFolders) return;
            ForgetFolders();
            Folder = Selected = ExploreRoot = root;
            FolderChanged?.Invoke();
            SelectionChanged?.Invoke();
        }

        public void Navigate(int folder, bool pushHistory = true)
        {
            if (Tree == null || folder < 0) return;
            if (!Tree.IsDir(folder)) folder = Tree.Parent[folder];
            RequestFolder(folder);
            if (folder < 0 || folder == Folder) return;
            if (pushHistory && Folder >= 0) Leave();
            // An explicit reveal from another page can be outside the current location.
            if (ExploreRoot != Tree.Root && !Tree.IsAncestorOrSelf(ExploreRoot, folder)) ExploreRoot = Tree.Root;
            NavigationVersion++;
            Folder = folder;
            FolderChanged?.Invoke();
        }

        /// <summary>Changes the shared location within this scan, keeping the previous one on the way back.</summary>
        internal void Open(int folder)
        {
            if (Tree == null || !Tree.IsAlive(folder) || !Tree.IsDir(folder)) return;
            if (folder == ExploreRoot && Folder == folder) { Select(folder); return; }
            Leave();
            RequestFolder(folder);
            NavigationVersion++;
            ExploreRoot = Folder = Selected = folder;
            FolderChanged?.Invoke();
            SelectionChanged?.Invoke();
        }

        public void GoUp()
        {
            if (Tree == null || ExploreRoot < 0 || ExploreRoot == Tree.Root) return;
            Open(Tree.Parent[ExploreRoot]);
        }

        public void Select(int id)
        {
            if (id == Selected) return;
            Selected = id;
            SelectionChanged?.Invoke();
        }

        public void SetMetric(SizeMetric m)
        {
            if (Tree == null || Tree.Metric == m) return;
            Tree.SortChildren(m);
            DataChanged?.Invoke();
        }

        public void NotifyDataChanged()
        {
            // (what was removed keeps its parent: the nearest folder above that is still there)
            int Left(int node)
            {
                while (node >= 0 && node != Tree.Root && !Tree.IsAlive(node)) node = Tree.Parent[node];
                return node < 0 ? Tree.Root : node;
            }
            if (Tree != null) ExploreRoot = Left(ExploreRoot);
            bool moved = false;
            if (Tree != null && (Folder < 0 || !Tree.IsAlive(Folder)))
            {
                int left = Left(Folder);
                Folder = Tree.IsAncestorOrSelf(ExploreRoot, left) ? left : ExploreRoot;
                moved = true;
            }
            if (Tree != null && Selected >= 0 && !Tree.IsAlive(Selected)) Selected = Folder;
            DataChanged?.Invoke();
            // the folder on show went with what was removed: what follows the folder (the charts) is told it is another now
            if (moved) FolderChanged?.Invoke();
        }
    }
}
