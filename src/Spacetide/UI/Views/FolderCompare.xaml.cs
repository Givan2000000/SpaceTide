using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Two folders side by side: every file of both on a line, what differs first, and what can be done about it.</summary>
    public partial class FolderCompare : UserControl, IInFolders
    {
        /// <summary>A file of both folders, or of one of them.</summary>
        public sealed class Line : FixedRow
        {
            readonly FolderCompare _page;
            internal readonly int At, Place;

            internal Line(FolderCompare page, int at, int place) => (_page, At, Place) = (page, at, place);

            FolderMatch Match => _page._match;
            FileTree Tree => Match.Tree;
            int LeftNode => Match.LeftFile(At);
            int RightNode => Match.RightFile(At);
            SameOrNot Is => Match.State(At);

            ItemSymbol Icon(int node) => node < 0 ? null : ItemSymbol.File(FileTypes.Of(Tree, node));
            string Size(int node) => node < 0 ? "" : Format.Bytes(Match.OnDisk(node));
            string Date(int node) => node < 0 ? "" : Format.Date(Tree.Modified[node]);

            public ItemSymbol LeftIcon => Icon(LeftNode);
            public ItemSymbol RightIcon => Icon(RightNode);
            public string Left => NameIn(_page._tree.GetPath(Match.Left), Tree, LeftNode);
            public string Right => NameIn(_page._tree.GetPath(Match.Right), Tree, RightNode);
            public string LeftFull => LeftNode < 0 ? null : Tree.GetPath(LeftNode);
            public string RightFull => RightNode < 0 ? null : Tree.GetPath(RightNode);
            public override string ToString() => LeftNode >= 0 ? Left : Right;
            public string LeftSize => Size(LeftNode);
            public string RightSize => Size(RightNode);
            public string LeftDate => Date(LeftNode);
            public string RightDate => Date(RightNode);
            public string State => MatchPicture.NameOf(Is);
            public string StateInk => Is == SameOrNot.Same ? "Text2" : "Text";
            public string StateTip => Is != SameOrNot.Same ? null : Words.Get(Match.IsUnread(At) ? "The same name, size and last change. The contents were not compared yet." : "The same contents") +
                (Match.IsLinked(LeftNode) || Match.IsLinked(RightNode) ? "\n" + Words.Get("This file has more than one name (hard links).") : "");
            public string Sign => Is switch { SameOrNot.Same => "=", SameOrNot.Changed => "≠", SameOrNot.OnlyLeft => Arrow(left: true), _ => Arrow(left: false) };
            public string SignInk => Is == SameOrNot.Changed ? "Warning" : StateInk;
            static string Arrow(bool left) => left != Reading.FromRight ? "←" : "→";   // (it points at the side that has the file)
            public double BarShare => 0;
            public double BarWithin => 0;
            public Brush BarInk => null;
            public string Spoken => (LeftNode >= 0 ? Left : Right) + ", " + State;
        }

        readonly Func<FolderMatch, bool, Task<bool>> _check;
        readonly MainWindow _main;
        readonly SearchBox _box;
        readonly DependencyObject _page;   // its loading bar is the one that runs
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly MatchPicture _bar = new MatchPicture(MatchPicture.Shape.Bar);
        FileTree _tree;   // the search's: the two folders are of it
        FolderMatch _match, _next;   // what is listed; the same two folders read again, while their list is put in order
        SameOrNot? _only;   // the lines asked for; null for all
        readonly LastAsked _filtering = new LastAsked();
        Loading _sorting;                  // a long list is being put in order
        int[] _order = Array.Empty<int>();
        MatchPicture.Tile[] _tiles, _all;  // the bar of what is listed, and of all files, while they are the same
        (FolderMatch, int) _allOf;
        List<(string To, FileTree Of, int[] Files)> _missing;   // worked out when it is asked for; null until then

        /// <param name="check">Reads the contents of the same files: <see cref="CheckContents"/>.</param>
        internal FolderCompare(Func<FolderMatch, bool, Task<bool>> check, MainWindow main, SearchBox box, DependencyObject page)
        {
            (_check, _main, _box, _page) = (check, main, box, page);
            InitializeComponent();
            _box.LeadsTo(List);
            _columns = new GridColumns(List, "compare-folders").Add(LeftName, "left", min: 120, max: 1600).Add(LeftSize, "left-size", min: 78, longest: GridColumns.LongSize).Add(LeftDate, "left-date").Add(StateColumn, "state", min: 110)
                .Add(RightName, "right", min: 120, max: 1600).Add(RightSize, "right-size", min: 78, longest: GridColumns.LongSize).Add(RightDate, "right-date");
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => Fill()).Column(LeftName, "left", false).Column(LeftSize, "left-size", true).Column(LeftDate, "left-date", true)
                .Column(StateColumn, "state", false).Column(RightName, "right", false).Column(RightSize, "right-size", true).Column(RightDate, "right-date", true);
            _sort.Set("state", false);
            _columns.Choose(_sort, StateColumn, column => true);
            foreach (var column in ((GridView)List.View).Columns) ((INotifyPropertyChanged)column).PropertyChanged += (s, e) =>
            {
                if (e.PropertyName != nameof(GridViewColumn.ActualWidth)) return;
                if (s == LeftName || s == RightName) PlaceHeads();
                else ShareRoom();   // (the names have what the others leave)
            };
            ((GridView)List.View).Columns.CollectionChanged += (s, e) => ShareRoom();
            List.SizeChanged += (s, e) => ShareRoom();
            _bar.Picked += Pick;
            _bar.Pointed += said => _bar.ToolTip = said;
            PathCopy.Keys(List, PickedPaths);
        }

        internal void Detach() => _columns.Detach();

        /// <param name="match">Two folders with their lines.</param>
        /// <param name="listed">What is done once their files are listed.</param>
        internal void Show(FileTree tree, FolderMatch match, TimeSpan took, Action listed = null)
        {
            TakeNext();
            Tell(null);
            (_tree, _match, _only, _order) = (tree, match, null, Array.Empty<int>());
            List.ItemsSource = null;   // (its rows are of the folders before)
            _bar.Show(null);
            Spent.Show(took);
            ShowFacts();
            Fill(listed);
        }

        /// <summary>The same two folders were read again: what was asked for and chosen stays.  What was listed stays too, until the new list is in order.</summary>
        internal void ShowAgain(FolderMatch now, TimeSpan took)
        {
            string chosen = List.SelectedItem?.ToString();
            if (_only != null && Count(now, _only.Value) == 0) _only = null;
            _next = now;
            Fill(() =>
            {
                Spent.Show(took);
                ShowFacts();
                if (chosen == null) return;
                int left = Files.FindByPath(Path.Combine(_tree.GetPath(_match.Left), chosen)), right = Files.FindByPath(Path.Combine(_tree.GetPath(_match.Right), chosen));
                int line = Array.FindIndex(_order, at => left >= 0 && _match.LeftFile(at) == left || right >= 0 && _match.LeftFile(at) < 0 && _match.RightFile(at) == right);
                if (line >= 0) Pick(_order[line]);
            });
        }

        /// <summary>What was read again counts from now on, also when its list is not in order yet.</summary>
        internal void TakeNext()
        {
            if (_next == null) return;
            List.ItemsSource = null;   // (its rows look into the lines that change here)
            _match.Take(_next);
            _next = null;
        }

        internal void Filter() => Fill();

        IEnumerable<string> IInFolders.OpenFolders => _match == null ? Array.Empty<string>() : new[] { _tree.GetPath(_match.Left), _tree.GetPath(_match.Right) };

        System.Windows.Threading.DispatcherTimer _told;

        /// <summary>Says over the list what just happened to it; null takes it back.</summary>
        /// <param name="passes">Nothing is to be done about it: it goes by itself.</param>
        internal void Tell(string text, bool warns = false, bool passes = false, string first = null, string action = null, Action act = null)
        {
            Note.Warns = warns;
            Note.Show(text, action, act, first);
            _told?.Stop();
            if (!passes) return;
            if (_told == null)
            {
                _told = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                _told.Tick += (s, e) => Tell(null);
            }
            _told.Start();
        }

        internal void UnitsChanged()
        {
            _columns.ContentChanged();
            ShareRoom();
            if (_match != null) ShowMatch();
        }

        internal FolderMatch Match => _match;

        /// <summary>Everything said about the two folders, again after their contents were checked.</summary>
        internal void ShowMatch()
        {
            ShowFacts();
            Fill();
        }

        void ShowFacts()
        {
            AlikeText.Text = string.Format(Words.Get("{0} alike"), FolderSets.Share(_match.Percent));
            States.Content = V.Segments<SameOrNot?>("compare-state", _only, only => { _only = only; Fill(); }, new[]
            {
                (Label: Counted("All {0}", _match.Files), Value: (SameOrNot?)null), (Counted("Same {0}", _match.Same), SameOrNot.Same), (Counted("Changed {0}", _match.Changed), SameOrNot.Changed),
                (Counted(MatchPicture.Side("Only left {0}", "Only right {0}"), _match.OnlyLeft), SameOrNot.OnlyLeft), (Counted(MatchPicture.Side("Only right {0}", "Only left {0}"), _match.OnlyRight), SameOrNot.OnlyRight),
            }.Where(choice => choice.Value == null || choice.Value == _only || Count(_match, choice.Value.Value) > 0).ToArray());
            Parts.Children.Clear();
            var legend = MatchPicture.Legend(_match.Kind);
            legend.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(legend, Dock.Right);
            Parts.Children.Add(legend);
            Parts.Children.Add(_bar);
            ShowHeads();
            Say(Same, _match);
            CheckBtn.Visibility = _match.Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Visibility = _match.Same > 0 ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Content = AddSame(second: true);
            int missing = _match.OnlyLeft > 0 ? _match.OnlyLeft : _match.OnlyRight;
            bool toRight = _match.OnlyLeft > 0 != Reading.FromRight;
            _missing = null;
            bool several = missing > 1 && SeveralFolders();
            CopyBtn.ContentTemplate = several ? (DataTemplate)FindResource("DropdownLabel") : null;
            CopyBtn.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            CopyBtn.Content = DuplicatesView.Copies(missing, toRight ? "Copy 1 missing file to the right" : "Copy 1 missing file to the left", toRight ? "Copy {0} missing files to the right" : "Copy {0} missing files to the left") + (several ? "" : "…");   // (the Copy / Move page asks once more)
        }

        static string Counted(string text, int count) => string.Format(Words.Get(text), count.ToString("N0"));

        static int Count(FolderMatch match, SameOrNot state) => state switch { SameOrNot.Same => match.Same, SameOrNot.Changed => match.Changed, SameOrNot.OnlyLeft => match.OnlyLeft, _ => match.OnlyRight };

        internal void ShowHeads()
        {
            ShowHead(LeftIcon, LeftPath, LeftAbout, _match.Left, _match.Files - _match.OnlyRight, _match.LeftOnDisk);
            ShowHead(RightIcon, RightPath, RightAbout, _match.Right, _match.Files - _match.OnlyLeft, _match.RightOnDisk);
        }

        void ShowHead(ItemIcon icon, PathText path, TextBlock about, int folder, int files, long bytes)
        {
            icon.Symbol = ItemSymbol.For(_tree, folder, "");
            path.Path = _tree.GetPath(folder);
            about.Text = ToolList.Count(files, "file", "files") + ", " + Format.Bytes(bytes);
        }

        /// <summary>What two folders have in common, and how that is known.</summary>
        internal static void Say(ChosenCard card, FolderMatch match)
        {
            if (match == null || match.Same == 0) card.Say(match == null ? null : Words.Get("No file is the same in both"));
            else card.Show(ItemSymbol.Sign("IcFiles", "Text"), match.Same == 1 ? Words.Get("1 same file") : string.Format(Words.Get("{0} same files"), match.Same.ToString("N0")),
                match.Unread == 0 ? Words.Get("Compared by their contents") : match.Unread == match.Same ? Words.Get("Compared by name, size and last change")
                    : string.Format(Words.Get("{0} of them compared only by name, size and last change"), match.Unread.ToString("N0")),
                new Fact(Format.Bytes(match.SameOnDisk), Words.Get(match.Linked > 0 ? "Frees" : "In each folder")),
                match.Linked == 0 ? null : new Fact(match.Linked.ToString("N0"), Words.Get("Hard links, no extra space")));
        }

        // ------------------------------------------------------------------ the lines

        FileTree Files => _match.Tree;

        static string NameIn(string folder, FileTree files, int node) => node < 0 ? "" : files.GetPath(node).Substring(folder.TrimEnd('\\').Length + 1);

        /// <summary>The lines asked for, in order.</summary>
        static int[] Asked(FileTree tree, FolderMatch match, SameOrNot? only, NameSearch.Query filter, string key, bool descending, CancellationToken stop)
        {
            var files = match.Tree;
            // Plain text may match the displayed size or day. Structured filters use the values directly.
            bool display = filter.ReadsText, readName = filter.ReadsName;
            var lines = NameSearch.Matching(filter, match.Lines, (line, regex) => (only == null || match.State(line) == only) &&
                (filter.IsEmpty || Matches(match.LeftFile(line), regex) || Matches(match.RightFile(line), regex)), stop);

            // (its size and its day can be typed as they are shown, too)
            bool Matches(int node, Regex regex)
            {
                if (node < 0) return false;
                string name = readName ? files.GetName(node) : "";
                long size = match.OnDisk(node), modified = files.Modified[node];
                return NameSearch.Matches(new NameSearch.Row
                {
                    Name = name, Text = display ? name + "\n" + Format.Bytes(size) + "\n" + Format.Date(modified) : null, Size = size, Modified = modified,
                    Folder = (filter.Asked & NameSearch.RowFacts.Path) == 0 ? null : FileTree.FolderOf(files.GetPath(node))
                }, filter, regex);
            }

            int sign = descending ? -1 : 1;
            bool right = key.StartsWith("right", StringComparison.Ordinal), bySize = key.EndsWith("size", StringComparison.Ordinal);
            int File(int line) => right ? match.RightFile(line) : match.LeftFile(line);
            string[] names = null;
            if (key == "left" || key == "right")
            {
                names = new string[match.Lines];
                string folder = tree.GetPath(right ? match.Right : match.Left);
                void Name(int i) => names[lines[i]] = NameIn(folder, files, File(lines[i]));
                if (lines.Length < Many) for (int i = 0; i < lines.Length; i++) Name(i);
                else Parallel.For(0, lines.Length, new ParallelOptions { CancellationToken = stop }, Name);
            }
            int Compare(int a, int b)
            {
                if (key == "state") return sign * ((int)match.State(a)).CompareTo((int)match.State(b));
                int one = File(a), two = File(b);
                if (one < 0 || two < 0) return (one < 0).CompareTo(two < 0);   // (what this side does not have comes last, whichever way)
                return sign * (names != null ? string.Compare(names[a], names[b], StringComparison.CurrentCultureIgnoreCase)
                    : bySize ? match.OnDisk(one).CompareTo(match.OnDisk(two)) : files.Modified[one].CompareTo(files.Modified[two]));
            }
            ParallelSort.Sort(lines, (a, b) => Compare(a, b) is int c && c != 0 ? c : match.SizeOf(b).CompareTo(match.SizeOf(a)) is int s && s != 0 ? s : a.CompareTo(b));
            return lines;
        }

        const int Many = 10000;   // so many lines are worked on off the window's thread, or on all cores

        /// <summary>Lists the lines asked for, in order, with the bar of just these.</summary>
        /// <param name="listed">What is done once they are there.</param>
        void Fill(Action listed = null)
        {
            var (tree, match, only, filter, key, descending) = (_tree, _next ?? _match, _only, _box.ReadQuery(), _sort.Key, _sort.Descending);
            _listed += listed;   // (what was asked for before is still to be done as well)
            int version = match.Version;
            var all = _allOf == (match, version) ? _all : null;
            // (a line is two names, two sizes and two days)
            _filtering.Ask(match.Lines * 10L, stop =>
            {
                var lines = Asked(tree, match, only, filter, key, descending, stop);
                bool whole = lines.Length == match.Lines || lines.Length == 0;   // (with nothing listed, the bar is that of all files again)
                var tiles = whole && all != null ? all : MatchPicture.TilesOf(MatchPicture.Shape.Bar, match, lines.Length == 0 ? null : lines, key == "state" && lines.Length > 0, stop);
                return (lines, whole, tiles);
            }, found =>
            {
                Sorting(false);
                if (match == _next)
                {
                    _match.Take(match);
                    (_next, version) = (null, _match.Version);
                }
                if (found.whole) (_all, _allOf) = (found.tiles, (_match, version));
                _tiles = found.tiles;
                _bar.Show(_match, found.tiles);
                Put(found.lines, filter);
                var then = _listed;
                _listed = null;
                then?.Invoke();
            });
            Sorting(_filtering.Working);
        }

        Action _listed;

        void Sorting(bool on)
        {
            if (on == (_sorting != null)) return;
            _sorting?.Dispose();
            _sorting = on ? Loading.Begin(_page, Words.Get("Comparing folders…"), report: false, delayBar: true) : null;
        }

        void Put(int[] lines, NameSearch.Query filter)
        {
            string typed = _box.Text.Trim();
            _order = lines;
            List.ItemsSource = new LazyRows<Line>(lines.Length, place => new Line(this, lines[place], place), line => line.Place);
            NoneListed.Show(lines.Length == 0, filter.Problem);
            ActiveFilters.Say(lines.Length, _match.Lines, _box.PatternNotice, "{0} of {1} files shown");
            ActiveFilters.Show(_box.Clear, (typed.Length == 0 ? null : ActiveFilterBar.Typed(typed), _box.Clear, null));
        }

        /// <summary>Both sides get as much room as the other, whatever the window leaves. (The rows are wider than their columns: WPF's own 2 after the last, and beside them is the scroll bar.)</summary>
        void ShareRoom()
        {
            var columns = ((GridView)List.View).Columns;
            double room = List.ActualWidth - ((Thickness)FindResource("RowPadding")).Left - 14 - columns.Where(c => c != LeftName && c != RightName).Sum(c => double.IsNaN(c.Width) ? c.ActualWidth : c.Width);
            if (List.ActualWidth > 0) LeftName.Width = RightName.Width = Math.Max(120, Math.Floor(room / Math.Max(1, columns.Count(c => c == LeftName || c == RightName))));
            PlaceHeads();
        }

        // the two folders stand over their columns
        void PlaceHeads()
        {
            var columns = ((GridView)List.View).Columns;
            int middle = columns.IndexOf(StateColumn);
            double Wide(IEnumerable<GridViewColumn> some) => some.Sum(c => c.ActualWidth);
            LeftHead.Width = new GridLength(Wide(columns.Take(middle)));
            SwapHead.Width = new GridLength(StateColumn.ActualWidth);
            RightHead.Width = new GridLength(Wide(columns.Skip(middle + 1)));
        }

        void Pick(int line)
        {
            int at = Array.IndexOf(_order, line);
            if (at < 0) return;
            List.SelectedIndex = at;
            V.ToTop(List, at, stay: true);
        }

        IEnumerable<string> PickedPaths()
        {
            foreach (Line line in List.SelectedItems)
                foreach (int node in new[] { _match.LeftFile(line.At), _match.RightFile(line.At) })
                    if (node >= 0) yield return Files.GetPath(node);
        }

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(ListSelection.ItemAt(List, e)?.Content is Line line)) return;
            int left = _match.LeftFile(line.At), right = _match.RightFile(line.At);
            // the file under the mouse
            bool atRight = e.GetPosition(List).X > LeftHead.Width.Value + SwapHead.Width.Value;
            Actions.ShowInExplorer(Files.GetPath(left < 0 || atRight && right >= 0 ? right : left));
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (e.Handled || !(List.SelectedItem is Line line)) return;
            bool byKey = e.CursorLeft < 0 && e.CursorTop < 0;
            if (!byKey && ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) == null) return;
            e.Handled = true;
            var menu = RowMenu(line);
            menu.PlacementTarget = List;
            menu.Placement = byKey ? PlacementMode.Center : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        internal ContextMenu RowMenu(Line line)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            var files = Files;   // (they can be read again while it is open)
            int left = _match.LeftFile(line.At), right = _match.RightFile(line.At);
            bool one = List.SelectedItems.Count < 2;
            items.Add(Words.Get(MatchPicture.Side("Show the left file in File Explorer", "Show the right file in File Explorer")), () => Actions.ShowInExplorer(files.GetPath(left)), "IcFolderOpen", enabled: one && left >= 0);
            items.Add(Words.Get(MatchPicture.Side("Show the right file in File Explorer", "Show the left file in File Explorer")), () => Actions.ShowInExplorer(files.GetPath(right)), "IcFolderOpen", enabled: one && right >= 0);
            items.Line();
            int paths = PickedPaths().Count();
            PathCopy.Add(menu, List, PickedPaths, paths == 1 ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), paths.ToString("N0")));
            return menu;
        }

        // ------------------------------------------------------------------ what can be done

        void Open_Click(object sender, RoutedEventArgs e) => FolderSets.OpenBoth(_tree, _match, this);

        void Swap_Click(object sender, RoutedEventArgs e)
        {
            bool listed = !_filtering.Working;
            _filtering.Drop();   // (what is at work reads the lines)
            bool whole = _allOf == (_match, _match.Version);
            _match.Swap();
            _next?.Swap();
            _only = _only switch { SameOrNot.OnlyLeft => SameOrNot.OnlyRight, SameOrNot.OnlyRight => SameOrNot.OnlyLeft, _ => _only };
            ShowFacts();
            if (!listed) { Fill(); return; }
            // the same files as before, at once: only what one folder has alone changes places among them, and in the bar
            bool all = _tiles == _all;
            _bar.Show(_match, _tiles = MatchPicture.Swapped(_tiles));
            if (whole) (_all, _allOf) = (all ? _tiles : MatchPicture.Swapped(_all), (_match, _match.Version));
            Put(_sort.Key == "state" ? ByState(_order, _sort.Descending) : _order, _box.ReadQuery());
            if (_sort.Key != "state") Fill();
        }

        /// <summary>Lines that stand together by what they are, with these groups in order again.</summary>
        int[] ByState(int[] lines, bool descending)
        {
            var groups = new List<(SameOrNot State, int From, int Count)>();
            for (int from = 0, i = 1; i <= lines.Length; i++)
                if (i == lines.Length || _match.State(lines[i]) != _match.State(lines[from]))
                {
                    groups.Add((_match.State(lines[from]), from, i - from));
                    from = i;
                }
            var sorted = new int[lines.Length];
            int at = 0;
            foreach (var (_, from, count) in descending ? groups.OrderByDescending(group => group.State) : groups.OrderBy(group => group.State))
            {
                Array.Copy(lines, from, sorted, at, count);
                at += count;
            }
            return sorted;
        }

        /// <summary>Reads the same files of two folders and compares them byte for byte.  False when it was stopped.  What could not be read is in the
        /// error log then, and with the match (<see cref="FolderMatch.Failed"/>).</summary>
        /// <param name="place">Where the card stands; null for over the page.</param>
        internal static async Task<bool> CheckContents(MainWindow main, string page, FolderMatch match, bool all, ContentControl place, params FrameworkElement[] held)
        {
            using var stop = new CancellationTokenSource();
            string doing = Words.Get("Comparing the same files byte for byte…");
            int files = all ? match.Same : match.Unread, done = 0;
            var pause = new WorkPause();
            using var busy = main.ShowBusy(page, doing, stop.Cancel, pause: pause, place: place);
            busy.Holds(held);
            using (CopyView.Every(150, () => busy.Update(doing, Volatile.Read(ref done) / (double)Math.Max(1, files), string.Format(Words.Get("{0} of {1}"), Volatile.Read(ref done).ToString("N0"), files.ToString("N0")))))
                try
                {
                    int failed = await Task.Run(() => WorkPause.Run(pause, () => match.CheckContents(stop.Token, n => Volatile.Write(ref done, n), all)));
                    if (failed > 0) ErrorLog.Add(page, Finished(match), match.Failed.Select(file => (file.Path, CopyStatus.Sentence(file.Reason))));
                    return true;
                }
                catch (OperationCanceledException) { return false; }
        }

        /// <summary>That a check came to its end, and what it found, in a sentence.</summary>
        internal static string Finished(FolderMatch match, int changed = 0) =>
            match.Failed.Length > 0 ? DuplicatesView.Copies(match.Failed.Length, "The check finished, but 1 file could not be read.", "The check finished, but {0} files could not be read.")
            : changed == 0 ? Words.Get("The check finished. No further differences.") : string.Format(Words.Get("The check finished. Files with different contents: {0}."), changed.ToString("N0"));

        async void Check_Click(object sender, RoutedEventArgs e)
        {
            TakeNext();
            var match = _match;
            int before = match.Changed;
            Tell(null);
            bool done = await _check(match, false);
            if (match != _match) return;
            ShowMatch();
            if (!done) return;
            string said = Finished(match, match.Changed - before);
            if (match.Failed.Length == 0) Tell(said, passes: true);
            else Tell("\n" + Unread(match), warns: true, first: said, action: Words.Get("Error log"), act: ShowErrors);
        }

        void ShowErrors()
        {
            _main.ShowView("errors");
            _main.Front();
        }

        /// <summary>The first files that could not be read, each with the reason.</summary>
        static string Unread(FolderMatch match)
        {
            const int most = 3;
            var lines = match.Failed.Take(most).Select(file => file.Path.Replace("\n", ", ") + ": " + CopyStatus.Reason(file.Reason));
            if (match.Failed.Length > most) lines = lines.Append(Words.Sentence(string.Format(Words.Get("and {0} more"), (match.Failed.Length - most).ToString("N0"))));
            return string.Join("\n", lines);
        }

        string AddSame(bool second) => DuplicatesView.Copies(_match.Same, second != Reading.FromRight ? "Add the same file on the right to Delete" : "Add the same file on the left to Delete",
            second != Reading.FromRight ? "Add the {0} same files on the right to Delete" : "Add the {0} same files on the left to Delete");

        void Delete_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(DeleteBtn, DeleteMenu);

        internal ContextMenu DeleteMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Add(AddSame(second: true), () => _ = SameToDelete(second: true), tip: _tree.GetPath(_match.Right));
            items.Add(AddSame(second: false), () => _ = SameToDelete(second: false), tip: _tree.GetPath(_match.Left));
            return menu;
        }

        /// <summary>Only what is the same byte for byte at this moment goes to the list of the Delete page.</summary>
        async Task SameToDelete(bool second)
        {
            TakeNext();   // (else it would take the place of what is read now)
            var (match, before) = (_match, _match.Same);
            bool done = await _check(match, true);
            if (match != _match) return;
            ShowMatch();
            if (!done) return;
            var read = match.AsNow();
            var paths = await OffThread(() => Enumerable.Range(0, read.Lines).Where(line => read.State(line) == SameOrNot.Same && !read.IsUnread(line))
                .Select(line => read.Tree.GetPath(second ? read.RightFile(line) : read.LeftFile(line))).ToArray());
            string left = paths.Length == before ? null : DuplicatesView.Copies(before - paths.Length, "1 file no longer matches or could not be read. It was left out.", "{0} files no longer match or could not be read. They were left out.");
            bool unread = match.Failed.Length > 0;
            if (paths.Length == 0)
            {
                Tell(unread ? "\n" + Unread(match) : left, warns: true, first: unread ? left : null, action: unread ? Words.Get("Error log") : null, act: ShowErrors);
                return;
            }
            // (its files are in the error log already, with the reasons)
            if (left != null) _main.Toast(left, unread ? Words.Get("Error log") : null, ShowErrors, kind: NoteKind.Problem);
            var list = _main.DeletionForSelection();
            _main.ShowView("delete");
            _main.Front();
            await list.AddPaths(paths);
        }

        /// <summary>Works something out of all lines: of many off the window's thread, with the loading sign.</summary>
        async Task<T> OffThread<T>(Func<T> work)
        {
            if (_match.Lines < Many) return work();
            using (Loading.Begin(_page, Words.Get("Comparing folders…"), report: false, delayBar: true)) return await Task.Run(work);
        }

        /// <summary>The files one folder has alone are of more than one folder inside it.</summary>
        bool SeveralFolders()
        {
            var only = _match.OnlyLeft > 0 ? SameOrNot.OnlyLeft : SameOrNot.OnlyRight;
            int first = -1;
            for (int line = 0; line < _match.Lines; line++)
            {
                if (_match.State(line) != only) continue;
                int folder = Files.Parent[only == SameOrNot.OnlyLeft ? _match.LeftFile(line) : _match.RightFile(line)];
                if (first < 0) first = folder;
                else if (folder != first) return true;
            }
            return false;
        }

        /// <summary>The files one folder has alone, by the folder they belong in on the other side.</summary>
        static List<(string To, FileTree Of, int[] Files)> Missing(FileTree tree, FolderMatch match)
        {
            bool toRight = match.OnlyLeft > 0;
            var only = toRight ? SameOrNot.OnlyLeft : SameOrNot.OnlyRight;
            string from = tree.GetPath(toRight ? match.Left : match.Right), to = tree.GetPath(toRight ? match.Right : match.Left);
            var folders = new Dictionary<int, List<int>>();
            for (int line = 0; line < match.Lines; line++)
            {
                if (match.State(line) != only) continue;
                int file = toRight ? match.LeftFile(line) : match.RightFile(line), folder = match.Tree.Parent[file];
                if (!folders.TryGetValue(folder, out var files)) folders[folder] = files = new List<int>();
                files.Add(file);
            }
            return folders.Select(folder => (To: Path.Combine(to, Path.GetDirectoryName(NameIn(from, match.Tree, folder.Value[0]))), Of: match.Tree, Files: folder.Value.ToArray()))
                .OrderBy(part => part.To, StringComparer.OrdinalIgnoreCase).ToList();
        }

        async void Copy_Click(object sender, RoutedEventArgs e)
        {
            var (tree, match) = (_tree, _match);
            while (_missing == null)   // (again when they were read again or changed sides meanwhile)
            {
                var now = match.AsNow();
                var missing = await OffThread(() => Missing(tree, now));
                if (match != _match) return;
                if (match.Version == now.Version) _missing = missing;
            }
            if (_missing.Count == 1) CopyTo(_missing[0]);
            else ButtonMenu.Toggle(CopyBtn, CopyMenu);
        }

        async void CopyTo((string To, FileTree Of, int[] Files) missing)
        {
            _main.CopyTo(await OffThread(() => Array.ConvertAll(missing.Files, missing.Of.GetPath)), missing.To);
            _main.Front();
        }

        // files of several folders inside: one list for each, as each goes to a place of its own
        internal ContextMenu CopyMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Heading(Words.Get("Copy to"));
            _missing ??= Missing(_tree, _match);
            foreach (var some in _missing.Take(200)) items.Add(some.To.Replace("_", "__"), () => CopyTo(some), keys: ToolList.Count(some.Files.Length, "file", "files"));
            if (_missing.Count > 200) items.Add(Words.Alone(string.Format(Words.Get("and {0} more"), (_missing.Count - 200).ToString("N0"))), null, enabled: false);
            return menu;
        }
    }
}
