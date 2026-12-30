using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What takes more and more of the space: every recorded scan of the location over time; pick any two of them, and the
    /// page lists the files and folders that are new, grew, shrank or are gone since, and shows where they are.  Without any
    /// history it lists those that were written recently.
    /// </summary>
    public partial class GrowthView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu
    {
        readonly MainWindow _main;
        FileTree _tree;
        int _scope = -2;
        string _target;
        bool DriveScope => _target.Length == 3 && _target[1] == ':' && _target[2] == '\\';
        (int, FileDateStyle) _styled;
        int _version = -1;
        int _locationsToken;
        DateTime _shownAt;
        bool _recording, _ready;

        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Top = Top };

        public GrowthView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            ButtonMenu.Under(NextScan, ScheduleMenu);
            ButtonMenu.Under(NextScanSmall, ScheduleMenu);
            BackgroundTasks.PlanChanged += ShowPlan;
            ButtonMenu.Under(ChartOptions, ChartMenu);
            TideLook.Changed += ShowLook;
            IsVisibleChanged += (s, e) => ShowPlan();
            ButtonMenu.Under(ColumnsButton, () => (Recent ? _recentColumns : _columns).Menu());
            foreach (var list in new[] { List, RecentList }) RowOnChart.Follow(list, row => row is ItemRow item ? OnMap(item) : -1, Map.Point);
            Search.Answers = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path;
            Search.LeadsTo(List, () => _filtering.Working);
            Search.LeadsTo(RecentList);
            MakeLists();
            MakeHistory();
            MainWindow.OnResetLayouts(this, () => { _timeHeight = UsualHeight; _timeOpen = true; ShowParts(); });
            MakeRecent();
            foreach (var figure in new[] { _free, _written, _since, _month, _week }) Figures.Children.Add(figure);
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += ChooseOnMap;
            Map.MemoryTurned += Refilter;
            Map.MenuOf = MenuOnMap;
            Panes.SideChanged += () =>
            {
                ShowParts();
                ShowMap();
            };
            Parts.RoomChanged += ShowParts;
            FolderKinds.Ready += KindsReady;
            _unwatch = AppState.I.Watch(onData: () => { if (IsVisible) UpdateLocation(); });   // (something was deleted)
            _ready = true;
            ShowParts();
        }

        readonly Action _unwatch;

        /// <summary>Stops listening to the scans (the page is being replaced).</summary>
        public void Detach()
        {
            StopReading();
            BackgroundTasks.PlanChanged -= ShowPlan;
            TideLook.Changed -= ShowLook;
            _unwatch();
            FolderKinds.Ready -= KindsReady;
            _columns.Detach();
            _recentColumns.Detach();
            _layerColumns.Detach();
        }

        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tree != _tree) return;
            List.Items.Refresh();
            RecentList.Items.Refresh();
            _colorOf.Clear();
            _ = ChooseLayers();
        }));

#if TESTS
        /// <summary>Screenshots: --action with any of "oldest" (compare with the first scan), "calendar" (the card a scan is picked in),
        /// "recent", "first" (the first row chosen), "new", "grew", "shrank", "gone", "files", "folders", "bars", "layers", "line" (the forms of the chart), "day", "week", "month", "all" (its range), "hover",
        /// "point" (the mouse on the first folder beside the chart), "inside" (a click on it),
        /// "earlier" (To is an older scan) or words to filter by, joined with +.</summary>
        public void PrepareForRender(string action)
        {
            foreach (string part in (action ?? "").Split('+'))
                switch (part)
                {
                    case "": break;
                    case "calendar": _showCalendar = true; if (_snaps.Count > 0) ShowScanHistory(); break;
                    case "oldest": _pickOldest = true; if (_snaps.Count > 1) OnPointPicked(0, false); break;
                    case "earlier": _pickEarlier = true; if (_snaps.Count > 3) SetComparison(_snaps.Count / 3, _snaps.Count * 2 / 3); break;
                    case "recent": ShowRecent.IsChecked = true; break;
                    case "first": _chooseFirst = true; if (Listing.Items.Count > 0) Listing.SelectedIndex = 0; break;
                    case "new": NewWay.IsChecked = true; break;
                    case "gone": GoneWay.IsChecked = true; break;
                    case "files": KindChoice(NameSearch.Kind.Files).IsChecked = true; break;
                    case "folders": KindChoice(NameSearch.Kind.Folders).IsChecked = true; break;
                    case "grew": GrewWay.IsChecked = true; break;
                    case "shrank": ShrankWay.IsChecked = true; break;
                    case "bars": ((RadioButton)Forms.Children[0]).IsChecked = true; break;
                    case "layers": ((RadioButton)Forms.Children[1]).IsChecked = true; break;
                    case "line": ((RadioButton)Forms.Children[2]).IsChecked = true; break;
                    case "day": Spans.Children.Cast<RadioButton>().First().IsChecked = true; break;
                    case "week": ((RadioButton)Spans.Children[1]).IsChecked = true; break;
                    case "month": ((RadioButton)Spans.Children[2]).IsChecked = true; break;
                    case "all": SpanButton(null).IsChecked = true; break;
                    case "hover": _hoverChart = true; break;
                    case "point": _pointLayer = true; break;
                    case "inside": _enterLayer = true; break;
                    default: Search.Text = part; break;
                }
        }

        bool _showCalendar, _pickOldest, _pickEarlier, _chooseFirst, _hoverChart, _pointLayer, _enterLayer;

        /// <summary>Pictures have no popups: the card stands on the page, where it would open.</summary>
        void PictureCard()
        {
            if (!(_historyPopup.Child is FrameworkElement card)) return;
            UpdateHistoryPicker(center: true);
            _historyPopup.IsOpen = false;
            _historyPopup.Child = null;
            card.HorizontalAlignment = HorizontalAlignment.Left;
            card.VerticalAlignment = VerticalAlignment.Bottom;
            card.Margin = new Thickness(112, 0, 0, 0);
            Parts.Children.Add(card);
        }

        internal IReadOnlyList<Snapshots.Moment> EarlierPointsForTest => _snaps;
        /// <summary>What the comparison lists: "small.txt +28.0 KB".</summary>
        internal string StateForTest => $"{_snaps.Count} earlier, from {Chart.From} to {Chart.To}, {_changes.Count} changes, {_matching.Count} through the filters";
        internal string[] ListedForTest => List.Items.Cast<ChangedItem>().Take(50).Select(row => row.Name + " " + row.ChangeText).ToArray();
#endif

        // ------------------------------------------------------------------ the page's own menu

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu, Words.Get("Large numbers and a map beside the list"));
            menu.Add(TimeTitle.Text, () => TimeOpen = !TimeOpen, on: TimeOpen, enabled: _snaps.Count > 0);
            menu.Line();
            menu.AddExport(_main, null);
            menu.Line();
            menu.Add(Words.Get("Pick or delete saved scans…"), () => ShowScanHistory(), "IcCalendar", enabled: _snaps.Count > 0);
            menu.AddSchedule(_main);
            menu.Add(Words.Get("Action log"), () => _main.ShowView("log"), "IcHistory", tip: Words.Get("File changes made by SpaceTide on this PC"));
        }

        // ------------------------------------------------------------------ the parts of the page

        const double UsualHeight = 272, LeastHeight = 190;   // of the chart of the history
        const double LeastList = 190, LeastMap = 260;        // of the panes over it: the list alone, or the figures and a map worth looking at
        double _timeHeight = UsualHeight;
        bool _timeOpen = true;

        /// <summary>The chart of the history is on show, under the list over the whole width.</summary>
        internal bool TimeOpen
        {
            get => TimePane.Visibility == Visibility.Visible;
            set
            {
                _timeOpen = value;
                KeepParts();
                ShowParts();
                if (value && !TimeOpen && _snaps.Count > 0) Panes.SideOpen = false;   // (the window is too low for both: the map makes room)
            }
        }

        /// <summary>
        /// The chart is as high as it was dragged, and lower where the window is.  Where there is no room for it under a map that
        /// says something, it is left out as a whole; without the map it has room in every window.
        /// </summary>
        void ShowParts()
        {
            double room = Parts.Room, panes = Panes.SideShown ? LeastMap : LeastList;
            bool shown = _timeOpen && _snaps.Count > 0 && (!Panes.SideShown || room <= 0 || room >= panes + LeastHeight);   // (one scan has no course to draw)
            TimePane.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            PanesRow.MinHeight = !shown ? 0 : Panes.SideShown || room <= 0 ? panes : Math.Min(panes, Math.Max(0, room - LeastHeight));
            TimeRow.Height = new GridLength(!shown ? 0 : room <= 0 ? _timeHeight : Math.Max(LeastHeight, Math.Min(_timeHeight, room - panes)));
        }

        // (its height, with 10,000 more while it is closed: beside the shares of the panes)
        void ReadParts()
        {
            if (!ColumnFit.Load("panes").TryGetValue("changes.time", out double kept)) return;
            _timeHeight = Math.Max(LeastHeight, kept % 10000);
            _timeOpen = kept < 10000;
        }

        void KeepParts()
        {
            var kept = ColumnFit.Load("panes");
            kept["changes.time"] = Math.Round(_timeHeight) + (_timeOpen ? 0 : 10000);
            ColumnFit.Save("panes", kept);
        }

        void Grip_DragDelta(object sender, DragDeltaEventArgs e)
        {
            _timeHeight = Math.Max(LeastHeight, Math.Min(Parts.Room - PanesRow.MinHeight, TimePane.ActualHeight - e.VerticalChange));
            ShowParts();
        }

        void Grip_DragCompleted(object sender, DragCompletedEventArgs e) => KeepParts();

        void Grip_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            _timeHeight = UsualHeight;
            ShowParts();
            KeepParts();
        }

        void CloseTime_Click(object sender, RoutedEventArgs e) => TimeOpen = false;

        // ------------------------------------------------------------------ the location

        void ChooseLocation_Click(object sender, RoutedEventArgs e) => _main.OfferLocations(Locations, "changes");

        public void Activated()
        {
            ShowLiveLocations(_main.ActiveScan);
            UpdateLocation();
        }

        internal void UpdateLocation()
        {
            var state = AppState.I;
            var t = state.Tree;
            int scope = state.ExploreRoot;
            if (t != null && t == _tree && scope == _scope && t.Version == _version &&
                _styled == Settings.Current.Written && _shownAt == t.ScannedAt && _recording == Settings.Current.KeepHistory) return;
            string target = state.BrowseTarget;
            if (_tree == null && (t == null || t.LiveSession != null) && _scope == scope && _target == target) return;
            bool changedLocation = !string.Equals(_target, target, StringComparison.OrdinalIgnoreCase);
            _scope = scope;
            _target = target;
            Locations.SetFolder();
            if (changedLocation) ClearHistory();
            if (t != _tree)
            {
                if (changedLocation || Recent) Map.Clear();   // (else what changed stays there until the next scan is compared)
                RecentList.ItemsSource = null;   // (its rows are folders of the scan before)
            }
            if (t == null || t.LiveSession != null)
            {
                _tree = null;
                ClearChanges();
                StopReading();
                Empty.Content = t != null ? V.Nothing("IcHistory", Words.Get("Disk changes"), t.IsSet && scope == t.Root
                        ? Words.Get("Choose a ready location above to see its changes. The combined comparison will appear when the scan finishes.")
                        : Words.Get("Changes will appear when this location finishes scanning."))
                    : V.NeedScan(_main, "IcHistory", Words.Get("Nothing scanned yet"), Words.Get("Scan a drive or folder, then scan it again to compare folder sizes."), "changes");
            }
            Empty.Visibility = t == null || t.LiveSession != null ? Visibility.Visible : Visibility.Collapsed;
            Main.Visibility = Empty.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            Shown.IsEnabled = Main.Visibility == Visibility.Visible;
            if (Empty.Visibility == Visibility.Visible) return;
            _columns.ApplyChoice();
            _recentColumns.ApplyChoice();
            _tree = t;
            // (the recent sums first: they count as a change of the tree, and noted after it the page read it all again
            // the next time it was shown)
            if (t.RecentDays != _recentDays) t.ComputeRecent(_recentDays);
            _version = t.Version;
            _styled = Settings.Current.Written;
            foreach (var choice in Least.Choices) choice.Content = OrMore((long)choice.Tag);
            _shownAt = t.ScannedAt;
            _recording = Settings.Current.KeepHistory;
            FindRecent();
            LoadSnapshots();
        }

        string MissingText() => _scope != _tree.Root || _tree.MissingParts.Length == 0 ? ""
            : string.Format(Words.Get("Missing from this scan: {0}"), string.Join(", ", _tree.MissingParts));

        internal async void ShowLiveLocations(LiveScan scan)
        {
            int token = ++_locationsToken;
            LiveLocations.Visibility = scan?.Parts.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (LiveLocations.Visibility != Visibility.Visible) return;
            var badge = (DataTemplate)FindResource("LocationScanBadge");
            LiveLocations.Show(Array.ConvertAll(scan.Parts, part =>
            {
                string path = part.Path, status = part.Status;
                var ready = part.Ready;
                var button = V.Button(null, async (o, e) => await _main.OpenLocations("changes", path));
                var face = new StackPanel { Orientation = Orientation.Horizontal };
                var name = V.Text(ScanSet.ShortName(path));
                name.MaxWidth = 200;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.VerticalAlignment = VerticalAlignment.Center;
                face.Children.Add(name);
                face.Children.Add(new ContentPresenter { Content = status, ContentTemplate = badge, VerticalAlignment = VerticalAlignment.Center });
                button.Content = face;
                System.Windows.Automation.AutomationProperties.SetName(button, path + ", " + status);
                button.IsEnabled = ready != null;
                button.ToolTip = path;
                button.Margin = V.Space(right: 8);
                return button;
            }));
            // The buttons are usable immediately. Compare each completed location with its own earlier scan.
            using var loading = Loading.Begin(this, Words.Get("Comparing completed locations"));
            for (int i = 0; i < scan.Parts.Length; i++)
            {
                var part = scan.Parts[i];
                var source = part.Ready;
                if (source == null || !Snapshots.Enabled) continue;
                string note = await Task.Run(() =>
                {
                    var before = Snapshots.List(part.Path).FirstOrDefault(s => s.Taken < scan.SetStarted);
                    if (before == null) return Words.Get("First scan");
                    int node = source.FindByPath(part.Path);
                    if (node < 0) return null;
                    long delta = source.FullIndex.Alloc[node] - before.TotalAlloc;
                    return delta == 0 ? Words.Get("No size change")
                        : string.Format(delta > 0 ? Words.Get("Grew {0}") : Words.Get("Shrank {0}"), Format.Bytes(Math.Abs(delta)));
                });
                if (token != _locationsToken) return;
                if (note == null) continue;
                var button = LiveLocations[i];
                var summary = V.Text(note, "Caption");
                summary.Margin = V.Space(left: 7);
                summary.VerticalAlignment = VerticalAlignment.Center;
                ((Panel)button.Content).Children.Add(summary);
                System.Windows.Automation.AutomationProperties.SetHelpText(button, note);
            }
        }

        // ------------------------------------------------------------------ what is chosen

        ListView Listing => Recent ? RecentList : List;

        bool CurrentScan => _tree != null && _tree == AppState.I.Tree;

        /// <summary>The files and folders chosen that the scan on screen has; one that is gone has nothing to be done with.</summary>
        List<int> PickedNodes() => Picked().Where(row => row.Node >= 0).Select(row => row.Node).ToList();

        ItemRow _onMap;   // chosen on the map, and the list does not have it

        List<ItemRow> Picked() => _onMap != null ? new List<ItemRow> { _onMap } : Listing.SelectedItems.Cast<ItemRow>().ToList();

        /// <summary>The box of a row: its own, or that of the nearest folder around it.</summary>
        int OnMap(ItemRow row) => Map.Changes is { Memory: { }, MemoryShown: false } && FileTypes.IsMemoryFile(row.Path) ? -1 : Map.Changes?.NodeOf(row.Path) ?? (Map.Tree == null ? -1 : row.Node >= 0 ? row.Node : NodeAround(row.Path));

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _onMap = null;
            UpdateBar();
        }

        void UpdateBar()
        {
            var chosen = Picked();
            if (chosen.Count == 1)
            {
                var row = chosen[0];
                Chosen.Show(row.Icon, row.Name, row.FullFolder.TrimEnd('\\') + (row.FullFolder.Length > 0 ? "\\" : ""), row.Facts());
                Map.Choose(OnMap(row));
                return;
            }
            Map.Choose(-1);
            if (chosen.Count > 1)
                Chosen.Show(ItemSymbol.Sign("IcFiles", "Text"), string.Format(Words.Get("{0} selected"), chosen.Count.ToString("N0")), string.Join(", ", chosen.Take(3).Select(row => row.Name)) + (chosen.Count > 3 ? ", …" : ""));
            else Chosen.Say(Listing.Items.Count > 1 ? Words.Get("Hold Ctrl or Shift and click to choose several") : null);
        }

        /// <summary>A click on the map: the file or folder in the list, or by itself where the list does not have it.</summary>
        void ChooseOnMap(int node)
        {
            var list = Listing;
            string path = Map.Changes?.PathOf(node) ?? _tree.GetPath(node);
            int place = Recent ? Array.IndexOf(_hotItems, node) : _listed.FindIndex(i => string.Equals(_matching[i].Path, path, StringComparison.OrdinalIgnoreCase));
            if (place >= 0)
            {
                list.SelectedIndex = place;
                V.ToTop(list, place, stay: true);
                return;
            }
            list.UnselectAll();
            _onMap = Recent ? new WrittenItem(this, -1, node) : (ItemRow)Around(path, node);
            UpdateBar();
        }

        /// <summary>A folder that only holds what is listed: what that comes to, and both sizes where the scan on screen says them.</summary>
        ChangedItem Around(string path, int node)
        {
            var (more, less) = Map.Changes.In(node);
            int here = _tree.FindByPath(path);
            bool sized = here >= 0 && Chart.To == _snaps.Count;
            long now = sized ? _tree.FullIndex.Alloc[here] : Math.Max(0, more - less), then = Math.Max(0, now - more + less);
            return new ChangedItem(this, -1, new Snapshots.Change { Path = path, Node = here, Folder = true, Exact = true, Before = true, After = true, Then = then, Now = now }, sized);
        }

        ContextMenu MenuOnMap(int node)
        {
            if (!CurrentScan) return null;
            string path = Map.Changes?.PathOf(node);
            int here = path == null ? node : _tree.FindByPath(path);
            return here >= 0 ? ItemMenu.For(_main, _tree, new[] { here }, keys: false) : PathMenu(() => new[] { path });
        }

        ContextMenu PathMenu(Func<IEnumerable<string>> paths)
        {
            var menu = new ContextMenu();
            PathCopy.Add(menu, _main, paths);
            return menu;
        }

        /// <summary>What can be done with the rows chosen: of what is gone, only the paths can be had.</summary>
        ContextMenu ChosenMenu()
        {
            if (!CurrentScan) return null;
            var nodes = PickedNodes();
            var rows = Picked();
            return nodes.Count == rows.Count ? ItemMenu.For(_main, _tree, nodes) : PathMenu(() => rows.Select(row => row.Path));
        }

        void AttachMenu(ListView list)
        {
            PathCopy.Keys(list, () => list.SelectedItems.Cast<ItemRow>().Select(row => row.Path));
            list.ContextMenu = new ContextMenu();   // without one, the event does not come
            list.ContextMenuOpening += (s, e) =>
            {
                if (CurrentScan && ListSelection.ItemAt(list, e) is ListViewItem item)
                {
                    if (!item.IsSelected)
                    {
                        list.SelectedItems.Clear();
                        item.IsSelected = true;
                    }
                    list.ContextMenu = ChosenMenu();
                }
                else e.Handled = true;
            };
        }

        void OpenChosen()
        {
            if (CurrentScan && Picked().FirstOrDefault() is ItemRow { Node: >= 0 } row) Actions.ShowInExplore(row.Node);
        }

        void List_Open(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt((ListView)sender, e) != null) OpenChosen();
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            var nodes = PickedNodes();
            if (!CurrentScan || nodes.Count == 0) return;
            if (e.Key == Key.Enter) OpenChosen();
            else if (e.Key != Key.Delete) return;
            else if (Keyboard.Modifiers == ModifierKeys.Shift) Actions.DeletePermanently(_main, _tree, nodes);
            else Actions.Recycle(_main, _tree, nodes);
            e.Handled = true;
        }
    }
#if TESTS
    public partial class GrowthView : IRenderPrep { }
#endif
}
