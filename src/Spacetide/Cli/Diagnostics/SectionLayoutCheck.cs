using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Threading.Tasks;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --demo --view <page> --render out.png --section-check. Use real splitters with disposable settings.
        async Task<bool> CheckSections(FrameworkElement page, string output)
        {
            var report = new List<string>();
            Task Draw() => Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            void Check(bool ok, string message) => report.Add((ok ? "PASS " : "FAIL ") + message);
            var panes = Descendants<TwoPanes>(page).FirstOrDefault(p => p.IsVisible);
            Check(panes != null, "Page exposes a section layout.");
            if (panes != null) await CheckPanes(panes, Check, Draw);
            return FinishCheck(output + ".sections.txt", report, "SECTION LAYOUT", !report.Any(line => line.StartsWith("FAIL")));
        }

        /// <summary>A list and the picture beside it: the divider keeps both in sight, and they swap places.</summary>
        async Task CheckPanes(TwoPanes panes, Action<bool, string> check, Func<Task> draw)
        {
            var divider = panes.Children.OfType<GridSplitter>().Single();
            var parts = panes.Children.OfType<Border>().ToArray();
            bool Fits() => panes.SideShown && divider.IsVisible && parts.All(part =>
            {
                var box = new Rect(part.TranslatePoint(new Point(), panes), part.RenderSize);
                return box.Width >= Math.Min(panes.LeastList, panes.LeastSide) - 1 && box.Left >= -1 && box.Right <= panes.ActualWidth + 1;
            });
            int first = Grid.GetColumn(parts[0]), second = Grid.GetColumn(parts[1]);   // (the guide stands before the list it explains)
            check(Fits(), panes.Key + " opened, both panes in sight");
            foreach (int dx in new[] { -3, 0, 3 })
            {
                var at = divider.TranslatePoint(new Point(divider.ActualWidth / 2 + dx, divider.ActualHeight * .45), this);
                check(V.Above<GridSplitter>(V.Seen(InputHitTest(at))) == divider, $"The divider takes a grab at offset {dx}.");
            }
            foreach (int distance in new[] { 800, -800 })
            {
                double before = parts[0].ActualWidth;
                divider.RaiseEvent(new DragStartedEventArgs(0, 0));
                divider.RaiseEvent(new DragDeltaEventArgs(distance, 0));
                await draw();
                divider.RaiseEvent(new DragCompletedEventArgs(distance, 0, false));
                await draw();
                if (panes.ActualWidth > panes.LeastList + panes.LeastSide + 30)
                    check(Math.Abs(parts[0].ActualWidth - before) > 1, $"Dragging {distance} changed the list width.");
                check(Fits(), $"{panes.Key} after dragging {distance}, sizes " + string.Join(", ", parts.Select(part => Math.Round(part.ActualWidth))));
            }
            SetArranging(true);
            await draw();
            var grips = panes.Children.OfType<SectionHandle>().Where(g => g.IsVisible).ToArray();
            check(grips.Length == 2, "Both panes can be moved.");
            if (grips.Length == 2)
            {
                var start = new Point(6, 6);
                var delta = grips[1].TranslatePoint(start, grips[0]) - start;
                string swap = string.Format(Words.Get("Release to swap {0} and {1}"), grips[0].Tag, grips[1].Tag);
                double list = parts[0].ActualWidth;
                grips[0].RaiseEvent(new DragStartedEventArgs(start.X, start.Y));
                grips[0].RaiseEvent(new DragDeltaEventArgs(delta.X, delta.Y));
                check(ArrangeHint.Text == swap, "Dragging onto the second pane previews a swap.");
                grips[0].RaiseEvent(new DragDeltaEventArgs(2, 200));
                bool rests = ArrangeHint.Text == string.Format(Words.Get("Moving {0} (Esc cancels the drag)"), grips[0].Tag);
                double past = grips[1].TranslatePoint(start, grips[0]).X > 0 ? 3000 : -3000;
                grips[0].RaiseEvent(new DragDeltaEventArgs(past, 40));
                check(rests && ArrangeHint.Text == swap, "Over its own place nothing is meant, and past the second pane still the second one.");
                grips[0].RaiseEvent(new DragDeltaEventArgs(delta.X, delta.Y));
                grips[0].RaiseEvent(new DragCompletedEventArgs(delta.X, delta.Y, false));
                await draw();
                check(Grid.GetColumn(parts[0]) == second && Grid.GetColumn(parts[1]) == first && Fits() && Math.Abs(parts[0].ActualWidth - list) <= 1,
                    "Dragging the first pane swaps it with the second, and each keeps its width.");
            }
            ResetArrangement.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SetArranging(false);
            await draw();
            check(Fits() && Grid.GetColumn(parts[0]) == first, panes.Key + " reset");
            var settings = Settings.Current;
            settings.SectionLayouts["panes.copy.Order"] = "1,0";
            var kept = ColumnFit.Load("panes");
            kept["changes.range"] = 30;
            ColumnFit.Save("panes", kept);
            panes.SwapForTest();
            panes.SideOpen = false;
            ResetAllLayouts();
            await draw();
            check(Fits() && Grid.GetColumn(parts[0]) == first && !settings.SectionLayouts.ContainsKey("panes.copy.Order")
                && ColumnFit.Load("panes").TryGetValue("changes.range", out double value) && value == 30,
                "Reset all layouts reopens the hidden pane, resets other pages, and keeps the selected range.");
        }
    }
}
