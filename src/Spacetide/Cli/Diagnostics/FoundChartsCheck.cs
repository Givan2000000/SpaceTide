using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view explore --action found-charts-check: during a search every chart draws what was found and nothing else, and
        /// afterwards all of the folder again.  What was found is counted here by the names, one by one.</summary>
        async Task CheckFoundCharts(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + what); }
            var explore = GetView<ExploreView>("explore");
            async Task Idle()
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await explore.CountedForTest;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await NamesPlaced(explore);
                UpdateLayout();
            }
            try
            {
                var t = ExploreScope.I.Tree;
                var names = t.Descendants(t.Root).Where(t.IsAlive).ToArray();
                string one = names.Where(n => !t.IsDir(n) && t.MetricOf(n) > 0).Select(t.GetName).GroupBy(name => name).First(same => same.Count() == 1).Key;
                string ending = names.Where(n => !t.IsDir(n)).GroupBy(n => Path.GetExtension(t.GetName(n))).Where(g => g.Key.Length > 1).OrderByDescending(g => g.Count()).First().Key;
                string folder = names.Where(n => t.IsDir(n) && t.Parent[n] != t.Root && t.Files[n] > 3).Select(t.GetName).First(name => name.Length > 3 && name.All(char.IsLetter));
                var searches = new (string Words, Func<string, bool> Finds)[]
                {
                    ("*" + ending, name => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)),
                    (folder, name => name.IndexOf(folder, StringComparison.OrdinalIgnoreCase) >= 0),
                    (one, name => name.IndexOf(one, StringComparison.OrdinalIgnoreCase) >= 0),
                    ("there-is-no-such-name", name => false),
                };
                var before = new Dictionary<ChartKind, string>();
                string Picture() => explore.ChartForTest.DrawnForTest() is var drawn ? drawn.Whole + ": " + string.Join(" ", drawn.Shapes) : null;
                foreach (var kind in Charts.All)
                {
                    explore.ShowChart(kind.Kind);
                    await Idle();
                    before[kind.Kind] = Picture();
                }
                foreach (var (words, finds) in searches)
                {
                    explore.SearchNow(words);
                    await Idle();
                    var found = new bool[t.Count];
                    var bytes = new long[t.Count];
                    var files = new int[t.Count];
                    void Count(int node, bool inside)
                    {
                        found[node] = inside |= node != t.Root && finds(t.GetName(node));
                        if (t.IsDir(node)) foreach (int child in t.Children(node)) { Count(child, inside); bytes[node] += bytes[child]; files[node] += files[child]; }
                        else if (inside) (bytes[node], files[node]) = (t.MetricOf(node), 1);
                    }
                    Count(t.Root, false);
                    int part = t.Children(t.Root).Where(n => t.IsDir(n) && !found[n] && bytes[n] > 0).DefaultIfEmpty(-1).First();
                    foreach (int root in new[] { t.Root, part }.Where(root => root >= 0))
                    {
                        if (ExploreScope.I.Folder != root) ExploreScope.I.Navigate(root);
                        var wrong = new List<string>();
                        foreach (var kind in Charts.All)
                        {
                            explore.ShowChart(kind.Kind);
                            await Idle();
                            var chart = explore.ChartForTest;
                            var (whole, shapes) = chart.DrawnForTest();
                            var items = shapes.Where(s => s.Node >= 0).ToList();
                            int strangers = items.Count(s => files[s.Node] == 0);
                            // (the three charts of columns cut an item into several shapes)
                            int sizes = chart is SpreadChart ? items.Count(s => s.Bytes > bytes[s.Node]) : items.Count(s => s.Bytes != bytes[s.Node]);
                            long first = whole;
                            if (chart is SunburstChart) first = shapes.Where(s => s.Depth == 0).Sum(s => s.Bytes);
                            else if (chart is SpreadChart columns) first = whole == 0 ? shapes.Where(s => s.Node != -2).Sum(s => s.Bytes) : columns.CountedForTest() is var counted && counted.Files <= files[root] ? counted.Bytes : -1;
                            else if (!(chart is ScatterChart || chart is CloudChart || chart is SquaresChart))
                                first = shapes.Where(s => s.Parent == root && s.Node != -2).Select(s => (s.Node, s.Bytes)).Distinct().Sum(s => s.Bytes);
                            bool some = bytes[root] == 0 ? items.Count == 0 : shapes.Any(s => s.Node != -2);
                            if (whole != bytes[root] || strangers > 0 || sizes > 0 || first != whole || !some)
                                wrong.Add($"{kind.Kind}: {whole:N0} bytes, its parts {first:N0}, {items.Count} items, {strangers} not found, {sizes} of another size");
                        }
                        Check(wrong.Count == 0, $"\"{words}\" in {t.GetPath(root)}: {files[root]:N0} files, {bytes[root]:N0} bytes on all {Charts.All.Length} charts" + string.Concat(wrong.Select(w => "\n     " + w)));
                    }
                    if (ExploreScope.I.Folder != t.Root) ExploreScope.I.Navigate(t.Root);
                }
                bool charts = Settings.Current.ExploreChartVisible;
                explore.ShowChart(ChartKind.Sunburst);
                Settings.Current.ExploreChartVisible = false;
                explore.ApplyPaneLayout();
                explore.SearchNow(searches[0].Words);
                await Idle();
                bool closed = !explore.ChartForTest.DrawnForTest().Shapes.Any(s => s.Node >= 0);
                Settings.Current.ExploreChartVisible = true;
                explore.ApplyPaneLayout();
                await Idle();
                long all = names.Where(n => !t.IsDir(n) && searches[0].Finds(t.GetName(n))).Sum(t.MetricOf);
                long opened = explore.ChartForTest.DrawnForTest().Whole;
                Check(closed && opened == all && explore.Legend.Children.Count > 1,
                    $"charts opened during a search have what was found, and their legend too ({opened:N0} of {all:N0} bytes, {explore.Legend.Children.Count} in the legend, {(closed ? "nothing" : "something")} drawn before)");
                Settings.Current.ExploreChartVisible = charts;
                explore.ApplyPaneLayout();
                explore.SearchNow("");
                await Idle();
                var changed = new List<ChartKind>();
                foreach (var kind in Charts.All)
                {
                    explore.ShowChart(kind.Kind);
                    await Idle();
                    if (Picture() != before[kind.Kind]) changed.Add(kind.Kind);
                }
                Check(changed.Count == 0, "with the box empty every chart is as it was before" + (changed.Count == 0 ? "" : ", but for " + string.Join(", ", changed)));
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            report.Add(ok ? "FOUND CHARTS CHECK PASSED" : "FOUND CHARTS CHECK FAILED");
            File.WriteAllLines(Path.ChangeExtension(output, ".found-charts.txt"), report);
        }
    }
}
