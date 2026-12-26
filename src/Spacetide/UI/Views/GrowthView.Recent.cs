using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page Changes, where files were written recently: known from one scan alone, so it is what a first scan shows.
    public partial class GrowthView
    {
        sealed class WrittenFolder : FolderRow
        {
            readonly long _written, _modified;

            internal WrittenFolder(GrowthView page, int place, int node) : base(page, place, node, page._tree.GetPath(node))
            {
                (_written, _modified) = (page._tree.Recent[node], page._tree.Modified[node]);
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
        int[] _hotFolders = Array.Empty<int>();     // in the order of the list
        Dictionary<int, long> _around;              // what was written in the folders around those listed, while the filter leaves some out; else null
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
            IEnumerable<string> Texts(Func<WrittenFolder, string> text) => Enumerable.Range(0, RecentList.Items.Count).Select(i => text((WrittenFolder)RecentList.Items[i]));
            _recentColumns = new GridColumns(RecentList, "recent-changes")
                .Add(RecentName, "name", min: 130, max: 300, texts: () => Texts(r => r.Name), pad: 22 + 24)
                .Add(RecentBar, "bar", min: 62)
                .Add(WrittenColumn, "size", min: 90, max: 150, texts: () => Texts(r => r.WrittenText), semiBold: true)
                .Add(AgeColumn, "detail", min: 96, max: 212, texts: () => Texts(r => r.AgeText))
                .Add(RecentFolder, "folder", min: 90).Fill(RecentFolder, RecentName).GiveWay(AgeColumn, RecentFolder);
            _recentSort = new HeaderSort(RecentList, (key, descending) => ShowRecentRows())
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
            if (!recent) return;
            ShowRecentRows();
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
            _hotFolders = HotFolders(t, _scope, Math.Max(32L << 20, total / 200)).ToArray();
            _largestRecent = _hotFolders.Length > 0 ? Math.Max(1, t.Recent[_hotFolders[0]]) : 1;
            _written.Caption = PeriodText(_recentDays);
            double share = total / (double)Math.Max(1, t.Alloc[_scope]);
            _written.Show(Format.Bytes(total), string.Format(Words.Get("written, {0} of what is there"), Format.Percent(share)));
            _written.Picture.Ring(share);
        }

        /// <summary>Whether the folder is one of those listed, or in one.</summary>
        bool Listed(FileTree tree, int node)
        {
            while (node >= 0 && Array.IndexOf(_hotFolders, node) < 0) node = tree.Parent[node];
            return node >= 0;
        }

        /// <summary>What was written in a folder, as far as it is listed, and the size it is a part of.</summary>
        (long Written, long Of) WrittenIn(FileTree tree, int node) =>
            (_around == null || Listed(tree, node) ? tree.Recent[node] : _around.TryGetValue(node, out long sum) ? sum : 0, tree.MetricOf(node));

        void ShowRecentRows()
        {
            var t = _tree;
            var filter = Search.ReadQuery();
            string query = Search.Text.Trim();
            var all = HotFolders(t, _scope, Math.Max(32L << 20, t.Recent[_scope] / 200));
            var folders = filter.Problem != null ? Array.Empty<int>()
                : all.Where(node => query.Length == 0 && _within == null || t.GetPath(node) is string path && InLayer(path) &&
                    NameSearch.Matches(new NameSearch.Row { Text = path, Size = t.Alloc[node], Modified = t.Modified[node], IsFolder = true }, filter)).ToArray();
            var text = StringComparer.CurrentCultureIgnoreCase;
            Array.Sort(folders, (a, b) => _recentSort.Key switch
            {
                "name" => text.Compare(t.GetName(a), t.GetName(b)),
                "folder" => text.Compare(FileTree.Above(t.GetPath(a)), FileTree.Above(t.GetPath(b))),
                "age" => t.Modified[a].CompareTo(t.Modified[b]),
                _ => t.Recent[a].CompareTo(t.Recent[b]),
            });
            if (_recentSort.Descending) Array.Reverse(folders);
            _hotFolders = folders;
            _around = null;
            if (query.Length > 0)
            {
                var around = new Dictionary<int, long>();
                foreach (int folder in folders)
                    if (!Listed(t, t.Parent[folder]))   // (else it is a part of that one)
                        for (int n = t.Parent[folder]; n >= 0; n = t.Parent[n]) around[n] = (around.TryGetValue(n, out long sum) ? sum : 0) + t.Recent[folder];
                _around = around;
            }
            _onMap = null;
            var chosen = new HashSet<int>(RecentList.SelectedItems.Cast<FolderRow>().Select(row => row.Node));
            var rows = new LazyRows<FolderRow>(folders.Length, i => new WrittenFolder(this, i, folders[i]), row => row.Place);
            RecentList.ItemsSource = rows;
            if (chosen.Count > 0) RecentList.SelectRows(Enumerable.Range(0, folders.Length).Where(i => chosen.Contains(folders[i])).Select(i => rows[i]).ToList());
            _recentColumns.ContentChanged();
            ShowCount(folders.Length, 0);
            ActiveFilters.Say(folders.Length, all.Count, Search.PatternNotice, "{0} of {1} folders shown");
            ActiveFilters.Show(ClearFilters, (LayerChip, () => LookInside(null), _within?.Path, null),
                (query.Length == 0 ? null : ActiveFilterBar.Typed(query), () => Search.Text = "", null, null));
            ShowHint();
            ShowSummary();
            UpdateBar();
            ShowMap();
#if TESTS
            if (_chooseFirst && folders.Length > 0) RecentList.SelectedIndex = 0;
#endif
        }

        /// <summary>Folders with recent data where no single sub folder accounts for 80% or more of it.</summary>
        static List<int> HotFolders(FileTree t, int scope, long min)
        {
            var result = new List<int>();
            var stack = new Stack<int>();
            stack.Push(scope);
            while (stack.Count > 0)
            {
                int v = stack.Pop();
                long r = t.Recent[v];
                if (r < min) continue;
                long maxChild = 0;
                int s = t.ChildStart[v], c = t.ChildCount[v];
                for (int k = 0; k < c; k++)
                {
                    int ch = t.ChildList[s + k];
                    if (!t.IsDir(ch)) continue;
                    if (t.Recent[ch] > maxChild) maxChild = t.Recent[ch];
                    if (t.Recent[ch] >= min) stack.Push(ch);
                }
                if (maxChild < r * 0.8 && v != scope) result.Add(v);
            }
            result.Sort((a, b) => t.Recent[b].CompareTo(t.Recent[a]));
            return result;
        }
    }
}
