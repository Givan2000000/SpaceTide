using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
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
    public partial class FolderCompare : UserControl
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
            public override string ToString() => LeftNode >= 0 ? Left : Right;
            public string LeftSize => Size(LeftNode);
            public string RightSize => Size(RightNode);
            public string LeftDate => Date(LeftNode);
            public string RightDate => Date(RightNode);
            public string State => MatchPicture.NameOf(Is);
            public string StateInk => Is == SameOrNot.Same ? "Text2" : "Text";
            public string StateTip => Is != SameOrNot.Same ? null : Words.Get(Match.IsUnread(At) ? "The same name, size and last change. The contents were not compared yet." : "The same contents") +
                (Match.IsLinked(LeftNode) || Match.IsLinked(RightNode) ? "\n" + Words.Get("Another hard link shares this file's contents.") : "");
            public string Sign => Is switch { SameOrNot.Same => "=", SameOrNot.Changed => "≠", SameOrNot.OnlyLeft => Arrow(left: true), _ => Arrow(left: false) };
            public string SignInk => Is == SameOrNot.Changed ? "Warning" : StateInk;
            static string Arrow(bool left) => left != Reading.FromRight ? "←" : "→";   // (it points at the side that has the file)
            public double BarShare => 0;
            public double BarWithin => 0;
            public Brush BarInk => null;
            public string Spoken => (LeftNode >= 0 ? Left : Right) + ", " + State;
        }

        readonly DuplicatesView _page;
        readonly MainWindow _main;
        readonly SearchBox _box;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly MatchPicture _bar = new MatchPicture(MatchPicture.Shape.Bar);
        FileTree _tree;   // the search's: the two folders are of it
        FolderMatch _match;
        SameOrNot? _only;   // the lines asked for; null for all
        readonly LastAsked _filtering = new LastAsked();
        int[] _order = Array.Empty<int>();
        List<(string To, string[] Files)> _missing;

        internal FolderCompare(DuplicatesView page, MainWindow main, SearchBox box)
        {
            (_page, _main, _box) = (page, main, box);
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
        internal void Show(FileTree tree, FolderMatch match, TimeSpan took)
        {
            (_tree, _match, _only) = (tree, match, null);
            Spent.Show(took);
            ShowMatch();
        }

        /// <summary>The same two folders were read again: what was asked for and chosen stays.</summary>
        internal void ShowAgain(TimeSpan took)
        {
            string chosen = List.SelectedItem?.ToString();
            if (_only != null && Count(_only.Value) == 0) _only = null;
            Spent.Show(took);
            ShowMatch();
            int at = chosen == null ? -1 : Array.FindIndex(_order, line => new Line(this, line, 0).ToString() == chosen);
            if (at >= 0) Pick(_order[at]);
        }

        internal void Filter() => Fill(typing: true);

        internal void UnitsChanged()
        {
            _columns.ContentChanged();
            ShareRoom();
            if (_match != null) ShowMatch();
        }

        internal FolderMatch Match => _match;

        /// <summary>Everything said about the two folders, again after their contents were checked or they changed places.</summary>
        internal void ShowMatch()
        {
            AlikeText.Text = string.Format(Words.Get("{0} alike"), FolderSets.Share(_match.Percent));
            States.Content = V.Segments<SameOrNot?>("compare-state", _only, only => { _only = only; Fill(); }, new[]
            {
                (Label: Counted("All {0}", _match.Files), Value: (SameOrNot?)null), (Counted("Same {0}", _match.Same), SameOrNot.Same), (Counted("Changed {0}", _match.Changed), SameOrNot.Changed),
                (Counted(MatchPicture.Side("Only left {0}", "Only right {0}"), _match.OnlyLeft), SameOrNot.OnlyLeft), (Counted(MatchPicture.Side("Only right {0}", "Only left {0}"), _match.OnlyRight), SameOrNot.OnlyRight),
            }.Where(choice => choice.Value == null || choice.Value == _only || Count(choice.Value.Value) > 0).ToArray());
            Parts.Children.Clear();
            var legend = MatchPicture.Legend(_match.Kind);
            legend.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(legend, Dock.Right);
            Parts.Children.Add(legend);
            Parts.Children.Add(_bar);
            _bar.Show(_match);
            ShowHeads();
            Say(Same, _match);
            CheckBtn.Visibility = _match.Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Visibility = _match.Same > 0 ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Content = AddSame(second: true);
            int missing = _match.OnlyLeft > 0 ? _match.OnlyLeft : _match.OnlyRight;
            bool toRight = _match.OnlyLeft > 0 != Reading.FromRight;
            _missing = Missing();
            CopyBtn.ContentTemplate = _missing.Count > 1 ? (DataTemplate)FindResource("DropdownLabel") : null;
            CopyBtn.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            CopyBtn.Content = DuplicatesView.Copies(missing, toRight ? "Copy 1 missing file to the right" : "Copy 1 missing file to the left", toRight ? "Copy {0} missing files to the right" : "Copy {0} missing files to the left") + (_missing.Count == 1 ? "…" : "");   // (the Copy / Move page asks once more)
            Fill();
        }

        static string Counted(string text, int count) => string.Format(Words.Get(text), count.ToString("N0"));

        int Count(SameOrNot state) => state switch { SameOrNot.Same => _match.Same, SameOrNot.Changed => _match.Changed, SameOrNot.OnlyLeft => _match.OnlyLeft, _ => _match.OnlyRight };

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
            var lines = NameSearch.Matching(filter, match.Lines, (line, regex) => (only == null || match.State(line) == only) &&
                (filter.IsEmpty || Matches(match.LeftFile(line), regex) || Matches(match.RightFile(line), regex)), stop);

            // (its size and its day can be typed as they are shown, too)
            bool Matches(int node, Regex regex)
            {
                if (node < 0) return false;
                string name = files.GetName(node);
                long size = match.OnDisk(node), modified = files.Modified[node];
                return NameSearch.Matches(new NameSearch.Row
                {
                    Name = name, Text = name + "\n" + Format.Bytes(size) + "\n" + Format.Date(modified), Size = size, Modified = modified,
                    Folder = (filter.Asked & NameSearch.RowFacts.Path) == 0 ? null : FileTree.FolderOf(files.GetPath(node))
                }, filter, regex);
            }

            int sign = descending ? -1 : 1;
            bool right = key.StartsWith("right");
            int File(int line) => right ? match.RightFile(line) : match.LeftFile(line);
            string[] names = null;
            if (key == "left" || key == "right")
            {
                names = new string[match.Lines];
                string folder = tree.GetPath(right ? match.Right : match.Left);
                foreach (int line in lines) names[line] = NameIn(folder, files, File(line));
            }
            int Compare(int a, int b)
            {
                if (key == "state") return sign * ((int)match.State(a)).CompareTo((int)match.State(b));
                int one = File(a), two = File(b);
                if (one < 0 || two < 0) return (one < 0).CompareTo(two < 0);   // (what this side does not have comes last, whichever way)
                return sign * (names != null ? string.Compare(names[a], names[b], StringComparison.CurrentCultureIgnoreCase)
                    : key.EndsWith("size") ? match.OnDisk(one).CompareTo(match.OnDisk(two)) : files.Modified[one].CompareTo(files.Modified[two]));
            }
            ParallelSort.Sort(lines, (a, b) => Compare(a, b) is int c && c != 0 ? c : match.SizeOf(b).CompareTo(match.SizeOf(a)) is int s && s != 0 ? s : a.CompareTo(b));
            return lines;
        }

        void Fill(bool typing = false)
        {
            var (tree, match, only, filter, key, descending) = (_tree, _match, _only, _box.ReadQuery(), _sort.Key, _sort.Descending);
            // (a line is two names, two sizes and two days)
            _filtering.Ask(typing ? match.Lines * 10L : 0, stop => Asked(tree, match, only, filter, key, descending, stop), lines => Put(lines, filter));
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
            List.ScrollIntoView(List.SelectedItem);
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
            int left = _match.LeftFile(line.At), right = _match.RightFile(line.At);
            bool one = List.SelectedItems.Count < 2;
            items.Add(Words.Get(MatchPicture.Side("Show the left file in File Explorer", "Show the right file in File Explorer")), () => Actions.ShowInExplorer(Files.GetPath(left)), "IcFolderOpen", enabled: one && left >= 0);
            items.Add(Words.Get(MatchPicture.Side("Show the right file in File Explorer", "Show the left file in File Explorer")), () => Actions.ShowInExplorer(Files.GetPath(right)), "IcFolderOpen", enabled: one && right >= 0);
            items.Line();
            int paths = PickedPaths().Count();
            PathCopy.Add(menu, List, PickedPaths, paths == 1 ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), paths.ToString("N0")));
            return menu;
        }

        // ------------------------------------------------------------------ what can be done

        void Open_Click(object sender, RoutedEventArgs e) => FolderSets.OpenBoth(_tree, _match);

        void Swap_Click(object sender, RoutedEventArgs e)
        {
            _match.Swap();
            _only = _only switch { SameOrNot.OnlyLeft => SameOrNot.OnlyRight, SameOrNot.OnlyRight => SameOrNot.OnlyLeft, _ => _only };
            ShowMatch();
        }

        async void Check_Click(object sender, RoutedEventArgs e)
        {
            var match = _match;
            await _page.CheckContents(match, all: false);
            if (match == _match) ShowMatch();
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
        async System.Threading.Tasks.Task SameToDelete(bool second)
        {
            var (match, before) = (_match, _match.Same);
            bool done = await _page.CheckContents(match, all: true);
            if (match != _match) return;
            ShowMatch();
            if (!done) return;
            var paths = Enumerable.Range(0, match.Lines).Where(line => match.State(line) == SameOrNot.Same && !match.IsUnread(line))
                .Select(line => match.Tree.GetPath(second ? match.RightFile(line) : match.LeftFile(line))).ToArray();
            if (paths.Length < before) _main.Toast(DuplicatesView.Copies(before - paths.Length, "1 file is not the same any more or could not be read. It was left out.", "{0} files are not the same any more or could not be read. They were left out."), kind: NoteKind.Problem);
            if (paths.Length == 0) return;
            _main.ShowView("delete");
            await _main.GetView<DeleteFilesView>("delete").AddPaths(paths);
        }

        /// <summary>The files one folder has alone, by the folder they belong in on the other side.</summary>
        List<(string To, string[] Files)> Missing()
        {
            var only = _match.OnlyLeft > 0 ? SameOrNot.OnlyLeft : SameOrNot.OnlyRight;
            bool toRight = only == SameOrNot.OnlyLeft;
            string to = _tree.GetPath(toRight ? _match.Right : _match.Left);
            return Enumerable.Range(0, _match.Lines).Where(line => _match.State(line) == only).Select(line => toRight ? _match.LeftFile(line) : _match.RightFile(line))
                .GroupBy(node => Files.Parent[node]).Select(folder => (Path.Combine(to, Path.GetDirectoryName(NameIn(_tree.GetPath(toRight ? _match.Left : _match.Right), Files, folder.First()))), folder.Select(Files.GetPath).ToArray()))
                .OrderBy(part => part.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }

        void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (_missing.Count == 1) _main.CopyTo(_missing[0].Files, _missing[0].To);
            else ButtonMenu.Toggle(CopyBtn, CopyMenu);
        }

        // files of several folders inside: one list for each, as each goes to a place of its own
        internal ContextMenu CopyMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Heading(Words.Get("Copy to"));
            foreach (var (to, files) in _missing.Take(200)) items.Add(to.Replace("_", "__"), () => _main.CopyTo(files, to), keys: ToolList.Count(files.Length, "file", "files"));
            if (_missing.Count > 200) items.Add(string.Format(Words.Get("and {0} more"), (_missing.Count - 200).ToString("N0")), null, enabled: false);
            return menu;
        }
    }
}
