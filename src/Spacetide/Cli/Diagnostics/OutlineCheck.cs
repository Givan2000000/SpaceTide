#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// The line around what is chosen or pointed at in a chart or map is drawn whole: nothing of it lies outside what the
        /// chart and the parts around it show.  What each chart has from edge to edge is chosen and pointed at in turn, on its
        /// own, beside other charts, and in the maps of the other pages.  Writes <c>&lt;output&gt;.outlines.txt</c>, which
        /// ends with OUTLINES PASSED.
        /// </summary>
        async Task<bool> CheckOutlines(string output)
        {
            var report = new List<string>();
            bool passed = true;
            void Say(string where, int tried, List<string> cut)
            {
                bool good = tried > 0 && cut.Count == 0;
                passed &= good;
                report.Add($"{(good ? "PASS" : "FAIL")} {where}: {tried} chosen or pointed at" + (cut.Count == 0 ? "" : "; cut off: " + string.Join("; ", cut.Take(6)) + (cut.Count > 6 ? $" and {cut.Count - 6} more" : "")));
            }
            Task Idle() => Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

            var foot = new ListFoot { Child = new System.Windows.Controls.TextBlock { Text = "1 file" } };
            bool DrawsLine()
            {
                foot.Measure(new Size(300, 60));
                foot.Arrange(new Rect(0, 0, 300, foot.DesiredSize.Height));
                return !VisualTreeHelper.GetContentBounds(foot).IsEmpty;
            }
            bool filled = DrawsLine() && foot.ActualHeight == ListFoot.Line;
            foot.Child = null;
            bool empty = !DrawsLine() && foot.ActualHeight == 0;
            passed &= filled && empty;
            report.Add((filled && empty ? "PASS" : "FAIL") + $" List footer paints only when full (full {filled}, empty {empty})");

            // A long source still leaves room for Choose a drive, and a long drive name for the free space.
            const string longName = "Production files and archives (E:)";
            foreach (int width in new[] { 220, 260, 493 })
                foreach (string to in new[] { "", longName })
                {
                    var route = new RoutePicture
                    {
                        From = longName, To = to,
                        Right = new[] { new RoutePicture.Box { Name = longName, Note = "464 GB free", Used = 0.44 } }
                    };
                    route.Measure(new Size(width, 430));
                    route.Arrange(new Rect(0, 0, width, 430));
                    Rect ink = VisualTreeHelper.GetContentBounds(route);
                    bool fits = !ink.IsEmpty && ink.Left >= -0.6 && ink.Right <= width + 0.6;
                    passed &= fits;
                    report.Add((fits ? "PASS" : "FAIL") + $" Copy map at {width}, destination {(to.Length == 0 ? "open" : "chosen")}: drawn from {ink.Left:0.#} to {ink.Right:0.#}");
                }

            void Try(string where, FrameworkElement chart, FileTree tree, int root, Func<Point, int> at, params (string How, Action<int> Do)[] ways)
            {
                var cut = new List<string>();
                var nodes = new HashSet<int>();
                const int Across = 28;   // from edge to edge, both ways
                for (int row = 0; row <= Across; row++)
                    for (int column = 0; column <= Across; column++)
                    {
                        var point = new Point(4 + column * (chart.ActualWidth - 9) / Across, 4 + row * (chart.ActualHeight - 9) / Across);
                        for (int node = at(point); node >= 0 && node != root && nodes.Add(node); node = tree.Parent[node]) { }
                    }
                foreach (var (how, act) in ways)
                {
                    foreach (int node in nodes)
                    {
                        act(node);
                        chart.UpdateLayout();
                        if (CutOff(chart) is string off) cut.Add($"{tree.GetPath(node)} {how}, {off}");
                    }
                    act(-1);
                }
                Say(where, nodes.Count * ways.Length, cut);
            }
            void TryChart(string where, IFolderChart chart) =>
                Try(where, (FrameworkElement)chart, (chart as TreemapChart)?.TreeForTest ?? AppState.I.Tree, (chart as TreemapChart)?.RootForTest ?? AppState.I.Folder, chart.NodeAt, ("chosen", chart.SetHighlight), ("pointed at", node => chart.ShowHover(node)));

            ShowView("explore");
            var explore = GetView<ExploreView>("explore");
            foreach (ChartKind kind in Enum.GetValues(typeof(ChartKind)))
            {
                explore.ShowChart(kind);
                await Idle();
                TryChart("Explore, " + kind, explore.ChartForTest);
            }
            foreach (int beside in new[] { 1, 3 })
            {
                Settings.Current.ExtraCharts = new[] { ChartKind.Treemap, ChartKind.FolderMap, ChartKind.Icicle }.Take(beside).ToArray();
                explore.ShowChart(ChartKind.Treemap);
                explore.RestorePanelsForTest();
                await Idle();
                TryChart($"Explore with {beside} more, first", explore.ChartForTest);
                for (int i = 0; i < beside; i++) TryChart($"Explore with {beside} more, {explore.PanelKindForTest(i)}", explore.PanelChartForTest(i));
            }
            foreach (string key in new[] { "home", "files", "types", "apps", "dupes", "delete", "changes" })
            {
                ShowView(key);
                await Task.Delay(400);
                await Idle();
                if (key == "changes" && Descendants<TideChart>((DependencyObject)GetView(key)).FirstOrDefault() is { From: > 3 } times)
                {
                    times.StepEndpoint(-3);   // (between the last two scans nothing may have changed)
                    await Task.Delay(800);
                    await Idle();
                }
                foreach (var map in Descendants<TreemapChart>((DependencyObject)GetView(key)).Where(m => m.IsVisible)) TryChart(key, map);
            }
            foreach (string key in new[] { "home", "explore", "search", "rename", "files", "types", "apps", "dupes", "delete", "copy", "commander", "clean", "recover", "changes", "drives", "about", "settings", "log", "scans", "errors", "notifications" })
            {
                ShowView(key);
                await Task.Delay(300);
                foreach (string section in key == "settings" ? GetView<SettingsView>(key).CategoryKeys.ToArray() : new string[] { null })
                {
                    if (section != null) GetView<SettingsView>(key).ShowCategory(section);
                    await Idle();
                    var cut = CutParts(RootGrid);
                    passed &= cut.Count == 0;
                    report.Add((cut.Count == 0 ? "PASS " : "FAIL ") + key + " " + section + ": frames, buttons and signs drawn whole" + string.Concat(cut.Select(c => "\r\n     " + c)));
                }
            }
            return FinishCheck(output + ".outlines.txt", report, "OUTLINES", passed);
        }

        /// <summary>The parts that lose a few pixels of what they draw to the edge of a part around them: a line that goes missing,
        /// not a list that goes on or a part with no room at all.  (Texts are looked at by --dump-texts.)</summary>
        static List<string> CutParts(FrameworkElement page)
        {
            const double Few = 6;
            var cut = new List<string>();
            bool scaled = VisualTreeHelper.GetDpi(page).PixelsPerDip != 1;
            foreach (var part in Descendants<FrameworkElement>(page))
            {
                // (a sign's outline includes the empty square around it; a clear ground is there for the mouse)
                if (scaled && (part is System.Windows.Shapes.Path || part is System.Windows.Controls.Panel { Background: SolidColorBrush { Color: { A: 0 } } })) continue;
                if (!part.IsVisible || part is System.Windows.Controls.TextBlock || Ancestry(part).OfType<ProgressRunner>().Any()) continue;   // (a runner comes and goes at the ends of its bar)
                var drawn = VisualTreeHelper.GetContentBounds(part);
                if (drawn.IsEmpty || drawn.Width < 1 || drawn.Height < 1) continue;
                for (DependencyObject around = part; around is Visual visual && around != page; around = VisualTreeHelper.GetParent(around))
                {
                    if (around is System.Windows.Controls.ScrollContentPresenter) break;
                    if (!(VisualTreeHelper.GetClip(visual) is Geometry clip)) continue;
                    Rect shown = clip.Bounds, seen = around == part ? drawn : part.TransformToAncestor(visual).TransformBounds(drawn);
                    if (!shown.IntersectsWith(seen)) break;   // out of sight as a whole
                    double most = new[] { shown.Left - seen.Left, shown.Top - seen.Top, seen.Right - shown.Right, seen.Bottom - shown.Bottom }.Max();
                    if (most > 0.6 && most < Few)
                    {
                        string named = string.Join(" < ", Ancestry(part).Where(n => !string.IsNullOrEmpty(n.Name)).Take(3).Select(n => n.Name));
                        cut.Add($"{part.GetType().Name} of {part.ActualWidth:0.#} x {part.ActualHeight:0.#} {most:0.#} in {named}, by {around.GetType().Name}, at {part.TransformToAncestor(page).Transform(new Point()):0}");
                        break;
                    }
                }
            }
            return cut.Distinct().ToList();
        }

        static IEnumerable<FrameworkElement> Ancestry(FrameworkElement part)
        {
            for (DependencyObject at = part; at != null; at = VisualTreeHelper.GetParent(at))
                if (at is FrameworkElement element) yield return element;
        }

        /// <summary>Where what an element draws goes on beyond what it and the parts around it show; null when all of it is seen.</summary>
        static string CutOff(FrameworkElement chart)
        {
            var drawn = VisualTreeHelper.GetDescendantBounds(chart);
            for (DependencyObject part = chart; part is Visual visual; part = VisualTreeHelper.GetParent(part))
            {
                if (!(VisualTreeHelper.GetClip(visual) is Geometry clip)) continue;
                Rect shown = clip.Bounds, seen = part == chart ? drawn : chart.TransformToAncestor(visual).TransformBounds(drawn);
                foreach (var (side, by) in new[] { ("left", shown.Left - seen.Left), ("top", shown.Top - seen.Top), ("right", seen.Right - shown.Right), ("bottom", seen.Bottom - shown.Bottom) })
                    if (by > 0.3) return $"{by:0.#} at the {side}";
            }
            return null;
        }
    }
}
#endif
