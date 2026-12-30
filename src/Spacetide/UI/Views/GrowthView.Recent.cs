using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page Disk changes, where files were written recently: known from one scan alone, so it is what a first scan shows.
    public partial class GrowthView
    {
        sealed class WrittenItem : ItemRow
        {
            readonly long _written, _modified;

            internal WrittenItem(GrowthView page, int place, int node) : base(page, place, node, page._tree.GetPath(node), page._tree.IsDir(node))
            {
                (_written, _modified) = (WrittenTo(page._tree, node), page._tree.Modified[node]);
                (Amount, Largest) = (_written, page._largestRecent);
            }

            public string WrittenText => Format.Bytes(_written);
            public string AgeText => Settings.Current.LastChange(_modified);
            internal override Fact[] Facts() => new[] { new Fact(WrittenText, Words.Get("Recently written")), new Fact(AgeText, Words.Get("Last change")) };
        }

        const int DefaultRecentDays = 30;
        readonly Figure _written = new Figure("") { Visibility = Visibility.Collapsed };
        GridColumns _recentColumns;
        HeaderSort _recentSort;
        int[] _recentItems;                        // what the list can show; null: not looked for yet
        int[] _matchingRecent = Array.Empty<int>(); // matches, still largest first
        int[] _hotItems = Array.Empty<int>();       // in the order of the list
        long _largestRecent = 1;
        int _recentDays = new[] { 1, 7, 30, 90 }.Contains(Settings.Current.RecentDays) ? Settings.Current.RecentDays : DefaultRecentDays;

        /// <summary>The list shows what was written recently: chosen, or because there is no second scan to compare with.</summary>
        bool Recent => ShowRecent.IsChecked == true || Chart.Points.Count == 1;

        void MakeRecent()
        {
            foreach (int days in new[] { 1, 7, 30, 90 })
            {
                var choice = new RadioButton { GroupName = "recent", Content = PeriodText(days), IsChecked = days == _recentDays };
                choice.Checked += (s, e) => SetRecentDays(days);
                Periods.Choices.Add(choice);
            }
            IEnumerable<string> Texts(Func<WrittenItem, string> text) => Enumerable.Range(0, RecentList.Items.Count).Select(i => text((WrittenItem)RecentList.Items[i]));
            _recentColumns = new GridColumns(RecentList, "recent-changes")
                .Add(RecentName, "name", min: 130, max: 300, texts: () => Texts(r => r.Name), pad: 22 + 24)
                .Add(RecentBar, "bar", min: 62)
                .Add(WrittenColumn, "size", min: 90, max: 150, texts: () => Texts(r => r.WrittenText), semiBold: true)
                .Add(AgeColumn, "detail", min: 96, max: 212, texts: () => Texts(r => r.AgeText))
                .Add(RecentFolder, "folder", min: 90).Fill(RecentFolder, RecentName).GiveWay(AgeColumn, RecentFolder);
            _recentSort = new HeaderSort(RecentList, (key, descending) => ListRecent())
                .Column(RecentName, "name", descendingFirst: false)
                .Column(RecentBar, "share", descendingFirst: true)
                .Column(WrittenColumn, "written", descendingFirst: true)
                .Column(AgeColumn, "age", descendingFirst: true)
                .Column(RecentFolder, "folder", descendingFirst: false);
            _recentSort.Set("written", true);
            _recentColumns.Choose(_recentSort, WrittenColumn, column => column != RecentBar || !ShareBars.BehindRows);
            AttachMenu(RecentList);
        }

        static string PeriodText(int days) => days == 1 ? Words.Get("Last 24 hours") : string.Format(Words.Get("Last {0} days"), days);

        void Shown_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            ShowKind();
            Refilter();
        }

        /// <summary>One of the two lists, with what belongs to it.</summary>
        void ShowKind()
        {
            bool recent = Recent;
            List.Visibility = Directions.Visibility = Filters.Visibility = recent ? Visibility.Collapsed : Visibility.Visible;
            RecentList.Visibility = Periods.Visibility = _written.Visibility = recent ? Visibility.Visible : Visibility.Collapsed;
            Shown.Visibility = Chart.Points.Count > 1 ? Visibility.Visible : Visibility.Collapsed;   // (with one scan there is nothing else to show)
        }

        void SetRecentDays(int days)
        {
            _recentDays = days;
            Settings.Current.RecentDays = days;
            Settings.Current.Save();
            if (_tree == null) return;
            _tree.ComputeRecent(days);
            _version = _tree.Version;
            AppState.I.NotifyDataChanged();
            FindRecent();
            if (Recent) ShowRecentRows();
        }

        void FindRecent()
        {
            var t = _tree;
            long total = t.Recent[_scope];
            _recentItems = null;
            _matchingRecent = Array.Empty<int>();
            _written.Caption = PeriodText(_recentDays);
            double share = total / (double)Math.Max(1, t.Alloc[_scope]);
            _written.Show(Format.Bytes(total), string.Format(Words.Get("written, {0} of all files"), Format.Percent(share)));
            _written.Picture.Ring(share);
        }

        /// <summary>What was written recently of a file, or in a folder.</summary>
        static long WrittenTo(FileTree t, int node) => t.IsDir(node) ? t.Recent[node] : t.Modified[node] >= t.RecentCutoff ? t.Alloc[node] : 0;

        // With no filter the map covers the whole location, including files below the list's size limit.
        static IEnumerable<int> RecentFiles(FileTree t, int root, int[] rows, long cutoff, CancellationToken stop)
        {
            bool Written(int node) => !t.Has(node, NodeFlags.Directory | NodeFlags.Deleted) && t.Modified[node] >= cutoff;
            if (rows == null && root == t.Root && t.AllReachable)
            {
                for (int node = 0; node < t.Count; node++)
                {
                    if ((node & 16383) == 0) stop.ThrowIfCancellationRequested();
                    if (Written(node)) yield return node;
                }
                yield break;
            }

            // Follow child links for a single location or after a removal. Descendants of a
            // detached folder can still be present in the scan arrays.
            int read = 0;
            foreach (int row in rows ?? new[] { root })
            {
                if ((read++ & 16383) == 0) stop.ThrowIfCancellationRequested();
                if (!t.AllReachable && !t.IsAlive(row)) continue;
                if (!t.IsDir(row))
                {
                    if (Written(row)) yield return row;
                    continue;
                }
                foreach (int node in t.Descendants(row))
                {
                    if ((read++ & 16383) == 0) stop.ThrowIfCancellationRequested();
                    if (Written(node)) yield return node;
                }
            }
        }

        void ShowRecentRows()
        {
            var t = _tree;
            var filter = Search.ReadQuery();
            string query = Search.Text.Trim();
            if (_recentItems == null)
            {
                _recentItems = HotItems(t, _scope);
                _largestRecent = _recentItems.Length > 0 ? Math.Max(1, WrittenTo(t, _recentItems[0])) : 1;
            }
            var all = _recentItems;
            var items = all;
            if (query.Length != 0 || _within != null || filter.Problem != null)
            {
                items = NameSearch.Matching(filter, all.Length, (i, regex) =>
                {
                    int node = all[i];
                    string path = t.GetPath(node);
                    return InLayer(path) && NameSearch.Matches(new NameSearch.Row { Text = path, Size = t.Alloc[node], Modified = t.Modified[node], IsFolder = t.IsDir(node) }, filter, regex);
                }, default);
                for (int i = 0; i < items.Length; i++) items[i] = all[items[i]];
            }
            _matchingRecent = items;
            _onMap = null;
            ListRecent();
            int folders = items.Count(t.IsDir);
            ShowCount(items.Length, folders);
            ActiveFilters.Say(items.Length, all.Length, Search.PatternNotice, ShownOf(all.Length, items == all ? folders : all.Count(t.IsDir)));
            ActiveFilters.Show(ClearFilters, (LayerChip, () => LookInside(null), _within?.Path, null),
                (query.Length == 0 ? null : ActiveFilterBar.Typed(query), () => Search.Text = "", null, null));
            ShowHint();
            ShowSummary();
            UpdateBar();
            ShowMap();
#if TESTS
            if (_chooseFirst && items.Length > 0) RecentList.SelectedIndex = 0;
#endif
        }

        // Sorting changes the order alone. Keep the filter, the map and its selection.
        void ListRecent()
        {
            if (_recentItems == null) return;
            var items = _hotItems = SortRecent(_tree, _matchingRecent, _recentSort.Key, _recentSort.Descending);
            var chosen = new HashSet<int>(RecentList.SelectedItems.Cast<ItemRow>().Select(row => row.Node));
            var rows = new LazyRows<ItemRow>(items.Length, i => new WrittenItem(this, i, items[i]), row => row.Place);
            RecentList.ItemsSource = rows;
            if (chosen.Count > 0) RecentList.SelectRows(Enumerable.Range(0, items.Length).Where(i => chosen.Contains(items[i])).Select(i => rows[i]).ToList());
            _recentColumns.ContentChanged();
        }

        // HotItems is already largest first, and filtering keeps that order. Keep its array
        // intact so clearing a filter or choosing the usual order takes no further sort.
        static int[] SortRecent(FileTree t, int[] items, string key, bool descending)
        {
            if (items.Length < 2) return items;
            if (key is "name" or "folder")
            {
                var keys = new string[items.Length];
                if (key == "name")
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        int node = items[i];
                        // A scan set stores each top folder under its full path.
                        keys[i] = t.IsSet && t.Parent[node] == t.Root ? ScanSet.ShortName(t.GetName(node)) : t.GetName(node);
                    }
                }
                else
                {
                    var folders = new Dictionary<int, string>();
                    for (int i = 0; i < items.Length; i++)
                    {
                        int node = items[i], parent = t.Parent[node];
                        if (t.IsSet && parent == t.Root) keys[i] = FileTree.Above(t.GetPath(node));
                        else if (!folders.TryGetValue(parent, out keys[i])) folders[parent] = keys[i] = FileTree.Above(t.GetPath(node));
                    }
                }
                return ParallelSort.SortBy(items, keys, StringComparer.CurrentCultureIgnoreCase, descending);
            }
            if (key == "age") return ParallelSort.SortBy(items, Array.ConvertAll(items, i => t.Modified[i]), Comparer<long>.Default, descending);
            if (descending) return items;
            var reversed = (int[])items.Clone();
            Array.Reverse(reversed);
            return reversed;
        }

        /// <summary>The files and folders written recently, the largest first: all of them, or, where they are very many, those with
        /// most of it.  A folder where one thing in it accounts for 80% or more is left out, as that is listed itself.</summary>
        internal static int[] HotItems(FileTree t, int scope)
        {
            const int Enough = 5000;
            var found = new List<int>();
            for (long least = Math.Max(1, t.Recent[scope] / 1000); ; least = Math.Max(1, least / 4))
            {
                var more = HotItems(t, scope, least, out bool all);
                found = all ? more : found.Union(more).ToList();
                if (!all || least == 1 || found.Count >= Enough) break;
            }
            var items = found.ToArray();
            ParallelSort.Sort(items, (a, b) =>
            {
                int order = WrittenTo(t, b).CompareTo(WrittenTo(t, a));
                return order != 0 ? order : a.CompareTo(b);
            });
            return items;
        }

        /// <summary>Those with at least so much; <paramref name="all"/> is false when it stopped at some that are more than anyone reads.</summary>
        static List<int> HotItems(FileTree t, int scope, long least, out bool all)
        {
            const int Most = 100_000;
            var result = new List<int>();
            var stack = new Stack<int>();
            stack.Push(scope);
            while ((all = result.Count < Most) && stack.Count > 0)
            {
                int folder = stack.Pop();
                long written = t.Recent[folder], most = 0;
                if (written < least) continue;
                for (int k = 0, start = t.ChildStart[folder]; k < t.ChildCount[folder] && result.Count < Most; k++)
                {
                    int item = t.ChildList[start + k];
                    if (t.Metric == SizeMetric.OnDisk && t.Alloc[item] < least) break;   // (the largest stand first)
                    long part = t.Has(item, NodeFlags.Deleted) ? 0 : WrittenTo(t, item);
                    if (part < least) continue;
                    most = Math.Max(most, part);
                    if (t.IsDir(item)) stack.Push(item);
                    else result.Add(item);
                }
                if (most < written * 0.8 && folder != scope) result.Add(folder);
            }
            return result;
        }
    }
}
