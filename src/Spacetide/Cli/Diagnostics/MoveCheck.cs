using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>What moves the window: a tab that is dragged, the empty part of both rows at the top - and nothing that takes
    /// a click.  (--input-test drags them with the real mouse.)</summary>
    public partial class MainWindow
    {
        async Task<bool> CheckMoving(string output)
        {
            var lines = new List<string>();
            int failed = 0;
            void Note(bool ok, string what)
            {
                if (!ok) failed++;
                lines.Add((ok ? "PASS " : "FAIL ") + what);
            }
            UpdateLayout();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Point On(FrameworkElement part, FrameworkElement row, double x) => part.TranslatePoint(new Point(x, part.ActualHeight / 2), row);
            foreach (var tab in new FrameworkElement[] { NavHome, NavRename, Tabs.More, ViewMenu, NavSettings, NavAbout })
                Note(OnTab(On(tab, TitleBar, 20)), $"the tab {tab.Name}{(tab == Tabs.More ? "More tools" : "")} moves the window when it is {(tab.Parent == Tabs && tab != Tabs.More ? "pulled out of the row" : "dragged")}");
            Note(!OnTab(On(MaxBtn, TitleBar, 10)), "the button Maximize does not");
            bool Empty(FrameworkElement part, double x) => IsEmpty(NavigationBand, On(part, NavigationBand, x));
            Note(Empty(NavigationBand, 2) && Empty(NavigationBand, NavigationBand.ActualWidth - 3), "the empty ends of the row under the title move it");
            foreach (var (part, name) in new (FrameworkElement, string)[] { (RefreshBtn, "the button Refresh"), (RefreshMore, "the arrow beside Refresh"), (PageLocation, "the place"), (ThisPc, "This PC") })
                for (double x = 1; x < part.ActualWidth; x += 7)
                    if (Empty(part, x)) { Note(false, $"{name} moves it, pressed {x:0} from its start"); break; }
                    else if (x + 7 >= part.ActualWidth) Note(true, name + " does not");
            BackBtn.IsEnabled = false;
            Note(!Empty(BackBtn, 10), "nor a button that is off");
            foreach (double width in new[] { 1040.0, 1200, 1300, 1440, 1500, 1700, 1920 })
            {
                Width = width;
                UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                double end = 0;
                foreach (FrameworkElement tab in Tabs.Children)
                    if (tab.Visibility == Visibility.Visible && tab.ActualWidth > 0) end = Math.Max(end, tab.TranslatePoint(new Point(tab.ActualWidth, 0), Tabs).X);
                Note(Tabs.ActualWidth - end >= PageTabs.Grip, $"{width:0} wide: {Tabs.ActualWidth - end:0} px after the tabs stay empty");
            }
            Width = 1200;
            UpdateLayout();
            foreach (string key in new[] { "copy", "commander", "dupes", "recover" })
            {
                _navMap[key].IsChecked = true;   // as a click in the menu does
                UpdateLayout();
                Note(_navMap[key].Visibility == Visibility.Visible && _navMap[key].ActualWidth > 30, $"{key}, opened from the menu, has its name in the row");
            }
            // ---- the order of the pages
            string kept = Settings.Current.PageOrder;
            bool atSide = Settings.Current.PagesAtSide;
            Width = 1920;
            SetPageOrder("");
            void Choose(string page, string entry) => PageNameMenu(page).Items.OfType<MenuItem>().First(item => item.Header as string == entry && item.IsEnabled).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            bool Offers(string page, string entry) => PageNameMenu(page).Items.OfType<MenuItem>().First(item => item.Header as string == entry).IsEnabled;
            string InRow(Panel row)
            {
                UpdateLayout();
                return string.Join(",", row.Children.OfType<RadioButton>().Select(name => _navMap.First(entry => entry.Value == name).Key));
            }
            // (which names have room before them, and how much)
            string Gaps()
            {
                UpdateLayout();
                double end = 0;
                var found = new List<string>();
                foreach (var name in Tabs.Children.OfType<RadioButton>().Where(name => name.Visibility == Visibility.Visible))
                {
                    double at = name.TranslatePoint(new Point(), Tabs).X;
                    if (found.Count + end > 0 && at - end > .5) found.Add(_navMap.First(entry => entry.Value == name).Key + " " + (at - end).ToString("0"));
                    end = at + name.ActualWidth;
                }
                return string.Join(", ", found);
            }
            string first = InRow(Tabs);
            Note(first.StartsWith("home,explore,commander,", StringComparison.Ordinal), "Files is the third page");
            Note(Gaps() == "", $"the names stand side by side, without gaps: {Gaps()}");
            Note(first == string.Join(",", Pages) && !Offers("home", "Move left") && !Offers("home", "Reset order"), $"at first the pages stand as they come: {first}");
            Choose("commander", "Move left");
            Note(InRow(Tabs).StartsWith("home,commander,explore,files,types,changes,rename,", StringComparison.Ordinal) && Settings.Current.PageOrder.StartsWith("home,commander,explore,files,types,changes,rename,", StringComparison.Ordinal), $"moved left, Files stands before Disk usage: {InRow(Tabs)}");
            Note(Gaps() == "", $"in an order of one's own the names stand without gaps: {Gaps()}");
            Note(Tabs.Children[Tabs.Children.Count - 1] == Tabs.More, "the menu More tools stays the last");
            Choose("commander", "Move right");
            Note(InRow(Tabs) == first && Settings.Current.PageOrder.Length == 0, "moved back, the order is the first one again");
            MovePage("drives", 0);
            MovePage("home", Pages.Length);
            Note(InRow(Tabs).StartsWith("drives,explore,", StringComparison.Ordinal) && InRow(Tabs).EndsWith(",home", StringComparison.Ordinal) && StartPages()[0].Key == "drives", $"the last page first and the first one last: {InRow(Tabs)}");
            Width = 1100;
            UpdateLayout();
            Note(_navMap["drives"].Visibility == Visibility.Visible && _navMap["home"].Visibility == Visibility.Hidden, "in a narrow window the pages at the end wait in More tools");
            ShowView("drives");
            NextPage(1);
            Note(_current == "explore", $"Ctrl+Tab goes to the page beside it ({_current})");
            SetPagesAtSide(true);
            Note(InRow(RailBrowse) == "explore,files,types,changes,home" && InRow(RailFiles) == "commander" && InRow(RailTools).StartsWith("drives,rename,", StringComparison.Ordinal), $"at the side each part has this order: {InRow(RailBrowse)}; {InRow(RailTools)}");
            Choose("home", "Move up");
            Note(InRow(RailBrowse) == "explore,files,types,home,changes" && !Offers("changes", "Move down") && !Offers("drives", "Move up"), $"moved up in its part: {InRow(RailBrowse)}");
            Choose("home", "Reset order");
            Note(InRow(RailBrowse) == "home,explore,files,types,changes" && InRow(RailFiles) == "commander" && Settings.Current.PageOrder.Length == 0, "Reset order brings back the first one");
            SetPagesAtSide(false);
            Settings.Current.PageOrder = "drives,nothing,,home,drives";   // (a file written by hand, or by a version with fewer pages)
            Note(string.Join(",", PagesInOrder()) == "drives,home,explore,commander,files,types,changes,rename,copy,delete,clean,dupes,apps,recover", $"what the kept order does not name comes after the page it follows: {string.Join(",", PagesInOrder())}");
            SetPageOrder(kept);
            SetPagesAtSide(atSide);
            return FinishCheck(Path.ChangeExtension(output, ".txt"), lines, "MOVING", failed == 0);
        }
    }
}
