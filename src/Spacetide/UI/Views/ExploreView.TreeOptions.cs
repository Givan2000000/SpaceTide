using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        int _depthRequest;
        bool _buildingDepth;
#if TESTS
        internal int CreatedRows => _rows.Rows.CreatedCount;
#endif

        internal void RefreshFolderNames()
        {
            // Keep the virtual tree and its selection. Only realized folders can have a name binding.
            foreach (var row in _rows.Rows.Realized)
                if (row.CanOpen) row.RefreshWeight();
        }

        void SyncMeasure()
        {
            var mode = Settings.Current.ExploreMeasure;
            (mode == TreeMeasure.Files ? MetricFiles : mode == TreeMeasure.Percentage ? MetricPercent : mode == TreeMeasure.Share ? MetricShare :
                S.Tree?.Metric == SizeMetric.Logical ? MetricSize : MetricDisk).IsChecked = true;
            _rows.Order = SortOrder(_sort?.Key ?? "size", _sort?.Descending ?? true);
        }

        static void MenuHeading(ItemCollection items, string title)
        {
            var heading = new MenuItem { Header = title };
            heading.SetResourceReference(StyleProperty, "MenuHeading");
            items.Add(heading);
        }

        static MenuItem Choice(ItemCollection items, string text, Action action, bool? selected = null)
        {
            var item = new MenuItem { Header = text, IsCheckable = selected.HasValue, IsChecked = selected == true };
            item.Click += (s, e) => action();
            items.Add(item);
            return item;
        }

        static void ToggleMenu(ButtonBase button, Func<ContextMenu> build) => ButtonMenu.Toggle(button, build);

        bool CancelDepth()
        {
            if (_buildingDepth) _rows.CancelDepth();
            return _buildingDepth;
        }

        ContextMenu DepthMenu()
        {
            var menu = new ContextMenu();
            Choice(menu.Items, Words.Get("Collapse all"), () => _ = ChangeDepth(0));
            for (int i = 1; i <= 5; i++)
            {
                int depth = i;
                Choice(menu.Items, i == 1 ? Words.Get("1 level") : string.Format(Words.Get("{0} levels"), i), () => _ = ChangeDepth(depth));
            }
            Choice(menu.Items, Words.Get("All levels"), () => _ = ChangeDepth(int.MaxValue));
            return menu;
        }

        internal async Task ChangeDepth(int? levels, bool restoreLive = false)
        {
            _openWhenReady = null;
            int request = ++_depthRequest;
            _buildingDepth = true;
            using var activity = Loading.Begin(this, Words.Get("Updating folder tree"));
            DepthButton.Content = Words.Get("Cancel");
            OneLine.SetDrop(DepthButton, 0);   // (also where its choices came from the Options)
            FolderHead.InvalidateMeasure();
            DepthButton.ToolTip = Words.Get("Cancel tree expansion");
            try
            {
                if (!await _rows.SetDepth(levels, n => DepthButton.ToolTip = string.Format(Words.Get("{0} entries listed. Click to cancel."), n.ToString("N0")),
                    () => TreeList.SelectedItem = null, restoreLive)) return;
                if (Amount != null) RedrawCharts();   // (the list knows only now what the shares are of)
                SelectVisibleAncestor(clearHiddenSelection: levels.HasValue && !restoreLive && _kind == ChartKind.Treemap);
                _columns.ContentChanged();
                if (levels.HasValue && !restoreLive && TreeList.Items.Count > 0) TreeList.ScrollIntoView(TreeList.SelectedItem ?? TreeList.Items[0]);
            }
            finally
            {
                if (request == _depthRequest)
                {
                    _buildingDepth = false;
                    DepthButton.Content = Words.Get("Expand");
                    OneLine.SetDrop(DepthButton, 4);
                    FolderHead.InvalidateMeasure();
                    DepthButton.ToolTip = Words.Get("Expand the folder tree to a depth, or collapse all folders");
                }
            }
        }

        void SelectVisibleAncestor(bool clearHiddenSelection = false)
        {
            var tree = S.Tree;
            if (tree == null) return;
            int node = S.Selected;
            var row = _rows.Find(node);
            if (row == null && clearHiddenSelection)
            {
                S.Select(-1);
                return;
            }
            while (row == null && node >= 0)
            {
                node = tree.Parent[node];
                row = _rows.Find(node);
            }
            if (row == null) return;
            _suppress = true;
            TreeList.SelectedItem = row;
            _suppress = false;
            if (S.Selected != node)
            {
                S.Select(node);
                KeepOnChart(tree, node);
            }
        }

        void RebuildTree(int choose = -1)
        {
            if (_rows.Bulk) { _ = ChangeDepth(null); return; }
            _rows.CancelDepth();
            _rows.Rebuild();
            _columns.ContentChanged();
            RevealAndSelect(choose >= 0 ? choose : S.Selected);
            if (TreeList.SelectedItem == null) SelectVisibleAncestor();
        }

        internal void SetHideEmptyFolders(bool hide)
        {
            if (Settings.Current.HideEmptyFolders == hide) return;
            Settings.Current.HideEmptyFolders = hide;
            Settings.Current.Save();
            RebuildTree();
        }

        internal void SetTreeDetails(bool? free = null, bool? unaccounted = null, bool? links = null)
        {
            var s = Settings.Current;
            s.TreeFreeSpace = free ?? s.TreeFreeSpace;
            s.TreeUnaccounted = unaccounted ?? s.TreeUnaccounted;
            s.TreeHardLinks = links ?? s.TreeHardLinks;
            s.Save();
            RebuildTree();
            if (Amount != null) RedrawCharts();   // (of the whole drive now, or of its files alone)
        }
    }
}
