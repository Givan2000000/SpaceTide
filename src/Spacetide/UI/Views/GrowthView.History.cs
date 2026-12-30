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
    // The page Disk changes, the size over time: the saved scans, the chart of them, the two that are compared and the figures.
    public partial class GrowthView
    {
        /// <summary>One layer of the chart in the list beside it: its size at the second scan compared, and what changed since the first.</summary>
        sealed class LayerRow : FixedRow
        {
            readonly long _now, _change, _most;

            internal LayerRow(TideChart.Layer layer, int from, int to, long most, double[] course)
            {
                (Layer, _now, _change, _most) = (layer, Math.Max(0, layer.Sizes[to]), from < 0 ? 0 : layer.Sizes[to] - layer.Sizes[from], most);
                Course = course;
                Ink = new SolidColorBrush(layer.Color);
                BarInk = _change == 0 ? null : ShareBars.Tint(_change > 0 ? "DangerBrush" : "Success");
            }

            internal TideChart.Layer Layer { get; }
            public string Name => Layer.Name;
            public override string ToString() => Name;
            public string Path => Layer.Path ?? Words.Get("Everything that is not in one of the folders above");
            public Brush Ink { get; }
            public double[] Course { get; }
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
        List<Snapshots.Moment> _snaps = new List<Snapshots.Moment>();   // oldest first; the chart's points are these plus "now"
        TideChart.Layer[] _layers = Array.Empty<TideChart.Layer>();
        TideChart.Layer _within;       // the layer the list and the map are held to
        Snapshots.Flow _flow;          // what came and went in every folder, once it is read
        int _choosing;
        readonly Dictionary<string, int> _colorOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int _historyFrom, _historyTo;
        bool _historyPickingTo, _pickTo;
        /// <summary>The chart shows the drive's used space for a whole drive, else the scanned size.</summary>
        bool _useDriveSpace;
        int _loadToken;
        long _readingThrough;   // the last queued write already included in this read
        Task _waitingForSet;
        CancellationTokenSource _following = new CancellationTokenSource();

        void MakeHistory()
        {
            ReadParts();
            var panes = ColumnFit.Load("panes");
            var chosen = TideLook.Shape;
            foreach (var (text, shape) in TideLook.Shapes)
            {
                var choice = new RadioButton { Style = V.StyleOf("Segment"), GroupName = "tide-shape", Content = Words.Get(text), IsChecked = shape == chosen, Tag = shape };
                choice.ToolTip = Words.Get(shape switch
                {
                    TideShape.Changes => "Above the line: space that filled up. Below it: space that became free.",
                    TideShape.Layers => "Your folders on top of each other, so you see which ones grew.",
                    _ => "All used space as one line.",
                });
                if (choice.IsChecked == true) (Chart.Shape, Shapes.Label) = (shape, Words.Get(text));
                choice.Checked += (s, e) =>
                {
                    Shapes.Label = Words.Get(text);
                    TideLook.Shape = shape;
                };
                Forms.Children.Add(choice);
            }
            Shapes.FillMenu = items =>
            {
                foreach (RadioButton form in Forms.Children) new PageMenu(items).Choice((string)form.Content, form.IsChecked == true, () => form.IsChecked = true);
            };
            var spans = new (string Text, TimeSpan? Length)[] { ("Day", TideChart.DaySpan), ("Week", TimeSpan.FromDays(7)), ("Month", TimeSpan.FromDays(31)), ("Year", TimeSpan.FromDays(366)), ("All", null) };
            int range = panes.TryGetValue("changes.range", out double number) && number >= 100 && number < 100 + spans.Length ? (int)number - 100 : 1;
            for (int i = 0; i < spans.Length; i++)
            {
                int at = i;
                var choice = new RadioButton { Style = V.StyleOf("Segment"), GroupName = "tide-range", Content = Words.Get(spans[i].Text), IsChecked = i == range, Tag = spans[i].Length };
                if (spans[i].Length == TideChart.DaySpan) choice.ToolTip = Words.Get("The last 24 hours");
                choice.Checked += (s, e) =>
                {
                    if (_namesSpan) return;
                    var now = ColumnFit.Load("panes");
                    now["changes.range"] = 100 + at;
                    ColumnFit.Save("panes", now);
                    ShowSpan(choice);
                };
                // (the one that is chosen already goes back to all of it, after a bar or other scans were picked)
                choice.Click += (s, e) => CompareRange();
                Spans.Children.Add(choice);
            }
            Chart.SetSpan(spans[range].Length);
            Ranges.Label = string.Format(Words.Get("Range: {0}"), Words.Get(spans[range].Text));
            Ranges.FillMenu = items =>
            {
                foreach (RadioButton span in Spans.Children) new PageMenu(items).Choice((string)span.Content, span.IsChecked == true, () => span.IsChecked = true);
            };
            Chart.PointPicked += OnPointPicked;
            Chart.EndpointSelected += SelectEndpoint;
            Chart.RangePicked += SetComparison;
            Chart.LayerPicked += LookInside;
            Chart.SlotPicked += (from, to) =>
            {
                if (from == Chart.From && to == Chart.To) CompareRange();   // (a second click lets go of it)
                else SetComparison(from, to);
            };
            Chart.PointMenu += point => PointMenu(point).IsOpen = true;
            Chart.Zoomed += () =>
            {
                foreach (RadioButton span in Spans.Children) span.IsChecked = false;
                Ranges.Label = Words.Get("Range");
                UpdateChartContext();
            };
            _layerColumns = new GridColumns(LayerList, "change-layers")
                .Add(LayerName, "name", min: 90)
                .Add(LayerCourse, "course", min: 50)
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

        /// <summary>The chart is drawn as it was chosen, over it or in Settings.</summary>
        void ShowLook()
        {
            var shape = TideLook.Shape;
            foreach (RadioButton form in Forms.Children)
                if ((TideShape)form.Tag == shape) form.IsChecked = true;
            Chart.Shape = shape;
            UpdateChartContext();
            _ = ChooseLayers();
        }

        void ShowSpan(RadioButton choice)
        {
            Chart.SetSpan((TimeSpan?)choice.Tag);
            Ranges.Label = string.Format(Words.Get("Range: {0}"), choice.Content);
            CompareRange();
            UpdateChartContext();
            if (_tree != null && _snaps.Count > 0) ShowFigures(Chart.Points);
            _ = ChooseLayers();
        }

        bool _namesSpan;

        /// <summary>New scans are shown over the time chosen before the wheel went closer: its button says so again.</summary>
        void NameSpan()
        {
            var choice = SpanButton(Chart.Span);
            if (choice.IsChecked == true) return;
            _namesSpan = true;
            choice.IsChecked = true;
            _namesSpan = false;
            Ranges.Label = string.Format(Words.Get("Range: {0}"), choice.Content);
        }

        /// <summary>The time chosen is what is compared, from its first scan to the one on screen: not two scans picked by hand, or a bar.</summary>
        bool WholeRange => Chart.From < 0 || Chart.From == Chart.First && Chart.To == Chart.Points.Count - 1;

        void CompareRange()
        {
            if (Chart.From >= 0) SetComparison(Chart.First, Chart.Points.Count - 1);
        }

        RadioButton SpanButton(TimeSpan? span) => Spans.Children.Cast<RadioButton>().First(choice => Equals(choice.Tag, span));

        // ------------------------------------------------------------------ the saved scans

        /// <summary>A scan was recorded.  One of a drive or folder around this one, or of a member of this set, counts here too.</summary>
        internal async void HistorySaved(string target, bool showing, long number = 0)
        {
            if (_tree == null || number != 0 && number <= _readingThrough ||
                !ScanSet.Parts(_target).Any(shown => ScanSet.Parts(target).Any(saved => ScanSet.Contains(saved, shown)))) return;
            if (showing && _scope == _tree.Root && _main?.UpdatingSet(_tree) is { IsCompleted: false } refresh)
            {
                // One read for the whole set. Publishing a fresh tree starts that
                // read itself. If stopped, still pick up the drives that finished.
                if (_waitingForSet == refresh) return;
                _waitingForSet = refresh;
                int token = _loadToken;
                await refresh;
                if (_waitingForSet != refresh) return;
                _waitingForSet = null;
                if (token != _loadToken || _tree == null) return;
                showing = IsVisible;
            }
            if (!showing) _version = -1;
            else if (_shownAt != _tree.ScannedAt) Activated();
            else LoadSnapshots();
        }

        internal void HistoryImported(bool showing) => HistorySaved(_target, showing);

        void ClearHistory()
        {
            _snaps.Clear();
            Chart.SetPoints(null, -1, -1);
            _flow = null;
            _colorOf.Clear();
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
            List<Snapshots.Moment> moments;
            DateTime? newer = null;
            Snapshots.Info current = null;   // the scan on screen, once it is recorded
            using var loading = Loading.Begin(this, Words.Get("Reading scan history"));
            if (_main != null)
            {
                var history = _main.HistoryWritten;
                _readingThrough = history.Number;
                await history.Written;
                if (t != _tree || token != _loadToken) return;
            }
            _following = new CancellationTokenSource();   // (the one before was used up when the last reading was stopped)
            var stop = _following.Token;
            try
            {
                moments = await Task.Run(() =>
                {
                    current = Snapshots.List(target).FirstOrDefault(s => s.Taken >= t.ScannedAt);
                    newer = Snapshots.NewerThan(t, target);
                    return Snapshots.MomentsOf(t.FullIndex, scope, target, stop);
                });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                App.WriteCrash("read scan history", ex);
                moments = new List<Snapshots.Moment>();
            }
            if (t != _tree || token != _loadToken) return;
            // oldest first; the scan on screen itself is "now", not an earlier scan
            DateTime? Selected(int index) => index >= 0 && index < Chart.Points.Count ? (Chart.Points[index].Tag as Snapshots.Moment)?.Time : null;
            DateTime? oldFrom = Selected(Chart.From), oldTo = Selected(Chart.To);
            bool range = WholeRange;
            _snaps = moments;
            var capacity = t.Capacity(scope);
            long nowUsed = capacity.Total - capacity.Free;
            _useDriveSpace = nowUsed > 0 && _snaps.All(s => s.Used > 0);
            var points = _snaps.ConvertAll(s => new TideChart.Pt { Time = s.Time, Value = _useDriveSpace ? s.Used : s.Alloc, Tag = s });
            points.Add(new TideChart.Pt { Time = t.ScannedAt, Value = _useDriveSpace ? nowUsed : t.FullIndex.Alloc[scope], IsNow = true });
            int now = points.Count - 1;
            int Kept(DateTime? time) => time == null ? -1 : _snaps.FindIndex(s => s.Time == time);
            int keptFrom = Kept(oldFrom), keptTo = Kept(oldTo);
            int to = keptTo > 0 ? keptTo : fallbackTo > Math.Max(0, keptFrom) && fallbackTo < now ? fallbackTo : now;
            int from = keptFrom >= 0 && keptFrom < to ? keptFrom : fallbackFrom >= 0 && fallbackFrom < to ? fallbackFrom : to - 1;
            if (range && now > 0) (from, to) = (TideChart.StartOf(points, Chart.Span), now);
#if TESTS
            if (_pickOldest && to > 0) from = 0;
            if (_pickEarlier && now > 3) (from, to) = (now / 3, now * 2 / 3);
#endif
            Chart.SetPoints(points, from, to);
            NameSpan();
            TimeTitle.Text = Words.Get(_useDriveSpace ? "Used space over time" : "Size over time");
            TimeTitle.ToolTip = _useDriveSpace ? Words.Get("Used space is more than the files of a scan: restore points and what the file system needs count too.") : null;
            ShowEnds();
            ShowPlan();
            UpdateChartContext();
            ShowFigures(points);
            ShowKept(current, points);
            ShowParts();
            Ends.Visibility = from < 0 ? Visibility.Collapsed : Visibility.Visible;
            if (from >= 0) OneScan.Show(null);
            else if (_recording && !Settings.Current.Schedule.IsOff) OneScan.Show(NoScanBefore());
            else if (_recording)
                OneScan.Show(NoScanBefore() + " " + Words.Get("Scheduled scans keep this record for you."), Words.Get("Scheduled scans…"), () => _main.OpenSettings("schedule"));
            else OneScan.Show(Words.Get("Turn on \u201CRecord every scan\u201D in Settings to compare future scans."), Words.Get("Open settings"), () => _main.OpenSettings("data"));
            ShowKind();
            if (Recent) Refilter();
            _ = FollowFolders(current);
            Compare();
            if (newer != null && newer != _newerTried && _main != null)
            {
                // (it was recorded while something else was on screen, as the schedule does)
                using var taking = Loading.Begin(this, Words.Get("Reading scan history"));
                if (await _main.TakeNewerScans(t) == false) _newerTried = newer;
            }
        }

        DateTime? _newerTried;   // no saved scan has it

        string NoScanBefore()
        {
            string none = _tree.IsSet && _scope == _tree.Root ? Words.Get("No earlier scans of this set of drives and folders.") : string.Format(Words.Get("No earlier scans of {0}."), _target);
            return none + " " + Words.Get("Press F5 to scan this location. Changes appear once it has two recorded scans.");
        }

        /// <summary>The scans of the card, and how many are kept in how much room.</summary>
        void ShowKept(Snapshots.Info current, List<TideChart.Pt> points)
        {
            var files = _snaps.SelectMany(s => s.Known).Concat(current == null ? Array.Empty<Snapshots.Info>() : new[] { current }).GroupBy(s => s.File).Select(same => same.First());
            string missing = MissingText();
            _calendar.SetScans(points.ConvertAll(p => new ScanCalendar.Scan { Time = p.Time, Bytes = p.Value, Kept = p.Tag is Snapshots.Moment { Scan: { } } }), _snaps.Count == 0 && current == null ? ""
                : string.Format(Words.Get("{0} scans since {1} ({2} on disk)"), (_snaps.Count + (current == null ? 0 : 1)).ToString("N0"), Format.ShortDay(_snaps.Count > 0 ? _snaps[0].Time : current.Taken), Format.Bytes(files.Sum(s => s.Bytes)))
                    + (missing.Length > 0 ? ". " + missing : ""));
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
        static List<int> LargestFolders(FileTree t, int scope, int most)
        {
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

        /// <summary>Reads what came and went in every folder from scan to scan, off the window's thread, and draws it.</summary>
        async Task FollowFolders(Snapshots.Info current)
        {
            _following.Cancel();
            _following = new CancellationTokenSource();
            var stop = _following.Token;
            _flow = null;
            if (_snaps.Count == 0) { SetLayers(Array.Empty<TideChart.Layer>()); return; }
            var (t, scope, target, moments) = (_tree, _scope, _target, _snaps);
            Snapshots.Flow flow;
            try { flow = await Task.Run(() => Snapshots.FlowOf(t, scope, target, moments, current, stop), stop); }
            catch (OperationCanceledException) { return; }
            if (stop.IsCancellationRequested) return;
            _flow = flow;
            await ChooseLayers();
        }

        /// <summary>The folders the chart tells apart: those with the most changes in the time chosen, and for the layers the largest.</summary>
        async Task ChooseLayers()
        {
            if (_flow == null || _flow.Times != Chart.Points.Count) return;
            int turn = ++_choosing, first = Chart.First, last = Chart.Points.Count - 1;
            var (flow, t, scope, ignored, most) = (_flow, _tree, _scope, IgnoredPaths.Current, Settings.Current.Tide(Chart.Shape).Folders);
            bool largest = Chart.Shape == TideShape.Layers, jumps = Chart.Shape != TideShape.Changes;
            var (folders, moved) = await Task.Run(() =>
            {
                var paths = largest ? LargestFolders(t, scope, most).ConvertAll(node => Snapshots.KeyOf(t, node)) : flow.Busiest(first, last, most);
                if (ignored.Active) paths.RemoveAll(ignored.Hides);
                var movers = new List<(int Point, string Path, long Change)>();
                for (int time = first + 1; jumps && time <= last; time++)
                    if (flow.MoverAt(time, out long change) is string path) movers.Add((time, path, change));
                return (paths.ConvertAll(path => (path, flow.SizesOf(path))), movers);
            });
            if (turn != _choosing || flow != _flow || t != _tree) return;
            var layers = LayersOf(folders, largest);
            SetLayers(layers, JumpsIn(moved, layers));
            UpdateChartContext();
#if TESTS
            if (_hoverChart) Chart.HoverForTest();
            if (!_pointLayer && !_enterLayer || LayerList.Items.Count == 0) return;
            LayerList.UpdateLayout();
            if (!(LayerList.ItemContainerGenerator.ContainerFromIndex(0) is ListViewItem row)) return;
            if (_enterLayer) LookInside(((LayerRow)row.Content).Layer);
            else row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent });
            _pointLayer = _enterLayer = false;
#endif
        }

        TideChart.Layer[] LayersOf(List<(string Path, long[] Sizes)> folders, bool stacked)
        {
            var points = Chart.Points;
            var layers = new TideChart.Layer[folders.Count + 1];
            var rest = layers[0] = new TideChart.Layer { Name = Words.Get("Everything else"), Node = -1, Sizes = points.Select(p => p.Value).ToArray() };
            for (int f = 0; f < folders.Count; f++)
            {
                var (key, sizes) = folders[f];
                string path = key.Length == 2 ? key + "\\" : key;
                int node = _tree.FindByPath(path);
                if (node >= 0 && _tree.Has(node, NodeFlags.Deleted)) node = -1;
                sizes[sizes.Length - 1] = node < 0 ? 0 : _tree.FullIndex.Alloc[node];
                for (int i = 0; i < sizes.Length; i++) rest.Sizes[i] -= sizes[i];
                layers[f + 1] = new TideChart.Layer { Name = ScanSet.ShortName(path), Path = path, Node = node, Sizes = sizes };
            }
            // (folders measured otherwise than the drive: a layer is never less than nothing)
            if (stacked) for (int i = 0; i < rest.Sizes.Length; i++) rest.Sizes[i] = Math.Max(0, rest.Sizes[i]);
            ColorLayers(layers);
            return layers;
        }

        /// <summary>
        /// What fills a folder gives it its color; a second one of the same kind takes one that is still free.  One that had a
        /// color keeps it, whatever other folders another time shows with it.
        /// </summary>
        void ColorLayers(TideChart.Layer[] layers)
        {
            var colors = Settings.Current.Appearance(PageCharts.Of(Chart.Shape)).ColoursFor(ChartColoring.FileTypes);
            // (a color that is hardly to be seen on the page is for no bar or line)
            uint page = Theme.Opaque(((SolidColorBrush)Theme.Live("CardBg")).Color);
            bool Shows(int color) => Theme.Contrast(colors[color], page) >= 2.5;
            int last = ChartAppearance.Slot(FileCategory.Other);   // for what has no color of its own
            var own = new int?[layers.Length];
            var used = new HashSet<int> { last };
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].Path != null && _colorOf.TryGetValue(layers[i].Path, out int had) && Shows(had) && used.Add(had)) own[i] = had;
            for (int i = 0; i < layers.Length; i++)
                if (own[i] == null && layers[i].Node >= 0 && ChartAppearance.Slot(FolderKinds.Of(_tree, layers[i].Node)) is var kind && Shows(kind) && used.Add(kind)) own[i] = kind;
            // (those of the kinds of files first: they are told apart best)
            var free = new Queue<int>(FileTypes.All.Select(ChartAppearance.Slot).Concat(Enumerable.Range(0, colors.Length)).Where(color => !used.Contains(color) && Shows(color))
                .GroupBy(color => colors[color]).Select(same => same.First()).Where(color => !used.Any(other => colors[other] == colors[color])).ToList());
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].Path == null) { layers[i].Color = ((SolidColorBrush)Theme.Muted).Color; continue; }
                int color = own[i] ?? (free.Count > 0 ? free.Dequeue() : last);
                _colorOf[layers[i].Path] = color;
                layers[i].Color = Visuals.FromArgb(colors[color]);
            }
        }

        /// <summary>The few largest steps of the history, each with the folder that made it.</summary>
        TideChart.Jump[] JumpsIn(List<(int Point, string Path, long Change)> moved, TideChart.Layer[] layers)
        {
            long least = Math.Max(256L << 20, Chart.Points.Max(p => p.Value) / 60);
            return moved.Where(jump => !string.Equals(jump.Path, _target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && Math.Abs(jump.Change) >= least)
                .OrderByDescending(jump => Math.Abs(jump.Change)).Take(3)
                .Select(jump => new TideChart.Jump
                {
                    Point = jump.Point, Name = ScanSet.ShortName(jump.Path), Change = jump.Change,
                    Within = layers.FirstOrDefault(layer => layer.Path != null && ScanSet.Contains(layer.Path, jump.Path)) ?? layers[0],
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
            if (looking && _within?.Path == null) Refilter();   // (what is left over is other folders now)
        }

        void ShowLayers(bool others = false)
        {
            LayerPane.Visibility = _layers.Length > 0 && TimePane.ActualWidth >= 1000 ? Visibility.Visible : Visibility.Collapsed;
            // (after a new scan the timeline is longer than the layers of the one before, until its own are read)
            if (LayerPane.Visibility != Visibility.Visible || _layers[0].Sizes.Length != Chart.Points.Count) return;
            int from = Chart.From, to = Chart.To;
            long most = _layers.Max(layer => from < 0 ? 0 : Math.Abs(layer.Sizes[to] - layer.Sizes[from]));
            LayerNow.Header = to < _snaps.Count ? Words.Get("After") : Words.Get("Now");
            bool largest = Chart.Shape == TideShape.Layers;
            LayerName.Header = Words.Get(largest ? "Largest folders" : "Most changed");
            // (the layers as they lie on each other; else the busiest first, and what is in none of them last)
            var rows = (largest ? _layers.Reverse() : _layers.Skip(1).Append(_layers[0])).Select(layer => new LayerRow(layer, from, to, most, CourseOf(layer.Sizes))).ToList();
            LayerList.ItemsSource = rows;
            _layerColumns.ContentChanged(sameList: !others);
            LayerList.SelectedItem = rows.Find(row => row.Layer == _within);
        }

        /// <summary>A size at even steps through the time on show, for the small line of a row.</summary>
        double[] CourseOf(long[] sizes)
        {
            const int steps = 40;
            var points = Chart.Points;
            int at = Chart.First;
            var course = new double[steps + 1];
            var (start, all) = (points[at].Time, points[points.Count - 1].Time - points[at].Time);
            for (int k = 0; k <= steps; k++)
            {
                var time = start + TimeSpan.FromTicks(all.Ticks / steps * k);
                while (at < sizes.Length - 1 && points[at + 1].Time <= time) at++;
                course[k] = sizes[k == steps ? sizes.Length - 1 : at];
            }
            return course;
        }

        void Layer_Click(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(LayerList, e)?.Content is LayerRow row) LookInside(row.Layer);
        }

        /// <summary>Pointing at a folder lights it alone in the chart, as a color of a legend does.</summary>
        void Layer_Over(object sender, MouseEventArgs e) => Chart.Pick((ListSelection.ItemAt(LayerList, e)?.Content as LayerRow)?.Layer ?? _within);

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
            var (from, to) = toEnd ? (Chart.From, index) : (index, Chart.To);
            BringIntoSight(index);
            SetComparison(from, to);
        }

        /// <summary>A scan picked by its date is on the chart too: it looks back as far as it has to for that.</summary>
        void BringIntoSight(int point)
        {
            if (Chart.IsPointVisible(point)) return;
            var choice = Spans.Children.Cast<RadioButton>().First(span => TideChart.StartOf(Chart.Points, (TimeSpan?)span.Tag) <= point);
            if (choice.IsChecked == true) ShowSpan(choice);   // (the wheel had gone closer)
            else choice.IsChecked = true;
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
            _from.Show(EndpointTime(Chart.Points[from].Time), When(Chart.Points[from].Time));
            _to.Show(to == now ? Words.Get("Current scan") : EndpointTime(Chart.Points[to].Time), When(Chart.Points[to].Time));
            _from.Back.IsEnabled = Chart.CanPick(from - 1, false);
            _from.On.IsEnabled = Chart.CanPick(from + 1, false);
            _to.Back.IsEnabled = Chart.CanPick(to - 1, true);
            _to.On.IsEnabled = Chart.CanPick(to + 1, true);
        }

        /// <summary>The last scan that is at least so many days old; -1 for none.</summary>
        int ScanFrom(int days) => _snaps.FindLastIndex(s => s.Time <= _tree.ScannedAt.AddDays(-days));

        ContextMenu EndMenu(bool to)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            void Offer(string text, int point) => items.Add(text, () => OnPointPicked(point, to), on: point >= 0 && point == (to ? Chart.To : Chart.From),
                keys: point < 0 ? null : EndpointTime(Chart.Points[point].Time), enabled: Chart.CanPick(point, to));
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
            items.Add(Words.Get("Compare from this scan"), () => OnPointPicked(point, false), "IcArrowLeft", enabled: Chart.CanPick(point, false));
            items.Add(Words.Get("Compare to this scan"), () => OnPointPicked(point, true), "IcArrowRight", enabled: Chart.CanPick(point, true));
            items.Line();
            items.Add(Words.Get("Delete this saved scan…"), () => DeleteHistoryScan(point), "IcTrash", enabled: point < _snaps.Count && _snaps[point].Scan != null);
            return menu;
        }

        void UpdateChartContext()
        {
            string text = "";
            if (Chart.Flowed() is var (added, freed) && (added != 0 || freed != 0))
                text = string.Join("   ", new[] { (Size: added, Text: "{0} added"), (Size: -freed, Text: "{0} freed") }.Where(part => part.Size > 0).Select(part => string.Format(Words.Get(part.Text), Format.Bytes(part.Size))));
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
                BringIntoSight(_historyFrom);
                SetComparison(_historyFrom, _historyTo);
            }
            UpdateHistoryPicker();
        }

        async void DeleteHistoryScan(int index)
        {
            if (index < 0 || index >= _snaps.Count || !(_snaps[index].Scan is Snapshots.Info info)) return;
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
                _main.Toast(string.Format(Words.Get("Could not delete that scan: {0}"), ex.Message), kind: NoteKind.Failure);
                return;
            }
            _main.Toast(deleted > 0 ? Words.Get("Saved scan deleted") : Words.Get("That scan is no longer in history"), kind: deleted > 0 ? NoteKind.Done : NoteKind.Info);
            if (string.Equals(target, _target, StringComparison.OrdinalIgnoreCase)) LoadSnapshots(fallbackFrom, fallbackTo);
        }

        // ------------------------------------------------------------------ the history in figures

        /// <summary>The space that is left, and how much the size changed in the time chosen, in the last 30 days and in a typical week.</summary>
        void ShowFigures(IReadOnlyList<TideChart.Pt> points)
        {
            int start = Chart.First;
            var last = points[points.Count - 1];
            var first = points[0];
            long change = last.Value - first.Value, since = last.Value - points[start].Value;
            double days = (last.Time - first.Time).TotalDays, perWeek = days >= 1 ? change / (days / 7) : 0;
            bool history = points.Count > 1;
            ShowFree(perWeek, points.Count);
            _since.Visibility = _month.Visibility = _week.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
            if (!history) return;

            // (the time chosen for the chart)
            var span = last.Time - points[start].Time;
            int scans = points.Count - 1 - start;
            _since.Caption = string.Format(Words.Get("Since {0}"), Format.ShortDay(points[start].Time));
            ShowChange(_since, since, scans == 1 ? string.Format(Words.Get("over {0}, 1 earlier scan"), Span(span)) : string.Format(Words.Get("over {0}, {1} earlier scans"), Span(span), scans.ToString("N0")));
            _since.Picture.Course(points.Skip(start).Select(p => (double)p.Value).ToArray(), InkOf(since));

            int monthAgo = ScanFrom(30);
            if (monthAgo < 0) _month.Visibility = Visibility.Collapsed;   // (nothing is known of then)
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

        /// <summary>When a drive is full; null where that is years away, or it does not grow.</summary>
        internal static string FullIn(double weeks) => weeks > 104 ? null :
            weeks < 1.5 ? Words.Get("at this pace full in a week") : string.Format(Words.Get("at this pace full in {0} weeks"), Math.Round(weeks).ToString("N0"));

        /// <param name="perWeek">What the size grows by in a week.</param>
        /// <param name="scans">How many it is known from.</param>
        void ShowFree(double perWeek, int scans)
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
            double weeks = perWeek > 0 ? free / perWeek : double.PositiveInfinity;
            string of = string.Format(Words.Get("of {0}"), Format.Bytes(total));
            _free.Caption = Words.Get("Free now");
            _free.Show(Format.Bytes(free), FullIn(weeks) ?? of, tip: of);
            _free.Picture.Room(1 - free / (double)total);
            Chart.Room = _useDriveSpace ? total : 0;
            // (the same guess on the chart, once it is one from more than two scans)
            if (_useDriveSpace && scans > 2 && free > 0 && weeks <= 104)
                Chart.Ahead = new TideChart.Outlook
                {
                    Full = total, When = _tree.ScannedAt.AddDays(weeks * 7),
                    Pace = weeks < 1.5 ? Words.Get("a week at this pace") : string.Format(Words.Get("{0} weeks at this pace"), Math.Round(weeks).ToString("N0")),
                };
        }

        static Brush InkOf(long change) => Theme.Live(change > 0 ? "DangerText" : change < 0 ? "Success" : "Text2");

        static void ShowChange(Figure figure, long change, string note) =>
            figure.Show(Format.SignedBytes(change), note, change > 0 ? "DangerText" : change < 0 ? "Success" : "Text");

        /// <summary>What was added in each week of the history, at most the last twelve.</summary>
        static double[] GrowthByWeek(IReadOnlyList<TideChart.Pt> points)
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

        /// <summary>The day of a scan, and the time where the day does not tell it from the other one compared or from another of that day, or is today.</summary>
        string DateOf(DateTime scan, DateTime other) => ScanCalendar.DateText(scan) +
            (scan.Date == other.Date || scan.Date == DateTime.Today || Chart.Points.Count(point => point.Time.Date == scan.Date) > 1 ? ", " + Format.Clock(scan, seconds: Math.Abs((scan - other).TotalMinutes) < 1) : "");

        static string EndpointTime(DateTime taken) => ScanCalendar.DateText(taken) + ", " + Format.Clock(taken, seconds: true);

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
