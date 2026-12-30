using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The picker behind Add in Rename, Delete and Copy / Move. The list on the left finds items: open folders as in File
    // Explorer, or search below the open folder. The list on the right holds what will be added, so nothing is
    // added unseen. This file reads the location; the other parts hold the folder navigation (Browse), the rows and
    // their check boxes (Rows) and the items to add (Basket).
    internal sealed partial class FindFilesDialog : UserControl
    {
        readonly Window _window;
        readonly bool _rename;
        readonly LocationUse _locations;
        readonly bool _copy;   // picked to be copied, moved or ignored: as for Delete a folder is one item, and nothing is refused
        readonly bool _ignore;
        ListedPaths _already;
        readonly string _inList;
        GridColumns _widths;
        readonly bool _compact;   // asked on the Rename page for dropped folders: the items to add alone, no list to find in
        readonly Func<string, string> _renameFolderRestriction, _renameFileProtection;
        readonly Took _took = new Took { Margin = V.Space(right: 14) };
        readonly TextBlock _about = V.Text("");   // when the scan in use was made, or why there is none
        readonly Button _scan = new Button { VerticalAlignment = VerticalAlignment.Center };
        readonly TypingPace _pace = new TypingPace(140);
        CancellationTokenSource _loading, _typing;
        ScanProgress _reading;      // of the locations being scanned
        // The folder that was open when the window closed. Asked for the same location again, it opens there.
        static (string Source, string At) _last;
        SearchBox Names => Whole.Search;
        NameSearch.Kind _kind = NameSearch.Kind.All;
        FileTree _tree;
        int[] _roots;
        ToolFileSource.Index _pending;
        bool _closed, _clearingFilters;

        internal string Source { get; private set; }

        /// <summary>For the row of the title: how long the list took, what it is read from, and the way to read it again.</summary>
        internal FrameworkElement Beside { get; }

#if TESTS
        internal FileTree Tree => _tree;

        /// <summary>How many rows of the list were made so far.</summary>
        internal int RowsMade
        {
            get
            {
                int rows = 0;
                _rows?.Each(row => rows++);
                return rows;
            }
        }

        /// <summary>The picker as it is after a few clicks: items ticked, or a search. Of several, joined with +: "one" ticks a
        /// single item, "inside" takes the files at every depth, "own" gives the second folder a choice of its own, "made:N"
        /// adds N made-up folders with long names, "path:X" a typed path, "find:X" searches.</summary>
        internal async Task ForRender(string state)
        {
            var parts = state.Split('+');
            if (state == "search") Names.Text = "a";
            for (int i = 0; i < 100 && (_rows == null || _rows.Count == 0); i++) await Task.Delay(20);
            foreach (string part in parts)
                if (part.StartsWith("find:"))
                {
                    Names.Text = part.Substring(5);
                    await Task.Delay(1500);
                    return;
                }
            if (state == "search") { await Task.Delay(400); AddWholeList(); return; }
            if (Array.Exists(parts, part => part == "inside")) _rule = FolderUse.Files | FolderUse.Deep;
            foreach (string part in parts)
                if (part.StartsWith("path:")) TakePaths(new[] { part.Substring(5) });
                else if (part.StartsWith("made:"))
                {
                    for (int i = 1; i <= int.Parse(part.Substring(5)); i++)
                        Put(new Entry(this, @"D:\Photos\Family archive\" + (i % 3 == 0 ? "Summer in the mountains with everybody, second week " : "Trip ") + i, i % 4 != 0, default, null));
                    BasketChanged();
                }
            if (Array.Exists(parts, part => part.StartsWith("path:") || part.StartsWith("made:"))) await Task.Delay(300);
            void Own()
            {
                var second = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Skip(System.Linq.Enumerable.Where(_entries, entry => entry.Gives), 1));
                second?.Choose(FolderUse.Self | FolderUse.Files | FolderUse.Folders | FolderUse.Deep);
                BasketChanged();
            }
            if (Array.Exists(parts, part => part.StartsWith("path:") || part.StartsWith("made:")))
            {
                if (Array.Exists(parts, part => part == "own")) Own();
                return;
            }
            var some = new List<Row>();
            for (int i = 0; i < _rows.Count && some.Count < (Array.Exists(parts, part => part == "one") ? 1 : 5); i++)
                if (_rows[i].CanMark) some.Add(_rows[i]);
            Mark(some, true);
            if (Array.Exists(parts, part => part == "own")) Own();
        }
#endif

        /// <param name="dropped">Files and folders dropped on the Rename page: only what to add from them is asked,
        /// starting from <paramref name="dropRule"/>, the answer given the last time.</param>
        internal FindFilesDialog(Window window, string source, ListedPaths already, string list, bool rename, bool includeSubfolders,
            IList<(string Path, bool Folder)> dropped = null, FolderUse dropRule = FolderUse.Self, bool copy = false, bool ignore = false, bool moving = false)
        {
            InitializeComponent();
            _rule = dropped != null ? dropRule : includeSubfolders ? FolderUse.Self | FolderUse.Deep : FolderUse.Self;
            _locations = copy && !moving ? LocationUse.Copy : LocationUse.FindFiles;
            Source = source == null ? "" : ScanSet.Canonical(ScanSet.Parts(source).Where(path => Places.Unavailable(_locations, path) == null));
            _rename = rename;
            _copy = copy;
            _ignore = ignore;
            _compact = dropped != null;
            if (rename) (_renameFileProtection, _renameFolderRestriction) = RenameView.Protect();
            _already = already;
            _inList = string.Format(Words.Get("In {0}"), list);
            _window = window;
            _at = !_compact && _last.Source == Source && Places.Unavailable(_locations, _last.At) == null ? _last.At : Top(Source);
            Whole.Attach(window, Files, paths => TakePaths(paths, show: true), searches: !_compact);
            Whole.Done.Click += (s, e) => Accept();
            Whole.Clear.Click += (s, e) => ClearBasket();
            DriveLabel.Follow(this, DriveRenamed);
            _window.Closed += (s, e) =>
            {
                _closed = true;
                _drives?.Close();
                if (!_compact) _last = (Source, _at);
                FolderKinds.Ready -= KindsReady;
                _loading?.Cancel();
                _typing?.Cancel();
                _counting?.Cancel();
                _checking.Cancel();
                StopReads(new Entry[0]);
                _widths?.Detach();
                // What was read from the disk to count goes with the window, unless Add handed it on.
                long held = 0;
                foreach (var entry in _entries)
                {
                    held += entry.Disk?.Entries ?? 0;
                    entry.Disk = null;
                }
                _tally = new Tally();
                (Listed.ItemsSource as LazyRows<ListedRow>)?.LetGo();
                Listed.ItemsSource = null;
                _already = ListedPaths.None;
                _listedNodes.Clear();
                _hits = null;
                _found = null;
                _sized = null;
                Files.ItemsSource = null;
                _rows?.LetGo();
                _rows = null;
                if (Result == null && held >= LargeRead) GiveBack();
            };
            // Fill the initial list before binding it so a large drop is one update.
            if (_compact) PutPaths(dropped);
            Picked.ItemsSource = _entries;
            if (_compact)
            {
                // What was dropped, and what each folder of it adds. There is no list to find in.
                Panes.Side = null;
                Whole.Children.Remove(Panes);
                Whole.Children.Add(Side);
                Tray.MinHeight = 76;
                DropHint.Text = Words.Get("Drop files and folders here.");
                Loaded += (s, e) => Whole.Done.Focus();
                BasketChanged();
                return;
            }
            if (already.Count > 0)
            {
                ListedTitle.Text = _inList;
                ListedCount.Text = Counted(already.Count, "item", "items");
                Listed.ItemsSource = new LazyRows<ListedRow>(already.Count, i => new ListedRow(i, already.PathAt(i)), row => row.Place);
                ListedPane.Visibility = Visibility.Visible;
            }
            DropHint.Text = Words.Get("Check items in the list, drop files and folders here, or paste a path.");
            _scan.Click += Scan_Click;
            _about.VerticalAlignment = VerticalAlignment.Center;
            _about.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _about.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = _about });
            DockPanel.SetDock(_scan, Dock.Right);
            Beside = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { _scan, _took, _about } };
            Names.FilterChanged += (s, e) => Filter();
            PreviewKeyDown += (s, e) =>
            {
                if (e.SystemKey != Key.Up || Keyboard.Modifiers != ModifierKeys.Alt) return;
                e.Handled = true;
                GoUp();
            };
            Sizes.MakeQuiet(keepsRoom: true);
            Sizes.Changed += (s, e) => { _sized = null; Filter(debounce: false); };
            foreach (var (kind, label) in new[] { (NameSearch.Kind.All, "Files and folders"), (NameSearch.Kind.Files, "Files"), (NameSearch.Kind.Folders, "Folders") })
            {
                var option = new RadioButton { Content = Words.Get(label), IsChecked = kind == _kind };
                option.Checked += (s, e) => { _kind = kind; Filter(debounce: false); };
                Kinds.Choices.Add(option);
            }
            PathCopy.Attach<Row>(Files, row => row.Path, ignored: ExclusionsChanged);
            MenuItem ofDrive = null;
            Files.ContextMenuOpening += (s, e) =>
            {
                var items = Files.ContextMenu.Items;
                if (ofDrive != null) items.Remove(ofDrive);
                ofDrive = null;
                if (e.Handled || Files.SelectedItems.Count != 1 || !(Files.SelectedItem is Row { IsDrive: true } row)) return;
                int had = items.Count;
                DriveNameDialog.AddItem(new PageMenu(items), _window, row.Path);
                if (items.Count > had) ofDrive = (MenuItem)items[had];
            };
            _sort = new HeaderSort(Files, Sort).Column(NameColumn, "name", false).Column(SizeColumn, "size", true).Column(FilesColumn, "files", true)
                .Column(WhereColumn, "where", false).Column(ChangedColumn, "changed", true);
            // The largest first where space is what it is about. Names are looked for by name.
            _sort.Set(_rename ? "name" : "size", !_rename);
            _widths = new GridColumns(Files, "file-picker").Marks(MarkColumn).Add(NameColumn, "name", min: 190).Add(SizeColumn, "size", min: 76, longest: LongestSize).Add(FilesColumn, "files", min: 64)
                .Add(WhereColumn, "folder", min: 110).Add(ChangedColumn, "changed", min: 84)
                .Add(StatusColumn, "status", min: 90, longest: () => copy && _already.Count > 0 ? _inList : Words.Get(rename || copy ? "Contents only" : "Can’t be deleted"))
                .Fill(NameColumn, WhereColumn).GiveWay(FilesColumn, ChangedColumn).BarsTo(SizeColumn);
            FolderKinds.Ready += KindsReady;
            Unloaded += (s, e) => _loading?.Cancel();
            string LongestSize()
            {
                string free = string.Format(Words.Get("{0} free"), Format.Bytes(888L << 30)), shared = Words.Get("Shared");
                return _shared && shared.Length > free.Length ? shared : free;
            }
            Whole.RefreshWith(RefreshDrives);
            if (_locations == LocationUse.Copy)
            {
                Linux.Click += (s, e) => ButtonMenu.Toggle(Linux, LinuxMenu);
                Linux.ToolTip = Words.Get(Wsl.ReadOnlyNote);
                _ = OfferLinux();
            }
            Load(Source);
            BasketChanged();
        }

        WslMount[] _linux = Array.Empty<WslMount>();
        int _readLinux;

        async Task OfferLinux()
        {
            int read = ++_readLinux;
            var found = await Places.LinuxPlaces();
            if (_closed || read != _readLinux) return;
            _linux = found.Where(m => !IgnoredPaths.Current.Hides(m.Path)).ToArray();
            Linux.Visibility = _linux.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        ContextMenu LinuxMenu()
        {
            var menu = new ContextMenu();
            var places = new PageMenu(menu.Items);
            foreach (var m in _linux)
                places.Add(m.Name.Replace("_", "__"), () => Load(m.Path), "IcTerminal", tip: m.Path, keys: m.Partition ? m.Distro : null);
            return menu;
        }

        async void RefreshDrives_Click(object sender, RoutedEventArgs e)
        {
            if (_closed || _busy || Source.Length != 0) return;
            VolumeInfo.ForgetGone();
            Filter(debounce: false);
            if (_locations == LocationUse.Copy) await OfferLinux();
        }

        void Scan_Click(object sender, RoutedEventArgs e)
        {
            if (_loading == null) Load(Source, refresh: _tree != null, scanIfNeeded: true);
            else
            {
                if (_reading != null) _reading.KeepFinished = true;
                _loading.Cancel();
                _scan.Content = Words.Get("Stopping…");
                _scan.IsEnabled = false;
                _about.Text = Words.Get("Stopping scan…");
            }
        }

        /// <summary>Open the location: a scan already at hand is used at once, and reading a new one waits for Scan now.
        /// Until then the folders are listed from the disk, one at a time.</summary>
        async void Load(string source, bool refresh = false, bool scanIfNeeded = false)
        {
            source ??= "";
            _typing?.Cancel();
            _loading?.Cancel();
            using var read = _loading = new CancellationTokenSource();
            var token = read.Token;
            var pending = scanIfNeeded && source == Source ? _pending : null;
            bool sameSource = string.Equals(source, Source, StringComparison.OrdinalIgnoreCase);
            _pending = null;
            if (!string.Equals(source, Source, StringComparison.OrdinalIgnoreCase)) _at = Top(source);
            Source = source;
            var previous = _tree;
            var previousRoots = _roots;
            _tree = null;
            _roots = null;
            _sized = null;
            // While the open location is read, what is listed stays, to look into and to pick from.
            if (scanIfNeeded && sameSource) AddAll.Visibility = Visibility.Collapsed;
            else Reset();
            _about.Text = "";
            _scan.IsEnabled = source.Length != 0;
            _scan.Visibility = _scan.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            RefreshDrives.Visibility = source.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ScanButton("Stop scan");
            ShowHere();
            UpdateAdd();
            ToolFileSource.Index index = null;
            bool finishedSome = false;
            try
            {
                if (source.Length == 0)
                {
                    Filter(debounce: false);
                    return;
                }
                _about.Text = Words.Get("Checking for existing scan results…");
                using var loading = Loading.Begin(_window, Words.Get("Reading the selected locations"), report: false, delayBar: !refresh);
                // Add can reopen on the same page before an in-place rename or Undo
                // reaches the scans. Wait for the last batch, including coalesced edits.
                if (_rename && _window.Owner is MainWindow host && !refresh)
                {
                    var changed = host.PendingFileChanges;
                    if (!changed.IsCompleted)
                    {
                        await changed;
                        token.ThrowIfCancellationRequested();
                        previous = null;
                        pending = null;
                    }
                }
                var options = Settings.Current.ScanOptionsFor(source);
                index = refresh ? new ToolFileSource.Index { Missing = source } :
                    pending ?? await ToolFileSource.OpenIndex(options, previous, Settings.Current.ReopenLastScan, token);
                token.ThrowIfCancellationRequested();
                bool scanned = index.Tree == null;
                if (scanned && !scanIfNeeded)
                {
                    _pending = index;
                    // (the folder it was left in can have a new name since, given on this very page)
                    string left = _at, there = await Task.Run(() => Nearest(left, source, path => Core.Scanning.WslSessions.CanRead(path) && System.IO.Directory.Exists(path)), token);
                    token.ThrowIfCancellationRequested();
                    if (_at == left && there != left)
                    {
                        _at = there;
                        ShowHere();
                    }
                    _about.Text = string.Format(Words.Get("Choose Scan now to see folder sizes in {0} and to search it faster."), LocationButton.Label(index.Missing));
                    Filter(debounce: false);
                    return;
                }
                while (scanned && _window.Owner is MainWindow window && !await window.ReadsAlone(null, index.Missing, token, () => _about.Text = Words.Get("Waiting for the current scan to finish")))
                {
                    if (!refresh) index = await ToolFileSource.OpenIndex(options, previous, Settings.Current.ReopenLastScan, token);
                    scanned = index.Tree == null;
                }
                if (scanned)
                {
                    options.Path = index.Missing;
                    options.UseSavedDriveIndex = !refresh && Settings.Current.ReopenLastScan;
                    if (!refresh && options.KeepRefreshState && options.Method != ScanMethod.Enumerate && ScanSet.IsSet(options.Path))
                        options.PreviousDrives = MainWindow.RefreshDriveBaselines();
                    options.HistoryName = "Search for files and folders";
                    if (refresh) options.EarlierSet = previous;
                    var progress = _reading = new ScanProgress();
                    string title = string.Format(Words.Get("Scanning {0}"), LocationButton.Label(options.Path));
                    _about.Text = title + "…";
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    timer.Tick += (s, e) =>
                    {
                        if (token.IsCancellationRequested || _closed) return;
                        string drives = progress.Drives;
                        string phase = progress.Phase;
                        string detail = drives.Length != 0 ? drives :
                            phase == "Starting" ? "" : ScanProgress.Said(phase, Words.Get) + ", " + string.Format(Words.Get("{0} files"), Interlocked.Read(ref progress.Files).ToString("N0"));
                        string time = loading.Report(progress.Fraction, phase);
                        _about.Text = (detail.Length == 0 ? title + "…" : title + ": " + detail) +
                            (time.Length > 0 ? ", " + string.Format(Words.Get("{0} in this step"), time) : "");
                    };
                    timer.Start();
                    FileTree fresh;
                    try { fresh = await Task.Run(() => index.Scan(source, options, progress, token), token); }
                    finally { timer.Stop(); }
                    token.ThrowIfCancellationRequested();
                    if (_window.Owner is MainWindow main) main.RememberToolScan(fresh, save: true);
                }
                else if (index.Tree.FromCache && _window.Owner is MainWindow owner) owner.RememberToolScan(index.Tree, save: false);
                var tree = index.Tree;
                string missing = tree.MissingParts.Length == 0 ? null : string.Format(Words.Get("Could not scan {0}"), string.Join(", ", tree.MissingParts));
                string dated = scanned && index.Parts.Count == 0 ? null : index.DateLabel;
                _about.Text = missing != null && dated != null ? missing + ". " + dated : missing ?? dated ?? "";
                // Read again, the location's earlier scan is out of date. A scan of another location is not.
                Use(tree, index.Roots, scanned && sameSource ? previous : null);
            }
            catch (OperationCanceledException)
            {
                if (_closed || _loading != read) return;
                // Of several locations those that are done are kept: what is still to be read is the others.
                var part = index?.Stopped;
                if (part != null && _window.Owner is MainWindow main) main.RememberToolScan(part, save: true);
                if (part?.MissingParts.Length == 0)
                {
                    _about.Text = MainWindow.StoppedNote(part);
                    Use(part, new[] { part.Root }, previous);
                }
                else if (part != null && !refresh) finishedSome = true;
                else if (refresh && previous != null)
                {
                    _about.Text = Words.Get("Scan stopped. Showing the previous results.");
                    Use(previous, previousRoots);
                }
                else
                {
                    _about.Text = Words.Get("Scan stopped. Choose Scan now to try again.");
                    Filter(debounce: false);
                }
            }
            catch (Exception ex)
            {
                if (read.IsCancellationRequested) return;
                _about.Text = CopyStatus.Sentence(ex.Message);
                if (refresh && previous != null) Use(previous, previousRoots);   // (what was found before is still there to pick from)
                else Filter(debounce: false);
            }
            finally
            {
                if (_loading == read)
                {
                    _loading = null;
                    _reading = null;
                    ScanButton(_tree == null ? "Scan now" : "Refresh scan");
                    _scan.IsEnabled = source.Length != 0;
                    UpdateAdd();
                }
            }
            if (finishedSome && _loading == null) Load(source);
        }

        void Use(FileTree tree, int[] roots, FileTree outdated = null)
        {
            _tree = tree;
            _roots = roots;
            if (_at != null && NodeAt(_at) < 0)
            {
                // The open folder is gone, or the location is written another way in this scan.
                _at = Nearest(_at, Source, path => NodeAt(path) >= 0);
                if (_at != null && NodeAt(_at) < 0) _at = roots.Length == 1 && roots[0] != tree.Root ? tree.GetPath(roots[0]) : null;
            }
            Rebind(outdated);
            ShowHere();
            Filter(debounce: false);
        }

        // Reading again is there when it is wanted, as a quiet link. A scan that is still owed, or one that
        // can be stopped, is a button.
        void ScanButton(string content)
        {
            _scan.Content = Words.Get(content);   // (compared below in English)
            bool quiet = content == "Refresh scan";
            if (quiet) _scan.Style = V.StyleOf("Chip");
            else _scan.ClearValue(StyleProperty);
            _scan.Margin = V.Space(left: quiet ? 14 : 10);
            _scan.ToolTip = quiet ? string.Format(Words.Get("Scan {0} again. The items to add stay."), LocationButton.DriveName(LocationButton.Label(Source))) : null;
        }
    }
}
