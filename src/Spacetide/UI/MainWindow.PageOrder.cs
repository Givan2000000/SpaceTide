using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The order of the pages: a name is dragged along the title row or the list at the side, or moved with its menu.
    public partial class MainWindow
    {
        /// <summary>The pages in the order their tabs stand in.  One the kept order does not know, being newer, comes after the page it follows at first.</summary>
        static List<string> PagesInOrder()
        {
            var order = Settings.Current.PageOrder.Split(',').Where(key => Array.IndexOf(Pages, key) >= 0).Distinct().ToList();
            for (int i = 0; i < Pages.Length; i++)
                if (!order.Contains(Pages[i])) order.Insert(i == 0 ? 0 : order.IndexOf(Pages[i - 1]) + 1, Pages[i]);
            return order;
        }

        void OrderPages()
        {
            EnsureNavMap();
            OrderDrag In(Panel row, Orientation way)
            {
                row.ContextMenuOpening += PageName_MenuOpening;
                return new OrderDrag(row, way, (from, gap) => MovePage(PagesInOrder()[from], gap), names: true);
            }
            var top = In(Tabs, Orientation.Horizontal);
            var side = new[] { PageGroup.Scans, PageGroup.Files, PageGroup.Tools }.ToDictionary(group => group, group => In(RailOf(group), Orientation.Vertical));
            foreach (string key in Pages)
            {
                var name = _navMap[key];
                int At() => PagesInOrder().IndexOf(key);
                top.Attach(name, At);
                side[PageTabs.GetGroup(name)].Attach(name, At);   // (at the side each keeps to its own part of the list)
            }
        }

        /// <summary>The part of the list at the side for these pages.</summary>
        Panel RailOf(PageGroup group) => group switch { PageGroup.Tools => RailTools, PageGroup.Files => RailFiles, _ => RailBrowse };

        /// <summary>Puts a page into a gap of the order; the first one is before all of them.</summary>
        void MovePage(string page, int gap)
        {
            var order = PagesInOrder();
            int from = order.IndexOf(page);
            order.Insert(gap, page);
            order.RemoveAt(from < gap ? from : from + 1);
            SetPageOrder(string.Join(",", order));
        }

        internal void SetPageOrder(string order)
        {
            var s = Settings.Current;
            s.PageOrder = order == string.Join(",", Pages) ? "" : order;
            s.Save();
            var held = _navMap.Values.FirstOrDefault(name => name.IsKeyboardFocused);
            PlacePages(s.PagesAtSide);
            held?.Focus();   // (it left the window for a moment)
            if (_views.TryGetValue("settings", out var settings)) ((SettingsView)settings).PagesOrdered();
        }

        void PageName_MenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (TabUnder(e, out var name) is not { } page) return;
            e.Handled = true;
            var menu = PageNameMenu(page);
            menu.PlacementTarget = name;
            if (e.CursorLeft < 0) menu.Placement = PlacementMode.Bottom;   // (opened with a key)
            menu.IsOpen = true;
        }

        ContextMenu PageNameMenu(string page)
        {
            var built = new ContextMenu();
            var menu = new PageMenu(built.Items);
            bool side = Settings.Current.PagesAtSide, turned = FlowDirection == FlowDirection.RightToLeft;
            var order = PagesInOrder();
            // the ones it stands between now: without those that wait in More tools or that the short list leaves out
            var seen = order.FindAll(key => _navMap[key].Visibility == Visibility.Visible && (!side || PageTabs.GetGroup(_navMap[key]) == PageTabs.GetGroup(_navMap[page])));
            int at = seen.IndexOf(page);
            void Step(string text, string icon, int to) => menu.Add(text, () => MovePage(page, order.IndexOf(seen[to]) + (to > at ? 1 : 0)), icon, enabled: to >= 0 && to < seen.Count);
            Step(side ? Words.Get("Move up") : Words.Get("Move left"), side ? "IcArrowUp" : "IcArrowLeft", !side && turned ? at + 1 : at - 1);
            Step(side ? Words.Get("Move down") : Words.Get("Move right"), side ? "IcArrowDown" : "IcArrowRight", !side && turned ? at - 1 : at + 1);
            menu.Add(Words.Get("Reset order"), () => SetPageOrder(""), "IcUndo", enabled: Settings.Current.PageOrder.Length > 0);
            menu.Line();
            menu.Add(Words.Get("Pages at the side"), ToggleSidebar, on: side, keys: "Ctrl+B");
            return built;
        }
    }
}
