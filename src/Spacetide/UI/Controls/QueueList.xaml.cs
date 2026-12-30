using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The list of picked files and folders, one for every page that does something with such a list (Copy / Move,
    /// Delete): Add, the name and size filters, the rows and their order, taking rows off, the count and Clear list,
    /// dropping and Ctrl+V.  The page keeps what is picked and says what a row is; what a person sees and does in
    /// the list is all here, so that the pages cannot come apart.
    /// </summary>
    internal partial class QueueList : UserControl
    {
        /// <summary>A long list of scan results answers from the scan, without an item of its own for each.</summary>
        internal abstract class Results : PickedItems
        {
            protected Results() : base(Array.Empty<IPickedItem>()) { }
            /// <summary>The list as it is now, with what was added to it by path.  It stays so when items are taken off: others may read it.</summary>
            internal abstract PickedItems Now(IPickedItem[] added);
            internal abstract void Remove(IEnumerable<IPickedItem> items, Func<string, bool> removeAdded);
            /// <summary>Restoring a cleared list: a path picked since takes the place of its old scan result.</summary>
            internal abstract void Restore(IEnumerable<string> added);
            /// <summary>No result is left, whatever was added by path since.</summary>
            internal abstract bool Empty { get; }
            /// <summary>Rows backed by scan numbers, ahead of anything added by path.</summary>
            internal abstract int FromScan { get; }
        }

        /// <summary>The results the page was opened with; null for a list of picked items alone.</summary>
        internal Results Scanned { get; set; }

        internal readonly Button Add = new Button();
        internal readonly QueueFilters Filters = new QueueFilters();
        readonly HeaderSort _sort;
        GridColumns _widths, _doneWidths;

        IEqualityComparer<string> _paths;
        Func<PickedItems> _read = () => new PickedItems(Array.Empty<IPickedItem>());
        Action<IEnumerable<IPickedItem>> _remove = items => { };
        Action<int> _makeRoom = count => { };
        Func<bool> _canAdd = () => false;
        Func<Action> _clear;
        PickedItems _items = new PickedItems(Array.Empty<IPickedItem>());
        int[] _shown = Array.Empty<int>(), _unknown = Array.Empty<int>(), _order;   // (all in the list's order, once they were shown so)
        PickedSum _all = new PickedSum(), _batch = new PickedSum();
        LazyRows<QueueRow> _rows;
        bool _restoring, _locked, _colored = true;
        PageBar _bar;

        internal readonly Button BackToList = new Button { HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };

        internal void ResultActions(OneLine footer)
        {
            BackToList.SetResourceReference(StyleProperty, "ResultBack");
            BackToList.Click += BackToList_Click;
            footer.Children.Insert(1, BackToList);
        }

        public QueueList()
        {
            InitializeComponent();
            HeadTools.Children.Add(Filters.Sizes);
            Top.Box = Filters.Names;
            _sort = new HeaderSort(Files, (key, descending) => Sorted()).Column(NameColumn, "name", false).Column(SizeColumn, "size", true)
                .Column(FilesColumn, "files", true).Column(ChangedColumn, "changed", true).Column(FolderColumn, "folder", false);
            _sort.Set("size", true);
            Files.PicksChanged += () =>
            {
                Settle();
                Tell();
            };
            ToolList.RemoveOnDel(Files, TakeOff);
            PathCopy.Attach<OutcomeRow>(Done, row => row.Path);
            Add.Click += (s, e) => AddRequested?.Invoke();
            // a folder is shown in the colour of what fills it once that is known
            Loaded += (s, e) =>
            {
                FolderKinds.Ready -= KindsReady;
                FolderKinds.Ready += KindsReady;
                if (!_colored) KindsReady(AppState.I.Tree);
            };
            Unloaded += (s, e) => FolderKinds.Ready -= KindsReady;
            Filters.Changed += Refilter;
            Filters.Names.LeadsTo(Files, () => Filtering, choose: false);
        }

        /// <summary>What the page puts in the row under the title: Add, and the box that filters the listed names.</summary>
        internal PageBar Bar => _bar ??= new PageBar { Start = Add, Top = Top };

        /// <summary>What the empty list asks for, such as "Add items to copy or move", under the page's icon (Tag).</summary>
        public string EmptyTitle { get => EmptyHeading.Text; set => EmptyHeading.Text = value; }
        public string EmptyText { get => EmptyWords.Text; set => EmptyWords.Text = value + " " + ToolList.FilledByHand; }
        /// <summary>The command other lists offer for this one.</summary>
        public string AddCommand
        {
            set => EmptyMore.Text = string.Format(Words.Get("You can also select files in File manager or any other list, right-click them and choose {0}"), _addCommand = value);
        }

        /// <summary>Add files or folders… was pressed: the page opens the picker in its own way.</summary>
        internal event Action AddRequested;
        /// <summary>Files and folders dropped on the page, or pasted there.</summary>
        internal event Action<string[]> PathsGiven;
        /// <summary>The rows, the filters or the selection changed: the page's action follows.</summary>
        internal event Action Changed;
        /// <summary>The list was emptied; the action brings it back.</summary>
        internal event Action<Action> Cleared;

        void ResultColumns(string name)
        {
            _doneWidths = new GridColumns(Done, name + ".done").Add(ItemColumn, "name", min: 190)
                .Add(AmountColumn, "size", min: 76, max: 130, texts: () => SeenDone(row => row.Size), semiBold: true)
                .Add(ResultColumn, "result", min: 90, max: 240, texts: () => SeenDone(row => row.Word), pad: 44)
                .Add(PlaceColumn, "path", min: 90).Fill(PlaceColumn, ItemColumn).GiveWay(PlaceColumn).BarsTo(AmountColumn);
        }

        /// <param name="page">The page: what is dropped anywhere on it is taken.</param>
        /// <param name="name">The name the list's columns are kept under.</param>
        /// <param name="queue">What is picked, by path.  The page adds to it and calls <see cref="Refresh"/>, as it
        /// does once it is ready to be told of the list (<see cref="Changed"/>).</param>
        /// <param name="canAdd">False while the page works on the list: nothing can be dropped on it then.</param>
        internal void Init<T>(FrameworkElement page, string name, Dictionary<string, T> queue, Action<Dictionary<string, T>> replace, Func<bool> canAdd) where T : class, IListedItem =>
            Init(page, name, queue, replace, canAdd, item => item.Path, path => path, queue.Comparer);

        internal void Init<K, T>(FrameworkElement page, string name, Dictionary<K, T> queue, Action<Dictionary<K, T>> replace,
            Func<bool> canAdd, Func<T, K> itemKey, Func<string, K> keyOf, IEqualityComparer<string> paths) where T : class, IListedItem
        {
            _paths = paths;
            _widths = new GridColumns(Files, name).Add(NameColumn, "name", min: 190)
                .Add(SizeColumn, "size", min: 76, max: 130, texts: () => Seen(row => row.Size), semiBold: true)
                .Add(FilesColumn, "files", min: 56, max: 110, texts: () => Seen(row => row.Files))
                .Add(ChangedColumn, "changed", min: 90, max: 170, texts: () => Seen(row => row.Changed))
                .Add(FolderColumn, "path", min: 90).Fill(FolderColumn, NameColumn).GiveWay(FilesColumn, ChangedColumn, FolderColumn).BarsTo(SizeColumn)
                .Choose(_sort, NameColumn, column => column != FilesColumn || _all.Folders > 0);   // (a list of files alone has nothing to count)
            _widths.AsAdded = () => { _sort.Set(null, false); Sorted(); };
            ButtonMenu.Under(ColumnsButton, _widths.Menu);
            ResultColumns(name);
            int had = 0;
            bool gaps = false;
            _read = () =>
            {
                var rules = IgnoredPaths.Current;
                if (rules.Active)
                    // An ignored item leaves a hole even if the list grew in the same batch.
                    foreach (var entry in queue.Where(pair => rules.Hides(pair.Value.Path)).ToList()) gaps |= queue.Remove(entry.Key);
                gaps |= queue.Count < had;
                had = queue.Count;
                var items = queue.Count == 0 ? Array.Empty<T>() : new T[queue.Count];
                if (items.Length > 0) queue.Values.CopyTo(items, 0);
                return Scanned?.Now(items) ?? new PickedItems(items);
            };
            _makeRoom = count =>
            {
                // Make the first large list at its final size. Growing it in steps leaves every earlier array to collect.
                if (count >= Many && queue.Count == 0 && Scanned == null)
                    Use(new Dictionary<K, T>(count, queue.Comparer), false);
                // (a new item would take the place of one that was taken off, and not come last)
                if (!gaps) return;
                gaps = false;
                var items = queue.ToArray();
                queue.Clear();
                foreach (var item in items) queue.Add(item.Key, item.Value);
            };
            InitMenus();
            _remove = items =>
            {
                if (Scanned == null) foreach (var item in items) queue.Remove(item is T listed ? itemKey(listed) : keyOf(item.Path));
                else
                {
                    Scanned.Remove(items, path => queue.Remove(keyOf(path)));
                    if (Scanned.Empty) Scanned = null;
                }
            };
            // Keep the list itself for Undo. Clearing a million items and adding each one again would stop the window.
            void Use(Dictionary<K, T> next, bool hasGaps)
            {
                queue = next;
                replace(next);
                gaps = hasGaps;
                had = next.Count;
            }
            _clear = () =>
            {
                var results = Scanned;
                var previous = queue;
                bool hadGaps = gaps;
                Scanned = null;
                Use(new Dictionary<K, T>(previous.Comparer), false);
                return () =>
                {
                    if (_locked) return;
                    results?.Restore(queue.Values.Select(item => item.Path));
                    if (queue.Count == 0) Use(previous, hadGaps);
                    else
                    {
                        // Keep the newer review when the same path was picked again, including its file identity.
                        _makeRoom(0);
                        foreach (var item in previous)
                            if (!queue.ContainsKey(item.Key)) queue.Add(item.Key, item.Value);
                    }
                    if (results != null && !results.Empty) Scanned = results;
                    Refresh();
                };
            };
            _canAdd = canAdd;
            _host = page;
            _page = name;
            _put = (old, now) =>
            {
                if (Scanned != null) _remove(old);   // (what is picked keeps its place in the order it was added in)
                foreach (T item in now) queue[itemKey(item)] = item;
            };
            page.IsEnabledChanged += (s, e) => EnableTools();
            Missing.CleanupWanted += () => ((MainWindow)Window.GetWindow(this)).ShowView("clean");
            page.AllowDrop = true;
            page.DragOver += (s, e) =>
            {
                DropPointer.Say(e, _canAdd() && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None, Words.Get("Add to the list"));
            };
            page.Drop += (s, e) =>
            {
                e.Handled = true;
                if (FileDrop.Read(e.Data) is string[] paths) PathsGiven?.Invoke(paths);
            };
        }

        bool _someGone;

        /// <summary>Every item again, the largest first.</summary>
        internal void ResetFilters()
        {
            _sort.Set("size", true);
            ShowEverything();
        }

        void ShowEverything()
        {
            Filters.Names.Clear();
            Filters.Sizes.ClearFilter();
        }

        internal int Total => _items.Count;
        internal long SharedCharacters { get; private set; }
        internal PickedItems Items => _items;
        /// <summary>How much an action takes: what is selected, or with nothing selected all that is shown.</summary>
        internal PickedSum BatchSum { get { Settle(); return _batch; } }
        internal int BatchCount => _batch.Count;
        internal int BatchFolders => _batch.Folders;
        /// <summary>What the action button calls them: "3 files", "2 folders", "5 items".</summary>
        internal string BatchLabel => BatchCount == 0 ? Words.Get("items") : ToolList.Items(BatchCount, BatchFolders);
        /// <summary>Some of the rows are selected, so that an action takes only those.</summary>
        internal bool Chosen => Files.PickedCount > 0 && Files.PickedCount < _shown.Length;
        /// <summary>The numbers of the items an action takes, in the list's order.</summary>
        internal int[] BatchNumbers
        {
            get
            {
                Settle();
                if (!Chosen) return ThereNumbers;
                var picked = Files.PickedFrom(_shown);
                return _someGone ? Array.FindAll(picked, i => !_items.Gone(i)) : picked;
            }
        }
        /// <summary>The rows without those that are gone.</summary>
        internal int[] ThereNumbers => _someGone ? _shown.Where(i => !_items.Gone(i)).ToArray() : _shown;
        IEnumerable<int> PickedNumbers() => Files.PickedPlaces().Select(place => _shown[place]);
        internal IEnumerable<T> Batch<T>() => BatchNumbers.Select(i => (T)_items[i]);

        /// <summary>While the page works on the rows, nothing in the list can be changed.</summary>
        internal bool Locked
        {
            get => _locked;
            set
            {
                _locked = value;
                if (value)
                {
                    StopReading();
                    // (an Undo that brings a cleared list back would do so in the middle of the work)
                    if (_cleared) (Window.GetWindow(this) as MainWindow)?.EndUndo(ToolList.Cleared);
                    _cleared = false;
                }
                _offered = null;   // (what the page itself takes away is in its result)
                EnableTools();
            }
        }

        void EnableTools()
        {
            bool free = !_locked && IsEnabled;
            ListTools.IsEnabled = Files.IsEnabled = !_locked;
            Add.IsEnabled = Filters.Names.IsEnabled = Filtered.IsEnabled = free;
            ClearList.IsEnabled = !_locked && Total > 0;
            (Window.GetWindow(this) as MainWindow)?.UpdateNavigation();   // (Refresh follows what is listed)
        }

        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_locked || tree?.Kinds == null || tree != AppState.I.Tree) return;
            if (_outcome != null) ShowOutcomeRows();
            else if (_all.Folders + _unknown.Length > 0)
            {
                CountAnew();   // (this scan may know them)
                Sorted();
            }
        }));

        (int, FileDateStyle) _format = Settings.Current.Written;

        /// <summary>The page is opened: sizes, numbers and dates are shown anew when they are written another way since.</summary>
        internal void Activated()
        {
            TakeIn();
            if (_locked || _format == Settings.Current.Written) return;
            _format = Settings.Current.Written;
            if (_outcome != null) ShowOutcomeRows();
            else Sorted();
        }

        /// <summary>Shows the page's items again, after it added or took some.</summary>
        /// <param name="took">How long that took, for the line over the list; not given, what the list itself needs.</param>
        internal void Refresh(TimeSpan? took = null)
        {
            _filtering.Drop();
            var watch = Stopwatch.StartNew();
            var listing = List(_read(), Filters.Read(_sort));
            Put(listing, took ?? watch.Elapsed);
        }

        readonly LastAsked _filtering = new LastAsked();

        /// <summary>The filter is at work: what is shown is still that of the words before.</summary>
        internal bool Filtering => _filtering.Working;

        // Only the filters changed: the same items in the same order, so that nothing is read or sorted again.
        void Refilter()
        {
            var watch = Stopwatch.StartNew();
            var (items, unknown, choice, order) = (_items, _unknown, Filters.Read(_sort), _order);
            _filtering.Ask(items.Count, stop => List(items, choice, order, unknown, stop), listing => Put(listing, watch.Elapsed));
        }

        /// <summary>What is done with the list is done with what the filters say now, not with what was shown a moment ago.</summary>
        void Settle()
        {
            if (Filtering) Refresh();
        }

        /// <summary>From so many items on the list is put together off the window's thread.</summary>
        internal const int Many = 20000;

        /// <summary>Puts new items on the list and shows it: a long one off the window's thread, with the list locked meanwhile.</summary>
        /// <returns>Where the first added row appears, or -1 if none is shown.</returns>
        internal async Task<int> Grow(IReadOnlyList<IPickedItem> added, Action add, Stopwatch watch, bool findFirst = true)
        {
            _filtering.Drop();
            var choice = Filters.Read(_sort);
            int before = Total;
            int first = -1;
            Listing Make()
            {
                _makeRoom(added.Count);
                add();
                var list = List(_read(), choice);
                if (findFirst && added.Count > 0 && list.Shown.Length > 0)
                    first = before == 0 ? 0 : FirstAdded(list, added, before);
                return list;
            }
            Listing listing;
            if (Math.Max(added.Count, Total) < Many) listing = Make();
            else
            {
                Locked = true;
                try { listing = await Task.Run(Make); }
                finally { Locked = false; }
            }
            Put(listing, watch.Elapsed);
            return first;
        }

        /// <summary>The items as they are listed: which of them the filters let through, in what order, and how much that is.</summary>
        sealed class Listing
        {
            internal PickedItems Items;
            internal int[] Shown, Unknown, Order;
            internal string Problem;
            internal readonly PickedSum All = new PickedSum();
            internal bool SomeGone;
            internal long Most, SharedCharacters;
        }

        /// <param name="order">All items as they are sorted, and those of an unknown size, where only the filters changed since.</param>
        static Listing List(PickedItems items, QueueFilters.Choice choice, int[] order = null, int[] unknown = null, CancellationToken stop = default)
        {
            var list = new Listing { Items = items, Shown = QueueFilters.Apply(items, choice, order, stop), Problem = choice.Problem };
            list.Order = order ?? (list.Shown.Length == items.Count ? list.Shown : null);
            var targets = items.DeleteTargets;
            foreach (int i in list.Shown)
            {
                if (items.Gone(i)) { list.SomeGone = true; continue; }   // (it is listed, and nothing is done with it)
                list.All.Add(items, i);
                if (targets != null) list.SharedCharacters += targets[i].Key.SharedCharacters;
                list.Most = Math.Max(list.Most, items.Bytes(i));
            }
            stop.ThrowIfCancellationRequested();
            // (one that is not shown can be there once its size is known)
            list.Unknown = unknown ?? (list.All.More || list.Shown.Length < items.Count
                ? Enumerable.Range(0, items.Count).Where(i => items.Files(i) < 0 && !items.Gone(i)).ToArray() : Array.Empty<int>());
            return list;
        }

        void Put(Listing listing, TimeSpan took)
        {
            if (_outcome != null) ShowOutcome(null);
            (_items, _shown, _order, _all, _unknown, _someGone) = (listing.Items, listing.Shown, listing.Order, listing.All, listing.Unknown, listing.SomeGone);
            SharedCharacters = listing.SharedCharacters;
            _colored = AppState.I.Tree?.Kinds != null;
            var (items, shown, most) = (_items, _shown, listing.Most);
            _rows = new LazyRows<QueueRow>(shown.Length, place => new QueueRow(place, shown[place], items[shown[place]], most), row => row.Place);
            bool restoring = _restoring;
            _restoring = true;   // (the new rows are told of once, at the end)
            Files.ItemsSource = _rows;
            _restoring = restoring;
            _widths?.ContentChanged();
            bool any = Total > 0;
            Files.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            DropArea.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            Add.Style = V.StyleOf(any ? "AddMore" : "AddItems");
            Empty.Show(any && _shown.Length == 0, listing.Problem);
            Spent.Show(any ? took : (TimeSpan?)null);
            ShowFilters(any);
            Tell();
            CountFolders();
            TakeIn();
        }

        void ShowFilters(bool any)
        {
            Filters.Sizes.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            Filtered.Say(_shown.Length, Total, Filters.Names.PatternNotice);
            string name = any && Filters.ByName ? ActiveFilterBar.Typed(Filters.Names.Text.Trim()) : null;
            Filtered.Show(ShowEverything, (name, Filters.Names.Clear, null), (any ? Filters.Sizes.FilterLabel : null, Filters.Sizes.ClearFilter, null));
        }

        IEnumerable<string> Seen(Func<QueueRow, string> text)
        {
            for (int i = 0; i < _rows?.Count; i++) yield return text(_rows[i]);
        }

        IEnumerable<string> SeenDone(Func<OutcomeRow, string> text)
        {
            if (Done.ItemsSource is not LazyRows<OutcomeRow> rows) yield break;
            for (int i = 0; i < rows.Count; i++) yield return text(rows[i]);
        }

        /// <summary>Ctrl+V adds the files and folders copied in File Explorer, or the paths copied as text.</summary>
        internal bool OnKey(Key key, ModifierKeys mods, bool typing)
        {
            if (key != Key.V || mods != ModifierKeys.Control) return false;
            var paths = V.ClipboardPaths(typing);
            if (paths == null) return false;
            PathsGiven?.Invoke(paths);
            return true;
        }

        void Sorted() => Relist(sorted: true);

        /// <summary>Says under the list that the page adds to it, until the list is shown again.</summary>
        internal void SayAdding(bool adding)
        {
            if (!adding) { Tell(); return; }
            Status.Text = Total == 0 ? Words.Get("Adding items…") : string.Format(Words.Get("Adding to {0}…"), ToolList.Items(_all.Count, _all.Folders));
            SizeNow.Text = "";
        }

        void Tell()
        {
            if (_restoring || _locked) return;
            int selected = Files.PickedCount;
            _batch = _all;
            if (selected > 0 && selected < _shown.Length)
            {
                // When the total is exact and still current, count the smaller
                // side. A folder that is still being measured needs a direct sum.
                bool others = selected > _shown.Length / 2 && !_all.More && _items.SizesUnchanged;
                var sum = new PickedSum();
                foreach (int place in Files.PickedPlaces(others))
                {
                    int number = _shown[place];
                    if (!_someGone || !_items.Gone(number)) sum.Add(_items, number);
                }
                _batch = others ? _all.Without(sum) : sum;
            }
            EnableTools();
            string count = selected > 0 ? string.Format(Words.Get("{0} of {1} selected"), selected.ToString("N0"), _shown.Length.ToString("N0"))
                : ToolList.Items(_all.Count, _all.Folders);
            Status.Text = Total == 0 ? "" : count;
            SizeNow.Text = Total == 0 ? "" : _batch.Size;
            SelectNone.Visibility = selected > 0 ? Visibility.Visible : Visibility.Collapsed;
            ClearList.Visibility = ColumnsButton.Visibility = Total > 0 ? Visibility.Visible : Visibility.Collapsed;
            Changed?.Invoke();
        }

        /// <summary>Says what could not be added and why; with an offer to restart SpaceTide where its rights were the reason.</summary>
        internal void ShowLeftOut(List<(string Path, bool Folder, string Why)> items, int count, bool denied, MainWindow main)
        {
            bool helps = denied && !Elevation.IsAdministrator;
            Missing.Show(string.Format(Words.Get(count == 1 ? "{0} item was left out" : "{0} items were left out"), count.ToString("N0")), items, count,
                helps ? Words.Get("Restart as administrator") : null, () => AskForRights(main));
        }

        /// <summary>Restarts SpaceTide as administrator, after saying that the list does not come along.</summary>
        internal static void AskForRights(MainWindow main)
        {
            if (Dialogs.Confirm(main, Words.Get("Restart as administrator?"),
                    Words.Get("As administrator SpaceTide may open more files. The list is empty after the restart, so add the items again.") + "\n\n" +
                    Words.Get("Windows will ask for your permission."), Words.Get("Restart as administrator"))) main.RestartAsAdmin();
        }

        void TakeOff()
        {
            if (!Files.IsEnabled || Files.PickedCount == 0) return;
            int first = Files.PickedPlaces().Min();
            _remove(PickedNumbers().Select(number => _items[number]).ToArray());
            Refresh();
            // the keyboard stays where the rows were; nothing is chosen there, as that would leave out the rest of the list
            int next = Math.Min(first, _shown.Length - 1);
            if (next >= 0) KeysTo(_items.Path(_shown[next]), scroll: true, hint: next);
        }

        /// <summary>Selects an item by its path, or the listed folder that holds it, as when it is clicked on the map.</summary>
        internal bool Choose(string path)
        {
            if (_locked) return false;
            // A file may be listed as well as a folder that holds it. Choose
            // the exact item first, then the closest listed folder.
            int chosen = -1, longest = -1;
            for (int place = 0; place < _shown.Length; place++)
            {
                string listed = _items.Path(_shown[place]);
                if (listed == path) { chosen = place; break; }
                if (listed.Length <= longest || !PathScope.IsUnder(path, listed)) continue;
                chosen = place;
                longest = listed.Length;
            }
            if (chosen < 0) return false;
            Files.PickOne(chosen);
            V.ToTop(Files, chosen, stay: true);
            return true;
        }

        bool _cleared;

        /// <summary>Clear list says so, with an Undo.</summary>
        internal void OfferCleared(MainWindow main) => Cleared += bringBack =>
        {
            _cleared = true;
            main.Toast(ToolList.Cleared, Words.Get("Undo"), bringBack);
        };

        void SelectNone_Click(object sender, RoutedEventArgs e) => Files.Pick(0, -1);

        void ClearList_Click(object sender, RoutedEventArgs e)
        {
            var bringBack = _clear();
            Refresh();
            Cleared?.Invoke(bringBack);
        }

        /// <summary>The list's part of the page's own menu.</summary>
        internal void FillMenu(PageMenu menu, MainWindow main)
        {
            AddPaste(menu);
            menu.Line();
            menu.Add(Words.Get("Undo earlier runs…"), () => main.ShowView("log"), "IcUndo");
        }
    }
}
