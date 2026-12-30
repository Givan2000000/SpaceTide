#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Every cross in the head of a section shows what goes away with it when it is pointed at: an outline around it, which is
        /// gone with the pointer, also once the section was closed.  On every page, the sections that are out of sight now too.
        /// Writes <c>&lt;output&gt;.close.txt</c>, which ends with CLOSE PASSED, and a picture of each cross pointed at.
        /// </summary>
        async Task<bool> CheckClosing(string output)
        {
            var report = new List<string>();
            int shown = 0;
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            Task Idle() => Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            void Point(Button cross, bool on) => cross.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = on ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent });
            List<(Pane Pane, Rect Area)> Lit() => Descendants<Pane>(RootGrid).Where(p => !p.Lit.IsEmpty && p.Lit.Width > 0).Select(p => (p, p.Lit)).ToList();
            Rect Within(FrameworkElement part) => part.TransformToAncestor(RootGrid).TransformBounds(new Rect(part.RenderSize));

            async Task Try(string where, Button cross, bool click)
            {
                string named = $"{where}: \"{cross.ToolTip}\" of {string.Join(" < ", Ancestry(cross).Where(n => !string.IsNullOrEmpty(n.Name)).Take(2).Select(n => n.Name))}";
                Point(cross, true);
                await Idle();
                var lit = Lit();
                shown++;
                var area = lit.Count == 1 ? lit[0].Pane.TransformToAncestor(RootGrid).TransformBounds(lit[0].Area) : Rect.Empty;
                Check(lit.Count == 1 && area.Contains(Within(cross)) && area.Width > 200 && area.Height > 40, $"{named} outlines {area:0}");
                await Capture($"{output}.{shown:00}.png");
                if (click) cross.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
                Point(cross, false);
                await Idle();
                Check(Lit().Count == 0, $"{named}: no outline is left{(click ? " once it is closed" : "")}");
                if (click) Check(!cross.IsVisible, $"{named}: it is closed");
            }
            List<Button> Crosses() => Descendants<Button>(RootGrid).Where(b => (bool)b.GetValue(Pane.ClosesProperty)).ToList();

            await FillPages();
            foreach (string key in EveryPage)
            {
                ShowView(key);
                await Task.Delay(400);
                await Idle();
                foreach (var cross in Descendants<Button>(RootGrid).Where(b => b.Style == V.StyleOf("CloseButton") && Ancestry(b).OfType<Border>().Any(p => p.Style == V.StyleOf("PaneHead"))))
                    Check((bool)cross.GetValue(Pane.ClosesProperty), $"{key}: the cross \"{cross.ToolTip}\" in {Ancestry(cross).Select(n => n.Name).FirstOrDefault(n => !string.IsNullOrEmpty(n))} tells what it closes");
                foreach (var cross in Crosses().Where(b => b.IsVisible)) await Try(key, cross, click: false);
            }

            // Explore: the list of folders is the page itself, as every list is: no cross, and Options hides it and brings it back.
            ShowView("explore");
            var page = GetView<ExploreView>("explore");
            await Idle();
            Check(page.Top.IsVisible && !Descendants<Button>(page.Top).Any(b => b.Style == V.StyleOf("PaneClose")), "explore: the head of the list of folders has no cross");
            void Folders() => page.Top.Menu().Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Folders")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Folders();
            await Idle();
            Check(!page.ListCard.IsVisible && page.ChartCard.IsVisible && page.Edge.IsVisible, "explore: Folders in Options hides the list, and the page's edge offers it");
            page.Edge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            Check(page.ListCard.IsVisible && page.ChartCard.IsVisible, "explore: the edge brings the list back");
            Folders();
            await Idle();
            Folders();
            await Idle();
            Check(page.ListCard.IsVisible && page.ChartCard.IsVisible, "explore: Folders in Options brings the list back too");

            // One chart closes with its whole side, one of several alone; the guides are closed for good.
            Settings.Current.ExtraCharts = new[] { ChartKind.Bars, ChartKind.Squares };
            page.RestorePanelsForTest();
            await Idle();
            var several = Crosses().Where(b => b.IsVisible && b.IsDescendantOf(page.ChartCard)).ToList();
            Check(several.Count == 3, $"explore: each of three charts has its cross ({several.Count})");
            foreach (var cross in several) await Try("three charts", cross, click: false);
            await Try("three charts", several[2], click: true);
            Settings.Current.ExtraCharts = new ChartKind[0];
            page.RestorePanelsForTest();
            await Idle();
            ToggleSearchGuide();
            await Task.Delay(500);
            foreach (var cross in Crosses().Where(b => b.IsVisible && Ancestry(b).Any(p => p is GuidePane)).ToList()) await Try("the guide to the search", cross, click: true);
            OpenStart();
            await Idle();
            Button Start() => _start == null ? null : Descendants<Button>(_start).SingleOrDefault(b => b.IsVisible && b.Style == V.StyleOf("CloseButton"));
            var start = Start();
            start?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            if (_start?.IsVisible == true && _start.Asks)   // (the first time it asks whether to come back)
            {
                Start()?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Idle();
            }
            Check(start != null && !_start.IsVisible, "the cross of what a search can start with closes it");
            foreach (var cross in Crosses().Where(b => b.IsVisible && b.IsDescendantOf(page.ChartCard)).ToList()) await Try("one chart", cross, click: true);
            report.Add($"{shown} crosses pointed at");
            return FinishCheck(output + ".close.txt", report, "CLOSE", shown > 12 && !report.Any(line => line.StartsWith("FAIL")));
        }
    }
}
#endif
