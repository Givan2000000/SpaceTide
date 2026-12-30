using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    // The Rename page: how files come into its list, and how the list changes - added to, read again from the disk,
    // sorted, rows taken off.  Each change gives a new list (RenameList never changes once made), worked out off the
    // window's thread, one change at a time.
    public partial class RenameView
    {
        // ------------------------------------------------------------------ files in

        /// <summary>From Search, Largest files and Explore: these files, in this order, added to the existing preview.</summary>
        public void Take(IList<string> files)
        {
            if (StillRunning()) return;
            var protect = Protect();
            Change((list, ct) => Joined(list, all => Added(all, files, Array.Empty<string>(), false, protect.Files, ct, protectDirectory: protect.Folders), ct),
                read: new PreviewRead());
            FocusAdded();
        }

        internal void Take(FileTree tree, IList<int> nodes)
        {
            if (StillRunning()) return;
            var protect = Protect();
#if TESTS
            if (BeforeFolderForTest is Action wait)
            {
                var check = protect.Files;
                protect.Files = path => { wait(); return check(path); };
            }
#endif
            int version = tree.Version;
            // A drive stands for the files on it.
            var drives = nodes.Where(node => (node == tree.Root || tree.IsSet && tree.Parent[node] == tree.Root) && ScanSet.IsDriveRoot(tree.GetPath(node))).ToArray();
            if (drives.Length > 0) nodes = nodes.Except(drives).ToArray();
            var whole = Array.ConvertAll(drives, node => new AddedFolder(tree.GetPath(node), FolderUse.Files | FolderUse.Deep));
            var read = new PreviewRead(drives.Length == 0 ? nodes.Count : 0);
            Change((list, ct) =>
            {
                if (tree.Version != version) throw new IOException(Words.Get("The scan changed. Select those items again."));
                return Joined(list, all =>
                {
                    if (nodes.Count > 0) all = all.AddScanned(tree, nodes, protect.Files, protect.Folders, ct, read.Progress);
                    for (int i = 0; i < drives.Length; i++) all = InScan(all, tree, drives[i], version, whole[i].Takes, protect, ct, read.Progress);
                    return all;
                }, ct, whole);
            }, read: read);
            FocusAdded();
        }

        /// <summary>
        /// The list with more names in it, and with the folders they came with. What comes stands in the order things are added
        /// in, so a list sorted by a column is put back into that order first.
        /// </summary>
        static RenameList Joined(RenameList list, Func<RenameList, RenameList> add, CancellationToken ct, params AddedFolder[] folders)
        {
            list = list.AsAdded();
            int start = list.Count;
            list = add(list);
            return list.Count == start && folders.Length == 0 ? list : list.AddedWithFolders(start, folders, ct);
        }

        /// <summary>From a folder's menu: its files, added to the existing preview.</summary>
        public void TakeFolder(string folder)
        {
            if (StillRunning()) return;
            bool deep = _deep;
            var protect = Protect();
            var added = new AddedFolder(folder, FolderUse.Files | (deep ? FolderUse.Deep : FolderUse.None));
            var (scan, node) = HeldScan(folder);
            int version = scan?.Version ?? 0;
            var read = new PreviewRead();
            Change((list, ct) => Joined(list, all => scan != null ? InScan(all, scan, node, version, added.Takes, protect, ct, read.Progress)
                : Added(all, Array.Empty<string>(), new[] { folder }, deep, protect.Files, ct, protectDirectory: protect.Folders), ct, added), read: read);
            FocusAdded();
        }

        /// <summary>
        /// The scan that has this folder, where it is a large one: a hard disk takes minutes to open its folders one by one,
        /// and the scan has them at once. A small one is read, as that takes a moment and is what is there now.
        /// </summary>
        static (FileTree Tree, int Node) HeldScan(string folder)
        {
            var state = AppState.I;
            var scans = new[] { state.Tree }.Concat(state.Trees.Values.OrderByDescending(t => t.ScannedAt));
            foreach (var tree in scans)
            {
                if (tree == null || tree.LiveSession != null) continue;
                int node = tree.FindByPath(folder);
                if (node < 0 || !tree.IsAlive(node) || !tree.IsDir(node)) continue;
                return tree.Dirs[node] >= FindFilesDialog.ScanCountFolders || tree.Files[node] >= FindFilesDialog.ScanCountEntries ? (tree, node) : default;
            }
            return default;
        }

        /// <summary>What comes of a folder, from the scan that has it. (Whether it still is so is looked at behind the list.)</summary>
        static RenameList InScan(RenameList list, FileTree tree, int folder, int version, Func<bool, int, bool> takes,
            (Func<string, string> Files, Func<string, string> Folders) protect, CancellationToken ct, RenameList.ImportProgress progress)
        {
            var nodes = new List<int>();
            var pending = new Stack<(int Node, int Depth)>();
            if (!tree.Has(folder, NodeFlags.Junction)) pending.Push((folder, 1));
            int looked = 0;
            while (pending.Count > 0)
            {
                var (at, depth) = pending.Pop();
                bool files = takes(false, depth), folders = takes(true, depth), deeper = takes(false, depth + 1) || takes(true, depth + 1);
                foreach (int node in tree.Children(at))
                {
                    if ((++looked & 4095) == 0) { WorkPause.Point(ct); ct.ThrowIfCancellationRequested(); }
                    if (!tree.IsAlive(node) || tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata)) continue;
                    bool directory = tree.IsDir(node);
                    if (directory ? folders : files) nodes.Add(node);
                    if (deeper && directory && !tree.Has(node, NodeFlags.Junction)) pending.Push((node, depth + 1));
                }
            }
            if (tree.Version != version) throw new IOException(Words.Get("The scan changed. Select those items again."));
            return list.AddScanned(tree, nodes, protect.Files, protect.Folders, ct, progress);
        }

        /// <summary>Files sent over while a run is at work are not taken: the list in use is the run's.</summary>
        bool StillRunning()
        {
            if (_running) _main.Toast(Words.Get("A rename is in progress. Add these items when it finishes."));
            return _running;
        }

        /// <summary>Focus the selected rule's first visible field.</summary>
        void FocusRules() => Dispatcher.BeginInvoke(new Action(() =>
        {
            var box = FirstBox(EditorFields);
            if (box == null) return;
            box.Focus();
            box.SelectAll();
        }), DispatcherPriority.Input);

        /// <summary>Once what was added is listed, the keyboard is where Enter does what the button says: in the box of the rule that is open, or else on the first new name.</summary>
        async void FocusAdded()
        {
            int before = _list.Count;
            FocusRules();
            await _lastChange;
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_changing > 0 || !IsVisible || Keyboard.FocusedElement is TextBox || RulesPane.IsKeyboardFocusWithin) return;
                FocusRow(before >= _list.Count ? 0 : _view == null ? before : Math.Max(0, Array.FindIndex(_view, i => i >= before)));
            }), DispatcherPriority.Input);
        }

        /// <summary>Gives the row at this place the keyboard, without picking it.</summary>
        void FocusRow(int place)
        {
            if (place >= List.Items.Count) return;
            List.ScrollIntoView(_rows[place]);
            List.UpdateLayout();
            ((List.ItemContainerGenerator.ContainerFromIndex(place) as UIElement) ?? List).Focus();
        }

        static TextBox FirstBox(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is TextBox box && box.IsVisible) return box;
                var below = FirstBox(child);
                if (below != null) return below;
            }
            return null;
        }

        /// <summary>Add the paths themselves, as file or folder rows.</summary>
        internal void AddPaths(IList<string> paths, IList<FolderRead> known = null)
        {
            if (_running || paths.Count == 0) return;
            var protect = Protect();
            Change((list, ct) => Joined(list, all => Added(all, paths, Array.Empty<FolderPicks>(), known,
                protect.Files, ct, protect.Folders), ct), read: new PreviewRead());
            FocusAdded();
        }

        /// <summary>Add files or folder contents, reading each affected folder from disk.</summary>
        internal static RenameList Added(RenameList list, IList<string> files, IList<string> folders, bool deep,
            Func<string, string> protect, CancellationToken ct, bool allowDirectories = false, Func<string, string> protectDirectory = null)
        {
            if (files.Count > 0)
            {
                int before = list.Count;
                list = list.Plus(files, int.MaxValue, out _, allowDirectories, ct);
                if (list.Count > before) list.ReadAdded(before, protect, protectDirectory, ct);
            }
            foreach (string folder in folders)
            {
                var reads = RenameList.ReadWhole(folder, deep, protect, ct);
                list = list.AddFiles(reads, protect, protectDirectory, ct);
            }
            return list;
        }

        internal string SearchLocation { get; private set; }

        void Add_Click(object sender, RoutedEventArgs e) => AddItems();

        internal void AddItems(string folder = null, bool inside = false)
        {
            if (StillRunning()) return;
            RefreshNames();
            var choice = ScanSetDialog.AddItems(_main, folder ?? SearchLocation, null, deleting: false, includeSubfolders: _deep, names: _list);
            if (folder != null) choice.Search.IncludeFolder(folder, inside && !ScanSet.IsDriveRoot(folder) ? FolderUse.Files : null);
            if (!choice.Show() || _running) return;
            if (choice.Search.Source.Length > 0) SearchLocation = choice.Search.Source;
            Take(choice.Search.Result);
        }

        // What the picker, or the question asked about dropped folders, gave to add.
        void Take(FindFilesDialog.AddResult added)
        {
            if (added.UsesContents) _deep = added.Deep;
            var protect = Protect();
            var read = new PreviewRead(added.Scanned.Count == 1 && added.Parts.Count == 0 && added.Items.Length == 0
                ? added.Scanned[0].Nodes.Count : 0);
            Change((list, ct) =>
            {
                try
                {
                    return Joined(list, all =>
                    {
                        // Items of a scan are added from it. A folder no scan holds was read from the disk when its
                        // items were counted: they are added from that read, and the disk is not read for them again.
                        for (int k = 0; k < added.Scanned.Count; k++)
                        {
                            var part = added.Scanned[k];
                            if (part.Tree.Version != part.Version) throw new IOException(Words.Get("The scan changed. Select those items again."));
                            all = all.AddScanned(part.Tree, part.Nodes, protect.Files, protect.Folders, ct, read.Progress);
                            // (each part counts from the start; after the last one the counts stay, as nothing is left to count)
                            if (k < added.Scanned.Count - 1 || added.Parts.Count + added.Items.Length > 0) read.Progress = new RenameList.ImportProgress();
                        }
                        return Added(all, added.Items, added.Parts, added.Known, protect.Files, ct, protect.Folders, read.Progress);
                    }, ct, added.Chosen.ToArray());
                }
                finally { added.Release(); }
            }, read: read);
            FocusAdded();
        }

        /// <summary>Paths, and folders already read from the disk: the paths as rows of their own, then what each
        /// read folder gives - entries of its own, all its files. <paramref name="known"/> holds what was read, so
        /// nothing in it is read again.</summary>
        internal static RenameList Added(RenameList list, IList<string> items, IList<FolderPicks> folders, IList<FolderRead> known,
            Func<string, string> protect, CancellationToken ct, Func<string, string> protectDirectory, RenameList.ImportProgress progress = null)
        {
            int fresh = list.Count;
            if (items.Count > 0)
            {
                list = list.Plus(items, int.MaxValue, out _, allowDirectories: true, ct);
                // A row whose folder is one of those read waits: it is checked with what that folder gives.
                if (list.Count > fresh)
                {
                    var later = new FolderRead[folders.Count];
                    for (int k = 0; k < later.Length; k++) later[k] = folders[k].Read;
                    list.ReadAdded(fresh, protect, protectDirectory, ct, known, later);
                }
            }
            return list.With(folders, fresh, known, protect, protectDirectory, ct, progress);
        }

        /// <summary>Names are being changed: the list takes nothing until that is done.</summary>
        internal bool Running => _running;

        /// <summary>Dropped or pasted on the page. Files go straight in. With a folder among them, renaming it
        /// could mean its own name or what is inside it, so that is asked first.</summary>
        internal async void TakeDropped(IList<string> paths)
        {
            if (paths.Count == 0 || StillRunning()) return;
            using var reading = Loading.Begin(this, Words.Get("Checking items to rename"), delayBar: true);
            List<FolderRead> known;
            (string Path, bool Folder)[] found;
            try
            {
                (known, found) = await Task.Run(() => FindFilesDialog.CheckPaths(paths, default, dropped: true));
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                if (!_main.IsClosed) _main.Toast(string.Format(Words.Get("The items could not be read: {0}"), ex.Message), kind: NoteKind.Failure);
                return;
            }
            reading.Dispose();
            if (_running || _main.IsClosed) return;
            if (known != null || !found.Any(item => item.Folder))
            {
                AddPaths(paths, known);
                return;
            }
            var choice = ScanSetDialog.AddDropped(_main, found, _list, _dropUse);
            if (!choice.Show() || _running) return;
            _dropUse = choice.Search.Rule;   // the same answer is offered for the next folders dropped
            Take(choice.Search.Result);
        }

        static FolderUse _dropUse = FolderUse.Self;

        void Clear_Click(object sender, RoutedEventArgs e)
        {
            if (_running || _build != null) return;
            ShowOnly(Only.All);
            bool large = _list.Count >= 100000;
            RenameList was = null;
            bool preview = _previewAgain || _done?.Count > 0 && !LeftOthers;
            Change((list, ct) => { was = list; return RenameList.Empty; });
            var protect = Protect();
            _main.Toast(ToolList.Cleared, Words.Get("Undo"), () =>
            {
                // (what was added since stays, after it)
                if (_running) return;
                _previewAgain |= preview;
                Change((list, ct) => was.RestoreWith(list, protect.Files, protect.Folders, ct));
            }, gone: () =>
            {
                was = null;   // (it holds the names, and nothing after it frees the memory of a drive's)
                if (large) _main.TidyUpLater();
            });
        }

        void Page_DragOver(object sender, DragEventArgs e)
        {
            DropPointer.Say(e, !_running && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None, Words.Get("Add to the list"));
        }

        void Page_Drop(object sender, DragEventArgs e)
        {
            if (FileDrop.Read(e.Data) is string[] paths) TakeDropped(paths);
            e.Handled = true;
        }

        // ------------------------------------------------------------------ the list changes

        /// <summary>
        /// A change of the list: worked out on another thread (it may read the disk) from the list as it then is, and
        /// put in place when done.  One at a time, in the order asked for, so none is lost to another.
        /// </summary>
        /// <param name="work">Gives the new list.</param>
        /// <param name="sameFiles">The same files in the same order (only what is known of them changed): the rows stay.</param>
        /// <param name="sorted">The order is the one a column header asked for, or that of before: its arrow stays.</param>
        /// <param name="read">Counters for a stoppable scan import or refresh, shared with the workers.</param>
        /// <param name="orderResult">After a run, only the displayed order changes. Keep the result and its retry list intact.</param>
        async void Change(Func<RenameList, CancellationToken, RenameList> work, bool sameFiles = false, bool sorted = false, PreviewRead read = null,
            (string Name, string Folder) next = default, Func<int[], int[]> orderResult = null)
        {
            using var loading = read == null ? Loading.Begin(this, Words.Get("Updating the list"), delayBar: true) : null;
            _addingStopped = false;
            var result = orderResult == null ? default : (Outcome: _done, View: _view);
            if (orderResult == null && LeftOthers)
            {
                // whatever leaves the result of a run that was stopped leaves its finished names out
                var (at, state, stopped, then) = (_list, _shown.State, _done, work);
                work = (list, ct) =>
                {
                    if (!ReferenceEquals(list, at)) return then(list, ct);
                    list = list.LeaveOut(Finished(state), ct);
                    stopped.FinishedGone = true;
                    return then(list, ct);
                };
                sameFiles = false;
            }
            if (read != null) Build(read);
            // While names are being added, all that changes the list goes into what is built, and ends with it.
            var build = _build;
            StopCheck();
            var before = _lastChange;
            var done = new TaskCompletionSource<bool>();
            _lastChange = done.Task;
            _changing++;
            if (orderResult == null) ShowState();
            else ShowStrip();   // the result is unchanged, only Retry and Undo have to wait
            await before;
            await _lastCheck;   // (it changes the list in place)
            try
            {
                if (build?.Stop.IsCancellationRequested == true) return;
                if (orderResult != null)
                {
                    // Keep Retry and Undo out of a sort. A later click, another
                    // result or a change of status filter supersedes this one.
                    bool CurrentOrder() => _lastChange == done.Task && _done == result.Outcome && _view == result.View && !_main.IsClosed;
                    // Take a burst of queued clicks together.
                    await Dispatcher.Yield(DispatcherPriority.Input);
                    if (!CurrentOrder()) return;
                    var order = await Task.Run(() => orderResult(result.View));
                    if (!CurrentOrder()) return;
                    _view = order;
                    NewRows(default);
                    return;
                }
                var from = build?.List ?? _list;
                var made = build == null ? await Task.Run(() => FilterIgnored(work(from, CancellationToken.None))) : await Work(build, from, work);
                if (_running || ReferenceEquals(made, from)) return;
                if (build == null)
                {
                    if (!sameFiles && !sorted) _sort.Set(null, false);
                    SetList(made, sameFiles, next);
                    return;
                }
                build.List = made;
                build.Reordered |= !sameFiles && !sorted;
                build.Sorted |= sorted;
            }
            catch (OperationCanceledException) when (build?.Stop.IsCancellationRequested == true) { }
            catch (Exception ex) { _main.Toast(string.Format(Words.Get("The items could not be read: {0}"), ex.Message), kind: NoteKind.Failure); }
            finally
            {
                _changing--;
                if (read != null) build?.Parts.Remove(read);
                // Only a header click already in the queue can still refer to the unsorted list.
                if (_changing == 0)
                {
                    _sorted = default;
                    Built();
                    CheckBehind();
                }
                done.SetResult(true);
                if (orderResult != null && _done == result.Outcome) ShowStrip();
                else ShowState();
            }
        }

        internal void ExclusionsChanged()
        {
            _protection = default;
            if (!_running && _list.Count > 0 && IgnoredPaths.Current.Active)
                Change((list, ct) => list, sorted: true);
        }

        static RenameList FilterIgnored(RenameList list, CancellationToken ct = default)
        {
            var rules = IgnoredPaths.Current;
            if (!rules.Active || list.Count == 0) return list;
            var excluded = new List<int>();
            var folders = new (bool All, bool Some)[list.Folders.Length];
            bool any = false;
            for (int f = 0; f < folders.Length; f++)
            {
                if ((f & 255) == 0) { WorkPause.Point(ct); ct.ThrowIfCancellationRequested(); }
                string path = list.Folders[f].Path;
                folders[f] = (rules.Hides(path), rules.Below(path));
                any |= folders[f].All || folders[f].Some;
            }
            if (!any) return list;
            for (int i = 0; i < list.Count; i++)
            {
                if ((i & 1023) == 0) { WorkPause.Point(ct); ct.ThrowIfCancellationRequested(); }
                var folder = folders[list.Folder[i]];
                if (folder.All || folder.Some && rules.Block(list.PathOf(i), list.IsDirectory(i)) != null) excluded.Add(i);
            }
            return list.Without(excluded, ct);
        }

        /// <param name="lead">The name to pick in it, where that is not the one picked now.</param>
        void SetList(RenameList list, bool sameFiles, (string Name, string Folder) lead = default)
        {
            int oldCount = _list.Count;
            _protection = default;
            // A drive-sized list can leave gigabytes on the heap with no more allocations to trigger a
            // collection. A preview still in flight holds the old arrays until it has finished.
            if (oldCount >= 100000 && list.Count == 0) _tidyAfterPreview = true;
            if (lead.Name == null) lead = Lead;
            _list = list;
            if (list.Count == 0) _previewAgain = false;
            else if (_done != null) _previewAgain = _done.Count > 0 && !_done.FinishedGone;
            _done = null;
            if (NameFilter.Text.Trim().Length > 0 || _filtering || _included != null) FilterFiles(lead, changedList: true);
            else
            {
                if (!sameFiles || oldCount != list.Count) _shown = null;
                ShowRows(sameFiles && oldCount == list.Count, lead);
                Replan();
            }
            _usesChanged?.Invoke();
            CheckBehind();
        }

        /// <summary>The name the keyboard is on, and the folder it is in: found again after the list changed.</summary>
        (string Name, string Folder) Lead => List.SelectedItem is Row { Index: int i } && i >= 0 && i < _list.Count ? (_list.Name[i], _list.Folders[_list.Folder[i]].Path) : default;

        int[] _included;
        /// <summary>The added folders without a name in the list that the filter finds: their headings stay too.</summary>
        HashSet<int> _bare;
        bool _filtering;
        string _filterProblem;
        CancellationTokenSource _filterEdit;
        readonly TypingPace _filterPace = new TypingPace(140);

        /// <param name="lead">The name to pick in the list, where that is not the one picked now.</param>
        /// <param name="changedList">Apply the existing filter to new rows without waiting for typing to stop.</param>
        async void FilterFiles((string Name, string Folder) lead = default, bool changedList = false)
        {
            if (_running) { if (_quiet) _editedWhileChecking = true; return; }
            if (_planHeld) { _filtering = true; return; }   // TakeOver will read the filter once the rows are ready.
            if (_done != null) { LeaveResult(); return; }   // (which comes here again with the list)
            _exampleVersion++;
            _planAgain = false;
            _planStop?.Cancel();
            _filterEdit?.Cancel();
            using var edit = _filterEdit = new CancellationTokenSource();
            var list = _list;
            var text = NameFilter.Text.Trim();
            var filter = NameFilter.ReadQuery();
            if (lead.Name == null) lead = Lead;
            _shown = null;
            _filtering = true;
            ShowState();
            try
            {
                int[] matches = null;
                HashSet<int> bare = null;
                if (filter.Problem != null || (text.Length > 0 && list.Count == 0 && list.Added.Length == 0)) matches = Array.Empty<int>();
                else if (text.Length > 0)
                {
                    // Debounce keystrokes. A new list needs its rows straight away.
                    if (!changedList) await _filterPace.Pause(edit.Token);
                    using var filtering = Loading.Begin(this, Words.Get("Filtering renamed items"), delayBar: true);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var heads = Headings(list);
                    (matches, bare) = await Task.Run(() => (Matching(list, heads, filter, edit.Token), Bare(list, heads, filter)), edit.Token);
                    _filterPace.Took(clock.ElapsedMilliseconds, finished: !edit.IsCancellationRequested);
                }
                if (edit.IsCancellationRequested || list != _list) return;
                (_included, _bare) = (matches, bare);
                _filterProblem = filter.Problem;
                _filtering = false;
                ShowRows(sameFiles: false, lead);
                Replan();
            }
            catch (OperationCanceledException) { }
            finally { if (_filterEdit == edit) _filterEdit = null; }
        }

        /// <summary>What the headings are called, by the numbers of their folders; null for a list without. (A drive's name is known to the window's thread.)</summary>
        internal static string[] Headings(RenameList list) => list.Added.Length == 0 ? null : Enumerable.Range(0, list.Added.Length + 1).Select(n => HeadingOf(list, n)).ToArray();

        internal static int[] Matching(RenameList list, string[] headings, NameSearch.Query filter, CancellationToken stop)
        {
            bool readKind = filter.ReadsSize || filter.ReadsKind;
            // The name of an added folder finds all that came with it, also while a sorted list has no headings: another order is not to rename other files.
            var asked = headings == null || list.AddedWith == null ? null : Array.ConvertAll(headings, heading => NameSearch.Asked(filter, heading));
            if (asked != null && Array.TrueForAll(asked, heading => heading == null)) asked = null;
            return NameSearch.Matching(filter, list.Count, (int i, ref NameSearch.Row row) =>
            {
                row.Name = filter.ReadsName ? list.Name[i] : "";
                if (readKind) row.IsFolder = list.IsDirectory(i);
                if (filter.ReadsSize && !row.IsFolder) row.Size = list.Size[i];
                if (filter.ReadsDate) row.Modified = list.Modified[i];
                if (filter.LooksAtPaths) row.Folder = list.Folders[list.Folder[i]].Path;
                if (asked != null) row.Heading = asked[list.AddedWith[i]];
            }, stop);
        }

        internal static HashSet<int> Bare(RenameList list, string[] headings, NameSearch.Query filter)
        {
            if (headings == null) return null;
            var has = list.NamesByFolder();
            HashSet<int> found = null;
            for (int n = 1; n < has.Length; n++)
                if (has[n] == 0 && NameSearch.Matches(new NameSearch.Row { Name = headings[n], Folder = System.IO.Path.GetDirectoryName(list.Added[n - 1].Path) ?? "", Size = -1, IsFolder = true }, filter))
                    (found ??= new HashSet<int>()).Add(n);
            return found;
        }

        /// <summary>Every folder read again. Needed only when a listed folder has its earlier name back: what is inside is found under it again.</summary>
        void ReadAgain()
        {
            var protect = Protect();
            Change((list, ct) => list.Count == 0 ? list : list.Refresh(protect.Files, protect.Folders, ct, null), sameFiles: true);
        }

        /// <summary>From what a run or an undo did to what is there now: the rules on the names as they are, and the disk asked about them.</summary>
        void ShowNow()
        {
            if (_list.Count == 0) { _done = null; ShowState(); return; }
            SetList(_list, sameFiles: true);
            CheckList(again: true);
        }

        /// <summary>The last order a header click made, and the list it was made from (set by the sort itself).</summary>
        (RenameList Result, RenameList From) _sorted;

        /// <summary>A click on a column header puts the list in that order (numbers follow the list).</summary>
        void SortBy(string key, bool descending)
        {
            if (_running || _build != null || _list.Count < 2) return;
            var plan = _shown;
            if (_done != null)
            {
                // what a run did keeps the order the names were numbered in: only the rows change places
                int[] Ordered(int[] view) => Order(plan.List, plan, key, descending,
                    (int[])view?.Clone() ?? ParallelSort.Positions(plan.List.Count));
                if ((_view?.Length ?? plan.List.Count) >= ParallelSort.Min)
                    Change(work: null, orderResult: Ordered);
                else
                {
                    _view = Ordered(_view);
                    NewRows(default);
                }
                return;
            }
            var at = _list;
            Change((list, ct) =>
            {
                if (!ReferenceEquals(list, at))
                {
                    // A click made while the one before it was still being sorted (a quick second click reverses the
                    // order) finds that order on screen: the same files, nothing else changed - it sorts the list both
                    // clicks saw.  Anything else that changed in between means the click was on another list.
                    var last = _sorted;
                    if (!ReferenceEquals(list, last.Result) || !ReferenceEquals(last.From, at)) return list;
                    list = at;
                }
                var order = new int[list.Count];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                var result = list.Sorted(Order(list, plan != null && ReferenceEquals(plan.List, list) ? plan : null, key, descending, order, ct));
                _sorted = (result, list);
                return result;
            }, sorted: true);
        }

        // Names that compare the same keep the order they were in; a long list is sorted on all cores.
        static int[] Order(RenameList list, RenamePlan plan, string key, bool descending, int[] order, CancellationToken ct = default)
        {
            var logical = Organizer.LogicalComparer.Instance;
            Comparison<int> by = key switch
            {
                "changed" => (a, b) => list.Modified[a].CompareTo(list.Modified[b]),
                "folder" => (a, b) => string.Compare(list.Folders[list.Folder[a]].Path, list.Folders[list.Folder[b]].Path, StringComparison.OrdinalIgnoreCase),
                "kind" => (a, b) => list.IsDirectory(b).CompareTo(list.IsDirectory(a)),
                "new" when plan != null => (a, b) => logical.Compare(plan.NewName?[a] ?? list.Name[a], plan.NewName?[b] ?? list.Name[b]),
                "state" when plan != null => (a, b) => Rank(plan.State[a]).CompareTo(Rank(plan.State[b])),
                _ => (a, b) => logical.Compare(list.Name[a], list.Name[b]),
            };
            int Compare(int a, int b)
            {
                int c = by(a, b);
                return c != 0 ? (descending ? -c : c) : a.CompareTo(b);
            }
            // A second click often reverses the displayed order. Remember ties
            // while checking, so equal names need no second comparison with Windows.
            if (order.Length < 2) return order;
            bool reverse = Compare(order[0], order[order.Length - 1]) > 0;
            bool down = reverse != descending;
            var ties = new Lazy<bool[]>(() => new bool[order.Length]);
            bool Follows(int i)
            {
                int a = order[i - 1], b = order[i];
                int c = by(a, b);
                if (c != 0) return (c > 0) == down;
                if (reverse) ties.Value[i] = true;
                return a < b;
            }
            if (!ParallelSort.Ordered(0, order.Length, Follows, ct)) ParallelSort.Sort(order, Compare);
            else if (reverse)
            {
                var tied = ties.IsValueCreated ? ties.Value : Array.Empty<bool>();
                for (int i = 1; i < tied.Length; i++)
                {
                    if (!tied[i]) continue;
                    int first = i - 1;
                    while (i + 1 < tied.Length && tied[i + 1]) i++;
                    Array.Reverse(order, first, i - first + 1);
                }
                Array.Reverse(order);
            }
            return order;
        }

        // what needs a look first, then what stays, then what changes
        static int Rank(FileState s) => NeedsLook(s) ? 0 : s == FileState.Protected ? 1 : s == FileState.Numbered ? 2 : RenamePlan.WillRename(s) || s == FileState.Renamed ? 4 : 3;

        /// <summary>The order the names were added in again, with their folders over them.</summary>
        void SortAsAdded() => Change((list, ct) => list.AsAdded());

        // An empty folder can have a heading row without a name. During a filter
        // the visible rows can still belong to the previous list.
        bool CanPickNames => !_filtering && (_view?.Length ?? _list.Count) > 0 && _rows?.Count > 0;

        IEnumerable<int> Picked() => !CanPickNames ? Enumerable.Empty<int>() : _view == null ? List.PickedPlaces() : List.PickedPlaces().Select(place => _view[place]);

        /// <summary>The name that is picked once others are gone from the list: the one below them, or above them at the end.</summary>
        (string Name, string Folder) After((int From, int To) last)
        {
            int place = last.To + 1 < _rows.Count ? last.To + 1 : last.From - 1;
            if (place < 0) return default;
            int i = _view?[place] ?? place;
            return i < _list.Count ? (_list.Name[i], _list.Folders[_list.Folder[i]].Path) : default;
        }

        /// <summary>Takes the names picked off the list, or all the others.  Nothing on the disk changes.</summary>
        void RemovePicked(bool others = false)
        {
            if (_running || !CanPickNames || _build != null) return;
            int picked = List.PickedCount;
            if (picked == 0 || (others && picked == _list.Count && !LeftOthers)) return;
            // Ctrl+A is one range even on a drive-sized list. Expand it off the window thread.
            var ranges = List.PickedRanges();
            var next = others ? default : After(ranges[ranges.Length - 1]);
            var view = _view;
            var at = _list;
            var state = LeftOthers ? _shown.State : null;
            if (state != null) _done = null;   // (the names it finished leave with these)
            Change((list, ct) =>
            {
                if (!ReferenceEquals(list, at)) return list;
                var had = list.NamesByFolder();
                // No folder left to refresh means no need to remember the discarded names.
                // A folder added empty must keep its heading.
                if (!others && picked == list.Count && Array.IndexOf(had, 0, 1) < 0) return RenameList.Empty;
                var gone = new int[others ? list.Count - picked : picked];
                var keep = others ? new bool[list.Count] : null;
                int written = 0;
                foreach (var (from, to) in ranges)
                    for (int i = from; i <= to; i++)
                    {
                        int row = view?[i] ?? i;
                        if (others) keep[row] = true;
                        else gone[written++] = row;
                    }
                if (others)
                    for (int i = 0; i < keep.Length; i++)
                        if (!keep[i]) gone[written++] = i;
                list = list.LeaveOut(state == null ? gone : gone.Union(Finished(state)).ToArray(), ct);
                var has = list.NamesByFolder();
                // a folder leaves with the last of its names
                return list.Added.Length == 0 ? list : list.WithoutFolders(n => had[n] > 0 && has[n] == 0, ct);
            }, sorted: true, next: next);
        }
    }
}
