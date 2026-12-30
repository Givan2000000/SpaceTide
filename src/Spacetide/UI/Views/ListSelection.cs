using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What lists of files share: the row under the pointer, the menu for everything a filter found, and for the rows
    /// picked the usual file menu with its keys, as in File Explorer: Del to the Recycle Bin, Shift+Del for good.
    /// </summary>
    static class ListSelection
    {
        internal static void ResultMenu(Button button, Action rename, Action move, Action exportMatches) => ButtonMenu.Toggle(button, () =>
        {
            var menu = new ContextMenu();
            MenuItem Item(string label, Action open)
            {
                var item = new MenuItem { Header = label };
                item.Click += (s, e) => open();
                menu.Items.Add(item);
                return item;
            }
            Item(move == null ? Words.Get("Rename matching folders…") : Words.Get("Rename matching files…"), rename);
            if (move != null) Item(Words.Get("Move matching files…"), move);
            menu.Items.Add(new Separator());
            var export = Item(Words.Get("Export current view to CSV…"), exportMatches);
            export.IsEnabled = AppState.I.Tree?.LiveSession == null;
            ToolTipService.SetShowOnDisabled(export, true);
            export.ToolTip = export.IsEnabled ? Words.Get("All results with the current filters applied.") : Words.Get("Wait for the scan to finish.");
            return menu;
        });

        public static ListViewItem ItemAt(ListView list, RoutedEventArgs e) =>
            e.OriginalSource is DependencyObject hit ? ItemsControl.ContainerFromElement(list, hit) as ListViewItem : null;

        /// <summary>What was double-clicked. Two quick clicks on a check box or a button in a row are two clicks, not one on the row.</summary>
        internal static object DoubleClicked(ListView list, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !(ItemAt(list, e) is ListViewItem row)) return null;
            for (var hit = e.OriginalSource as DependencyObject; hit != null && hit != row;
                 hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit))
                if (hit is ButtonBase) return null;
            return row.Content;
        }

        /// <summary>
        /// One click on a row of a list of folders opens or closes it, as its arrow does.  Not where rows are picked together or dragged,
        /// nor on a button, a check box or the pin in the row; and of a double click only the first, or the folder would close again.
        /// The times and places are those of the hand, not those of the moment the program gets round to them: a click counts also
        /// where the pointer is far away by then, or the list was made anew in between.
        /// </summary>
        /// <param name="follow">Asked with the press: what finds the item when the button is let go, in a list that may be another one
        /// by then; null where it is gone.</param>
        /// <param name="counts">Whether a press on this row is one for it; without it each is.</param>
        /// <returns>To be called when a drag begins: the button is then let go of for the drag, not for a click.</returns>
        internal static Action OnRowClick(ListView list, Action<object> clicked, Func<object, Func<object>> follow = null, Func<ListViewItem, MouseButtonEventArgs, bool> counts = null)
        {
            const int Twice = 300, Quick = 300, Slip = 12;   // (Windows' own time for a double click is longer than between two clicks of a quick hand)
            (Func<object> Item, Rect Row, Point From, int At) pressed = default;
            int last = 0;
            list.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                pressed = default;
                bool twice = e.ClickCount % 2 == 0 && unchecked(e.Timestamp - last) < Twice;
                last = e.Timestamp;
                if (twice || Keyboard.Modifiers != ModifierKeys.None || !(ItemAt(list, e) is ListViewItem row) || counts?.Invoke(row, e) == false) return;
                for (var hit = e.OriginalSource as DependencyObject; hit != null && hit != row; hit = FileDrag.Above(hit))
                    if (hit is ButtonBase) return;
                object item = row.Content;
                pressed = (follow?.Invoke(item) ?? (() => list.Items.Contains(item) ? item : null),
                    row.TransformToAncestor(list).TransformBounds(new Rect(row.RenderSize)), FileDrag.Pointer(list), e.Timestamp);
            }), handledEventsToo: true);
            list.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
            {
                var (find, row, from, at) = pressed;
                pressed = default;
                if (find == null) return;
                bool quick = unchecked(e.Timestamp - at) < Quick;
                var to = FileDrag.Pointer(list);
                bool there = row.Contains(to) || quick && (to - from).Length < Slip;
#if TESTS
                there |= OverForTest;
#endif
                if (!there || find() is not { } item) return;
                if (list is not RangeList && (list.SelectedItems.Count != 1 || list.SelectedItem != item))   // (that one has picked it itself)
                {
                    // (beside the names the mouse picks all rows it is pulled over)
                    if (!quick && list.SelectedItems.Count > 0) return;
                    list.SelectedItems.Clear();
                    list.SelectedItem = item;
                }
                clicked(item);
            }), handledEventsToo: true);
            return () => pressed = default;
        }

#if TESTS
        /// <summary>For the checks, whose clicks have no pointer: it is let go of on the row it was pressed on.</summary>
        internal static bool OverForTest;
#endif

        /// <summary>
        /// The right-click menu of <paramref name="list"/>.  A right-click on a row that is not picked picks it alone
        /// first, as File Explorer does; on no row (the headers, the empty space below), no menu.
        /// </summary>
        internal static void Attach(RangeList list, MainWindow main, Func<FileTree> displayedTree, Func<IList<int>> picked)
        {
            list.FilesDragged = () =>
            {
                var tree = displayedTree();
                if (tree != null && tree == AppState.I.Tree) FileDrag.Start(list, tree, picked());
            };
            list.SetValue(ItemMenu.PickedProperty, new Func<(FileTree, IList<int>)>(() => displayedTree() is { } tree && tree == AppState.I.Tree ? (tree, picked()) : default));
            if (list.ContextMenu == null) list.ContextMenu = new ContextMenu();   // without one, the event does not come
            list.ContextMenuOpening += (s, e) =>
            {
                var t = displayedTree();
                if (t == null || t != AppState.I.Tree || !ToolList.PickRowAt(list, e))
                {
                    e.Handled = true;
                    return;
                }
                var nodes = picked();
                if (nodes.Count == 0)
                {
                    e.Handled = true;
                    return;
                }
                list.ContextMenu = ItemMenu.For(main, t, nodes);
            };
            list.KeyDown += (s, e) =>
            {
                bool remove = e.Key == System.Windows.Input.Key.Delete;
                if (!remove && !ItemMenu.IsKey(e)) return;
                var t = displayedTree();
                if (t == null || t != AppState.I.Tree) return;
                var nodes = picked();
                if (!remove) ItemMenu.OnKey(e, main, t, nodes);
                if (!remove || nodes.Count == 0) return;
                if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift) Actions.DeletePermanently(main, t, nodes);
                else Actions.Recycle(main, t, nodes);
                e.Handled = true;
            };
        }
    }
}
