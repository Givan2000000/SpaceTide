using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The strip under the page (the selection and the chart path) and what Explore adds to the row
    // under the title.
    public partial class ExploreView
    {
        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Top = Top };

        // ------------------------------------------------------------------ the strip

        /// <summary>What is chosen: the row or rows of the list, else what the charts chose; null for nothing that is a file or folder.</summary>
        IList<int> Chosen(out FileTree tree)
        {
            tree = Searching ? _results.Tree : S.Tree;
            if (tree == null || Searching && (!_results.Current || !_results.PicksReady)) return null;
            if (Searching && _results.List.PickedCount > 1) return _results.PickedNodes();
            if (!Searching && ListCard.Visibility == Visibility.Visible && _rows.Tree == tree && TreeList.SelectedItems.Count > 1) return SelectedNodes(tree);
            if (Searching && _results.List.PickedCount == 0 && !_chartChose) return null;   // (what was chosen before the search)
            int node = Searching ? AppState.I.Selected : S.Selected;
            if (node < 0 || node >= tree.Count || tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata) || tree.IsSet && node == tree.Root) return null;
            return new List<int> { node };
        }

        /// <summary>The strip says what is chosen: its folder, its name, its size and share, and what is in it.</summary>
        void UpdateFullInfo()
        {
            var nodes = Chosen(out var t);
            bool any = nodes != null && nodes.Count > 0;
            if (t == null) { FullInfo.Say(null); return; }
            if (any && nodes.Count > 1)
            {
                FullInfo.ShowSeveral(t, nodes, nodes.Count, nodes.Sum(node => t.MetricOf(node)), S.ExploreRoot);
                return;
            }
            int id = any ? nodes[0] : Searching ? -1 : S.Selected >= 0 ? S.Selected : S.Folder;
            if (Searching && !any && _results.Everything is { } found && S.ExploreRoot >= 0 && S.ExploreRoot < t.Count)
                FullInfo.ShowMatches(t, found, S.ExploreRoot);
            else if (id < 0 || id >= t.Count) FullInfo.Say(null);
            else FullInfo.ShowItem(t, id, S.ExploreRoot, colors: Searching ? null : _rows.Colors);
        }

        // ------------------------------------------------------------------ the page's own menu

        public void FillMenu(PageMenu menu)
        {
            var settings = Settings.Current;
            var main = Owner as MainWindow;
            menu.Add(Words.Get("Folders"), () => SetTreePaneVisible(!settings.ExploreTreeVisible), on: settings.ExploreTreeVisible, tip: Words.Get("The list of folders beside the charts"));
            menu.Add(Words.Get("Charts"), () => SetChartPaneVisible(!settings.ExploreChartVisible), on: settings.ExploreChartVisible, tip: Words.Get("The charts beside the list of folders"));
            if (settings.Pinned.Count > 0) menu.Add(Words.Get("Pinned folders"), () => Pinned.Show(!settings.PinsShown), on: settings.PinsShown);
            menu.Line();
            if (ListCard.Visibility != Visibility.Visible) AddFilterChoices(menu.Sub(Words.Get("Filters"), "IcFilter"));   // (else they have their button)
            if (Searching) _results.AddOrders(menu.Sub(Words.Get("Sort by")));
            menu.Line();
            if (S.Tree != null) AddExportItems(menu.Sub(Words.Get("Export"), "IcDownload").Items);
            menu.Line();
            string folder = FolderPath;
            menu.Add(Words.Get("Move and sort files…"), () => main.SortFolder(folder), "IcFolderOpen", enabled: main != null && folder != null);
        }
    }
}
