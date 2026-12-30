using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The folder tree's columns: the user picks which figures it shows (on disk, size, files, folders, type, installed app and more)
    /// from the Columns button or a right-click on the headers, and drags headers to order them.  Both are remembered.
    /// </summary>
    public partial class ExploreView
    {
        /// <summary>Every column, in the order a column turned on takes its place among the others.</summary>
        static readonly string[] ColumnKeys =
            { "name", "bar", "size", "disk", "logical", "totalPercent", "ofFolder", "files", "folders", "changed", "recent", "type", "app" };

        /// <summary>Names A to Z, then the entries without one.</summary>
        static readonly IComparer<string> NamedFirst = Comparer<string>.Create((x, y) =>
            x.Length == 0 ? (y.Length == 0 ? 0 : 1) : y.Length == 0 ? -1 : StringComparer.CurrentCultureIgnoreCase.Compare(x, y));

        GridViewColumn[] _columnByKey;     // in the order of ColumnKeys

        GridViewColumnCollection TreeColumns => ((GridView)TreeList.View).Columns;

        void SetUpColumns()
        {
            _columnByKey = new[] { NameColumn, BarColumn, SizeColumn, DiskColumn, LogicalColumn, PercentColumn, ParentShareColumn,
                FilesColumn, FoldersColumn, ChangedColumn, RecentColumn, TypeColumn, AppColumn };
            // sized for the largest figure while drives are still being scanned, as the measure is
            Func<IEnumerable<string>> Bytes(Func<TreeRow, string> text) => () => DriveList
                ? new[] { Format.Bytes(long.MaxValue) } : _rows.Rows.Select(text);
            _columns
                .Add(DiskColumn, "disk", max: 240, texts: Bytes(r => r.DiskText))
                .Add(LogicalColumn, "logical", max: 240, texts: Bytes(r => r.LogicalText))
                .Add(FoldersColumn, "folders", max: 110,
                    texts: () => DriveList ? new[] { Format.Count(int.MaxValue) } : _rows.Rows.Select(r => r.FoldersText))
                .Add(TypeColumn, "type", max: 180, texts: () => KindsOpened().Concat(_rows.Rows.Select(r => r.TypeText)))
                // the badge's own padding besides the cell's
                .Add(AppColumn, "app", max: 200, pad: 40, texts: () => _rows.Rows.Select(r => r.AppName));
            _rows.NewKind = () => _columns.Widen(TypeColumn);
            _sort
                .Column(DiskColumn, "disk", descendingFirst: true)
                .Column(LogicalColumn, "logical", descendingFirst: true)
                .Column(FoldersColumn, "folders", descendingFirst: true)
                .Column(TypeColumn, "type", descendingFirst: false)
                .Column(AppColumn, "app", descendingFirst: false);
            // a header dragged to another place
            TreeColumns.CollectionChanged += (s, e) =>
            {
                if (e.Action == NotifyCollectionChangedAction.Move) SaveColumnOrder();
            };
            ApplyColumns();
        }

        IEnumerable<string> KindsOpened()
        {
            for (int kind = 0; kind < (int)FileCategory.Folder; kind++)
                if ((_rows.Kinds >> kind & 1) != 0) yield return TreeRow.KindText((FileCategory)kind);
        }

        static bool ScanningLocations => DriveList && S.Tree.LiveSession != null;   // (how each one's scan goes stands in the bars' column)

        /// <summary>The bars went behind the rows, or into a column of their own.</summary>
        internal void BarsMoved()
        {
            ApplyColumns();
            TreeList.Items.Refresh();
        }

        /// <summary>Leave room for names, even on wide screens. Extra details are opt-in.</summary>
        static IEnumerable<string> UsualColumns()
        {
            yield return "name";
            if (!ShareBars.BehindRows || ScanningLocations) yield return "bar";
            yield return "size";
            // Keep a byte size when the measure itself is a count or percentage.
            if (Settings.Current.ExploreMeasure != TreeMeasure.Bytes) yield return S.Tree?.Metric == SizeMetric.Logical ? "logical" : "disk";
            yield return "ofFolder";
            yield return "files";
            yield return "changed";
        }

        static readonly string[] FirstToGo = { "logical", "disk", "files", "changed", "ofFolder" };

        /// <summary>The user's columns in their order, with the required columns also added to older settings.</summary>
        List<string> ChosenColumns()
        {
            var keys = new List<string>();
            string saved = Settings.Current.ExploreColumns;
            foreach (string key in string.IsNullOrEmpty(saved) ? UsualColumns() : saved.Split(','))
                if (Array.IndexOf(ColumnKeys, key) >= 0 && !keys.Contains(key)) keys.Add(key);
            if (!keys.Contains("name")) keys.Insert(0, "name");
            if (!keys.Contains("size")) InsertInPlace(keys, "size");
            string sort = Settings.Current.ExploreDefaultSort;
            if (!keys.Contains(sort)) InsertInPlace(keys, sort);
            return keys;
        }

        /// <summary>A column turned on goes after the nearest column that comes before it in <see cref="ColumnKeys"/>.</summary>
        static void InsertInPlace(List<string> keys, string key)
        {
            for (int i = Array.IndexOf(ColumnKeys, key) - 1; i >= 0; i--)
            {
                int at = keys.IndexOf(ColumnKeys[i]);
                if (at >= 0) { keys.Insert(at + 1, key); return; }
            }
            keys.Insert(0, key);
        }

        /// <summary>The figure the measure column shows already: on disk or size, as the tree measures it, or the files.</summary>
        static bool TwinOfMeasure(string key) => key == Settings.Current.ExploreMeasure switch
        {
            TreeMeasure.Files => "files",
            TreeMeasure.Percentage => "ofFolder",
            TreeMeasure.Share => "totalPercent",
            _ => S.Tree?.Metric == SizeMetric.Logical ? "logical" : "disk",
        };

        /// <summary>The location has an installed app: otherwise the app column would be empty.</summary>
        static bool LocationHasApps()
        {
            var t = S.Tree;
            if (t == null) return false;
            foreach (var app in S.Apps.All)
                if (app.Node >= 0 && app.Node < t.Count && t.IsAncestorOrSelf(S.ExploreRoot, app.Node)) return true;
            return false;
        }

        /// <summary>Puts the chosen columns in the list, in their order; a twin of the measure, or the app column where
        /// there are no apps, stays out until it has something of its own to show.</summary>
        void ApplyColumns(bool refit = false)
        {
            if (_columnByKey == null) return;
            var want = new List<GridViewColumn>();
            foreach (string key in ChosenColumns())
                if (!TwinOfMeasure(key) && (key != "app" || LocationHasApps())) want.Add(_columnByKey[Array.IndexOf(ColumnKeys, key)]);
            // the usual columns make room for the names in a narrow list; those the user chose stay, and the list scrolls sideways
            var yields = string.IsNullOrEmpty(Settings.Current.ExploreColumns)
                ? FirstToGo.Where(key => key != Settings.Current.ExploreDefaultSort).Select(key => _columnByKey[Array.IndexOf(ColumnKeys, key)]) : Enumerable.Empty<GridViewColumn>();
            _columns.Show(want, yields, refit);
        }

        void SaveColumns(List<string> keys)
        {
            Settings.Current.ExploreColumns = string.Join(",", keys);
            Settings.Current.Save();
            ApplyColumns();
        }

        void SaveColumnOrder()
        {
            var order = new List<string>();
            foreach (var column in TreeColumns) order.Add(ColumnKeys[Array.IndexOf(_columnByKey, column)]);
            // the chosen columns out of the list for now keep their place after the one they followed
            var before = ChosenColumns();
            for (int i = 0; i < before.Count; i++)
                if (!order.Contains(before[i])) order.Insert(i == 0 ? 0 : order.IndexOf(before[i - 1]) + 1, before[i]);
            // after the header has settled in its new place
            Dispatcher.BeginInvoke(new Action(() => SaveColumns(order)));
        }

        internal void ToggleColumn(string key)
        {
            if (key == "name" || key == "size" || key == Settings.Current.ExploreDefaultSort) return;
            var keys = ChosenColumns();
            if (!keys.Remove(key)) InsertInPlace(keys, key);
            else if (_sort.IsSortedBy(_columnByKey[Array.IndexOf(ColumnKeys, key)]))
            {
                ResetTreeSort();
                RebuildTree();
            }
            SaveColumns(keys);
        }

        /// <summary>The columns as they came, at their own widths.</summary>
        internal void ResetColumns()
        {
            _columns.ForgetWidths();
            Settings.Current.ExploreColumns = "";
            Settings.Current.Save();
            ApplyColumns(refit: true);
        }

        string ColumnTitle(string key) => HeaderSort.Title(_columnByKey[Array.IndexOf(ColumnKeys, key)]);

        /// <summary>A tick for each column; the menu stays open, so several can be changed in one go.</summary>
        internal void AddColumnChoices(ItemCollection items)
        {
            var chosen = ChosenColumns();
            for (int i = 1; i < ColumnKeys.Length; i++)
            {
                string key = ColumnKeys[i];
                if (TwinOfMeasure(key)) continue;   // named once, as the measure
                var item = new MenuItem { Header = ColumnTitle(key), IsCheckable = true, IsChecked = chosen.Contains(key), StaysOpenOnClick = true };
                if (key == "size")
                {
                    item.IsEnabled = false;
                    item.Header = string.Format(Words.Get("{0} (what the tree measures)"), ColumnTitle(key));
                    item.ToolTip = Words.Get("Always shown. Choose what the tree measures with the button above it.");
                    ToolTipService.SetShowOnDisabled(item, true);
                }
                else if (key == Settings.Current.ExploreDefaultSort)
                {
                    item.IsEnabled = false;
                    item.ToolTip = Words.Get("Always shown, as the default sorting for Disk usage. You can change it in Settings.");
                    ToolTipService.SetShowOnDisabled(item, true);
                }
                else if (key == "app" && !LocationHasApps())
                {
                    (item.IsEnabled, item.IsChecked) = (false, false);   // (a tick would say that it is in the list)
                    item.ToolTip = Words.Get("Shown where this location has installed apps.");
                    ToolTipService.SetShowOnDisabled(item, true);
                }
                else item.Click += (s, e) => ToggleColumn(key);
                items.Add(item);
            }
            items.Add(new Separator());
            _sort.AddChoices(new PageMenu(items).Sub(Words.Get("Sort by")), TreeColumns);
            Choice(items, Words.Get("Reset columns"), ResetColumns).ToolTip = Words.Get("Show the usual columns at their usual widths");
        }

        internal ContextMenu ColumnsMenu()
        {
            var menu = new ContextMenu();
            AddColumnChoices(menu.Items);
            return menu;
        }

        /// <summary>A right-click on a header (or beside the last one): the columns, not a row's actions.</summary>
        void Header_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var menu = ColumnsMenu();
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }
}
