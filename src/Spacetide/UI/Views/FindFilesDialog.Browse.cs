using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Where the list is: the open folder, what it shows, and how to move. With no search and no filter the list
    // holds what is directly in the open folder. A search or filter lists every match below it. Without a scan the
    // folder is read from the disk, one level at a time.
    internal sealed partial class FindFilesDialog
    {
        int _batchesMade;
        string _at;                       // the open folder, or null at the list of locations
        Row _hereRow;
        NameSearch.FolderScope _sized;    // the open folder's entries within the size filter, kept while a name is typed
        List<int> _hits;
        List<PlaceFinder.Found> _found;   // locations, or what was found without a scan
        PlaceFinder.Found[] _tops;        // the drives, or the parts of the location, once they were read
        DriveWatch _drives;               // while they are listed
        NameSearch.Query _marks;          // what is marked in the names
        string _reveal;                   // a path to go to in the list that is being read
        bool _byHeading;                  // a heading was clicked for what was found; until then the best match is first
        int _total;                       // how much it found, also what is not listed
        long _largest;                    // the size of the largest item listed
        bool _shared;                     // a further name of a file is listed: "Shared" stands there for its size
        int _version;
        bool _searching;

        static string Top(string source)
        {
            if (string.IsNullOrEmpty(source) || ScanSet.IsSet(source)) return null;
            try { return ScanEngine.NormalizePath(source); }
            catch { return source; }
        }

        static string ParentOf(string path) => FolderContents.ParentOf(path);

        /// <summary>This folder, or while it is not there the next one above it, up to the top of the location.</summary>
        static string Nearest(string at, string source, Func<string, bool> there) => FolderContents.Nearest(at, Top(source), there);

        /// <summary>Opens the folder this is in and goes to its row, if it is in the location on show. Another location is not opened
        /// for it: what was pasted stands among the items to add either way.</summary>
        void Reveal(string path)
        {
            string parent = ParentOf(path);
            if (parent == null ? Source.Length == 0 : ScanSet.Parts(Source).Any(part => ScanSet.Contains(part, parent)))
            {
                _reveal = path;
                GoTo(parent);
            }
            else if (PickFrame.PathsIn(Names.Text) != null) Names.Clear();
        }

        int NodeAt(string path)
        {
            if (_tree == null || path == null) return -1;
            int node = _tree.FindByPath(path);
            return node >= 0 && _tree.IsAlive(node) && _tree.IsDir(node) ? node : -1;
        }

        void Up_Click(object sender, RoutedEventArgs e) => GoUp();

        void AddHere_Click(object sender, RoutedEventArgs e)
        {
            if (_hereRow != null) Mark(new[] { _hereRow }, !_hereRow.Marked);
        }

        /// <summary>The open folder by its name, or the location at its top.</summary>
        string Here => _at != null ? ScanSet.IsDriveRoot(_at) ? LocationButton.DriveName(_at) : ScanSet.ShortName(_at) :
            Source.Length == 0 ? Words.Get("This PC") : LocationButton.Label(Source);

        void ShowHere()
        {
            string at = _at;
            Up.IsEnabled = at != null || Source.Length > 0 && !LocationButton.CoversThisPc(Source);
            int node = NodeAt(at);
            _hereRow = at == null ? null : node >= 0 ? NewRow(new Pick(_tree, node, _tree.Version), 0) :
                NewRow(new PlaceFinder.Found { Path = at, Folder = true, Drive = ScanSet.IsDriveRoot(at) }, 0);

            var way = new List<(string Text, string Path, Action Go)>();
            for (string path = at; path != null; path = ParentOf(path))
            {
                string folder = path, above = ParentOf(path);
                // Within the location a folder is opened. One above it is a location of its own.
                bool within = ScanSet.Parts(Source).Any(part => ScanSet.Contains(part, folder));
                way.Add((above == null ? LocationButton.DriveName(folder) : ScanSet.ShortName(folder), folder, within ? () => GoTo(folder) : () => Load(folder)));
            }
            if (ScanSet.IsSet(Source)) way.Add((LocationButton.Label(Source), ScanSet.Describe(Source), () => GoTo(null)));
            if (!LocationButton.CoversThisPc(Source)) way.Add((Words.Get("This PC"), null, () => Load("")));
            Crumbs.Show(way);
            Whole.SearchedPlace = Here;
            UpdateRows();
        }

        void Open(Row row)
        {
            if (!row.IsFolder) return;
            // A drive opened from This PC becomes the location, so an existing scan of it is used.
            if (_at == null && Source.Length == 0) Load(row.Path);
            else GoTo(row.Path);
        }

        void GoTo(string path)
        {
            _at = path;
            _sized = null;
            ShowHere();
            _clearingFilters = true;
            try { Names.Clear(); }
            finally { _clearingFilters = false; }
            Filter(debounce: false);
            Files.Focus();
        }

        void GoUp()
        {
            if (_at == null)
            {
                if (Source.Length > 0) Load("");
                return;
            }
            string top = Top(Source), parent = ParentOf(_at);
            // Above the location itself: look in its parent, or in This PC above a drive.
            if (top != null && PlaceFinder.SamePath(_at, top)) Load(parent ?? "");
            else if (top == null && (parent == null || ScanSet.Parts(Source).Any(part => PlaceFinder.SamePath(part, _at)))) GoTo(null);
            else GoTo(parent);
        }

        void ListKey(object sender, KeyEventArgs e)
        {
            var key = Reading.Along(e.Key);
            if (key is Key.Back or Key.Left)
            {
                e.Handled = true;
                GoUp();
            }
            // (Enter is the button's, once something is picked)
            else if ((key == Key.Right || key == Key.Enter && _entries.Count == 0) && Files.PickedCount == 1 && Files.SelectedItem is Row { IsFolder: true } row)
            {
                e.Handled = true;
                Open(row);
            }
            else if (key == Key.Space && Files.SelectedItem is Row current)
            {
                e.Handled = true;
                MarkFrom(current, !current.Marked);
            }
        }

        void ListDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(ListSelection.DoubleClicked(Files, e) is Row row)) return;
            e.Handled = true;
            if (row.IsFolder) Open(row);
            else Mark(new[] { row }, !row.Marked);
        }

        void OpenRow_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button { DataContext: Row row })) return;
            e.Handled = true;
            Open(row);
        }

        // A heading was clicked. What was found without a scan is at hand, unless it is more than is listed.
        void Sort(string key, bool descending)
        {
            _byHeading = true;
            if (_tree != null || !_searching || _found == null || _total > PlaceFinder.Most) Filter(debounce: false);
            else InOrder();
        }

        // What was found without a scan, in the order of the heading.
        void InOrder()
        {
            _sort.Applies = true;
            PlaceFinder.Sort(_found, _sort.Key, _sort.Descending);
            var items = _found;
            SetRows(new LazyRows<Row>(items.Count, i => NewRow(items[i], i), row => row.Place));
        }

        void AddAll_Click(object sender, RoutedEventArgs e) => AddWholeList();

        void Reset()
        {
            _hits = null;
            _found = null;
            _marks = null;
            _drives?.Close();
            _drives = null;
            Empty.Text = "";
            AddAll.Visibility = Visibility.Collapsed;
            _took.Show(null);
            SetRows(null);
        }

        async void Filter(bool debounce = true)
        {
            if (_clearingFilters) return;
            string name = Names.Text.Trim();
            // The box above shows what is searched for. The chips name the filters.
            Filtered.Show(ClearFilters,
                (_kind == NameSearch.Kind.Files ? Words.Get("Files only") : _kind == NameSearch.Kind.Folders ? Words.Get("Folders only") : null, () => Kinds.Choices[0].IsChecked = true, null),
                (Sizes.FilterLabel, Sizes.ClearFilter, null));
            _typing?.Cancel();
            if (_hits != null && _tree != null && _tree.Version != _version) { Load(Source); return; }
            Reset();
            var tree = _tree;
            if (_closed) return;
            var kind = _kind;
            bool anyName = name.Length == 0;
            var query = anyName ? new NameSearch.Query(kind == NameSearch.Kind.Files ? "file:" : "*") : Names.ReadQuery();
            Status.Text = "";
            bool valid = Sizes.TryRange(out long min, out long max);
            if (query.Problem != null || !valid || PickFrame.PathsIn(name) != null)
            {
                Empty.Text = query.Problem ?? Words.Get(valid ? "Press Enter to add this path." : SizePicker.InvalidSize);
                return;
            }
            bool searching = !anyName || kind != NameSearch.Kind.All || min != 0 || max != long.MaxValue;
            string at = _at, source = Source, order = !searching && _sort.Key == "where" ? "name" : _sort.Key;
            bool descending = _sort.Descending;
            int[] roots = _roots;
            int folder = NodeAt(at);
            if (tree != null && at != null && folder < 0)
            {
                Empty.Text = Words.Get("This folder is not in the scan. Choose Refresh scan, or go up one folder.");
                return;
            }
            int version = tree?.Version ?? 0;
            using var edit = _typing = new CancellationTokenSource();
            _byHeading &= searching;
            using var loading = Loading.Begin(_window, Words.Get(searching ? PlaceFinder.Of(kind, "Finding matching files…", "Finding matching folders…", "Finding matching items…") : "Opening the folder…"), report: false, delayBar: true);
            long largest = 0;
            bool shared = false;
            try
            {
                if (debounce) await _pace.Pause(edit.Token);
                edit.Token.ThrowIfCancellationRequested();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                if (!anyName) _marks = query;
                if (tree == null)
                {
                    if (at != null && !searching)
                    {
                        var disk = await Task.Run(() => new DiskContents(at, order, descending, edit.Token), edit.Token);
                        if (!edit.IsCancellationRequested && !_closed) Show(disk.Count, disk: disk);
                        return;
                    }
                    if (at == null)
                    {
                        if (source.Length == 0)
                        {
                            // (one that comes, goes or wakes is listed anew for as long as this list is on show)
                            var drives = _drives = new DriveWatch();
                            drives.FollowLetters();
                            await drives.Began;
                            if (edit.IsCancellationRequested || _closed) return;
                            drives.Changed += () => { if (_drives == drives && !_closed) List(); };
                        }
                        List();
                        if (!searching) return;
                    }
                    var places = at != null ? new[] { at } : Array.ConvertAll(_tops, top => top.Path);
                    // (what was typed is looked for again with what is new, as long as the keyboard is with it)
                    await PlaceFinder.OpenSaved(places, () => { if (!_closed && _tree == null && Names.IsFocused && Names.Text.Trim().Length > 0) Filter(debounce: false); });
                    edit.Token.ThrowIfCancellationRequested();
                    var finder = new PlaceFinder(places, query, kind, min, max);
                    await finder.List(_byHeading ? order : null, descending, Status, _pace, (found, first) =>
                    {
                        if (!first) _found.AddRange(found);
                        else
                        {
                            // (a drive is found by its own name too)
                            _found = found;
                            if (at == null && kind != NameSearch.Kind.Files && min == 0 && max == long.MaxValue)
                                _found.InsertRange(0, _tops.Where(top => NameSearch.Matches(top.Name, query, -1, 0, null, true) && !found.Exists(one => PlaceFinder.SamePath(one.Path, top.Path))));
                        }
                        _total = finder.Total;
                        Show(_found.Count, grown: !first);
                    }, edit);
                    if (edit.IsCancellationRequested || _closed) return;
                    _took.Show(clock.Elapsed);   // (all of it, not only what the scans had)
                    if (_byHeading && finder.Unscanned.Count > 0) InOrder();
                    if (_found.Count == 0) (Empty.Text, Status.Text) = (PlaceFinder.None(kind), finder.Dated);
                    return;
                }
                var sized = _sized;
                var hits = await Task.Run(() =>
                {
                    List<int> list;
                    if (searching)
                    {
                        if (sized == null)
                        {
                            var within = folder >= 0 ? NameSearch.FolderScope.ForFolder(tree, folder) :
                                NameSearch.FolderScope.ForFolder(tree, roots);
                            sized = ToolFileSource.BySize(tree, within, min, max, edit.Token);
                        }
                        list = NameSearch.FindIn(tree, sized, query, kind, int.MaxValue, out _, edit.Token, order switch
                        {
                            "name" => NameSearch.Order.Name, "where" => NameSearch.Order.Folder, "changed" => NameSearch.Order.Changed, _ => NameSearch.Order.Size
                        }, descending);
                    }
                    else list = Contents(tree, folder, roots, order, descending, edit.Token);
                    if (searching && order == "files") list = PlaceFinder.ByFiles(tree, list, descending);
                    foreach (int node in list)
                    {
                        largest = Math.Max(largest, tree.MetricOf(node));
                        shared |= tree.Has(node, NodeFlags.LinkDuplicate);
                    }
                    clock.Stop();
                    return list;
                }, edit.Token);
                _pace.Took(clock.ElapsedMilliseconds, finished: !edit.IsCancellationRequested);
                if (edit.IsCancellationRequested || _closed) return;
                if (version != tree.Version) { Load(Source); return; }
                _sized = sized;
                _version = version;
                _hits = hits;
                Show(hits.Count);

                void List()
                {
                    var listed = LocationsOf(source, _drives?.All);
                    _tops = listed.ToArray();
                    if (searching) return;
                    _found = listed;
                    Show(listed.Count);
                }

                void Show(int count, bool grown = false, DiskContents disk = null)
                {
                    if (tree != null || !searching) _took.Show(searching ? clock.Elapsed : null);
                    _largest = tree != null ? largest : disk != null ? disk.Largest : _found.Count == 0 ? 0 : _found.Max(item => item.Drive ? 0 : item.Size);
                    _searching = searching;
                    SizeColumn.Header = Words.Get(tree == null || tree.Metric == SizeMetric.Logical ? "Size" : "On disk");   // (measured as in Explore; a folder listed from the disk tells only sizes)
                    _sort.Applies = tree != null || (searching ? _byHeading : at != null);
                    _sort.UpdateHeaders();
                    AddAll.Visibility = searching && tree != null && count > 0 ? Visibility.Visible : Visibility.Collapsed;
                    // (how many files a folder holds only a scan says, and where it is only the list of what was found has to)
                    var columns = new List<GridViewColumn> { MarkColumn, NameColumn, SizeColumn };
                    if (tree != null) columns.Add(FilesColumn);
                    if (searching) columns.Add(WhereColumn);
                    columns.Add(ChangedColumn);
                    columns.Add(StatusColumn);
                    bool refit = _shared != shared;
                    _shared = shared;
                    _widths.Show(columns, new[] { FilesColumn, ChangedColumn }.Intersect(columns), refit);
                    if (tree != null || !searching)
                    {
                        Status.Text = count == 0 ? "" : searching ? PlaceFinder.Counted(kind, count) : count == 1 ? Words.Get("1 item") : string.Format(Words.Get("{0} items"), count.ToString("N0"));
                        // an empty list says why in its middle, where there is room for it
                        Empty.Text = count > 0 ? "" : searching ? Words.Get(PlaceFinder.Of(kind, "No matching files in this location.", "No matching folders in this location.", "No matching items in this location."))
                            : at != null ? Words.Get("This folder is empty.") : source.Length == 0 ? Words.Get("No local drives are ready.") : "";
                    }
                    var (nodes, items) = (_hits, _found);
                    SetRows(tree == null ? new LazyRows<Row>(count, i => NewRow(disk != null ? disk[i] : items[i], i), row => row.Place)
                        : new LazyRows<Row>(count, i => NewRow(new Pick(tree, nodes[i], version), i), row => row.Place), grown);
                    if (_reveal is not string path || searching) return;
                    _reveal = null;
                    int place = tree != null ? nodes.IndexOf(tree.FindByPath(path)) : disk != null ? disk.Find(path) : items.FindIndex(item => PlaceFinder.SamePath(item.Path, path));
                    if (place < 0) return;
                    Files.PickOne(place);
                    V.ToTop(Files, place);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!edit.IsCancellationRequested) Empty.Text = CopyStatus.Sentence(ex.Message); }
            finally
            {
                if (_typing == edit) _typing = null;
            }
        }

        // Everything the list holds becomes one item to add. Nothing is ticked row by row, and no row is made for
        // an item that is not looked at.
        async void AddWholeList()
        {
            var tree = _tree;
            var shown = _hits;
            if (tree == null || shown == null || _typing != null || _busy || shown.Count == 0) return;
            int version = _version;
            string name = Names.Text.Trim();
            string what = Words.Alone(string.Join(", ", new[] { name.Length == 0 ? null : "“" + name + "”",
                _kind == NameSearch.Kind.Files ? Words.Get("files only") : _kind == NameSearch.Kind.Folders ? Words.Get("folders only") : null, Sizes.FilterLabel }
                .Where(part => part != null)));
            string where = Here;
            Busy(true);
            try
            {
                var (nodes, folders) = await Task.Run(() => (shown.ToArray(), shown.Exists(tree.IsDir)), _checking.Token);
                if (_closed || !ReferenceEquals(tree, _tree) || tree.Version != version) return;
                var whole = new Entry(tree, version, nodes, folders, "?results" + ++_batchesMade,
                    _searching ? Counted(nodes.Length, "matching item", "matching items") : Counted(nodes.Length, "item", "items"),
                    what.Length == 0 ? string.Format(Words.Get("In {0}"), where) : string.Format(Words.Get("In {0}: {1}"), where, what));
                Put(whole);
                TakeIn(whole.Holds);
                Problem(null);
                BasketChanged();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_closed) Problem(CopyStatus.Sentence(ex.Message)); }
            finally { Busy(false); }
        }

        // What is directly in a scanned folder.
        static List<int> Contents(FileTree tree, int folder, int[] roots, string key, bool descending, CancellationToken token)
        {
            var inside = folder >= 0 || roots.Length == 1 && roots[0] == tree.Root ? tree.Children(folder >= 0 ? folder : tree.Root) : roots;
            var nodes = new List<int>();
            foreach (int node in inside)
                if (tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata)) nodes.Add(node);
            var names = new string[nodes.Count];
            var folders = new bool[nodes.Count];
            var values = key == "name" ? null : new long[nodes.Count];
            for (int i = 0; i < names.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                int node = nodes[i];
                (names[i], folders[i]) = (tree.GetName(node), tree.IsDir(node));
                if (values != null) values[i] = key == "changed" ? tree.Modified[node] : key == "files" ? folders[i] ? tree.Files[node] : -1 : tree.MetricOf(node);
            }
            var order = FolderContents.InOrder(names, folders, values, descending, token);
            token.ThrowIfCancellationRequested();
            if (order == null) return nodes;
            var sorted = new List<int>(order.Length);
            foreach (int i in order) sorted.Add(nodes[i]);
            return sorted;
        }

        /// <summary>A folder as the disk has it, in the order of the list.</summary>
        sealed class DiskContents
        {
            readonly FolderContents _files;
            readonly int[] _order;
            internal int Count => _files.Count;
            internal long Largest => _files.Largest;

            internal DiskContents(string folder, string key, bool descending, CancellationToken token)
            {
                _files = new FolderContents(folder, token);
                _order = _files.Order(key, descending, token);
            }

            internal PlaceFinder.Found this[int i]
            {
                get
                {
                    int at = _order?[i] ?? i;
                    return new PlaceFinder.Found { Name = _files.Name(at), Path = _files.Path(at), Size = _files.Size(at), Modified = _files.Modified(at), Folder = _files.IsFolder(at) };
                }
            }

            internal int Find(string path)
            {
                int at = PlaceFinder.SamePath(ParentOf(path) ?? "", _files.Folder) ? _files.Find(FileTree.NameIn(path.TrimEnd('\\'))) : -1;
                return at < 0 || _order == null ? at : Array.IndexOf(_order, at);
            }
        }

        static List<PlaceFinder.Found> LocationsOf(string source, List<VolumeInfo> drives)
        {
            var items = new List<PlaceFinder.Found>();
            var rules = IgnoredPaths.Current;
            if (source.Length == 0)
            {
                LocationButton.NoteLocalDrives(drives);   // (what is ticked has the drive's name)
                foreach (var drive in drives)
                    items.Add(new PlaceFinder.Found { Name = drive.DisplayNameIn(Words.Get), Path = drive.Root, Size = drive.Waits ? -1 : drive.FreeBytes, Folder = true, Drive = true });
            }
            else
            {
                foreach (string part in ScanSet.Parts(source))
                    items.Add(new PlaceFinder.Found { Name = part, Path = part, Folder = true, Drive = ScanSet.IsDriveRoot(part) });
            }
            if (rules.Active) items.RemoveAll(item => rules.Hides(item.Path));
            return items;
        }

#if TESTS
        /// <summary>What a search finds directly in a folder no scan has.</summary>
        internal static string[] ListedNames(string folder, string query)
        {
            var names = new List<string>();
            var finder = new PlaceFinder(new[] { folder }, new NameSearch.Query(query), NameSearch.Kind.All);
            Task.Run(() => finder.Walk((found, _) => names.AddRange(found.Where(one => PlaceFinder.SamePath(FileTree.FolderOf(one.Path), folder)).Select(one => one.Name)), default)).Wait();
            return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
#endif

        void ClearFilters()
        {
            _clearingFilters = true;
            try
            {
                Kinds.Choices[0].IsChecked = true;
                Sizes.ClearFilter();
            }
            finally { _clearingFilters = false; }
            Filter(debounce: false);
        }
    }
}
