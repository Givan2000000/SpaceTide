using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The choice of drives and folders: this PC's drives and the folders in question on the left, the folders of the place
    /// picked there on the right, from a scan at hand or from the disk, one level at a time. Words in the search list what they
    /// find at every depth instead. Every check box stands for the same choice, wherever a folder is listed.
    /// </summary>
    internal sealed partial class Places : UserControl
    {
        /// <summary>One row of either side.</summary>
        internal sealed class Spot : INotifyPropertyChanged
        {
            readonly Places _owner;
            readonly Spot _above;
            readonly VolumeInfo _drive;
            readonly NameSearch.Query _query;   // what found it; null for a row of the tree
            readonly long _modified;
            readonly string _name;
            string _path;
            internal readonly FileTree Tree;   // null where no scan holds it
            internal readonly int Node, Level;
            internal List<Spot> Roots;         // on the left: what the right side shows of it, once it was looked into
            internal List<Spot> Inside;        // its folders, once it was opened
            internal (string, bool) Order;     // how they are sorted
            internal bool Shortcut;            // a row in Chosen and recent folders
            internal long Whole;               // the size a full bar stands for

            /// <param name="path">Null for the whole PC.</param>
            internal Spot(Places owner, string path, VolumeInfo drive = null, FileTree tree = null, int node = -1)
            {
                _owner = owner;
                _path = path;
                _drive = drive;
                Tree = tree;
                Node = node;
                _name = path == null ? Words.Get("This PC") : drive != null ? drive.DisplayNameIn(Words.Get) : ScanSet.IsDriveRoot(path) ? null : ScanSet.ShortName(path);
                if (tree != null) Whole = tree.MetricOf(node);
            }

            internal Spot(Places owner, PlaceFinder.Found found, NameSearch.Query query, long whole) : this(owner, found.Path, null, found.Tree, found.Node)
            {
                _query = query;
                _modified = found.Modified;
                Whole = whole;
            }

            internal Spot(Places owner, Spot above, string name, int node, long modified)
            {
                _owner = owner;
                _above = above;
                _modified = modified;
                _name = name;
                Tree = above.Tree;
                Node = node;
                Level = above.Level + 1;
                Whole = above.Whole;
            }

            public string Category => Wsl.ReadOnly(Path) ? Words.Get("Linux (WSL)") : "";
            internal bool IsPc => Path == null;
            internal Spot Above => _above;
            public string Path => _path ??= _above == null ? null : FileTree.Join(_above.Path, Name);
            public string Name => _name ?? LocationButton.DriveName(Path);   // (known once the drives were read)
            public override string ToString() => Name;
            public NameLine Line => NameLine.Of(Name, _query);
            public string Said => Path == null || Name == Path || _above != null ? Name : Name + ", " + Path;
            public string Location => FileTree.FolderOf(Path);
            public string Where => _query != null ? Location : null;
            public string Tip => IsPc ? Words.Get(_owner.Single ? "This PC" : "Include every ready local drive") : _drive == null ? _owner.Taking(Path) is string above ? Path + "\n" + string.Format(Words.Get("Included in {0}"), above) : Path :
                Name + "\n" + (string.IsNullOrEmpty(_drive.FileSystemName) ? "" : _drive.FileSystemName + ", ") +
                string.Format(Words.Get("{0} used of {1}"), Format.Bytes(_drive.UsedBytes), Format.Bytes(_drive.TotalBytes));
            public Thickness Indent => new Thickness(Level * 16, 0, 0, 0);
            public string Ink => FolderLines.Ink(Level);
            public ItemSymbol Icon
            {
                get
                {
                    // (a folder on the left looks as it does in the tree, whose rows know their scan)
                    var (tree, node) = Shortcut ? PlaceFinder.Held(Path) : (Tree, Node);
                    return tree != null ? ItemSymbol.For(tree, node, Path) : ItemSymbol.ForPath(Path, true);
                }
            }
            internal long Bytes => _drive != null ? _drive.FreeBytes : Tree != null ? Tree.MetricOf(Node) : -1;
            public string Size => Bytes < 0 ? "" : Format.Bytes(Bytes);
            public string Files => Tree == null ? "" : Tree.Files[Node].ToString("N0");
            internal long Modified => Tree != null ? Tree.Modified[Node] : _modified;
            public string Changed => Modified > 0 ? Settings.Current.LastChange(Modified) : "";
            /// <summary>A drive as far as it is full; a folder by its size.</summary>
            public double BarShare => _drive != null ? _drive.TotalBytes > 0 ? (double)_drive.UsedBytes / _drive.TotalBytes : 0 : QueueRow.Share(Bytes, Whole);
            public double BarWithin => 0;
            public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Tree != null ? FolderKinds.Of(Tree, Node) : FileCategory.Folder, Tree?.Modified[Node] ?? 0) : null;
            public bool Opened { get; internal set; }
            public bool CanOpen => Inside != null ? Inside.Count > 0 : Tree == null || Tree.Dirs[Node] > 0;
            public bool? Marked
            {
                get => _owner.StateOf(this);
                set => _owner.Mark(this);
            }
            // A shortcut inside a selected location is for browsing. Only the tree offers to leave it out.
            internal string IncludedBy => Shortcut ? _owner.Taking(Path) : null;
            public Visibility MarkVisibility => IncludedBy != null || IsPc && _owner.Single ? Visibility.Hidden : Visibility.Visible;
            public string Beside => Wsl.ReadOnly(Path) ? Words.Get("Read-only") : IncludedBy is string above ? string.Format(Words.Get("Included in {0}"), ScanSet.IsDriveRoot(above) ? above : ScanSet.ShortName(above))
                : IsPc ? _owner.PcIsOpen ? Words.Get("Open now") : null : !_owner.PcIsOpen && _owner._open.Exists(path => PlaceFinder.SamePath(path, Path)) ? Words.Get("Open now")
                : ScanSet.IsDriveRoot(Path) ? _drive != null || _owner._readingDrives ? null : Words.Get(_owner._watch.Slow.Contains(Path) ? "Reading the drive…" : Native.GetDriveTypeW(Path) == 4 ? "Network drive" : "Not connected")
                : Settings.Current.Pinned.Exists(path => PlaceFinder.SamePath(path, Path)) ? Words.Get("Pinned") : null;
            public event PropertyChangedEventHandler PropertyChanged;
            internal void Changes() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }

        const int MostApart = 1000;   // as many folders are chosen one by one at most, to leave one out

        readonly Window _window;
        readonly LocationUse _use;
        readonly Func<string, bool> _canOpen;
        readonly DriveWatch _watch;
        readonly List<VolumeInfo> _drives;   // (those that are ready, also for the one that asked)
        readonly List<string> _chosen = new List<string>(), _open = new List<string>();
        readonly ObservableCollection<Spot> _folders = new ObservableCollection<Spot>();
        readonly HeaderSort _sort;
        readonly GridColumns _widths;
        readonly TypingPace _pace = new TypingPace(140);
        List<Spot> _spots = new List<Spot>(), _roots = new List<Spot>(), _shown = new List<Spot>();
        HashSet<string> _covering = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] _letters = Array.Empty<string>();   // the drives This PC stands for
        string _driveError, _apart, _ticked;
        Spot _place, _before;
        (string Key, bool Descending) _order;
        int _found;
        // The whole PC was chosen last: the drives that are still to come belong to it.
        bool _wholePc;
        bool _checking, _closed, _readingDrives, _picking, _searching;
        CancellationTokenSource _validation, _finding;

        /// <summary>What was chosen: one location, or several as one set. Null when the choice was given up.</summary>
        internal string Result { get; private set; }

        // The folders take the color of what fills them, once that is known.
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var spot in _shown.Where(spot => spot.Tree == tree).Concat(_folders)) spot.Changes();
        }));

        /// <param name="initial">What is ticked from the start.</param>
        /// <param name="open">What is open now: marked and looked into, but not chosen.</param>
        internal Places(Window window, LocationUse use, string initial, List<VolumeInfo> drives, Func<string, bool> canOpen, DriveWatch watch, string open)
        {
            InitializeComponent();
            _window = window;
            _use = use;
            _drives = drives;
            _watch = watch;
            _watch.FollowLetters();
            _canOpen = canOpen;
            bool drivesOnly = use == LocationUse.Drives;
            // With no location given, a filter is about the whole PC.
            _wholePc = string.IsNullOrEmpty(initial) && use is LocationUse.Filter or LocationUse.Drives;
            var bad = new List<string>();
            foreach (string path in ScanSet.Parts(initial))
                if (Unavailable(use, path) != null) continue;
                else if (Full(path) is string full && Unavailable(use, full) == null) Choose(full);
                else bad.Add(path);
            foreach (string path in ScanSet.Parts(open))
                if (Full(path) is string full && Unavailable(use, full) == null) _open.Add(full);   // (nothing to look into otherwise)
            FolderList.ItemsSource = _folders;
            if (!drivesOnly) foreach (string path in _chosen.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Concat(_open)) Know(path, last: true);
            Whole.Attach(window, drivesOnly ? DriveList : Tree, drivesOnly ? null : (Action<string[]>)Take, searches: !drivesOnly);
            Whole.Done.Click += Done_Click;
            new FolderLines(Tree, NameColumn, i => ((Spot)Tree.Items[i]).Level, 16, 10);
            Whole.Clear.Click += ClearAll_Click;
            Whole.Search.FilterChanged += (s, e) => Find();
            if (drivesOnly || use == LocationUse.Recover) Network.Visibility = Visibility.Collapsed;
            if (Single)
            {
                Network.Content = Words.Get("File Explorer") + "…";
                Tree.SelectionChanged += Place_SelectionChanged;
                // Clicking the drive already being browsed must still choose it as the destination.
                ListSelection.OnRowClick(DriveList, item => SelectFolder((Spot)item));
                ListSelection.OnRowClick(FolderList, item => SelectFolder((Spot)item));
            }
            var widths = new List<GridColumns>
            {
                new GridColumns(DriveList, "places-drives").Marks(((GridView)DriveList.View).Columns[0]).Add(DriveName, "name", min: 110).Add(DriveFree, "free", min: 70, longest: GridColumns.LongSize).Fill(DriveName),
                new GridColumns(FolderList, "places-folders").Marks(((GridView)FolderList.View).Columns[0]).Add(FolderName, "name", min: 180).Fill(FolderName),
            };
            if (drivesOnly)
            {
                // Drives alone, with nothing to look into.
                Panes.List = null;
                Whole.Children.Remove(Panes);
                Whole.Children.Add(Left);
            }
            else
            {
                _mark = ((GridView)Tree.View).Columns[0];
                widths.Add(_widths = new GridColumns(Tree, "places").Marks(_mark).Add(NameColumn, "name", min: 190).Add(SizeColumn, "size", min: 76, longest: GridColumns.LongSize).Add(FilesColumn, "files", min: 64)
                    .Add(WhereColumn, "folder", min: 110).Add(ChangedColumn, "changed", min: 84).Fill(NameColumn, WhereColumn).BarsTo(SizeColumn));
                _sort = new HeaderSort(Tree, Sort).Column(NameColumn, "name", false).Column(SizeColumn, "size", true)
                    .Column(FilesColumn, "files", true).Column(WhereColumn, "where", false).Column(ChangedColumn, "changed", true);
                _ = LoadKnown();
            }
            FolderKinds.Ready += KindsReady;
            window.Closed += (s, e) =>
            {
                FolderKinds.Ready -= KindsReady;
                _watch.Close();
                _closed = true;
                _validation?.Cancel();
                _finding?.Cancel();
                foreach (var width in widths) width.Detach();
            };
            _readingDrives = !watch.Began.IsCompleted;
            if (_readingDrives) ShowDrives();
            Whole.RefreshWith(RefreshDrives);
            _ = LoadDrives();
            if (bad.Count > 0) Whole.Say(string.Format(Words.Get("Couldn't open {0}. Check the path and try again."), string.Join(", ", bad)));
        }

#if TESTS
        /// <summary>The window as it is after a few steps, joined with +: "find:words" searches, "tick:path" ticks or unticks a folder,
        /// "paste:path" pastes one, "look:path" opens the tree there.</summary>
        internal async Task ForRender(string state)
        {
            await Task.Delay(300);
            foreach (string step in state.Split('+'))
            {
                string what = step.Substring(step.IndexOf(':') + 1);
                if (step.StartsWith("find:")) Whole.Search.Text = what;
                else if (step.StartsWith("paste:")) Take(PickFrame.PathsIn(what) ?? new[] { what });
                else if (step.StartsWith("look:")) await Reveal(what);
                else Mark(_spots.Concat(_folders).Concat(_shown).First(spot => spot.Path == (what == "pc" ? null : what)));
                await Task.Delay(500);
            }
        }
#endif

        // A saved or pasted path has to pass the same checks as a row in the picker.
        internal static bool AllowsLinux(LocationUse use) => use is LocationUse.Scan or LocationUse.Compare or LocationUse.Browse
            or LocationUse.Filter or LocationUse.Copy or LocationUse.Group;

        internal static string Unavailable(LocationUse use, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (ServerFolder.IsAddress(path)) return ServerFolder.FileManagerOnly;
            if (use == LocationUse.Recover && path.StartsWith(@"\\", StringComparison.Ordinal))
                return "Choose a folder on a local drive.";
            return !AllowsLinux(use) && Wsl.ReadOnly(path) ? Wsl.ReadOnlyNote : null;
        }

        static string Full(string path)
        {
            try { return ScanEngine.NormalizePath(path); }
            catch { return null; }
        }

        List<WslMount> _linux = new List<WslMount>();
        int _refresh;

        async void RefreshDrives_Click(object sender, RoutedEventArgs e)
        {
            if (_checking || _closed) return;
            RefreshDrives.IsEnabled = false;
            try
            {
                VolumeInfo.ForgetGone();
                _driveError = null;
                await Task.WhenAll(_watch.Read(refresh: true), LoadLinux());
            }
            catch (Exception ex) { if (!_closed) Whole.Say(Words.Get("Could not read the drives.") + " " + ex.Message); }
            finally { RefreshDrives.IsEnabled = true; }
        }

        internal static Task<List<WslMount>> LinuxPlaces()
        {
#if TESTS
            if (HomeView.FakeDrives != null || HomeView.FakeDistros != null || Cli.Walk.Alone)
                return Task.FromResult(HomeView.FakeDistros?.ConvertAll(d => new WslMount(d.Name)) ?? new List<WslMount>());
#endif
            return WslMount.Read();
        }

        async Task LoadLinux()
        {
            if (!AllowsLinux(_use)) return;
            int read = ++_refresh;
            var found = await LinuxPlaces();
            if (_closed || read != _refresh || _linux.Select(m => m.Path).SequenceEqual(found.Select(m => m.Path))) return;
            _linux = found;
            ShowDrives();
        }

        async Task LoadDrives()
        {
            try { await _watch.Began; }
            catch (Exception ex) { _driveError = Words.Get("Could not read the drives.") + " " + ex.Message; }
            if (_closed) return;
            _watch.Changed += ShowDrives;
            ShowDrives();
            await LoadLinux();
        }

        /// <summary>The pinned folders and those chosen or scanned lately, to be chosen again without looking for them.</summary>
        async Task LoadKnown()
        {
            void Offer(IEnumerable<string> paths)
            {
                foreach (string path in paths)
                    if (Unavailable(_use, path) == null && !Wsl.ReadOnly(path)) Know(path, last: true);
            }
            Offer(Settings.Current.Pinned.Concat(Settings.Current.RecentFolders));
            const int most = 12;
            List<string> found;
            try
            {
                found = await Task.Run(() => ScanCache.List(removeObsolete: false).OrderByDescending(scan => scan.ScannedAt).SelectMany(scan => ScanSet.Parts(scan.Target))
                    .Where(path => !ScanSet.IsDriveRoot(path)).Distinct(StringComparer.OrdinalIgnoreCase).Take(most).ToList());
            }
            catch (IOException) { found = new List<string>(); }
            if (_closed) return;
            Offer(found);
            ShowRoom();
        }

        void ShowDrives()
        {
            _readingDrives = !_watch.Began.IsCompleted;
            _drives.Clear();
            _drives.AddRange(_watch.Ready);
            if (_drives.Count > 0) LocationButton.NoteLocalDrives(_watch.All);
            // (until a drive has answered it is there by its letter: one that takes long keeps none of the others waiting)
            var had = _letters;
            _letters = _readingDrives ? VolumeInfo.LocalLetters().Select(letter => letter + @":\").ToArray()
                : _drives.Select(drive => drive.Root).Concat(_watch.Slow).OrderBy(root => root, StringComparer.OrdinalIgnoreCase).ToArray();
            if (!_readingDrives)
            {
                if (_use == LocationUse.Drives) _chosen.RemoveAll(path => !_letters.Contains(path, StringComparer.OrdinalIgnoreCase));
                if (_wholePc)
                {
                    // (a drive that comes belongs to it, and one that is gone does not)
                    _chosen.RemoveAll(path => had.Contains(path) && !_letters.Contains(path));
                    foreach (string root in _letters) Choose(root);
                }
            }
            var before = _spots;
            _spots = _letters.Concat(_chosen).Concat(_open).Where(ScanSet.IsDriveRoot).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(root => new Spot(this, root, _drives.Find(drive => PlaceFinder.SamePath(drive.Root, root)))).ToList();
            if (_letters.Length > 1) _spots.Insert(0, new Spot(this, null));
            foreach (var mount in _linux)
                if (!IgnoredPaths.Current.Hides(mount.Path)) _spots.Add(new Spot(this, mount.Path));
            foreach (var spot in _spots) spot.Roots = before.Find(old => old.Path == spot.Path && !old.IsPc)?.Roots;
            var again = _spots.Find(spot => before.Contains(_place) && spot.Path == _place.Path);
            _picking = true;
            if (_linux.Count > 0)
            {
                var groups = System.Windows.Data.CollectionViewSource.GetDefaultView(_spots).GroupDescriptions;
                groups.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Spot.Category)));
            }
            Whole.Relist(_spots, _use == LocationUse.Drives ? _spots.Find(spot => spot.Path == (DriveList.SelectedItem as Spot)?.Path) : again, DriveList);
            _picking = false;
            DriveNote.Visibility = _spots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DriveNote.Text = _readingDrives ? Words.Get("Looking for local drives…") : _driveError ?? Words.Get("No local drives are ready.");
            ShowRoom();
            ShowSelection();
            if (_use == LocationUse.Drives) return;
            Whole.SearchedPlace = ToSearch?.Name;
            if (again != null)
            {
                Pick(again);
                bool others = again.IsPc && !_letters.SequenceEqual(had);
                if (!others) { if (!_searching) Lay(); }
                else if (!_searching) _ = LookAgain();
                else if (Whole.Search.IsFocused) Find(debounce: false);
            }
            else if (before.Contains(_place))   // (the drive that was looked into is gone)
            {
                _place = null;
                if (_searching && ToSearch is Spot all) Pick(all);
            }
            if (_place != null || _searching) return;
            // Look into the first place chosen, or into what is open, or into the first drive.
            string first = _chosen.Concat(_open).FirstOrDefault();
            if (first != null) _ = Reveal(first);
            else if (_spots.Find(spot => !spot.IsPc && !Wsl.ReadOnly(spot.Path)) is Spot drive) _ = Look(drive);
        }

        // The drives have the room their rows need, unless too little would be left for the folders.
        void ShowRoom()
        {
            bool folders = _folders.Count > 0;
            FolderHead.Visibility = FolderList.Visibility = folders ? Visibility.Visible : Visibility.Collapsed;
            DriveList.MaxHeight = folders ? Math.Max(80, Math.Max(Lists.ActualHeight * 0.6, Lists.ActualHeight - 48 - _folders.Count * 30)) : double.PositiveInfinity;   // (its head and rows)
            DriveRoom.Height = folders ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            FolderRoom.Height = folders ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        }

        void Lists_SizeChanged(object sender, SizeChangedEventArgs e) => ShowRoom();

        /// <summary>Lists a folder on the left, unless it is there. A drive stands among the drives, whether it was read yet or not.</summary>
        void Know(string path, bool last = false)
        {
            if (!Wsl.ReadOnly(path) && !ScanSet.IsDriveRoot(path) && !_folders.Any(spot => PlaceFinder.SamePath(spot.Path, path))) _folders.Insert(last ? _folders.Count : 0, new Spot(this, path) { Shortcut = true });
        }

        // ------------------------------------------------------------------ what is chosen

        // Browse chooses one destination. Move and sort takes the files directly in each chosen folder.
        // In the other modes a folder includes everything inside it.
        bool Single => _use == LocationUse.Folder;
        bool WithInside => !Single && _use != LocationUse.Organize;

        void Choose(string path)
        {
            if (Single)
            {
                _chosen.Clear();
                _chosen.Add(path);
                return;
            }
            _chosen.RemoveAll(chosen => PlaceFinder.SamePath(chosen, path) || WithInside && ScanSet.Contains(path, chosen));
            if (!WithInside || !_chosen.Exists(chosen => ScanSet.Contains(chosen, path))) _chosen.Add(path);
        }

        bool PcIsOpen => _letters.Length > 1 && Array.TrueForAll(_letters, root => _open.Exists(path => PlaceFinder.SamePath(path, root)));

        /// <summary>The chosen place that takes this one along; null when none does.</summary>
        string Taking(string path)
        {
            if (!WithInside || path == null || _covering.Count == 0) return null;
            for (string up = FileTree.Above(path.TrimEnd('\\')); up != null; up = FileTree.Above(up.TrimEnd('\\')))
                if (_covering.Contains(up.TrimEnd('\\'))) return up;
            return null;
        }

        bool? StateOf(Spot spot)
        {
            if (Single) return !spot.IsPc && _covering.Contains(spot.Path.TrimEnd('\\'));
            if (spot.IsPc) return Array.TrueForAll(_letters, root => _covering.Contains(root.TrimEnd('\\'))) ? true : _chosen.Count > 0 ? (bool?)null : false;
            if (_covering.Contains(spot.Path.TrimEnd('\\')) || Taking(spot.Path) != null) return true;
            return _chosen.Exists(path => ScanSet.Contains(spot.Path, path)) ? (bool?)null : false;
        }

        async void Mark(Spot spot)
        {
            if (_checking || spot.IncludedBy != null || Single && spot.IsPc) return;
            bool on = StateOf(spot) != true;
            _wholePc = spot.IsPc && on;
            Whole.Say(null);
            if (!spot.IsPc) _ticked = spot.Path;
            if (!on && Taking(spot.Path) is string above)
            {
                await LeaveOut(spot.Path, above);
                if (_closed) return;
            }
            else
                foreach (string path in spot.IsPc ? _letters : new[] { spot.Path })
                    if (!on) _chosen.RemoveAll(chosen => PlaceFinder.SamePath(chosen, path));
                    else
                    {
                        Choose(path);
                        if (!Single && _use != LocationUse.Drives) Know(path);
                    }
            ShowRoom();
            ShowSelection();
            if (Single)
            {
                Tree.SelectedItem = on && _shown.Contains(spot) ? spot : null;
                if (on && (spot.Shortcut || _spots.Contains(spot))) Browse(spot);
            }
        }

        /// <summary>A folder inside a chosen one is left out: the others beside it, on the way down to it, are chosen one by one instead.</summary>
        async Task LeaveOut(string path, string above)
        {
            var steps = new List<(string Path, string Parent, FileTree Tree, int Node)>();
            for (string at = path; !PlaceFinder.SamePath(at, above); at = steps[steps.Count - 1].Parent)
            {
                string parent = FileTree.Above(at.TrimEnd('\\'));
                var (tree, node) = PlaceFinder.Held(parent);
                steps.Add((at, parent, tree, node));
            }
            bool files = false;
            var others = new List<string>();
            await Task.Run(() =>
            {
                foreach (var (at, parent, tree, node) in steps)
                {
                    void Add(string name, bool folder)
                    {
                        string inner = FileTree.Join(parent, name);
                        if (!folder) files = true;
                        else if (!PlaceFinder.SamePath(inner, at) && !IgnoredPaths.Current.Hides(inner)) others.Add(inner);
                    }
                    if (tree != null)
                    {
                        foreach (int inner in tree.Children(node))
                            if (tree.IsAlive(inner) && !tree.Has(inner, NodeFlags.Virtual | NodeFlags.Metadata | NodeFlags.Junction)) Add(tree.GetName(inner), tree.IsDir(inner));
                    }
                    else
                        foreach (var entry in FolderListing.List(parent) ?? new List<FolderEntry>())
                            if (!entry.IsLink && !entry.IsHiddenSystem) Add(entry.Name, entry.IsFolder);
                }
            });
            if (_closed || !_chosen.Remove(above)) return;
            if (others.Count > MostApart)
            {
                _chosen.Add(above);
                Whole.Say(string.Format(Words.Get("{0} contains too many folders to leave one out. Uncheck it to choose single folders."), above));
                return;
            }
            _chosen.AddRange(others);
            _apart = files ? above : null;
        }

        void ShowSelection()
        {
            _covering = new HashSet<string>(_chosen.Select(path => path.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            foreach (var spot in _spots.Concat(_folders).Concat(_shown)) spot.Changes();
            int n = _chosen.Count;
            bool pc = _letters.Length > 1 && StateOf(_spots[0]) == true;
            Whole.Clear.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            Whole.Done.IsEnabled = n > 0 && !_checking && (_use is not (LocationUse.Recover or LocationUse.Drives) || _drives.Count > 0);
            Whole.Done.Content = _use switch
            {
                LocationUse.Folder => Words.Get("Choose a folder"),
                LocationUse.Scan => pc ? Words.Get("Scan This PC") : Words.Get("Start scan"),
                LocationUse.Browse => n > 0 && _canOpen?.Invoke(Target()) == false ? Words.Get("Scan and open") : Words.Get("Open locations"),
                LocationUse.Drives or LocationUse.Filter => Words.Get("Apply filter"),
                _ => Words.Get("Use locations"),
            };
            string said = n == 0 ? Words.Get("No locations selected") : pc && n > 1 && n == _letters.Length ? string.Format(Words.Get("This PC ({0} drives)"), n)
                : Single ? _chosen[0]
                : n == 1 ? LocationButton.DriveName(_chosen[0]) is string name && name != _chosen[0] ? name : ScanSet.IsDriveRoot(_chosen[0]) ? _chosen[0] : ScanSet.ShortName(_chosen[0])
                : CountOf(_chosen);
            long bytes = Single ? -1 : 0;
            foreach (string path in _chosen)
                if (bytes >= 0) bytes = SizeOf(path) is long size and >= 0 ? bytes + size : -1;
            Whole.ShowTotal(n > 0 && bytes >= 0 ? said + ", " + Format.Bytes(bytes) : said, string.Join("\n", _chosen.Take(20)) + (n > 20 ? "\n…" : ""));
            if (_apart != null && (_covering.Contains(_apart.TrimEnd('\\')) || !_chosen.Exists(path => ScanSet.Contains(_apart, path)))) _apart = null;
            Whole.Note = _apart != null ? string.Format(Words.Get("Files directly in {0} are left out."), _apart)
                : _use == LocationUse.Scan && n > 1 ? Words.Get("SpaceTide keeps a history for the whole group and for each location. You can see it on the Disk changes page.")
                : _use == LocationUse.Compare && _chosen.Select(Path.GetPathRoot).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 ? Words.Get("Hard links work only within one drive") : "";
            ShowPlaceNote();
        }

        // What a scan says, or for a drive without one how much of it is used; -1 when neither is known.
        long SizeOf(string path)
        {
            var (tree, node) = PlaceFinder.Held(path);
            return tree != null ? tree.MetricOf(node) : _drives.Find(drive => PlaceFinder.SamePath(drive.Root, path))?.UsedBytes ?? -1;
        }

        string Target()
        {
            var roots = new List<string>(_chosen);
            if (WithInside) ScanSet.SortRoots(roots);
            return string.Join("|", roots);
        }

        static string CountOf(List<string> parts)
        {
            int drives = parts.Count(ScanSet.IsDriveRoot), folders = parts.Count - drives;
            string driveCount = drives == 1 ? Words.Get("1 drive") : string.Format(Words.Get("{0} drives"), Format.Count(drives));
            string folderCount = folders == 1 ? Words.Get("1 folder") : string.Format(Words.Get("{0} folders"), Format.Count(folders));
            return drives == 0 ? folderCount : folders == 0 ? driveCount : string.Format(Words.Get("{0} and {1}"), driveCount, folderCount);
        }

        void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            _wholePc = false;
            _chosen.Clear();
            if (Single) Tree.SelectedItem = null;
            Whole.Say(null);
            ShowSelection();
        }

        /// <summary>Paths pasted anywhere, typed whole into the search or picked in Windows' own dialog: the folders are ticked and shown.
        /// What is not there is named, and changes nothing.</summary>
        async void Take(string[] paths)
        {
            if (_checking) return;
            if (Single && paths.Length != 1)
            {
                Whole.Say(Words.Get(@"Choose a folder or enter its full path, such as E:\Backup."));
                return;
            }
            Whole.Say(null);
            var full = paths.Select(path => (Said: path, Path: Full(path))).ToArray();
            foreach (var item in full)
                if ((Unavailable(_use, item.Said) ?? Unavailable(_use, item.Path)) is string why)
                {
                    Whole.Say(Words.Get(why));
                    return;
                }
            var held = new HashSet<string>(full.Where(path => path.Path != null && PlaceFinder.Held(path.Path).Tree != null).Select(path => path.Path));
            HashSet<string> there;
            bool NewDrive() => there.Any(path => ScanSet.IsDriveRoot(path) && !_spots.Exists(spot => !spot.IsPc && PlaceFinder.SamePath(spot.Path, path)));
            using (Loading.Begin(_window, Words.Get("Checking paths"), report: false, delayBar: true))
            {
                there = await Task.Run(() => new HashSet<string>(full.Where(path => path.Path != null && (held.Contains(path.Path) || Core.Scanning.WslSessions.CanRead(path.Path) && Directory.Exists(path.Path))).Select(path => path.Path)));
                if (!_readingDrives && NewDrive()) await _watch.Read();   // (one Windows does not tell of, such as a mapped folder)
            }
            if (_closed) return;
            string missing = string.Join(", ", full.Where(path => path.Path == null || !there.Contains(path.Path)).Select(path => path.Said));
            void SayMissing() { if (missing.Length > 0) Whole.Say(string.Format(Words.Get("There is no folder {0}. Check the path."), missing)); }
            if (there.Count == 0)
            {
                if (PickFrame.PathsIn(Whole.Search.Text) != null) Empty.Text = "";   // (it said to press Enter)
                SayMissing();
                return;
            }
            _wholePc = false;
            foreach (var (_, path) in full)
                if (path != null && there.Contains(path))
                {
                    Choose(path);
                    Know(path);
                    _ticked = path;
                }
            if (NewDrive()) ShowDrives();
            ShowRoom();
            ShowSelection();
            bool typed = _searching;
            if (typed) Whole.Search.Clear();   // (and what was ticked is shown in its place)
            SayMissing();
            if (!typed) await Reveal(_ticked);
        }

        void Network_Click(object sender, RoutedEventArgs e)
        {
            if (Single)
            {
                string folder = FolderPicker.PickWindows(_window, _window.Title, _chosen.FirstOrDefault());
                if (folder != null) Take(new[] { folder });
                return;
            }
            if (FolderPicker.PickMany(_window, Words.Get("Choose folders"), Words.Get("Select folders")).ToArray() is { Length: > 0 } picked) Take(picked);
        }

        void Folder_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (!(e.OriginalSource is FrameworkElement { DataContext: Spot spot })) { e.Handled = true; return; }
            var menu = new ContextMenu();
            PathCopy.AddIgnore(menu, () => new[] { spot.Path }, () =>
            {
                _chosen.RemoveAll(path => PlaceFinder.SamePath(path, spot.Path));
                _folders.Remove(spot);
                ShowRoom();
                ShowSelection();
            });
            FolderList.ContextMenu = menu;
        }

        async void Done_Click(object sender, RoutedEventArgs e)
        {
            if (_checking || _chosen.Count == 0 || Single && _chosen.Count != 1) return;
            var paths = _chosen.ToArray();
            foreach (string path in paths)
                if (Unavailable(_use, path) is string why) { Whole.Say(Words.Get(why)); return; }
            string target = Target();
            _checking = true;
            IsEnabled = false;
            using var validation = _validation = new CancellationTokenSource();
            using var loading = Loading.Begin(_window, Words.Get("Checking selected locations"), delayBar: _use == LocationUse.Browse);
            try
            {
                // Validate the actual selection, including paths restored from a previous scan.
                // Browse can still open an indexed location on a drive that has since disconnected.
                if (_canOpen?.Invoke(target) != true)
                {
                    string missing = await Task.Run(() => string.Join(", ", paths.TakeWhile(path => !validation.IsCancellationRequested).Where(path => !Core.Scanning.WslSessions.CanRead(path) || !Directory.Exists(path))));
                    if (_closed) return;
                    if (missing.Length != 0)
                    {
                        Whole.Say(string.Format(Words.Get("Couldn't open {0}. Check the path or remove it from your selection."), missing));
                        return;
                    }
                }
                // Leaving out a subfolder can expand a drive into many siblings. Remember only explicit picks.
                if (_use != LocationUse.Drives)
                    Settings.Current.RememberFolders(Single ? paths : paths.Reverse().Intersect(_folders.Select(spot => spot.Path), StringComparer.OrdinalIgnoreCase));
                Result = target;
                _window.Close();
            }
            finally
            {
                _checking = false;
                _validation = null;
                IsEnabled = true;
            }
        }

        // ------------------------------------------------------------------ what is in the place picked on the left

        void Place_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_picking || _use == LocationUse.Drives || !(((ListView)sender).SelectedItem is Spot spot)) return;
            if (Single) SelectFolder(spot);
            if (sender != Tree) Browse(spot);
        }

        void SelectFolder(Spot spot)
        {
            if (_checking || StateOf(spot) == true) return;
            if (spot.Shortcut || _spots.Contains(spot)) Tree.SelectedItem = null;
            Whole.Say(null);
            _ticked = spot.Path;
            if (spot.IsPc) _chosen.Clear();
            else Choose(spot.Path);
            ShowSelection();
        }

        void Browse(Spot spot)
        {
            if (_searching)
            {
                Pick(spot);
                Find(debounce: false);
            }
            else _ = Look(spot);
        }

        /// <summary>One place is picked in the two lists.</summary>
        void Pick(Spot place)
        {
            _picking = true;
            DriveList.SelectedItem = _spots.Contains(place) ? place : null;
            FolderList.SelectedItem = _folders.Contains(place) ? place : null;
            _picking = false;
            _place = place;
            Whole.SearchedPlace = (_searching ? place : ToSearch)?.Name;
            Within.Visibility = Visibility.Visible;
            PlaceName.Text = place.Name;
        }

        /// <summary>Shows a folder in its place, opened down to it: in its drive, or where only a folder of the drive was scanned in that
        /// one, since the sizes are known there.</summary>
        async Task Reveal(string path)
        {
            var from = _place;
            await OpenSaved(path);
            if (_closed || _searching || _place != from) return;   // (another place was picked meanwhile)
            var over = _spots.Where(spot => !spot.IsPc).Concat(_folders.OrderBy(spot => spot.Path.Length)).Where(spot => ScanSet.Contains(spot.Path, path)).ToList();
            bool scanned(string at) => at != null && PlaceFinder.Held(at).Tree != null;
            await Look(over.Find(spot => scanned(spot.Path) && !scanned(FileTree.Above(spot.Path.TrimEnd('\\')))) ?? over.FirstOrDefault() ?? _place ?? _spots[0], path);
        }

        // A saved scan knows the sizes, and finds at once what is looked for.
        async Task OpenSaved(params string[] places)
        {
            using (Loading.Begin(_window, Words.Get("Checking for existing scan results…"), report: false, delayBar: true))
                if (await PlaceFinder.OpenSaved(places, Renewed) && !_closed) ShowSelection();
        }

        /// <summary>The folders of a place, as they were left; the first time opened down to what is chosen in it and what is open.</summary>
        /// <param name="open">Folders to open it down to instead.</param>
        async Task Look(Spot place, string at = null, List<string> open = null)
        {
            Pick(place);
            if (place.Roots == null)
            {
                await OpenSaved(PathsOf(place));
                if (_closed || _searching || _place == null || _place.Path != place.Path) return;
                place = _place;   // (the drives can have been read meanwhile)
            }
            bool first = place.Roots == null;
            _roots = place.Roots ??= PathsOf(place).Select(path =>
            {
                var (tree, node) = PlaceFinder.Held(path);
                return new Spot(this, path, tree: tree, node: node);
            }).ToList();
            _sort.Set(_order.Key ?? (_roots.Exists(root => root.Tree != null) ? "size" : "name"), _order.Key == null ? _roots.Exists(root => root.Tree != null) : _order.Descending);
            ShowColumns();
            Lay();
            ShowPlaceNote();
            // A Linux distro is started by looking into it, so that waits for a click.
            if (first && _roots.Count == 1 && !Wsl.Touches(_roots[0].Path)) await Toggle(_roots[0]);
            var ways = open ?? (first ? _chosen.Concat(_open).ToList() : new List<string>());
            if (at != null) ways.Add(at);
            if (ways.Count == 0) return;
            foreach (var root in _roots.ToArray()) await OpenDown(root, ways);
            if (at == null || _roots != place.Roots || place.Path != null && PlaceFinder.SamePath(at, place.Path)) return;
            int shown = _shown.FindIndex(spot => PlaceFinder.SamePath(spot.Path, at));
            if (shown < 0) return;
            _picking = true;
            Tree.SelectedIndex = shown;
            _picking = false;
            V.ToTop(Tree, shown);
        }

        string[] PathsOf(Spot place) => place.IsPc ? _letters : new[] { place.Path };

        /// <summary>What Windows recorded since a scan was saved has been taken in. Words are looked for again as long as the keyboard is
        /// with them.</summary>
        async void Renewed()
        {
            if (_closed) return;
            bool Old(Spot place) => place.Roots?.Exists(root => root.Tree != null && PlaceFinder.Held(root.Path).Tree != root.Tree) == true;
            foreach (var place in _spots.Concat(_folders).Where(place => place != _place && Old(place))) place.Roots = null;
            if (_searching)
            {
                if (Whole.Search.IsFocused) Find(debounce: false);
                return;
            }
            if (_place == null || !Old(_place)) ShowPlaceNote();
            else await LookAgain();
        }

        /// <summary>Reads the place on show again. The same folders stay open, the same row picked and the list where it was.</summary>
        async Task LookAgain()
        {
            var open = _shown.Where(spot => spot.Opened).Select(spot => spot.Inside[0].Path).ToList();
            string picked = (Tree.SelectedItem as Spot)?.Path;
            double? at = GridColumns.ScrollOf(Tree)?.VerticalOffset;
            _place.Roots = null;
            await Look(_place, open: open);
            if (_closed || _searching) return;
            _picking = true;
            if (picked != null) Tree.SelectedItem = _shown.Find(spot => PlaceFinder.SamePath(spot.Path, picked));
            _picking = false;
            Tree.UpdateLayout();
            if (at is double offset) GridColumns.ScrollOf(Tree)?.ScrollToVerticalOffset(offset);
        }

        async Task OpenDown(Spot spot, List<string> ways)
        {
            if (_closed || !_shown.Contains(spot) || !spot.CanOpen || !ways.Exists(path => !PlaceFinder.SamePath(path, spot.Path) && ScanSet.Contains(spot.Path, path))) return;   // (another place was picked meanwhile)
            if (!spot.Opened) await Toggle(spot);
            if (spot.Opened) foreach (var inner in spot.Inside.ToArray()) await OpenDown(inner, ways);
        }

        readonly GridViewColumn _mark;

        // Without a scan nobody knows how large a folder is, or how much it holds. Where a folder is, only the list of what was found has to say.
        void ShowColumns()
        {
            var columns = new List<GridViewColumn> { _mark, NameColumn };
            if (_roots.Find(root => root.Tree != null)?.Tree is FileTree scanned)
            {
                SizeColumn.Header = Words.Get(scanned.Metric == SizeMetric.Logical ? "Size" : "On disk");   // (measured as in Explore)
                _sort.UpdateHeaders();
                columns.AddRange(new[] { SizeColumn, FilesColumn });
            }
            if (_searching) columns.Add(WhereColumn);
            columns.Add(ChangedColumn);
            _widths.Show(columns, new[] { FilesColumn, ChangedColumn }.Intersect(columns), refit: false);
        }

        void ShowPlaceNote()
        {
            if (_place == null || _searching) return;
            PlaceNote.Text = _roots.Count == 1 && StateOf(_roots[0]) == true && WithInside ? Words.Get("Everything in it is included. Uncheck what you want to leave out.") : "";
            Status.Text = _roots.Find(root => root.Tree != null)?.Tree is FileTree tree ? string.Format(Words.Get("Scanned {0}"), Words.Age(tree.ScannedAt.ToUniversalTime().ToFileTimeUtc()))
                : Words.Get("Not scanned yet, so folder sizes are not known.");
        }

        async Task Toggle(Spot spot)
        {
            if (spot.Inside == null)
            {
                Empty.Text = "";
                if (spot.Tree is FileTree tree)
                {
                    spot.Inside = new List<Spot>();
                    if (tree.IsAlive(spot.Node))
                        foreach (int node in tree.Children(spot.Node))
                            if (tree.IsDir(node) && tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata)) spot.Inside.Add(new Spot(this, spot, tree.GetName(node), node, 0));
                }
                else
                {
                    string path = spot.Path;
                    using var loading = Loading.Begin(_window, Words.Get("Opening the folder…"), report: false, delayBar: true);
                    var found = await Task.Run(() => FolderListing.List(path));
                    if (_closed || !_shown.Contains(spot)) return;
                    var rules = IgnoredPaths.Current;
                    spot.Inside = new List<Spot>();
                    if (found == null)
                    {
                        if (_roots.Count == 1 && spot == _roots[0]) Empty.Text = Words.Get("Couldn’t open this folder. Choose a different location.");
                        else Whole.Say(string.Format(Words.Get("Couldn't open {0}. Check the path and try again."), path));
                    }
                    else
                        foreach (var entry in found)
                            if (entry.IsFolder && !entry.IsHiddenSystem && !rules.Hides(FileTree.Join(path, entry.Name))) spot.Inside.Add(new Spot(this, spot, entry.Name, -1, entry.Modified));
                }
            }
            spot.Opened = !spot.Opened && spot.Inside.Count > 0;
            spot.Changes();
            Lay();
        }

        // A heading was clicked. What was found is all at hand, unless it is more than is listed: then the first of that order are looked for.
        void Sort(string key, bool descending)
        {
            if (!_searching) _order = (key, descending);
            else if (_found > PlaceFinder.Most) { _sort.Applies = true; Find(debounce: false); return; }
            else
            {
                _sort.Applies = true;
                InOrder(_roots);
            }
            Lay();
        }

        void InOrder(List<Spot> spots)
        {
            string key = _sort.Key;
            int way = _sort.Descending ? -1 : 1, named = key is "name" or "where" ? way : 1;
            var logical = Organizer.LogicalComparer.Instance;
            long Value(Spot spot) => key == "changed" ? spot.Modified : spot.Tree == null ? -1 : key == "files" ? spot.Tree.Files[spot.Node] : key == "size" ? spot.Bytes : 0;
            spots.Sort((a, b) =>
            {
                int by = key is "name" or "where" ? 0 : way * Value(a).CompareTo(Value(b));
                if (by == 0 && key == "where") by = named * logical.Compare(a.Location, b.Location);
                return by != 0 ? by : named * logical.Compare(a.Name, b.Name);
            });
        }

        // The open folders one under the other.
        void Lay()
        {
            var order = (_sort.Key, _sort.Descending);
            var shown = new List<Spot>();
            void Add(Spot spot)
            {
                shown.Add(spot);
                if (!spot.Opened) return;
                if (spot.Order != order)
                {
                    spot.Order = order;
                    InOrder(spot.Inside);
                }
                foreach (var inner in spot.Inside) Add(inner);
            }
            foreach (var root in _roots) Add(root);
            _shown = shown;
            _picking = true;
            Whole.Relist(shown, Tree.SelectedItem);
            _picking = false;
        }

        async void Open_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is Button { DataContext: Spot spot }) await Toggle(spot);
        }

        async void Tree_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(ListSelection.DoubleClicked(Tree, e) is Spot { CanOpen: true } spot)) return;
            e.Handled = true;
            await Toggle(spot);
        }

        async void ListKey(object sender, KeyEventArgs e)
        {
            if (!(((ListView)sender).SelectedItem is Spot spot)) return;
            var key = Reading.Along(e.Key);
            bool tree = sender == Tree;
            if (key == Key.Space) Mark(spot);
            // (Enter is the button's, once something is chosen)
            else if (tree && spot.CanOpen && (key == Key.Left ? spot.Opened : key == Key.Right && !spot.Opened || key == Key.Enter && !Whole.Done.IsEnabled))
            {
                e.Handled = true;
                await Toggle(spot);
            }
            else if (tree && key == Key.Left && spot.Above != null)
            {
                Tree.SelectedItem = spot.Above;
                Tree.ScrollIntoView(spot.Above);
                Whole.FocusRow();
            }
            else return;
            e.Handled = true;
        }

        // ------------------------------------------------------------------ what a search finds

        // Words are looked for in the whole PC, wherever the window was, until a place is picked on the left for them. (What is on
        // another PC or in Linux is no part of this one: there it stays with the place that was open.)
        Spot ToSearch => _spots.Count > 0 && (_place?.Path is not string at || Array.Exists(_letters, root => ScanSet.Contains(root, at))) ? _spots[0] : _place;

        /// <summary>Lists the folders the words find, at every depth: in the whole PC, until a place is picked on the left. Without words
        /// the folders are back, open where something was ticked meanwhile.</summary>
        async void Find(bool debounce = true)
        {
            if (_closed) return;
            _finding?.Cancel();
            Empty.Text = "";
            string text = Whole.Search.Text.Trim();
            if (text.Length == 0)
            {
                if (!_searching) return;
                _searching = false;
                _sort.Applies = true;
                await (_ticked != null ? Reveal(_ticked) : Look(_spots.Concat(_folders).FirstOrDefault(spot => spot == _before || spot.Path == _before?.Path) ?? _place));
                return;
            }
            if (!_searching)
            {
                _searching = true;
                _before = _place;
                _ticked = null;
                _sort.Set(null, false);
                _sort.Applies = false;   // (the best match first, until a heading is clicked)
                if (ToSearch is Spot place) Pick(place);
            }
            void List(List<Spot> spots)
            {
                _roots = spots;
                ShowColumns();
                Lay();
            }
            PlaceNote.Text = "";
            Status.Text = "";
            bool path = PickFrame.PathsIn(text) != null;
            var query = Whole.Search.ReadQuery();
            if (path || query.Problem != null || query.IsEmpty || _place == null)
            {
                Empty.Text = path ? Words.Get("Press Enter to choose this folder.") : query.Problem ?? (query.IsEmpty ? "" : PlaceFinder.None(NameSearch.Kind.Folders));
                Within.Visibility = Visibility.Visible;
                List(new List<Spot>());
                return;
            }
            using var edit = _finding = new CancellationTokenSource();
            try
            {
                if (debounce) await _pace.Pause(edit.Token);
                using var loading = Loading.Begin(_window, Words.Get("Finding matching folders…"), report: false, delayBar: true);
                string[] places = PathsOf(_place);
                await OpenSaved(places);
                edit.Token.ThrowIfCancellationRequested();
                var finder = new PlaceFinder(places, query, NameSearch.Kind.Folders);
                long whole = 0;
                await finder.List(_sort.Key, _sort.Descending, Status, _pace, (found, first) =>
                {
                    if (first)
                    {
                        if (found.Count > 0) whole = found.Max(one => one.Size);
                        GridColumns.ScrollOf(Tree)?.ScrollToTop();
                        Tree.SelectedItem = null;
                    }
                    var spots = found.ConvertAll(one => new Spot(this, one, query, whole));
                    if (!first) spots.InsertRange(0, _roots);
                    _found = finder.Total;
                    List(spots);
                }, edit);
                if (_sort.Key != null && finder.Unscanned.Count > 0)
                {
                    // (what came while it was looked through stands behind the rest: in the order asked for only once, when all is there)
                    InOrder(_roots);
                    Lay();
                }
                if (_roots.Count == 0) (Empty.Text, Status.Text) = (PlaceFinder.None(NameSearch.Kind.Folders), finder.Dated);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_closed && !edit.IsCancellationRequested) Status.Text = CopyStatus.Sentence(ex.Message); }
            finally { if (_finding == edit) _finding = null; }
        }
    }
}
