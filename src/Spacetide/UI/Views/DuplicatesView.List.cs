using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The list of sets: its order, what of it is shown and chosen, and what the head, the strip and the search tools say.
    public partial class DuplicatesView
    {
        // The rows are places: the set at a place is found in the starts of the sets, and a row is made when it is seen.
        int[] _order = Array.Empty<int>(), _starts = Array.Empty<int>();
        int[] _sorted;                          // all sets in their order, once they were shown so: a filter sorts nothing again
        WeakReference<int[]> _allStarts;        // restore a cleared filter without keeping the large row index alive
        readonly LastAsked _filtering = new LastAsked();
        LazyRows<DupRow> _rows;
        HashSet<DuplicateGroup> _chosen = new HashSet<DuplicateGroup>();
        NameSearch.Query _filter;

        internal bool IsChosen(DuplicateGroup group) => _chosen.Contains(group);

        void BeforeChangingSets()
        {
            _filtering.Drop();
            Map.StopLighting();
        }

        void ClearRows()
        {
            _rows = null;
            _filter = null;
            _sorted = null;
            BeforeChangingSets();
            _order = _starts = Array.Empty<int>();
            Results.ItemsSource = null;
        }

        /// <summary>The list of a search, for what it finds.</summary>
        void ShowLive()
        {
            ClearRows();
            Grow();
        }

        /// <summary>Someone is in the list, and has more rows than are in view: more of them can wait a moment.</summary>
        bool ListInUse => (Results.IsMouseOver || Results.IsKeyboardFocusWithin) && GridColumns.ScrollOf(Results)?.ScrollableHeight > 0;

        /// <summary>The mouse is down in the list or a menu is open: its rows stay where they are until then.</summary>
        bool ListHeld => Mouse.Captured != null || Results.IsMouseOver && (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed)
#if TESTS
            || _heldForTest   // (a window off the screen cannot keep the mouse)
#endif
            ;

        /// <summary>
        /// Lists what a search has found since: sets in the order they were found, more copies after the others of their set.  Row by row,
        /// WPF took a millisecond for each, and more the longer the list was.  What is in view, picked and in use stays that.
        /// </summary>
        void Grow()
        {
            var (rows, before) = (_rows, _starts);
            var order = ParallelSort.Positions(_groups.Count);
            var (starts, count) = Starts(order);
            var next = new LazyRows<DupRow>(count, MakeRow, row => row.Position);
            if (rows == null || rows.Count == 0)
            {
                (_order, _starts, _rows) = (order, starts, next);
                Results.ItemsSource = next;
                return;
            }
            int Now(int place)
            {
                if (place < 0) return -1;
                int set = SetAt(place);
                return starts[set] + place - before[set];
            }
            var (top, below) = Results.FirstInView();
            top = Now(top);
            int place = Now(Results.SelectedIndex), anchor = Now(Results.Anchor);
            var picked = Results.PickedPlaces().Select(Now).ToArray();
            bool keys = Results.IsKeyboardFocusWithin;
            int typedAt = keys && Keyboard.FocusedElement is RangeItem item ? Now(Results.PlaceOf(item)) : -1;
            rows.Each(row =>
            {
                row.Position = Now(row.Position);
                next.Keep(row);
            });
            (_order, _starts, _rows) = (order, starts, next);
            if (keys) Results.Focus();   // (its rows are taken out for a moment)
            Results.Renew(next, place, anchor, picked, Results.Marking);
            if (top > 0) V.ToTop(Results, top, below: below);
            Results.UpdateLayout();
            if (typedAt >= 0) (Results.ItemContainerGenerator.ContainerFromIndex(typedAt) as RangeItem)?.Focus();
        }

        void EachRow(Action<DupRow> action) => _rows?.Each(action);

        // ------------------------------------------------------------------ which sets, in which order

        void ShowResults()
        {
            ListSets();
            _ = ReadDrives();
            var notes = new[] { _unread, _scanSourceNote }.Where(note => note != null).Select(note => note + ".");
            if (_groups.Count == 0) _notice = _stoppedEarly
                ? (Words.Get("Search stopped"), Words.Get("The search stopped before it finished checking these locations."))
                : (Words.Get("No duplicates found"), (Words.Get("No copies matched these settings in the selected locations.") + SmallerLeftOut() + " " + string.Join(" ", notes)).TrimEnd());
            ShowState();
        }

        /// <summary>The sets in the chosen order, each followed by its copies.</summary>
        void ListSets()
        {
            _filtering.Drop();
            _sorted = null;
            _filter = FileFilter;
            Put(Order(null, _filter, _kinds, default));
        }

        int _kinds;
        bool _settingKinds;

        void Kind_Changed(object sender, RoutedEventArgs e)
        {
            if (_settingKinds) return;
            _kinds = KindFilter.Checked(Kinds);
            KindAll.IsChecked = _kinds == 0;
            Filters.On = _kinds == 0 ? 0 : 1;
            Filter_Changed(sender, e);
        }

        void KindAll_Click(object sender, RoutedEventArgs e) => ClearKinds();

        void ClearKinds(bool refresh = true)
        {
            if (_kinds == 0) return;
            _settingKinds = true;
            try { KindFilter.Set(Kinds, KindAll, 0); }
            finally { _settingKinds = false; }
            _kinds = 0;
            Filters.On = 0;
            if (refresh) Filter_Changed(null, EventArgs.Empty);
        }

        void ClearFilters()
        {
            ClearKinds(refresh: FilterBox.Text.Length == 0);
            FilterBox.Clear();
        }

        NameSearch.Query FileFilter => _kinds == 0 ? Typed : FilterBox.ReadQuery();
        NameSearch.Query Typed => FilterBox.Text.Trim().Length == 0 ? null : FilterBox.ReadQuery();

        /// <summary>The sets the words let through, in the chosen order.</summary>
        /// <param name="sorted">All of them in that order, when that is known.</param>
        (int[] Order, int[] Starts, int Rows) Order(int[] sorted, NameSearch.Query filter, int kinds, CancellationToken stop)
        {
            var groups = _groups;
            int[] order = filter == null ? sorted ?? ParallelSort.Positions(groups.Count)
                : NameSearch.Matching(filter, groups.Count, (i, regex) =>
                {
                    var group = groups[sorted == null ? i : sorted[i]];
                    foreach (var file in group.Files)
                        if ((kinds == 0 || (kinds & KindFilter.Bit(FileTypes.OfPath(file.Path))) != 0) &&
                            (filter.IsEmpty || NameSearch.Matches(new NameSearch.Row { Text = file.Path, Size = group.Size, Modified = file.Modified }, filter, regex))) return true;
                    return false;
                }, stop);
            if (sorted == null) Sort(order);
            else if (filter != null)
                for (int i = 0; i < order.Length; i++) order[i] = sorted[order[i]];
            var (starts, rows) = Starts(order);
            return (order, starts, rows);
        }

        /// <summary>The place of each set in the list, and how many rows there are.</summary>
        (int[] Starts, int Rows) Starts(int[] order)
        {
            var starts = new int[order.Length];
            int rows = 0;
            for (int i = 0; i < order.Length; i++)
            {
                starts[i] = rows;
                rows += 1 + _groups[order[i]].Files.Count;
            }
            return (starts, rows);
        }

        void Put((int[] Order, int[] Starts, int Rows) list)
        {
            (_order, _starts) = (list.Order, list.Starts);
            if (_order.Length == _groups.Count)
            {
                _sorted = _order;
                _allStarts?.SetTarget(_starts);
            }
            _rows = new LazyRows<DupRow>(list.Rows, MakeRow, row => row.Position);
            Results.ItemsSource = _rows;
        }

        void Sort(int[] order)
        {
            int sign = _sort.Descending ? -1 : 1;
            void By<T>(Func<DuplicateGroup, T> key, IComparer<T> comparer)
            {
                var keys = new T[_groups.Count];
                foreach (int i in order) keys[i] = key(_groups[i]);
                // the largest first among equal ones, then as they were found
                ParallelSort.Sort(order, (a, b) => comparer.Compare(keys[a], keys[b]) is int c && c != 0 ? sign * c : _groups[b].Wasted.CompareTo(_groups[a].Wasted) is int w && w != 0 ? w : a.CompareTo(b));
            }
            switch (_sort.Key)
            {
                case "path": By(g => FileTree.NameIn(g.Files[0].Path), StringComparer.CurrentCultureIgnoreCase); break;
                case "each": By(g => g.Size, Comparer<long>.Default); break;
                case "type": By(g => FolderContents.FileEnding(FileTree.NameIn(g.Files[0].Path)), StringComparer.OrdinalIgnoreCase); break;
                case "modified": By(g => g.Files.Max(f => f.Modified), Comparer<long>.Default); break;
                case "copies": By(g => g.Files.Count, Comparer<int>.Default); break;
                case "status": By(g => (int)g.Kept, Comparer<int>.Default); break;
                default: By(Marks.Frees, Comparer<long>.Default); break;
            }
        }

        int SetAt(int place)
        {
            int at = Array.BinarySearch(_starts, place);
            return at >= 0 ? at : ~at - 1;
        }

        DupRow MakeRow(int place)
        {
            int set = SetAt(place), copy = place - _starts[set] - 1;
            var group = _groups[_order[set]];
            return new DupRow(this, group, copy < 0 ? null : group.Files[copy], place);
        }

        void Filter_Changed(object sender, EventArgs e)
        {
            if (Comparing) { _compare.Filter(); return; }
            if (_cts != null || _done != null || _groups.Count == 0) return;   // (a search lists what it found by the words that are here then)
            var (filter, sorted, kinds) = (FileFilter, _sorted, _kinds);
            if (_sets != null) ListFolders();
            void Show((int[] Order, int[] Starts, int Rows) list)
            {
                _filter = filter;
                Put(list);
                ShowFiltered();
                ShowMap();
            }

            // A clear usually follows the last keystroke closely. Use the positions for that same sort
            // if they still exist. A new search, sort or change of marks invalidates sorted itself.
            if (sorted != null)
            {
                if (filter != null && _allStarts == null) _allStarts = new WeakReference<int[]>(_starts);
                if (filter == null && _allStarts != null && _allStarts.TryGetTarget(out var starts))
                {
                    _filtering.Drop();
                    int last = sorted.Length - 1;
                    Show((sorted, starts, starts[last] + 1 + _groups[sorted[last]].Files.Count));
                    return;
                }
            }
            _filtering.Ask(Marks.Files, stop => Order(sorted, filter, kinds, stop), Show);
        }

        /// <summary>What is done with the sets shown is done with those of the words typed until now.</summary>
        void Settle()
        {
            if (!_filtering.Working) return;
            ListSets();
            ShowFiltered();
        }

        IEnumerable<DuplicateGroup> ShownSets()
        {
            Settle();
            var groups = _groups;
            return _rows == null || Searching ? groups : _order.Select(i => groups[i]);
        }

        // ------------------------------------------------------------------ what is chosen

        /// <summary>The rows picked: a set, or one of its copies.</summary>
        IEnumerable<(DuplicateGroup Group, DupFile File)> Picked()
        {
            foreach (int place in Results.PickedPlaces())
            {
                int set = SetAt(place), copy = place - _starts[set] - 1;
                var group = _groups[_order[set]];
                yield return (group, copy < 0 ? null : group.Files[copy]);
            }
        }

        /// <summary>The copies picked; a set stands for all of its own.</summary>
        IEnumerable<string> PickedPaths()
        {
            DuplicateGroup whole = null;
            foreach (var (group, file) in Picked())
                if (file == null)
                {
                    whole = group;
                    foreach (var copy in group.Files) yield return copy.Path;
                }
                else if (group != whole) yield return file.Path;
        }

        void PicksChanged()
        {
            var chosen = new HashSet<DuplicateGroup>();
            DuplicateGroup last = null;
            foreach (var (group, _) in Picked())
                if (group != last) chosen.Add(last = group);
            bool several = _chosen.Count > 1 || chosen.Count > 1;
            _chosen = chosen;
            EachRow(row => row.ShowChosen());
            ShowStrip();
            ShowOnMap(light: several);
        }

        void SelectNone_Click(object sender, RoutedEventArgs e) => Results.Pick(0, -1);

        void Files_KeyDown(object sender, KeyEventArgs e)
        {
            var held = Keyboard.Modifiers;
            if (!Results.IsVisible) return;
            // Del and Shift+Del are what the button's menu says they are: they are about the marked copies, not about the row, and
            // work wherever the last click was, on a check box or on Mark extra copies too
            if (e.Key == Key.Delete && held is ModifierKeys.None or ModifierKeys.Shift)
            {
                if (Marks.Marked > 0) RemoveMarked(permanent: held == ModifierKeys.Shift);
                else _main.Toast(Words.Get(Searching ? "Wait until the list is ready." : "Nothing marked"));
            }
            else if (e.Key == Key.Space && held == ModifierKeys.None && e.OriginalSource is RangeItem && Results.SelectedItem is DupRow { IsSet: false } row) row.Marked = !row.Marked;
            else return;
            e.Handled = true;
        }

        void Results_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.ItemAt(Results, e)?.Content is not DupRow { IsSet: false } row) return;
            for (DependencyObject hit = V.Seen(e.OriginalSource); hit != null && !(hit is RangeItem); hit = System.Windows.Media.VisualTreeHelper.GetParent(hit))
                if (hit is CheckBox) return;
            Actions.ShowInExplorer(row.File.Path);
        }

        /// <summary>Takes the chosen sets off the list; nothing happens to their files.</summary>
        void RemoveSets()
        {
            if (_cts != null || _chosen.Count == 0) return;
            BeforeChangingSets();
            var gone = _chosen;
            _groups.RemoveAll(gone.Contains);
            KeepSets();
        }

        void ClearList_Click(object sender, RoutedEventArgs e)
        {
            if (_cts == null && ToolList.ConfirmClear(this, Marks.Marked)) ClearResults();
        }

        /// <summary>A copy's row says nothing under Frees and Size each: its path goes on over them when they come right after it.</summary>
        void RoomForPaths()
        {
            var columns = ((GridView)Results.View).Columns;
            double room = 0;
            for (int i = columns.IndexOf(PathColumn) + 1; i > 0 && i < columns.Count && (columns[i] == ReclaimableColumn || columns[i] == EachColumn || columns[i] == CopiesColumn); i++) room += columns[i].ActualWidth;
            Results.Tag = room;
        }

        void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (!IsInitialized) return;
            if (OnFolders)
            {
                SetUpFolders();
                ClearKinds();
            }
            Panes.SideName = OnFolders ? "Details" : null;
            BoxAnswers();
            ShowState();
        }

        // ------------------------------------------------------------------ what the page says

        bool Searching => _cts != null;

        /// <summary>The sets shown were found somewhere else, or with other options, than are chosen now.</summary>
        string Outdated()
        {
            if (Searching || _groups.Count == 0 || _searched.Target == null) return null;
            if (_stale != null) return _stale;
            if (!string.Equals(_searched.Target, _target, StringComparison.OrdinalIgnoreCase)) return Words.Get("Locations changed. Search again.");
            return _size.TryRange(out long least, out _) && (least != _searched.Least || (SkipSystem.IsChecked == true) != _searched.Skip || (WholeContents.IsChecked != true) != _searched.Samples) ? Words.Get("Options changed. Search again.") : null;
        }

        /// <summary>Everything around the list, for whatever the page is doing.</summary>
        void ShowState()
        {
            bool any = _groups.Count > 0 || Searching, located = !string.IsNullOrEmpty(_target), done = _done != null, folders = OnFolders;
            string outdated = Outdated();
            _sort.Applies = !Searching;   // (what is found is listed as it comes)
            ChooseBtn.Visibility = located ? Visibility.Collapsed : Visibility.Visible;
            ScopeButton.IsEnabled = ShowOptions.IsEnabled = !Searching;
            FindBtn.IsEnabled = !Searching && located;
            bool results = any || done || _notice.Title != null;
            FindBtn.Visibility = located && !done ? Visibility.Visible : Visibility.Collapsed;
            FindBtn.Content = Words.Get(results ? "Rescan for duplicates" : "Find duplicates");
            FindBtn.Style = V.StyleOf(results ? "ScanAction" : "Primary");
            ClearList.Visibility = any && !done && !Searching ? Visibility.Visible : Visibility.Collapsed;
            if (!done && !Searching)
            {
                var host = !any ? StartSearch : folders ? FolderSearch : FileSearch;
                if (FindTools.Parent != host) host.Children.Add(PageBar.Free(FindTools));
            }
            ChangedNote.Text = outdated ?? "";
            FindBtn.ToolTip = outdated ?? Words.Get("Find duplicates in the selected locations (Enter).");
            FitNote();
            LeastSize.Text = _size.TryRange(out long least, out _) ? _size.Short ?? Format.Bytes(least) : "";
            System.Windows.Automation.AutomationProperties.SetName(ShowOptions, Words.Get("Smallest file") + " " + LeastSize.Text);
            ShowOptions.ToolTip = LeastSize.Text.Length > 0 ? (least > 0 ? string.Format(Words.Get("Minimum file size: {0}."), Format.Bytes(least)) : LeastSize.Text + ".") + " " +
                Words.Get(SkipSystem.IsChecked == true ? "System folders are skipped." : "System folders are included.") : null;

            Results.Visibility = any && !done && (!folders || Searching) ? Visibility.Visible : Visibility.Hidden;   // (not collapsed: its columns are to know their room before the first row comes)
            ShowHint(!any && !done, located);
            Panes.SideUseful = any && !done;
            FolderHost.Visibility = folders && any && !Searching && !done ? Visibility.Visible : Visibility.Collapsed;
            ShowHead(any);
            ShowFiltered();
            _main.UpdateNavigation();   // (Refresh follows what was searched)
            OtherStrip.Visibility = done && !Searching ? Visibility.Visible : Visibility.Collapsed;
            FolderStrip.Visibility = FolderHost.Visibility;
            CompareBtn.Visibility = FoldersSame.Visibility = _sets?.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            CopiesSide.Visibility = folders && any && !Searching && !done ? Visibility.Collapsed : Visibility.Visible;
            if (_pictures != null) _pictures.Visibility = CopiesSide.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            ProgressPanel.Visibility = Searching ? Visibility.Visible : Visibility.Collapsed;
            Strip.Visibility = any && !Searching && !done && !folders ? Visibility.Visible : Visibility.Collapsed;
            ShowFigures();
            ShowStrip();
            ShowMap();
        }

        /// <summary>What a search has found until now, around the list.</summary>
        void ShowFoundSoFar()
        {
            ShowHead(any: true);
            ShowFiltered();
            ShowFigures();
            ShowStrip();
        }

        /// <summary>A narrow window has no room for the note beside the button, which then says it in its tip.</summary>
        void FitNote() => ChangedNote.Visibility = ChangedNote.Text.Length == 0 || ActualWidth > 0 && ActualWidth < 1280 ? Visibility.Collapsed : Visibility.Visible;

        // Nothing found can be for want of looking: the size a file must have at least is said, and one click takes the next smaller one.
        string SmallerLeftOut() => _searched.Least > 0 ? "\n" + string.Format(Words.Get("Files smaller than {0} were not compared."), Format.Bytes(_searched.Least)) : "";

        async void Smaller_Click(object sender, RoutedEventArgs e)
        {
            _size.Choose(100 * SizePicker.Kilobyte);
            await Search();
        }

        void ShowHint(bool shown, bool located)
        {
            EmptyHint.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (!shown) return;
            Smaller.Visibility = _notice.Title != null && _groups.Count == 0 && _searched.Least > 100 * SizePicker.Kilobyte && Outdated() == null ? Visibility.Visible : Visibility.Collapsed;
            Smaller.Content = string.Format(Words.Get("Compare files from {0}"), "100 KB");
            bool first = _notice.Title == null;
            EmptyTitle.Text = _notice.Title ?? Words.Get(located ? "Ready to compare files" : "Choose where to look for duplicates");
            EmptyText.Text = _notice.Text ?? Words.Get(located ? "Select Find duplicates to compare files in these locations." : "Choose folders and drives");
            HowItWorks.Visibility = first ? Visibility.Visible : Visibility.Collapsed;
            if (!first || HowItWorks.Children.Count > 0) return;
            HowItWorks.Children.Add(ToolList.Point(1, "Files are compared by their contents", Words.Get("Files of the same size are read and compared. Their names do not matter.")));
            HowItWorks.Children.Add(ToolList.Point(2, "You choose what to delete", Words.Get("A search does not mark anything, and one copy in each set is always kept. Games and apps may need a copy at every path.")));
            HowItWorks.Children.Add(ToolList.Point(3, "Checked once more", Words.Get("Each copy is compared byte for byte with the kept one before it is deleted.")));
        }

        void ShowHead(bool any)
        {
            Filters.Visibility = any && !OnFolders && !Searching && _done == null ? Visibility.Visible : Visibility.Collapsed;
            if (!Comparing) ResultHeader.Box = _done?.Filter ?? FilterBox;
            if (_done != null) { ShowDoneHead(); return; }
            if (OnFolders && any && !Searching) { ShowFoldersHead(); return; }
            BackToList.Visibility = DoneTitle.Visibility = Alike.Visibility = Visibility.Collapsed;
            Tabs.Visibility = ShowOptions.Visibility = Visibility.Visible;
            string sets = Marks.Sets.ToString("N0"), bytes = Format.Bytes(Marks.Bytes);
            ResultSummary.Text = !any ? ""   // (the page says why, in the place of the list)
                : Searching ? Marks.Sets == 0 ? Words.Get("Searching for duplicates") : Marks.Sets == 1 ? string.Format(Words.Get("1 set so far, {0} in extra copies"), bytes) : string.Format(Words.Get("{0} sets so far, {1} in extra copies"), sets, bytes)
                : string.Format(Words.Get(Panes.SideShown   // (whose figures say how much is in extra copies)
                    ? Marks.Sets == 1 ? "1 set, {1} files" : "{0} sets, {1} files"
                    : Marks.Sets == 1 ? "1 set, {1} files, {2} in extra copies" : "{0} sets, {1} files, {2} in extra copies"), sets, Marks.Files.ToString("N0"), bytes) +
                  (_sampled ? " " + Words.Get("(compared by samples)") : _stoppedEarly ? " " + Words.Get("(stopped early)") : "");
            Spent.Show(!Searching && _took > TimeSpan.Zero ? _took : (TimeSpan?)null);
            SourceNote.Text = Searching || !any ? "" : _scanSourceNote ?? "";
            SelectTools.Visibility = ColumnsButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            SelectTools.IsEnabled = true;   // (what is found can be marked while the search goes on)
        }

        /// <summary>What the words in the box change besides the rows.</summary>
        void ShowFiltered()
        {
            if (_done != null)
            {
                var box = _done.Filter;
                ActiveFilters.Say(_done.Table.List.Items.Count, _done.Going.Count, box.PatternNotice);
                ActiveFilters.Show(box.Clear, (string.IsNullOrWhiteSpace(box.Text) ? null : ActiveFilterBar.Typed(box.Text.Trim()), box.Clear, null));
                return;
            }
            bool any = _groups.Count > 0 && !Searching, folders = OnFolders;
            if (folders) ShowFolders();
            NoneListed.Show(any && !folders && _rows?.Count == 0, _filter?.Problem);
            int shown = folders ? _folderList.Shown : _order.Length, all = folders ? _sets?.Count ?? 0 : _groups.Count;
            ActiveFilters.Say(shown, all, FilterBox.PatternNotice, "{0} of {1} sets shown");
            string typed = FilterBox.Text.Trim();
            var kinds = KindFilter.Names(any && !folders ? _kinds : 0);
            ActiveFilters.Show(ClearFilters, (any && typed.Length > 0 && (!folders || _sets != null) ? ActiveFilterBar.Typed(typed) : null, FilterBox.Clear, null),
                (KindFilter.Chip(kinds), () => ClearKinds(), string.Join(", ", kinds)));
        }

        void ShowStrip()
        {
            int marked = Marks.Marked;
            bool several = marked == 0 && _chosen.Count > 1;
            var drives = Marks.Drives.Where(d => d.Marked > 0).OrderByDescending(d => d.MarkedBytes).ToList();
            string unread = _unread == null || Searching ? "" : _unread + ". ", compared = unread + Words.Get(_online ? "Files in Google Drive are compared by the fingerprint Google keeps of each, so they are not downloaded" : "Compared byte for byte before anything is deleted");
            if (marked > 0) Marked.Show(ItemSymbol.Sign("IcCopy", "Text"), string.Format(Words.Get(marked == 1 ? "1 copy marked" : "{0} copies marked"), marked.ToString("N0")),
                drives.Count < 2 ? compared : unread + string.Join(", ", drives.Take(4).Select(d => ScanSet.ShortName(d.Root) + " " + Format.Bytes(d.MarkedBytes))) + (drives.Count > 4 ? ", …" : ""),
                new Fact(Format.Bytes(Marks.MarkedBytes), Words.Get("Frees")));
            else if (several) Marked.Show(ItemSymbol.Sign("IcFiles", "Text"), string.Format(Words.Get("{0} selected"), _chosen.Count.ToString("N0")), null, new Fact(Format.Bytes(_chosen.Sum(Marks.Frees)), Words.Get("Extra copies")));
            else Marked.Show(null, Words.Get("Mark the copies to delete or to replace. One copy in each set is always kept."), compared);
            bool files = _done == null && !OnFolders && _groups.Count > 0;
            ClearMarks.Visibility = files && marked > 0 ? Visibility.Visible : Visibility.Collapsed;
            SelectNone.Visibility = files && several ? Visibility.Visible : Visibility.Collapsed;
            LinkBtn.IsEnabled = RemoveBtn.IsEnabled = !Searching && marked > 0;
            RemoveBtn.Content = marked == 0 ? Words.Get("Delete copies") : marked == 1 ? Words.Get("Delete 1 copy") : string.Format(Words.Get("Delete {0} copies"), marked.ToString("N0"));
        }
    }
}
