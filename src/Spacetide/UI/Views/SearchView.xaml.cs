using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What a search of Explore found, in the place of its folders: every file and folder of the scan by name, as it is typed.
    /// The names are already in memory, so this is immediate where Windows Search has to look them up (see <see cref="NameSearch"/>).
    /// Words, patterns with * and ?, or - with the .* button, or written /between slashes/ - a regular expression.  What was found
    /// is marked in each name (each group of a regular expression in a colour of its own), and a long name loses letters where it
    /// was not.  All that was found is one list: its first rows are there at once, the rest is put in order right after them.
    /// </summary>
    public partial class SearchView : UserControl, IDetachable
    {
        /// <summary>One thing found, in two lines: its name, and the folder it is in.  The texts are made as they are shown.</summary>
        public sealed class Row : INotifyPropertyChanged
        {
            /// <summary>How far the bar of the largest one goes, of the row's width.</summary>
            const double Reach = 0.72;

            readonly SearchView _list;
            readonly FileTree _tree;
            readonly NameSearch.Query _query;
            NameLine _line;

            internal Row(SearchView list, int place) => (_list, _tree, _query, Place) = (list, list._tree, list._query, place);

            public event PropertyChangedEventHandler PropertyChanged;

            internal int Place { get; }
            /// <summary>-1 for a row looked at before its turn came: the rest of a long list is still being put in order.</summary>
            public int Node => _list._hits is List<int> hits && Place < hits.Count ? hits[Place] : -1;

            /// <summary>All of the list is in order and counted: what the row says now, or how long its bar is.</summary>
            internal void Settle(bool isNew) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(isNew ? "" : nameof(BarShare)));
            FileCategory Kind => _tree.IsDir(Node) ? FileCategory.Folder : FileTypes.Of(_tree, Node);
            public string Name => Node < 0 ? "" : _tree.GetName(Node);
            public string Path => Node < 0 ? "" : _tree.GetPath(Node);
            public override string ToString() => Name;
            public string Folder => FileTree.FolderOf(Path);
            public string SizeText => Node < 0 ? "" : V.SizeOf(_tree, Node);
            public string SizeTip => Node < 0 ? null : V.SharedNote(_tree, Node);
            public string AgeText => Node < 0 ? "" : Settings.Current.LastChange(_tree.Modified[Node]);
            public NameLine Line => Node < 0 ? null : _line ??= NameLine.Of(Name, _query);
            public ItemSymbol Icon => Node < 0 ? null : ItemSymbol.For(_tree, Node, Name);
            public double BarShare => Node < 0 ? 0 : Math.Min(1, _tree.MetricOf(Node) / (double)Math.Max(1, _list.Largest)) * Reach;
            public double BarWithin => 0;
            public Brush BarInk => Node >= 0 && ShareBars.BehindRows ? ShareBars.Row(0, Kind, _tree.Modified[Node]) : null;
        }

        /// <summary>What all that was found comes to.</summary>
        internal sealed class Found
        {
            public int Files, Folders, Largest = -1;
            public long Bytes;
            public string Summary => ToolList.Matches(Files, Folders) + ", " + Format.Bytes(Bytes);
            /// <summary>The sizes of the largest files found, and how much each kind of file comes to; each file counted once.</summary>
            public long[] Top, Kinds;
            /// <summary>What was found and everything in the folders found: all that the charts draw.</summary>
            public BitArray Lit;
            /// <summary>What each folder holds of it, for the charts on show: whoever draws them takes it.</summary>
            public FileTree.LitFolders InFolders;
        }

        /// <summary>A search as it was asked: what is in the box, where, and in which order.</summary>
        readonly struct Asking
        {
            internal readonly string Text;
            internal readonly Lazy<NameSearch.FolderScope> Within;
            internal readonly NameSearch.Order Order;
            internal readonly bool Descending;
            readonly int _folder, _sizeFormat;

            internal Asking(SearchView view)
            {
                Text = view.Asked();
                Within = view._within;
                Order = view.Order;
                Descending = view.Descending;
                _folder = view._scope;
                _sizeFormat = view._sizeFormat;
            }

            internal bool SameButOrder(Asking other) =>
                Text == other.Text && _folder == other._folder && _sizeFormat == other._sizeFormat;
        }

        /// <summary>So many rows are there with the first answer; the whole order follows.</summary>
        const int FirstFew = 500;

        readonly MainWindow _main;
        readonly DependencyObject _page;
        readonly SearchBox _box;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly TypingPace _typing;
        readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        LazyRows<Row> _rows = NoRows;
        CancellationTokenSource _cts, _rest;
        Task _gathering = Task.CompletedTask;
        Key _resultKey;
        bool _syncing;

        // what is shown
        Asking _shown;
        FileTree _tree;
        int _version;
        NameSearch.Query _query;
        List<int> _hits;       // the first few, then all of them
        int _total;
        long _largest;
        Found _found;
        /// <summary>The scan's names as one string, held on to while the search is a regular expression (so that it is
        /// not made again at every key pressed), and let go of with it.</summary>
        NameSearch.NameText _text;

        // what is searched
        Lazy<NameSearch.FolderScope> _within;
        FileTree _scopeTree;
        int _scope = -1, _scopeVersion, _sizeFormat;
        FileDateStyle _fileDates;

        static LazyRows<Row> NoRows => new LazyRows<Row>(0, null, null);

        /// <summary>Something else was found, or everything that was found has been counted.</summary>
        internal event Action FoundChanged;
        /// <summary>Other rows are chosen.</summary>
        internal event Action Chosen;
        /// <summary>The page shows its folders instead, with what is chosen here marked in them.</summary>
        internal event Action FoldersWanted;
        /// <summary>The scan as the charts on show draw it; null while there is none.</summary>
        internal Func<FileTree> Drawn;

        /// <param name="page">The page the list is on, whose bar moves while it searches.</param>
        /// <param name="box">The box of the page, in the row under the title.</param>
        internal SearchView(MainWindow main, DependencyObject page, SearchBox box)
        {
            _main = main;
            _page = page;
            _box = box;
            _typing = new TypingPace(200, Run);
            InitializeComponent();
            IEnumerable<string> Texts(Func<Row, string> text) => GridColumns.Sample(Math.Min(FirstFew, _rows.Count)).Select(i => text(_rows[i]));
            _columns = new GridColumns(List, "search")
                .Add(NameColumn, "name", min: 150, max: 420, texts: () => Texts(r => r.Name), pad: 22 + 28)   // + the icon
                .Add(SizeColumn, "size", min: 74, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true)
                .Add(AgeColumn, "age", min: 90, max: 212, texts: () => ExploreView.LongestChanges().Concat(Texts(r => r.AgeText))).Fill(NameColumn).GiveWay(AgeColumn);
            // the column headers sort too, in step with the choice over the list
            _sort = new HeaderSort(List, (key, descending) => Arrange())
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(AgeColumn, "age", descendingFirst: true);
            Filters.Own = FillFilters;
            List.PicksChanged += () => Chosen?.Invoke();
            List.FilesDragged = () => { if (Current) FileDrag.Start(List, _tree, PickedNodes()); };
            List.SetValue(ItemMenu.PickedProperty, new Func<(FileTree, IList<int>)>(() => Current ? (_tree, PickedNodes()) : default));
            _box.PreviewKeyDown += Box_PreviewKeyDown;
            _box.LostKeyboardFocus += Box_LostKeyboardFocus;
            // a search left on screen with results for a moment is one worth offering again
            _settle.Tick += (s, e) => Used();
        }

        public void Detach()
        {
            Stop();
            _columns.Detach();
            _box.PreviewKeyDown -= Box_PreviewKeyDown;
            _box.LostKeyboardFocus -= Box_LostKeyboardFocus;
            _text = null;
        }

        void Stop()
        {
            _typing.Stop();
            _settle.Stop();
            _cts?.Cancel();
            _rest?.Cancel();
            _resultKey = Key.None;
        }

        // ------------------------------------------------------------------ what is asked

        /// <summary>The search as asked: what is in the box - /between slashes/ when the .* button makes it a regular
        /// expression, so that it is one again wherever it is typed or offered next.</summary>
        string Asked() => Asked(_box);
        internal static string Asked(SearchBox box)
        {
            string text = box.Text.Trim();
            return box.RegexEnabled && text.Length > 0 && !Slashed(text) ? "/" + text + "/" : text;
        }

        static bool Slashed(string text) => text.Length > 2 && text[0] == '/' && text[text.Length - 1] == '/';

        /// <summary>The search is being used (a result opened, Enter, sent to Rename...): it goes to the recent ones.</summary>
        void Used()
        {
            _settle.Stop();
            RecentSearches.Add(_shown.Text);
        }

        /// <summary>What is in the box changed: the search follows once the typing pauses.</summary>
        internal void Typed()
        {
            _kept = default;
            Stop();
            if (string.IsNullOrWhiteSpace(_box.Text) || _box.InvalidQuery) Run();
            else _typing.Start();
        }

        /// <summary>What is in the box is searched for now.</summary>
        internal void Ask() => Run();

        /// <summary>Searches again where the scan, the folder or the way sizes are written is another one.</summary>
        internal void Follow(int folder)
        {
            var t = AppState.I.Tree;
            bool datesChanged = _fileDates != Settings.Current.FileDates;
            _fileDates = Settings.Current.FileDates;
            if (t == _scopeTree && folder == _scope && (t == null || t.Version == _scopeVersion) && _sizeFormat == Format.SizeFormatKey)
            {
                if (!datesChanged) return;
                List.Items.Refresh();   // the same rows in the same order, their dates written another way
                _columns.ContentChanged();
                return;
            }
            if (_tree != null && PicksReady && List.PickedCount is > 0 and <= 5000)
                _kept = (PickedNodes().Select(_tree.GetPath).ToArray(), t?.Target != _tree.Target || t == _scopeTree && t.Version == _scopeVersion ? -1 : List.PickedPlaces().First());
            if (t != _scopeTree)
            {
                Stop();
                Clear();   // the rows belong to the scan before
                _text = null;
            }
            _scopeTree = t;
            _scope = folder;
            _scopeVersion = t?.Version ?? 0;
            _sizeFormat = Format.SizeFormatKey;
            _within = t == null || folder == t.Root ? null : new Lazy<NameSearch.FolderScope>(() => NameSearch.FolderScope.ForFolder(t, folder));
            if (t != null) SizeColumn.Header = Words.Get(t.Metric == SizeMetric.Logical ? "Size" : "On disk");
            _sort.UpdateHeaders();
            if (!_typing.IsEnabled && _box.Text.Trim().Length > 0) Run();   // (what is still being typed will use the new scan and folder)
        }

        (string[] Paths, int At) _kept;   // what was chosen before the scan changed, and where the first of it stood; -1: only the place is another one

        void Clear()
        {
            _hits = null;
            _found = null;
            _total = 0;
            _tree = null;
            _shown = default;
            Time.Search(null);
            ActiveFilters.ShowNone();
            Summary.Text = "";
            List.ItemsSource = _rows = NoRows;
            FoundChanged?.Invoke();
        }

        /// <summary>The order asked for: the column whose header was clicked, or the choice over the list, else the best match.</summary>
        NameSearch.Order Order => SortFolder.IsChecked == true ? NameSearch.Order.Folder
            : _sort.Key == "size" ? NameSearch.Order.Size : _sort.Key == "age" ? NameSearch.Order.Changed
            : _sort.Key == "name" ? NameSearch.Order.Name : NameSearch.Order.Best;

        // (the folder has no header of its own to turn its order round)
        bool Descending => SortFolder.IsChecked == true ? _foldersDown : _sort.Descending;
        bool _foldersDown;

        /// <summary>The choices of the order in the Options, with both ways round, as every list has them.</summary>
        internal void AddOrders(PageMenu menu)
        {
            Orders.AddTo(menu.Items);
            if (Order == NameSearch.Order.Best) return;
            void Turn(bool descending)
            {
                if (SortFolder.IsChecked == true) _foldersDown = descending;
                else _sort.Set(_sort.Key, descending);
                Arrange();
            }
            menu.Line();
            menu.Choice(Words.Get("Largest, newest or Z first"), Descending, () => Turn(true));
            menu.Choice(Words.Get("Smallest, oldest or A first"), !Descending, () => Turn(false));
        }

        void Order_Checked(object sender, RoutedEventArgs e)
        {
            if (_syncing || _sort == null) return;
            _foldersDown = false;
            string key = (string)((RadioButton)sender).Tag;
            _syncing = true;
            _sort.Set(_sort.HasKey(key) ? key : null, descending: key is "size" or "age");
            _syncing = false;
            if (IsLoaded) Run();
        }

        // a header was clicked: the choice over the list says the same, or the name of the column where it has no word for that order
        void Arrange()
        {
            if (_syncing) return;
            _syncing = true;
            if (_sort.Key != null)
                foreach (RadioButton choice in Orders.Choices)
                    choice.IsChecked = Equals(choice.Tag, _sort.Key) && (_sort.Descending == (_sort.Key != "name"));
            if (_sort.Key != null && Orders.Chosen.Length == 0) Orders.ShowValue(_sort.Header);
            _syncing = false;
            Run();
        }

        // ------------------------------------------------------------------ searching

        async void Run()
        {
            _typing.Stop();
            _cts?.Cancel();
            _rest?.Cancel();
            var t = AppState.I.Tree;
            var q = _box.ReadQuery();
            var asking = new Asking(this);
            if (t == null || q.IsEmpty || q.Problem != null)
            {
                _text = null;
                Show(t, null, 0, TimeSpan.Zero, q, null, asking);
                return;
            }
            using var loading = Loading.Begin(_page, Words.Get("Searching file names"));
            using var cts = _cts = new CancellationTokenSource();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int total = 0;
            List<int> hits;
            NameSearch.NameText text = null;
            string problem = null;
            var took = TimeSpan.Zero;   // the search alone: what a busy window adds to it is not part of it
            try
            {
                hits = await Task.Run(() =>
                {
                    var search = System.Diagnostics.Stopwatch.StartNew();
                    var found = NameSearch.FindIn(t, asking.Within?.Value, q, NameSearch.Kind.All, FirstFew, out total, out text,
                        cts.Token, asking.Order, asking.Descending);
                    took = search.Elapsed;
                    return found;
                }, cts.Token);
            }
            catch (OperationCanceledException)
            {
                _typing.Took(clock.ElapsedMilliseconds, finished: false);
                return;
            }
            catch (TimeoutException ex)
            {
                hits = null;
                problem = Words.Get(ex.Message) + " " + Words.Get("Try a simpler one.");
            }
            finally { if (_cts == cts) _cts = null; }
            if (cts.IsCancellationRequested || !ReferenceEquals(t, AppState.I.Tree))
            {
                _typing.Took(clock.ElapsedMilliseconds, finished: false);
                return;
            }
            _text = text;
            Show(t, hits, total, took, q, problem, asking);
            _typing.Took(clock.ElapsedMilliseconds);   // with the list laid out: the next key waits as long, if it is long
#if TESTS
            ListsShown++;
#endif
            if (total > 0) _gathering = Gather();
        }

        /// <summary>Whether the list is the answer to a search, and not still waiting for the first one.</summary>
        internal bool Answered => _query?.IsEmpty == false;

#if TESTS
        /// <summary>For --typing-times: the list on show is the one for these words, and nothing more waits.</summary>
        internal bool ShowsResultsFor(string words) => !_typing.IsEnabled && _cts == null && _shown.Text == words.Trim();
        internal int ListsShown { get; private set; }
        internal Task GatheringForTest => _gathering;
        internal int TotalForTest => _total;
#endif

        /// <summary>All that was found, in the order of the list, for whoever needs it away from the window.  What is on screen
        /// stays first, also among equals.</summary>
        Func<CancellationToken, List<int>> AllMatches()
        {
            var first = _hits;
            if (first.Count == _total) return _ => first;
            var tree = _tree;
            var query = _query;
            var asking = _shown;
            return stop =>
            {
                var all = NameSearch.FindIn(tree, asking.Within?.Value, query, NameSearch.Kind.All, int.MaxValue, out _, stop, asking.Order, asking.Descending);
                NameSearch.KeepFirst(first, all);
                return all;
            };
        }

        /// <summary>Puts all that was found in order, and counts what it comes to: right after its first rows are shown, away from
        /// the window, and given up at the next key.</summary>
        async Task Gather()
        {
            using var stop = _rest = new CancellationTokenSource();
            var token = stop.Token;
            var tree = _tree;
            var read = AllMatches();
            using var activity = Loading.Begin(_page, Words.Get("Ordering the remaining search results"), delayBar: true);
            var drawn = Drawn?.Invoke();
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Loaded);   // (it takes every processor, and drawing the rows beside it took three times as long)
                token.ThrowIfCancellationRequested();
                var (all, found) = await Task.Run(() =>
                {
                    var matches = read(token);
                    var weighed = Weigh(tree, matches, token);
                    if (drawn?.Source == tree) weighed.InFolders = new FileTree.LitFolders(drawn, weighed.Lit, token);
                    return (matches, weighed);
                }, token);
                if (token.IsCancellationRequested || !Current) return;
                bool pending = !PicksReady;
                _hits = all;
                _found = found;
                Summary.Text = found.Summary;
                _largest = tree.MetricOf(found.Largest);
                // rows looked at before their turn came (a jump to the end within these moments), and bars drawn beside another largest one
                _rows.Each(row => row.Settle(row.Place >= FirstFew));
                PickAgain(tree, all);
                if (pending && List.PickedCount == 1) Chosen?.Invoke();
                FoundChanged?.Invoke();
            }
            catch (OperationCanceledException) { }
            catch (TimeoutException ex) { _main.Toast(Words.Get(ex.Message), kind: NoteKind.Problem); }
            finally { if (_rest == stop) _rest = null; }
        }

        /// <summary>After a refresh or a removal: what was chosen before is chosen again, or what stands in its place now.</summary>
        void PickAgain(FileTree tree, List<int> all)
        {
            var (paths, at) = _kept;
            _kept = default;
            if (paths == null || List.PickedCount > 0 || all.Count == 0) return;
            var places = LargestFilesView.PlacesOf(tree, all, paths.Select(path => AppState.I.Find(tree, path)).ToArray());
            if (places.Count == 0 && at < 0) return;
            List.PickOne(places.Count > 0 ? places[0].From : Math.Min(at, all.Count - 1));
            if (places.Count > 0) List.Pick(places);
            List.ScrollIntoView(List.SelectedItem);
            if (List.IsKeyboardFocusWithin) _main.KeysToRow(List);
        }

        /// <summary>What was found comes to so much.  What lies in a folder that was found too is counted with it, once.</summary>
        internal static Found Weigh(FileTree t, List<int> matches, CancellationToken stop)
        {
            var found = new Found { Lit = new BitArray(t.Count) };
            var lit = found.Lit;
            var sizes = t.MetricArray;
            var inside = new Stack<int>();
            long largest = -1;
            long[] kinds = new long[(int)FileCategory.Folder + 1], top = new long[12];
            bool many = matches.Count >= 50000;
            void CountKind(int node, long bytes)
            {
                if (bytes != 0) kinds[(int)FileTypes.Of(t, node)] += bytes;
            }
            void Rank(long bytes)
            {
                if (bytes <= top[top.Length - 1]) return;
                int at = top.Length - 1;
                for (; at > 0 && top[at - 1] < bytes; at--) top[at] = top[at - 1];
                top[at] = bytes;
            }
            for (int i = 0; i < matches.Count; i++)
            {
                if ((i & 32767) == 0) stop.ThrowIfCancellationRequested();
                int node = matches[i];
                lit[node] = true;
                long bytes = sizes[node];
                found.Bytes += bytes;
                if (t.IsDir(node))
                {
                    found.Folders++;
                    inside.Push(node);
                }
                else
                {
                    found.Files++;
                    Rank(bytes);
                    if (!many) CountKind(node, bytes);
                }
                if (bytes > largest) (largest, found.Largest) = (bytes, node);
            }
            // The categories take most of the time for a broad search. Only the bitmap above is
            // shared between adjacent files. Count the kinds in independent ranges.
            if (many)
            {
                const int block = 16384;
                Parallel.For(0, (matches.Count - 1) / block + 1, new ParallelOptions { CancellationToken = stop },
                    () => new long[kinds.Length],
                    (part, state, local) =>
                    {
                        int end = (int)Math.Min(matches.Count, (long)(part + 1) * block);
                        for (int i = part * block; i < end; i++)
                        {
                            int node = matches[i];
                            long bytes = sizes[node];
                            if (bytes != 0 && !t.IsDir(node))
                                local[(int)FileTypes.OfFile(t.Names, t.WideNames, t.NameStart[node], t.NameLen[node])] += bytes;
                        }
                        return local;
                    },
                    local => { lock (kinds) for (int i = 0; i < kinds.Length; i++) kinds[i] += local[i]; });
            }
            // Every child has one parent. When a folder already includes a match,
            // remove the extra bytes. Its files were counted or queued above.
            while (inside.Count > 0)
            {
                stop.ThrowIfCancellationRequested();
                int folder = inside.Pop();
                for (int i = t.ChildStart[folder], end = i + t.ChildCount[folder]; i < end; i++)
                {
                    if ((i & 32767) == 0) stop.ThrowIfCancellationRequested();
                    int child = t.ChildList[i];
                    if (lit[child]) { found.Bytes -= sizes[child]; continue; }
                    lit[child] = true;
                    if (t.IsDir(child)) inside.Push(child);
                    else CountKind(child, sizes[child]);
                }
            }
            (found.Kinds, found.Top) = (kinds, top);
            return found;
        }

        // ------------------------------------------------------------------ what is shown

        /// <summary>The scan is still the one the list is of.</summary>
        internal bool Current => _tree != null && _tree == AppState.I.Tree && _tree.Version == _version;
        internal bool Any => _total > 0;
        internal Found Everything => _found;
        internal FileTree Tree => _tree;
        long Largest => _largest;

        /// <summary>"219 found"; nothing while there is nothing.</summary>
        internal string FoundText => _total == 0 ? "" : string.Format(Words.Get("{0} found"), _total.ToString("N0"));

        void Show(FileTree t, List<int> hits, int total, TimeSpan time, NameSearch.Query q, string problem, Asking asking)
        {
            bool same = asking.SameButOrder(_shown), sorted = same && total > 0 && total == _total && Current && t == _tree;
            int chosen = sorted && List.PickedCount == 1 && PickedNodes() is { Count: 1 } one ? one[0] : -1;
            _shown = asking;
            _query = q.WithoutPathCache();
            _tree = t;
            _version = t?.Version ?? 0;
            _hits = hits;
            _total = total;
            _found = null;
            _largest = 0;
            if (total > 0)
                foreach (int node in hits) _largest = Math.Max(_largest, t.MetricOf(node));
            // (a row beyond the first few says what it is once the whole order is there: Gather)
            List.ItemsSource = _rows = total == 0 ? NoRows : new LazyRows<Row>(total, i => new Row(this, i), row => row.Place);
            if (chosen >= 0 && hits.IndexOf(chosen) is var place && place >= 0) List.PickOne(place);   // (another order of the same answer)
            if (!sorted) _columns.ContentChanged(sameList: same);
            problem ??= q.Problem;
            bool searched = !q.IsEmpty;
            Summary.Text = searched && problem == null ? string.Format(Words.Get("{0} found"), total.ToString("N0")) : "";
            Summary.ToolTip = q.IsRegex && _box.PatternNotice != null ? Words.Get(_box.PatternNotice)
                : Settings.Current.ExploreFilter.Active ? Words.Get("Search also finds what the filters of Disk usage leave out.") : null;
            ShowHint(t, q, searched, problem);
            if (searched)
            {
                Filters.On = FileSearch.ShowQuery(_box, ActiveFilters, Write, Time, t != null && problem == null ? time : null, keepWords: true);
                ActiveFilters.Say(problem == null ? ToolList.Count(total, "item", "items") : "", _box.PatternNotice);
            }
            else
            {
                Time.Search(null);
                Filters.On = 0;
                ActiveFilters.ShowNone();
            }
            _settle.Stop();
            if (total > 0) _settle.Start();
            FoundChanged?.Invoke();
            var key = _resultKey;
            _resultKey = Key.None;
            if (key != Key.None && total > 0 && IsVisible) GoToResults();
        }

        void ShowHint(FileTree t, NameSearch.Query q, bool searched, string problem)
        {
            // (nothing is said before the first answer is there)
            Hint.Visibility = _total == 0 && searched ? Visibility.Visible : Visibility.Collapsed;
            if (_total > 0 || !searched) return;
            bool scanning = t?.LiveSession != null;
            HintTitle.Text = Words.Get(problem != null ? NoMatches.Faulty : scanning ? "No matches yet" : NoMatches.NoneFound);
            HintText.Text = problem ?? Words.Get(scanning ? "Matches appear as the scan finds them." : NoMatches.WhyNone(q));
            // Nothing found, and what was typed reads like the other kind of search: a regular expression typed as words
            // (\d, ^, [ ...: as words a backslash is a folder and a | is "either", which such a pattern seldom is), or *.mp4
            // typed with .* on.  One click searches that way.
            string typed = _box.Text.Trim();
            bool asRegex = !q.IsRegex && typed.IndexOfAny(new[] { '\\', '^', '$', '[', '(', '{', '|', '+' }) >= 0;
            bool asWords = q.IsRegex && !Slashed(typed) && problem != null && typed.IndexOfAny(new[] { '*', '?' }) >= 0 && typed.IndexOfAny(new[] { '\\', '(', '[', '|' }) < 0;
            OtherWay.Visibility = asRegex || asWords ? Visibility.Visible : Visibility.Collapsed;
            OtherWay.Content = Words.Get(asRegex ? "Try as a regular expression" : "Try as a wildcard pattern");
            OtherWay.Tag = asRegex;
        }

        /// <summary>The other kind of search the hint offers: the .* button switched on (or off), and searched again.</summary>
        void OtherWay_Click(object sender, RoutedEventArgs e)
        {
            _box.RegexEnabled = (bool)OtherWay.Tag;
            _box.Focus();
        }

        // ------------------------------------------------------------------ the keyboard

        /// <summary>Down and Enter in the box go to the results; there, Enter opens.</summary>
        void Box_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Down && e.Key != Key.Enter || !IsVisible) return;
            e.Handled = true;
            if (_typing.IsEnabled || _cts != null)
            {
                _resultKey = e.Key;
                if (_typing.IsEnabled) Run();
            }
            else if (_total > 0) GoToResults();
        }

        void Box_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => _resultKey = Key.None;

        void GoToResults()
        {
            List.SelectedIndex = Math.Max(0, List.SelectedIndex);
            List.ScrollIntoView(List.SelectedItem);
            List.UpdateLayout();
            (List.ItemContainerGenerator.ContainerFromIndex(List.SelectedIndex) as ListViewItem)?.Focus();
        }

        void List_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var keys = Keyboard.Modifiers;
            var nodes = e.Key == Key.Enter || e.Key == Key.Delete || ItemMenu.IsKey(e) ? PickedNodes() : null;
            if (nodes != null && !PicksReady) { e.Handled = true; return; }
            if (e.Key == Key.Escape || e.Key == Key.Up && keys == 0 && List.SelectedIndex == 0) _box.Focus();
            else if (e.Key == Key.Enter && keys == 0 && nodes.Count == 1) Open(nodes[0]);
            else if (e.Key == Key.Enter && keys == 0 && nodes.Count > 1)   // (as in the list of folders)
            {
                if (Current && nodes.Count <= ExploreView.MostOpened && !nodes.Any(_tree.IsDir))
                    foreach (int node in nodes) Open(node);
            }
            else if (e.Key == Key.Delete && nodes.Count > 0 && Current)
            {
                Used();
                if (keys == ModifierKeys.Shift) Actions.DeletePermanently(_main, _tree, nodes);
                else Actions.Recycle(_main, _tree, nodes);
            }
            else if (nodes == null || !Current || !ItemMenu.OnKey(e, _main, _tree, nodes)) return;
            e.Handled = true;
        }

        // ------------------------------------------------------------------ what is chosen, and what is done with it

        // Never offer only the first page of a selection, or use the file
        // previously selected on the chart for a row that is still loading.
        internal bool PicksReady => List.LastPicked < (_hits?.Count ?? 0);

        /// <summary>What is chosen, in list order, once every chosen file is known.</summary>
        internal IList<int> PickedNodes() => List.PickedFrom(_hits);

        void Folders_Click(object sender, RoutedEventArgs e) => ShowFolders();

        internal void ShowFolders()
        {
            if (_total > 0) Used();
            FoldersWanted?.Invoke();
        }

        /// <summary>A file opens in its program, as in the list of folders; a folder is shown there.</summary>
        internal void Open(int node)
        {
            if (!Current) return;
            Used();
            if (_tree.IsDir(node)) FoldersWanted?.Invoke();
            else Actions.Open(_tree.GetPath(node));
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && ListSelection.ItemAt(List, e)?.Content is Row { Node: >= 0 } row) Open(row.Node);
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var menu = ListSelection.ItemAt(List, e) == null && e.CursorLeft >= 0 ? null : ChosenMenu();
            if (menu == null) e.Handled = true;
            else List.ContextMenu = menu;
        }

        /// <summary>What can be done with what is chosen; null for nothing.</summary>
        internal ContextMenu ChosenMenu()
        {
            var nodes = Current ? PickedNodes() : new List<int>();
            if (nodes.Count == 0) return null;
            return ItemMenu.For(_main, _tree, nodes, m =>
            {
                if (nodes.Count == 1) m.Add(Words.Get("Show in folders"), ShowFolders, "IcFolderOpen");
            }, map: true);
        }

        void Send(List<int> nodes, bool move)
        {
            if (nodes.Count == 0) { _main.Toast(Words.Get("No matching files.")); return; }
            Used();
            if (move) _main.MoveFiles(_tree, nodes);
            else _main.RenameFiles(_tree, nodes);
        }

        /// <summary>"All matches": renames, moves or exports all that was found.</summary>
        internal void OfferAll(Button at)
        {
            if (!Current || _total == 0) return;
            // only folders, by the choice, by folder: in the search, or because nothing else was found
            bool folders = _query.Extra?.Any(group => group.All(term => term.Kind == NameSearch.TermKind.Folders && !term.Not)) == true || _found != null && _found.Files == 0;
            var tree = _tree;
            async void Take(bool move)
            {
                if (await AllAsync(move ? Words.Get("Gathering files to move") : Words.Get("Gathering items to rename")) is List<int> all && tree == _tree)
                    Send(all.FindAll(node => tree.IsDir(node) == folders), move);
            }
            ListSelection.ResultMenu(at, () => Take(false), folders ? null : () => Take(true), SaveAll);
        }

        internal void SaveAll()
        {
            if (Current && _total > 0) _ = ExploreView.SaveMatches(_main, _tree, _total, AllMatches());
        }

        /// <summary>All that was found once it is in order; null when the wait was given up or something else was asked meanwhile.</summary>
        async Task<List<int>> AllAsync(string doing)
        {
            var shown = _rows;
            var gathering = _gathering;
            using var stop = new CancellationTokenSource();
            await Task.WhenAny(gathering, Task.Delay(200));
            using (gathering.IsCompleted ? null : _main.ShowBusy("explore", doing, stop.Cancel, Words.Get("Stop"), minimize: false))
                await Task.WhenAny(gathering, Task.Delay(Timeout.Infinite, stop.Token));
            return !stop.IsCancellationRequested && shown == _rows && Current && _hits.Count == _total ? _hits : null;
        }

#if TESTS
        /// <summary>What is in the box, searched for before this returns.</summary>
        internal void SearchNow()
        {
            Stop();
            var t = AppState.I.Tree;
            var q = _box.ReadQuery();
            var asking = new Asking(this);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var hits = NameSearch.FindIn(t, _within?.Value, q, NameSearch.Kind.All, FirstFew, out int total, CancellationToken.None, asking.Order, asking.Descending);
            Show(t, hits, total, clock.Elapsed, q, null, asking);
            if (total > 0) _gathering = Gather();
        }
#endif
    }
}
