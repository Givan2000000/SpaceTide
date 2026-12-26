using System;
using System.Collections.Generic;
using System.IO;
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
        async Task CheckSections(FrameworkElement page, string output)
        {
            var report = new List<string>();
            Task Draw() => Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            void Check(bool ok, string message) => report.Add((ok ? "PASS " : "FAIL ") + message);
            var panes = Descendants<TwoPanes>(page).FirstOrDefault(p => p.IsVisible);
            Check(panes != null, "Page exposes a section layout.");
            if (panes != null) await CheckPanes(panes, Check, Draw);
            report.Add(report.Any(line => line.StartsWith("FAIL")) ? "SECTION LAYOUT FAILED" : "SECTION LAYOUT PASSED");
            File.WriteAllLines(output + ".sections.txt", report);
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
            foreach (int distance in new[] { 800, -800 })
            {
                divider.RaiseEvent(new DragStartedEventArgs(0, 0));
                divider.RaiseEvent(new DragDeltaEventArgs(distance, 0));
                await draw();
                divider.RaiseEvent(new DragCompletedEventArgs(distance, 0, false));
                await draw();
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
                double list = parts[0].ActualWidth;
                grips[0].RaiseEvent(new DragStartedEventArgs(start.X, start.Y));
                grips[0].RaiseEvent(new DragDeltaEventArgs(delta.X, delta.Y));
                check(ArrangeHint.Text.Contains("swap"), "Dragging onto the second pane previews a swap.");
                grips[0].RaiseEvent(new DragCompletedEventArgs(delta.X, delta.Y, false));
                await draw();
                check(Grid.GetColumn(parts[0]) == second && Grid.GetColumn(parts[1]) == first && Fits() && Math.Abs(parts[0].ActualWidth - list) <= 1,
                    "Dragging the first pane swaps it with the second, and each keeps its width.");
            }
            ResetArrangement.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SetArranging(false);
            await draw();
            check(Fits() && Grid.GetColumn(parts[0]) == first, panes.Key + " reset");
        }
    }
}
