using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>One file of the list: its place there and its entry in the scan.  The texts are made as they are shown.</summary>
    public sealed class FileRow : FixedRow
    {
        /// <summary>How far the bar of the largest file goes, of the row's width: what stands after the sizes is on clean ground.</summary>
        const double Reach = 0.45;

        readonly FileTree _tree;
        readonly long _largest;
        readonly string _within;   // the folder looked at, left out of theirs; null for a drive or several places
        readonly FileCategory _kind;

        internal FileRow(FileTree tree, int node, int place, long largest, string within)
        {
            (_tree, Node, Place, _largest, _within) = (tree, node, place, Math.Max(1, largest), within);
            _kind = FileTypes.Of(tree, node);
        }

        public int Node { get; }
        internal int Place { get; }
        public string Name => _tree.GetName(Node);
        public string Path => _tree.GetPath(Node);
        public override string ToString() => Name;
        /// <summary>The name, and a word after it where the file belongs to Windows.</summary>
        public NameLine Line => new NameLine
        {
            Parts = new[] { new NamePart { Text = Name } }, Note = Safety.IsSystem(Path) ? Words.Get("System") : null, NoteInk = "Text2"
        };
        public string SizeText => Format.Bytes(_tree.MetricOf(Node));
        public string TypeText => TypeOf(_tree, Node);
        public string KindText => Words.Get(FileTypes.ShortName(_kind));
        public long Changed => _tree.Modified[Node];
        public string AgeText => Settings.Current.LastChange(Changed);
        public string FullFolder => FileTree.FolderOf(Path);
        public string Folder
        {
            get
            {
                string folder = FullFolder;
                return _within == null ? folder : folder.Length > _within.Length ? folder.Substring(_within.Length).TrimStart('\\') : "";
            }
        }
        public ItemSymbol Icon => ItemSymbol.File(_kind);
        public FileCategory Kind => _kind;
        /// <summary>The size beside that of the largest file listed.</summary>
        public double Proportion => _tree.MetricOf(Node) / (double)_largest;
        public double BarShare => Proportion * Reach;
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, _kind, Changed) : null;

        /// <summary>"MP4 file"; plain "File" for one without an ending that says anything.</summary>
        internal static string TypeOf(FileTree tree, int node)
        {
            FileTypes.Of(tree, node, out ulong ending);
            return ending > 1 ? string.Format(Words.Get("{0} file"), tree.GetExtension(node).ToUpperInvariant()) : Words.Get("File");
        }
    }

    public partial class LargestFilesView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu
    {
        readonly MainWindow _main;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly TypingPace _searchDelay;
        readonly FileSearch _search;
        readonly Figure _listed = new Figure(Words.Get("In this list")), _first = new Figure(Words.Get("Largest file")), _year = new Figure(Words.Get("Year with the most"));
        Action _unwatch;
        LazyRows<FileRow> _rows = NoRows;
        IList<int> _files;    // in the order they are listed
        Found _found;
        FileTree _tree;
        int _version = -1, _scope = -1, _sizeFormat;
        (int Scope, string Search, bool Regex, int SizeFormat) _asked;   // what the columns were measured for
        bool _outdated;    // something else is asked, and what it finds is still looked for
        string _place;     // the location listed
        double _at;        // how far down its list was, for the scan after this one
        FileDateStyle _fileDates;
        CancellationTokenSource _cts;

        static LazyRows<FileRow> NoRows => new LazyRows<FileRow>(0, null, null);

        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Top = Top };

        public LargestFilesView(MainWindow main)
        {
            _main = main;
            _searchDelay = new TypingPace(250, () => Refresh(force: true));
            InitializeComponent();
            RowOnChart.Follow(List, row => ((FileRow)row).Node, Map.Point);
            _search = new FileSearch(main, Search, Filters, ActiveFilters, SearchTime, ListNow);
            Search.LeadsTo(List, () => _searchDelay.IsEnabled || !IsReady);
            foreach (var figure in new[] { _listed, _first, _year }) Figures.Children.Add(figure);
            IEnumerable<string> Texts(Func<FileRow, string> text) => GridColumns.Sample(_rows.Count).Select(i => text(_rows[i]));
            _columns = new GridColumns(List, "files")
                .Add(NameColumn, "name", min: 150, max: 300, texts: () => Texts(r => r.Name), pad: 22 + 28)   // + the file icon (4 + 14 + 10)
                .Add(BarColumn, "bar", min: 62)
                .Add(SizeColumn, "size", min: 78, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true)
                .Add(AgeColumn, "age", min: 96, max: 212, texts: () => ExploreView.LongestChanges().Concat(Texts(r => r.AgeText)))
                .Add(KindColumn, "kind", min: 70, max: 150, texts: () => Texts(r => r.KindText))
                .Add(TypeColumn, "type", min: 70, max: 150, texts: () => Texts(r => r.TypeText))
                .Add(FolderColumn, "folder", min: 120).Fill(FolderColumn, NameColumn).Whole(NameColumn, 220).GiveWay(TypeColumn, KindColumn, AgeColumn);
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => Refresh(force: true, sortOnly: true))
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(BarColumn, "share", descendingFirst: true)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(AgeColumn, "age", descendingFirst: true)
                .Column(KindColumn, "kind", descendingFirst: false)
                .Column(TypeColumn, "type", descendingFirst: false)
                .Column(FolderColumn, "folder", descendingFirst: false);
            _sort.Set("size", true);
            _columns.Choose(_sort, SizeColumn, column => column != KindColumn && (column != BarColumn || !ShareBars.BehindRows));
            List.PicksChanged += UpdateBar;
            ListSelection.Attach(List, main, () => _tree, PickedNodes);
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += node => { if (Choose(new[] { node })) V.ToTop(List, List.SelectedIndex, stay: true); };
            Map.MenuOf = node => ItemMenu.For(_main, Map.Tree, new[] { node }, keys: false);
            Panes.SideChanged += ShowMap;
            Panes.SideChanged += Chosen.NamingChanged;
            Map.ColorsTurned += Chosen.NamingChanged;
            Chosen.KindsNamed = () => Panes.SideShown && Map.NamesKinds;
            MoveMatchActions();
            _unwatch = AppState.I.Watch(onTree: () => { if (IsVisible) Refresh(force: true); }, onData: () => { if (IsVisible) Refresh(force: true); });
        }

        /// <summary>Stops listening to the scan (the page is being replaced).</summary>
        public void Detach()
        {
            _cts?.Cancel();
            _search.Detach();
            _unwatch?.Invoke();
            _columns?.Detach();
        }

        public void Activated() => Refresh(force: false);

        // ------------------------------------------------------------------ the page's own menu

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu, Words.Get("Large numbers and a map beside the list"));
            menu.Line();
            menu.AddExport(_main, _files != null && _files.Count > 0 ? SaveList : (Action)null);
            menu.Line();
        }

        // ------------------------------------------------------------------ the search

        internal static int KindBit(FileCategory kind) => KindFilter.Bit(kind);

        void ChooseFolder_Click(object sender, RoutedEventArgs e)
            => _main.OfferLocations(Locations, "files");

        /// <summary>From File types: the files of one extension.  They are searched for, and the search can be seen and changed like any other.</summary>
        public void ShowExtension(string ext) => _search.Send("*." + ext);

        /// <summary>From File types: the files counted there by this search, of one kind or of one extension.</summary>
        internal void ShowCounted(string search, bool regex, FileCategory kind, string ext)
        {
            var (words, expression) = Counted(search, regex, kind, ext);
            _search.Send(words, expression);
        }

        /// <summary>The search for them, and whether it is an expression as a whole.</summary>
        internal static (string Words, bool Regex) Counted(string search, bool regex, FileCategory kind, string ext)
        {
            string words = ext == null ? search : WithExtension(search, regex, ext);
            if (ext != null && !FileTypes.OfSeveralKinds(ext)) return (words, regex);
            return (SearchView.WithKind(words, regex, kind), false);   // (a kind stands before an expression /between slashes/)
        }

        /// <summary>A search that asks for the extension too, in the words of its language or as an expression.</summary>
        internal static string WithExtension(string filter, bool regex, string ext)
        {
            if (filter.Length == 0) return "*." + ext;
            if (!new NameSearch.Query(filter, regex).IsRegex) return SearchView.Finished(filter) + " ext:" + ext;
            int from = filter.IndexOf('/') + 1, end = filter.Length - 1;   // (written between slashes, or as it is)
            if (from == 0 || end <= from || filter[end] != '/') (from, end) = (0, filter.Length);
            return filter.Substring(0, from) + @"^(?=.*\." + System.Text.RegularExpressions.Regex.Escape(ext) + "$).*?(?:" + filter.Substring(from, end - from) + ")" + filter.Substring(end);
        }

        void ListNow()
        {
            _searchDelay.Stop();
            Refresh(force: true);
        }

        void Search_TextChanged(object sender, EventArgs e)
        {
            _searchDelay.Stop();
            _cts?.Cancel();
            if (Search.InvalidQuery) Refresh(force: true);
            else _searchDelay.Start();
        }

#if TESTS
        /// <summary>Screenshots: --action "video+images+old" - kinds, "old" (older than a year), "first" (the first file chosen),
        /// "all" (every file chosen), "by-name" (sorted by the names), or a search.</summary>
        public void PrepareForRender(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            string kinds = "", words = "";
            foreach (string part in action.Split('+'))
            {
                var kind = SearchView.KindTokens.FirstOrDefault(one => string.Equals(FileTypes.ShortName(one.Kind), part, StringComparison.OrdinalIgnoreCase));
                if (kind.Token != null) kinds += (kinds.Length > 0 ? "|" : "") + kind.Token;
                else if (part == "by-name") _sort.Set("name", false);
                else if (part == "first" || part == "all") _chooseAfter = part;
                else words += " " + (part == "old" ? "date:<1year" : part);
            }
            _search.Send((kinds + words).Trim());
        }
        /// <summary>As a click on the heading of that column: again, the other way round.</summary>
        internal void SortForTest(string key)
        {
            _sort.Choose(key, _sort.Key == key ? !_sort.Descending : key == "size" || key == "age");
        }
        string _chooseAfter;
        string _listedFor;
        /// <summary>For --typing-times: the list on show is the one for these words, and nothing more waits.</summary>
        internal bool ShowsResultsFor(string words) => !_searchDelay.IsEnabled && _listedFor == words.Trim();
        internal int ListsShown { get; private set; }
#endif

        // ------------------------------------------------------------------ the list

        /// <summary>False while the list is being computed (used by the timing harness).</summary>
        int _refreshing;   // (a second refresh can begin while the first one still reads)
        public bool IsReady => _refreshing == 0;

        async void Refresh(bool force, bool sortOnly = false)
        {
            _refreshing++;
            try { await RefreshCore(force, sortOnly); }
            finally { _refreshing--; }
        }

        async Task RefreshCore(bool force, bool sortOnly)
        {
            var t = AppState.I.Tree;
            Main.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            Empty.Visibility = t == null ? Visibility.Visible : Visibility.Collapsed;
            if (t == null)
            {
                _cts?.Cancel();
                _tree = null;
                _search.Elapsed = null;
                ShowRows(null);
                Empty.Content = V.NeedScan(_main, "IcFile", Words.Get("Nothing scanned yet"), Words.Get("Choose drives or folders to scan, then see their largest files here."), "files");
                Locations.SetTarget(null);
                return;
            }
            _columns.ApplyChoice();
            int scope = AppState.I.ExploreRoot;
            bool datesChanged = _fileDates != Settings.Current.FileDates;
            _fileDates = Settings.Current.FileDates;
            bool same = t == _tree && t.Version == _version && _sizeFormat == Format.SizeFormatKey && scope == _scope;
            if (!force && same)
            {
                if (datesChanged)
                {
                    List.Items.Refresh();
                    _columns.ContentChanged();
                }
                return;
            }
            // something was deleted, or it was scanned again: the list stays where it is
            string place = AppState.I.BrowseTarget;
            if (t == _tree && t.Version == _version || place != _place) _at = 0;
            else if (_rows.Count > 0) _at = GridColumns.ScrollOf(List)?.VerticalOffset ?? 0;
            _place = place;
            var chosen = t == _tree && scope == _scope ? PickedNodes() : null;   // (what is left keeps its number)
            if (_tree != t) _asked = default;
            if (_tree != t || _version != t.Version || _scope != scope)
            {
                Locations.SetFolder();
                ShowRows(null);
                Hint.Visibility = Visibility.Collapsed;
            }
            _tree = t;
            _version = t.Version;
            _sizeFormat = Format.SizeFormatKey;
            _scope = scope;
            SizeColumn.Header = Words.Get(t.Metric == SizeMetric.Logical ? "Size" : "On disk");
            _sort.UpdateHeaders();

            string search = Search.Text.Trim();
            var query = Search.ReadQuery();
            string key = _sort.Key;
            bool descending = _sort.Descending;
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var loading = Loading.Begin(this, Words.Get("Finding the largest files"));
            if (!sortOnly) _outdated = true;
            TimeSpan? elapsed = null;
            var found = sortOnly && _found != null && same && !_outdated ? _found : null;
            IList<int> files = null;
            string problem = query.Problem;
            try
            {
                if (problem == null)
                    await Task.Run(() =>
                    {
                        if (found == null)
                        {
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            found = Look(t, scope, query, token);
                            elapsed = watch.Elapsed;
                        }
                        files = Arrange(t, found.Files, key, descending, token);
                    }, token);
            }
            catch (OperationCanceledException)
            {
                _searchDelay.Took(clock.ElapsedMilliseconds, finished: false);
                return;
            }
            catch (AggregateException ex) when (ex.Flatten().InnerExceptions.Any(error => error is System.Text.RegularExpressions.RegexMatchTimeoutException))
            {
                problem = NameSearch.Query.TooSlow;
            }
            if (token.IsCancellationRequested || t != AppState.I.Tree)
            {
                _searchDelay.Took(clock.ElapsedMilliseconds, finished: false);
                return;
            }

            bool filtered = search.Length > 0;
            bool lit = found == null || found != _found;
            ShowRows(problem == null ? found : new Found(), files, chosen);
            _outdated = false;
            if (_at > 0)
            {
                List.UpdateLayout();
                GridColumns.ScrollOf(List)?.ScrollToVerticalOffset(_at);
            }
            var asked = (scope, search, Search.RegexEnabled, _sizeFormat);
            if (lit) _columns.ContentChanged(sameList: asked.Equals(_asked));   // (in another order they are the same files, and no column moves)
            _asked = asked;
            ShowHint(query, problem);
            if (!filtered || problem != null) _search.Elapsed = null;
            else if (elapsed.HasValue) _search.Elapsed = elapsed;
            _search.Show(_found.Files.Count, t.Files[scope]);
            ShowSummary(filtered);
            ShowFigures(filtered);
            if (lit) ShowMap(filtered);
            _searchDelay.Took(clock.ElapsedMilliseconds);
#if TESTS
            _listedFor = search;
            ListsShown++;
            if (_chooseAfter == "all") List.Pick(0, _rows.Count - 1);
            else if (_chooseAfter == "first" && _rows.Count > 0) Choose(new[] { _files[0] });
#endif
        }

        /// <summary>Lists these files (none, while they are looked for).  What was chosen stays chosen where it is still listed.</summary>
        void ShowRows(Found found, IList<int> files = null, IList<int> chosen = null)
        {
            bool all = found != null && found == _found && chosen != null && ReferenceEquals(chosen, _files);   // (sorted another way with every file chosen)
            _found = found;
            _files = files;
            if (files == null || files.Count == 0) _rows = NoRows;
            else
            {
                var tree = _tree;
                long largest = tree.MetricOf(found.Files[0]);
                string within = _scope == tree.Root && tree.IsSet ? null : tree.GetPath(_scope);
                if (within?.Length <= 3) within = null;   // (a whole drive)
                FolderColumn.Header = within == null ? Words.Get("Folder") : string.Format(Words.Get("Folder in {0}"), ScanSet.ShortName(within));
                _sort.UpdateHeaders();
                _rows = new LazyRows<FileRow>(files.Count, i => new FileRow(tree, files[i], i, largest, within), row => row.Place);
            }
            List.ItemsSource = _rows;
            if (all && _rows.Count > 0)
            {
                List.SelectedIndex = 0;
                List.Pick(0, _rows.Count - 1);
            }
            else if (chosen?.Count > 0) Choose(chosen);
            UpdateBar();
        }

        void ShowHint(NameSearch.Query query, string problem)
        {
            if (_rows.Count == 0 && problem == null && _tree.LiveSession != null) Hint.Say(Words.Get("No matches yet"), Words.Get("Matches appear as the scan finds them."));
            else if (_rows.Count == 0 && problem == null && _tree.Files[_scope] == 0) Hint.Say(Words.Get("No files found"), Words.Get("Choose another location to see its largest files."));
            else Hint.ShowSearch(_rows.Count == 0, query, problem);
        }

        /// <summary>How much is listed, over the list.  All of a scan is not counted out: the line under the window says that.</summary>
        void ShowSummary(bool filtered)
        {
            int count = _found.Files.Count;
            Summary.Text = _tree.LiveSession != null ? string.Format(Words.Get("{0} files so far"), count.ToString("N0"))
                : !filtered && _scope == _tree.Root ? Words.Get("All files")
                : ToolList.Count(count, "file", "files") + ", " + Format.Bytes(_found.Bytes);
        }

        void ShowFigures(bool filtered)
        {
            var t = _tree;
            var files = _found.Files;
            if (files.Count == 0)
            {
                foreach (Figure figure in Figures.Children) figure.ShowNone();
                return;
            }
            // with everything listed, its size is the location's own, which is said elsewhere: the first hundred say more
            bool hundred = !filtered && files.Count > Found.FirstFew;
            long bytes = hundred ? _found.FirstBytes : _found.Bytes, whole = t.MetricOf(_scope);
            double share = bytes / (double)Math.Max(1, whole);
            string location = _scope != t.Root ? t.ShownName(_scope) : t.IsSet ? Words.Get("all locations") : ExploreView.ShortName(t.Target);
            string of = string.Format(Words.Get("{0} of {1}"), Format.Percent(share), location);
            _listed.Caption = Words.Get(hundred ? "The 100 largest" : "In this list");
            _listed.Show(Format.Bytes(bytes), hundred ? of : ToolList.Count(files.Count, "file", "files") + ", " + of);
            var ink = Visuals.CategoryBrush(FileTypes.Of(t, files[0]));
            _listed.Picture.Ring(share, ink);
            _first.Show(Format.Bytes(t.MetricOf(files[0])), t.GetName(files[0]), tip: t.GetPath(files[0]));
            _first.Picture.Bars(files.Take(20).Select(n => (double)t.MetricOf(n)).ToArray(), 0, ink);
            int year = _found.BestYear(out var bars, out int lit);
            if (year == 0) _year.Show(Format.Unknown);
            else _year.Show(year.ToString(), Format.Bytes(_found.YearBytes[year - Found.FirstYear]) + ", " + ToolList.Count(_found.YearFiles[year - Found.FirstYear], "file", "files"),
                tip: Words.Get("By when the files listed were last changed"));
            _year.Picture.Bars(bars, lit, ink);
        }

        void ShowMap() => ShowMap(_found != null && _found.Files.Count < _tree.Files[_scope]);

        void MoveMatchActions()
        {
            // Keep the batch menu available when the chart pane is closed.
            if (Panes.SideShown && MatchActions.Parent == ListCommands) Map.AddMenu(MatchActions);
            else if (!Panes.SideShown && MatchActions.Parent != ListCommands) ListCommands.Children.Add(PageBar.Free(MatchActions));
        }

        /// <summary>The map of the location, with only the files listed in color.</summary>
        void ShowMap(bool filtered)
        {
            MoveMatchActions();
            if (!Panes.SideShown || _tree == null || _found == null) return;
            Map.Show(_tree, _scope);
            Map.Light(filtered ? _found.Files : null);
        }

        // ------------------------------------------------------------------ what is chosen

        bool CurrentPage => _tree != null && _tree == AppState.I.Tree && _tree.Version == _version;

        /// <summary>Chooses these files where they are listed.</summary>
        bool Choose(IList<int> nodes)
        {
            if (_rows.Count == 0) return false;
            var places = nodes.Count == 1 ? PlaceOf(nodes[0]) : PlacesOf(_tree, _files, nodes);
            if (places.Count == 0) return false;
            List.SelectedIndex = places[0].From;
            List.Pick(places);
            return true;
        }

        List<(int From, int To)> PlaceOf(int node)
        {
            int at = _files.IndexOf(node);
            return at < 0 ? new List<(int, int)>() : new List<(int, int)> { (at, at) };
        }

        /// <summary>Where these files are listed.  Both can be all files of a drive, so every core looks through a part of the list.</summary>
        internal static List<(int From, int To)> PlacesOf(FileTree tree, IList<int> files, IList<int> nodes)
        {
            var wanted = new int[(tree.Count + 31) >> 5];
            foreach (int node in nodes)
                if ((uint)node < (uint)tree.Count) wanted[node >> 5] |= 1 << (node & 31);
            var parts = new List<(int From, int To)>[(files.Count - 1) / Part + 1];
            Parallel.For(0, parts.Length, p =>
            {
                var found = parts[p] = new List<(int, int)>();
                int from = -1, end = Math.Min(files.Count, (p + 1) * Part);
                for (int i = p * Part; i < end; i++)
                {
                    int node = files[i];
                    if ((wanted[node >> 5] >> (node & 31) & 1) == 0)
                    {
                        if (from >= 0) found.Add((from, i - 1));
                        from = -1;
                    }
                    else if (from < 0) from = i;
                }
                if (from >= 0) found.Add((from, end - 1));
            });
            var places = new List<(int From, int To)>(parts.Sum(part => part.Count));
            foreach (var part in parts)
                foreach (var range in part)
                    if (places.Count > 0 && places[places.Count - 1].To == range.From - 1) places[places.Count - 1] = (places[places.Count - 1].From, range.To);
                    else places.Add(range);
            return places;
        }

        const int Part = 1 << 16;   // of a list, for one core at a time

        /// <summary>The files chosen, in the order of the list (a numbered rename follows it), not the order clicked.</summary>
        IList<int> PickedNodes() => List.PickedCount == _rows.Count && _rows.Count > 0 ? _files : List.PickedFrom(_files);

        void UpdateBar()
        {
            int picked = !CurrentPage ? 0 : List.PickedCount;
            MatchActions.IsEnabled = CurrentPage && _rows.Count > 0;
            if (picked == 1) Chosen.ShowItem(_tree, PickedNodes()[0], _scope);
            else if (picked > 0) Chosen.ShowSeveral(_tree, List.PickedPlaces().Select(i => _files[i]), picked, ChosenBytes(picked), _scope);
            else if (_tree != null && _scope >= 0) Chosen.ShowPlace(_tree, _scope, _rows.Count > 1 ? Words.Get("Hold Ctrl or Shift and click to choose several") : null);
            else Chosen.Say(null);
            Map.Choose(picked == 1 ? PickedNodes()[0] : -1);
        }

        long ChosenBytes(int count)
        {
            if (count == _rows.Count) return _found.Bytes;
            bool others = count > _rows.Count / 2 && _tree.LiveSession == null;
            var (files, sizes) = (_files, _tree.MetricArray);
            long bytes = 0;
            foreach (var (from, to) in List.PickedParts(others))
                if (to - from < Part) bytes += Sum(from, to + 1);
                else Parallel.For(0, (to - from) / Part + 1, p => Interlocked.Add(ref bytes, Sum(from + p * Part, Math.Min(to + 1, from + (p + 1) * Part))));
            return others ? _found.Bytes - bytes : bytes;

            long Sum(int from, int end)
            {
                long sum = 0;
                for (int i = from; i < end; i++) sum += sizes[files[i]];
                return sum;
            }
        }

        void MatchActions_Click(object sender, RoutedEventArgs e)
        {
            var files = _files;
            void Open(Action<FileTree, IList<int>> with)
            {
                if (CurrentPage && files == _files) with(_tree, files);
            }
            ListSelection.ResultMenu(MatchActions, () => Open(_main.RenameFiles), () => Open(_main.MoveFiles), () => Open((tree, nodes) => SaveList()));
        }

        /// <summary>Every file listed, in the order of the list.</summary>
        void SaveList()
        {
            var files = _files;
            if (CurrentPage) _ = ExploreView.SaveMatches(_main, _tree, files.Count, _ => files);
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(List, e)?.Content is FileRow r) Actions.ShowInExplore(r.Node);
        }
    }
#if TESTS
    public partial class LargestFilesView : IRenderPrep { }
#endif
}
