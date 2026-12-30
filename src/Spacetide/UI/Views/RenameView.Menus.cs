using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    // The menus of the Rename page.
    public partial class RenameView
    {
        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu);
            menu.Line();
            AddPaste(menu);
            menu.Line();
            bool rules = Rules.Count > 0 && _done == null && !_running;
            menu.Add(Words.Get("Save preset…"), () => SaveRules_Click(null, null), "IcTemplate", enabled: rules);
            menu.Add(Words.Get("Clear rules"), () => ClearRules_Click(null, null), "IcClose", enabled: rules);
            menu.Line();
            menu.Add(Words.Get("Undo earlier runs…"), () => _main.ShowLog("log", (int)ActionSource.Did.Renamed), "IcUndo");
        }

        void AddPaste(PageMenu menu) => menu.Add(Words.Get("Paste into the list"), () => Paste(typing: false), "IcCopy", keys: "Ctrl+V", enabled: !_running);

        void AddFilters(PageMenu page)
        {
            foreach (Only only in System.Enum.GetValues(typeof(Only)))
            {
                int count = Current ? Counted(only) : only == Only.All ? MatchCount : 0;
                // (one reason of those that need attention: only where there is more than one)
                if (only is Only.Taken or Only.Invalid or Only.Gone && only != _only && (count == 0 || count == Counted(Only.Attention))) continue;
                page.Add(Titled(only), () => ShowOnly(only), on: _only == only, keys: count.ToString("N0"), enabled: count > 0 || only == Only.All);
            }
        }

        void OfferClash()
        {
            void Offer(string text, string about, ClashMode mode)
            {
                var choice = new RadioButton { Content = Words.Get(text), ToolTip = Words.Get(about), IsChecked = _clash == mode };
                choice.Checked += (s, e) =>
                {
                    _clash = mode;
                    RulesChanged();
                };
                ClashPicker.Choices.Add(choice);
            }
            Offer("Add a number (2)", "Every file gets its own name.", ClashMode.AddNumber);
            Offer("Skip file", "Files whose new name is taken keep their old names.", ClashMode.Skip);
        }

        void HideRules_Click(object sender, RoutedEventArgs e) => Panes.SideOpen = false;

        void AddInside_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Row { IsName: true } row && !_running && CanPickNames) TakeFolder(_list.PathOf(row.Index));
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            bool byKey = e.CursorLeft < 0 && e.CursorTop < 0;
            if (_running) return;
            var menu = RowMenu(byKey || ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) != null);
            menu.PlacementTarget = (UIElement)sender;
            menu.Placement = byKey ? PlacementMode.Center : PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        // what can be done with the list as a whole, on the empty space in it
        void FillListMenu(PageMenu menu)
        {
            menu.Add(Words.Get("Add files or folders…"), () => Add_Click(null, null), "IcPlus");
            AddPaste(menu);
            menu.Line();
            menu.Add(Words.Get("Select all"), () => List.Pick(0, List.Items.Count - 1), "IcCheck", keys: "Ctrl+A", enabled: CanPickNames);
            menu.Add(Words.Get("Clear list"), () => Clear_Click(null, null), "IcClose", enabled: _list.Count > 0 || _list.Added.Length > 0);
        }

        ContextMenu RowMenu(bool onRow = true)
        {
            if (onRow && CanPickNames && List.PickedCount > 0)
                return ItemMenu.ForListed(_main, () => Picked().Select(_list.PathOf), List.PickedCount, _list.IsDirectory(Picked().First()), () => RemovePicked(), out _,
                    Words.Get("Add to Rename…"));
            var menu = new ContextMenu();
            FillListMenu(new PageMenu(menu.Items));
            return menu;
        }

        /// <summary>What can be done with the rule under the pointer, which opens with it.</summary>
        void RuleList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (e.OriginalSource is TextBox || ItemsControl.ContainerFromElement(RuleList, (DependencyObject)e.OriginalSource) is not ListBoxItem { DataContext: RuleItem item }) return;
            e.Handled = true;
            RuleList.SelectedItem = item;
            var menu = new ContextMenu { PlacementTarget = RuleList, Placement = PlacementMode.MousePoint };
            FillRuleMenu(new PageMenu(menu.Items), RuleList.SelectedIndex);
            menu.IsOpen = true;
        }

        void FillRuleMenu(PageMenu page, int index)
        {
            int last = Rules.Count - 1;
            page.Add(Words.Get("Move up"), () => MoveRule(index - 1), "IcArrowUp", keys: "Alt+↑", enabled: index > 0);
            page.Add(Words.Get("Move down"), () => MoveRule(index + 1), "IcArrowDown", keys: "Alt+↓", enabled: index < last);
            page.Add(Words.Get("Move to top"), () => MoveRule(0), "IcArrowUp", enabled: index > 0);
            page.Add(Words.Get("Move to bottom"), () => MoveRule(last), "IcArrowDown", enabled: index < last);
            page.Line();
            page.Add(Words.Get("Duplicate"), () => CopyRule_Click(null, null), "IcCopy");
            page.Add(Words.Get("Save preset…"), () => SaveRules_Click(null, null), "IcTemplate");
            page.Line();
            page.Add(Words.Get("Remove rule"), () => RemoveRule_Click(null, null), "IcClose");
        }
    }
}
