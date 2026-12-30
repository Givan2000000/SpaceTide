using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page Disk changes, what changed between the two scans that are compared: the list, its filters and the map.
    public partial class GrowthView
    {
        /// <summary>One file or folder of a list.  The texts are made as they are shown.</summary>
        abstract class ItemRow : FixedRow
        {
            /// <summary>How far the bar of the first row goes, of the row's width: what stands after the sizes is on clean ground.</summary>
            const double Reach = 0.4;
            const int NotLookedUp = -2;

            readonly GrowthView _page;
            readonly FileTree _tree;
            int _node;
            protected long Amount, Largest;

            protected ItemRow(GrowthView page, int place, int node, string path, bool folder)
            {
                (_page, _tree, Place, _node, Path, IsFolder) = (page, page._tree, place, node < 0 ? NotLookedUp : node, path, folder);
            }

            protected FileCategory Kind => !IsFolder ? Node < 0 ? FileTypes.OfName(Name) : FileTypes.Of(_tree, Node) : Node < 0 ? FileCategory.Folder : FolderKinds.Of(_tree, Node);
            internal int Place { get; }
            internal bool IsFolder { get; }
            /// <summary>Where it is in the scan on screen; -1 where that does not have it.</summary>
            internal int Node
            {
                get
                {
                    if (_node == NotLookedUp) _node = _tree.FindByPath(Path) is int node && node >= 0 && _tree.IsDir(node) == IsFolder ? node : -1;
                    return _node;
                }
            }
            public string Path { get; }
            public string Name => ScanSet.ShortName(Path);
            public override string ToString() => Name;
            public string FullFolder => FileTree.Above(Path) ?? "";
            public string Folder
            {
                get
                {
                    string within = _page._target.TrimEnd('\\') + "\\", folder = FullFolder;
                    return _tree.IsSet && _page._scope == _tree.Root ? folder
                        : folder.StartsWith(within, StringComparison.OrdinalIgnoreCase) ? folder.Substring(within.Length) : "";
                }
            }
            public ItemSymbol Icon => Node < 0 ? ItemSymbol.ForPath(Path, IsFolder) : ItemSymbol.For(_tree, Node, Name);
            public double Proportion => Math.Min(1, Amount / (double)Math.Max(1, Largest));
            public double BarShare => Proportion * Reach;
            public double BarWithin => 0;
            public virtual Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Kind) : null;
            public virtual Brush ColumnInk => ShareBars.Fill(0, Kind);
            internal abstract Fact[] Facts();
        }

        sealed class ChangedItem : ItemRow
        {
            readonly Snapshots.Change _change;
            readonly long _by;
            readonly string _since;
            readonly bool _sized, _now;

            /// <param name="sized">Its sizes are known, not only what changed in it.</param>
            internal ChangedItem(GrowthView page, int place, Snapshots.Change change, bool sized = true) : base(page, place, change.Node, change.Path, change.Folder)
            {
                (_change, _by, _since, _sized, _now) = (change, ChangeTree.Amount(change), page._compared.From, sized, page._compared.To == null);
                (Amount, Largest) = (Math.Abs(_by), page._largestChange);
            }

            public string ChangeText => _by != 0 ? Format.SignedBytes(_by) : _change.IsNew ? Words.Alone(Words.Get("new")) : _change.IsGone ? Words.Alone(Words.Get("gone")) : Words.Get("Changed");
            public string ChangeInk => _by > 0 ? "DangerText" : _by < 0 ? "Success" : "Text2";
            // (the bar is how much it changed, so its color says which way, as on the map)
            string Way => _by > 0 ? "DangerBrush" : _by < 0 ? "Success" : "Water";
            public override Brush BarInk => ShareBars.BehindRows ? ShareBars.Tint(Way) : null;
            public override Brush ColumnInk => Theme.Live(Way);
            // (what takes as much room as before is told by its size)
            bool SameRoom => _change.Exact && _change.Delta == 0;
            public string BeforeText => _change.IsNew ? Words.Alone(Words.Get("new")) : Format.Bytes(SameRoom ? _change.ThenSize : _change.Then);
            public string AfterText => _change.IsGone ? Words.Alone(Words.Get("gone")) : Format.Bytes(SameRoom ? _change.NowSize : _change.Now);
            /// <summary>When a scan first found it so.</summary>
            public string WhenText => _change.When == default ? "" : Settings.Current.LastChange(_change.When.ToFileTime());
            public string WhenTip => _change.When == default ? null : Format.Moment(_change.When);

            internal override Fact[] Facts()
            {
                var by = new Fact(ChangeText, _change.IsNew ? Words.Alone(string.Format(Words.Get("new since {0}"), _since)) : Words.Get("Change"));
                return !_sized ? new[] { by } : new[]
                {
                    by, _change.IsNew ? null : new Fact(BeforeText, Words.Get("Before")), new Fact(AfterText, Words.Get(_now ? "Now" : "After")),
                    _change.When == default ? null : new Fact(WhenText, Words.Get("When")),
                };
            }
        }

        GridColumns _columns;
        HeaderSort _sort;
        List<Snapshots.Change> _changes = new List<Snapshots.Change>(), _matching = new List<Snapshots.Change>();   // the largest first
        List<int> _listed = new List<int>();     // the places in _matching, in the order of the list
        ChangeTree _onShow;                      // those listed, for the map; null until it is asked for
        (string From, string To, long Change, string Whole) _compared;
        DateTime? _filesSince;                   // before it only folders were recorded
        long _least, _largestChange = 1;
        NameSearch.Kind _kind = NameSearch.Kind.All;
        readonly LastAsked _filtering = new LastAsked();
        CancellationTokenSource _comparing = new CancellationTokenSource();
        bool _settingFilters;

        void MakeLists()
        {
            foreach (var (kind, label) in new[] { (NameSearch.Kind.All, "Files and folders"), (NameSearch.Kind.Files, "Files"), (NameSearch.Kind.Folders, "Folders") })
            {
                var choice = new RadioButton { GroupName = "growth-kind", Content = Words.Get(label), Tag = kind, IsChecked = kind == _kind };
                choice.Checked += (s, e) =>
                {
                    _kind = (NameSearch.Kind)choice.Tag;
                    Refilter();
                };
                Kinds.Choices.Add(choice);
            }
            foreach (long least in new[] { 0, 1L << 20, 10L << 20, 100L << 20, 1L << 30 })
            {
                var choice = new RadioButton { GroupName = "growth-min", Content = OrMore(least), Tag = least, IsChecked = least == _least };
                choice.Checked += (s, e) =>
                {
                    _least = (long)choice.Tag;
                    Refilter();
                };
                Least.Choices.Add(choice);
            }
            Directions.FillMenu = items =>
            {
                foreach (var way in Ways) new PageMenu(items).Choice((string)way.Content, way.IsChecked == true, () => way.IsChecked = true);
            };
            Directions.Label = (string)AllWays.Content;
            IEnumerable<string> Texts(Func<ChangedItem, string> text) => Enumerable.Range(0, Math.Min(120, List.Items.Count)).Select(i => text((ChangedItem)List.Items[i]));
            _columns = new GridColumns(List, "changes")
                .Add(NameColumn, "name", min: 130, max: 300, texts: () => Texts(r => r.Name), pad: 22 + 24)
                .Add(BarColumn, "bar", min: 62)
                .Add(ChangeColumn, "size", min: 82, max: 130, texts: () => Texts(r => r.ChangeText), semiBold: true)
                .Add(BeforeColumn, "before", min: 74, max: 130, texts: () => Texts(r => r.BeforeText))
                .Add(AfterColumn, "after", min: 74, max: 130, texts: () => Texts(r => r.AfterText))
                .Add(WhenColumn, "when", min: 84, max: 180, texts: () => Texts(r => r.WhenText))
                .Add(FolderColumn, "folder", min: 90).Fill(FolderColumn, NameColumn).GiveWay(BeforeColumn, WhenColumn, FolderColumn);
            _sort = new HeaderSort(List, (key, descending) => ShowRows())
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(BarColumn, "share", descendingFirst: true)
                .Column(ChangeColumn, "change", descendingFirst: true)
                .Column(BeforeColumn, "before", descendingFirst: true)
                .Column(AfterColumn, "after", descendingFirst: true)
                .Column(WhenColumn, "when", descendingFirst: true)
                .Column(FolderColumn, "folder", descendingFirst: false);
            _sort.Set("change", true);
            _columns.Choose(_sort, ChangeColumn, column => column != BarColumn || !ShareBars.BehindRows);
            AttachMenu(List);
        }

        void ClearChanges()
        {
            StopComparing();
            _filtering.Drop();
            if (_changes.Count > 0) _changes = new List<Snapshots.Change>();
            if (_matching.Count > 0) _matching = new List<Snapshots.Change>();
            _listed.Clear();
            _filesSince = null;
            _onShow = null;
            _onMap = null;
            List.ItemsSource = null;
            Note.Show(null);
            ShowCount(0, 0);
            Hint.Visibility = Visibility.Collapsed;
        }

        void StopComparing()
        {
            _comparing.Cancel();
            _comparing = new CancellationTokenSource();
        }

        async void Compare()
        {
            var t = _tree;
            if (t == null) return;
            int scope = _scope, from = Chart.From, to = Chart.To;
            string target = _target;
            if (from < 0 || from >= _snaps.Count) return;
            var start = _snaps[from].Time;
            var end = to >= 0 && to < _snaps.Count ? _snaps[to].Time : (DateTime?)null;   // null = the scan on screen
            using var loading = Loading.Begin(this, Words.Get("Comparing saved scans"));
            ClearChanges();
            if (!Recent) (Summary.Text, ShortSummary.Text) = (Words.Get("Comparing…"), "");
            var stop = _comparing.Token;
            var ignored = IgnoredPaths.Current;
            Snapshots.Comparison found;
            int unreadable = 0;
            try
            {
                found = await Task.Run(() =>
                {
                    var compared = Snapshots.Between(t.FullIndex, scope, target, start, end, ignored, stop);
                    // Folders this scan could not read (a standard scan without administrator rights) are not gone:
                    // leave them out of the list rather than report them as deleted, and say why the total may be off.
                    if (end == null && t.DeniedCount > 0) unreadable = compared.Changes.RemoveAll(c => !c.Exact && c.Delta < 0 && Unreadable(t, c));
                    FolderKinds.Of(t, scope);
                    return compared;
                });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                if (stop.IsCancellationRequested) return;
                Summary.Text = "";
                Note.Show(string.Format(Words.Get("Could not read that scan: {0}"), ex.Message));
                return;
            }
            if (stop.IsCancellationRequested || t != _tree) return;   // another scan was picked meanwhile
            (_changes, _filesSince) = (found.Changes, found.FilesSince);
            SayCompared(start, end, found.Now - found.Then);
            var notes = new List<string>();
            var missing = end == null && scope == t.Root ? t.MissingParts : Array.Empty<string>();
            if (missing.Length > 0) notes.Add(string.Format(Words.Get(missing.Length == 1 ? "{0} was not available for this scan and is left out." : "{0} were not available for this scan and are left out."), string.Join(", ", missing)));
            if (unreadable > 0) notes.Add(ToolList.Say(unreadable, "1 folder that looks smaller could not be read by this scan (Fast scan, as administrator, reads it) and is left out.",
                "{0} folders that look smaller could not be read by this scan (Fast scan, as administrator, reads them) and are left out."));
            if (_filesSince is DateTime since) notes.Add(string.Format(Words.Get("Before {0}, only folders of 1 MB or more are known."), DateOf(since, start)));
            if (found.Omitted > 0) notes.Add(ToolList.Say(found.Omitted, "1 very small change is not listed.", "{0} very small changes are not listed."));
            Note.Show(string.Join(" ", notes));
            AfterColumn.Header = Words.Get(end == null ? "Now" : "After");
            _sort.UpdateHeaders();
            Refilter();
        }

        internal void ExclusionsChanged()
        {
            Refilter();
            Compare();
        }

        /// <summary>The one sentence over the list, and more about it on hover.</summary>
        void SayCompared(DateTime from, DateTime? to, long scanned)
        {
            long used = _useDriveSpace && DriveScope ? Chart.Points[Chart.To].Value - Chart.Points[Chart.From].Value : 0;
            string whole = string.Format(Words.Get("In {0} the scanned data changed by {1}."), Span((to ?? _tree.ScannedAt) - from), Format.SignedBytes(scanned));
            if (used != 0) whole += " " + string.Format(Words.Get("Used space on the drive changed by {0}."), Format.SignedBytes(used));
            _compared = (DateOf(from, to ?? _tree.ScannedAt), to == null ? null : DateOf(to.Value, from), used != 0 ? used : scanned, whole);
        }

        void ShowSummary()
        {
            Heading.Visibility = Shown.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;   // (the picker says it)
            Heading.Text = Words.Get(Recent ? "Recently written" : "What changed");
            Summary.Text = ShortSummary.Text = "";
            if (Recent || Chart.From < 0) return;
            var (from, to, change, whole) = _compared;
            string name = _tree.IsSet && _scope == _tree.Root ? Words.Get("These locations") : ScanSet.ShortName(_target).TrimEnd('\\'), size = Format.Bytes(Math.Abs(change));
            Summary.Text = to == null
                ? change == 0 ? Format.Naming(Words.Get("{0} has the same size as on {1}"), name, from) : Format.Naming(Words.Get(change > 0 ? "{0} grew {1} since {2}" : "{0} shrank {1} since {2}"), name, size, from)
                : Format.Naming(Words.Get(change > 0 ? "{0} grew {1} from {2} to {3}" : change < 0 ? "{0} shrank {1} from {2} to {3}" : "{0} had the same size on {2} and {3}"), name, size, from, to);
            ShortSummary.Text = change == 0 ? Words.Get("No size change") : string.Format(Words.Get(change > 0 ? "Grew {0}" : "Shrank {0}"), size);
            ShortSummary.ToolTip = Summary.ToolTip = Summary.Text + "\n" + whole;
        }

        // ------------------------------------------------------------------ the filters

        void Filter_Changed(object sender, EventArgs e)
        {
            if (!_ready || _settingFilters) return;
            if (sender is RadioButton) Directions.Label = (string)Ways.First(way => way.IsChecked == true).Content;
            Refilter();
        }

        RadioButton[] Ways => new[] { AllWays, NewWay, GrewWay, ShrankWay, GoneWay };

        /// <summary>Which of the tabs is open; null for the one with everything.</summary>
        ChangeTree.Kind? Way => NewWay.IsChecked == true ? ChangeTree.Kind.New : GrewWay.IsChecked == true ? ChangeTree.Kind.Grew :
            ShrankWay.IsChecked == true ? ChangeTree.Kind.Shrank : GoneWay.IsChecked == true ? ChangeTree.Kind.Deleted : (ChangeTree.Kind?)null;

        static bool InTab(Snapshots.Change change, ChangeTree.Kind? way) => way == null || ChangeTree.KindOf(change) == way;

        /// <summary>The comparison through the current filters, largest change first.</summary>
        internal void Refilter()
        {
            if (_settingFilters || _tree == null) return;
            _filtering.Drop();
            if (Recent) { ShowRecentRows(); return; }
            string query = Search.Text.Trim();
            var filter = Search.ReadQuery();
            var (tree, scope, changes, least, kind, way) = (_tree, _scope, _changes, _least, _kind, Way);
            var (rules, key, descending, map, memory) = (IgnoredPaths.Current, _sort.Key, _sort.Descending, Panes.SideShown, Map.Memory);
            var (previous, drawn) = (_matching, _onShow);
            // (a path is matched against each of its folders: ten times the work of a name)
            _filtering.Ask(changes.Count * 10L, stop =>
            {
                var asked = filter.Problem != null ? Array.Empty<int>() : NameSearch.Matching(filter, changes.Count, (i, regex) => changes[i] is var c && InTab(c, way) &&
                    (kind == NameSearch.Kind.All || c.Folder == (kind == NameSearch.Kind.Folders)) && (least == 0 || Math.Abs(ChangeTree.Amount(c)) >= least) && !rules.Hides(c.Path) && InLayer(c.Path) &&
                    NameSearch.Matches(new NameSearch.Row { Text = c.Path, Size = c.Now, Modified = c.When == default ? 0 : c.When.ToFileTimeUtc(), IsFolder = c.Folder }, filter, regex), stop);
                // A comparison supplies its own rows in order. Typing another letter may leave all the same
                // rows on screen. Only the same rows of that comparison can use the tree already drawn.
                bool whole = asked.Length == changes.Count;
                var found = new Found { Matching = whole ? changes : new List<Snapshots.Change>(asked.Length) };
                if (!whole)
                    foreach (int i in asked)
                    {
                        found.Matching.Add(changes[i]);
                        if (changes[i].Folder) found.Folders++;
                    }
                foreach (var c in changes)
                    if (InTab(c, way)) found.Count(c.Folder);
                if (whole) found.Folders = found.FoldersInTab;
                found.Listed = Sorted(found.Matching, key, descending, stop);
                if (map)
                    found.Map = drawn != null && drawn.AllKinds == (way == null) && drawn.MemoryShown == memory &&
                        asked.Length > 0 && previous.Count == asked.Length && (previous == found.Matching || previous.SequenceEqual(found.Matching))
                        ? drawn : ChangeTree.Of(found.Matching, tree, scope, all: way == null, memory, stop);
                return found;
            }, found => Show(found, filter, query));
        }

        /// <summary>What the filters let through, and what it comes to.</summary>
        sealed class Found
        {
            internal List<Snapshots.Change> Matching;   // the largest first
            internal List<int> Listed;
            internal ChangeTree Map;
            internal int Folders, InTab, FoldersInTab;

            internal void Count(bool folder)
            {
                InTab++;
                if (folder) FoldersInTab++;
            }
        }

        /// <summary>Says under the list how many files and folders it holds.</summary>
        void ShowCount(int listed, int folders) => Counted.Text = listed == 0 ? "" : ToolList.Items(listed, folders);

        static string ShownOf(int all, int folders) => folders == 0 ? "{0} of {1} files shown" : folders == all ? "{0} of {1} folders shown" : "{0} of {1} items shown";

        void Show(Found found, NameSearch.Query filter, string query)
        {
            _onMap = null;
            (_matching, _onShow) = (found.Matching, found.Map);
            ShowCount(_matching.Count, found.Folders);
            _largestChange = _matching.Count > 0 ? Math.Abs(ChangeTree.Amount(_matching[0])) : 1;
            Filters.On = (_least > 0 ? 1 : 0) + (_kind != NameSearch.Kind.All ? 1 : 0);
            ActiveFilters.Say(_matching.Count, found.InTab, Search.PatternNotice, ShownOf(found.InTab, found.FoldersInTab));
            ActiveFilters.Show(ClearFilters,
                (_kind == NameSearch.Kind.All ? null : (string)KindChoice(_kind).Content, () => KindChoice(NameSearch.Kind.All).IsChecked = true, null, Kinds),
                (_least > 0 ? OrMore(_least) : null, () => LeastChoice(0).IsChecked = true, null, Least),
                (LayerChip, () => LookInside(null), _within?.Path, null),
                (query.Length == 0 ? null : ActiveFilterBar.Typed(query), () => Search.Text = "", null, null));
            ShowRows(found.Listed);
            ShowMap();
#if TESTS
            if (_chooseFirst && List.Items.Count > 0) List.SelectedIndex = 0;
#endif
        }

        /// <summary>The folder of a path in the scan on screen, or the nearest one above it that is still there.</summary>
        int NodeAround(string path)
        {
            for (; path != null; path = FileTree.Above(path))
                if (_tree.FindByPath(path) is int node && node >= 0) return node;
            return -1;
        }

        static string OrMore(long least) => least == 0 ? Words.Get("Any size") : string.Format(Words.Get("{0} or more"), Format.Limit(least));

        ToggleButton LeastChoice(long least) => Least.Choices.First(choice => (long)choice.Tag == least);
        ToggleButton KindChoice(NameSearch.Kind kind) => Kinds.Choices.First(choice => (NameSearch.Kind)choice.Tag == kind);

        void ClearFilters()
        {
            _settingFilters = true;
            KindChoice(NameSearch.Kind.All).IsChecked = LeastChoice(0).IsChecked = true;
            Search.Text = "";
            _settingFilters = false;
            LookInside(null);
        }

        // ------------------------------------------------------------------ the list and the map

        static List<int> Sorted(List<Snapshots.Change> matching, string key, bool descending, CancellationToken stop = default)
        {
            int count = matching.Count;
            int[] places = null;
            if (key is "change" or "share") descending = !descending;   // already largest first
            else if (key is "name" or "folder")
            {
                // Take the name or folder out of each path once, instead of for every comparison.
                var keys = new string[count];
                for (int i = 0; i < count; i++)
                {
                    if ((i & 1023) == 0) stop.ThrowIfCancellationRequested();
                    string path = matching[i].Path;
                    keys[i] = key == "name" ? ScanSet.ShortName(path) : FileTree.Above(path);
                }
                places = ParallelSort.ByKey(keys, StringComparer.CurrentCultureIgnoreCase, stop: stop);
            }
            else
            {
                places = ParallelSort.Order(count, (a, b) =>
                {
                    var left = matching[a];
                    var right = matching[b];
                    int order = key switch
                    {
                        "before" => left.Then.CompareTo(right.Then),
                        "when" => left.When.CompareTo(right.When),
                        _ => left.Now.CompareTo(right.Now),
                    };
                    return order != 0 ? order : a.CompareTo(b);
                }, stop);
            }
            if (places != null)
            {
                if (descending) Array.Reverse(places);
                return new List<int>(places);
            }
            var listed = new List<int>(count);
            for (int i = 0; i < count; i++) listed.Add(descending ? count - 1 - i : i);
            return listed;
        }

        void ShowRows(List<int> listed = null)
        {
            _listed = listed ?? Sorted(_matching, _sort.Key, _sort.Descending);
            var chosen = new HashSet<string>(List.SelectedItems.Cast<ItemRow>().Select(row => row.Path), StringComparer.OrdinalIgnoreCase);
            var rows = new LazyRows<ItemRow>(_listed.Count, i => new ChangedItem(this, i, _matching[_listed[i]]), row => row.Place);
            List.ItemsSource = rows;
            if (chosen.Count > 0) List.SelectRows(Enumerable.Range(0, rows.Count).Where(i => chosen.Contains(_matching[_listed[i]].Path)).Select(i => rows[i]).ToList());
            _columns.ContentChanged();
            ShowHint();
            ShowSummary();
            UpdateBar();
        }

        void ShowHint()
        {
            bool recent = Recent, none = recent ? _hotItems.Length == 0 : _matching.Count == 0 && Chart.From >= 0;
            if (!none || ActiveFilters.Visibility == Visibility.Visible) Hint.Show(none, Search.ReadQuery().Problem);
            // (where only folders were recorded, a smaller one can have changed)
            else if (!recent && _filesSince != null && (Way == null || GrewWay.IsChecked == true || ShrankWay.IsChecked == true))
                Hint.Say(string.Format(Words.Get(Way == null ? "No folder changed by {0} or more." : GrewWay.IsChecked == true ? "No folder grew by {0} or more." : "No folder shrank by {0} or more."), Format.Limit(1L << 20)));
            else Hint.Say(Words.Get(recent || Way == null ? "No files changed." : "Nothing to show here"));
        }

        void ShowMap()
        {
            if (_tree == null) return;
            bool recent = Recent;
            if (Picked().Count == 0) UpdateBar();
            string title = Words.Get(recent ? "Where files were written" : "What grew and shrank");
            Map.Title = _within?.Path == null ? title : title + ", " + _within.Name;
            if (!Panes.SideShown) return;
            if (recent)
            {
                var tree = _tree;
                int root = _within?.Path == null ? _scope : _within.Node;
                var rows = string.IsNullOrWhiteSpace(Search.Text) && (_within == null || _within.Path != null) ? null : _hotItems;
                long cutoff = tree.RecentCutoff;
                Map.Show(tree, root);
                Map.LightFrom(stop => RecentFiles(tree, root, rows, cutoff, stop));
            }
            else if (_onShow != null) Map.Show(_onShow);
            else if (Chart.From >= 0 && !_filtering.Working) Refilter();   // (it was not on show when the list was made)
        }

        /// <summary>
        /// The scan on screen could not read the folder or something inside it - or, for a folder it does not have at
        /// all, the nearest folder above it that it does have.
        /// </summary>
        static bool Unreadable(FileTree t, Snapshots.Change c)
        {
            if (c.Node >= 0) return UnderDenied(t, c.Node);
            for (string p = FileTree.Above(c.Path); p != null; p = FileTree.Above(p))
            {
                int n = t.FindByPath(p);
                if (n >= 0) return t.Has(n, NodeFlags.Denied);
            }
            return false;
        }

        /// <summary>The folder, or one inside it, could not be read by the scan on screen.</summary>
        static bool UnderDenied(FileTree t, int node)
        {
            if (t.Has(node, NodeFlags.Denied)) return true;
            int checkedCount = 0;
            foreach (int d in t.Descendants(node))
            {
                if (t.Has(d, NodeFlags.Denied)) return true;
                if (++checkedCount > 200000) break;
            }
            return false;
        }
    }
}
