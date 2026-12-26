using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page Changes, what changed between the two scans that are compared: the list, its filters and the map.
    public partial class GrowthView
    {
        /// <summary>One folder of a list.  The texts are made as they are shown.</summary>
        abstract class FolderRow : FixedRow
        {
            /// <summary>How far the bar of the first folder goes, of the row's width: what stands after the sizes is on clean ground.</summary>
            const double Reach = 0.4;

            readonly GrowthView _page;
            readonly FileTree _tree;
            protected long Amount, Largest;

            protected FolderRow(GrowthView page, int place, int node, string path)
            {
                (_page, _tree, Place, Node, Path) = (page, page._tree, place, node, path);
            }

            FileCategory Kind => Node < 0 ? FileCategory.Folder : FolderKinds.Of(_tree, Node);
            internal int Place { get; }
            internal int Node { get; }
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
            public ItemSymbol Icon => Node < 0 ? ItemSymbol.ForPath(Path, folder: true) : ItemSymbol.For(_tree, Node, Name);
            public double Proportion => Amount / (double)Math.Max(1, Largest);
            public double BarShare => Proportion * Reach;
            public double BarWithin => 0;
            public virtual Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, Kind) : null;
            public virtual Brush ColumnInk => ShareBars.Fill(0, Kind);
            internal abstract Fact[] Facts();
        }

        sealed class ChangedFolder : FolderRow
        {
            readonly Snapshots.Change _change;
            readonly string _since;

            internal ChangedFolder(GrowthView page, int place, Snapshots.Change change) : base(page, place, change.Node, change.Path)
            {
                _change = change;
                _since = page._compared.From;
                (Amount, Largest) = (Math.Abs(change.Delta), page._largestChange);
            }

            public string ChangeText => Format.SignedBytes(_change.Delta);
            public string ChangeInk => _change.Delta > 0 ? "DangerText" : "Success";
            // (the bar is how much it changed, so its color says which way, as on the map)
            string Way => _change.Delta > 0 ? "DangerBrush" : "Success";
            public override Brush BarInk => ShareBars.BehindRows ? ShareBars.Tint(Way) : null;
            public override Brush ColumnInk => Theme.Live(Way);
            public string BeforeText => _change.IsNew ? Words.Get("new") : Format.Bytes(_change.Then);
            public string AfterText => _change.IsGone ? Words.Get("gone") : Format.Bytes(_change.Now);

            internal override Fact[] Facts() => _change.Delta == 0 ? new[] { new Fact(AfterText, Words.Get("No size change")) } : new[]
            {
                new Fact(ChangeText, _change.IsNew ? string.Format(Words.Get("new since {0}"), _since) : Words.Get("Change")),
                _change.IsNew ? null : new Fact(BeforeText, Words.Get("Before")), new Fact(AfterText, Words.Get("After")),
            };
        }

        /// <summary>The smallest change a comparison is made of: no smaller folder is recorded.</summary>
        const long Smallest = 1L << 20;

        /// <summary>What the list starts with: every change of a folder or a small drive, and on a large one those worth a look.</summary>
        static long UsualLeast(long size) => size < 32L << 30 ? Smallest : 10L << 20;

        GridColumns _columns;
        HeaderSort _sort;
        List<Snapshots.Change> _changes = new List<Snapshots.Change>(), _matching = new List<Snapshots.Change>();   // the largest first
        Dictionary<int, (long Then, long Now)> _byNode = new Dictionary<int, (long, long)>();   // both sizes of every folder of the scan on screen that changed, for the map
        Dictionary<int, long> _lit;   // the change of those listed and of the folders around them, while some are left out; else null
        List<int> _listed = new List<int>();     // the places in _matching, in the order of the list
        (string From, string To, long Change, string Whole) _compared;
        long _least = 10L << 20, _usualLeast = 10L << 20, _largestChange = 1, _grew, _shrank;
        readonly LastAsked _filtering = new LastAsked();
        int _compareToken;
        bool _settingFilters, _ownLeast;   // the smallest change listed was chosen by hand

        void MakeLists()
        {
            foreach (long least in new[] { Smallest, 10L << 20, 100L << 20, 1L << 30 })
            {
                var choice = new RadioButton { GroupName = "growth-min", Content = OrMore(least), Tag = least, IsChecked = least == _least };
                choice.Checked += (s, e) =>
                {
                    _least = (long)choice.Tag;
                    _ownLeast = _least != _usualLeast;
                    Refilter();
                };
                Least.Choices.Add(choice);
            }
            IEnumerable<string> Texts(ListView list, Func<FolderRow, string> text) => Enumerable.Range(0, Math.Min(120, list.Items.Count)).Select(i => text((FolderRow)list.Items[i]));
            IEnumerable<string> Changed(Func<ChangedFolder, string> text) => Texts(List, row => text((ChangedFolder)row));
            _columns = new GridColumns(List, "changes")
                .Add(NameColumn, "name", min: 130, max: 300, texts: () => Texts(List, r => r.Name), pad: 22 + 24)
                .Add(BarColumn, "bar", min: 62)
                .Add(ChangeColumn, "size", min: 82, max: 130, texts: () => Changed(r => r.ChangeText), semiBold: true)
                .Add(BeforeColumn, "before", min: 74, max: 130, texts: () => Changed(r => r.BeforeText))
                .Add(AfterColumn, "after", min: 74, max: 130, texts: () => Changed(r => r.AfterText))
                .Add(FolderColumn, "folder", min: 90).Fill(FolderColumn, NameColumn).GiveWay(BeforeColumn, FolderColumn);
            _sort = new HeaderSort(List, (key, descending) => ShowRows())
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(BarColumn, "share", descendingFirst: true)
                .Column(ChangeColumn, "change", descendingFirst: true)
                .Column(BeforeColumn, "before", descendingFirst: true)
                .Column(AfterColumn, "after", descendingFirst: true)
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
            _byNode = new Dictionary<int, (long, long)>();
            _lit = null;
            _onMap = null;
            _grew = _shrank = 0;
            List.ItemsSource = null;
            Note.Show(null);
            ShowCount(0, 0);
            Hint.Visibility = Visibility.Collapsed;
        }

        void StopComparing() => ++_compareToken;

        async void Compare()
        {
            var t = _tree;
            if (t == null) return;
            int scope = _scope;
            var missingParts = scope == t.Root ? t.MissingParts : Array.Empty<string>();
            int from = Chart.From, to = Chart.To;
            if (from < 0 || from >= _snaps.Count) return;
            var fromInfo = _snaps[from];
            var toInfo = to >= 0 && to < _snaps.Count ? _snaps[to] : null;   // null = the scan on screen
            using var loading = Loading.Begin(this, Words.Get("Comparing saved scans"));
            ClearChanges();
            if (!Recent) (Summary.Text, ShortSummary.Text) = (Words.Get("Comparing…"), "");
            int token = _compareToken;
            List<Snapshots.Change> changes = null;
            var all = new Dictionary<int, (long, long)>();
            Snapshots.Info then = null, later = null;
            long thenAlloc = 0;
            int unreadable = 0;
            var ignored = IgnoredPaths.Current;
            void Keep(string path, int node, long before, long after)
            {
                if (node < 0) node = t.FindByPath(path);   // between two earlier scans: the folder in this one
                if (node >= 0) all[node] = (before, after);
            }
            try
            {
                await Task.Run(() =>
                {
                    if (toInfo == null)
                    {
                        // (a folder of the set that was not there this time is not gone: it is left out)
                        changes = Snapshots.Compare(t.FullIndex, scope, fromInfo.File, missingParts, Smallest, out then, out thenAlloc, Keep, ignored);
                        // Folders this scan could not read (a standard scan without administrator rights) are not gone:
                        // leave them out of the list rather than report them as deleted, and say why the total may be off.
                        if (t.DeniedCount > 0) unreadable = changes.RemoveAll(c => c.Delta < 0 && Unreadable(t, c));
                    }
                    else
                    {
                        changes = Snapshots.CompareSaved(fromInfo.File, toInfo.File, Smallest, out then, out later, Keep, ignored);
                        thenAlloc = then.TotalAlloc;
                    }
                    foreach (var c in changes)
                        if (c.Node < 0) c.Node = t.FindByPath(c.Path);
                    FolderKinds.Of(t, scope);
                });
            }
            catch (Exception ex)
            {
                if (token != _compareToken) return;
                Summary.Text = "";
                Note.Show(string.Format(Words.Get("Could not read that scan: {0}"), ex.Message));
                return;
            }
            if (token != _compareToken || t != _tree) return;   // another scan was picked meanwhile
            long laterAlloc = later?.TotalAlloc ?? t.FullIndex.Alloc[scope];
            // the drive or folder itself: its change is the sentence over the list, not a row of it
            string top = Snapshots.KeyOf(t, scope);
            changes.RemoveAll(c => string.Equals(c.Path, top, StringComparison.OrdinalIgnoreCase));
            _changes = changes;
            _byNode = all;
            FitLeast(laterAlloc);
            SayCompared(fromInfo.Taken, toInfo?.Taken, laterAlloc - thenAlloc);
            string note = toInfo == null && missingParts.Length > 0
                ? string.Format(missingParts.Length == 1 ? Words.Get("{0} was not there for this scan and is left out.") : Words.Get("{0} were not there for this scan and are left out."),
                    string.Join(", ", missingParts)) : "";
            if (unreadable > 0) note += (note.Length > 0 ? " " : "") +
                ToolList.Say(unreadable, "1 folder that looks smaller could not be read by this scan (Fast scan, as administrator, reads it) and is left out.",
                    "{0} folders that look smaller could not be read by this scan (Fast scan, as administrator, reads them) and are left out.");
            Note.Show(note);
            AfterColumn.Header = toInfo == null ? Words.Get("On disk") : Words.Get("After");
            _sort.UpdateHeaders();
            Refilter();
#if TESTS
            if (_chooseFirst && List.Items.Count > 0) List.SelectedIndex = 0;
#endif
        }

        internal void ExclusionsChanged()
        {
            Refilter();
            Compare();
        }

        /// <summary>The smallest change listed goes by the size of what was scanned, until another one is chosen.</summary>
        void FitLeast(long size)
        {
            _usualLeast = UsualLeast(size);
            if (_ownLeast) return;
            _settingFilters = true;
            LeastChoice(_usualLeast).IsChecked = true;
            _settingFilters = false;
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
                ? change == 0 ? string.Format(Words.Get("{0} has the same size as on {1}"), name, from) : string.Format(Words.Get(change > 0 ? "{0} grew {1} since {2}" : "{0} shrank {1} since {2}"), name, size, from)
                : string.Format(Words.Get(change > 0 ? "{0} grew {1} from {2} to {3}" : change < 0 ? "{0} shrank {1} from {2} to {3}" : "{0} had the same size on {2} and {3}"), name, size, from, to);
            ShortSummary.Text = change == 0 ? Words.Get("No size change") : string.Format(Words.Get(change > 0 ? "Grew {0}" : "Shrank {0}"), size);
            ShortSummary.ToolTip = Summary.ToolTip = Summary.Text + "\n" + whole;
        }

        // ------------------------------------------------------------------ the filters

        void Filter_Changed(object sender, EventArgs e)
        {
            if (!_ready || _settingFilters) return;
            Refilter();
        }

        /// <summary>Which of the tabs is open: what grew (1), what shrank (-1) or both.</summary>
        int Way => GrewWay.IsChecked == true ? 1 : ShrankWay.IsChecked == true ? -1 : 0;

        /// <summary>The comparison through the current filters, largest change first.</summary>
        internal void Refilter()
        {
            if (_settingFilters || _tree == null) return;
            _filtering.Drop();
            if (Recent) { ShowRecentRows(); return; }
            string query = Search.Text.Trim();
            int way = Way;
            var filter = Search.ReadQuery();
            var (tree, changes, least, rules, key, descending) = (_tree, _changes, _least, IgnoredPaths.Current, _sort.Key, _sort.Descending);
            bool InTab(Snapshots.Change c) => way == 0 || way > 0 == c.Delta > 0;
            // (a path is put together from its folders for the filter: ten times the work of a name)
            _filtering.Ask(changes.Count * 10L, stop =>
            {
                var found = new Found();
                var asked = filter.Problem != null ? Array.Empty<int>() : NameSearch.Matching(filter, changes.Count, (i, regex) => changes[i] is var c && InTab(c) && !rules.Hides(c.Path) && InLayer(c.Path) &&
                    NameSearch.Matches(new NameSearch.Row { Text = c.Path, Size = c.Now, Modified = c.Node >= 0 ? tree.Modified[c.Node] : 0, IsFolder = true }, filter, regex), stop);
                foreach (int i in asked)
                    if (Math.Abs(changes[i].Delta) >= least) found.Matching.Add(changes[i]);
                found.Smaller = asked.Length - found.Matching.Count;
                AddUp(found, tree, _scope, way, some: found.Matching.Count < changes.Count);
                found.Listed = Sorted(found.Matching, key, descending);
                return found;
            }, found => Show(found, filter, query, way));
        }

        /// <summary>What the filters let through, and what it comes to.</summary>
        sealed class Found
        {
            internal readonly List<Snapshots.Change> Matching = new List<Snapshots.Change>();   // the largest first
            internal List<int> Listed;
            internal int Smaller;
            internal Dictionary<int, long> Lit;
            internal long Grew, Shrank;
        }

        /// <summary>Says under the list how many folders it holds, and offers those whose change is too small for it.</summary>
        void ShowCount(int listed, int smaller)
        {
            Counted.Text = listed == 0 ? "" : ToolList.Count(listed, "folder", "folders");
            ShowSmaller.Visibility = smaller == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (smaller == 0) return;
            ShowSmaller.Content = ToolList.Say(smaller, "Show 1 smaller change", "Show {0} smaller changes");
            ShowSmaller.ToolTip = smaller == 1 ? string.Format(Words.Get("1 folder changed by less than {0} and is not listed."), Format.Limit(_least))
                : string.Format(Words.Get("{0} folders changed by less than {1} and are not listed."), smaller.ToString("N0"), Format.Limit(_least));
        }

        void ShowSmaller_Click(object sender, RoutedEventArgs e) => LeastChoice(Smallest).IsChecked = true;

        void Show(Found found, NameSearch.Query filter, string query, int way)
        {
            _onMap = null;
            (_matching, _lit, _grew, _shrank) = (found.Matching, found.Lit, found.Grew, found.Shrank);
            int smaller = _least == _usualLeast ? found.Smaller : 0;   // (a limit chosen by hand is a filter, and says so)
            ShowCount(_matching.Count, smaller);
            _largestChange = _matching.Count > 0 ? Math.Abs(_matching[0].Delta) : 1;
            bool larger = _least != _usualLeast && _least != Smallest;
            Filters.On = larger ? 1 : 0;
            int all = way == 0 ? _changes.Count : _changes.Count(c => way > 0 == c.Delta > 0);   // (of the open tab)
            ActiveFilters.Say(_matching.Count, all, Search.PatternNotice, "{0} of {1} folders shown");
            ActiveFilters.Show(ClearFilters,
                (larger ? OrMore(_least) : null, () => LeastChoice(_usualLeast).IsChecked = true, null, Least),
                (LayerChip, () => LookInside(null), _within?.Path, null),
                (query.Length == 0 ? null : ActiveFilterBar.Typed(query), () => Search.Text = "", null, null));
            ShowRows(found.Listed);
            ShowMap();
        }

        /// <summary>
        /// What the folders listed grew and shrank by.  One inside another of the list is a part of that one's change: it counts by
        /// itself, and the other with what is left, so a folder that shrank in one that grew is counted as the map shows it.
        /// While some changes are left out, the map shows only those listed, and what they come to in the folders around them.
        /// </summary>
        /// <param name="way">Only what grew (1) or shrank (-1) is listed; 0 for both.</param>
        /// <param name="some">Some changes are left out.</param>
        static void AddUp(Found found, FileTree tree, int scope, int way, bool some)
        {
            var (matching, lit) = (found.Matching, found.Lit = some ? new Dictionary<int, long>() : null);
            var here = new Dictionary<int, int>();
            var gone = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < matching.Count; i++)
                if (matching[i].Node >= 0) here[matching[i].Node] = i;
                else gone[matching[i].Path] = i;
            var own = matching.ConvertAll(c => c.Delta);
            foreach (var c in matching)
            {
                int node = c.Node;
                if (node >= 0)
                {
                    if (lit != null) lit[node] = c.Delta;
                    node = tree.Parent[node];
                }
                else
                {
                    string path = FileTree.Above(c.Path);
                    for (; path != null && (node = tree.FindByPath(path)) < 0; path = FileTree.Above(path))
                        if (gone.TryGetValue(path, out int around))
                        {
                            own[around] -= c.Delta;
                            break;
                        }
                }
                for (; node >= 0; node = node == scope ? -1 : tree.Parent[node])
                {
                    if (here.TryGetValue(node, out int around))
                    {
                        own[around] -= c.Delta;
                        break;
                    }
                    if (lit != null && node != scope) lit[node] = (lit.TryGetValue(node, out long sum) ? sum : 0) + c.Delta;
                }
            }
            found.Grew = way < 0 ? 0 : own.Where(change => change > 0).Sum();
            found.Shrank = way > 0 ? 0 : -own.Where(change => change < 0).Sum();
        }

        /// <summary>What a folder came to between the two scans, as far as it is listed, and the size it is a part of.</summary>
        (long Change, long Of) ChangeOf(int node)
        {
            var (then, now) = SizesOf(node);
            return (now - then, Math.Max(now, then));
        }

        (long Then, long Now) SizesOf(int node)
        {
            bool known = _byNode.TryGetValue(node, out var size);
            long now = known ? size.Now : _tree.FullIndex.Alloc[node], change = known ? size.Now - size.Then : 0;
            if (_lit != null) _lit.TryGetValue(node, out change);
            return (Math.Max(0, now - change), now);
        }

        /// <summary>The folder of a path in the scan on screen, or the nearest one above it that is still there.</summary>
        int NodeAround(string path)
        {
            for (; path != null; path = FileTree.Above(path))
                if (_tree.FindByPath(path) is int node && node >= 0) return node;
            return -1;
        }

        static string OrMore(long least) => string.Format(Words.Get("{0} or more"), Format.Limit(least));

        ToggleButton LeastChoice(long least) => Least.Choices.First(choice => (long)choice.Tag == least);

        void ClearFilters()
        {
            _settingFilters = true;
            LeastChoice(_usualLeast).IsChecked = true;
            Search.Text = "";
            _settingFilters = false;
            LookInside(null);
        }

        // ------------------------------------------------------------------ the list and the map

        static List<int> Sorted(List<Snapshots.Change> matching, string key, bool descending)
        {
            var listed = Enumerable.Range(0, matching.Count).ToList();
            if (key != "change" && key != "share")
            {
                var places = listed.ToArray();
                ParallelSort.Sort(places, Order(matching, key));
                listed = places.ToList();
                if (descending) listed.Reverse();
            }
            else if (!descending) listed.Reverse();
            return listed;
        }

        void ShowRows(List<int> listed = null)
        {
            _listed = listed ?? Sorted(_matching, _sort.Key, _sort.Descending);
            var chosen = new HashSet<string>(List.SelectedItems.Cast<FolderRow>().Select(row => row.Path), StringComparer.OrdinalIgnoreCase);
            var rows = new LazyRows<FolderRow>(_listed.Count, i => new ChangedFolder(this, i, _matching[_listed[i]]), row => row.Place);
            List.ItemsSource = rows;
            if (chosen.Count > 0) List.SelectRows(Enumerable.Range(0, rows.Count).Where(i => chosen.Contains(_matching[_listed[i]].Path)).Select(i => rows[i]).ToList());
            _columns.ContentChanged();
            ShowHint();
            ShowSummary();
            UpdateBar();
        }

        static Comparison<int> Order(List<Snapshots.Change> matching, string key)
        {
            var text = StringComparer.CurrentCultureIgnoreCase;
            Comparison<Snapshots.Change> by = key switch
            {
                "name" => (a, b) => text.Compare(ScanSet.ShortName(a.Path), ScanSet.ShortName(b.Path)),
                "folder" => (a, b) => text.Compare(FileTree.Above(a.Path), FileTree.Above(b.Path)),
                "before" => (a, b) => a.Then.CompareTo(b.Then),
                _ => (a, b) => a.Now.CompareTo(b.Now),
            };
            return (a, b) =>
            {
                int order = by(matching[a], matching[b]);
                return order != 0 ? order : a.CompareTo(b);
            };
        }

        void ShowHint()
        {
            bool recent = Recent, none = recent ? _hotFolders.Length == 0 : _matching.Count == 0 && Chart.From >= 0;
            if (!none || ActiveFilters.Visibility == Visibility.Visible) Hint.Show(none, Search.ReadQuery().Problem);
            else Hint.Say(recent ? Words.Get("Nothing significant was written in this period.")
                : string.Format(Words.Get(Way > 0 ? "No folder grew by {0} or more." : Way < 0 ? "No folder shrank by {0} or more." : "No folder changed by {0} or more."), Format.Limit(_changes.Count == 0 ? Smallest : _least)));
        }

        void ShowMap()
        {
            if (_tree == null) return;
            bool recent = Recent;
            if (Picked().Count == 0) UpdateBar();
            string title = Words.Get(recent ? "Where files were written" : "What grew and shrank");
            MapTitle.Text = _within?.Path == null ? title : title + ", " + _within.Name;
            if (!Panes.SideShown) return;
            MapKey.Say(Words.Get(recent ? "Each box is a folder. The fuller it is, the more of it was written recently." : "Each box is a folder. The fuller it is, the more of it is new or gone."), 2);
            if (recent) MapKey.Add(Theme.Live("Water"), Words.Get("Recently written"), 0);
            else
            {
                if (_grew > 0) MapKey.Add(Theme.Live("DangerBrush"), string.Format(Words.Get("Grew {0}"), Format.Bytes(_grew)), 0);
                if (_shrank > 0) MapKey.Add(Theme.Live("Success"), string.Format(Words.Get("Shrank {0}"), Format.Bytes(_shrank)), 0, outline: true);
            }
            var tree = _tree;
            int root = _within?.Path == null ? _scope : _within.Node;
            Map.Show(tree, root, recent ? node => WrittenIn(tree, node) : (Func<int, (long, long)>)ChangeOf, recent);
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
