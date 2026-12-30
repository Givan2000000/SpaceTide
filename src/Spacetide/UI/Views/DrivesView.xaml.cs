using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>One line of the list: a drive, or under it one of its volumes.  Both are chosen as one.</summary>
    public sealed class DriveRow : FixedRow
    {
        const double Reach = 0.59;   // of the row's width, for a full volume

        readonly VolumeInfo _volume;

        internal DriveRow(DriveHealth drive, VolumeInfo volume, int place) => (Drive, _volume, Place) = (drive, volume, place);

        internal DriveHealth Drive { get; }
        internal int Place { get; }
        public bool IsDrive => _volume == null;

        internal static string NameOf(DriveHealth drive) => drive.Model.Length > 0 ? drive.Model : string.Format(Words.Get("Drive {0}"), drive.NumberText);

        public Visibility HeadVisibility => IsDrive ? Visibility.Visible : Visibility.Collapsed;
        public Thickness Indent => new Thickness(IsDrive ? 0 : 38, 0, 0, 0);
        public FontWeight Weight => IsDrive ? FontWeights.SemiBold : FontWeights.Normal;
        public string Name => IsDrive ? NameOf(Drive) : _volume.DisplayNameIn(Words.Get);
        public override string ToString() => Name;
        public string Tip => IsDrive ? DrivesView.About(Drive) : null;
        bool Known => _volume?.TotalBytes > 0;
        public string UsedText => Known ? Format.Bytes(_volume.TotalBytes - _volume.FreeBytes) : "";
        public string OfText => Known ? string.Format(Words.Get("of {0}"), Format.Bytes(_volume.TotalBytes)) : "";
        public string FreeText => Known ? Format.Bytes(_volume.FreeBytes) : "";
        public string HeatText => IsDrive && Drive.TempC is int heat ? heat + " °C" : "";
        // by name: a chosen row has inks of its own for them
        public string HeatInk => DrivesView.HeatInk(Drive) ?? "Text";
        public string HeatTip => IsDrive ? DrivesView.HeatTip(Drive) : null;
        public Visibility WakeVisibility => IsDrive && Drive.Asleep ? Visibility.Visible : Visibility.Collapsed;
        public SignMark Mark => DrivesView.SignOf(Drive);
        public string HealthInk => DrivesView.InkOf(Drive);
        public string HealthText => IsDrive ? Words.Get(Drive.VerdictText) : "";
        public string HealthTip => DrivesView.WhyOf(Drive);
        public double BarShare => IsDrive ? 1 : Known ? Reach * (_volume.TotalBytes - _volume.FreeBytes) / _volume.TotalBytes : 0;
        public double BarWithin => 0;
        public Brush BarInk => IsDrive ? V.Res("Elevated") : ShareBars.BehindRows ? ShareBars.Row(0, FileCategory.Folder) : null;
    }

    /// <summary>
    /// Drive health: the drives with their volumes and what would help them, and beside them everything the chosen one reports
    /// about itself, with a speed test.  Read when the page is first opened, in the background (DriveReader); a hard disk at rest
    /// is left resting.
    /// </summary>
    public sealed partial class DrivesView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable
#if TESTS
        , IRenderPrep   // (the developer copy's check of the page's own speed test)
#endif
    {
        const string SplitChoice = "drives.parts";   // beside the widths of the columns: the height of the list, and whether the suggestions are closed

        readonly MainWindow _main;
        readonly GridColumns _columns, _smartColumns;
        readonly HeaderSort _sort, _smartSort;
        LazyRows<DriveRow> _rows = new LazyRows<DriveRow>(0, null, null);
        List<DriveHealth> _drives;
        List<SpeedResult> _history = new List<SpeedResult>();
        HashSet<string> _volumeRoots;   // the drives chosen in the row under the title; null: all of them
        DriveHealth _chosen, _picked;   // the drive shown and the one picked last (a filter can hide it for a while)
        bool? _windowsSendsTrim;
        bool _reading, _filling, _drivesChanged, _helpClosed;
        double _listHeight;             // as dragged; 0: as high as its rows
        int _trackingRevision, _format;
        bool _useJournal;

#if TESTS   // the developer copy only: screenshots show made-up drives, never this PC's
        internal static List<DriveHealth> Fake;
        internal static List<SpeedResult> FakeTests;
        internal static List<HealthRecord.Entry> FakeRecord;
        public bool IsReady => _drives != null && !_reading;
#endif

        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar
        {
            Start = new PlacePick(Locations), Top = Top,
        };

        public DrivesView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            Search.Answers = NameSearch.RowFacts.Text;
            Search.LeadsTo(List);
            DriveLabel.Follow(this, DriveRenamed);
            Panes.SideUseful = false;   // until the first drive was read
            foreach (var figure in new[] { _heat, _life, _damaged, _hours, _written, _link }) Figures.Children.Add(figure);
            _smartColumns = new GridColumns(Smart, "smart")
                .Add(IdColumn, "id", min: 44, max: 60, texts: () => _smartRows.Select(row => row.Id.ToString()))
                .Add(NameColumn, "name", min: 130, max: 300, texts: () => _smartRows.Select(row => row.Name))
                .Add(CurrentColumn, "current", min: 56, max: 110, texts: () => _smartRows.Select(row => row.Current.ToString()))
                .Add(WorstColumn, "worst", min: 56, max: 110, texts: () => _smartRows.Select(row => row.Worst.ToString()))
                .Add(LimitColumn, "limit", min: 56, max: 110, texts: () => _smartRows.Select(row => row.LimitText))
                .Add(RawColumn, "raw", min: 76, max: 150, texts: () => _smartRows.Select(row => row.RawText), semiBold: true)
                .Add(HexColumn, "hex", min: 76, max: 170, texts: () => _smartRows.Select(row => row.HexText))
                .Fill(NameColumn).GiveWay(HexColumn, WorstColumn, LimitColumn).LeaveEmpty(LimitColumn);
            ButtonMenu.Under(SmartColumnsButton, _smartColumns.Menu);
            CacheSign.Symbol = ItemSymbol.Sign("IcInfo", "Text2");
            ButtonMenu.Under(SpeedView, () =>
            {
                var menu = new ContextMenu();
                FillSpeedView(new PageMenu(menu.Items));
                return menu;
            });
            _smartSort = new HeaderSort(Smart, (key, descending) => ShowSmart())
                .Column(IdColumn, "id", descendingFirst: false)
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(CurrentColumn, "current", descendingFirst: false)
                .Column(WorstColumn, "worst", descendingFirst: false)
                .Column(LimitColumn, "limit", descendingFirst: true)
                .Column(RawColumn, "raw", descendingFirst: true)
                .Column(HexColumn, "raw", descendingFirst: true);
            _smartSort.Set("id", false);
            _smartColumns.Choose(_smartSort, NameColumn, column => column != HexColumn);
            IEnumerable<string> Texts(Func<DriveRow, string> text) => Enumerable.Range(0, _rows.Count).Select(i => text(_rows[i]));
            _columns = new GridColumns(List, "drives")
                .Add(DriveColumn, "drive", min: 190, max: 320, texts: () => Texts(row => row.Name), semiBold: true, pad: 22 + 26)
                .Add(UsedColumn, "used", min: 100, max: 190, texts: () => Texts(row => row.UsedText + " " + row.OfText), semiBold: true)
                .Add(FreeColumn, "free", min: 70, max: 130, texts: () => Texts(row => row.FreeText))
                .Add(HeatColumn, "heat", min: 60, max: 160, texts: () => Texts(row => row.Drive.Asleep ? Words.Get("Wake drive") : row.HeatText), semiBold: true,
                    extraPad: () => Texts(row => row.Drive.Asleep ? "" : null).Any(text => text != null) ? 6 : 0)   // (what the button has round its words)
                .Add(HealthColumn, "health", min: 96, max: 200, texts: () => Texts(row => row.HealthText), semiBold: true, pad: 12 + 20)
                .Fill(DriveColumn).GiveWay(FreeColumn, UsedColumn, HeatColumn);
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => ShowList())
                .Column(DriveColumn, "drive", descendingFirst: false)
                .Column(UsedColumn, "used", descendingFirst: true)
                .Column(FreeColumn, "free", descendingFirst: true)
                .Column(HeatColumn, "heat", descendingFirst: true)
                .Column(HealthColumn, "health", descendingFirst: true);
            _columns.Choose(_sort, HealthColumn, column => column != FreeColumn);
            Frame.Attach(List);
            Over.Attach(List);
            var saved = ColumnFit.Load(SplitChoice);
            _helpClosed = saved.ContainsKey("closed");
            saved.TryGetValue("height", out _listHeight);
            MainWindow.OnResetLayouts(this, () => { _listHeight = 0; _helpClosed = false; PlaceHelp(); });
            ShowDrives(null);
            PlaceHelp();
        }

        public void Activated()
        {
            _columns.ApplyChoice();
            if (_reading || _test != null) return;
            if (_drives == null || _drivesChanged || _trackingRevision != TrackingSetup.Revision) Read();
            else if (_useJournal != Settings.Current.JournalRefresh || _format != Format.SizeFormatKey) Build();
        }

        /// <summary>The page is let go of (the window went to the notification area): a speed test stops, and its
        /// file is removed.</summary>
        public void Detach()
        {
            _test?.Cancel();
            _columns.Detach();
            _smartColumns.Detach();
        }

        void DriveRenamed(string root, string label)
        {
            if (_drives == null) return;
            foreach (var volume in _drives.SelectMany(drive => drive.Volumes))
                if (string.Equals(volume.Info.Root, root, StringComparison.OrdinalIgnoreCase)) volume.Info.Label = label;
            Build();
        }

        internal void DrivesChanged()
        {
            _drivesChanged = true;
            if (IsVisible && !_reading && _test == null) Read();
        }

        // ------------------------------------------------------------------ reading the drives

        public bool CanRefresh => !_reading && _test == null;
        public string RefreshTip => Words.Get("Refresh health, temperature and free space for each drive") + " (F5)";
        public void Refresh() => Read();

        async void Read()
        {
            if (_reading) return;
            using var loading = Loading.Begin(this, Words.Get("Reading drive health"), report: false);
            using var stop = new System.Threading.CancellationTokenSource();
            var pause = new WorkPause();
            using var turn = _main.ScheduleWork("drives", Words.Get("Read drive health"), stop.Token, "health");
            void Report() => _main.ShowToolActivity(this, "drives", Words.Get("Reading drive health"), stop.Cancel, stop.IsCancellationRequested, operation: "health",
                pause: pause);
            using var stopping = stop.Token.Register(Report);
            _reading = true;
            _drivesChanged = false;
            _trackingRevision = TrackingSetup.Revision;
            _main.UpdateNavigation();
            ShowSpeed();   // (no test while they are read)
            Tell(turn.Waiting ? Words.Get("Drive health check queued") : Words.Get("Reading the drives…"));
            List<DriveHealth> found;
            List<SpeedResult> history;
            List<HealthRecord.Entry> record = null;
            using var historyRun = new ScanHistory.BackgroundRun("Read drive health", "This PC");
            try
            {
                if (!await turn.Ready) throw new OperationCanceledException();
                Report();
                Tell(Words.Get("Reading the drives…"));
#if TESTS
                if (Fake != null) (found, history, record, _windowsSendsTrim) = (Fake, FakeTests ?? new List<SpeedResult>(), FakeRecord, true);
                else
#endif
                (found, history, record, _windowsSendsTrim) = await Task.Run(() => WorkPause.Run(pause, () =>
                {
                    var read = DriveReader.ReadAll(token: stop.Token, early: (some, slow) =>
                    {
                        var (tests, trim) = (SpeedHistory.Load(), TrimStatus.WindowsSendsTrim());
                        Dispatcher.BeginInvoke(new Action(() => ShowEarly(some, slow, tests, trim)));
                    });
                    return (read, SpeedHistory.Load(), HealthRecord.Note(read, DateTime.Now), TrimStatus.WindowsSendsTrim());
                }));
            }
            catch (OperationCanceledException)
            {
                await historyRun.FinishAsync("Stopped", "Drive health read stopped.");
                _reading = false;
                _main.UpdateNavigation();
                if (_drives != null) Build();   // (what answered stays, and its speed can be tested now)
                Tell(Words.Get("Drive health read stopped."));
                return;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                await historyRun.FinishAsync("Failed", ex.Message);
                App.WriteCrash("drive health", ex);
                found = new List<DriveHealth>();
                history = new List<SpeedResult>();
            }
            finally { _main.ShowToolActivity(this, "drives", null, operation: "health"); }
            await historyRun.FinishAsync("Completed", $"{found.Count:N0} drives");
            _drives = found;
            _history = history;
            _record = record;
            ReadAt.Text = Words.Alone(string.Format(Words.Get("read at {0}"), Format.Clock(DateTime.Now)));
            _reading = false;
            _main.UpdateNavigation();
            Build();
            ReadChecks(found);
            if (_trackingRevision != TrackingSetup.Revision || _drivesChanged && IsVisible) _ = Dispatcher.BeginInvoke(new Action(Read));
        }

        List<HealthRecord.Entry> _record;   // what the drives counted before

        /// <summary>Windows' reports about checking the volumes, once the page shows all else: small files, and none of a disk that rests.</summary>
        async void ReadChecks(IEnumerable<DriveHealth> drives)
        {
            if (!Elevation.IsAdministrator) return;
            var volumes = drives.Where(d => !d.Asleep && !d.Silent).SelectMany(d => d.Volumes).Where(v => v.Checks == null && v.Info.IsReady && v.Info.IsNtfs).ToList();
            if (volumes.Count == 0) return;
            await Task.Run(() => { foreach (var volume in volumes) volume.Checks = VolumeCheck.Read(volume.Info.Root); });
            if (Chosen is DriveHealth shown && shown.Volumes.Any(v => v.Checks?.Count > 0 && volumes.Contains(v))) ShowReadings();
        }

        // The first time, one drive that takes long does not keep the others from the page.
        void ShowEarly(List<DriveHealth> drives, List<DriveHealth> slow, List<SpeedResult> tests, bool? trim)
        {
            if (!_reading || _drives != null) return;
            (_drives, _history, _windowsSendsTrim) = (drives, tests, trim);
            Build();
            Tell(string.Format(Words.Get("Waiting for {0} to answer"), string.Join(", ", slow.Select(DriveRow.NameOf))));
        }

        /// <summary>What the page does, in the place of the figures it has not read yet; over a list it says so beside it.</summary>
        void Tell(string text)
        {
            if (_drives == null) Summary.Text = text;
            else ReadAt.Text = text;
        }

        async void Wake(DriveHealth drive)
        {
            using var loading = Loading.Begin(this, Words.Get("Waking the drive"));
            WakeBtn.IsEnabled = false;
            var fresh = await Task.Run(() => DriveReader.ReadOne(drive, wake: true));
            WakeBtn.IsEnabled = true;
            int at = _drives.IndexOf(drive);
            if (at < 0) return;
            _drives[at] = fresh;
            Build();
            ReadChecks(new[] { fresh });
        }

        void Wake_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is DriveRow row) Wake(row.Drive);
        }

        void WakeChosen_Click(object sender, RoutedEventArgs e)
        {
            if (Chosen is DriveHealth drive) Wake(drive);
        }

        // ------------------------------------------------------------------ which drives

        async void ChooseDrives_Click(object sender, RoutedEventArgs e)
        {
            string target = await ScanSetDialog.AskAsync(Window.GetWindow(this), Locations.Target, LocationUse.Drives);
            if (target != null) ShowDrives(target);
        }

        /// <summary>Lists the drives these locations are on; null: every drive of this PC.</summary>
        internal void ShowDrives(string target)
        {
            if (!string.IsNullOrEmpty(target))
                target = ScanSet.Canonical(Array.ConvertAll(ScanSet.Parts(target), p => VolumeInfo.GetVolumeRoot(Safety.RealPath(p) ?? p)));
            Locations.SetTarget(target);
            if (string.IsNullOrEmpty(target)) Locations.SetSummary(Words.Get("This PC"), Words.Get("Choose which drives are listed"));
            _volumeRoots = string.IsNullOrEmpty(target) ? null : new HashSet<string>(ScanSet.Parts(target), StringComparer.OrdinalIgnoreCase);
            if (_drives != null) Build();
        }

        List<DriveHealth> Shown()
        {
            var filter = Search.ReadQuery();
            return _drives.Where(d => (_volumeRoots == null || d.Volumes.Any(v => _volumeRoots.Contains(v.Info.Root))) && Meets(filter, d)).ToList();
        }

        internal DriveHealth Chosen => _chosen;

        // The history key can be shared by identical drives with no serial number. Keep the actual row until
        // a refresh replaces it. A volume can identify its drive even when Windows gives it a new disk number.
        DriveHealth AfterRefresh(DriveHealth old)
        {
            if (old == null || _drives.Contains(old)) return old;
            DriveHealth path = null, match = null;
            foreach (var drive in _drives)
            {
                if (drive.Model != old.Model || drive.Serial != old.Serial) continue;
                foreach (var volume in drive.Volumes)
                    if (!string.IsNullOrEmpty(volume.VolumeName) && old.Volumes.Exists(v =>
                        string.Equals(v.VolumeName, volume.VolumeName, StringComparison.OrdinalIgnoreCase))) return drive;
                if (drive.DevicePath != null && string.Equals(drive.DevicePath, old.DevicePath, StringComparison.OrdinalIgnoreCase)) path = drive;
                if (drive.Number >= 0 && drive.Number == old.Number || match == null && !string.IsNullOrEmpty(drive.Serial)) match = drive;
            }
            return path ?? match;
        }

        void Build()
        {
            ShowDrives();
            ShowDetails();
        }

        void ShowDrives()
        {
            _useJournal = Settings.Current.JournalRefresh;
            _format = Format.SizeFormatKey;
            var shown = Shown();
            // opens on the drive that needs a look first; after that the one chosen stays, also when all are read again
            _picked = AfterRefresh(_picked) ?? _picked;
            _chosen = shown.Contains(_picked) ? _picked : AfterRefresh(_chosen);
            string typed = Search.Text.Trim();
            if (!shown.Contains(_chosen) && (shown.Count > 0 || typed.Length == 0)) _chosen = shown.OrderByDescending(d => d.Concern).FirstOrDefault();
            NoDrive.Visibility = shown.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            if (shown.Count == 0)
                NoDrive.Content = _drives.Count > 0 && typed.Length > 0 ? V.Nothing("IcFilter", Words.Get(NoMatches.Title), Words.Get(Search.PatternProblem ?? NoMatches.Help))
                    : V.Nothing("IcDrive", Words.Get(_drives.Count == 0 ? "Windows did not report any readable drives." : "No physical drive matches the selected locations."));
            Summary.Text = ToolList.Count(shown.Count, "drive", "drives");
            ActiveFilters.Say(shown.Count, _drives.Count, Search.PatternNotice, "{0} of {1} drives shown");
            ActiveFilters.Show(() =>
            {
                Search.Clear();
                ShowDrives(null);
            }, (_volumeRoots == null ? null : LocationButton.Label(Locations.Target), () => ShowDrives(null), null),
                (typed.Length == 0 ? null : ActiveFilterBar.Typed(typed), Search.Clear, null));
            ShowList();
            ShowHelp(shown);
            ShowRoom(shown);
        }

        // ------------------------------------------------------------------ the list

        IEnumerable<DriveHealth> Sorted(List<DriveHealth> drives)
        {
            IEnumerable<DriveHealth> By<T>(Func<DriveHealth, T> key, IComparer<T> order = null) =>
                _sort.Descending ? drives.OrderByDescending(key, order) : drives.OrderBy(key, order);
            switch (_sort.Key)
            {
                case "drive": return By(DriveRow.NameOf, StringComparer.CurrentCultureIgnoreCase);
                case "used": return By(d => d.Volumes.Sum(v => v.Info.TotalBytes - v.Info.FreeBytes));
                case "free": return By(d => d.Volumes.Sum(v => v.Info.FreeBytes));
                case "heat": return By(d => d.TempC ?? int.MinValue);
                case "health": return By(d => d.Concern);
                default: return drives;   // as Windows counts them
            }
        }

        void ShowList()
        {
            if (_drives == null) return;
            var lines = new List<(DriveHealth Drive, VolumeInfo Volume)>();
            foreach (var drive in Sorted(Shown()))
            {
                lines.Add((drive, null));
                foreach (var volume in drive.Volumes) lines.Add((drive, volume.Info));
            }
            _filling = true;
            _rows = new LazyRows<DriveRow>(lines.Count, i => new DriveRow(lines[i].Drive, lines[i].Volume, i), row => row.Place);
            List.ItemsSource = _rows;
            _filling = false;
            _columns.ContentChanged();
            ShowChosen();
        }

        /// <summary>The whole box of the chosen drive is lit: its line, and its volumes under it.</summary>
        void ShowChosen()
        {
            int first = -1;
            for (int i = 0; i < _rows.Count && first < 0; i++)
                if (_rows[i].IsDrive && _rows[i].Drive == _chosen) first = i;
            _filling = true;
            List.SelectedIndex = first;
            _filling = false;
            int last = LastOf(first);
            Frame.Around(last > first ? first : -1, last);
            Over.Around(-1, -1);
        }

        /// <summary>The last volume of the drive in this row.</summary>
        int LastOf(int first)
        {
            while (first >= 0 && first + 1 < _rows.Count && !_rows[first + 1].IsDrive) first++;
            return first;
        }

        /// <summary>The pointer over a drive or one of its volumes: all of the drive is what a click chooses.</summary>
        void List_MouseMove(object sender, MouseEventArgs e)
        {
            Point((e.OriginalSource as DependencyObject) is { } over && ItemsControl.ContainerFromElement(List, over) is ListViewItem row ? List.ItemContainerGenerator.IndexFromContainer(row) : -1);
        }

        void Point(int at)
        {
            while (at > 0 && !_rows[at].IsDrive) at--;
            Over.Around(at, LastOf(at));
        }

        void List_MouseLeave(object sender, MouseEventArgs e) => Over.Around(-1, -1);

        void Choose(DriveHealth drive)
        {
            if (drive == null) return;
            bool other = drive != _chosen;
            _chosen = _picked = drive;
            ShowChosen();
            if (other) ShowDetails();
        }

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_filling && List.SelectedItem is DriveRow row) Choose(row.Drive);
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            int step = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0;
            if (step == 0 || Keyboard.Modifiers != 0) return;
            // from drive to drive: a volume is not chosen by itself
            int at = List.SelectedIndex + step;
            while (at >= 0 && at < _rows.Count && !_rows[at].IsDrive) at += step;
            e.Handled = true;
            if (at < 0 || at >= _rows.Count) return;
            Choose(_rows[at].Drive);
            List.ScrollIntoView(_rows[at]);
            (List.ItemContainerGenerator.ContainerFromIndex(at) as ListViewItem)?.Focus();
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (e?.Handled == true) return;   // (the columns' own, over the headers)
            var drive = Chosen;
            if (drive == null)
            {
                e.Handled = true;
                return;
            }
            var items = List.ContextMenu.Items;
            items.Clear();
            var menu = new PageMenu(items);
            foreach (var volume in drive.Volumes)
            {
                string root = volume.Info.Root;
                menu.Add(string.Format(Words.Get("Open {0} in File Explorer"), root), () => Actions.OpenFolder(root), "IcFolderOpen");
            }
            menu.Line();
            if (drive.Asleep) menu.Add(Words.Get("Wake drive"), () => Wake(drive), "IcPulse");
            AddDriveCommands(menu, drive);
            if (drive.Volumes.Count != 1) return;
            string only = drive.Volumes[0].Info.Root;
            menu.Line();
            DriveNameDialog.AddItem(menu, _main, only);
            Pins.AddTo(menu, _main, only);
            menu.Add(Words.Get("Properties"), () => Actions.ShowProperties(only), "IcInfo");
        }

        void AddDriveCommands(PageMenu menu, DriveHealth drive)
        {
            menu.Add(Words.Get("Test speed…"), () => AskSpeed(drive), "IcSpeed", enabled: CanTest(drive), tip: WhyNoTest(drive));
            menu.Add(Words.Get("Copy readings"), CopyReadings, "IcCopy", tip: Words.Get("Copy these readings as text, to share them. The serial number is left out."));
        }

        // ------------------------------------------------------------------ how a drive's state is said

        internal static string About(DriveHealth d)
        {
            var parts = new List<string> { d.KindText(Words.Get) };
            if (d.Bytes > 0) parts.Add(DriveHealth.MakerBytes(d.Bytes));
            parts.AddRange(d.Volumes.Select(v => v.Info.DisplayNameIn(Words.Get)));
            return string.Join(", ", parts);
        }

        internal static SignMark SignOf(DriveHealth d) => d.Verdict switch
        {
            HealthVerdict.Good => d.Hot ? SignMark.Dot : SignMark.Full,
            HealthVerdict.Watch => SignMark.Dot,
            HealthVerdict.Bad => SignMark.Alarm,
            _ => SignMark.Empty,
        };

        internal static string InkOf(DriveHealth d) => d.Verdict switch
        {
            HealthVerdict.Good => d.Hot ? "Warning" : "Success",
            HealthVerdict.Watch => "Warning",
            HealthVerdict.Bad => "DangerText",
            _ => "Text2",
        };

        /// <summary>Every reason for the verdict, in whole sentences.</summary>
        internal static string WhyOf(DriveHealth d) =>
            d.Reasons.Count > 0 ? d.ReasonTextIn(Words.Get)
            : d.Asleep ? Words.Get("Wake this drive to read its health. This can take a few seconds.")
            : d.Verdict == HealthVerdict.Good ? d.Hot ? DriveAdvice.Heat(d, Words.Get) : Words.Get("The drive reports no health issues.")
            : d.NeedsAdministrator ? Words.Get("As administrator, SpaceTide may be able to read this drive’s health.")
            : Words.Get("Health readings are unavailable. This is common for USB drives, memory cards and drives connected through RAID.");

        /// <summary>The colour of a temperature that is too high; null: it is fine.</summary>
        internal static string HeatInk(DriveHealth d) =>
            d.TempC is int heat ? d.TempCritC is int critical && heat >= critical ? "DangerText" : heat >= d.WarnAt ? "Warning" : null : null;

        internal static string HeatTip(DriveHealth d) => d.TempC == null ? null : d.TempCritC is int critical
            ? string.Format(Words.Get("Warning at {0} °C, critical at {1} °C. Above that, the drive slows down to cool off."), d.WarnAt, critical)
            : string.Format(Words.Get("Warning at {0} °C. Above that, the drive slows down to cool off."), d.WarnAt);

        // ------------------------------------------------------------------ what would help

        /// <summary>The advice for every drive listed, the most urgent first, each with the drive it is about in front.</summary>
        void ShowHelp(List<DriveHealth> shown)
        {
            var all = new List<(AdviceLevel Level, DriveHealth Drive, string Text, char Letter, string Link, string Icon, Action Act)>();
            foreach (var drive in shown)
            {
                var tests = SpeedHistory.Of(drive.Key, _history).Where(test => test.SeqRead > 0).ToList();
                foreach (var a in DriveAdvice.For(drive, tests.FirstOrDefault(), tests.Skip(1).FirstOrDefault(), _windowsSendsTrim, Words.Get))
                    all.Add((a.Level, drive, a.Text, a.Letter, ActionName(a.Action), Leaves(a.Action) ? "IcOpenExternal" : "IcArrowRight", () => Act(a.Action)));
                if (drive.Asleep) all.Add((AdviceLevel.Tip, drive, WhyOf(drive), '\0', Words.Get("Wake drive"), "IcPulse", () => Wake(drive)));
                else if (drive.NeedsAdministrator) all.Add((AdviceLevel.Tip, drive, WhyOf(drive), '\0', Words.Get("Restart as administrator…"), "IcShield", _main.RestartAsAdmin));
                else if (!drive.HasHealth) all.Add((drive.Silent ? AdviceLevel.Watch : AdviceLevel.Tip, drive, WhyOf(drive), '\0', null, null, null));
            }
            HelpRows.Children.Clear();
            foreach (var a in all.OrderByDescending(a => a.Level).ThenByDescending(a => a.Drive.Concern))
                HelpRows.Children.Add(Suggestion(a.Level, shown.Count == 1 || a.Letter != 0 ? null : LettersOf(a.Drive), a.Text, a.Link, a.Icon, a.Act));
            if (all.Count == 0 && shown.Count > 0) HelpRows.Children.Add(Suggestion(null, null, Words.Get("No health issues reported."), null, null, null));
            PlaceHelp();
        }

        /// <summary>"D:, P:", or "Drive 3" where it has no letter.</summary>
        static string LettersOf(DriveHealth d)
        {
            var letters = d.Volumes.Where(v => v.Info.Letter != 0).Select(v => v.Info.Letter + ":").ToList();
            return letters.Count == 0 ? string.Format(Words.Get("Drive {0}"), d.NumberText) : string.Join(", ", letters);
        }

        static string ActionName(AdviceAction action) => action switch
        {
            AdviceAction.Backup => Words.Get("Open Windows Backup"),
            AdviceAction.Cleanup => Words.Get("Free up space"),
            AdviceAction.LargestFiles => Words.Get("Largest files"),
            AdviceAction.Optimize => Words.Get("Optimize Drives"),
            AdviceAction.DeviceManager => Words.Get("Device Manager"),
            _ => null,
        };

        static bool Leaves(AdviceAction action) => action is AdviceAction.Backup or AdviceAction.Optimize or AdviceAction.DeviceManager;

        FrameworkElement Suggestion(AdviceLevel? level, string who, string text, string link, string icon, Action act)
        {
            var sign = V.Icon(level == null ? "IcCheck" : level == AdviceLevel.Tip ? "IcInfo" : "IcAlert", 13,
                V.Res(level switch { AdviceLevel.Urgent => "DangerText", AdviceLevel.Watch => "Warning", null => "Success", _ => "Text2" }));
            sign.VerticalAlignment = VerticalAlignment.Top;
            sign.Margin = V.Space(top: 3, right: 9);
            var words = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            if (who != null) words.Inlines.AddRange(new[] { new Run(who) { FontWeight = FontWeights.SemiBold, FlowDirection = FlowDirection.LeftToRight }, new Run("  ") });
            words.Inlines.AddRange(Reading.Runs(text));
            var body = new StackPanel { Children = { words } };
            if (link != null)
            {
                var button = V.Button(link, (s, e) => act(), "Chip", icon);
                button.HorizontalAlignment = HorizontalAlignment.Left;
                button.Margin = V.Space(top: 6);
                body.Children.Add(button);
            }
            return new DockPanel { Margin = V.Space(top: 5, bottom: 7), Children = { sign, body } };
        }

        void Act(AdviceAction action)
        {
            switch (action)
            {
                case AdviceAction.Backup: ShellOps.OpenWithShell("ms-settings:backup"); break;
                case AdviceAction.Cleanup: _main.ShowView("clean"); break;
                case AdviceAction.LargestFiles: _main.ShowView("files"); break;
                case AdviceAction.Optimize: OpenOptimizeDrives(); break;
                case AdviceAction.DeviceManager: ShellOps.OpenWithShell("devmgmt.msc"); break;
            }
        }

        void OpenOptimizeDrives()
        {
            string path = System.IO.Path.Combine(Environment.SystemDirectory, "dfrgui.exe");
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // UAC cancelled
            catch (System.ComponentModel.Win32Exception ex) { Dialogs.Error(_main, Words.Get("Couldn’t open Optimize Drives"), ex.Message); }
        }

        // the list is as high as its rows and the rest is the suggestions', until the line between them is dragged
        void PlaceHelp()
        {
            bool open = !_helpClosed && HelpRows.Children.Count > 0;
            Help.Visibility = HelpSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            double most = Math.Max(110, Parts.ActualHeight - 160);
            ListRow.MaxHeight = open && Parts.ActualHeight > 0 ? most : double.PositiveInfinity;
            ListRow.MinHeight = open ? 84 : 0;
            ListRow.Height = !open ? new GridLength(1, GridUnitType.Star) : _listHeight > 0 ? new GridLength(Math.Min(most, _listHeight)) : GridLength.Auto;
            HelpRow.Height = open ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            List.MaxHeight = open && _listHeight <= 0 && Parts.ActualHeight > 0 ? most : double.PositiveInfinity;
        }

        void Parts_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.HeightChanged) PlaceHelp();
        }

        void HelpSplitter_DragStarted(object sender, DragStartedEventArgs e) => List.MaxHeight = double.PositiveInfinity;

        void HelpSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _listHeight = ListBody.ActualHeight;
            KeepParts();
        }

        void HelpSplitter_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Up or Key.Down) HelpSplitter_DragCompleted(sender, null);
        }

        void HelpSplitter_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            _listHeight = 0;
            KeepParts();
        }

        void KeepParts()
        {
            var kept = new Dictionary<string, double>();
            if (_listHeight > 0) kept["height"] = _listHeight;
            if (_helpClosed) kept["closed"] = 100;
            ColumnFit.Save(SplitChoice, kept);
            PlaceHelp();
        }

        void ShowHelpPane(bool open)
        {
            _helpClosed = !open;
            KeepParts();
        }

        void CloseHelp_Click(object sender, RoutedEventArgs e) => ShowHelpPane(false);

        // ------------------------------------------------------------------ the strip under the list

        void ShowRoom(List<DriveHealth> shown)
        {
            var volumes = shown.SelectMany(d => d.Volumes).Where(v => v.Info.TotalBytes > 0).ToList();
            long free = volumes.Sum(v => v.Info.FreeBytes), total = volumes.Sum(v => v.Info.TotalBytes);
            if (volumes.Count == 0) Room.Say(null);
            else Room.Show(ItemSymbol.Sign("ItemDrive", "Text2"), string.Format(Words.Get("{0} free"), Format.Bytes(free)), string.Join(" ", volumes.Select(v => v.Info.Letter + ":")), ChosenCard.Used(total - free, total));
            var faster = shown.Where(d => !d.Asleep).SelectMany(d => d.Volumes).FirstOrDefault(v => TrackingSetup.Offered(v.Info, Settings.Current.JournalRefresh));
            FasterBtn.Visibility = faster == null ? Visibility.Collapsed : Visibility.Visible;
            FasterBtn.Content = faster == null ? null : string.Format(Words.Get("Enable faster rescans on {0}:…"), faster.Info.Letter);
            FasterBtn.DataContext = faster?.Info;
            FasterBtn.IsEnabled = _test == null;
        }

        void Faster_Click(object sender, RoutedEventArgs e) => EnableFaster((VolumeInfo)FasterBtn.DataContext);

        async void EnableFaster(VolumeInfo volume)
        {
            bool attempted = await TrackingSetup.Run(_main, this, volume, () => Panes.IsEnabled = false);
            if (!attempted) return;
            Panes.IsEnabled = true;
            Read();
        }

        // ------------------------------------------------------------------ the menus View and More

        public void FillMenu(PageMenu menu)
        {
            menu.Add(Words.Get("What would help"), () => ShowHelpPane(_helpClosed), on: !_helpClosed);
            Panes.Offer(menu, Words.Get("Everything the chosen drive reports, beside the list"));
            menu.Line();
            menu.Add(Words.Get("Refresh readings"), Read, "IcRefresh", keys: "F5", tip: Words.Get("Refresh health, temperature and free space for each drive"), enabled: CanRefresh);
            if (Chosen is DriveHealth drive) AddDriveCommands(menu, drive);
            menu.Line();
            menu.Add(Words.Get("Open Optimize Drives"), OpenOptimizeDrives, "IcOpenExternal", tip: Words.Get("Choose a drive in Windows to optimize it or change its schedule."));
            foreach (var volume in _drives == null ? Enumerable.Empty<DriveVolume>() : Shown().Where(d => !d.Asleep).SelectMany(d => d.Volumes))
                if (TrackingSetup.Offered(volume.Info, Settings.Current.JournalRefresh))
                    menu.Add(string.Format(Words.Get("Enable faster rescans on {0}:…"), volume.Info.Letter), () => EnableFaster(volume.Info), "IcSpeed", enabled: _test == null,
                        tip: Words.Get("After one full scan, SpaceTide only looks at what changed."));
        }
    }
}
