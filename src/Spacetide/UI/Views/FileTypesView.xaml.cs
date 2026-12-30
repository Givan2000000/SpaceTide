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
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The files of a kind or with an extension, summed up.</summary>
    sealed class TypeSum
    {
        internal FileCategory Kind;
        internal ulong Key;         // of the extension; see FileTypes.Of
        internal string Extension;  // as it is written; null for a whole kind, and for files without one that says anything
        internal bool Whole;        // the kind itself, or what is left of it (More)
        internal int More;          // stands for this many extensions that are not listed
        internal long Bytes;
        internal int Files;

        internal long Average => Bytes / Math.Max(1, Files);
        internal bool SameAs(TypeSum other) => other != null && Kind == other.Kind && Key == other.Key && Whole == other.Whole && More == 0 && other.More == 0;
        internal string Name => More > 0 ? string.Format(Words.Get("{0} more"), More.ToString("N0"))
            : Whole ? Words.Get(FileTypes.ShortName(Kind))
            : Extension != null ? "." + Extension
            : Words.Get(Key == 1 ? "(no extension)" : Key == 0 ? "(other)" : "(file system)");
    }

    /// <summary>One line of the list.  The texts are made as they are shown.</summary>
    public sealed class TypeRow : FixedRow
    {
        const double Reach = 0.45;   // of the row's width, for the largest

        readonly long _total, _largest;
        readonly bool _indented;

        internal TypeRow(TypeSum sum, int place, bool indented, bool open, long total, long largest)
        {
            (Sum, Place, _indented, _total, _largest) = (sum, place, indented, Math.Max(1, total), Math.Max(1, largest));
            Arrow = Visuals.Icon(open ? "IcChevronDown" : "IcChevronRight");
        }

        internal TypeSum Sum { get; }
        internal int Place { get; }
        public Geometry Arrow { get; }
        public Visibility ArrowVisibility => Sum.Whole && Sum.More == 0 ? Visibility.Visible : Visibility.Collapsed;
        public Thickness Indent => new Thickness(Sum.Whole && Sum.More == 0 ? 0 : _indented ? 42 : 4, 0, 6, 0);
        public string Name => Sum.Name;
        public override string ToString() => Name;
        public string Tip => Words.Get(FileTypes.Name(Sum.Kind));
        public FontWeight Weight => Sum.Whole && Sum.More == 0 ? FontWeights.SemiBold : FontWeights.Normal;
        public ItemSymbol Icon => ItemSymbol.File(Sum.Kind);
        public string KindText => Words.Get(FileTypes.ShortName(Sum.Kind));
        public string SizeText => Format.Bytes(Sum.Bytes);
        public string ShareText => Format.Percent(Sum.Bytes / (double)_total);
        public string FilesText => Sum.Files.ToString("N0");
        public string AverageText => Format.Bytes(Sum.Average);
        public FileCategory Kind => Sum.Kind;
        public int Depth => _indented ? 1 : 0;
        /// <summary>The size beside that of the largest line.</summary>
        public double Proportion => Sum.Bytes / (double)_largest;
        public double BarShare => Proportion * Reach;
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(Depth, Kind) : null;
        internal string Copied => string.Join("\t", Name, KindText, SizeText, ShareText, FilesText, AverageText);
    }

    /// <summary>What the scan, or an explicitly chosen folder of it, is made of: the kinds of file, and the extensions of each.</summary>
    public partial class FileTypesView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu
    {
        /// <summary>So many extensions of a kind are listed until the rest are asked for.</summary>
        const int FirstFew = 4;
        const string ListChoice = "types.list";   // beside the widths of the columns

        internal sealed class Agg
        {
            public long Bytes;
            public int Count;
            public int Sample;
        }

        /// <summary>For the files of the file system itself, which have names of its own; no extension is packed into this.</summary>
        const ulong FileSystemKey = 2;

        readonly MainWindow _main;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly Figure _largest = new Figure(Words.Get("Largest kind")), _most = new Figure(Words.Get("Most files")), _average = new Figure(Words.Get("Average file"));
        readonly HashSet<FileCategory> _open = new HashSet<FileCategory>(), _all = new HashSet<FileCategory>();   // kinds unfolded, and those with every extension
        List<TypeSum> _kinds = new List<TypeSum>(), _extensions = new List<TypeSum>();
        LazyRows<TypeRow> _rows = new LazyRows<TypeRow>(0, null, null);
        TypeSum _chosen;
        FileTree _tree;
        IList<int> _matching;   // the files the search finds, in no order; null without one
        long _bytes;            // what the shares are of: all of the location, searched or not
        int _files;
        Action _unwatch;
        CancellationTokenSource _lighting, _counting;
        readonly TypingPace _pace;
        readonly FileSearch _search;
        int _sizeFormat, _version = -1, _scope = -1;
        bool _filling, _unfolded;   // the largest kinds are unfolded once, then the user folds them

        internal FrameworkElement LocationControl => Locations;
        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Top = Top };

        public FileTypesView(MainWindow main)
        {
            _main = main;
            _pace = new TypingPace(250, () => Refresh(force: true));
            InitializeComponent();
            ShowItem.Icon = V.Icon("IcFile", 14, V.Res("Text2"));
            CopyExtensionMenu.Icon = V.Icon("IcText", 14, V.Res("Text2"));
            CopyRowMenu.Icon = V.Icon("IcCopy", 14, V.Res("Text2"));
            new FolderLines(List, NameColumn, i => i < _rows.Count && _rows[i].Indent.Left > 4 ? 1 : 0, 38, 11);
            // the files a row stands for are the only ones in color while the mouse rests on it, as after a click
            RowOnChart.Follow(List, row => row is TypeRow type && type.Sum.More == 0 && !type.Sum.SameAs(_chosen) ? type.Place : -1, PointAt, hold: true);
            _search = new FileSearch(main, Search, Filters, ActiveFilters, SearchTime, () => Refresh(force: true));
            Search.LeadsTo(List, () => _pace.IsEnabled || _counting != null);
            foreach (var figure in new[] { _largest, _most, _average }) Figures.Children.Add(figure);
            (ColumnFit.Load(ListChoice).Count > 0 ? ByExtension : ByKind).IsChecked = true;
            IEnumerable<string> Texts(Func<TypeRow, string> text) => GridColumns.Sample(_rows.Count).Select(i => text(_rows[i]));
            _columns = new GridColumns(List, "types")
                .Add(NameColumn, "ext", min: 170, max: 240, texts: () => Texts(r => r.Name), semiBold: true, pad: 22 + 66)
                .Add(BarColumn, "bar", min: 62)
                .Add(SizeColumn, "size", min: 78, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true)
                .Add(ShareColumn, "share", min: 60, max: 130, texts: () => Texts(r => r.ShareText))
                .Add(FilesColumn, "files", min: 60, max: 120, texts: () => Texts(r => r.FilesText))
                .Add(AverageColumn, "avg", min: 72, max: 120, texts: () => Texts(r => r.AverageText))
                .Add(KindColumn, "type", min: 80, max: 190, texts: () => Texts(r => r.KindText))
                .Fill(NameColumn).GiveWay(AverageColumn, KindColumn, FilesColumn);
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => ShowRows())
                .Column(NameColumn, "ext", descendingFirst: false)
                .Column(BarColumn, "bar", descendingFirst: true)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(ShareColumn, "share", descendingFirst: true)
                .Column(FilesColumn, "files", descendingFirst: true)
                .Column(AverageColumn, "avg", descendingFirst: true)
                .Column(KindColumn, "type", descendingFirst: false);
            _sort.Set("size", true);
            _columns.Choose(_sort, SizeColumn, column => column == KindColumn ? ByExtension.IsChecked == true : column != BarColumn || !ShareBars.BehindRows);
            Frame.Attach(List);
            Map.Closed += () => Panes.SideOpen = false;
            Map.Picked += ChooseTypeOf;
            Map.MenuOf = node => ItemMenu.For(_main, Map.Tree, new[] { node }, keys: false);
            Panes.SideChanged += ShowMap;
            Chosen.KindsNamed = () => true;   // (by the list)
            _unwatch = AppState.I.Watch(onData: () => { if (IsVisible) Activated(); });
        }

        /// <summary>Stops listening to the scan (the page is being replaced).</summary>
        public void Detach()
        {
            _counting?.Cancel();
            _search.Detach();
            _unwatch?.Invoke();
            _columns.Detach();
        }

        // ------------------------------------------------------------------ the page's own menu

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu, Words.Get("Large numbers and a map beside the list"));
            menu.Line();
            menu.AddExport(_main, null);
        }

        void ChooseFolder_Click(object sender, RoutedEventArgs e) => _main.OfferLocations(Locations, "types");

        void List_Checked(object sender, RoutedEventArgs e)
        {
            if (_sort == null) return;   // (the choice of the last time, while the page is made)
            if (ByExtension.IsChecked == true) ColumnFit.Save(ListChoice, new Dictionary<string, double> { ["extensions"] = 100 });
            else
            {
                Settings.Current.ColumnWidths.Remove(ListChoice);
                Settings.Current.Save();
            }
            _columns.ApplyChoice();
            if (!_columns.ShowsOrder) _sort.Set("size", true);
            // (a kind has no line of its own among the extensions; an extension has one in its kind)
            if (_chosen?.Whole == false) Choose(_chosen);
            else ShowRows();
        }

        // ------------------------------------------------------------------ the list

        /// <summary>False while the breakdown is being computed (used by the timing harness).</summary>
        public bool IsReady { get; private set; } = true;

        public void Activated() => Refresh(force: false);

        async void Refresh(bool force)
        {
            IsReady = false;
            try { await Count(force); }
            finally { IsReady = true; }
        }

        void Search_Changed(object sender, EventArgs e)
        {
            _pace.Stop();
            _counting?.Cancel();
            if (Search.InvalidQuery) Refresh(force: true);
            else _pace.Start();
        }

        async Task Count(bool force)
        {
            var t = AppState.I.Tree;
            Search.IsEnabled = t != null;
            Main.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            Empty.Visibility = t == null ? Visibility.Visible : Visibility.Collapsed;
            if (t == null)
            {
                Empty.Content = V.NeedScan(_main, "IcShapes", Words.Get("Nothing scanned yet"), Words.Get("Scan a drive to see which kinds of files take the most space."), "types");
                _tree = null;
                _matching = null;
                _search.Elapsed = null;
                _counting?.Cancel();
                Locations.SetTarget(null);
                return;
            }
            _columns.ApplyChoice();
            int scope = AppState.I.ExploreRoot;
            bool same = t == _tree && t.Version == _version && scope == _scope;
            if (!force && same && _sizeFormat == Format.SizeFormatKey) return;
            _pace.Stop();
            _tree = t;
            _version = t.Version;
            _sizeFormat = Format.SizeFormatKey;
            _scope = scope;
            Locations.SetFolder();
            SizeColumn.Header = Words.Get(t.Metric == SizeMetric.Logical ? "Size" : "On disk");
            _sort.UpdateHeaders();
            var found = new Dictionary<ulong, Agg>();
            IList<int> matching = null;
            string search = Search.Text.Trim();
            var query = Search.ReadQuery();
            string problem = query.Problem;
            using var loading = Loading.Begin(this, Words.Get("Counting files by type"));
            // (another folder, a newer scan or another search meanwhile: the answer to that is the one to show)
            _counting?.Cancel();
            var stop = (_counting = new CancellationTokenSource()).Token;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (problem == null)
                    await Task.Run(() =>
                    {
                        if (!query.IsEmpty) matching = LargestFilesView.Collect(t, scope, 0, (0, long.MaxValue), query, stop, out _, out _, int.MaxValue, sorted: false, system: true);
                        found = Aggregate(t, scope, new long[16], matching, stop);
                    }, stop);
            }
            catch (AggregateException ex) when (ex.Flatten().InnerExceptions.Any(error => error is System.Text.RegularExpressions.RegexMatchTimeoutException))
            {
                problem = NameSearch.Query.TooSlow;
            }
            catch (OperationCanceledException) { }
            _pace.Took(clock.ElapsedMilliseconds, finished: !stop.IsCancellationRequested);
            if (stop.IsCancellationRequested) return;
            _counting = null;
            _matching = problem == null ? matching : Array.Empty<int>();
            _search.Elapsed = problem == null && !query.IsEmpty ? clock.Elapsed : null;
            SumUp(t, found);
            bool filtered = search.Length > 0;
            _bytes = filtered ? t.MetricOf(scope) : _kinds.Sum(kind => kind.Bytes);
            _files = filtered ? t.Files[scope] : _kinds.Sum(kind => kind.Files);
            if (!_unfolded) foreach (var kind in _kinds.Take(3)) _open.Add(kind.Kind);
            _unfolded = true;
            ShowRows();
            ShowFigures();
            ShowSearch(query, problem);
            if (Panes.SideShown) Map.Show(t, scope);
            LightMap();
#if TESTS
            _countedFor = search;
            if (_chooseAfter != null) Choose(_kinds.Concat(_extensions).First(sum => sum.Name == _chooseAfter));
#endif
        }

#if TESTS
        /// <summary>Screenshots: --action "extensions" - the list of extensions - and/or, after a +, what is chosen: "Video", ".mp4".</summary>
        public void PrepareForRender(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            foreach (string part in action.Split('+'))
                if (part == "extensions") ByExtension.IsChecked = true;
                else _chooseAfter = part;
            Refresh(force: true);
        }
        string _chooseAfter;
        string _countedFor;
        /// <summary>For --typing-times: the table on show is the one for these words, and nothing more waits.</summary>
        internal bool ShowsResultsFor(string words) => !_pace.IsEnabled && _countedFor == words.Trim();
#endif

        /// <summary>What was asked, over the list as on Largest files, and the words where nothing is found.</summary>
        void ShowSearch(NameSearch.Query query, string problem)
        {
            _search.Show(_kinds.Sum(kind => kind.Files), _files);
            if (_kinds.Count == 0 && problem == null && _tree.LiveSession != null) Hint.Say(Words.Get("No matches yet"), Words.Get("Matches appear as the scan finds them."));
            else if (_kinds.Count == 0 && query.IsEmpty) Hint.Say(Words.Get("No files found"));
            else Hint.ShowSearch(_kinds.Count == 0, query, problem);
        }

        /// <summary>The extensions and the kinds they add up to, the largest first.</summary>
        void SumUp(FileTree t, Dictionary<ulong, Agg> found)
        {
            _extensions = found.Select(pair => new TypeSum
            {
                Key = pair.Key,
                Kind = pair.Key == FileSystemKey ? FileCategory.System : pair.Key <= 1 ? FileCategory.Other : FileTypes.Of(t, pair.Value.Sample),
                Extension = pair.Key > FileSystemKey ? t.GetExtension(pair.Value.Sample) : null,
                Bytes = pair.Value.Bytes,
                Files = pair.Value.Count,
            }).OrderByDescending(sum => sum.Bytes).ToList();
            _kinds = _extensions.GroupBy(sum => sum.Kind).Select(group => new TypeSum
            {
                Kind = group.Key, Whole = true, Bytes = group.Sum(sum => sum.Bytes), Files = group.Sum(sum => sum.Files),
            }).OrderByDescending(sum => sum.Bytes).ToList();
        }

        IEnumerable<TypeSum> Sorted(IEnumerable<TypeSum> sums)
        {
            IEnumerable<TypeSum> By<T>(Func<TypeSum, T> key, IComparer<T> order = null) =>
                _sort.Descending ? sums.OrderByDescending(key, order) : sums.OrderBy(key, order);
            switch (_sort.Key)
            {
                case "ext": return By(sum => sum.Name, StringComparer.CurrentCultureIgnoreCase);
                case "type": return By(sum => Words.Get(FileTypes.ShortName(sum.Kind)), StringComparer.CurrentCultureIgnoreCase);
                case "files": return By(sum => sum.Files);
                case "avg": return By(sum => sum.Average);
                default: return By(sum => sum.Bytes);
            }
        }

        /// <summary>The lines in their order: every extension, or the kinds with those of the unfolded ones under them.</summary>
        List<TypeSum> Lines()
        {
            if (ByExtension.IsChecked == true) return Sorted(_extensions).ToList();
            var lines = new List<TypeSum>();
            var ofKind = Sorted(_extensions).ToLookup(sum => sum.Kind);
            foreach (var kind in Sorted(_kinds))
            {
                lines.Add(kind);
                if (!_open.Contains(kind.Kind)) continue;
                int count = ofKind[kind.Kind].Count();
                bool all = _all.Contains(kind.Kind) || count <= FirstFew + 1;
                lines.AddRange(all ? ofKind[kind.Kind] : ofKind[kind.Kind].Take(FirstFew));
                if (all) continue;
                var rest = ofKind[kind.Kind].Skip(FirstFew).ToList();
                lines.Add(new TypeSum { Kind = kind.Kind, Whole = true, More = rest.Count, Bytes = rest.Sum(sum => sum.Bytes), Files = rest.Sum(sum => sum.Files) });
            }
            return lines;
        }

        /// <summary>Fills the list where it stands: what was chosen stays chosen, and the lines in sight stay there.</summary>
        void ShowRows()
        {
            if (_tree == null) return;
            bool byKind = ByExtension.IsChecked != true;
            NameColumn.Header = Words.Get(byKind ? "Kind" : "Extension");
            // (what the list is made of first: a narrow list has room for one of the two)
            string kinds = ToolList.Count(_kinds.Count, "kind", "kinds"), extensions = ToolList.Count(_extensions.Count, "extension", "extensions");
            Summary.Text = byKind ? kinds + ", " + extensions : extensions + ", " + kinds;
            ShortCount.Text = byKind ? kinds : extensions;
            ShortCount.ToolTip = Summary.Text;
            _sort.UpdateHeaders();
            var lines = Lines();
            long largest = lines.Count == 0 ? 1 : lines.Max(line => line.Bytes);
            var scroll = GridColumns.ScrollOf(List);
            double at = scroll?.VerticalOffset ?? 0;
            _filling = true;
            _rows = new LazyRows<TypeRow>(lines.Count, i => new TypeRow(lines[i], i, byKind, _open.Contains(lines[i].Kind), _bytes, largest), row => row.Place);
            List.ItemsSource = _rows;
            int chosen = lines.FindIndex(line => line.SameAs(_chosen));
            if (chosen >= 0) List.SelectedItem = _rows[chosen];
            _filling = false;
            if (at > 0)
            {
                List.UpdateLayout();
                scroll.ScrollToVerticalOffset(at);
            }
            _columns.ContentChanged();
            bool lost = chosen < 0 && _chosen != null;
            if (lost) _chosen = null;
            ShowChosen();
            if (lost) LightMap();
        }

        void ShowFigures()
        {
            if (_kinds.Count == 0)
            {
                foreach (var figure in new[] { _largest, _most, _average }) figure.ShowNone();
                return;
            }
            long total = _kinds.Sum(kind => kind.Bytes);
            int files = _kinds.Sum(kind => kind.Files);
            var inks = _kinds.Select(kind => (Brush)Visuals.CategoryBrush(kind.Kind)).ToArray();
            void Show(Figure figure, string value, TypeSum lit, string note, Func<TypeSum, double> bar)
            {
                figure.Show(value, note);
                figure.Picture.Bars(_kinds.Select(bar).ToArray(), _kinds.IndexOf(lit), inks: inks);
            }
            var (first, most, highest) = (_kinds[0], _kinds.OrderByDescending(kind => kind.Files).First(), _kinds.OrderByDescending(kind => kind.Average).First());
            Show(_largest, Format.Bytes(first.Bytes), first, Share(first, first.Bytes / (double)Math.Max(1, _bytes)), kind => kind.Bytes);
            Show(_most, most.Files.ToString("N0"), most, Share(most, most.Files / (double)Math.Max(1, _files)), kind => kind.Files);
            Show(_average, Format.Bytes(total / Math.Max(1, files)), highest, string.Format(Words.Get("{0}: {1} on average"), highest.Name, Format.Bytes(highest.Average)), kind => kind.Average);
        }

        /// <summary>"Video, 12% of C:\", or without the place where that has no room.</summary>
        string Share(TypeSum kind, double share) => kind.Name + ", " + Of(share) + "|" + kind.Name + ", " + Format.Percent(share);

        /// <summary>"12% of C:\", of the folder looked at.</summary>
        string Of(double share) => string.Format(Words.Get("{0} of {1}"), Format.Percent(share),
            _scope != _tree.Root ? _tree.ShownName(_scope) : _tree.IsSet ? Words.Get("all locations") : ExploreView.ShortName(_tree.Target));

        // ------------------------------------------------------------------ what is chosen

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_filling || !(List.SelectedItem is TypeRow row)) return;
            if (row.Sum.More > 0)
            {
                _all.Add(row.Sum.Kind);
                ShowRows();
                List.SelectedItem = _rows[row.Place];   // the first of those that came
                return;
            }
            _chosen = row.Sum;
            ShowChosen();
            LightMap();
        }

        void ShowChosen()
        {
            var sum = _chosen;
            int first = sum?.Whole == true && List.SelectedItem is TypeRow row ? row.Place : -1, last = first;
            while (last >= 0 && last + 1 < _rows.Count && _rows[last + 1].ArrowVisibility != Visibility.Visible) last++;
            Frame.Around(last > first ? first : -1, last);
            if (sum == null) Chosen.ShowPlace(_tree, _scope);
            else
            {
                double share = sum.Bytes / (double)Math.Max(1, _bytes);
                Chosen.Show(ItemSymbol.File(sum.Kind), sum.Name, sum.Whole ? null : Words.Get(FileTypes.ShortName(sum.Kind)), new Fact(Format.Bytes(sum.Bytes), Words.Get("On disk")),
                    new Fact(Of(share), share), new Fact(sum.Files.ToString("N0"), Words.Get("Files")), new Fact(Format.Bytes(sum.Average), Words.Get("Average")));
            }
            Map.Title = sum == null ? Words.Get("Where the files are") : string.Format(Words.Get("Where the files are: {0}"), sum.Name);
            Map.Lights = Words.Get(sum == null ? "In color: what is in the list" : "In color: what is chosen in the list");
        }

        bool CanShow => _chosen != null && (_chosen.Whole || _chosen.Extension != null);

        void Choose(TypeSum sum)
        {
            if (!sum.Whole && ByExtension.IsChecked != true)
            {
                _open.Add(sum.Kind);
                if (!Lines().Any(line => line.SameAs(sum))) _all.Add(sum.Kind);
            }
            _chosen = sum;
            ShowRows();
            V.ToTop(List, List.SelectedIndex, stay: true);
            LightMap();
        }

        /// <summary>A file of the map was clicked: its extension is chosen in the list.</summary>
        void ChooseTypeOf(int node)
        {
            if (_tree.IsDir(node)) return;
            ulong key = KeyOf(_tree, node, out _);
            if (_extensions.Find(sum => sum.Key == key) is TypeSum found) Choose(found);
        }

        static ulong KeyOf(FileTree t, int node, out FileCategory kind)
        {
            kind = FileTypes.Of(t, node, out ulong key);
            if (t.Has(node, NodeFlags.Metadata)) (kind, key) = (FileCategory.System, FileSystemKey);
            return key;
        }

        void ShowMap()
        {
            if (!Panes.SideShown || _tree == null) return;
            Map.Show(_tree, _scope);
            LightMap();
        }

        /// <summary>In color on the map: the files of what is chosen, or all that are counted.</summary>
        async void LightMap()
        {
            _lighting?.Cancel();
            if (_tree == null || !Panes.SideShown) return;
            var (t, scope, matching, chosen) = (_tree, _scope, _matching, _chosen);
            if (chosen == null)
            {
                Map.Light(matching);
                return;
            }
            _lighting = new CancellationTokenSource();
            var stop = _lighting.Token;
            IList<int> files = null;
            try { await Task.Run(() => files = FilesOf(t, scope, matching, chosen, stop), stop); }
            catch (OperationCanceledException) { return; }
            if (!stop.IsCancellationRequested) Map.Light(files);
        }

        void PointAt(int place)
        {
            if (place < 0 || place >= _rows.Count || _tree == null || !Panes.SideShown)
            {
                Map.Preview(null);
                return;
            }
            var (t, scope, matching, sum) = (_tree, _scope, _matching, _rows[place].Sum);
            Map.Preview(stop => FilesOf(t, scope, matching, sum, stop));
        }

        /// <param name="matching">Those the filter lets through; null for all of the location.</param>
        internal static IList<int> FilesOf(FileTree t, int scope, IList<int> matching, TypeSum sum, CancellationToken stop)
        {
            var all = new NameSearch.Query("");
            var files = matching ?? LargestFilesView.Collect(t, scope, sum.Key == FileSystemKey ? 0 : LargestFilesView.KindBit(sum.Kind), (0, long.MaxValue), all, stop, out _, out _, int.MaxValue, sorted: false, system: sum.Key == FileSystemKey);
            if (matching == null && sum.Whole) return files;
            var places = NameSearch.Matching(all, files.Count, (i, _) => KeyOf(t, files[i], out var kind) == sum.Key || sum.Whole && kind == sum.Kind, stop);
            for (int i = 0; i < places.Length; i++) places[i] = files[places[i]];
            return places;
        }

        // ------------------------------------------------------------------ keys, clicks and the menu

        void Fold(FileCategory kind)
        {
            if (!_open.Remove(kind)) _open.Add(kind);
            else _all.Remove(kind);
            ShowRows();
        }

        void Fold_Click(object sender, RoutedEventArgs e) => Fold(((TypeRow)((FrameworkElement)sender).DataContext).Sum.Kind);

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (!(List.SelectedItem is TypeRow row)) return;
            var mods = Keyboard.Modifiers;
            var key = Reading.Along(e.Key);
            bool open = _open.Contains(row.Sum.Kind);
            if (e.Key == Key.C && (mods == ModifierKeys.Control || mods == (ModifierKeys.Control | ModifierKeys.Shift))) Copy(mods != ModifierKeys.Control);
            else if (mods != ModifierKeys.None) return;
            else if (e.Key == Key.Enter) ShowInLargest();
            else if (ByExtension.IsChecked == true || key != Key.Right && key != Key.Left) return;
            else if (row.Sum.Whole && open == (key == Key.Left)) Fold(row.Sum.Kind);
            else if (!row.Sum.Whole && key == Key.Left) Choose(_kinds.Find(kind => kind.Kind == row.Sum.Kind));
            else return;
            e.Handled = true;
        }

        void Copy(bool fullRow)
        {
            if (List.SelectedItem is TypeRow row) Actions.CopyText(fullRow ? row.Copied : row.Name, _main);
        }

        void Copy_Click(object sender, RoutedEventArgs e) => Copy(false);
        void CopyRow_Click(object sender, RoutedEventArgs e) => Copy(true);

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (!e.Handled) e.Handled = !ToolList.PickRowAt(List, e);
            ShowItem.IsEnabled = CanShow;
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(List, e)?.Content is TypeRow) ShowInLargest();
        }

        void ShowInLargest_Click(object sender, RoutedEventArgs e) => ShowInLargest();

        /// <summary>The same folder on the page Largest files, with only these files.</summary>
        void ShowInLargest()
        {
            if (!CanShow) return;
            _main.ShowLargestFilesIn(_scope);
            _main.GetView<LargestFilesView>("files").ShowCounted(Search.Text.Trim(), Search.RegexEnabled, _chosen.Kind, _chosen.Extension);
        }

        /// <param name="matching">Only these files of the location; null for all.</param>
        internal static Dictionary<ulong, Agg> Aggregate(FileTree t, int scope, long[] cats, IList<int> matching = null, CancellationToken stop = default)
        {
            var map = new Dictionary<ulong, Agg>();
            var metric = t.MetricArray;
            var selection = matching != null ? null : NameSearch.FolderScope.ForFolder(t, scope);
            var reach = selection == null && matching == null && !t.AllReachable ? t.Reachable() : null;
            var nodes = selection?.Nodes;
            var bits = selection?.Bits;
            int end = matching?.Count ?? nodes?.Length ?? t.Count;
            if (end == 0) return map;
            int chunk = end < 65536 ? 4096 : 65536;
            var sync = new object();
            System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, end, chunk), new ParallelOptions { CancellationToken = stop },
                () => Tuple.Create(new Dictionary<ulong, Agg>(), new long[16]),
                (range, state, local) =>
                {
                    var lm = local.Item1;
                    var lc = local.Item2;
                    for (int i = range.Item1; i < range.Item2; i++)
                    {
                        int n = matching != null ? matching[i] : nodes == null ? i : nodes[i];
                        if (reach != null && !reach[n] || bits != null && (bits[n >> 5] & (1u << n)) == 0) continue;
                        var f = t.Flags[n];
                        if ((f & (NodeFlags.Directory | NodeFlags.LinkDuplicate)) != 0) continue;
                        long m = metric[n];
                        var c = FileTypes.Of(t, n, out ulong key);
                        if ((f & NodeFlags.Metadata) != 0) (c, key) = (FileCategory.System, FileSystemKey);
                        lc[(int)c] += m;
                        if (!lm.TryGetValue(key, out var a)) lm[key] = a = new Agg { Sample = n };
                        if (n < a.Sample) a.Sample = n;
                        a.Bytes += m;
                        a.Count++;
                    }
                    return local;
                },
                local =>
                {
                    lock (sync)
                    {
                        for (int i = 0; i < 16; i++)
                            cats[i] += local.Item2[i];
                        foreach (var kv in local.Item1)
                        {
                            if (!map.TryGetValue(kv.Key, out var a)) map[kv.Key] = a = new Agg { Sample = kv.Value.Sample };
                            if (kv.Value.Sample < a.Sample) a.Sample = kv.Value.Sample;
                            a.Bytes += kv.Value.Bytes;
                            a.Count += kv.Value.Count;
                        }
                    }
                });
            return map;
        }
    }
#if TESTS
    public partial class FileTypesView : IRenderPrep { }
#endif
}
