using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page Changes, the size over time: the saved scans, the chart of them, the two that are compared and the figures.
    public partial class GrowthView
    {
        /// <summary>One layer of the chart in the list beside it: its size at the second scan compared, and what changed since the first.</summary>
        sealed class LayerRow : FixedRow
        {
            readonly long _now, _change, _most;

            internal LayerRow(TideChart.Layer layer, int from, int to, long most)
            {
                (Layer, _now, _change, _most) = (layer, layer.Sizes[to], from < 0 ? 0 : layer.Sizes[to] - layer.Sizes[from], most);
                Ink = new SolidColorBrush(layer.Color);
                BarInk = _change == 0 ? null : ShareBars.Tint(_change > 0 ? "DangerBrush" : "Success");
            }

            internal TideChart.Layer Layer { get; }
            public string Name => Layer.Name;
            public override string ToString() => Name;
            public string Path => Layer.Path ?? Words.Get("Everything that is not in one of the folders above");
            public Brush Ink { get; }
            public string NowText => Format.Bytes(_now);
            public string ChangeText => _change == 0 ? "0" : Format.SignedBytes(_change);
            public string ChangeInk => _change == 0 ? "Text2" : _change > 0 ? "DangerText" : "Success";
            public double BarShare => Math.Abs(_change) / (double)Math.Max(1, _most);
            public double BarWithin => 0;
            public Brush BarInk { get; }
        }

        readonly Figure _free = new Figure(Words.Get("Free now")), _since = new Figure(""), _month = new Figure(Words.Get("Last 30 days")), _week = new Figure(Words.Get("Weekly average"));
        readonly ScanEnd _from = new ScanEnd(Words.Get("From")), _to = new ScanEnd(Words.Get("To"));
        GridColumns _layerColumns;
        readonly ScanCalendar _calendar = new ScanCalendar();
        MenuPopup _historyPopup;
        List<Snapshots.Info> _snaps = new List<Snapshots.Info>();   // oldest first; the chart's points are these plus "now"
        TideChart.Layer[] _layers = Array.Empty<TideChart.Layer>();
        TideChart.Layer _within;       // the layer the list and the map are held to
        int _historyFrom, _historyTo;
        bool _historyPickingTo, _pickTo;
        /// <summary>The chart shows the drive's used space for a whole drive, else the scanned size.</summary>
        bool _useDriveSpace;
        int _loadToken;
        CancellationTokenSource _following = new CancellationTokenSource();

        void MakeHistory()
        {
            ReadParts();
            var forms = new[] { ("Layers", TideShape.Layers), ("One line", TideShape.Line), ("Change in each scan", TideShape.Changes) };
            double kept = ColumnFit.Load("panes").TryGetValue("changes.shape", out double value) ? value - 100 : 0;
            foreach (var (text, shape) in forms)
            {
                var choice = new RadioButton { GroupName = "tide-shape", Content = Words.Get(text), IsChecked = (int)shape == (int)kept };
                if (choice.IsChecked == true) Chart.Shape = shape;
                choice.Checked += (s, e) => ShowShape(shape);
                Shapes.Choices.Add(choice);
            }
            foreach (var (text, span) in new (string, TimeSpan?)[] { ("Day", TideChart.DaySpan), ("Week", TimeSpan.FromDays(7)), ("Month", TimeSpan.FromDays(31)), ("Year", TimeSpan.FromDays(366)), ("All", null) })
            {
                var choice = new RadioButton { Style = V.StyleOf("Segment"), GroupName = "tide-range", Content = Words.Get(text), IsChecked = span == null, Tag = span };
                if (span == TideChart.DaySpan) choice.ToolTip = Words.Get("Show the calendar day of the current scan");
                choice.Checked += (s, e) => ShowSpan(choice);
                Spans.Children.Add(choice);
            }
            Ranges.Label = string.Format(Words.Get("Range: {0}"), Words.Get("All"));
            Ranges.FillMenu = items =>
            {
                foreach (RadioButton span in Spans.Children) new PageMenu(items).Choice((string)span.Content, span.IsChecked == true, () => span.IsChecked = true);
            };
            Chart.PointPicked += OnPointPicked;
            Chart.EndpointSelected += SelectEndpoint;
            Chart.RangePicked += SetComparison;
            Chart.LayerPicked += LookInside;
            Chart.PointMenu += point => PointMenu(point).IsOpen = true;
            Chart.Zoomed += () =>
            {
                foreach (RadioButton span in Spans.Children) span.IsChecked = false;
                Ranges.Label = Words.Get("Range");
                UpdateChartContext();
            };
            _layerColumns = new GridColumns(LayerList, "change-layers")
                .Add(LayerName, "name", min: 70)
                .Add(LayerNow, "size", min: 68, texts: () => LayerList.Items.Cast<LayerRow>().Select(row => row.NowText))
                .Add(LayerChange, "change", min: 74, texts: () => LayerList.Items.Cast<LayerRow>().Select(row => row.ChangeText)).Fill(LayerName);
            TimePane.SizeChanged += (s, e) => { if (e.WidthChanged) ShowLayers(); };
            foreach (var end in new[] { _from, _to })
            {
                bool to = end == _to;
                if (to) end.Margin = V.Space(left: 14);
                end.Stepped += way =>
                {
                    SelectEndpoint(to);
                    Chart.StepEndpoint(way);
                };
                end.Face.Click += (s, e) =>
                {
                    SelectEndpoint(to);
                    ButtonMenu.Toggle(end.Face, () => EndMenu(to));
                };
                Ends.Children.Add(end);
            }
            _historyPopup = new MenuPopup
            {
                StaysOpen = false, AllowsTransparency = true,
                Child = MenuPopup.Floating(new Plate { Style = V.StyleOf("PopCard"), Child = _calendar }),
            };
            _historyPopup.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                CloseScanHistory();
                e.Handled = true;
            };
            Ends.Children.Add(_historyPopup);
            _calendar.Picked += PickHistoryPoint;
            _calendar.DeleteRequested += DeleteHistoryScan;
            _calendar.EndChosen += FocusHistoryEndpoint;
            _calendar.Closed += CloseScanHistory;
        }

        void ShowShape(TideShape shape)
        {
            Chart.Shape = shape;
            var kept = ColumnFit.Load("panes");
            kept["changes.shape"] = 100 + (int)shape;
            ColumnFit.Save("panes", kept);
            ShowLayers();
        }

        void ShowSpan(RadioButton choice)
        {
            Chart.SetSpan((TimeSpan?)choice.Tag);
            Ranges.Label = string.Format(Words.Get("Range: {0}"), choice.Content);
            UpdateChartContext();
        }

        RadioButton SpanButton(TimeSpan? span) => Spans.Children.Cast<RadioButton>().First(choice => Equals(choice.Tag, span));

        // ------------------------------------------------------------------ the saved scans

        internal void HistorySaved(string target, bool showing)
        {
            if (_tree == null || !string.Equals(_target, target, StringComparison.OrdinalIgnoreCase)) return;
            if (!showing) _version = -1;
            else if (_shownAt != _tree.ScannedAt) Activated();
            else LoadSnapshots();
        }

        internal void HistoryImported(bool showing) => HistorySaved(_target, showing);

        void ClearHistory()
        {
            _snaps.Clear();
            Chart.SetPoints(null, -1, -1);
            _within = null;   // (else the lists are filtered again, with the scan before and the place of now)
            SetLayers(Array.Empty<TideChart.Layer>());
            UpdateChartContext();
            _historyPopup.IsOpen = false;
            Ends.Visibility = Visibility.Collapsed;
            SelectEndpoint(false);
        }

        /// <summary>What is still being read is of no use any more.</summary>
        void StopReading()
        {
            ++_loadToken;
            StopComparing();
            _following.Cancel();
        }

        async void LoadSnapshots(int fallbackFrom = -1, int fallbackTo = -1)
        {
            var t = _tree;
            if (t == null) return;
            int scope = _scope;
            string target = _target;
            StopReading();
            int token = _loadToken;
            ClearChanges();
            List<Snapshots.Info> snaps;
            using var loading = Loading.Begin(this, Words.Get("Reading scan history"));
            try { snaps = await Task.Run(() => Snapshots.List(target)); }
            catch { snaps = new List<Snapshots.Info>(); }
            if (t != _tree || token != _loadToken) return;
            // oldest first; the scan on screen itself is "now", not an earlier scan
            string SelectedFile(int index) => index >= 0 && index < Chart.Points.Count ? (Chart.Points[index].Tag as Snapshots.Info)?.File : null;
            string oldFrom = SelectedFile(Chart.From), oldTo = SelectedFile(Chart.To);
            _snaps = snaps.Where(s => s.Taken < t.ScannedAt).OrderBy(s => s.Taken).ToList();
            var capacity = t.Capacity(scope);
            long nowUsed = capacity.Total - capacity.Free;
            _useDriveSpace = nowUsed > 0 && _snaps.All(s => s.UsedBytes > 0);
            var points = _snaps.ConvertAll(s => new TideChart.Pt { Time = s.Taken, Value = _useDriveSpace ? s.UsedBytes : s.TotalAlloc, Tag = s });
            points.Add(new TideChart.Pt { Time = t.ScannedAt, Value = _useDriveSpace ? nowUsed : t.FullIndex.Alloc[scope], IsNow = true });
            int now = points.Count - 1;
            int Kept(string file) => file == null ? -1 : _snaps.FindIndex(s => string.Equals(s.File, file, StringComparison.OrdinalIgnoreCase));
            int keptFrom = Kept(oldFrom), keptTo = Kept(oldTo);
            int to = keptTo > 0 ? keptTo : fallbackTo > Math.Max(0, keptFrom) && fallbackTo < now ? fallbackTo : now;
            int from = keptFrom >= 0 && keptFrom < to ? keptFrom : fallbackFrom >= 0 && fallbackFrom < to ? fallbackFrom : to - 1;
#if TESTS
            if (_pickOldest && to > 0) from = 0;
            if (_pickEarlier && now > 3) (from, to) = (now / 3, now * 2 / 3);
#endif
            Chart.SetPoints(points, from, to);
            TimeTitle.Text = Words.Get(_useDriveSpace ? "Used space over time" : "Size over time");
            TimeTitle.ToolTip = ScopeText() + (_useDriveSpace ? "\n" + Words.Get("Used space is more than the files of a scan: restore points and what the file system needs count too.") : "");
            ShowEnds();
            UpdateChartContext();
            ShowFigures(points);
            ShowKept(snaps, points);
            ShowParts();
            Ends.Visibility = from < 0 ? Visibility.Collapsed : Visibility.Visible;
            if (_recording || from >= 0) OneScan.Show(from >= 0 ? null : NoScanBefore());
            else OneScan.Show(Words.Get("Turn on \u201CRecord every scan\u201D in Settings to compare future scans."), Words.Get("Open settings"), () => _main.OpenSettings("data"));
            ShowKind();
            _ = FollowFolders(snaps.FirstOrDefault(s => s.Taken >= t.ScannedAt), points);
            Compare();
        }

        string NoScanBefore()
        {
            string none = _tree.IsSet && _scope == _tree.Root ? Words.Get("No earlier scans of this set of drives and folders.") : string.Format(Words.Get("No earlier scans of {0}."), _target);
            return none + " " + Words.Get("Press F5 to scan this location. Changes appear once it has two recorded scans.");
        }

        /// <summary>The scans of the card, and how many are kept in how much room.</summary>
        void ShowKept(List<Snapshots.Info> snaps, List<TideChart.Pt> points)
        {
            _calendar.SetScans(points.ConvertAll(p => new ScanCalendar.Scan { Time = p.Time, Bytes = p.Value }), snaps.Count == 0 ? ""
                : string.Format(Words.Get("{0} scans since {1} ({2} on disk)"), snaps.Count.ToString("N0"), Format.ShortDay(snaps.Min(s => s.Taken)), Format.Bytes(snaps.Sum(s => s.Bytes))) + ". " + ScopeText());
            if (_snaps.Count == 0) _historyPopup.IsOpen = false;
            else if (_historyPopup.IsOpen)
            {
                (_historyFrom, _historyTo) = (Chart.From, Chart.To);
                UpdateHistoryPicker(center: true);
            }
#if TESTS
            else if (_showCalendar)
            {
                ShowScanHistory();
                PictureCard();
            }
#endif
        }

        // ------------------------------------------------------------------ the folders of the chart

        /// <summary>
        /// The largest folders of the location, for the layers.  A folder with more than two fifths of everything says little:
        /// the folders in it stand in its place.  One too small to be recorded with a scan is not followed: it would look new.
        /// </summary>
        static List<int> LargestFolders(FileTree t, int scope)
        {
            const int most = 6;
            long all = Math.Max(1, t.Alloc[scope]), least = Math.Max(all / 200 + 1, Snapshots.MinFolderBytes);
            IEnumerable<int> Inside(int node)
            {
                for (int k = 0, start = t.ChildStart[node]; k < t.ChildCount[node]; k++)
                    if (t.IsDir(t.ChildList[start + k]) && t.Alloc[t.ChildList[start + k]] >= least) yield return t.ChildList[start + k];
            }
            var folders = Inside(scope).ToList();
            for (int step = 0; step < 32; step++)
            {
                int large = folders.FindIndex(node => t.Alloc[node] > all * 0.4 && Inside(node).Any());
                if (large < 0) break;
                int node = folders[large];
                folders.RemoveAt(large);
                folders.AddRange(Inside(node));
            }
            return folders.OrderByDescending(node => t.Alloc[node]).Take(most).ToList();
        }

        /// <summary>Reads how large these folders were in every saved scan, off the window's thread, and draws them.</summary>
        async Task FollowFolders(Snapshots.Info current, List<TideChart.Pt> points)
        {
            _following.Cancel();
            _following = new CancellationTokenSource();
            var stop = _following.Token;
            if (_snaps.Count == 0) { SetLayers(Array.Empty<TideChart.Layer>()); return; }
            var t = _tree;
            int scope = _scope;
            var scans = new List<Snapshots.Info>(_snaps);
            if (current != null) scans.Add(current);
            List<int> folders = null;
            Snapshots.Course course;
            try
            {
                course = await Task.Run(() =>
                {
                    folders = LargestFolders(t, scope);
                    return Snapshots.Follow(scans, folders.Select(node => Snapshots.KeyOf(t, node)).ToArray(), stop);
                }, stop);
            }
            catch (OperationCanceledException) { return; }
            if (stop.IsCancellationRequested) return;
            var layers = LayersOf(folders, course, points);
            SetLayers(layers, JumpsIn(course, layers, points));
#if TESTS
            if (_hoverChart) Chart.HoverForTest();
#endif
        }

        TideChart.Layer[] LayersOf(List<int> folders, Snapshots.Course course, List<TideChart.Pt> points)
        {
            var layers = new TideChart.Layer[folders.Count + 1];
            var rest = layers[0] = new TideChart.Layer { Name = Words.Get("Everything else"), Node = -1, Sizes = points.Select(p => p.Value).ToArray() };
            for (int f = 0; f < folders.Count; f++)
            {
                int node = folders[f], at = f;
                var sizes = new long[points.Count];
                for (int i = 0; i < sizes.Length; i++)
                {
                    // a scan that cannot be read is drawn as the one before it
                    sizes[i] = i == sizes.Length - 1 ? _tree.FullIndex.Alloc[node] : course.Sizes[i]?[at] ?? (i > 0 ? sizes[i - 1] : 0);
                    rest.Sizes[i] = Math.Max(0, rest.Sizes[i] - sizes[i]);
                }
                string path = _tree.GetPath(node);
                layers[f + 1] = new TideChart.Layer { Name = ScanSet.ShortName(path), Path = path, Node = node, Sizes = sizes };
            }
            ColorLayers(layers);
            return layers;
        }

        /// <summary>What fills a folder gives it its color; a second one of the same kind takes one that is still free.</summary>
        void ColorLayers(TideChart.Layer[] layers)
        {
            var kinds = Array.ConvertAll(layers, layer => layer.Node < 0 ? FileCategory.Folder : FolderKinds.Of(_tree, layer.Node));
            var free = new Queue<FileCategory>(FileTypes.All.Where(kind => kind != FileCategory.Folder && kind != FileCategory.Other && !kinds.Contains(kind)));
            var used = new HashSet<FileCategory>();
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].Node >= 0 && (kinds[i] == FileCategory.Folder || !used.Add(kinds[i])) && free.Count > 0) kinds[i] = free.Dequeue();
                layers[i].Color = ((SolidColorBrush)(layers[i].Node < 0 ? Theme.Muted : Visuals.CategoryBrush(kinds[i]))).Color;
            }
        }

        /// <summary>The few largest steps of the history, each with the folder that made it.</summary>
        TideChart.Jump[] JumpsIn(Snapshots.Course course, TideChart.Layer[] layers, List<TideChart.Pt> points)
        {
            long least = Math.Max(256L << 20, points.Max(p => p.Value) / 60);
            return Enumerable.Range(0, Math.Min(points.Count, course.Movers.Length))
                .Where(i => course.Movers[i] != null && !string.Equals(course.Movers[i], _target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && Math.Abs(course.Moved[i]) >= least)
                .OrderByDescending(i => Math.Abs(course.Moved[i])).Take(3)
                .Select(i => new TideChart.Jump
                {
                    Point = i, Name = ScanSet.ShortName(course.Movers[i]), Change = course.Moved[i],
                    Within = (layers.FirstOrDefault(layer => layer.Path != null && ScanSet.Contains(layer.Path, course.Movers[i])) ?? layers[0]),
                }).ToArray();
        }

        void SetLayers(TideChart.Layer[] layers, TideChart.Jump[] jumps = null)
        {
            _layers = layers;
            Chart.SetLayers(layers, jumps ?? Array.Empty<TideChart.Jump>());
            // (after a new scan the same folder is another layer)
            string within = _within?.Path;
            bool looking = _within != null;
            _within = !looking ? null : layers.FirstOrDefault(layer => layer.Path == within);
            Chart.Pick(_within);
            ShowLayers(others: true);
            if (looking && _within == null) Refilter();
        }

        void ShowLayers(bool others = false)
        {
            LayerPane.Visibility = _layers.Length > 0 && TimePane.ActualWidth >= 1000 && Chart.Shape != TideShape.Changes ? Visibility.Visible : Visibility.Collapsed;
            // (after a new scan the timeline is longer than the layers of the one before, until its own are read)
            if (LayerPane.Visibility != Visibility.Visible || _layers[0].Sizes.Length != Chart.Points.Count) return;
            int from = Chart.From, to = Chart.To;
            long most = _layers.Max(layer => from < 0 ? 0 : Math.Abs(layer.Sizes[to] - layer.Sizes[from]));
            LayerNow.Header = AfterColumn.Header is string && to < _snaps.Count ? Words.Get("After") : Words.Get("On disk");
            var rows = _layers.Reverse().Select(layer => new LayerRow(layer, from, to, most)).ToList();
            LayerList.ItemsSource = rows;
            _layerColumns.ContentChanged(sameList: !others);
            LayerList.SelectedItem = rows.Find(row => row.Layer == _within);
        }

        void Layer_Click(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(LayerList, e)?.Content is LayerRow row) LookInside(row.Layer);
        }

        void Layer_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || !(LayerList.SelectedItem is LayerRow row)) return;
            LookInside(row.Layer);
            e.Handled = true;
        }

        /// <summary>Holds the list and the map to one layer of the chart; the same one again lets go of it.</summary>
        void LookInside(TideChart.Layer layer)
        {
            _within = layer == _within ? null : layer;
            Chart.Pick(_within);
            ShowLayers();
            Refilter();
        }

        /// <summary>The list may show it: nothing is looked into, or it is in there.</summary>
        bool InLayer(string path) => _within == null ||
            (_within.Path != null ? ScanSet.Contains(_within.Path, path) : !_layers.Any(layer => layer.Path != null && ScanSet.Contains(layer.Path, path)));

        string LayerChip => _within == null ? null : string.Format(Words.Get("Folder: {0}"), _within.Name);

        // ------------------------------------------------------------------ the two ends of the comparison

        void SelectEndpoint(bool to)
        {
            _pickTo = to;
            Chart.SetActiveEndpoint(to);
        }

        void OnPointPicked(int index, bool toEnd)
        {
            if (!Chart.CanPick(index, toEnd)) return;
            SetComparison(toEnd ? Chart.From : index, toEnd ? index : Chart.To);
        }

        void SetComparison(int from, int to)
        {
            if (from == Chart.From && to == Chart.To) return;
            Chart.SetSelection(from, to);
            ShowEnds();
            UpdateChartContext();
            ShowLayers();
            Compare();
        }

        void ShowEnds()
        {
            int from = Chart.From, to = Chart.To, now = Chart.Points.Count - 1;
            if (from < 0) return;
            _from.Show(DateOf(Chart.Points[from].Time, Chart.Points[to].Time), When(Chart.Points[from].Time));
            _to.Show(to == now ? Words.Get("Current scan") : DateOf(Chart.Points[to].Time, Chart.Points[from].Time), When(Chart.Points[to].Time));
            _from.Back.IsEnabled = Chart.CanPick(from - 1, false);
            _from.On.IsEnabled = Chart.CanPick(from + 1, false);
            _to.Back.IsEnabled = Chart.CanPick(to - 1, true);
            _to.On.IsEnabled = Chart.CanPick(to + 1, true);
        }

        /// <summary>The last scan that is at least so many days old; -1 for none.</summary>
        int ScanFrom(int days) => _snaps.FindLastIndex(s => s.Taken <= _tree.ScannedAt.AddDays(-days));

        ContextMenu EndMenu(bool to)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            void Offer(string text, int point) => items.Add(text, () => OnPointPicked(point, to), on: point >= 0 && point == (to ? Chart.To : Chart.From),
                keys: point < 0 ? null : DateOf(Chart.Points[point].Time, Chart.Points[to ? Chart.From : Chart.To].Time), enabled: Chart.CanPick(point, to));
            if (to) Offer(Words.Get("Current scan"), Chart.Points.Count - 1);
            else
            {
                Offer(Words.Get("Previous scan"), Chart.To - 1);
                Offer(Words.Get("7 days ago"), ScanFrom(7));
                Offer(Words.Get("30 days ago"), ScanFrom(30));
                Offer(Words.Get("First scan"), 0);
            }
            items.Line();
            items.Add(Words.Get("Pick a scan…"), () => ShowScanHistory(to), "IcCalendar");
            return menu;
        }

        /// <summary>What can be done with one scan of the chart.</summary>
        ContextMenu PointMenu(int point)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Heading(point == _snaps.Count ? Words.Get("Current scan") : When(Chart.Points[point].Time));
            items.Add(Words.Get("Compare from this scan"), () => OnPointPicked(point, false), enabled: Chart.CanPick(point, false));
            items.Add(Words.Get("Compare to this scan"), () => OnPointPicked(point, true), enabled: Chart.CanPick(point, true));
            items.Line();
            items.Add(Words.Get("Delete this saved scan…"), () => DeleteHistoryScan(point), "IcTrash", enabled: point < _snaps.Count);
            return menu;
        }

        void UpdateChartContext()
        {
            string text = "";
            if (Chart.VisibleDay is DateTime day)
            {
                bool single = !Chart.IsPointVisible(Chart.Points.Count - 2);
                text = Format.FullDay(day) + (single ? ". " + Words.Get("Only one scan on this day.") : "");
            }
            if (Chart.From >= 0 && !Chart.IsPointVisible(Chart.From))
            {
                if (text.Length > 0) text += text.EndsWith(".", StringComparison.Ordinal) ? " " : ". ";
                text += Chart.IsPointVisible(Chart.To) ? Words.Get("From is outside the chart range.") : Words.Get("From and To are outside the chart range.");
            }
            Context.Text = text;
        }

        // ------------------------------------------------------------------ the card a scan is picked in

        void ShowScanHistory(bool? editingTo = null)
        {
            if (Chart.From < 0) return;
            if (!TimeOpen) TimeOpen = true;   // (the card belongs to the dates over the chart)
            _historyFrom = Chart.From;
            _historyTo = Chart.To;
            _historyPickingTo = editingTo ?? _pickTo;
            UpdateHistoryPicker(center: true);
            _historyPopup.PlacementTarget = (_historyPickingTo ? _to : _from).Face;
            _historyPopup.IsOpen = true;
            _calendar.Saved.Focus();
        }

        void CloseScanHistory()
        {
            _historyPopup.IsOpen = false;
            (_historyPickingTo ? _to : _from).Face.Focus();
        }

        void FocusHistoryEndpoint(bool to)
        {
            if (_historyPickingTo == to) return;
            _historyPickingTo = to;
            UpdateHistoryPicker(center: true);
        }

        void UpdateHistoryPicker(bool center = false) => _calendar.SetSelection(_historyFrom, _historyTo, _historyPickingTo, center);

        void PickHistoryPoint(int index)
        {
            if (index < 0 || index >= Chart.Points.Count) return;
            if (_historyPickingTo)
            {
                if (index <= _historyFrom) return;
                _historyTo = index;
            }
            else
            {
                if (index >= _snaps.Count) return;
                _historyFrom = index;
                _historyTo = Chart.To > _historyFrom ? Chart.To : -1;
            }
            if (_historyTo >= 0)
            {
                if (!Chart.IsPointVisible(_historyFrom)) SpanButton(null).IsChecked = true;
                SetComparison(_historyFrom, _historyTo);
            }
            UpdateHistoryPicker();
        }

        async void DeleteHistoryScan(int index)
        {
            if (index < 0 || index >= _snaps.Count) return;
            var info = _snaps[index];
            string target = _target;
            bool picking = _historyPopup.IsOpen, editingTo = _historyPickingTo;
            int fallbackFrom = index == Chart.From ? Math.Max(0, index - 1) : -1;
            int fallbackTo = index == Chart.To ? index : -1;
            if (picking) CloseScanHistory();
            if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Delete this saved scan?"),
                    string.Format(Words.Get("The saved scan from {0} will be removed from your history."), When(info.Taken)), Words.Get("Delete scan"), danger: true))
            {
                if (picking) ShowScanHistory(editingTo);
                return;
            }
            using var loading = Loading.Begin(this, Words.Get("Removing the saved scan"));
            int deleted;
            try { deleted = await Task.Run(() => Snapshots.Delete(new[] { info })); }
            catch (Exception ex)
            {
                _main.Toast(string.Format(Words.Get("Could not delete that scan: {0}"), ex.Message), kind: NoteKind.Problem);
                return;
            }
            _main.Toast(deleted > 0 ? Words.Get("Saved scan deleted") : Words.Get("That scan is no longer in history"), kind: deleted > 0 ? NoteKind.Done : NoteKind.Info);
            if (string.Equals(target, _target, StringComparison.OrdinalIgnoreCase)) LoadSnapshots(fallbackFrom, fallbackTo);
        }

        // ------------------------------------------------------------------ the history in figures

        /// <summary>The space that is left, and how much the size changed since the first scan, in the last 30 days and in a typical week.</summary>
        void ShowFigures(List<TideChart.Pt> points)
        {
            var last = points[points.Count - 1];
            var first = points[0];
            long change = last.Value - first.Value;
            double days = (last.Time - first.Time).TotalDays, perWeek = days >= 1 ? change / (days / 7) : 0;
            bool history = points.Count > 1;
            ShowFree(perWeek);
            _since.Visibility = _month.Visibility = _week.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
            if (!history) return;

            _since.Caption = string.Format(Words.Get("Since {0}"), Format.ShortDay(first.Time));
            ShowChange(_since, change, points.Count == 2 ? string.Format(Words.Get("over {0}, 1 earlier scan"), Span(last.Time - first.Time))
                : string.Format(Words.Get("over {0}, {1} earlier scans"), Span(last.Time - first.Time), (points.Count - 1).ToString("N0")));
            _since.Picture.Course(points.Select(p => (double)p.Value).ToArray(), InkOf(change));

            int monthAgo = ScanFrom(30);
            if (monthAgo < 0)
            {
                _month.Show(Format.Unknown, Words.Get("no scan that old yet"));
                _month.Picture.Clear();
            }
            else
            {
                long moved = last.Value - points[monthAgo].Value;
                ShowChange(_month, moved, string.Format(Words.Get("since the scan of {0}"), Format.MonthDay(points[monthAgo].Time)));
                _month.Picture.Course(points.Skip(monthAgo).Select(p => (double)p.Value).ToArray(), InkOf(moved));
            }

            bool weekly = days >= 7;
            _week.Caption = Words.Get(weekly || days < 1 ? "Weekly average" : "Daily average");
            if (days < 1) _week.Show(Format.Unknown, Words.Get("less than a day of history"));
            else ShowChange(_week, (long)(weekly ? perWeek : perWeek / 7), Words.Get("since the first scan"));
            if (weekly) _week.Picture.Bars(GrowthByWeek(points), -1, InkOf(change));
            else _week.Picture.Clear();
        }

        /// <param name="perWeek">What the size grows by in a week.</param>
        void ShowFree(double perWeek)
        {
            var (total, free) = _tree.Capacity(_scope);
            if (total <= 0 || !DriveScope)
            {
                _free.Caption = Words.Get("Now");
                // (the history is of all that was scanned: what is ignored now counts as in the scans before, and is told apart here)
                long all = _tree.FullIndex.Alloc[_scope], ignored = all - _tree.Alloc[_scope];
                _free.Show(Format.Bytes(all), ignored > 0 ? string.Format(Words.Get("with {0} in ignored paths"), Format.Bytes(ignored)) : Words.Get("in this scan"));
                _free.Picture.Clear();
                return;
            }
            bool low = free < total / 10;
            double weeks = perWeek > 0 ? free / perWeek : double.PositiveInfinity;
            string of = string.Format(Words.Get("of {0}"), Format.Bytes(total));
            _free.Caption = Words.Get("Free now");
            _free.Show(Format.Bytes(free), weeks > 104 ? of : weeks < 1.5 ? Words.Get("at this pace full in a week") : string.Format(Words.Get("at this pace full in {0} weeks"), Math.Round(weeks).ToString("N0")), tip: of);
            _free.Picture.Meter(1 - free / (double)total, Theme.Live(low ? "Warning" : "Text2"));
        }

        static Brush InkOf(long change) => Theme.Live(change > 0 ? "DangerText" : change < 0 ? "Success" : "Text2");

        static void ShowChange(Figure figure, long change, string note) =>
            figure.Show(Format.SignedBytes(change), note, change > 0 ? "DangerText" : change < 0 ? "Success" : "Text");

        /// <summary>What was added in each week of the history, at most the last twelve.</summary>
        static double[] GrowthByWeek(List<TideChart.Pt> points)
        {
            var last = points[points.Count - 1].Time;
            var weeks = new double[Math.Min(12, (int)Math.Ceiling((last - points[0].Time).TotalDays / 7))];
            for (int i = 1; i < points.Count; i++)
            {
                int week = weeks.Length - 1 - (int)((last - points[i].Time).TotalDays / 7);
                if (week >= 0) weeks[week] += points[i].Value - points[i - 1].Value;
            }
            return Array.ConvertAll(weeks, added => Math.Max(0, added));
        }

        /// <summary>The day of a scan, and the time where the day does not tell it from the other one compared, or is today.</summary>
        static string DateOf(DateTime scan, DateTime other) => ScanCalendar.DateText(scan) +
            (scan.Date == other.Date || scan.Date == DateTime.Today ? ", " + Format.Clock(scan, seconds: Math.Abs((scan - other).TotalMinutes) < 1) : "");

        static string When(DateTime taken) =>
            Format.ShortDay(taken, weekday: true) + ", " + Format.Clock(taken, seconds: true) + " (" + Words.Age(taken.ToUniversalTime().ToFileTimeUtc()) + ")";

        static string Span(TimeSpan s) =>
            s.TotalSeconds < 1 ? Words.Get("less than a second")
            : s.TotalMinutes < 1 ? Format.Duration(s)
            : s.TotalMinutes < 1.5 ? Words.Get("1 minute")
            : s.TotalHours < 1.5 ? string.Format(Words.Get("{0} minutes"), (int)Math.Round(s.TotalMinutes))
            : s.TotalDays < 2 ? string.Format(Words.Get("{0} hours"), (int)Math.Round(s.TotalHours))
            : s.TotalDays < 60 ? string.Format(Words.Get("{0} days"), (int)Math.Round(s.TotalDays))
            : s.TotalDays < 730 ? string.Format(Words.Get("{0} months"), (int)Math.Round(s.TotalDays / 30.4))
            : string.Format(Words.Get("{0} years"), (s.TotalDays / 365.25).ToString("0.#"));
    }
}
