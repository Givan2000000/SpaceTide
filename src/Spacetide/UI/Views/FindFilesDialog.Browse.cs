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
        List<PlaceFinder.Found> _found;   // locations or filter results without a scan
        PlaceFinder.Found[] _tops;        // the drives, or the parts of the location, once they were read
        NameSearch.Query _marks;          // what is marked in the names
        string _reveal;                   // a path to go to in the list that is being read
        bool _byHeading;                  // a heading was clicked for what the filter found; until then the best match is first
        int _total;                       // how much it found, also what is not listed
        long _largest;                    // the size of the largest item listed
        int _version;
        bool _searching;

        static string Top(string source)
        {
            if (string.IsNullOrEmpty(source) || ScanSet.IsSet(source)) return null;
            try { return ScanEngine.NormalizePath(source); }
            catch { return source; }
        }

        // (By the text: Path.GetDirectoryName refuses names Linux wrote. Above a drive or a share there is nothing to open.)
        static string ParentOf(string path)
        {
            string up = FileTree.Above(path.Length > 3 ? path.TrimEnd('\\') : path);
            return up != null && up.StartsWith(@"\\", StringComparison.Ordinal) && up.IndexOf('\\', 2) < 0 ? null : up;
        }

        /// <summary>This folder, or while it is not there the next one above it, up to the top of the location.</summary>
        static string Nearest(string at, string source, Func<string, bool> there)
        {
            string top = Top(source);
            while (at != null && !(top != null && PlaceFinder.SamePath(at, top)) && !there(at)) at = ParentOf(at);
            return at ?? top;
        }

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

        async void Locations_Click(object sender, RoutedEventArgs e)
        {
            string target = await ScanSetDialog.AskAsync(_window, Source, LocationUse.FindFiles);
            if (target != null && !_closed && (_tree == null || !string.Equals(target, Source, StringComparison.OrdinalIgnoreCase))) Load(target);
        }

        void AddHere_Click(object sender, RoutedEventArgs e)
        {
            if (_hereRow != null) Mark(new[] { _hereRow }, !_hereRow.Marked);
        }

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
                        var listed = await Task.Run(() => LocationsOf(source), edit.Token);
                        if (edit.IsCancellationRequested || _closed) return;
                        _tops = listed.ToArray();
                        if (!searching)
                        {
                            _found = listed;
                            Show(listed.Count);
                            return;
                        }
                    }
                    var finder = new PlaceFinder(at != null ? new[] { at } : _tops.Select(top => top.Path), query, kind, min, max);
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
                    if (_found.Count == 0) (Empty.Text, Status.Text) = (PlaceFinder.None(kind), "");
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
                                roots.Length == 1 && roots[0] == tree.Root ? null : NameSearch.FolderScope.Below(tree, roots);
                            sized = ToolFileSource.BySize(tree, within, min, max, edit.Token);
                        }
                        list = NameSearch.FindIn(tree, sized, query, kind, int.MaxValue, out _, edit.Token, order switch
                        {
                            "name" => NameSearch.Order.Name, "where" => NameSearch.Order.Folder, "changed" => NameSearch.Order.Changed, _ => NameSearch.Order.Size
                        }, descending);
                    }
                    else list = Contents(tree, folder, roots, order, descending, edit.Token);
                    if (searching && order == "files") list = PlaceFinder.ByFiles(tree, list, descending);
                    foreach (int node in list) largest = Math.Max(largest, tree.MetricOf(node));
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

                void Show(int count, bool grown = false, DiskContents disk = null)
                {
                    if (tree != null || !searching) _took.Show(searching ? clock.Elapsed : null);
                    _largest = tree != null ? largest : disk != null ? disk.Largest : _found.Count == 0 ? 0 : _found.Max(item => item.Drive ? 0 : item.Size);
                    _searching = searching;
                    SizeColumn.Header = Words.Get(tree == null || tree.Metric == SizeMetric.Logical ? "Size" : "On disk");   // (measured as in Explore; a folder listed from the disk tells only sizes)
                    _sort.Applies = tree != null || (searching ? _byHeading : at != null);
                    _sort.UpdateHeaders();
                    AddAll.Visibility = searching && tree != null && count > 0 ? Visibility.Visible : Visibility.Collapsed;
                    // (how many files a folder holds only a scan says, and where it is only the filter's list has to)
                    var columns = new List<GridViewColumn> { MarkColumn, NameColumn, SizeColumn };
                    if (tree != null) columns.Add(FilesColumn);
                    if (searching) columns.Add(WhereColumn);
                    columns.Add(ChangedColumn);
                    columns.Add(StatusColumn);
                    _widths.Show(columns, new[] { FilesColumn, ChangedColumn }.Intersect(columns), refit: false);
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
            catch (Exception ex) { if (!edit.IsCancellationRequested) Empty.Text = CopyStatus.Reason(ex.Message); }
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
            string what = string.Join(", ", new[] { name.Length == 0 ? null : "“" + name + "”",
                _kind == NameSearch.Kind.Files ? Words.Get("files only") : _kind == NameSearch.Kind.Folders ? Words.Get("folders only") : null, Sizes.FilterLabel }
                .Where(part => part != null));
            string where = _at != null ? ScanSet.IsDriveRoot(_at) ? LocationButton.DriveName(_at) : ScanSet.ShortName(_at) : Source.Length == 0 ? Words.Get("This PC") : LocationButton.Label(Source);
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
            catch (Exception ex) { if (!_closed) Problem(CopyStatus.Reason(ex.Message)); }
            finally { Busy(false); }
        }

        /// <summary>The places of <paramref name="count"/> items in the order asked for. By name, folders come first and IMG2 before
        /// IMG10, as in File Explorer; items alike in what is asked for follow each other by name. Null when already in order.</summary>
        static int[] InOrder(int count, string key, bool descending, Func<int, string> name, Func<int, bool> folder, Func<int, long> value, CancellationToken token)
        {
            var names = new string[count];
            var folders = new bool[count];
            var values = key == "name" ? null : new long[count];
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                names[i] = name(i);
                folders[i] = folder(i);
                if (values != null) values[i] = value(i);
            }
            var logical = Organizer.LogicalComparer.Instance;
            int way = descending ? -1 : 1, named = key == "name" ? way : 1;
            int Compare(int a, int b) => values != null && values[a] != values[b] ? way * values[a].CompareTo(values[b])
                : folders[a] != folders[b] ? (folders[a] ? -named : named) : named * logical.Compare(names[a], names[b]);
            return ParallelSort.Order(count, Compare, token);
        }

        // What is directly in a scanned folder.
        static List<int> Contents(FileTree tree, int folder, int[] roots, string key, bool descending, CancellationToken token)
        {
            var inside = folder >= 0 || roots.Length == 1 && roots[0] == tree.Root ? tree.Children(folder >= 0 ? folder : tree.Root) : roots;
            var nodes = new List<int>();
            foreach (int node in inside)
                if (tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata)) nodes.Add(node);
            token.ThrowIfCancellationRequested();
            var order = InOrder(nodes.Count, key, descending, i => tree.GetName(nodes[i]), i => tree.IsDir(nodes[i]),
                i => key == "changed" ? tree.Modified[nodes[i]] : key == "files" ? tree.IsDir(nodes[i]) ? tree.Files[nodes[i]] : -1 : tree.MetricOf(nodes[i]), token);
            token.ThrowIfCancellationRequested();
            if (order == null) return nodes;
            var sorted = new List<int>(order.Length);
            foreach (int i in order) sorted.Add(nodes[i]);
            return sorted;
        }

        // The panel shows only a few rows of a large folder. Keep the listing and
        // make paths and display objects only for those rows, as we do for a scan.
        sealed class DiskContents
        {
            readonly string _folder;
            readonly List<FolderEntry> _files;
            readonly int[] _order;
            internal int Count => _files.Count;
            internal readonly long Largest;

            internal DiskContents(string folder, string key, bool descending, CancellationToken token)
            {
                _folder = folder;
                var rules = IgnoredPaths.Current;
                if (rules.Hides(folder)) { _files = new List<FolderEntry>(); return; }
                _files = FolderListing.ListWithoutIds(folder, token);
                if (_files == null) throw new IOException(Words.Get("Couldn’t open this folder. Choose a different location."));
                if (rules.Active) _files.RemoveAll(item => rules.Hides(FileTree.Join(folder, item.Name)));
                if (Count == 0) return;
                Largest = -1;
                foreach (var file in _files)
                    if (!file.IsFolder && file.Size > Largest) Largest = file.Size;
                // Folders have no size yet. They come first whichever way round.
                _order = InOrder(Count, key is "where" or "files" ? "name" : key, descending, i => _files[i].Name, i => _files[i].IsFolder,
                    i => key == "changed" ? _files[i].Modified : _files[i].IsFolder ? descending ? long.MaxValue : -1 : _files[i].Size, token);
            }

            FolderEntry At(int i) => _files[_order == null ? i : _order[i]];

            internal PlaceFinder.Found this[int i]
            {
                get
                {
                    var file = At(i);
                    return new PlaceFinder.Found { Name = file.Name, Path = FileTree.Join(_folder, file.Name), Size = file.IsFolder ? -1 : file.Size, Modified = file.Modified, Folder = file.IsFolder };
                }
            }

            internal int Find(string path)
            {
                string name = FileTree.NameIn(path.TrimEnd('\\'));
                for (int i = 0; i < Count; i++)
                    if (string.Equals(At(i).Name, name, StringComparison.OrdinalIgnoreCase) && PlaceFinder.SamePath(this[i].Path, path)) return i;
                return -1;
            }
        }

        static List<PlaceFinder.Found> LocationsOf(string source)
        {
            var items = new List<PlaceFinder.Found>();
            var rules = IgnoredPaths.Current;
            if (source.Length == 0)
            {
#if TESTS
                var drives = HomeView.FakeDrives ?? ScanSet.LocalDrives();
#else
                var drives = ScanSet.LocalDrives();
#endif
                Application.Current.Dispatcher.BeginInvoke(new Action(() => LocationButton.NoteLocalDrives(drives)));   // (what is ticked has the drive's name)
                foreach (var drive in drives)
                    items.Add(new PlaceFinder.Found { Name = drive.DisplayNameIn(Words.Get), Path = drive.Root, Size = drive.FreeBytes, Folder = true, Drive = true });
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
        /// <summary>What the filter finds directly in a folder no scan has.</summary>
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
