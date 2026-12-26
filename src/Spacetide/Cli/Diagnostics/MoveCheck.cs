using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>What moves the window: a tab that is dragged, the empty part of both rows at the top - and nothing that takes
    /// a click.  (--input-test drags them with the real mouse.)</summary>
    public partial class MainWindow
    {
        async Task CheckMoving(string output)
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
                Note(OnTab(On(tab, TitleBar, 20)), $"the tab {tab.Name}{(tab == Tabs.More ? "More tools" : "")} moves the window when it is dragged");
            Note(!OnTab(On(MaxBtn, TitleBar, 10)), "the button Maximize does not");
            bool Empty(FrameworkElement part, double x) => IsEmpty(NavigationBand, On(part, NavigationBand, x));
            Note(Empty(NavigationBand, 2) && Empty(NavigationBand, NavigationBand.ActualWidth - 3), "the empty ends of the row under the title move it");
            foreach (var (part, name) in new (FrameworkElement, string)[] { (RefreshBtn, "the button Refresh"), (PageLocation, "the place"), (ThisPc, "This PC") })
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
            foreach (string key in new[] { "copy", "dupes", "recover" })
            {
                _navMap[key].IsChecked = true;   // as a click in the menu does
                UpdateLayout();
                Note(_navMap[key].Visibility == Visibility.Visible && _navMap[key].ActualWidth > 30, $"{key}, opened from the menu, has its name in the row");
            }
            lines.Add(failed == 0 ? "MOVING PASSED" : "MOVING FAILED");
            File.WriteAllLines(Path.ChangeExtension(output, ".txt"), lines);
            if (failed > 0) Environment.ExitCode = 1;
        }
    }
}
