using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // The right-click menus of the list: of what is picked in it, and of the empty space.
    partial class QueueList
    {
        Button _action;
        string _actionIcon;
        string _addCommand;
        IPickedItem[] _offered;   // what the menu was last opened for, all of it in this scan
        WeakReference _offeredIn;

        void InitMenus()
        {
            Files.ContextMenu = new ContextMenu();   // without one, the event does not come
            Files.ContextMenuOpening += (s, e) =>
            {
                Space_ContextMenuOpening(s, e);   // (says so when it was on no row)
                if (e.Handled) return;
                if (ToolList.PickRowAt(Files, e)) Files.ContextMenu = RowMenu();
                else e.Handled = true;
            };
            DropArea.ContextMenuOpening += Space_ContextMenuOpening;
            PathCopy.Keys(Files, SelectedPaths, files: true);
            Files.FilesDragged = () =>
            {
                var there = PickedNumbers().Where(number => !_items.Gone(number)).ToList();
                if (!_locked) FileDrag.Start(Files, there.ConvertAll(_items.Path), there.Count(_items.IsFolder));
            };
            // what the menu deletes leaves the list, also when that ends after the page was left
            Loaded += (s, e) =>
            {
                AppState.I.DataChanged -= DropDeleted;
                AppState.I.DataChanged += DropDeleted;
                DropDeleted();
            };
            Unloaded += (s, e) => AppState.I.DataChanged -= DropDeleted;
        }

        /// <summary>The page's action button, offered first when a row is right-clicked, in the button's own words. It is the
        /// button's own click, so whatever the button asks first is asked here too.</summary>
        internal void OfferAction(Button action, string icon) => (_action, _actionIcon) = (action, icon);

        /// <summary>The menu of a listed item, where it was right-clicked in the page's picture.</summary>
        internal void OpenMenu(string path)
        {
            if (!(MenuAt(path) is ContextMenu menu)) return;
            menu.PlacementTarget = Files;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        /// <summary>The same menu, for a picture that opens it itself; null where the item is not listed or a run is on.</summary>
        internal ContextMenu MenuAt(string path) => _locked || _outcome != null || !Choose(path) ? null : Files.ContextMenu = RowMenu();

        IEnumerable<string> SelectedPaths() => PickedNumbers().Select(_items.Path);

        /// <summary>What the page does with the rows picked, then the menu every file and folder has.</summary>
        ContextMenu RowMenu()
        {
            var main = (MainWindow)Window.GetWindow(this);
            var menu = ItemMenu.ForListed(main, SelectedPaths, Files.PickedCount, _items.IsFolder(PickedNumbers().First()), TakeOff, out bool scanned, _addCommand);
            _offered = scanned ? PickedNumbers().Select(number => _items[number]).ToArray() : null;
            _offeredIn = new WeakReference(AppState.I.Tree);
            if (_action is { IsVisible: true, Content: string words })
            {
                var act = new MenuItem { Header = words, FontWeight = FontWeights.SemiBold, IsEnabled = _action.IsEnabled, Icon = V.Icon(_actionIcon, 14, V.Res("Text2")) };
                act.Click += (s, e) => { if (_action.IsEnabled && _action.IsVisible) _action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, _action)); };
                menu.Items.Insert(0, act);
            }
            return menu;
        }

        void DropDeleted()
        {
            if (_offered == null || AppState.I.Tree is not FileTree tree || _offeredIn.Target != tree) return;
            var gone = _offered.Where(item => tree.FindByPath(item.Path) < 0).ToArray();
            if (gone.Length == 0) return;
            _offered = null;
            _remove(gone);
            Refresh();
        }

        // what can be done with the list as a whole, on the empty space in it
        void Space_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            bool byKey = e.CursorLeft < 0 && e.CursorTop < 0;
            if (byKey ? Files.PickedCount > 0 : e.OriginalSource is DependencyObject hit && ItemsControl.ContainerFromElement(Files, hit) != null) return;
            e.Handled = true;
            if (_locked) return;
            var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = byKey ? PlacementMode.Center : PlacementMode.MousePoint };
            var items = new PageMenu(menu.Items);
            items.Add(Words.Get("Add files or folders…"), () => AddRequested?.Invoke(), "IcPlus", keys: Total == 0 ? "Enter" : null, enabled: _canAdd());
            AddPaste(items);
            items.Line();
            items.Add(Words.Get("Select all"), () => Files.Pick(0, _shown.Length - 1), "IcCheck", keys: "Ctrl+A", enabled: _shown.Length > 0);
            items.Add(Words.Get("Clear list"), () => ClearList_Click(null, null), "IcClose", enabled: Total > 0);
            menu.IsOpen = true;
        }

#if TESTS
        /// <summary>One of the menus as it would open, for a picture (--menu): "row" of the rows picked, or "page" of the page itself.</summary>
        internal void DrawMenu(IPageMenu page)
        {
            string which = Environment.GetCommandLineArgs().SkipWhile(arg => arg != "--menu").Skip(1).FirstOrDefault();
            if (which == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var menu = new ContextMenu();
                if (which == "page") page.FillMenu(new PageMenu(menu.Items));
                else menu = RowMenu();
                CleanupView.DrawMenu(menu, which == "row" ? new Point(260, 190) : new Point(1220, 68));
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
#endif

        void AddPaste(PageMenu menu) => menu.Add(Words.Get("Paste into the list"),
            () => { if (V.ClipboardPaths(typing: false) is string[] paths) PathsGiven?.Invoke(paths); }, "IcCopy", keys: "Ctrl+V", enabled: _canAdd());
    }
}
