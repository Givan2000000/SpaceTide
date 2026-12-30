using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The drives, Linux distributions and recent groups of this PC: what is free on them, their scans, and what uses the one that
    /// is chosen.  Before the first scan the drives have the whole page.
    /// </summary>
    public partial class HomeView : UserControl, IActivatable, IDetachable, IThemeAware, IPageBar, IPageMenu
    {
        readonly MainWindow _main;
        readonly Figure _free = new Figure(""), _clean = new Figure(Words.Get("Suggested cleanup")), _copies = new Figure(Words.Get("Extra copies")), _month = new Figure(Words.Get("Last 30 days"));
        readonly Action _unwatch;
        List<VolumeInfo> _drives = new List<VolumeInfo>();
        List<WslDistro> _distros = new List<WslDistro>();
        List<WslMount> _mounted = new List<WslMount>();
        string _shownTarget;
        string _chosen;         // the target of the chosen place
        bool _filling;
        PageBar _bar;

        readonly Border _layout;
        bool _tiles;

        public PageBar Bar => _bar ??= new PageBar { Start = _layout, Top = Top };

        public HomeView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            _tiles = ColumnFit.Load("panes").ContainsKey("home.tiles");
            _layout = V.Segments("home-layout", _tiles, SetTiles, (Words.Get("Tiles"), true), (Words.Get("Details"), false));
            _layout.Visibility = Visibility.Collapsed;
            DriveLabel.Follow(this, DriveRenamed);
            foreach (var figure in new[] { _free, _clean, _copies, _month }) Figures.Children.Add(figure);
            _clean.LeadTo(Words.Get("What Cleanup can remove safely. Open it to measure again."), () => _main.ShowView("clean"));
            _copies.LeadTo(Words.Get("The space extra copies take, as Duplicates last found it."), () => _main.ShowView("dupes"));
            _month.LeadTo(Words.Get("Compare with earlier scans."), () => _main.ShowView("changes"));
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += Map.Choose;
            Map.MenuOf = node => Map.ItemCommands(_main, node, UseScan);
            Panes.SideChanged += ShowChosen;
            Grid.SetIsSharedSizeScope(Places, true);
            PathCopy.Keys(Places, () => ChosenPlace?.Paths ?? Array.Empty<string>());
            _unwatch = AppState.I.Watch(onTree: ScanChanged, onData: ScanChanged);
            FolderKinds.Ready += KindsReady;
        }

        /// <summary>Stops listening to the scan (the page is being replaced).</summary>
        public void Detach()
        {
            _unwatch();
            FolderKinds.Ready -= KindsReady;
            // (a drive that does not answer keeps the page until it does: not with the scan)
            Tiles.Children.Clear();
            FirstGroups.Children.Clear();
            Places.Items.Clear();
            Map.Clear();
        }

        /// <summary>The bars take the colors of the new theme.</summary>
        public void ThemeChanged()
        {
            _redraw = true;
            Refresh();
        }

        void ScanChanged()
        {
            if (IsVisible && !_filling) Refresh();
        }

        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            _redraw = true;
            if (tree == AppState.I.Tree) ScanChanged();
        }));

        public void Activated()
        {
            Refresh();
            // The constructor shows Overview while startup decides whether to reopen saved results.
            if (_main.IsLoaded) LoadDrives();
        }

        public void Refresh() => RefreshDriveCards();

        /// <summary>Back from another program, where files may have come or gone: the free space is read again.</summary>
        internal void Returned()
        {
            if (_sinceRead.ElapsedMilliseconds > 10000) LoadDrives();
        }

        // ------------------------------------------------------------------ the menus

        public void FillMenu(PageMenu menu)
        {
            if (Panes.Visibility == Visibility.Visible)
                Panes.Offer(menu, Words.Get("Large numbers and a map beside the list"));
            menu.Line();
            menu.AddExport(_main, null);
            menu.Line();
            menu.AddSchedule(_main);
        }

        void Places_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (ChosenPlace is Place place && (e.CursorLeft < 0 || BoxAt(e) != null)) FillMenu(Places.ContextMenu, place);
            else e.Handled = true;
        }

        /// <summary>What can be done with a drive, a Linux distribution or a group.</summary>
        void FillMenu(ContextMenu menu, Place place)
        {
            menu.Items.Clear();
            var items = new PageMenu(menu.Items);
            items.Add(Words.Get("Show in Disk usage"), () => place.Open(), "IcTreemap", keys: "Enter", enabled: place.Open != null);
            if (place.Paths.Length == 1) items.Add(Words.Get("Open in File Explorer"), () => Actions.OpenFolder(place.Paths[0]), "IcFolderOpen");
            var scan = place.Buttons.Last();
            void Press(Button button, string icon = null) => items.Add(Place.Text(button), () => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), icon, enabled: button.IsEnabled);
            Press(scan, "IcRefresh");
            if (place.Drive != null) foreach (var setting in place.Links) Press(setting, "IcSpeed");
            items.Line();
            void Page(string text, string icon, string view, bool enabled = true) => items.Add(Words.Get(text), () =>
            {
                if (view == "changes") UseScan(place.Tree);
                _main.ShowView(view);
            }, icon, enabled: enabled);
            Page("Disk changes", "IcHistory", "changes", place.Tree != null);
            Page("Apps & games", "IcApps", "apps");
            Page("Cleanup", "IcBroom", "clean");
            if (place.Drive != null) Page("Drive health", "IcDrive", "drives");
            items.Line();
            PathCopy.Add(menu, this, () => place.Paths);
            if (place.Paths.Length != 1) return;
            Pins.AddTo(items, _main, place.Paths[0]);
            items.Line();
            if (place.Drive != null) DriveNameDialog.AddItem(items, _main, place.Drive.Root);
            if (place.Drive?.Eject != null) items.Add(Words.Get("Eject…"), () => _ = EjectDrive(place.Drive), "IcDrive", enabled: !_ejecting);
            items.Add(Words.Get("Properties"), () => Actions.ShowProperties(place.Paths[0]), "IcInfo");
        }

        // ------------------------------------------------------------------ the drives

        /// <summary>Screenshots: made-up drives instead of this PC's (the pictures of a PC with several drives).</summary>
        internal static List<VolumeInfo> FakeDrives = null;   // (only the developer copy sets it)

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>Screenshots: made-up Linux distros instead of this PC's.</summary>
        internal static List<WslDistro> FakeDistros;
        /// <summary>Screenshots: the made-up drives as they are without administrator rights.</summary>
        internal static bool StandardRights;

        internal bool StartedDriveDiscovery => _driveLoad != null;

        /// <summary>Screenshots: --action with any of "standard" (without administrator rights), "many" (eight drives, one almost full),
        /// "one" (a single drive), "group" (two recent groups), "second" (the second drive chosen), "found" (after a cleanup and a search for copies), joined with +.</summary>
        public void PrepareForRender(string action)
        {
            foreach (string part in (action ?? "").Split('+'))
                switch (part)
                {
                    case "standard": StandardRights = true; break;
                    case "found":
                        string today = "," + DateTime.UtcNow.AddHours(-2).Ticks;
                        Settings.Current.LastFound[LastFound.Cleanup] = (8694L << 20) + today;
                        Settings.Current.LastFound[LastFound.Copies] = (21913L << 20) + today;
                        break;
                    case "one": FakeDrives.RemoveRange(1, FakeDrives.Count - 1); break;
                    case "second": _chosen = FakeDrives[1].Root; break;
                    case "group":
                        Settings.Current.ScanSets.Add(ScanSet.Canonical(new[] { @"D:\Photos", @"E:\Photos" }));
                        Settings.Current.ScanSets.Add(ScanSet.Canonical(new[] { @"C:\Users\Alex\Documents", @"C:\Users\Alex\Pictures", @"D:\Work", @"D:\Archive", @"E:\Backup" }));
                        break;
                    case "many":
                        for (char letter = 'F'; letter < 'K'; letter++)
                            FakeDrives.Add(new VolumeInfo
                            {
                                Root = letter + @":\", Letter = letter, Label = letter == 'G' ? "A drive with a rather long name" : "Disk " + letter, FileSystem = "NTFS", BusType = "SATA", IsReady = true,
                                Kind = FakeDrives[1].Kind, TotalBytes = 256L << 30, FreeBytes = (letter == 'G' ? 9L : 80L) << 30, SeekPenalty = false, Trim = true, JournalActive = true,
                            });
                        break;
                }
            LoadDrives();
            Refresh();
        }
#endif

        Task _driveLoad;
        bool _readAgain, _ejecting;

        internal void DrivesChanged()
        {
            if (_driveLoad != null && !_driveLoad.IsCompleted) _readAgain = true;
            else LoadDrives();
        }

        void DriveRenamed(string root, string label)
        {
            if (_drives.Find(drive => string.Equals(drive.Root, root, StringComparison.OrdinalIgnoreCase)) is not VolumeInfo renamed) return;
            renamed.Label = label;
            RefreshDriveCards();
        }

        internal void LoadInitialDrives()
        {
            if (_driveLoad == null) LoadDrives();
        }

        void LoadDrives()
        {
            if (_driveLoad == null || _driveLoad.IsCompleted) _driveLoad = ReadDrives();
        }

        int _driveRead;
        readonly Stopwatch _sinceRead = new Stopwatch();
        List<string> _others = new List<string>();
        readonly HashSet<string> _asking = new HashSet<string>();   // (one question at a time to a share that does not answer)

        async Task ShowLinux(Task<List<WslMount>> reading, int read)
        {
            var mounted = await reading;
            if (read != _driveRead || _main.IsClosed) return;
            _mounted = mounted;
            if (_distros.Count > 0) RefreshDriveCards();
        }

        async Task ReadDrives()
        {
            int read = ++_driveRead;
            var linux = Views.Places.LinuxPlaces();
            using var loading = Loading.Begin(this, Words.Get("Reading available drives"));
            List<WslDistro> distros = null;
            List<string> others = null;
            List<VolumeInfo> found;
#if TESTS
            if (FakeDrives != null) found = FakeDrives;
            else
#endif
            found = await Task.Run(() =>
            {
                distros = Wsl.Distros();   // from the registry: no distro is started by listing them
                others = VolumeInfo.OtherRoots();
                var drives = VolumeInfo.GetAll(localOnly: true, journal: true, late: others);
                DriveReader.FindEjectTargets(drives, DriveQuestion<VolumeInfo>.OnScreen, ready: OfferEject);
                return drives;
            });
            _sinceRead.Restart();
#if TESTS
            found = FakeDrives ?? found;   // screenshots: made-up drives (also when set while this PC's were read)
            distros = FakeDistros ?? (FakeDrives != null ? new List<WslDistro>() : distros);
            if (FakeDrives != null) others = new List<string>();
#endif
            // shares and discs answer in their own time, one that is switched off only when Windows gives up on it, and so does a
            // disk that is slow to wake: until then each stays as it was last seen
            _others = others;
            var seen = _drives.Where(drive => others.Contains(drive.Root) && !found.Exists(known => known.Root == drive.Root)).ToList();
            _drives = seen.Count == 0 ? found : found.Concat(seen).OrderBy(drive => drive.Letter).ToList();
            _distros = distros ?? new List<WslDistro>();
            _ = ShowLinux(linux, read);
            LocationButton.NoteLocalDrives(AllLocal());
            RefreshDriveCards();
            foreach (string root in others) AskOther(root);
            if (_readAgain)
            {
                _readAgain = false;
                _ = Dispatcher.BeginInvoke(new Action(LoadDrives));
            }
        }

        // Each volume can finish separately. A card already on screen needs its button
        // even if another drive never answers. Ignore old replies after a replacement.
        void OfferEject(VolumeInfo drive) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_main.IsClosed && _drives.Contains(drive)) RefreshDriveCards();
        }));

        async void AskOther(string root)
        {
            if (!_asking.Add(root)) return;
            VolumeInfo drive;
            try
            {
                int read;
                do
                {
                    read = _driveRead;
                    drive = await VolumeInfo.Ask(root);
                    if (_main.IsClosed || !_others.Contains(root)) return;
                    if (drive.IsLocal && drive.IsReady)
                        await Task.Run(() => { DriveReader.FindEjectTargets(new List<VolumeInfo> { drive }, DriveQuestion<VolumeInfo>.OnScreen, ready: OfferEject); });
                }
                while (read != _driveRead && !_main.IsClosed);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { return; }   // keep the last answer
            finally { _asking.Remove(root); }

            // A refresh may already have filled this letter from the local drives.
            // A late report from the old list must not remove its replacement.
            if (_main.IsClosed || !_others.Contains(root)) return;
            int at = _drives.FindIndex(known => known.Root == root);
            if (!drive.IsReady && at < 0) return;
            bool local = drive.IsLocal || (at >= 0 && _drives[at].IsLocal);
            if (!drive.IsReady) _drives.RemoveAt(at);
            else if (at >= 0) _drives[at] = drive;
            else _drives.Insert(_drives.FindLastIndex(known => known.Letter < drive.Letter) + 1, drive);
            if (local) LocationButton.NoteLocalDrives(AllLocal());
            RefreshDriveCards();
        }

        async void SetUpTracking(VolumeInfo drive)
        {
            if (!await TrackingSetup.Run(_main, this, drive, RefreshDriveCards)) return;
            await _driveLoad;
            LoadDrives();
        }

        /// <summary>The drives "all drives" means: this PC's own (not network drives), with something in them (not an
        /// empty card reader).</summary>
        List<VolumeInfo> AllLocal() => _drives.Where(d => d.Letter != '\0' && d.IsLocal && d.IsReady).OrderBy(d => d.Letter).ToList();

        internal string LocalTarget { get; private set; }

        void ScanAll_Click(object sender, RoutedEventArgs e) => _main.ScanOverview(LocalTarget);

        // ------------------------------------------------------------------ the list

        void SetTiles(bool tiles)
        {
            _tiles = tiles;
            var saved = ColumnFit.Load("panes");
            if (tiles) saved["home.tiles"] = 1000;
            else saved.Remove("home.tiles");
            ColumnFit.Save("panes", saved);
            RefreshDriveCards();
        }

        /// <summary>Before a scan only the tiles are available. With results, either layout uses the same scan.</summary>
        internal void RefreshDriveCards()
        {
            bool first = AppState.I.Tree == null || _tiles;
            _layout.Visibility = AppState.I.Tree == null ? Visibility.Collapsed : Visibility.Visible;
            // Inactive cards can hold entire old scans and miss changes of theme.
            if (first && Places.Items.Count > 0)
            {
                _chosen = ChosenPlace?.Target ?? _chosen;
                Places.Items.Clear();
                Map.Clear();
            }
            else if (!first && (Tiles.Children.Count > 0 || FirstGroups.Children.Count > 0))
            {
                Tiles.Children.Clear();
                FirstGroups.Children.Clear();
            }
            First.Visibility = first ? Visibility.Visible : Visibility.Collapsed;
            Panes.Visibility = ExploreBtn.Visibility = first ? Visibility.Collapsed : Visibility.Visible;
            // the simple view is the drives; a distro's disk file still shows in the scan of its drive
            var local = AllLocal();
            LocalTarget = local.Count == 0 ? null : ScanSet.Canonical(local.Select(d => d.Root));
            if (_main.InUse == this) _main.UpdateNavigation();
            ScanAll.Visibility = local.Count > (first ? 0 : 1) ? Visibility.Visible : Visibility.Collapsed;
            ScanAll.Content = local.Count == 1 ? string.Format(Words.Get("Scan {0}"), local[0].Letter + ":") : Words.Get("Scan This PC");
            ScanAll.IsEnabled = !_main.BeingScanned(LocalTarget);
            ScanAll.ToolTip = !ScanAll.IsEnabled ? Words.Get("Scanning now") : local.Count < 2 ? null : string.Format(Words.Get("Scan all ready local drives together ({0})"), string.Join(", ", local.Select(d => d.Letter + ":")));

            var places = _drives.Select(DrivePlace).ToList();
            places.AddRange(_distros.Select(LinuxPlace));
            var groups = Settings.Current.ScanSets.Select(GroupPlace).ToList();
            if (AppState.I.Tree is { IsSet: true, LiveSession: not null } live && !groups.Any(p => p.Target == live.Target))
                groups.Insert(0, GroupPlace(live.Target));
            if (first) FillTiles(places, groups);
            else FillList(places, groups);
            _redraw = false;
        }

        bool _redraw;   // the colors are others

        /// <summary>Makes anew what says something else than before; the rest stays as it is, with the pointer and the keyboard on it.</summary>
        void Renew(IList shown, List<Place> places, Func<Place, FrameworkElement> make)
        {
            for (int i = 0; i < places.Count; i++)
            {
                var old = i < shown.Count ? (FrameworkElement)shown[i] : null;
                var previous = old?.Tag as Place;
                // The button is bound to the volume that created it. Two different
                // devices can have the same label, capacity and free space.
                if (old == null || _redraw || previous?.Says() != places[i]?.Says() ||
                    previous?.Drive?.Eject is DriveReader.EjectTarget target && !target.Matches(places[i]?.Drive?.Eject))
                {
                    var made = make(places[i]);
                    if (old != null) shown.RemoveAt(i);   // (a panel refuses another in the same place while the first is in it)
                    shown.Insert(i, made);
                    old = made;
                }
                old.Tag = places[i];
            }
            while (shown.Count > places.Count) shown.RemoveAt(shown.Count - 1);
        }

        void FillTiles(List<Place> places, List<Place> groups)
        {
            Renew(Tiles.Children, places, Tile);
            Renew(FirstGroups.Children, groups, Tile);
            FirstGroupsHead.Visibility = FirstGroups.Visibility = groups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var (total, free) = Room();
            if (_drives.Count == 0) Chosen.Say(null);
            else Chosen.Show(ItemSymbol.Sign("ItemDrive", "Text2"), ToolList.Count(_drives.Count, "drive", "drives"), string.Join(", ", _drives.Select(drive => drive.Root)),
                ChosenCard.Used(total - free, total), new Fact(Format.Bytes(free), Words.Get("Free")));
            Dispatcher.BeginInvoke(new Action(SizeTiles), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        (long Total, long Free) Room()
        {
            var local = AllLocal();
            return (local.Sum(d => d.TotalBytes), local.Sum(d => d.FreeBytes));
        }

        string DriveCount(long free) => ToolList.Count(_drives.Count, "drive", "drives") + ", " + string.Format(Words.Get("{0} free"), Format.Bytes(free));

        void FillList(List<Place> places, List<Place> groups)
        {
            // (a running scan is another tree with every look at it, and still the same place)
            var tree = AppState.I.Tree;
            if (_shownTarget != tree.Target) _chosen = null;
            _shownTarget = tree.Target;
            // what the list had is kept: the place, how far it was scrolled (it stays as it is) and the keyboard
            // A button on another row may have focus far from the selected drive.
            bool typing = Places.SelectedItem is ListBoxItem { IsKeyboardFocused: true };
            _filling = true;
            if (groups.Count > 0) places.Add(null);
            places.AddRange(groups);
            Renew(Places.Items, places, place => place == null ? Heading(Words.Get("Recent scan groups"), groups.Count) : Box(place));
            var boxes = Places.Items.Cast<ListBoxItem>().Where(box => box.Tag is Place).ToList();
            ListBoxItem Find(Func<Place, bool> fits) => boxes.Find(box => fits((Place)box.Tag));
            var chosen = Find(place => place.Target == _chosen) ?? Find(place => place.Target == tree.Target) ?? Find(place => place.Tree == tree) ??
                Find(place => place.Drive != null && string.Equals(place.Target, tree.VolumeRoot, StringComparison.OrdinalIgnoreCase));   // (the drive a folder is on)
            Places.SelectedItem = chosen ??= boxes.FirstOrDefault();
            _filling = false;
            if (typing) chosen?.Focus();
            ShowChosen();
        }

        // ------------------------------------------------------------------ what is chosen

        Place ChosenPlace => (Places.SelectedItem as ListBoxItem)?.Tag as Place;

        /// <summary>The place selected in the list, or the folder on it that was scanned alone.</summary>
        internal string Location => ChosenPlace is not Place place || First.Visibility == Visibility.Visible ? null :
            place.Tree == null || place.Whole && place.Drive != null ? place.Target : place.Tree.Target;

        /// <summary>Chooses a place in the list without moving the other pages.</summary>
        internal void Choose(string target)
        {
            // (drives scanned together that were taken off the list are back on it when they are asked for)
            if (AppState.I.Tree is { IsSet: true, LiveSession: null } open && string.Equals(open.Target, target, StringComparison.OrdinalIgnoreCase) &&
                !Settings.Current.ScanSets.Contains(target, StringComparer.OrdinalIgnoreCase)) Settings.Current.RememberSet(target);
            _shownTarget = AppState.I.Tree?.Target;
            _chosen = target;
            Refresh();
            if (First.Visibility == Visibility.Visible) return;
            Places.UpdateLayout();   // (a box that was just made has no place yet)
            V.ToTop(Places, Places.SelectedIndex, stay: true);
        }

        /// <summary>Selecting a card only changes the map. Opening its results changes the shared scan.</summary>
        void Places_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_filling || !(ChosenPlace is Place place)) return;
            _chosen = place.Target;
            ShowChosen();
        }

        /// <summary>Makes a scan of the list the open one; the page stays as it is.</summary>
        void UseScan(FileTree tree)
        {
            if (tree == AppState.I.Tree) return;
            _filling = true;
            AppState.I.SetTree(tree);
            _filling = false;
            _shownTarget = AppState.I.Tree?.Target;
        }

        void ShowChosen()
        {
            var (total, free) = Room();
            Summary.Text = Panes.SideShown ? ToolList.Count(_drives.Count, "drive", "drives") : DriveCount(free);
            if (!(ChosenPlace is Place place)) return;
            var drive = place.Drive;
            Chosen.Show(ItemSymbol.ForPath(place.Paths.Length == 1 ? place.Target : null, folder: true), place.Name, place.Device ?? string.Join(", ", place.Paths),
                drive != null ? ChosenCard.Used(drive.UsedBytes, drive.TotalBytes) : place.Figure == null ? null : new Fact(place.Figure, Words.Get("On disk")));
            ExploreBtn.IsEnabled = place.Open != null || place.Tree != null;
            if (!Panes.SideShown) return;
            ShowFigures(place, total, free);
            bool open = place.Tree != null;
            Map.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            NoMap.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            if (!open) NoMap.Content = V.Nothing("IcTreemap", place.Open != null ? Words.Get("Results are saved") : string.Format(Words.Get("{0} is not scanned yet"), place.Name),
                Words.Get(place.Open != null ? "Open them to see what uses the space." : "Scan it to see what uses its space."));
            else
            {
                Map.Title = string.Format(Words.Get("What is using {0}"), LocationButton.Label(place.Tree.GetPath(place.Node)));
                Map.Show(place.Tree, place.Node);
            }
        }

        void OpenChosen()
        {
            if (!(ChosenPlace is Place place)) return;
            if (place.Open != null) place.Open();
            else if (place.Tree != null) OpenIn(place.Tree, place.Node);
        }

        void OpenExplore_Click(object sender, RoutedEventArgs e) => OpenChosen();

        void Places_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (BoxAt(e) != null) OpenChosen();
        }

        /// <summary>The box under the pointer; null on a button in it, which has its own use for a click.</summary>
        ListBoxItem BoxAt(RoutedEventArgs e)
        {
            for (var at = e.OriginalSource as DependencyObject; at != null && at != Places; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
                if (at is ButtonBase) return null;
                else if (at is ListBoxItem box) return box;
            return null;
        }

        void Places_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || !(e.OriginalSource is ListBoxItem)) return;
            e.Handled = true;
            OpenChosen();
        }

        // ------------------------------------------------------------------ the figures

        int _figuresFor;

        void ShowFigures(Place place, long total, long free)
        {
            var local = AllLocal();
            _free.Caption = local.Count == 1 ? string.Format(Words.Get("Free on {0}"), local[0].Letter + ":") : string.Format(Words.Get("Free on {0} drives"), local.Count);
            _free.Show(Format.Bytes(free), string.Format(Words.Get("of {0}"), Format.Bytes(total)));
            _free.Picture.Room(total > 0 ? 1 - free / (double)total : 0);
            if (!Found(_clean, LastFound.Cleanup, "measured {0}", "Success")) _clean.Ask(Words.Get("Measure now"), Words.Get("not measured yet"), () => _main.ShowView("clean"));   // (which it does as it opens)
            if (!Found(_copies, LastFound.Copies, "found {0}", "Text")) _copies.Ask(Words.Get("Search now"), Words.Get("not searched for yet"), () =>
            {
                _main.ShowView("dupes");
                _main.GetView<DuplicatesView>("dupes").Find();
            });
            _ = ShowMonth(place);
        }

        static bool Found(Figure figure, string what, string known, string ink)
        {
            if (LastFound.Of(what) is not (long bytes, DateTime when)) return false;
            figure.Show(Format.Bytes(bytes), string.Format(Words.Get(known), Age(when)), bytes > 0 ? ink : "Text");
            return true;
        }

        void NoMonth()
        {
            string none = Words.Get("no scan that old yet");
            _month.Picture.Clear();
            if (Settings.Current.Schedule.IsOff) _month.Ask(Words.Get("Scheduled scans…"), none, () => _main.OpenSettings("schedule"));
            else _month.Show(Format.Unknown, none);   // (it comes by itself)
        }

        /// <summary>What the chosen place grew by in a month, as Disk changes says it.</summary>
        async Task ShowMonth(Place place)
        {
            int request = ++_figuresFor;
            var tree = place.Tree;
            if (tree == null || tree.LiveSession != null)
            {
                NoMonth();
                return;
            }
            string target = place.Target;
            var (total, free) = tree.Capacity(place.Node);
            var (from, sizes) = await Task.Run(() => Snapshots.SizesSince(target, tree.ScannedAt, 30, total - free, tree.FullIndex.Alloc[place.Node]));
            if (request != _figuresFor) return;
            if (sizes == null)
            {
                NoMonth();
                return;
            }
            long change = sizes[sizes.Length - 1] - sizes[0];
            string ink = change > 0 ? "DangerText" : change < 0 ? "Success" : "Text";
            _month.Show(Format.SignedBytes(change), ScanSet.ShortName(target).TrimEnd('\\') + ", " + string.Format(Words.Get("since the scan of {0}"), Format.MonthDay(from)), ink);
            _month.Picture.Course(sizes.Select(size => (double)size).ToArray(), V.Res(ink));
        }
    }

#if TESTS
    public partial class HomeView : IRenderPrep { }
#endif
}
