using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Programs;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>How much room Explore's chart has: its card on the page, the whole window, or the whole screen.</summary>
    public enum ChartRoom { Page, Window, Screen }

    public partial class ExploreView : UserControl, IDetachable, IThemeAware, IPageBar, IPageMenu
    {
        readonly TreeRowList _rows = new TreeRowList();
        bool _suppress;
        int _treeVersion;
        SizeMetric _treeMetric;
        bool _ready;
        bool _firstLayout = true;
        IFolderChart[] _charts;                 // in the order of ChartKind
        GridColumns _columns;
        ChartKind _kind = ChartKind.Sunburst;
        // the scan through Explore's filters, when any are on (AppState's own otherwise)
        static ExploreScope S => ExploreScope.I;



        // Files need neither a folder chevron nor the treemap zoom outline.
        sealed class TreeCells : DataTemplateSelector
        {
            public DataTemplate Entry, File, Location;
            public override DataTemplate SelectTemplate(object item, DependencyObject container)
            {
                if (item is TreeRow row)
                {
                    if (row.ScanStatus != null) return Location;
                    if (File != null && !row.CanOpen) return File;
                }
                return Entry;
            }
        }

        public ExploreView()
        {
            InitializeComponent();
            MainWindow.RegisterLayout(ChartCard, on => { _arranging = on; UpdateArrangement(); }, ResetLayout);
            NameColumn.CellTemplateSelector = new TreeCells
            {
                Entry = (DataTemplate)FindResource("TreeName"), File = (DataTemplate)FindResource("FileName"),
                Location = (DataTemplate)FindResource("LiveLocationName")
            };
            new FolderLines(TreeList, NameColumn, i => i < _rows.Rows.Count ? _rows.Rows.DepthAt(i) : 0, 16, 12);
            // Only live locations need an extra presenter and a binding that tracks scan status.
            BarColumn.CellTemplateSelector = new TreeCells
            {
                Entry = (DataTemplate)FindResource("SizeShare"), Location = (DataTemplate)FindResource("LiveSizeShare")
            };
            _charts = new IFolderChart[] { Sunburst, Treemap, Icicle, Bars, Bubbles, Flow, Squares, Scatter, Cloud, Timeline, Sizes, Kinds, FolderMap, Pie, Pie3D };
            ApplyMainDisplays();
            BuildChartShortcuts();
            ButtonMenu.Under(ColumnsButton, ColumnsMenu);
            ButtonMenu.Under(DepthButton, DepthMenu, CancelDepth);
            ListenToFilters();
            InitFiles();
            _ready = true;
            TreeList.Visibility = Visibility.Collapsed;
            Loaded += ShowFirstLayout;
            _columns = new GridColumns(TreeList, "explore")
                // (a location's scan is told in the bar's column, LiveSizeShare: the names need no more room while it scans)
                .Add(NameColumn, "name", min: 190, least: 150, max: 300, pad: 80, texts: () => _rows.Rows.Select(r => r.Name),
                    extraPad: () => (_rows.HasDetails ? (DriveList ? 44 : 28) : 0) + (Settings.Current.BoldFolderPercent > 0 ? 14 : 0))
                .Add(BarColumn, "bar", min: 88)
                .Add(SizeColumn, "size", max: 240, texts: () => DriveList ? new[] {
                    Settings.Current.ExploreMeasure == TreeMeasure.Files ? Format.Count(int.MaxValue) :
                    Settings.Current.ExploreMeasure is TreeMeasure.Percentage or TreeMeasure.Share ? Format.Percent(1) : Format.Bytes(long.MaxValue) }
                    : _rows.Rows.Select(r => r.SizeText), semiBold: true)
                .Add(PercentColumn, "totalPercent")
                .Add(ParentShareColumn, "ofFolder", min: 70)
                .Add(FilesColumn, "files", max: 110, texts: () => DriveList ? new[] { Format.Count(int.MaxValue) } : _rows.Rows.Select(r => r.FilesText))
                .Add(ChangedColumn, "changed", max: 212, texts: LongestChanges)
                .Add(RecentColumn, "recent", max: 110, texts: () => DriveList ? new[] { Format.Bytes(long.MaxValue) } : _rows.Rows.Select(r => r.RecentText))
                .Fill(NameColumn, BarColumn);
            _columns.NameRoom = 240;
            // a click on a header sorts each folder's contents by that column (the charts stay largest first)
            TreeList.SetValue(ItemMenu.PickedProperty, new Func<(FileTree, IList<int>)>(() => _rows.Tree is { } tree && tree == S.Tree ? (tree, SelectedNodes(tree)) : default));
            _sort = new HeaderSort(TreeList, (key, descending) =>
            {
                Settings.Current.ExploreSort = key;
                Settings.Current.ExploreDescending = descending;
                Settings.Current.Save();
                _rows.Order = SortOrder(key, descending);
                RebuildTree();
            })
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(BarColumn, "share", descendingFirst: true)
                .Column(PercentColumn, "totalShare", descendingFirst: true)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(ParentShareColumn, "parentShare", descendingFirst: true)
                .Column(FilesColumn, "files", descendingFirst: true)
                .Column(ChangedColumn, "changed", descendingFirst: true)
                .Column(RecentColumn, "recent", descendingFirst: true);
            SetUpColumns();
            var settings = Settings.Current;
            if (settings.ExploreKeepSort && _sort.HasKey(settings.ExploreSort)) _sort.Set(settings.ExploreSort, settings.ExploreDescending);
            else ResetTreeSort();
            foreach (var chart in _charts) Listen(chart);
            RowOnChart.Follow(TreeList, row => row is TreeRow { ScanStatus: null } item ? item.Node : -1, PointAt);
            S.TreeChanged += OnTreeChanged;
            S.FolderChanged += OnFolderChanged;
            S.SelectionChanged += OnSelectionChanged;
            S.DataChanged += OnDataChanged;
            S.AppsChanged += OnAppsChanged;
            FolderKinds.Ready += OnKindsReady;
            FullInfo.KindsNamed = () => KeyNamesKinds;
            ChartCard.IsVisibleChanged += (s, e) => FullInfo.NamingChanged();
            ChartCard.IsVisibleChanged += (s, e) => { if (ChartCard.IsVisible ? _legendWaits || _itemColor == null : ChartCard.Visibility != Visibility.Visible) BuildLegend(); };
            Body.SizeChanged += (s, e) => FitPaneMinimums();
            HeightSplitter.SizeChanged += (s, e) => { if (e.HeightChanged) FitPaneMinimums(); };
            Splitter.SizeChanged += (s, e) => { if (e.WidthChanged) FitPaneMinimums(); };
            ChartBody.SizeChanged += (s, e) =>
            {
                FitToolbar();
                PlaceFigures();
            };
            IsVisibleChanged += (s, e) =>   // what changed while another page was on screen
            {
                if (IsVisible && _fittedUnseen) FitToolbar();
                FollowSearch();
            };
            ChartSplit.SizeChanged += ChartSplit_SizeChanged;
            ApplyToolbarMode();
            ApplyPaneLayout();
            RestorePanels();
            // The folder change below builds the legend with the restored chart and colours.
            ShowChart(Settings.Current.Chart, updateLegend: S.Tree == null);
            if (S.Tree != null) OnTreeChanged();
            TreeList.ItemsSource = _rows.Rows;
            if (S.Tree != null) OnFolderChanged();
            else ShowEmptyState(true);
        }

        async void ShowFirstLayout(object sender, RoutedEventArgs e)
        {
            // Building the page, drawing its chart and realizing its file rows each cost a layout pass on
            // the first visit. Let navigation, keyboard input and Stop run between those passes.
            Loaded -= ShowFirstLayout;
            await Dispatcher.Yield(DispatcherPriority.Background);
            _firstLayout = false;
            if (S.Tree != null)
            {
                Body.Visibility = Visibility.Visible;
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
            _columns.FitAhead(FolderPane.ActualWidth, FolderPane.ActualHeight);
            TreeList.Visibility = Visibility.Visible;
            V.ToTop(TreeList, TreeList.SelectedIndex, stay: !_jump);
            _jump = false;
        }

        /// <summary>Simple view uses the compact chart header with the display options in its menu.</summary>
        public void ApplySimple() => ApplyToolbarMode();

        void ApplyToolbarMode()
        {
            Switches.Visibility = Settings.Current.Simple ? Visibility.Collapsed : Visibility.Visible;
            UpdateChartHeader();
            FitLegend();
        }

        /// <summary>What fills each folder is worked out (on another thread): its rows take their colours.</summary>
        void OnKindsReady(FileTree tree) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (S.Tree != tree) return;
            foreach (var row in _rows.Rows.Realized) row.RefreshKind();
            Pinned.Refresh();
            UpdateFullInfo();
            if (_charts[(int)_kind].Mode == ColorMode.Type) BuildLegend();
        }));

        internal void UpdateScanStates() => _rows.UpdateScanStates();

        // A scan replaces these rows repeatedly. Size the columns for their units, independently of which drive is ready.
        static bool DriveList => S.Tree?.IsSet == true && S.ExploreRoot == S.Tree.Root;

        /// <summary>What the row over the chart needs without the legend, as it was fitted last.</summary>
        double _toolsWidth;
        bool _fittedUnseen;   // (the words of a button cannot be measured before it is on screen)

        /// <summary>
        /// The row over the chart gives way in steps as the chart gets narrower: the names of the shortcuts, the word before
        /// the colours, the shortcuts themselves (the menu after them has them all), the colours and the full screen button
        /// (both are in the chart's settings too).  What is left over is the legend's.
        /// </summary>
        void FitToolbar()
        {
            if (MainHeading.Visibility == Visibility.Visible)
            {
                if (_fullScreenPanel == null) FitPanelPicker(_mainPicker, _kind);
                FitLegend();
                return;
            }
            double room = ChartTools.ActualWidth;
            _fittedUnseen = !IsVisible;
            for (int step = 0; ; step++)
            {
                NameShortcuts(step < 1);
                ChartShortcuts.Visibility = step < 3 ? Visibility.Visible : Visibility.Collapsed;
                UpdateChartButton(alone: step >= 3);
                if (step >= 6) ChartMenuName.Visibility = Visibility.Collapsed;
                MapZoom.ShowWords(ZoomOutBtn, step < 2);
                ColourPicker.Caption = step < 2 ? Words.Get("Color by") : "";
                ColourPicker.Visibility = step < 4 && _kind != ChartKind.FolderMap ? Visibility.Visible : Visibility.Collapsed;
                FullButton.Visibility = step < 5 && _room == ChartRoom.Page ? Visibility.Visible : Visibility.Collapsed;
                AddChartBtn.Visibility = _room == ChartRoom.Screen ? Visibility.Collapsed : Visibility.Visible;
                if (step == 6 || room <= 0 || ToolsNeed() <= room) break;
            }
            FitLegend();
        }

        double ToolsNeed()
        {
            var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
            _toolsWidth = 0;
            foreach (UIElement item in ChartTools.Children)
            {
                if (item == LegendArea || item.Visibility != Visibility.Visible) continue;
                // measured afresh: a part that changed inside it (the name of the chosen chart) is not measured again
                // through an element that did not
                InvalidateMeasures(item);
                item.Measure(any);
                _toolsWidth += item.DesiredSize.Width;
            }
            return _toolsWidth;
        }

        static void InvalidateMeasures(DependencyObject element)
        {
            if (element is UIElement e) e.InvalidateMeasure();
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(element); i < n; i++) InvalidateMeasures(VisualTreeHelper.GetChild(element, i));
        }

        /// <summary>The menu after the shortcuts: all charts, or the one on show where no shortcut is there to say it.</summary>
        void UpdateChartButton(bool alone)
        {
            var chart = Charts.Of(_kind);
            bool current = alone || !IsShortcut(_kind);
            ChartMenuName.Text = current ? chart.Name : string.Format(Words.Get("All {0} charts"), Charts.All.Length);
            ChartMenuName.Visibility = Visibility.Visible;
            ViewMore.IsChecked = current;
            System.Windows.Automation.AutomationProperties.SetName(ViewMore, string.Format(Words.Get("Choose chart. Current chart: {0}"), chart.Name));
            ViewMoreIcon.Data = Visuals.Icon(current ? chart.Icon : "IcShapes");
            ViewMore.ToolTip = Words.Get("Choose a chart or arrange shortcuts (C shows the next chart)");
        }

        Window Owner => Window.GetWindow(this);

        // ------------------------------------------------------------------ state changes

        /// <summary>Stops listening to every app-wide event (the page is being replaced): a forgotten one would keep
        /// the page, its charts and the scan they draw alive.</summary>
        /// <summary>The legend takes the palette of the new theme (the charts are drawn again by the window).</summary>
        public void ThemeChanged() => BuildLegend();

        internal void ChartAppearanceChanged(ChartKind kind)
        {
            if (kind == ChartKind.Treemap) { TreemapAppearanceChanged(); return; }
            ApplyDisplay(kind, _charts[(int)kind], DisplayFor(kind));
            foreach (var panel in _panels)
                if (panel.Kind == kind) ApplyDisplay(kind, panel.Chart, DisplayFor(kind, panel));
            if (_kind == kind) BuildLegend();
        }

        internal void TreemapAppearanceChanged()
        {
            ApplyPaneLayout();
            UpdateLegendVisibility();
            Treemap.Refresh();
            foreach (var panel in _panels)
                if (panel.Kind == ChartKind.Treemap) panel.Chart.Refresh();
            if (_kind == ChartKind.Treemap) BuildLegend();
        }

        public void Detach()
        {
            S.TreeChanged -= OnTreeChanged;
            S.FolderChanged -= OnFolderChanged;
            S.SelectionChanged -= OnSelectionChanged;
            S.DataChanged -= OnDataChanged;
            S.AppsChanged -= OnAppsChanged;
            FolderKinds.Ready -= OnKindsReady;
            _kindSums.Drop();
            DetachSearch();
            _rows.CancelDepth();
            _columns.Detach();
        }

        void OnAppsChanged()
        {
            _rows.RefreshAll();
            ApplyColumns(refit: true);
        }

        void OnTreeChanged()
        {
            ResetTreemapInput();
            UpdateZoomMarker();
            var t = S.Tree;
            ShowEmptyState(t == null);
            if (t == null)
            {
                _charts[(int)_kind].SetData(null, -1);
                if (_kind != ChartKind.Treemap) Treemap.SetData(null, -1);
                foreach (var panel in _panels) panel.Chart.SetData(null, -1);
                _kindSums.Drop();
                _legendEntries.Clear();
                Legend.Children.Clear();
            }
            _suppress = true;
            if (_rows.Tree?.Target != t?.Target) _chartChose = false;
            int beside = Beside(t);
            var place = HoldPlace(t, beside);
            OpenInOrder();
            _treeVersion = t?.Version ?? -1;
            _treeMetric = t?.Metric ?? SizeMetric.OnDisk;
            SyncMeasure();
            _rows.Reset(t, S.ExploreRoot);
            ShowLocation();
            place();
            _suppress = false;
            if (beside >= 0) S.Select(beside);
            if (_rows.LiveDepth is int depth) _ = ChangeDepth(depth, restoreLive: true);
            UpdateColumnHeaders();
            _columns.ContentChanged();
            FollowSearch();
            ShowPanes();
            Pinned.Refresh();
        }

        void ShowEmptyState(bool empty)
        {
            if (empty) { Locations.SetTarget(null); BuildCrumbs(); SetRoom(ChartRoom.Page); }   // no scan, no chart to fill the window with
            Strip.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            Body.Visibility = empty || _firstLayout ? Visibility.Collapsed : Visibility.Visible;
            Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty && Empty.Content == null && Application.Current.MainWindow is MainWindow main)
                Empty.Content = V.NeedScan(main, "IcTreemap", Words.Get("Nothing scanned yet"), Words.Get("Scan a drive or folder to explore its files by size."), "explore");
        }

        void UpdateColumnHeaders()
        {
            var t = S.Tree;
            BarColumn.Header = ScanningLocations && ShareBars.BehindRows ? Words.Get("Status") : Settings.Current.ExploreMeasure == TreeMeasure.Files ? Words.Get("File proportion") : Words.Get("Size proportion");
            SizeColumn.Header = Settings.Current.ExploreMeasure == TreeMeasure.Files ? Words.Get("File count") :
                Settings.Current.ExploreMeasure == TreeMeasure.Percentage ? Words.Get("% of folder") :
                Settings.Current.ExploreMeasure == TreeMeasure.Share ? Words.Get("% of location") :
                t != null && t.Metric == SizeMetric.Logical ? Words.Get("Size") : Words.Get("On disk");
            RecentColumn.Header = t == null ? Words.Get("Recent writes") : string.Format(Words.Get("Changed in {0} days"), t.RecentDays);
            _columns?.Least(NameColumn, ScanningLocations ? 118 : 150);   // ("C:\\" needs less than a folder's name, and how its scan goes stands beside it)
            ApplyColumns();   // the measure may now show what another column did, and the order goes by
            if (_sort != null && TwinOfMeasure(_sort.Key == "parentShare" ? "ofFolder" : _sort.Key == "totalShare" ? "totalPercent" : _sort.Key)) _sort.Set("size", _sort.Descending);
            _sort?.UpdateHeaders();
        }

        HeaderSort _sort;

        /// <summary>
        /// How a folder's children are put in order for a column; null for the scan's own order (largest first).
        /// The sort keys are read once per folder, so even a folder with 100,000 entries sorts in a moment.  Entries that
        /// are alike in the column stay in the scan's order, both ways round: a refresh moves none of them about.
        /// </summary>
        internal Action<FileTree, int[]> SortOrder(string key, bool descending)
        {
            if (key == "share" || key == "totalShare" || key == "parentShare") key = "size"; // siblings have the same denominators
            if (key == "size" && Settings.Current.ExploreMeasure == TreeMeasure.Files) key = "fileCount";
            if (key == "size" && descending) return null;
            return (t, a) =>
            {
                if (a.Length < 2) return;
                int[] sorted;
                if (key == "name")
                {
                    var names = new string[a.Length];
                    for (int i = 0; i < a.Length; i++) names[i] = a[i] < 0 ? _rows.SortDetails.Get(a[i]).Name : t.GetName(a[i]);
                    sorted = ParallelSort.SortBy(a, names, StringComparer.CurrentCultureIgnoreCase, descending);
                }
                else if (key == "type" || key == "app")
                {
                    // A to Z, and the entries without one (folders, or folders that are no app's) after them
                    var names = new string[a.Length];
                    // (each kind's name as the column shows it, looked up once rather than once per entry)
                    var kinds = new string[(int)FileCategory.Folder + 1];
                    for (int k = 0; k < kinds.Length; k++) kinds[k] = TreeRow.KindText((FileCategory)k);
                    for (int i = 0; i < a.Length; i++)
                    {
                        int n = a[i];
                        names[i] = n < 0 ? "" : key == "app" ? S.Apps.ForNode(n)?.Name ?? "" : t.IsDir(n) ? "" : kinds[(int)FileTypes.Of(t, n)];
                    }
                    sorted = ParallelSort.SortBy(a, names, NamedFirst, descending);
                }
                else
                {
                    var k = new long[a.Length];
                    for (int i = 0; i < a.Length; i++)
                    {
                        int n = a[i];
                        if (n < 0)
                        {
                            k[i] = key == "size" || key == "disk" ? _rows.SortDetails.Bytes(n) : 0;
                            continue;
                        }
                        k[i] = key == "fileCount" ? (t.IsDir(n) ? t.Files[n] : 1) : key == "files" ? t.Files[n] : key == "changed" ? t.Modified[n] : key == "recent" ? (t.Recent != null ? t.Recent[n] : 0) :
                            key == "disk" ? _rows.SortDetails?.Bytes(n) ?? t.Alloc[n] : key == "logical" ? t.Size[n] :
                            key == "folders" ? t.Dirs[n] : _rows.SortDetails?.Bytes(n) ?? t.MetricOf(n);
                    }
                    sorted = ParallelSort.SortBy(a, k, Comparer<long>.Default, descending);
                }
                if (sorted != a) Array.Copy(sorted, a, a.Length);
            };
        }

        void OnFolderChanged()
        {
            var t = S.Tree;
            if (t == null) return;
            int f = S.Folder;
            UpdateZoomMarker();
            if (FollowListRoot()) ShowLocation();
            // Hidden charts bind to the current folder on selection. Never retain the old scan in them.
            if (_kind != ChartKind.Treemap && Treemap.HasData) Treemap.SetData(null, -1);
            GiveFolder(_charts[(int)_kind], t, f);
            foreach (var panel in _panels) GiveFolder(panel.Chart, t, f);
            BuildCrumbs();
            BuildLegend();
            SyncList(folderChanged: true);
            FollowSearch();
            UpdateFullInfo();
        }

        void GiveFolder(IFolderChart chart, FileTree t, int folder)
        {
            if (chart is TreemapChart map) map.Scanning = t.LiveSession != null;
            chart.Files = _drawn;
            chart.Amount = Amount;
            chart.SetData(t, folder);
        }

        void RedrawCharts()
        {
            if (_kind != ChartKind.Treemap && Treemap.HasData) Treemap.SetData(null, -1);   // (it is filled again when it is chosen)
            foreach (var chart in ChartsOnShow)
            {
                chart.Files = _drawn;
                chart.Amount = Amount;
                chart.Refresh();
            }
            BuildLegend();
        }

        Func<long, string> Amount => Settings.Current.ExploreMeasure == TreeMeasure.Share ? ShareOf : null;

        /// <summary>A size as its share of the location, the same as in the list.</summary>
        string ShareOf(long bytes)
        {
            long whole = _rows.Whole(S.Tree, S.ExploreRoot);
            return whole <= 0 ? Format.Bytes(bytes) : Format.Percent(Math.Min(1, bytes / (double)whole));
        }

        /// <summary>The row under the mouse, outlined on every chart on show.</summary>
        void PointAt(int node)
        {
            RowOnChart.Outline(_charts[(int)_kind], S.Tree, S.Folder, node);
            foreach (var panel in _panels) RowOnChart.Outline(panel.Chart, S.Tree, S.Folder, node);
        }

        /// <summary>What the charts frame as chosen: nothing where a search came after the choice, as in the strip below.</summary>
        int Marked => Searching && _results.List.PickedCount == 0 && !_chartChose ? -1 : S.Selected;

        void MarkChosen()
        {
            _charts[(int)_kind].SetHighlight(Marked);
            foreach (var panel in _panels) panel.Chart.SetHighlight(Marked);
        }

        void OnSelectionChanged()
        {
            if (!_steppingSelection) _reselectChildren.Clear();
            if (!AppState.I.Renewing && !_renewing)
            {
                if (Searching && !_choosing) _results.List.Pick(0, -1);   // something in the charts was chosen instead
                _chartChose = Searching && !_choosing;
            }
            UpdateFullInfo();
            MarkChosen();
            if (TreeList.SelectedItem is TreeRow r && (r.Node == S.Selected || r.IsDetail && S.Selected < 0)) return;
            // a key in the list moves on from the row it chose, at once; what the charts choose is shown once they are drawn
            if (TreeList.IsKeyboardFocusWithin) RevealAndSelect(S.Selected);
            else SyncList(folderChanged: false);
        }

        /// <summary>
        /// The row that takes the place of the one chosen where that one is gone (deleted, or not in this newer scan): the next
        /// one beside it, else the one before, else its folder.  -1 while the chosen one is still there, and after a scan's
        /// first results: what was pasted meanwhile is in none of its lists yet and is chosen again once it is read.
        /// </summary>
        int Beside(FileTree t)
        {
            const int most = 2000;   // (rows looked at to each side)
            var rows = _rows.Rows;
            var old = _rows.Tree;
            int at = TreeList.SelectedIndex;
            if (at <= 0 || at >= rows.Count || old == null || t == null || old.Target != t.Target || old.LiveSession != null || rows.NodeAt(at) < 0 || Now(at) >= 0) return -1;
            int depth = rows.DepthAt(at);
            for (int step = 1; step >= -1; step -= 2)
                for (int i = at + step; i > 0 && i < rows.Count && Math.Abs(i - at) < most && rows.DepthAt(i) >= depth; i += step)
                    if (rows.DepthAt(i) == depth && Now(i) is int there and >= 0) return there;
            for (int i = at - 1; i >= 0; i--)
                if (rows.DepthAt(i) < depth) { if (Now(i) is int there and >= 0) return there; depth = rows.DepthAt(i); }
            return -1;

            int Now(int row) => NowIn(t, row);
        }

        /// <summary>What a row of the list is in this scan, a newer one of the same place or the same; -1 where it is gone.</summary>
        int NowIn(FileTree t, int row)
        {
            var old = _rows.Tree;
            int node = _rows.Rows.NodeAt(row);
            return node < 0 ? -1 : old != t ? AppState.I.Find(t, old.GetPath(node)) : t.IsAlive(node) ? node : -1;
        }

        int _heldChoice = -1;   // chosen before the rows were made anew and still: nobody asked to be taken to it

        /// <summary>
        /// Call it before the rows are made anew for the same place (a refresh, something deleted), and what it returns after: the row
        /// chosen, where it is in sight, else the first one in sight that is still there, then stands where it stood.
        /// </summary>
        Action HoldPlace(FileTree t, int beside)
        {
            var rows = _rows.Rows;
            var old = _rows.Tree;
            var scroll = GridColumns.ScrollOf(TreeList);
            _heldChoice = -1;
            if (scroll == null || rows.Count == 0 || old == null || t == null || old.Target != t.Target) return () => { };
            double row = LazyRows.RowIn(scroll, rows.Count), was = scroll.VerticalOffset;
            if (row <= 0) return () => { };
            int top = Math.Min((int)Math.Ceiling(was / row - 0.01), rows.Count - 1), end = Math.Min(rows.Count, (int)((was + scroll.ViewportHeight) / row)), chosen = TreeList.SelectedIndex;
            _heldChoice = chosen >= 0 ? NowIn(t, chosen) : -1;
            if (_heldChoice < 0) _heldChoice = beside;
            int held = chosen >= top && chosen < end ? _heldChoice : -1, at = chosen;
            for (int i = top; held < 0 && i < end; i++) held = NowIn(t, at = i);
            var several = TreeList.SelectedItems.Count < 2 ? null : new HashSet<int>(TreeList.SelectedItems.Cast<TreeRow>().Where(picked => !picked.IsDetail)
                .Select(picked => old != t ? AppState.I.Find(t, old.GetPath(picked.Node)) : t.IsAlive(picked.Node) ? picked.Node : -1).Where(node => node >= 0));
            return () =>
            {
                if (held >= 0 && _rows.Find(held) is TreeRow now) scroll.ScrollToVerticalOffset(Math.Max(0, was + (_rows.Rows.IndexOf(now) - at) * row));
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>   // (once the list has followed: SyncList)
                {
                    _heldChoice = -1;
                    // several chosen rows stay chosen, unless something else was chosen since
                    if (!(several?.Count > 1) || S.Tree != t || TreeList.SelectedItems.Count != 1 || !(TreeList.SelectedItem is TreeRow one) || !several.Contains(one.Node)) return;
                    var again = Enumerable.Range(0, _rows.Rows.Count).Where(i => several.Contains(_rows.Rows.NodeAt(i))).Select(i => (object)_rows.Rows[i]).ToList();
                    if (again.Count < 2) return;
                    _suppress = true;
                    try { SelectRows.Invoke(TreeList, new object[] { again }); }
                    finally { _suppress = false; }
                    UpdateFullInfo();
                }));
            };
        }

        bool _listQueued, _listFolderChanged;
        bool _jump;   // someone asked to be taken to what is chosen, and the list has not gone there yet

        /// <summary>Takes the list to the folder or file chosen: it comes to the top of the list, a folder with what is in it below.</summary>
        internal void GoToChosen()
        {
            _jump = true;
            SyncList(folderChanged: true);
        }

        /// <summary>
        /// The folder list follows the chart once the chart is drawn and the input read: revealing a row deep in a long
        /// list costs more than drawing the chart, and while the wheel or the keys move quickly only the folder they stop
        /// in is revealed.
        /// </summary>
        void SyncList(bool folderChanged)
        {
            _listFolderChanged |= folderChanged;
            if (_listQueued) return;
            _listQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SyncListNow));
        }

        void SyncListNow()
        {
            _listQueued = false;
            bool folderChanged = _listFolderChanged;
            _listFolderChanged = false;
            var t = S.Tree;
            if (t == null || S.Folder < 0 || Searching) return;   // (the folders are out of sight: they follow once they are back)
            int f = S.Folder;
            int selected = S.Selected;
            int sel = _kind == ChartKind.Treemap || t.IsAncestorOrSelf(f, selected) ? selected : f;
            var expanded = folderChanged && f != S.ExploreRoot ? ExpandCurrentFolder() : null;
            if (sel >= 0 && (folderChanged || !(TreeList.SelectedItem is TreeRow shown && shown.Node == sel)))
                RevealAndSelect(sel, sel == f ? expanded : null, jump: true);
            if (TreeList.IsVisible) _jump = false;
            if (folderChanged && _openWhenReady != null)
            {
                int pending = t.FindByPath(_openWhenReady);
                if (pending >= 0 && t.ChildCount[pending] > 0 && _rows.Find(pending) is TreeRow row)
                {
                    _rows.Expand(row);
                    _openWhenReady = null;
                }
            }
        }

        void OnDataChanged()
        {
            var tree = S.Tree;
            bool metricChanged = tree != null && _treeMetric != tree.Metric;
            bool structureChanged = tree != null && _treeVersion != tree.Version;
            if (structureChanged && _treemapMenu?.IsOpen == true) _treemapMenu.IsOpen = false;
            _treeVersion = tree?.Version ?? -1;
            if (metricChanged)
            {
                _treeMetric = tree.Metric;
                _suppress = true;
                SyncMeasure();
                _suppress = false;
            }
            UpdateColumnHeaders();
            FollowListRoot();
            ShowLocation();
            if (metricChanged || structureChanged)
            {
                int beside = Beside(tree);
                var place = HoldPlace(tree, beside);
                RebuildTree(beside);
                place();
                _renewing = true;
                if (beside >= 0) S.Select(beside);
                _renewing = false;
            }
            else
            {
                _rows.RefreshAll();
                if (TreeList.SelectedItem == null) SelectVisibleAncestor();
            }
            _columns.ContentChanged();
            Pinned.Refresh();
            RedrawCharts();
            BuildCrumbs();
            FollowSearch();
            UpdateFullInfo();
        }

        // Only an explicit change of location can replace the top row. A chart follows its own folder.
        bool FollowListRoot()
        {
            if (_rows.Root == S.ExploreRoot) return false;
            _suppress = true;
            try
            {
                OpenInOrder();
                _rows.Reroot(S.ExploreRoot);
            }
            finally { _suppress = false; }
            UpdateColumnHeaders();
            _columns.ContentChanged();
            Pinned.Refresh();
            return true;
        }

        /// <param name="jump">The list goes there from elsewhere, not from row to row.</param>
        void RevealAndSelect(int node, TreeRow row = null, bool jump = false)
        {
            if (S.Tree == null || node < 0) return;
            row ??= _rows.Reveal(node);
            if (row == null) return;
            _suppress = true;
            TreeList.SelectedItem = row;
            if (jump && (_jump || node != _heldChoice)) V.ToTop(TreeList, TreeList.SelectedIndex, stay: !_jump);
            else if (node != _heldChoice) TreeList.ScrollIntoView(row);
            _suppress = false;
            if (TreeList.IsKeyboardFocusWithin) (Owner as MainWindow)?.KeysToRow(TreeList);
        }

        // ------------------------------------------------------------------ toolbar

        string _openWhenReady;
        internal TreeRow ExpandCurrentFolder()
        {
            var tree = S.Tree;
            int folder = S.Folder;
            if (tree == null || folder < 0 || _rows.Tree != tree) return null;
            _openWhenReady = tree.LiveSession != null && tree.ChildCount[folder] == 0 ? tree.GetPath(folder) : null;
            var row = _rows.Reveal(folder);
            if (row != null) _rows.Expand(row);
            return row;
        }

        void ShowLocation() => Locations.SetFolder(_room == ChartRoom.Page ? null : WideLocation);

        void Locations_Click(object sender, RoutedEventArgs e) =>
            (Owner as MainWindow)?.OfferLocations(Locations, "explore");

        // This trail belongs to the charts. Its buttons zoom within the shared location.
        void BuildCrumbs()
        {
            var t = S.Tree;
            bool zoomed = t != null && S.Folder != S.ExploreRoot;
            ChartPath.Visibility = zoomed && Settings.Current.ExploreChartVisible ? Visibility.Visible : Visibility.Collapsed;
            var way = new List<(string, string, Action)>();
            var nodes = new List<int>();
            for (int v = zoomed ? S.Folder : -1; v >= 0; v = t.Parent[v])
            {
                int node = v;
                nodes.Add(node);
                string name = node != S.ExploreRoot ? t.ShownName(node) :
                    t.IsSet && node == t.Root ? LocationButton.Label(t.Target) : t.GetPath(node);
                string tip = Format.Bytes(t.MetricOf(node));
                if (node == S.Folder) tip = t.GetPath(node) + "\n" + tip;
                way.Add((name, tip, Into(node)));
                if (node == S.ExploreRoot) break;
            }
            Crumbs.Show(way, menu: at => MenuOf(nodes[at]));
        }

        ChartRoom _room, _under;      // where the chart is, and where it was before it took the whole screen
        ChartPanel _fullScreenPanel;  // null when the main chart fills the screen

        internal ChartKind VisibleChartKind => _fullScreenPanel?.Kind ?? _kind;
        IFolderChart VisibleChart => _fullScreenPanel?.Chart ?? _charts[(int)_kind];
#if TESTS
        internal FrameworkElement ShownChartForTest => VisibleChart as FrameworkElement;
#endif

        void FullScreen_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();

        void LeaveFull_Click(object sender, RoutedEventArgs e) => LeaveEnlarged();

        /// <summary>F11: the chart on the whole screen, and back to where it was.</summary>
        public void ToggleFullScreen() => ToggleFullScreen(null);

        void ToggleFullScreen(ChartPanel panel) => SetRoom(_room == ChartRoom.Screen ? _under : ChartRoom.Screen, panel);

        /// <summary>Esc: one step back - from the whole screen to where the chart was before, from the whole window
        /// to the page.  False when the chart was on the page.</summary>
        public bool LeaveEnlarged()
        {
            if (_room == ChartRoom.Page) return false;
            SetRoom(_room == ChartRoom.Screen ? _under : ChartRoom.Page);
            return true;
        }

        /// <summary>Back to the page whatever the chart filled (another page opens, the window closes).</summary>
        public void LeaveFull() => SetRoom(ChartRoom.Page);

        /// <summary>
        /// Gives the chart its card on the page, the whole window or the whole screen.  On the window or the screen
        /// the list steps aside and the main window hides what is around the page; the toolbar stays -
        /// the way up and back, the path, the chart's switches - and one line under the chart says what is selected.
        /// The chart keeps its usual selection, zoom and context menu.
        /// </summary>
        void SetRoom(ChartRoom room, ChartPanel panel = null)
        {
            if (S.Tree == null || !Settings.Current.ExploreChartVisible) room = ChartRoom.Page;
            if (room != _room)
            {
                bool screenChanged = room == ChartRoom.Screen || _room == ChartRoom.Screen;
                if (room == ChartRoom.Screen) _under = _room;
                _fullScreenPanel = room == ChartRoom.Screen ? panel : null;
                _room = room;
                bool wide = room != ChartRoom.Page;
                Toolbar.Visibility = LeaveFullBtn.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
                ApplyPaneLayout();
                LeaveFullBtn.ToolTip = room == ChartRoom.Screen ? Words.Get("Exit full screen (Esc)") : Words.Get("Return to the folder list (Esc)");
                if (screenChanged && _panels.Count > 0) ArrangePanels();
                else FitToolbar();
                if (screenChanged) UpdateLegendVisibility();
                var main = Application.Current.MainWindow as MainWindow;
                main?.SetChartRoom(room);
                ShowLocation();
                BuildCrumbs();
                string leave = Words.Get("Esc or F11 leaves full screen");
                if (room == ChartRoom.Screen) main?.Toast(leave);
                else main?.EndToast(leave);
                UpdateFullInfo();
                if (_ready) VisibleChart.Refresh();
            }
        }

        int _lastTurn, _turned;
        IFolderChart _wheelChart;
        Point _wheelAt;
        int _wheelDelta;
        bool _wheelQueued;

        /// <summary>
        /// A chart goes a folder in towards the pointer, or one out, for each notch.  With Ctrl the treemap steps the selection
        /// instead, to the folder around it and back.
        /// </summary>
        void Chart_Wheel(object sender, MouseWheelEventArgs e)
        {
            if (S.Tree == null || S.Folder < 0) return;
            var chart = ChartUnder(e.OriginalSource);
            if (chart == null) return;
            e.Handled = true;
            if (KindOf(chart) == ChartKind.Treemap && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                StepSelection(e.Delta);
                return;
            }
            QueueTurn(chart, e.Delta, e.GetPosition((IInputElement)chart));
        }

#if TESTS
        /// <summary>The wheel turned over this point of the chart of the toolbar, as the mouse turns it (queued).</summary>
        internal void QueueTurnForTest(int delta, Point at) => QueueTurn(_charts[(int)_kind], delta, at);
#endif

        void QueueTurn(IFolderChart chart, int delta, Point at)
        {
            // Notches that come faster than the chart is drawn are added up and taken together once the input is read:
            // a quick spin goes as many folders as it was turned, and the chart is drawn for the folder it ends in.
            if (chart != _wheelChart) _wheelDelta = 0;
            _wheelChart = chart;
            _wheelAt = at;
            _wheelDelta += delta;
            if (_wheelQueued) return;
            _wheelQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _wheelQueued = false;
                int turned = _wheelDelta;
                _wheelDelta = 0;
                if (((UIElement)_wheelChart).IsVisible) Turn(_wheelChart, turned, _wheelAt);
            }));
        }

#if TESTS
        /// <summary>The wheel turned over this point of the chart of the toolbar.</summary>
        internal void WheelAt(int delta, Point at, bool control = false)
        {
            if (S.Tree == null || S.Folder < 0) return;
            if (control && _kind == ChartKind.Treemap) StepSelection(delta);
            else Turn(_charts[(int)_kind], delta, at);
        }
#endif

        /// <summary>
        /// One folder for each notch of the wheel (120), every notch counted: a touchpad or a fine wheel sends smaller
        /// turns, which add up to a notch first; a pause or a turn the other way starts the count afresh.
        /// </summary>
        void Turn(IFolderChart chart, int delta, Point at)
        {
            var t = S.Tree;
            if (t == null || S.Folder < 0) return;
            int now = Environment.TickCount;
            if (unchecked(now - _lastTurn) > 300 || (delta > 0) != (_turned > 0)) _turned = 0;
            _lastTurn = now;
            _turned += delta;
            int steps = _turned / 120;
            _turned %= 120;
            bool treemap = KindOf(chart) == ChartKind.Treemap;   // (what is chosen in it stays chosen)
            for (; steps < 0 && S.CanGoUp; steps++)
                if (treemap) S.GoUp();
                else WheelOut();
            // Going back can change the space above the chart. Use the new bounds
            // for this turn, even if the next frame has not run yet.
            if (steps > 0 && chart is UIElement { IsArrangeValid: false } view) view.UpdateLayout();
            // in: the folder under the pointer, then the one under it in that folder's chart, laid out but not drawn
            for (int under = -1; steps > 0; steps--)
            {
                int node = chart.NodeAt(at);
                if (node >= 0) under = node;
                else if (treemap) node = under;   // (it is not laid out before it is drawn; between two bubbles there is nothing to open)
                while (node >= 0 && node != t.Root && t.Parent[node] != S.Folder) node = t.Parent[node];
                if (node < 0 || node == t.Root || !t.IsDir(node) || t.ChildCount[node] == 0) break;
                if (treemap && S.Selected >= 0 && t.IsAncestorOrSelf(node, S.Selected)) S.Navigate(node);
                else WheelInto(node);
            }
        }

        /// <summary>One turn of the wheel towards you: the chart shows the folder above.</summary>
        internal void WheelOut()
        {
            S.GoUp();
            S.Select(S.Folder);
        }

        /// <summary>One turn of the wheel away from you over a folder of the chart: the chart shows that folder.</summary>
        internal void WheelInto(int node)
        {
            S.Select(node);
            S.Navigate(node);
        }

        Action Into(int node)
        {
            var again = AppState.Again(S.Tree, node);
            return () =>
            {
                if (again(S.Tree) is int now && now >= 0) WheelInto(now);
                else Main.Toast(Words.Get("The scan changed. Select the items again."));
            };
        }

        /// <summary>The N key: names in the chart, or none.</summary>
        public void ToggleNames()
        {
            var kind = VisibleChartKind;
            bool names = DisplayFor(kind, _fullScreenPanel).Labels ?? Settings.Current.ChartNames;
            SetChartLabels(kind, _fullScreenPanel, !names);
        }

        bool _settingKind;

        static bool IsShortcut(ChartKind kind) => Array.IndexOf(Settings.Current.ChartOrder, kind, 0, Charts.ShortcutCount) >= 0;

        void BuildChartShortcuts()
        {
            var drag = new OrderDrag(ChartShortcuts, Orientation.Horizontal, (from, gap) =>
            {
                var order = Settings.Current.ChartOrder;
                if (!Charts.Move(order, order[from], gap)) return;
                ApplyChartOrder(order);
            });
            for (int i = 0; i < Charts.ShortcutCount; i++)
            {
                var button = new RadioButton { Style = (Style)FindResource("ChartShortcut") };
                int slot = i;
                button.Checked += (s, e) => { if (_ready && !_settingKind) ShowChart(Settings.Current.ChartOrder[slot]); };
                ChartShortcuts.Children.Add(button);
                drag.Attach(button, slot);
            }
            RefreshChartShortcuts();
        }

        void RefreshChartShortcuts()
        {
            _settingKind = true;
            for (int i = 0; i < ChartShortcuts.Children.Count; i++)
            {
                var button = (RadioButton)ChartShortcuts.Children[i];
                var info = Charts.Of(Settings.Current.ChartOrder[i]);
                button.Content = info.Name;
                button.SetResourceReference(TagProperty, info.Icon);
                button.ToolTip = string.Format(Words.Get(info.Kind == ChartKind.Treemap
                    ? "{0} - {1}. Click a tile to select, double-click to zoom, or right-click for actions. Drag the shortcut to move it."
                    : "{0} - {1}. Drag the shortcut to move it."), info.Name, Words.Unended(info.About));   // (the sentence has its own full stop)
                System.Windows.Automation.AutomationProperties.SetName(button, info.Name);
                button.IsChecked = info.Kind == _kind;
            }
            _settingKind = false;
            FitToolbar();
            if (_mainPicker != null) RefreshPanelShortcuts(_mainPicker, _kind);
            foreach (var panel in _panels) RefreshPanelShortcuts(panel.Picker, panel.Kind);
        }

        /// <summary>The shortcuts say their names; without room for that, only the one of the chart on show does.</summary>
        void NameShortcuts(bool all)
        {
            var named = (DataTemplate)FindResource("ChartNamed");
            var icon = (DataTemplate)FindResource("ChartIcon");
            foreach (RadioButton button in ChartShortcuts.Children) button.ContentTemplate = all || button.IsChecked == true ? named : icon;
        }

        void ApplyChartOrder(ChartKind[] order)
        {
            Settings.Current.ChartOrder = order;
            Settings.Current.Save();
            RefreshChartShortcuts();
        }

        internal bool ArrangeChartShortcuts(Window owner)
        {
            var order = ChartOrderDialog.Choose(owner, Settings.Current.ChartOrder, _kind);
            if (order == null) return false;
            ApplyChartOrder(order);
            return true;
        }

        /// <summary>The fifth button: every chart by name, with a line on what it is good for.</summary>
        void MoreCharts_Click(object sender, RoutedEventArgs e)
        {
            ViewMore.IsChecked = ChartShortcuts.Visibility != Visibility.Visible || !IsShortcut(_kind);
            ToggleMenu(ViewMore, ChartMenu);
        }

        /// <summary>The menu of the fifth button, under it.</summary>
        internal ContextMenu ChartMenu()
        {
            var menu = new ContextMenu { PlacementTarget = ViewMore, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var kind in Settings.Current.ChartOrder)
            {
                var item = ChartChoice(kind, kind == _kind);
                item.Click += (s, a) => ShowChart(kind);
                menu.Items.Add(item);
                if (menu.Items.Count == Charts.ShortcutCount) menu.Items.Add(new Separator());
            }
            menu.Items.Add(new Separator());
            var arrange = new MenuItem { Header = Words.Get("Arrange chart shortcuts…") };
            arrange.Click += (s, e) => ArrangeChartShortcuts(Owner);
            menu.Items.Add(arrange);
            return menu;
        }

        /// <summary>A chart in a menu of charts: its icon, its name and a line on what it is good for.</summary>
        MenuItem ChartChoice(ChartKind kind, bool on)
        {
            var info = Charts.Of(kind);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = info.Name, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            text.Children.Add(new TextBlock { Text = info.About, Style = (Style)FindResource("Caption"), FontSize = 11.5 });
            return new MenuItem
            {
                Header = text, Tag = kind, IsCheckable = true, IsChecked = on,
                Icon = V.Icon(info.Icon, 15, V.Res(on ? "Text" : "Text2")),
            };
        }

        /// <summary>The C key: the next chart, or with Shift the one before.</summary>
        public void NextChart(int step)
        {
            var order = Settings.Current.ChartOrder;
            var next = order[(Array.IndexOf(order, VisibleChartKind) + step % order.Length + order.Length) % order.Length];
            if (_fullScreenPanel == null) ShowChart(next);
            else ChoosePanelChart(_fullScreenPanel, next);
        }

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>Screenshots: the chart on show, as if the mouse were over this node (-2: the sunburst's centre).</summary>
        internal bool HoverForRender(int node) => node == -2 ? Sunburst.ShowHover(-2) : _charts.FirstOrDefault(c => ((FrameworkElement)c).Visibility == Visibility.Visible)?.ShowHover(node) ?? false;

        /// <summary>The chart on show (the tests that turn the wheel and click in it ask it what is drawn where).</summary>
        internal IFolderChart ChartForTest => _charts[(int)_kind];
#endif

        public void ShowChart(ChartKind kind) => ShowChart(kind, updateLegend: true);

        void ShowChart(ChartKind kind, bool updateLegend)
        {
            if (!Enum.IsDefined(typeof(ChartKind), kind)) kind = ChartKind.Treemap;
            if (_kind != kind)
            {
                ResetTreemapInput();
                // Switching views of the same folder can reuse the expensive raster. A folder,
                // data or scan change discards it even when the treemap is hidden.
                if (_kind != ChartKind.Treemap) _charts[(int)_kind].SetData(null, -1);
                if (S.Tree != null && S.Folder >= 0)
                {
                    if (kind != ChartKind.Treemap || !Treemap.HasData) GiveFolder(_charts[(int)kind], S.Tree, S.Folder);
                    _charts[(int)kind].SetHighlight(Marked);
                }
            }
            _kind = kind;
            UpdateZoomMarker();
            UpdateLegendVisibility();
            ColExtension.Visibility = kind == ChartKind.Treemap ? Visibility.Visible : Visibility.Collapsed;
            // (first as the treemap comes, otherwise before the last one: the order of Settings.ColoringsOf)
            var colorings = ColourPicker.Choices;
            int types = colorings.IndexOf(ColType), place = kind == ChartKind.Treemap ? 0 : colorings.Count - 2;
            if (types != place) colorings.Move(types, place);
            _settingKind = true;
            ColSunburstFolders.Visibility = ColSunburstFiles.Visibility = kind == ChartKind.Sunburst ? Visibility.Visible : Visibility.Collapsed;
            SyncChartOptions();
            // the button of the chart on show is the marked one; a chart from the menu marks the menu's button,
            // which then carries that chart's icon
            for (int i = 0; i < ChartShortcuts.Children.Count; i++)
                ((RadioButton)ChartShortcuts.Children[i]).IsChecked = Settings.Current.ChartOrder[i] == kind;
            _settingKind = false;
            // Only the chart on screen lays itself out; the others wait until they are chosen.
            for (int i = 0; i < _charts.Length; i++)
                ((UIElement)_charts[i]).Visibility = i == (int)kind ? Visibility.Visible : Visibility.Collapsed;
            if (kind == ChartKind.Treemap) Treemap.InvalidateVisual();
            else _charts[(int)kind].Refresh();
            // the legend is this chart's from here on; without updateLegend the caller makes it
            _legendEntries.Clear();
            Legend.Children.Clear();
            FitToolbar();
            if (updateLegend) BuildLegend();
            if (Settings.Current.Chart != kind)
            {
                Settings.Current.Chart = kind;
                Settings.Current.Save();
            }
        }

        void Color_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppress || !_ready || _settingKind || _syncingChartOptions) return;
            var coloring = ((RadioButton)sender).Name switch
            {
                nameof(ColType) => ChartColoring.FileTypes,
                nameof(ColAge) => ChartColoring.Activity,
                nameof(ColExtension) => ChartColoring.Extensions,
                nameof(ColSunburstFolders) => ChartColoring.Folders,
                nameof(ColSunburstFiles) => ChartColoring.Files,
                _ => ChartColoring.Items,
            };
            SetPaneColoring(_kind, null, coloring);
        }

        void SyncChartColoring()
        {
            var button = (DisplayFor(_kind).Coloring ?? Settings.Current.ChartColoringFor(_kind)) switch
            {
                ChartColoring.FileTypes => ColType,
                ChartColoring.Activity => ColAge,
                ChartColoring.Extensions => ColExtension,
                ChartColoring.Folders => ColSunburstFolders,
                ChartColoring.Files => ColSunburstFiles,
                _ => ColFolder,
            };
            button.IsChecked = true;
        }

        internal void ChangeChartColoring(ChartKind kind, ChartColoring coloring)
        {
            var settings = Settings.Current;
            if (settings.ChartColoringFor(kind) == coloring) return;
            settings.SetChartColoring(kind, coloring);
            ApplyDisplay(kind, _charts[(int)kind], DisplayFor(kind));
            foreach (var panel in _panels)
                if (panel.Kind == kind) ApplyDisplay(kind, panel.Chart, DisplayFor(kind, panel));
            if (_kind != kind) return;
            SyncChartOptions();
            BuildLegend();
        }

        void ApplyMainDisplays()
        {
            foreach (var chart in Charts.All) ApplyDisplay(chart.Kind, _charts[(int)chart.Kind], DisplayFor(chart.Kind));
        }

        internal void ResetDisplay()
        {
            ApplyMainDisplays();
            RefreshChartShortcuts();
            Treemap.Refresh();
            RestorePanels();
            ApplyPaneLayout();
            ShowChart(Settings.Current.Chart);
            _suppress = true;
            ResetTreeSort();
            SyncMeasure();
            _suppress = false;
            if (S.Tree != null) RebuildTree();
            ResetColumns();
        }

        void ResetTreeSort()
        {
            var settings = Settings.Current;
            var (key, descending) = DefaultOrder;
            settings.ExploreSort = key;
            settings.ExploreDescending = descending;
            _sort.Set(key, descending);
            _rows.Order = SortOrder(key, descending);
        }

        /// <summary>The largest and the newest come first, names start with A.</summary>
        static (string Key, bool Descending) DefaultOrder
        {
            get
            {
                string key = Settings.Current.ExploreDefaultSort;
                return (TwinOfMeasure(key) ? "size" : key, key != "name");
            }
        }

        string _orderedFor;   // the location the list was last put in order for

        /// <summary>Another location opens in the usual order, unless the one chosen goes along.  The same one read again keeps it.</summary>
        void OpenInOrder()
        {
            string location = AppState.I.BrowseTarget;
            if (location == null || location == _orderedFor) return;
            bool first = _orderedFor == null;
            _orderedFor = location;
            if (!first && !Settings.Current.ExploreKeepSort && (_sort.Key, _sort.Descending) != DefaultOrder) ResetTreeSort();
        }

        internal void DefaultSortChanged()
        {
            ApplyColumns();   // (its column may have been hidden)
            ResetTreeSort();
            if (S.Tree != null) RebuildTree();
        }

        void Metric_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppress || !_ready || S.Tree == null) return;
            var settings = Settings.Current;
            settings.ExploreMeasure = MetricFiles.IsChecked == true ? TreeMeasure.Files :
                MetricPercent.IsChecked == true ? TreeMeasure.Percentage : MetricShare.IsChecked == true ? TreeMeasure.Share : TreeMeasure.Bytes;
            bool logical = settings.ExploreMeasure == TreeMeasure.Bytes ? MetricSize.IsChecked == true : S.Tree.Metric == SizeMetric.Logical;
            settings.LogicalSize = logical;
            ResetTreeSort();
            settings.Save();
            var metric = logical ? SizeMetric.Logical : SizeMetric.OnDisk;
            bool metricChanged = S.Tree.Metric != metric;
            if (metricChanged) S.Tree.SortChildren(metric);
            S.NotifyDataChanged();
            if (!metricChanged) RebuildTree();
            if (Amount != null) RedrawCharts();   // (the list knows only now what the shares are of)
        }

        readonly List<(uint Color, string Name, string Size, int Node, double Width)> _legendEntries =
            new List<(uint, string, string, int, double)>();
        // The chips made last: an entry that is the same on the next chart keeps its own. Making them takes as long as drawing a small chart.
        readonly List<(uint Color, string Name, string Size, string Tip, int Node, Border Chip)> _legendChips = new List<(uint, string, string, string, int, Border)>();
        Button _legendMore;
        double _legendMoreWidth;
        int _visibleLegendEntries;
        bool _legendWaits;

        readonly KeyLights _keyLights = new KeyLights();
        readonly KindSums _kindSums = new KindSums();

        void BuildLegend()
        {
            if (S.Tree != null && !_drawn.Fits(S.Tree)) return;   // (the charts keep their picture until the newer scan has been searched)
            _legendWaits = _drawn.Found != null && !ChartCard.IsVisible;   // (what each folder has of it is counted for charts on show only)
            if (_legendWaits) return;
            var palette = Settings.Current.Appearance(_kind).RenderPaletteFor(DisplayFor(_kind).Coloring ?? Settings.Current.ChartColoringFor(_kind));
            if (_legendMore?.ContextMenu != null) _legendMore.ContextMenu.IsOpen = false;
            _legendEntries.Clear();
            Legend.Children.Clear();
            var chart = _charts[(int)_kind];
            _keyLights.Start(chart, S.Tree, chart.Mode, Treemap.ByExtension);
            Legend.ItemWidth = double.NaN;
            Func<int, int, int, uint> itemColor = null;
            if (_kind == ChartKind.FolderMap)
            {
                for (int i = 0; i < FolderMap.Levels; i++)
                {
                    uint color = palette == null ? FolderMapChart.LevelColor(i) : palette[i];
                    var band = new StackPanel { Background = new SolidColorBrush(Visuals.FromArgb(color)),
                        Margin = new Thickness(1), ToolTip = i == 0 ? Words.Get("Folder shown in the chart") : i == 1 ? Words.Get("One level below the folder shown") : string.Format(Words.Get("{0} levels below the folder shown"), i) };
                    var label = new TextBlock { Margin = V.Space(0, 2, 0, 2), TextAlignment = TextAlignment.Center,
                        FontSize = 11.5, Foreground = Theme.LettersOn(color), TextTrimming = TextTrimming.CharacterEllipsis };
                    System.Windows.Automation.AutomationProperties.SetName(label, string.Format(Words.Get("Level {0}"), i));
                    band.Children.Add(label);
                    Legend.Children.Add(band);
                }
            }
            else if (_kind == ChartKind.Treemap && Treemap.ByExtension)
            {
                foreach (var entry in Treemap.ExtensionLegend(S.Tree, S.Folder)) AddChip(Treemap.BranchColour(entry.Slot), entry.Name, null, null);
            }
            else if (chart.Mode == ColorMode.Type)
            {
                var sums = _drawn.Found != null ? _drawnKinds : S.Tree == null ? null : _kindSums.In(S.Tree, S.Folder, BuildLegend);
                foreach (var c in sums == null ? _drawn.Found != null ? Enumerable.Empty<FileCategory>() : FileTypes.All : FolderKinds.Largest(sums))   // (only what is there)
                    AddChip(ChartAppearance.CategoryColour(palette, c), Words.Get(FileTypes.ShortName(c)), KindSums.Share(sums, c), sums == null ? null : Format.Bytes(sums[(int)c]));
            }
            else if (chart.Mode == ColorMode.Age)
            {
                for (int i = 0; i < FileTypes.AgeBucketNames.Length; i++) AddChip(_kind == ChartKind.Treemap ? Settings.Current.Treemap.AgeColour(i) : palette == null ? Theme.Look.Ages[i] : palette[i], Words.Get(FileTypes.AgeBucketNames[i]), null, null);
            }
            else if (S.Tree == null || S.Folder < 0)
            {
                // nothing scanned yet: nothing to name
            }
            else if (_kind == ChartKind.Bars)
            {
                // the bars name their own rows; one line on how to use them is enough
                itemColor = ItemColors(palette);
                Legend.Children.Add(new TextBlock { Text = Words.Get("Each bar shows a folder's contents. Click a bar to zoom in or its title to go up."), Style = (Style)FindResource("Caption"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = V.Space(top: 2),
                    ToolTip = Words.Get("Each bar shows a folder's contents. Click a bar to zoom in or its title to go up.") });
            }
            else
            {
                // Name the largest items at this level in the same colors as their chart slices.
                var t = S.Tree;
                long total = _drawn.Bytes(t, S.Folder);
                var entries = _drawn.In(t, S.Folder);
                var grouping = _kind == ChartKind.Sunburst ? Sunburst.Grouping : SunburstGrouping.Items;
                var color = ItemColors(palette);
                if (grouping == SunburstGrouping.Items) itemColor = color;
                if (total > 0 && grouping != SunburstGrouping.Items)
                    AddChip(SunburstChart.NeutralItemColor, Words.Get(grouping == SunburstGrouping.Files ? "Folders" : SunburstChart.DirectFilesLabel), null, null);
                for (int k = 0; k < entries.Count && k < 10; k++)
                {
                    int node = entries[k], place = entries.Place(k);
                    long bytes = _drawn.Bytes(t, node);
                    if (bytes <= 0 || (k > 0 && bytes < total / 100)) break;
                    if (grouping == SunburstGrouping.Folders && !t.IsDir(node) || grouping == SunburstGrouping.Files && t.IsDir(node)) continue;
                    AddChip(color(node, place, 0), t.GetName(node), Amount?.Invoke(bytes) ?? Format.Bytes(bytes), node);
                }
                if (Legend.Children.Count == 0 && Visuals.IsEmpty(t, S.Folder))   // (else the chart says that there is nothing to show)
                    Legend.Children.Add(new TextBlock { Text = Words.Get("This folder is empty."), Style = (Style)FindResource("Caption") });
            }
            ColorList(itemColor);
            if (_legendEntries.Count > 0)
            {
                if (_legendMore == null)
                {
                    _legendMore = V.Button(Words.Get("More"), (s, e) => ToggleMenu(_legendMore, LegendMenu), "HeadMenu");
                    _legendMore.Padding = new Thickness(6, 0, 6, 1);
                    _legendMore.ToolTip = Words.Get("Show more legend entries");
                    System.Windows.Automation.AutomationProperties.SetName(_legendMore, Words.Get("More legend entries"));
                }
                Legend.Children.Add(_legendMore);
                _legendMore.Visibility = Visibility.Visible;
                _legendMore.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                _legendMoreWidth = _legendMore.DesiredSize.Width;
            }
            FitLegend();
        }

        /// <summary>The meaning of the colours stands in the row over the chart, as much of it as there is room for, and under
        /// the chart where that row is too narrow or each chart has a row of its own.</summary>
        void FitLegend()
        {
            const double fullLabelWidth = 45, rowHeight = 28;
            UpdateLegendVisibility();
            bool levelKey = _kind == ChartKind.FolderMap;
            int levels = FolderMap.Levels;
            // (a key of one or two colors tells little: with less room than for half a dozen it stands under the chart, as on the other pages)
            double least = levelKey ? levels * 22 + 2 : Math.Max(175, _legendEntries.Take(6).Sum(entry => entry.Width));
            if (Legend.Children.Count == 1 && Legend.Children[0] is TextBlock hint)   // a sentence has room for all of it, or stands under the chart
            {
                hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                least = Math.Ceiling(hint.DesiredSize.Width);
            }
            double beside = ChartTools.Visibility == Visibility.Visible ? ChartTools.ActualWidth - _toolsWidth - 20 : 0;   // (its margins there)
            // (before the first layout there is no width to tell by: it waits in the head, where most windows have the room, and the map is not drawn twice)
            bool below = beside < least && (ChartTools.ActualWidth > 0 || ChartTools.Visibility != Visibility.Visible);
            if ((LegendArea.Parent == LegendBelow) != below)
            {
                PageBar.Free(LegendArea);
                if (below) { LegendBelow.Child = null; LegendBelow.Child = LegendArea; }
                else
                {
                    LegendBelow.Child = null;
                    ChartTools.Children.Add(LegendArea);
                }
                LegendArea.Margin = below ? new Thickness(0, 0, 0, 4) : V.Space(14, 0, 6, 0);
            }
            Legend.HorizontalAlignment = below ? levelKey ? HorizontalAlignment.Stretch : HorizontalAlignment.Left : HorizontalAlignment.Right;
            // A folder may have no legend: keep the plot under the pointer steady even before the next frame is drawn.
            LegendArea.MinHeight = below && ChartBody.ActualWidth >= 400 && ChartBody.ActualHeight >= 360 ? rowHeight : 0;
            double width = Math.Floor(below ? ChartHead.ActualWidth : beside);
            if (!levelKey)
            {
                FitLegendEntries(width);
                return;
            }
            double itemWidth = Math.Max(1, Math.Min(64, Math.Floor((width - 2) / levels)));
            Legend.ItemWidth = itemWidth;
            for (int i = 0; i < Legend.Children.Count; i++)
            {
                var label = (TextBlock)((StackPanel)Legend.Children[i]).Children[0];
                label.Text = itemWidth >= fullLabelWidth ? string.Format(Words.Get("Level {0}"), i) : i.ToString();
            }
        }

        void FitLegendEntries(double width)
        {
            if (_legendEntries.Count == 0) return;
            // measured where it stands: before it was part of the window it had no look, and so no true size
            _legendMore.Visibility = Visibility.Visible;
            _legendMore.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _legendMoreWidth = Math.Ceiling(_legendMore.DesiredSize.Width);
            int visible = 0;
            double used = 0;
            while (visible < _legendEntries.Count && used + _legendEntries[visible].Width <= width) used += _legendEntries[visible++].Width;
            bool overflow = visible < _legendEntries.Count;
            if (overflow) while (visible > 0 && used + _legendMoreWidth > width) used -= _legendEntries[--visible].Width;
            _visibleLegendEntries = visible;
            for (int i = 0; i < _legendEntries.Count; i++)
                Legend.Children[i].Visibility = i < visible ? Visibility.Visible : Visibility.Collapsed;
            _legendMore.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        }

        ContextMenu LegendMenu()
        {
            var menu = new ContextMenu();
            for (int i = _visibleLegendEntries; i < _legendEntries.Count; i++)
            {
                var entry = _legendEntries[i];
                var item = new MenuItem
                {
                    Header = entry.Name.Replace("_", "__") + (entry.Size == null ? "" : "  (" + entry.Size + ")"),
                    Icon = LegendMarker(entry.Color, entry.Node, 12)
                };
                item.IsChecked = entry.Node < 0 && _keyLights.Keeps(entry.Color);
                item.Click += (s, e) => { if (entry.Node >= 0) ChartClicked(entry.Node); else _keyLights.Click(entry.Color); };
                menu.Items.Add(item);
            }
            if (_kind == ChartKind.Treemap && Treemap.ByExtension)
            {
                menu.Items.Add(new Separator());
                Choice(menu.Items, Words.Get("View file types in this folder"), () => (Owner as MainWindow)?.ShowFileTypesIn(S.Folder));
            }
            return menu;
        }

        FrameworkElement LegendMarker(uint color, int node, double size)
        {
            var fill = new SolidColorBrush(Visuals.FromArgb(color));
            if (node >= 0) return V.Icon(S.Tree.IsDir(node) ? "IcFolder" : "IcFile", size, fill);
            return new LayoutBorder("SwatchCorners") { Width = size, Height = size, Background = fill, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>The chip this entry had on the chart before; null to make one. (One under the pointer is made anew, so that it hears of the pointer again.)</summary>
        Border ChipBefore(uint color, string text, string size, string tip, int node)
        {
            int at = _legendEntries.Count;
            if (at >= _legendChips.Count) return null;
            var was = _legendChips[at];
            return (was.Color, was.Name, was.Size, was.Tip, was.Node) == (color, text, size, tip, node) && !was.Chip.IsMouseOver ? was.Chip : null;
        }

        void AddLegendEntry(Border chip, uint color, string text, string size, string tip, int node)
        {
            int at = _legendEntries.Count;
            if (at < _legendChips.Count) _legendChips[at] = (color, text, size, tip, node, chip);
            else _legendChips.Add((color, text, size, tip, node, chip));
            chip.Margin = V.Space(1, 1, 1, 1);
            chip.Visibility = Visibility.Visible;
            chip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _legendEntries.Add((color, text, size, node, Math.Ceiling(chip.DesiredSize.Width)));
            Legend.Children.Add(chip);
        }

        void AddChip(uint color, string text, string size, int node)
        {
            var chip = ChipBefore(color, text, size, null, node);
            if (chip == null)
            {
                chip = KeyLights.Plate(LegendMarker(color, node, 11), text, size, over => PointAt(over ? node : -1), () => ChartClicked(node));
                chip.ToolTip = string.Format(Words.Get("Show {0}"), text);
            }
            AddLegendEntry(chip, color, text, size, null, node);
        }

        void AddChip(uint color, string text, string much, string tip)
        {
            var chip = ChipBefore(color, text, much, tip, -1);
            if (chip == null) chip = _keyLights.Chip(color, LegendMarker(color, -1, 10), text, much, tip);
            else _keyLights.Keep(color, chip);
            AddLegendEntry(chip, color, text, much, tip, -1);
        }

        // ------------------------------------------------------------------ tree list

        void TreeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress || S.Tree == null) return;
            _marking = false;
            if (TreeList.SelectedItems.Count > 1) { UpdateFullInfo(); return; }
            if (!(TreeList.SelectedItem is TreeRow row)) return;
            var t = S.Tree;
            _openWhenReady = null;
            int node = row.IsDetail ? -1 : row.Node;
            if (S.Selected == node) UpdateFullInfo();   // (it was one of several, and is now alone)
            else S.Select(node);
            if (row.IsDetail) return;
            KeepOnChart(t, row.Node);
        }

        /// <summary>
        /// Mark a row in the chart. If it is outside the chart, go out only far enough to see it.
        /// (The treemap keeps its zoom.)
        /// </summary>
        void KeepOnChart(FileTree t, int node)
        {
            int folder = S.Folder;
            if (_kind == ChartKind.Treemap || folder < 0) return;
            while (folder != t.Root && !t.IsAncestorOrSelf(folder, node)) folder = t.Parent[folder];
            S.Navigate(folder);
        }

        void Chevron_Click(object sender, RoutedEventArgs e)
        {
            _openWhenReady = null;
            if ((sender as FrameworkElement)?.DataContext is TreeRow row) ToggleFolder(row);
            e.Handled = true;
        }

        // The longest there are, not those in the list now: a folder opened later may hold older files.
        internal static IEnumerable<string> LongestChanges() => Settings.Current.FileDates == FileDateStyle.Relative
            ? new[] { string.Format(Words.Get("{0} min ago"), 59), string.Format(Words.Get("{0} days ago"), 30), string.Format(Words.Get("{0} months ago"), 11) }
            : new[] { Settings.Current.LastChange(new DateTime(DateTime.Now.Year, 12, 28, 22, 48, 58).ToFileTime()) };

        void ToggleFolder(TreeRow row)
        {
            if (row.IsDetail)
            {
                _rows.Toggle(row);
                _columns.ContentChanged();
                return;
            }
            bool collapsing = row.IsExpanded;
            if (!collapsing && S.Tree?.LiveSession != null)
            {
                S.RequestFolder(row.Node);
                if (S.Tree.ChildCount[row.Node] == 0) _openWhenReady = S.Tree.GetPath(row.Node);
            }
            if (collapsing && _kind == ChartKind.Treemap)
            {
                int selected = S.Selected;
                if (selected != row.Node && S.Tree?.IsAncestorOrSelf(row.Node, selected) == true)
                {
                    // Clear the row before removing it so WPF does not search for it in the remaining list.
                    TreeList.SelectedItem = null;
                    S.Select(-1);
                }
            }
            _rows.Toggle(row);
        }

        void TreeList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(TreeList, e) is ListViewItem item &&
                item.Content is TreeRow row)
            {
                for (var hit = V.Seen(e.OriginalSource); hit != null && hit != item; hit = VisualTreeHelper.GetParent(hit) as Visual)
                    if (hit is Button) return;
                if (e.ChangedButton != MouseButton.Left) return;
                if (!row.CanOpen) ActivateRow(row);   // (a folder was opened or closed by the first of the two clicks)
                e.Handled = true;
            }
        }

#if TESTS
        internal void ToggleForTest(TreeRow row) => ToggleFolder(row);
        internal Action<string> OpenFileForTest;
#endif
        void ActivateRow(TreeRow row)
        {
            _openWhenReady = null;
            if (row.IsDetail)
            {
                if (row.CanOpen) ToggleFolder(row);
                else if (row.ShortcutTarget >= 0)
                {
                    _jump = true;
                    RevealAndSelect(row.ShortcutTarget, jump: true);
                    _jump = false;
                    S.Select(row.ShortcutTarget);
                }
                return;
            }
            if (S.Tree.IsDir(row.Node)) ToggleFolder(row);
            else OpenFile(row.Node);
        }

        /// <summary>A file double-clicked in the list or a chart opens in its program, as in File Explorer.</summary>
        void OpenFile(int node)
        {
            var t = S.Tree;
            if (t == null || node < 0 || t.IsDir(node) || t.Has(node, NodeFlags.Virtual)) return;
            string path = t.GetPath(node);
#if TESTS
            if (OpenFileForTest != null) { OpenFileForTest(path); return; }
#endif
            Actions.Open(path);
        }

        void TreeList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_marking && Keyboard.Modifiers == ModifierKeys.None && MarkKey(e.Key))
            {
                e.Handled = true;
                return;
            }
            // A virtual tree can contain millions of rows. Never materialize them all with Ctrl+A: it takes those of one folder.
            if (e.Key != Key.A || Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            if (S.Tree != null && _rows.Tree == S.Tree) PickSiblings();
        }

        List<int> SelectedNodes(FileTree tree)
        {
            var nodes = new List<int>(TreeList.SelectedItems.Count);
            foreach (TreeRow r in TreeList.SelectedItems)
            {
                if (r.IsDetail || tree.Has(r.Node, NodeFlags.Virtual | NodeFlags.Metadata) || tree.IsSet && r.Node == tree.Root)
                    return null;
                nodes.Add(r.Node);
            }
            return nodes;
        }

        void TreeList_KeyDown(object sender, KeyEventArgs e)
        {
            if (S.Tree == null || OnFileKey(e) || !(TreeList.SelectedItem is TreeRow row)) return;
            if (TreeList.SelectedItems.Count > 1)
            {
                if (e.Key != Key.Delete && e.Key != Key.Enter) return;
                e.Handled = true;
                var t = S.Tree;
                if (_rows.Tree != t || SelectedNodes(t) is not List<int> nodes) return;
                if (e.Key == Key.Enter)
                {
                    if (nodes.Count <= MostOpened && !nodes.Any(t.IsDir)) nodes.ForEach(OpenFile);
                }
                else if (Keyboard.Modifiers == ModifierKeys.Shift) Actions.DeletePermanently(Owner, t, nodes);
                else Actions.Recycle(Owner, t, nodes);
                return;
            }
            var key = Reading.Along(e.Key);
            if (row.IsDetail)
            {
                if (e.Key == Key.Enter) ActivateRow(row);
                else if (key == Key.Right && !row.IsExpanded && row.HasChildren) ToggleFolder(row);
                else if (key == Key.Left)
                {
                    if (row.IsExpanded) ToggleFolder(row);
                    else
                    {
                        int i = TreeList.SelectedIndex;
                        while (i > 0 && _rows.Rows.DepthAt(i) >= row.Depth) i--;
                        TreeList.SelectedIndex = i;
                    }
                }
                else if (e.Key != Key.Delete && e.Key != Key.C) return;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.C && (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
            {
                var form = Keyboard.Modifiers == ModifierKeys.Control ? PathCopy.Form.Full : PathCopy.Form.Quoted;
                Actions.CopyPath(PathCopy.Format(PathsOf(S.Tree, row.Node), form), Owner);
                e.Handled = true;
                return;
            }
            switch (key)
            {
                case Key.Right:
                    if (!row.IsExpanded && (row.HasChildren || S.Tree.LiveSession != null && S.Tree.IsDir(row.Node))) ToggleFolder(row);
                    e.Handled = true;
                    break;
                case Key.Left:
                    if (row.IsExpanded) ToggleFolder(row);
                    else if (row.Node != _rows.Root) S.Select(S.Tree.Parent[row.Node]);
                    e.Handled = true;
                    break;
                case Key.Enter:
                    ActivateRow(row);
                    e.Handled = true;
                    break;
                case Key.Delete:   // as in File Explorer: to the Recycle Bin, with Shift for good
                    if (Keyboard.Modifiers == ModifierKeys.Shift) Actions.DeletePermanently(Owner, _rows.Tree, new[] { row.Node });
                    else Actions.Recycle(Owner, _rows.Tree, new[] { row.Node });
                    e.Handled = true;
                    break;
            }
        }

        // A right-click opens the row's menu without changing the chart or the selection.
        void TreeList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(TreeList, e) != null) e.Handled = true;
        }

        void TreeList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var item = ListSelection.ItemAt(TreeList, e);
            var row = item?.Content as TreeRow;
            if (row == null && e.CursorLeft < 0) row = TreeList.SelectedItem as TreeRow;
            if (row == null || row.IsDetail || S.Tree == null || S.Tree != _rows.Tree)
            {
                e.Handled = true;
                return;
            }
            if (TreeList.SelectedItems.Count > 1 && (item == null || item.IsSelected))
            {
                var t = S.Tree;
                if (Owner is not MainWindow main || SelectedNodes(t) is not List<int> nodes)
                {
                    e.Handled = true;
                    return;
                }
                TreeList.ContextMenu = ItemMenu.For(main, t, nodes, map: true);
                return;
            }
            var menu = MenuOf(row.Node, keys: true);
            // the row keeps its hover shade while its menu is open, to show which one the menu is for
            if (item != null && !item.IsSelected && item.Template?.FindName("Bd", item) is Border shade)
            {
                menu.Opened += (s, a) => shade.SetResourceReference(Border.BackgroundProperty, "HoverOverlay");
                menu.Closed += (s, a) => shade.ClearValue(Border.BackgroundProperty);
            }
            TreeList.ContextMenu = menu;
        }

        void ChartClicked(int node) => ChartClicked(_charts[(int)_kind], node);

        void ChartClicked(IFolderChart chart, int node)
        {
            var t = S.Tree;
            if (t == null) return;
            if (node == -2)
            {
                S.GoUp();
                S.Select(S.Folder);
                return;
            }
            if (node < 0) return;
            bool treemap = KindOf(chart) == ChartKind.Treemap;
            if (treemap) _reselectChildren.Clear();
            S.Select(node);
            if (treemap) return;
            if (t.IsDir(node) && (t.ChildCount[node] > 0 || t.LiveSession != null && !t.Has(node, NodeFlags.Junction))) S.Navigate(node);
        }

        void ChartContext(IFolderChart chart, int node, Point p, bool byKey = false)
        {
            if (S.Tree == null) return;
            var menu = chart is TreemapChart map ? TreemapMenu(map, node, p) : node < 0 ? new ContextMenu() : MenuOf(node);
            if (!(chart is TreemapChart))
            {
                int into = ZoomFolder(node);
                Controls.MapZoom.Add(menu, into >= 0 && into != S.Folder && S.Tree.ChildCount[into] > 0 ? Into(into) : null, S.CanGoUp ? WheelOut : (Action)null);
            }
            if (chart is FolderMapChart) menu.Items.Add(FolderMapMenu(_panels.Find(panel => panel.Chart == chart)));
            AddExportSubmenu(menu.Items);
            Controls.ChartKeys.Place(menu, (UIElement)chart, byKey ? p : (Point?)null);
            menu.IsOpen = true;
        }

        // ------------------------------------------------------------------ actions

        /// <summary>The menu of one item, from the tree or from a chart.</summary>
        internal ContextMenu MenuOf(int node, Action<PageMenu> own = null, bool keys = false)
        {
            var t = S.Tree;
            return ItemMenu.For(Application.Current.MainWindow as MainWindow, t, new[] { node }, own, keys: keys, map: true, hide: hide => AddHiding(hide, t, node));
        }

        /// <summary>The path to show or copy: for the top of a set, its drives and folders, one per line.</summary>
        static IEnumerable<string> PathsOf(FileTree t, int id) =>
            t.IsSet && id == t.Root ? t.Parts : new[] { t.GetPath(id) };

        /// <summary>"DriverStore" for C:\Windows\System32\DriverStore; a drive keeps its letter ("C:\").</summary>
        internal static string ShortName(string path)
        {
            if (ServerFolder.ServerOf(path) is { } server) return server;
            string trimmed = (path ?? "").TrimEnd('\\');
            int cut = trimmed.LastIndexOf('\\');
            return cut < 0 || cut == trimmed.Length - 1 ? path : trimmed.Substring(cut + 1);
        }
    }
}
