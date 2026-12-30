using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The list of folders that hold the same files: a row for the two of a set with the most in common, its other folders under it when they are asked for.</summary>
    public partial class FolderSets : UserControl
    {
        /// <summary>Two folders as the list shows them.</summary>
        public sealed class Row : FixedRow
        {
            internal readonly SimilarFolders.Set Set;
            internal readonly FolderMatch Match;
            internal readonly int Place;
            readonly FolderSets _list;

            internal Row(FolderSets list, SimilarFolders.Set set, int pair, int place) => (_list, Set, Match, Place) = (list, set, set.Pairs[pair], place);

            FileTree Tree => _list._found.Tree;
            internal bool Leads => Match == Set.Pairs[0];
            internal bool HasMore => Leads && Set.Pairs.Count > 1;
            bool Open => _list._open.Contains(Set);

            public ItemSymbol Icon => Leads ? ItemSymbol.For(Tree, Match.Left, "") : null;
            public string First => Tree.GetPath(Match.Left);
            public string Second => Tree.GetPath(Match.Right);
            public override string ToString() => FileTree.NameIn(First);
            int Others => Set.Folders.Count() - 2;
            public string More => !HasMore || Open ? "" : _list.Roomy ? MoreTip : "+" + Others.ToString("N0");
            public string MoreTip => Words.Alone(DuplicatesView.Copies(Others, "and 1 more folder", "and {0} more folders"));
            public Visibility MoreVisibility => HasMore ? Visibility.Visible : Visibility.Hidden;
            public Geometry Chevron => Visuals.Icon(Open ? "IcChevronDown" : "IcChevronRight");
            internal long FreesBytes => Leads && !Open ? Set.Frees : Match.SameOnDisk;
            public string Frees => Format.Bytes(FreesBytes);
            public string Alike => Share(Match.Percent);
            public string Same => Match.Same.ToString("N0");
            public string Changed => Match.Changed.ToString("N0");
            public string Only => (Match.OnlyLeft + Match.OnlyRight).ToString("N0");
            public string ChangedInk => Match.Changed == 0 ? "Muted" : "Text";
            public string OnlyInk => Match.OnlyLeft + Match.OnlyRight == 0 ? "Muted" : "Text";
            public double BarShare => QueueRow.Share(FreesBytes, _list._most);
            public double BarWithin => 0;
            public Brush BarInk => ShareBars.Row(0, Match.Kind);
            public string Spoken => string.Format(Words.Get("{0} and {1}"), First, Second) + ", " + string.Format(Words.Get("{0} alike"), Alike);
        }

        /// <summary>The paths leave room for words beside them.</summary>
        bool Roomy { get; set; } = true;

        internal static readonly int[] Choices = { 100, 90, 80, 70, 60, 50 };

        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly HashSet<SimilarFolders.Set> _open = new HashSet<SimilarFolders.Set>();
        SimilarFolders _found;
        List<SimilarFolders.Set> _sets = new List<SimilarFolders.Set>();
        NameSearch.Query _filter;
        long _most;

        internal FolderSets()
        {
            InitializeComponent();
            _columns = new GridColumns(List, "dupe-folders").Add(FoldersColumn, "folders", min: 160, max: 1200).Add(FreesColumn, "frees", min: 80, longest: GridColumns.LongSize).Add(AlikeColumn, "alike", min: 60)
                .Add(SameColumn, "same", min: 60).Add(ChangedColumn, "changed", min: 60).Add(OnlyColumn, "only", min: 60).Fill(FoldersColumn).BarsTo(FreesColumn);
            _sort = new HeaderSort(List, (key, descending) => Fill()).Column(FoldersColumn, "folders", false).Column(FreesColumn, "frees", true).Column(AlikeColumn, "alike", true)
                .Column(SameColumn, "same", true).Column(ChangedColumn, "changed", true).Column(OnlyColumn, "only", true);
            _sort.Set("frees", true);
            _columns.Choose(_sort, FoldersColumn, column => true);
            ((INotifyPropertyChanged)FoldersColumn).PropertyChanged += (s, e) =>
            {
                if (e.PropertyName != nameof(GridViewColumn.ActualWidth) || FoldersColumn.ActualWidth >= 340 == Roomy) return;
                Roomy = !Roomy;
                Dispatcher.BeginInvoke(new Action(Fill));
            };
            PathCopy.Keys(List, ChosenPaths);
        }

        /// <summary>How much alike two folders have to be to be listed.</summary>
        internal int Percent { get; private set; } = 80;

        /// <summary>Other folders are chosen.</summary>
        internal event Action Picked;
        /// <summary>The chosen folders are to be compared.</summary>
        internal event Action Opened;
        internal event Action PercentChanged;
        /// <summary>The chosen set is to leave the list.</summary>
        internal event Action<SimilarFolders.Set> Removed;
        /// <summary>Marks the copies of a set that are not in this folder.</summary>
        internal event Action<SimilarFolders.Set, int> Keep;

        Row Chosen => List.SelectedItem as Row;
        internal FolderMatch Match => Chosen?.Match;
        internal SimilarFolders.Set Set => Chosen?.Set;
        internal int Shown { get; private set; }

        IEnumerable<string> ChosenPaths() => Chosen == null ? Enumerable.Empty<string>() : new[] { Chosen.First, Chosen.Second };

        internal void Detach() => _columns.Detach();

        internal GridColumns Columns => _columns;

        internal void Show(SimilarFolders found, List<SimilarFolders.Set> sets, NameSearch.Query filter)
        {
            (_found, _sets, _filter) = (found, sets, filter);
            Fill();
        }

        /// <summary>What the page says in place of the list.</summary>
        internal void Say(string title, string text)
        {
            Note.Say(title, text);
            List.Visibility = Visibility.Hidden;
        }

        internal void ShowList()
        {
            Note.Show(Shown == 0, _filter?.Problem);
            List.Visibility = Shown == 0 ? Visibility.Hidden : Visibility.Visible;
        }

        /// <summary>The sets in the chosen order, those that are open with all their folders.  The chosen one stays chosen.</summary>
        internal void Fill()
        {
            if (_found == null) { List.ItemsSource = null; return; }
            var chosen = Match;
            int place = Math.Max(0, List.SelectedIndex);
            var tree = _found.Tree;
            var shown = _sets.Where(set => _filter == null || set.Folders.Any(folder =>
                NameSearch.Matches(new NameSearch.Row { Text = tree.GetPath(folder), Size = set.Frees, Modified = tree.Modified[folder], IsFolder = true }, _filter))).ToArray();
            var order = ParallelSort.Positions(shown.Length);
            int sign = _sort.Descending ? -1 : 1;
            string[] names = _sort.Key == "folders" ? Array.ConvertAll(shown, set => _found.Tree.GetPath(set.Pairs[0].Left)) : null;
            long Key(FolderMatch match, SimilarFolders.Set set) => _sort.Key switch
            {
                "alike" => match.Percent,
                "same" => match.Same,
                "changed" => match.Changed,
                "only" => match.OnlyLeft + match.OnlyRight,
                _ => set.Frees,
            };
            ParallelSort.Sort(order, (a, b) =>
            {
                int c = names != null ? string.Compare(names[a], names[b], StringComparison.CurrentCultureIgnoreCase) : Key(shown[a].Pairs[0], shown[a]).CompareTo(Key(shown[b].Pairs[0], shown[b]));
                return c != 0 ? sign * c : shown[b].Frees.CompareTo(shown[a].Frees) is int f && f != 0 ? f : a.CompareTo(b);
            });
            var rows = new List<(int Set, int Pair)>(order.Length);
            foreach (int set in order)
                for (int pair = 0; pair < (_open.Contains(shown[set]) ? shown[set].Pairs.Count : 1); pair++) rows.Add((set, pair));
            Shown = shown.Length;
            _most = shown.Length == 0 ? 0 : shown.Max(set => set.Frees);
            List.ItemsSource = new LazyRows<Row>(rows.Count, place => new Row(this, shown[rows[place].Set], rows[place].Pair, place), row => row.Place);
            int at = chosen == null ? 0 : rows.FindIndex(row => shown[row.Set].Pairs[row.Pair] == chosen);
            List.SelectedIndex = Math.Min(at >= 0 ? at : place, rows.Count - 1);   // (it was taken off the list: the next one, at its place)
        }

        internal void UnitsChanged()
        {
            _columns.ContentChanged();
            Fill();
        }

        internal static string Share(int percent) => Format.Percent(percent / 100.0, 0);

        internal void Ask(int percent)
        {
            Percent = percent;
            PercentChanged?.Invoke();
        }

        // ------------------------------------------------------------------ the list

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => Picked?.Invoke();

        void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(List, e)?.Content is Row && !InButton(V.Seen(e.OriginalSource))) Opened?.Invoke();
        }

        static bool InButton(DependencyObject hit)
        {
            while (hit != null && !(hit is ListViewItem) && !(hit is Button)) hit = VisualTreeHelper.GetParent(hit);
            return hit is Button;
        }

        void More_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Row row) Unfold(row, !_open.Contains(row.Set));
        }

        internal void Unfold(Row row, bool open)
        {
            if (!(open ? row.HasMore && _open.Add(row.Set) : _open.Remove(row.Set))) return;
            if (!open && !row.Leads) List.SelectedIndex = List.SelectedIndex - row.Set.Pairs.IndexOf(row.Match);   // (its row goes: the set's own takes its place)
            Fill();
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (Chosen == null || Keyboard.Modifiers != ModifierKeys.None) return;
            var key = Reading.Along(e.Key);
            if (key == Key.Right || key == Key.Left) Unfold(Chosen, key == Key.Right);
            else if (key == Key.Enter) Opened?.Invoke();
            else if (key == Key.Delete) Removed?.Invoke(Set);
            else return;
            e.Handled = true;
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (e.Handled || Chosen == null) return;
            bool byKey = e.CursorLeft < 0 && e.CursorTop < 0;
            if (!byKey && ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) == null) return;
            e.Handled = true;
            var menu = RowMenu();
            menu.PlacementTarget = List;
            menu.Placement = byKey ? System.Windows.Controls.Primitives.PlacementMode.Center : System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        internal ContextMenu RowMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            var row = Chosen;
            items.Add(Words.Get("Compare 2 folders"), () => Opened?.Invoke(), "IcColumns", keys: "Enter");
            AddKeep(items.Sub(Words.Get("Mark extra copies"), "IcCheck"), row.Set);
            items.Line();
            items.Add(Words.Get("Open both in File Explorer"), () => OpenBoth(_found.Tree, row.Match, this), "IcFolderOpen");
            items.Line();
            items.Add(Words.Get("Remove this set from the list"), () => Removed?.Invoke(row.Set), "IcClose", keys: "Del");
            items.Line();
            PathCopy.Add(menu, List, ChosenPaths, string.Format(Words.Get("Copy {0} paths"), 2));
            return menu;
        }

        /// <summary>One entry for each folder of a set: its files stay, and the same ones in the others are marked.</summary>
        internal void AddKeep(PageMenu items, SimilarFolders.Set set)
        {
            items.Heading(Words.Get("Keep the files in"));
            foreach (int folder in set.Folders.Take(20)) items.Add(_found.Tree.GetPath(folder).Replace("_", "__"), () => Keep?.Invoke(set, folder), "IcFolder");
        }

        internal static void OpenBoth(FileTree tree, FolderMatch match, DependencyObject from) =>
            ExplorerPair.Open(tree.GetPath(match.Left), tree.GetPath(match.Right), Window.GetWindow(from));
    }
}
