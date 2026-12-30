using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The Action log and the Scan history: everything recorded, on one list with the days as headings, how much was done on each
    /// day over it and what is known of the chosen one beside it.  What is listed comes from a <see cref="LogSource"/>.
    /// </summary>
    public partial class LogView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable
    {
        /// <summary>So many of the newest are read before anything is shown; the others follow while these can be read.</summary>
        const int First = 200;
        static readonly long[] LeastSizes = { 100L << 20, 1L << 30, 10L << 30 };

        readonly MainWindow _main;
        readonly LogSource _source;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly TypingPace _pace;
        List<LogEntry> _all = new List<LogEntry>();   // the newest first
        List<LogEntry> _shown = new List<LogEntry>();
        LazyRows<LogRow> _rows;
        (DateTime From, DateTime Through)? _range;    // picked in the chart
        CancellationTokenSource _reading, _filtering;
        (int, FileDateStyle)? _style;
        bool _ready, _complete;

        const string NoKind = "Muted";   // the color of a run whose record is missing

        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Start = Logs, Top = Top };

        internal LogView(MainWindow main, LogSource source)
        {
            (_main, _source) = (main, source);
            _pace = new TypingPace(250, () => Filter());
            InitializeComponent();
            Search.Answers = source.Answers;
            Search.LeadsTo(List, () => _pace.IsEnabled || _filtering != null, match: row => row is LogRow { IsDay: false });
            Panes.Key = source.Key;
            KindPicker.Caption = source.KindCaption;
            StatePicker.Caption = source.StateCaption;
            ActionColumn.Header = source.KindCaption;
            for (int i = 0; i < source.Kinds.Length; i++)
            {
                var choice = new CheckBox { Content = source.Kinds[i].Name, Tag = 1 << i };
                choice.Click += (s, e) => { AllKinds.IsChecked = CheckedKinds() == 0; Filter(); };
                KindPicker.Choices.Add(choice);
            }
            foreach (var (name, _) in source.States) StatePicker.Choices.Add(Choice(name, "state"));
            foreach (long size in LeastSizes) Sizes.Choices.Add(Choice(string.Format(Words.Get("Larger than {0}"), Format.Limit(size)), "size"));
            if (!source.Columns.Contains("size")) Filters.Filters.Remove(Sizes);
            if (source.States.Length == 0) Filters.Filters.Remove(StatePicker);
            if (source is NotificationSource)
            {
                Search.Tag = Words.Get("Filter");
                WhereColumn.Header = Words.Get("Page");
                ResultColumn.Header = Words.Get("Message");
                OpenFolder.Visibility = Visibility.Collapsed;
                Panes.Usual = 0.65;
            }
            else if (source.Key != "log") Search.Tag = Words.Get("Filter by name or path");   // (drives and folders)

            var here = ((GridView)List.View).Columns;
            foreach (var (column, key) in new[] { (SizeColumn, "size"), (UndoColumn, "undo"), (ResultColumn, "result"), (StatusColumn, "status"), (TookColumn, "took") })
                if (!source.Columns.Contains(key)) here.Remove(column);
            IEnumerable<string> Texts(Func<LogRow, string> text) => Enumerable.Range(0, Math.Min(150, _rows?.Count ?? 0)).Select(i => _rows[i]).Where(row => !row.IsDay).Select(text);
            _columns = new GridColumns(List, source.Key).Add(ActionColumn, "action", min: source is NotificationSource ? 108 : 220, max: 360, texts: () => Texts(r => r.Entry.Title + r.Entry.WhatBeside + r.Entry.NoteBeside), semiBold: true, pad: 22 + 26);
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => Filter()).Column(ActionColumn, "action", descendingFirst: false).Column(WhenColumn, "when", descendingFirst: true)
                .Column(WhereColumn, "where", descendingFirst: false);
            if (here.Contains(SizeColumn))
            {
                _columns.Add(SizeColumn, "size", min: 78, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true);
                _sort.Column(SizeColumn, "size", descendingFirst: true);
            }
            _columns.Add(WhenColumn, "when", min: 84, max: 190, texts: () => Texts(r => r.WhenText));
            if (here.Contains(TookColumn))
            {
                _columns.Add(TookColumn, "took", min: 70, max: 130, texts: () => Texts(r => r.TookText));
                _sort.Column(TookColumn, "took", descendingFirst: true);
            }
            _columns.Add(WhereColumn, "where", min: 120, max: 260, texts: here.Contains(ResultColumn) ? () => Texts(r => r.Entry.Where) : (Func<IEnumerable<string>>)null);
            if (here.Contains(ResultColumn))
            {
                _columns.Add(ResultColumn, "result", min: 140);
                _sort.Column(ResultColumn, "result", descendingFirst: false);
                if (here.Contains(StatusColumn))
                {
                    _columns.Add(StatusColumn, "status", min: 84, max: 150, texts: () => Texts(r => r.Entry.Status));
                    _sort.Column(StatusColumn, "status", descendingFirst: false);
                }
                _columns.Fill(ResultColumn, WhereColumn, ActionColumn).GiveWay(here.Contains(TookColumn) ? new[] { TookColumn, ResultColumn } : new[] { WhereColumn });
            }
            else
            {
                _columns.Add(UndoColumn, "undo", min: 70, max: 186, texts: () => Texts(r => r.Entry.Undo), pad: GridColumns.ButtonPad);
                _columns.Fill(WhereColumn, ActionColumn).GiveWay(TookColumn, UndoColumn);
            }
            _sort.Set("when", true);
            _columns.Choose(_sort, WhenColumn, column => true);
            PrepareDetails();

            Logs.Content = V.Segments("logs-" + source.Key, source.Key, key => { if (key != source.Key) main.ShowView(key); },
                Every.Select(log => (Words.Get(log.Name), log.Key)).ToArray());
            foreach (var (name, ink) in source.Kinds)
            {
                var part = new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(left: 14), VerticalAlignment = VerticalAlignment.Center };
                var color = new Border { Width = 9, Height = 9, Margin = V.Space(right: 6, top: 1), VerticalAlignment = VerticalAlignment.Center };
                color.SetResourceReference(Border.BackgroundProperty, ink);
                part.Children.Add(color);
                part.Children.Add(V.Text(name, brush: V.Res("Text2")));
                Legend.Children.Add(part);
            }
            Days.Asked += (from, through) =>
            {
                _range = (from, through);
                AnyTime.IsChecked = true;
                Filter();
            };
            Days.Visibility = ChartShown ? Visibility.Visible : Visibility.Collapsed;
            List.PicksChanged += () => { if (!_settingRows) ShowChosen(); };
            List.ContextMenuOpening += (s, e) =>
            {
                if (e.Handled) return;   // (a header's own menu)
                List.ContextMenu.Items.Clear();
                FillChosen(new PageMenu(List.ContextMenu.Items));
            };
            Panes.SideChanged += ShowDetails;
            _ready = true;
        }

        /// <summary>The logs, as the switch over them has them; and the words for one that is read.</summary>
        static readonly (string Key, string Name, string Again, string Reading)[] Every =
        {
            ("log", "Action log", "Read the log again", "Reading the action log"),
            ("scans", "Scan history", "Read the scan history again", "Reading scan history"),
            ("errors", "Error log", "Read the error log again", "Reading the error log"),
            ("notifications", "Notifications", "Refresh", "Loading"),
        };

        /// <summary>The way to the action log from a page about what changed.</summary>
        internal static Button Link(MainWindow main)
        {
            var link = V.Button(Words.Get("Action log"), (s, e) => main.ShowView("log"), "Chip", "IcHistory");
            return link;
        }

        RadioButton Choice(string text, string group)
        {
            var choice = new RadioButton { Content = text, GroupName = group };
            choice.Checked += Filter_Changed;
            return choice;
        }

        public void Activated()
        {
            // the switch between the logs shows the page it stands on, whatever was clicked before
            foreach (RadioButton log in ((StackPanel)((Border)Logs.Content).Child).Children) log.IsChecked = Equals(log.Content, Words.Get(This.Name));
            var style = Settings.Current.Written;
            if (_style != null && _style != style || _day != DateTime.Today) _all = new List<LogEntry>();   // (sizes and dates are written another way, or the days have other names)
            _style = style;
            Reload();
        }

        public void Detach()
        {
            _reading?.Cancel();
            _filtering?.Cancel();
            _columns.Detach();
            CloseItems();
        }

        // ------------------------------------------------------------------ reading

        (string Key, string Name, string Again, string Reading) This => Array.Find(Every, log => log.Key == _source.Key);

        string ReadAgain => Words.Get(This.Again);

        public bool CanRefresh => true;
        public string RefreshTip => ReadAgain + " (F5)";
        public void Refresh() => Reload();

        /// <summary>Reads the log again, and only the records that are new or have grown.</summary>
        internal async void Reload()
        {
            if (_source is NotificationSource)
            {
                Show(_source.List(), complete: true);
                return;
            }
            _reading?.Cancel();
            var reading = _reading = new CancellationTokenSource();
            var stop = reading.Token;
            using var loading = Loading.Begin(this, Words.Get(This.Reading), report: false, delayBar: true);
            var known = _all;
            try
            {
                var (all, before) = await Task.Run(() =>
                {
                    var read = new Dictionary<string, LogEntry>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in known) read[entry.Id] = entry;
                    var list = _source.List();
                    Read(list, 0, Math.Min(First, list.Count), read, stop);
                    return (list, read);
                });
                if (stop.IsCancellationRequested) return;
                bool rest = all.Count > First;
                if (rest && known.Count == 0) Show(all.GetRange(0, First), complete: false);
                if (rest) await Task.Run(() => Read(all, First, all.Count, before, stop));
                if (stop.IsCancellationRequested) return;
                if (_source is ActionSource)
                {
                    await Task.Run(() => AfterEmpty(all, stop));
                    if (stop.IsCancellationRequested) return;
                }
                if (!_complete || known.Count == 0 || !await Task.Run(() => Same(known, all))) Show(all, complete: true);
            }
            catch (OperationCanceledException) { }
            catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(error => error is OperationCanceledException)) { }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                if (stop.IsCancellationRequested) return;
                Show(new List<LogEntry>(), complete: true);
                (NothingTitle.Text, NothingText.Text) = (Words.Get("The log could not be read"), ex.Message);
            }
            finally { if (_reading == reading) _reading = null; }
        }

        void Read(List<LogEntry> entries, int from, int to, Dictionary<string, LogEntry> known, CancellationToken stop) =>
            Parallel.For(from, to, new ParallelOptions { CancellationToken = stop }, i =>
            {
                known.TryGetValue(entries[i].Id, out var before);
                _source.Read(entries[i], before, stop);
            });

        /// <summary>The log says what it said before: the list on show can stay.</summary>
        static bool Same(List<LogEntry> before, List<LogEntry> now) => before.Count == now.Count && !now.Where((entry, i) => !Same(before[i], entry)).Any();

        static bool Same(LogEntry a, LogEntry b) => a.Id == b.Id && a.When == b.When && a.Bytes == b.Bytes && a.Took == b.Took && a.Kinds == b.Kinds && a.Title == b.Title && a.What == b.What &&
            a.Note == b.Note && a.Where == b.Where && a.Result == b.Result && a.Status == b.Status && a.Undo == b.Undo;

        DateTime _day;   // on which the list was filled: its days are called after it

        void Show(List<LogEntry> all, bool complete)
        {
            (_all, _complete, _day) = (all, complete, DateTime.Today);
            Filter();
        }

        // ------------------------------------------------------------------ the filters

        int CheckedKinds() => KindPicker.Choices.Where(c => c is CheckBox && c.IsChecked == true).Sum(c => (int)c.Tag);

        void AllKinds_Click(object sender, RoutedEventArgs e) => Change(() => SetKinds(0));

        void SetKinds(int kinds)
        {
            foreach (var choice in KindPicker.Choices.OfType<CheckBox>()) choice.IsChecked = ((int)choice.Tag & kinds) != 0;
            AllKinds.IsChecked = kinds == 0;
        }

        internal void ShowJobs(bool transfers) => Change(() =>
        {
            ClearFilters();
            int Kind(ActionSource.Did kind) => 1 << (int)kind;
            SetKinds(transfers ? Kind(ActionSource.Did.Copied) | Kind(ActionSource.Did.Moved)
                : Kind(ActionSource.Did.Recycled) | Kind(ActionSource.Did.Deleted) | Kind(ActionSource.Did.Emptied));
        });

        internal void ShowOnly(int kind) => Change(() => { ClearFilters(); SetKinds(1 << kind); });

        /// <summary>From elsewhere: only entries about these files and folders; of the scans, those of the drives they are on.</summary>
        internal void ShowPaths(string[] paths)
        {
            const int most = 20;
            var asked = _source.Key == "scans" ? paths.Select(Path.GetPathRoot).Distinct(StringComparer.OrdinalIgnoreCase)
                : paths.Length > most && FileTree.Above(paths[0]) is { } above ? new[] { above } : paths.Select(path => ScanSet.IsDriveRoot(path) ? path : path.TrimEnd('\\'));
            Change(() =>
            {
                ClearFilters();
                Search.Text = string.Join(" | ", asked.Select(path => "\"" + path + "\""));
            });
        }

        void ClearFilters()
        {
            SetKinds(0);
            _range = null;
            AnyTime.IsChecked = AnySize.IsChecked = AnyState.IsChecked = true;
            Search.RegexEnabled = false;
            Search.Text = "";
        }

        void Change(Action change)
        {
            _ready = false;
            try { change(); }
            finally { _ready = true; }
            Filter();
        }

        void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (_ready) Filter();
        }

        void Time_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            if (sender != AnyTime || _range == null) _range = null;
            Filter();
        }

        void Search_Changed(object sender, EventArgs e)
        {
            if (!_ready) return;
            _filtering?.Cancel();
            _pace.Start();
        }

        static RadioButton Picked(Picker picker) => picker.Choices.OfType<RadioButton>().Skip(1).FirstOrDefault(choice => choice.IsChecked == true);

        /// <summary>The days asked for: in the chart, or by the filter.</summary>
        (DateTime From, DateTime Through)? Span() => _range ?? (Picked(Times)?.Tag is string days
            ? (DateTime.Today.AddDays(1 - int.Parse(days)), DateTime.Today) : ((DateTime, DateTime)?)null);

        async void Filter()
        {
            _pace.Stop();
            _filtering?.Cancel();
            var stop = (_filtering = new CancellationTokenSource()).Token;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var all = _all;
            int kinds = CheckedKinds();
            var span = Span();
            var size = Picked(Sizes);
            long least = size == null ? 0 : LeastSizes[Sizes.Choices.IndexOf(size) - 1];
            var state = Picked(StatePicker);
            var wanted = state == null ? null : _source.States[StatePicker.Choices.IndexOf(state) - 1].Is;
            var words = Search.ReadQuery();
            bool said = Search.Text.Trim().Length > 0;
            string key = _sort.Key;
            bool descending = _sort.Descending;
            bool Fits(LogEntry entry) => (kinds == 0 || (entry.Kinds & kinds) != 0) && (least == 0 || entry.Bytes >= least) && (wanted == null || wanted(entry));

            List<LogEntry> fitting = null, shown = null;
            void Look()
            {
                fitting = all.Where(Fits).ToList();
                if (said && words.Problem == null)
                {
                    var found = new bool[fitting.Count];
                    Parallel.For(0, found.Length, new ParallelOptions { CancellationToken = stop }, i => found[i] = _source.Mentions(fitting[i], words, stop));
                    fitting = fitting.Where((entry, i) => found[i]).ToList();
                }
                shown = Arrange(span == null ? fitting : fitting.Where(e => e.When.Date >= span.Value.From && e.When.Date <= span.Value.Through).ToList(), key, descending);
            }
            try
            {
                if (!said) Look();
                else
                {
                    using var loading = Loading.Begin(this, Words.Get(This.Reading), report: false, delayBar: true);
                    await Task.Run(Look);
                }
            }
            catch (OperationCanceledException) { _pace.Took(clock.ElapsedMilliseconds, finished: false); return; }
            catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(error => error is OperationCanceledException)) { return; }
            if (stop.IsCancellationRequested) return;
            _filtering = null;
            _pace.Took(clock.ElapsedMilliseconds);
            if (words.Problem != null) (fitting, shown) = (new List<LogEntry>(), new List<LogEntry>());

            ShowRows(shown);
            // (a run nothing is known of is of no kind)
            if (_source is not NotificationSource) Days.Show(fitting.ConvertAll(e => (e.When, e.Kinds == 0 ? _source.Kinds.Length : e.Kind)), _source.Kinds.Select(k => k.Ink).Append(NoKind).ToArray(), span, count => _source.Count(count));
            for (int i = 0; i < Legend.Children.Count; i++) Legend.Children[i].Visibility = all.Any(e => e.Kind == i && e.Kinds != 0) ? Visibility.Visible : Visibility.Collapsed;
            string time = span == null ? null : _range == null ? (string)Picked(Times).Content : Between(span.Value.From, span.Value.Through);
            ShowFilters(kinds, time, size?.Content as string, state?.Content as string, said ? Search.Text.Trim() : null);
            Summary.Text = shown.Count == 0 ? "" : _source.Count(shown.Count) + (!_complete || shown.Count < all.Count || all[all.Count - 1].When == default ? ""
                : " " + string.Format(Words.Get("since {0}"), Format.ShortDay(all[all.Count - 1].When)));
            bool empty = all.Count == 0;
            Nothing.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            // (with nothing to filter, to sort or to choose, the page is what it says)
            List.Visibility = Top.Visibility = Foot.Visibility = Strip.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            Panes.SideUseful = !empty;
            Days.Visibility = empty || !ChartShown ? Visibility.Collapsed : Visibility.Visible;
            Hint.Show(shown.Count == 0 && !empty, words.Problem);
            if (empty) (NothingTitle.Text, NothingText.Text) = (_source.EmptyTitle, _source.EmptyText);
        }

        static string Between(DateTime from, DateTime through) => from == through ? Format.ShortDay(from) : Format.ShortDay(from) + " \u2013 " + Format.ShortDay(through);

        void ShowFilters(int kinds, string time, string size, string state, string words)
        {
            var names = _source.Kinds.Where((kind, i) => (kinds & 1 << i) != 0).Select(kind => kind.Name).ToArray();
            Filters.On = new[] { KindFilter.Chip(names), time, size, state }.Count(filter => filter != null);
            if (_all.Count == 0)
            {
                ActiveFilters.ShowNone();   // (there is nothing to filter yet)
                return;
            }
            ActiveFilters.Say(string.Format(Words.Get("{0} of {1} shown"), _shown.Count.ToString("N0"), _source.Count(_all.Count, of: true)), Search.PatternNotice);
            ActiveFilters.Show(() => Change(ClearFilters),
                (KindFilter.Chip(names), () => Change(() => SetKinds(0)), string.Join(", ", names), KindPicker),
                (time, () => Change(() => { _range = null; AnyTime.IsChecked = true; }), null, Times),
                (size, () => AnySize.IsChecked = true, null, Sizes),
                (state, () => AnyState.IsChecked = true, null, StatePicker),
                (words == null ? null : ActiveFilterBar.Typed(words), () => Search.Text = "", null, null));
        }

        // ------------------------------------------------------------------ the list

        static List<LogEntry> Arrange(List<LogEntry> entries, string key, bool descending)
        {
            if (key == "when")
            {
                if (!descending) entries = entries.AsEnumerable().Reverse().ToList();
                return entries;
            }
            IEnumerable<LogEntry> By<T>(Func<LogEntry, T> what, IComparer<T> order = null) =>
                descending ? entries.OrderByDescending(what, order) : entries.OrderBy(what, order);
            var letters = StringComparer.CurrentCultureIgnoreCase;
            return (key switch
            {
                "size" => By(e => e.Bytes),
                "took" => By(e => e.Took ?? TimeSpan.Zero),
                "where" => By(e => e.Where, letters),
                "result" => By(e => e.Result, letters),
                "status" => By(e => e.Status, letters),
                _ => By(e => e.Title, letters),
            }).ToList();
        }

        (string, bool) _order;
        bool _settingRows;

        void ShowRows(List<LogEntry> entries)
        {
            var chosen = Chosen1();
            _shown = entries;
            bool byDay = _sort.Key == "when";
            // a place in the list: an entry's own, or that of a day's heading as a negative number
            var places = new List<int>(entries.Count + 64);
            var days = new List<(int From, int To)>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (byDay && (i == 0 || entries[i].When.Date != entries[i - 1].When.Date))
                {
                    if (days.Count > 0) days[days.Count - 1] = (days[days.Count - 1].From, i);
                    days.Add((i, entries.Count));
                    places.Add(-days.Count);
                }
                places.Add(i);
            }
            long largest = entries.Count == 0 ? 1 : entries.Max(e => e.Bytes);
            _rows = new LazyRows<LogRow>(places.Count, place =>
            {
                int at = places[place];
                if (at >= 0) return new LogRow(entries[at], place, largest, entries[at].Kinds == 0 ? NoKind : _source.Kinds[entries[at].Kind].Ink, byDay);
                var (first, end) = days[-at - 1];
                return DayRow(entries.GetRange(first, end - first), place);
            }, row => row.Place);
            _settingRows = true;   // (what is known of the chosen one is made once, and not again while it stays the same)
            List.ItemsSource = _rows;
            _columns.ContentChanged();   // (first: scrolling to the chosen one lays the rows out, and a new width would do it again)
            // the pane beside the list always says something: of what was chosen, else of the newest entry
            int again = chosen == null ? -1 : entries.FindIndex(e => e.Id == chosen.Id);
            if (entries.Count > 0) List.SelectedIndex = places.IndexOf(Math.Max(0, again));
            // (put in another order, the list begins at its top)
            var order = (_sort.Key, _sort.Descending);
            if (again > 0 && order == _order) List.ScrollIntoView(_rows[List.SelectedIndex]);
            else GridColumns.ScrollOf(List)?.ScrollToTop();
            _order = order;
            _settingRows = false;
            ShowChosen();
        }

        void Choose(int place)
        {
            List.SelectedIndex = place;
            V.ToTop(List, place, stay: true);
        }

        LogRow DayRow(List<LogEntry> entries, int place)
        {
            var day = entries[0].When.Date;
            string name = day == default ? Words.Get("Date unavailable") : Format.FullDay(day);
            if (day == DateTime.Today) name = Words.Get("Today") + ", " + name;
            else if (day == DateTime.Today.AddDays(-1)) name = Words.Get("Yesterday") + ", " + name;
            string total = _source.Total(entries);
            return new LogRow(name, _source.Count(entries.Count) + (total == null ? "" : ", " + total), place);
        }

        /// <summary>The entries chosen, in the order of the list; the days between them are none.</summary>
        List<LogEntry> ChosenEntries() => List.PickedPlaces().Select(place => _rows[place]).Where(row => !row.IsDay).Select(row => row.Entry).ToList();

        LogEntry Chosen1()
        {
            var chosen = _rows == null ? null : ChosenEntries();
            return chosen?.Count == 1 ? chosen[0] : null;
        }

        void ShowChosen()
        {
            var chosen = ChosenEntries();
            var one = chosen.Count == 1 ? chosen[0] : null;
            UndoChosen.Visibility = one?.Undo != null ? Visibility.Visible : Visibility.Collapsed;
            UndoChosen.IsEnabled = one?.Undo != null;
            UndoChosen.ToolTip = one == null ? Words.Get("Choose one action to undo it.") : one.UndoTip;
            CopyPaths.Visibility = _source.Columns.Contains("undo") ? Visibility.Visible : Visibility.Collapsed;
            CopyPaths.IsEnabled = one is ActionSource.Entry action && action.Action.Record != null;
            OpenFolder.IsEnabled = one?.Folder != null;
            MoreActions.IsEnabled = chosen.Count > 0;
            if (one != null) Chosen.Show(one.Icon, (one.Title + " " + one.What).Trim(), one.Where, one.Bytes > 0 ? new Fact(Format.Bytes(one.Bytes), Words.Get("Size")) : null,
                one.Took is TimeSpan took ? new Fact(Format.Duration(took), Words.Get("Took")) : null, one.When == default ? null : new Fact(Words.Alone(Words.Age(one.When.ToFileTime())), Words.Get("When")));
            else if (chosen.Count > 0) Chosen.Show(ItemSymbol.Sign("IcFiles", "Text"), string.Format(Words.Get("{0} selected"), chosen.Count.ToString("N0")), _source.Total(chosen));
            else Chosen.Say(_shown.Count > 1 ? Words.Get("Hold Ctrl or Shift and click to choose several") : null);
            ShowDetails();
        }

        // ------------------------------------------------------------------ the menus

        public void FillMenu(PageMenu menu)
        {
            if (_source is not NotificationSource) menu.Add(Words.Get("Chart of days"), () =>
            {
                ChartShown = !ChartShown;
                Days.Visibility = ChartShown ? Visibility.Visible : Visibility.Collapsed;
            }, on: ChartShown);
            Panes.Offer(menu, Words.Get("What is known about the chosen entry, beside the list"));
            menu.Line();
            menu.Add(ReadAgain, Reload, "IcRefresh", keys: "F5");
            menu.Add(Words.Get("Export this list to CSV…"), SaveList, "IcDownload", enabled: _shown.Count > 0);
            if (_source is NotificationSource notifications)
            {
                menu.Add(Words.Get("Clear list"), () => { notifications.Clear(); Reload(); }, "IcClose", tip: notifications.EmptyText, enabled: _all.Count > 0);
                return;
            }
            if (_source.Key == "errors") return;   // (it keeps itself small)
            menu.Line();
            menu.Add(Words.Get("How much is kept…"), () => _main.OpenSettings("data"), "IcCog");
        }

        bool ChartShown
        {
            get => _source is not NotificationSource && !ColumnFit.Load("panes").ContainsKey(_source.Key + ".chart");
            set
            {
                var saved = ColumnFit.Load("panes");
                if (value) saved.Remove(_source.Key + ".chart");
                else saved[_source.Key + ".chart"] = 1000;
                ColumnFit.Save("panes", saved);
            }
        }

        void MoreActions_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(MoreActions, ChosenMenu);

        ContextMenu ChosenMenu()
        {
            var menu = new ContextMenu();
            FillChosen(new PageMenu(menu.Items));
            return menu;
        }

        void FillChosen(PageMenu menu)
        {
            var chosen = ChosenEntries();
            var one = chosen.Count == 1 ? chosen[0] : null;
            if (CopyPaths.Visibility == Visibility.Visible)
            {
                if (one?.Undo != null) menu.Add(one.Undo, () => Undo(one), "IcUndo");
                menu.Add(Words.Get("Copy paths"), () => CopyPaths_Click(null, null), "IcCopy", enabled: CopyPaths.IsEnabled);
            }
            if (_source is not NotificationSource) menu.Add(Words.Get("Open folder"), () => Actions.OpenFolder(one.Folder), "IcFolderOpen", enabled: one?.Folder != null);
            menu.Add(Words.Get("Copy details"), () => Actions.CopyText(string.Join(Environment.NewLine + Environment.NewLine, chosen.Select(Told)), _main, "Could not copy details"), "IcCopy", enabled: chosen.Count > 0);
        }

        /// <summary>An entry as text: what the pane beside the list says of it.</summary>
        static string Told(LogEntry entry)
        {
            var lines = new List<string> { (entry.Title + " " + entry.What).Trim() + (entry.Bytes > 0 ? ", " + Format.Bytes(entry.Bytes) : "") };
            lines.AddRange(AllFacts(entry).Select(fact => Words.Get(fact.About) + ": " + fact.Text));
            if (!string.IsNullOrEmpty(entry.Said)) lines.Add(entry.Said.Replace("\n", Environment.NewLine));
            return string.Join(Environment.NewLine, lines);
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is RangeItem) Panes.SideOpen = true;
        }

        void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Chosen1()?.Folder is string folder) Actions.OpenFolder(folder);
        }

        async void SaveList()
        {
            var entries = _shown;
            string kind = _source.KindCaption;
            await ExploreView.SaveText(_main, This.Name, Words.Get("Exporting the list to CSV"),
                (path, stop) => _source.Key == "errors" ? Export.WriteErrors(entries, path, stop) : Export.WriteHistory(entries, kind, path, stop));
        }
    }
}
