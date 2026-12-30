using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The installed apps and games by what they take on the drives, a map of where that is, the details of the chosen one and
    /// its uninstaller.
    /// </summary>
    public partial class AppsView : UserControl, IActivatable, IDetachable, IThemeAware, IPageBar, IPageMenu, IRefreshable
#if TESTS
        , IRenderPrep
#endif
    {
        const string Hidden = "apps.hidden";   // what View leaves out, kept beside the widths of the columns
        static readonly long Untouched = TimeSpan.FromDays(182).Ticks;

        readonly MainWindow _main;
        internal readonly LocationFilter Locations = new LocationFilter();
        internal readonly SearchBox Search = new SearchBox
        {
            Tag = Words.Get("Filter by name or publisher"),
            ToolTip = null,
            Answers = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path
        };
        readonly Figure _games = new Figure(Words.Get("Games")), _programs = new Figure(Words.Get("Apps")), _untouched = new Figure(Words.Get("Unchanged 6+ months"));
        readonly HeaderSort _sort;
        readonly GridColumns _columns;
        readonly Action _unwatch;
        PageBar _bar;

        List<AppRow> _all = new List<AppRow>();
        long _measured;   // what the measured ones take
        AppRow _chosen;
        InstalledApps _apps, _inventory;
        FileTree _tree, _measuredTree;
        int _version = -1;
        (int, FileDateStyle) _format;
        string _bars = ShareBars.Key;
        bool _behind = ShareBars.BehindRows, _details = true, _syncing;
        CancellationTokenSource _measure;

#if TESTS
        internal FileTree MeasuredSourceForTest => _measuredTree;
#endif

        public AppsView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            RowOnChart.Follow(List, row => row is AppRow { InScan: true } app ? app.App.Node : -1, Map.Point);
            Top.Box = Search;
            Figures.Children.Add(_games);
            Figures.Children.Add(_programs);
            Figures.Children.Add(_untouched);
            var hidden = ColumnFit.Load(Hidden);
            AppRow.Icons = !hidden.ContainsKey("icons");
            _details = !hidden.ContainsKey("details");

            _sort = new HeaderSort(List, (key, descending) => ApplyFilter())
                .Column(AppColumn, "app", descendingFirst: false)
                .Column(BarColumn, "share", descendingFirst: true)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(PublisherColumn, "publisher", descendingFirst: false)
                .Column(VersionColumn, "version", descendingFirst: true)
                .Column(InstalledColumn, "installed", descendingFirst: true)
                .Column(ChangedColumn, "changed", descendingFirst: true)
                .Column(LocationColumn, "location", descendingFirst: false);
            _sort.Set("size", true);
            _columns = new GridColumns(List, "apps")
                .Add(AppColumn, "app", min: 190)
                .Add(BarColumn, "bar", min: 62)
                .Add(SizeColumn, "size", min: 78, max: 120, texts: () => _all.Select(r => r.SizeText), semiBold: true)
                .Add(PublisherColumn, "publisher", min: 90, max: 160, texts: () => _all.Select(r => r.Publisher))
                .Add(VersionColumn, "version", min: 62, max: 150, texts: () => _all.Select(r => r.Version))
                .Add(InstalledColumn, "installed", min: 80, max: 130, texts: () => _all.Select(r => r.Installed))
                .Add(ChangedColumn, "changed", min: 90, max: 170, texts: () => _all.Select(r => r.Changed))
                .Add(ActionsColumn, "actions", min: 80, max: 186, texts: () => new[] { Words.Get("Uninstall…") }, pad: GridColumns.ButtonPad)
                .Add(LocationColumn, "location", min: 120)
                .Fill(AppColumn, LocationColumn, BarColumn).GiveWay(PublisherColumn, InstalledColumn, ChangedColumn).LeaveEmpty(ChangedColumn).BarsTo(SizeColumn)
                .Choose(_sort, SizeColumn, column => column != VersionColumn && column != LocationColumn && (column != BarColumn || !ShareBars.BehindRows));
            ButtonMenu.Under(ColumnsButton, _columns.Menu);

            Search.FilterChanged += Filter_Changed;
            Search.LeadsTo(List);
            Locations.Changed += Filter_Changed;
            Panes.SideUseful = false;   // until the list was read
            PathCopy.Keys(List, () => List.SelectedItems.Cast<AppRow>().Select(row => row.Folder));
            Panes.SideChanged += PanesChanged;
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += node => Choose(RowAt(node));
            Map.MenuOf = node =>
            {
                if (!(RowAt(node) is AppRow row)) return null;
                Choose(row);
                return RowMenu(row);
            };
            Left.Closed += () => { Left.Forget(); ShowChosen(); };
            Left.Changed += ShowStrip;
            ShowStrip();
            Facts.SizeChanged += (s, e) => { if (e.WidthChanged) LayFacts(); };
            _unwatch = AppState.I.Watch(onTree: OtherData, onData: OtherData, onApps: OtherData);
        }

        void OtherData()
        {
            if (!IsVisible) return;
            Rebuild();
            Left.LookAgain(read: false);
        }

        /// <summary>Stops listening to the scan (the page is being replaced).</summary>
        public void Detach()
        {
            _measure?.Cancel();
            Left.Forget();
            _unwatch();
            _columns.Detach();
        }

        public void ThemeChanged()
        {
            foreach (var r in _all) r.Redraw();
        }

        public void Activated()
        {
#if TESTS
            if (CleanupView.NothingRunningForScreenshots) Cli.DemoApps.Show();   // the made-up drive never shows the apps of this PC
#endif
            if (ShareBars.Key != _bars || ShareBars.BehindRows != _behind)
            {
                (_bars, _behind) = (ShareBars.Key, ShareBars.BehindRows);
                _columns.ApplyChoice();
                foreach (var r in _all) r.Redraw();
            }
            _measuredTree = IgnoredPaths.Current.Apply(_measuredTree);
            var t = _measuredTree ?? AppState.I.Tree;
            if (_format != Settings.Current.Written || _apps != AppState.I.Apps || t != _tree || (t != null && t.Version != _version)) Rebuild();
            Left.LookAgain(read: true);
        }

        // ---- the row under the title, and its menus

        public PageBar Bar => _bar ??= new PageBar { Start = PlaceBar(), Top = Top };

        void MeasureLocations_Click(object sender, RoutedEventArgs e) => MeasureSizes();

        FrameworkElement PlaceBar()
        {
            var says = V.Text(Words.Get("Apps on"), brush: V.Res("Text2"));
            says.VerticalAlignment = VerticalAlignment.Center;
            says.Margin = V.Space(left: 4, right: 8, bottom: 1);   // (on the line of the words on the button)
            OneLine.SetDrop(says, 1);
            return new OneLine { VerticalAlignment = VerticalAlignment.Center, Children = { says, Locations } };
        }

        public void FillMenu(PageMenu menu)
        {
            menu.Add(Words.Get("Details"), () =>
            {
                bool shown = _details && Panes.SideShown;
                _details = !shown;
                if (_details) Panes.SideOpen = true;
                RememberLook();
                ShowChosen();
            }, on: _details && Panes.SideOpen);
            Panes.Offer(menu, Words.Get("Large numbers and a map beside the list"));
            menu.Add(Words.Get("App icons"), () => ShowIcons(!AppRow.Icons), on: AppRow.Icons, tip: Words.Get("Without them each app has its initial in the color of its kind: games green, apps blue"));
            menu.Line();
            menu.Add(Words.Get("Read the list again"), Refresh, "IcRefresh", keys: "F5");
            menu.Add(Words.Get("Windows app settings"), InstalledApps.OpenAppsSettings, "IcOpenExternal", tip: Words.Get("Open the list of installed apps in Windows Settings"));
        }

#if TESTS
        internal GridColumns ColumnsForTest => _columns;
#endif

        void RememberLook()
        {
            var hidden = new Dictionary<string, double>();
            if (!AppRow.Icons) hidden["icons"] = 100;
            if (!_details) hidden["details"] = 101;
            ColumnFit.Save(Hidden, hidden);
        }

        void ShowIcons(bool on)
        {
            AppRow.Icons = on;
            RememberLook();
            foreach (var row in _all) row.Redraw();
            if (on) LoadIcons(_all);
        }

        void OpenSettings_Click(object sender, RoutedEventArgs e) => InstalledApps.OpenAppsSettings();

        public bool CanRefresh => true;
        public string RefreshTip => Words.Get("Read the list again") + " (F5)";
        public void Refresh() => AppState.I.LoadAppsAsync();

        // ---- what is installed

        async void Rebuild()
        {
            _measuredTree = IgnoredPaths.Current.Apply(_measuredTree);
            var t = _measuredTree ?? AppState.I.Tree;
            _tree = t;
            _version = t?.Version ?? -1;
            _format = Settings.Current.Written;
            _apps = AppState.I.Apps;
            if (_apps.All.Count == 0)
            {
                _all.Clear();
                var reading = AppState.I.AppsLoading;
                if (reading != null && !reading.IsCompleted)
                {
                    using var loading = Loading.Begin(this, Words.Get("Reading installed apps and games"));
                    Total(0, 0, Words.Get("Reading the list of apps and games…"), known: false);
                    await reading;
                    if (_apps.All.Count > 0 || reading != AppState.I.AppsLoading) return;
                }
                Total(0, 0, Words.Get("No installed apps found."));
                return;
            }
            _inventory = t == AppState.I.Tree ? _apps : _apps.ForMeasurement(t);
            _all = AppRow.Measure(_inventory, t, out long measured, out long games);
            if (IgnoredPaths.Current.Active) _all.RemoveAll(r => IgnoredPaths.Current.Hides(r.App.DiskFolder));
            // bars compare every app with the largest one
            long most = _all.Count == 0 ? 0 : _all.Max(r => r.Bytes);
            foreach (var r in _all) r.Most = most;
            Total(measured, games, null);
            LoadIcons(_all);
        }

        /// <summary>The numbers of the page, its list and its map.</summary>
        /// <param name="empty">Why nothing is listed.</param>
        /// <param name="known">The list was read: until then there is nothing to count.</param>
        void Total(long measured, long games, string empty, bool known = true)
        {
            int counted = _all.Count(r => r.Measured), gameCount = _all.Count(r => r.App.IsGame), programCount = _all.Count - gameCount;
            string programs = known ? ToolList.Count(programCount, "app", "apps") : "", played = known ? ToolList.Count(gameCount, "game", "games") : "";
            Found.Text = known ? programs : Words.Get("Apps and games");
            _measured = measured;

            // Until something was measured, what the installers reported.
            string Size(long bytes, bool game)
            {
                if (counted > 0) return Format.Bytes(bytes);
                long said = _all.Where(r => r.App.IsGame == game).Sum(r => r.Bytes);
                return said > 0 ? "~" + Format.Bytes(said) : Format.Unknown;
            }
            // A total that some are missing from says how many it is of.
            string Of(bool game, int all, string count)
            {
                int some = _all.Count(r => r.App.IsGame == game && (counted > 0 ? r.Measured : r.Bytes > 0));
                return some == all || counted == 0 && some == 0 ? count : string.Format(Words.Get(counted > 0 ? "{0} of {1} measured" : "{0} of {1} sizes known"), some.ToString("N0"), counted > 0 ? ToolList.Count(all, game ? "game" : "app", game ? "games" : "apps", of: true) : all.ToString("N0"));
            }
            var (green, blue) = (Theme.Live("ItemInk" + FileCategory.Data), Theme.Live("ItemInk" + FileCategory.Apps));
            _games.Show(Size(games, true), Of(true, gameCount, played));
            if (measured > 0) _games.Picture.Parts(new double[] { games, measured - games }, new[] { green, blue });
            else _games.Picture.Clear();
            _programs.Show(Size(measured - games, false), Of(false, programCount, programs));
            _programs.Picture.Bars(_all.Where(r => r.Measured && !r.App.IsGame).Select(r => (double)r.Bytes).OrderByDescending(bytes => bytes).Take(12).ToArray(), color: blue);
            long since = DateTime.Now.ToFileTimeUtc() - Untouched;
            var still = _all.Where(r => r.Modified > 0 && r.Modified < since).ToList();
            long idle = still.Sum(r => r.Bytes);
            _untouched.Show(counted == 0 ? Format.Unknown : Format.Bytes(idle), counted == 0 ? Words.Get("not measured yet") : ToolList.Count(still.Count, "app or game", "apps and games"));
            _untouched.Picture.Bars(still.Select(r => (double)r.Bytes).OrderByDescending(bytes => bytes).Take(12).ToArray(), color: Theme.Live("Muted"));

            bool map = _tree != null && counted > 0;
            Map.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
            NoMap.Visibility = map || _all.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Panes.SideUseful = known && _all.Count > 0;
            if (map) Map.Show(_tree, _tree.Root);
            MeasureLocations.ToolTip = Words.Get(Locations.Paths.Length == 0 ? "Read the drives your apps are on to measure them on disk." : "Scan the selected locations to measure installed apps on disk.");
            Empty.Say(empty);
            ApplyFilter();
            ShowStrip();
            _columns.ContentChanged();
        }

        // ---- the list

        void SortHeader_Loaded(object sender, RoutedEventArgs e)
        {
            var header = (GridViewColumnHeader)sender;
            if (header.Role != GridViewColumnHeaderRole.Normal || header.Column == null) return;
            header.Focusable = header.Column != ActionsColumn;
            // WPF creates these headers from right to left, and again when other columns are chosen.
            var columns = ((GridView)List.View).Columns;
            var row = VisualTreeHelper.GetParent(header);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(row); i++)
                if (VisualTreeHelper.GetChild(row, i) is GridViewColumnHeader { Column: not null } other) other.TabIndex = columns.IndexOf(other.Column);
        }

        void SortHeader_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Space or Key.Enter) || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            if (!e.Held()) ((GridViewColumnHeader)sender).RaiseEvent(new RoutedEventArgs(GridViewColumnHeader.ClickEvent));
        }

        void Filter_Changed(object sender, EventArgs e) => ApplyFilter();

        void ApplyFilter()
        {
            if (_sort == null || _syncing) return;
            string q = Search.Text.Trim();
            var paths = Locations.Paths;
            // The tab is a section of the list, which its own head counts; what is typed or picked in a menu filters that.
            bool onlyGames = KindGames.IsChecked == true;
            var section = onlyGames ? _all.FindAll(r => r.App.IsGame) : KindAll.IsChecked == true ? _all
                : _all.FindAll(r => !r.App.IsGame && r.App.IsStore == (KindStore.IsChecked == true));
            if (_all.Count > 0)
            {
                int games = section.Count(r => r.App.IsGame), programs = section.Count - games;
                string played = ToolList.Count(games, "game", "games"), others = ToolList.Count(programs, "app", "apps");
                Found.Text = games == 0 && !onlyGames ? others : programs == 0 ? played : string.Format(Words.Get("{0} and {1}"), others, played);
            }
            IEnumerable<AppRow> rows = section;
            if (paths.Length > 0) rows = rows.Where(r => paths.Any(p =>
                (!string.IsNullOrEmpty(r.Folder) && ScanSet.Contains(p, r.Folder)) ||
                (!string.IsNullOrEmpty(r.App.DiskFolder) && ScanSet.Contains(p, r.App.DiskFolder))));
            var filter = Search.ReadQuery();
            if (q.Length > 0) rows = rows.Where(r => NameSearch.Matches(new NameSearch.Row
                { Name = r.Name, Text = r.Name + "\n" + r.App.Publisher, Folder = r.Folder, Size = r.Bytes, Modified = r.Modified }, filter));
            bool d = _sort.Descending;
            IOrderedEnumerable<AppRow> Texts(Func<AppRow, string> text) => d ? rows.OrderByDescending(text, StringComparer.CurrentCultureIgnoreCase) : rows.OrderBy(text, StringComparer.CurrentCultureIgnoreCase);
            // (without a day last, whichever way)
            IOrderedEnumerable<AppRow> Days(Func<AppRow, long> day) => d ? rows.OrderByDescending(day) : rows.OrderBy(r => day(r) is long at && at > 0 ? at : long.MaxValue);
            var sorted = _sort.Key switch
            {
                "app" => Texts(r => r.Name),
                "publisher" => Texts(r => r.Publisher),
                "version" => d ? rows.OrderByDescending(r => VersionKey(r.Version)) : rows.OrderBy(r => VersionKey(r.Version)),
                "installed" => Days(r => r.App.InstallDate?.Ticks ?? 0),
                "changed" => Days(r => r.Modified),
                "location" => Texts(r => r.Folder),
                _ => d ? rows.OrderByDescending(r => r.Bytes) : rows.OrderBy(r => r.Bytes),
            };
            var visible = sorted.ToList();
            if (filter.Problem != null) visible.Clear();
            string chosen = _chosen?.App.Key;
            _syncing = true;
            List.ItemsSource = visible;
            _syncing = false;
            List.SelectedItem = visible.FirstOrDefault(r => r.App.Key == chosen);
            if (List.SelectedItem == null && _chosen != null) Take(null);

            if (_all.Count > 0 && section.Count == 0) Empty.Say(Words.Get(onlyGames ? "No installed games found." : "No installed apps found."));
            else if (_all.Count > 0) Empty.Show(visible.Count == 0, filter.Problem);
            ActiveFilters.Say(visible.Count, section.Count, Search.PatternNotice);
            ActiveFilters.Show(ClearFilters,
                (paths.Length == 0 ? null : paths.Length == 1 ? string.Format(Words.Get("Location: {0}"), paths[0]) : string.Format(Words.Get("{0} locations"), paths.Length),
                    () => Locations.SetTarget(null), string.Join(", ", paths)),
                (q.Length == 0 ? null : ActiveFilterBar.Typed(q), () => Search.Text = "", null));
            if (Map.Visibility == Visibility.Visible) Map.Light(visible.Where(r => r.InScan).Select(r => r.App.Node));
        }

        void ClearFilters()
        {
            _syncing = true;
            try
            {
                Locations.SetTarget(null);
                Search.Text = "";
            }
            finally { _syncing = false; }
            ApplyFilter();
        }

        /// <summary>Versions in number order (10.2 after 9.8), padded so they compare as text.</summary>
        static string VersionKey(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var part in v.Split('.', '-', ' '))
                sb.Append(int.TryParse(part, out int n) ? n.ToString("D10") : part).Append('.');
            return sb.ToString();
        }

        // ---- measuring

        /// <summary>The drives the apps are on.</summary>
        string AppDrives() => ScanSet.Canonical(_all.Where(r => r.App.DiskFolder.Length > 0).Select(r => Path.GetPathRoot(r.App.DiskFolder)).Distinct(StringComparer.OrdinalIgnoreCase));

        void MeasureHere_Click(object sender, RoutedEventArgs e) => MeasureSizes();

        async void MeasureSizes()
        {
            if (_measure != null) return;
            string source = Locations.Target ?? AppDrives();
            if (source.Length == 0) source = Path.GetPathRoot(Environment.SystemDirectory);
            // The scan on show has them already: what changed since is read.
            if (_tree != null && _tree == AppState.I.Tree && MainWindow.AvailableTree("explore", source) == _tree)
            {
                _main.Rescan();
                return;
            }
            using var stop = _measure = new CancellationTokenSource();
            using var button = new RunningButton(MeasureLocations, stop, Words.Get("Stop"));
            using var turn = _main.ScheduleWork("apps", Words.Get("Measure install locations"), stop.Token);
            Locations.IsEnabled = MeasureHere.IsEnabled = false;
            try
            {
                if (!await turn.Ready) return;
                using var loading = Loading.Begin(this, Words.Get("Measuring installed apps"));
                var tree = await ToolFileSource.Read(source, stop.Token);
                if (!stop.IsCancellationRequested) { _measuredTree = tree; Rebuild(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { _main.Toast(Words.Get("Could not measure install locations.") + " " + ScanException.Said(ex.Message, Words.Get), kind: NoteKind.Failure); }
            finally { _measure = null; Locations.IsEnabled = MeasureLocations.IsEnabled = MeasureHere.IsEnabled = true; }
        }
    }
}
