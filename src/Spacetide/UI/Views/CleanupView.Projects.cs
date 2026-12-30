using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The build folders of projects (node_modules, bin and obj, target, virtual environments, ...): found in the open scan, or in
    // a folder chosen for this page.
    internal partial class CleanupView
    {
        readonly LocationButton _sourceMenu = new LocationButton();
        Action _unwatch;
        CancellationTokenSource _readingSource;
        string _source;
        int _sourceNode = -1;
        FileTree _sourceTree, _searched;
        int _version = -1;
        bool _finding;

        // A search of an open scan can finish before the background call that first builds the list.
        bool _devReady;
        public bool DevReady => _devReady && _items != null;

        string SourceName => ScanSet.IsDriveRoot(_source) || ScanSet.IsSet(_source) ? LocationButton.Label(_source) : FileTree.NameIn(_source.TrimEnd('\\'));

        void InitProjects() => _unwatch = AppState.I.Watch(onTree: () => { if (IsVisible) FindBuilds(); }, onData: () => { if (IsVisible) FindBuilds(); },
            onApps: () => { if (IsVisible) FindBuilds(force: true); });

        void DetachProjects()
        {
            _readingSource?.Cancel();
            _unwatch?.Invoke();
            // (what is still being measured keeps the page, and the page kept the scan)
            _sourceTree = _searched = null;
            ShowBuilds(null, null, "");
        }

        /// <summary>What the page looks through: this Windows, and a folder with projects that can be another one.</summary>
        FrameworkElement PlaceBar()
        {
            var bar = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            var sign = V.Icon("IcDrive", 14, V.Res("Text2"));
            sign.Margin = V.Space(left: 4, right: 8);
            string drive = System.IO.Path.GetPathRoot(Environment.SystemDirectory);
            var windows = V.Text(LocationButton.DriveName(drive), weight: FontWeights.SemiBold);
            async void Name() => windows.Text = await LocationButton.NameOf(drive);
            Name();
            DriveLabel.Follow(windows, (root, label) => Name());
            var and = V.Text(Words.Get("and projects in"), brush: V.Res("Text2"));
            windows.Margin = V.Space(bottom: 1);   // (on the line of the words on the button)
            and.Margin = V.Space(left: 8, right: 8, bottom: 1);
            windows.VerticalAlignment = and.VerticalAlignment = VerticalAlignment.Center;
            _sourceMenu.UseInHeader();
            _sourceMenu.Click += (s, e) => ButtonMenu.Toggle(_sourceMenu, SourceMenu);
            foreach (var part in new FrameworkElement[] { sign, windows, and, _sourceMenu }) bar.Children.Add(part);
            NameSource();
            return bar;
        }

        void NameSource()
        {
            _sourceMenu.SetTarget(_source);
            string look = Words.Get("Look for project build folders here");
            _sourceMenu.ToolTip = _source == null ? look : _source + "\n" + look;
        }

        ContextMenu SourceMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            // the folder open in Explore, and the whole of the scan it is in
            foreach (string path in new[] { AppState.I.BrowseTarget, AppState.I.Tree?.Target }.Where(path => path != null).Distinct(StringComparer.OrdinalIgnoreCase))
                items.Choice(LocationButton.Label(path), string.Equals(path, _source, StringComparison.OrdinalIgnoreCase), async () => await SetProjectSource(path));
            items.Line();
            items.Add(Words.Get("Choose a folder…"), async () =>
            {
                string folder = FolderPicker.Pick(Window.GetWindow(this), Words.Get("Choose a drive or folder for project build folders"));
                if (folder != null) await SetProjectSource(folder);
            }, "IcFolderOpen");
            return menu;
        }

        /// <summary>Project build folders of a folder given to the page: the list goes to them once they are found.</summary>
        internal async Task FindProjectsIn(string path)
        {
            _goToBuilds = true;
            await SetProjectSource(path);
            if (_source != path) _goToBuilds = false;   // (it could not be read)
        }

        bool _goToBuilds;

        internal async Task SetProjectSource(string path)
        {
            _readingSource?.Cancel();
            using var read = _readingSource = new CancellationTokenSource();
            using var busy = Loading.Begin(this, Words.Get("Reading project folders"));
            _sourceMenu.IsEnabled = false;
            try
            {
                var tree = await ToolFileSource.Read(path, read.Token);
                if (read.IsCancellationRequested) return;
                _sourceNode = ToolFileSource.Root(tree, path);
                _source = path;
                _sourceTree = tree;
                NameSource();
                FindBuilds(force: true);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!read.IsCancellationRequested) _main.Toast(ScanException.Said(ex.Message, Words.Get), kind: NoteKind.Failure); }
            finally { if (_readingSource == read) { _readingSource = null; _sourceMenu.IsEnabled = true; } }
        }

        void FindBuilds(bool force = false)
        {
            if (_source == null && AppState.I.Tree is FileTree initial && initial.LiveSession == null)
            {
                _source = AppState.I.BrowseTarget;
                _sourceNode = AppState.I.ExploreRoot;
                _sourceTree = initial;
                NameSource();
            }
            // a newer scan of the same place takes over
            else if (AppState.I.Tree is FileTree open && open != _sourceTree && _sourceTree != null && open.ScannedAt >= _sourceTree.ScannedAt && ToolFileSource.IndexedFolders(open, _source) is int[] { Length: 1 } at)
                (_sourceTree, _sourceNode) = (open, at[0]);
            _sourceTree = IgnoredPaths.Current.Apply(_sourceTree);
            var t = _sourceTree;
            if (!force && t == _searched && t != null && t.Version == _version) return;
            if (force && _finding) _version = -1;
            Find();
        }

        async void Find()
        {
            if (_finding) return;
            var t = _sourceTree;
            _searched = t;
            _version = t?.Version ?? -1;
            if (t == null)
            {
                ShowBuilds(null, null, Words.Get("Choose a drive or folder to find project build folders."));
                return;
            }
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            void Report() => _main.ShowToolActivity(this, "clean", Words.Get("Finding project build folders"), () => { stop.Cancel(); Report(); },
                stop.IsCancellationRequested, operation: "build-folders", pause: pause);
            using var turn = _main.ScheduleWork("clean", Words.Get("Find project build folders"), stop.Token, "build-folders");
            _finding = true;
            _devReady = false;
            Say(turn.Waiting ? Words.Get("Build folder search queued") : Words.Get("Looking through the scan…"));
            // the installed apps' folders as nodes of this tree: a project folder read on its own is a tree of its own
            var apps = t == AppState.I.Tree ? AppState.I.Apps : AppState.I.Apps.ForMeasurement(t);
            List<DevFolder> found = null;
            string said = null;
            using var history = new ScanHistory.BackgroundRun("Find project build folders", t.Target);
            try
            {
                if (!await turn.Ready) throw new OperationCanceledException();
                using var loading = Loading.Begin(this, Words.Get("Finding build folders"));   // (nothing runs while it waits)
                Report();
                Say(Words.Get("Looking through the scan…"));
                found = await Task.Run(() => WorkPause.Run(pause, () =>
                    DevFolders.Find(t, t.Root, DevFolders.DefaultExclusions(), apps.IsInstallFolder, CleanRow.MinimumBuildBytes, stop.Token)));
                await history.FinishAsync("Completed", $"{found.Count:N0} folders");
            }
            catch (OperationCanceledException)
            {
                said = Words.Get("Build folder search stopped.");
                await history.FinishAsync("Stopped", "Build folder search stopped.");
            }
            catch (Exception ex)
            {
                await history.FinishAsync("Failed", ex.Message);
                said = string.Format(Words.Get("Could not search the scan: {0}"), ex.Message);
            }
            finally { _main.ShowToolActivity(this, "clean", null, operation: "build-folders"); }
            _finding = false;
            if (_sourceTree != t || t.Version != _version)
            {
                Find(); // the scan changed while we were looking
                return;
            }
            // The whole scan is searched, for its exclusions and app folders, and then only what is in the chosen folder listed.
            var here = found?.Where(f => IgnoredPaths.Current.Block(f.Path, true) == null && (_sourceNode == t.Root || t.IsAlive(_sourceNode) && t.IsAncestorOrSelf(_sourceNode, f.Node))).ToList();
            ShowBuilds(t, here, said ?? (here.Count == 0 ? string.Format(Words.Get("No build folders found in {0}."), LocationButton.Label(_source)) : null));
        }

        /// <summary>Beside the heading of the build folders: what the search does, or why there are none.</summary>
        void Say(string text)
        {
            var heading = _headings[CleanRow.Builds];
            heading.Said = text;
            heading.Changed();
        }

        void ShowBuilds(FileTree tree, List<DevFolder> found, string said)
        {
            var marked = new HashSet<string>(_builds.Where(row => row.Wanted).Select(row => row.Path), StringComparer.OrdinalIgnoreCase);
            string chosen = _chosen?.Folder?.Path;
            _builds = found == null ? new List<CleanRow>() : found.ConvertAll(folder => new CleanRow(folder, tree) { Wanted = marked.Contains(folder.Path) });
            Say(said);
            Refilter(still: _measuring);
            _devReady = true;
            if (_goToBuilds)
            {
                _goToBuilds = false;
                GoTo(_headings[CleanRow.Builds]);
            }
            if (chosen == null) return;
            // its row is another one now
            if (_builds.Find(row => row.Path == chosen) is CleanRow again) Choose(again);
            else CloseChosen_Click(null, null);
        }

        /// <summary>Where the open scan has the row's folder; -1 where it does not.</summary>
        static int InTree(CleanRow row)
        {
            var shown = AppState.I.Tree;
            if (row.Folder != null && row.Tree == shown) return shown.IsAlive(row.Folder.Node) ? row.Folder.Node : -1;
            int node = row.Path == null ? -1 : shown?.FindByPath(row.Path) ?? -1;
            // (one read for this page alone can be opened there too)
            return node >= 0 || row.Folder == null || !row.Tree.IsAlive(row.Folder.Node) ? node : row.Folder.Node;
        }

        /// <summary>The folder in Explore.  The list may be of a folder read for this page alone: that scan is shown there only
        /// when the one on show does not hold the folder.</summary>
        static void ShowInExplore(CleanRow row)
        {
            int node = InTree(row);
            if (node < 0) return;
            if (row.Tree != null && row.Tree != AppState.I.Tree && (AppState.I.Tree?.FindByPath(row.Path) ?? -1) < 0) AppState.I.SetTree(row.Tree);
            Actions.ShowInExplore(node);
        }
    }
}
