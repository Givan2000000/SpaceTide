#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// What belongs together is found by its color: a color of a chart's key alone on the chart, on every chart, and all of them
        /// again after it; the list of Disk usage in the colors of the chart beside it; the row the mouse rests on shown on the map; and
        /// the buttons that stand where there is no number yet, and that open the logs.  Writes <c>&lt;output&gt;.colors.txt</c>, which ends with COLORS PASSED.
        /// </summary>
        async Task<bool> CheckColors(string output)
        {
            var report = new List<string>();
            void Check(bool right, string what) => report.Add((right ? "PASS " : "FAIL ") + what);
            async Task Idle()
            {
                for (int i = 0; i < 2; i++) await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }
            uint[] Picture(object chart)
            {
                var part = (FrameworkElement)chart;
                var bitmap = new RenderTargetBitmap((int)part.ActualWidth, (int)part.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(part);
                var pixels = new uint[bitmap.PixelWidth * bitmap.PixelHeight];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                return pixels;
            }
            int Other(uint[] a, uint[] b) => a.Length != b.Length ? -1 : a.Where((pixel, i) => pixel != b[i]).Count();
            async Task Rest(ItemsControl list, int row, bool over)
            {
                var box = over ? list.ItemContainerGenerator.ContainerFromIndex(row) as UIElement : null;
                if (box != null) box.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
                else list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
                await Task.Delay(180);
                await Idle();
            }

            ShowView("explore");
            var explore = GetView<ExploreView>("explore");
            var tree = AppState.I.Tree;
            int root = AppState.I.Folder;
            var children = Enumerable.Range(tree.ChildStart[root], tree.ChildCount[root]).Select(at => tree.ChildList[at]).ToArray();
            int inside = children.First(child => tree.IsDir(child) && tree.ChildCount[child] > 0);
            foreach (ChartKind kind in Enum.GetValues(typeof(ChartKind)))
            {
                explore.ShowChart(kind);
                foreach (var coloring in new[] { ChartColoring.Items, ChartColoring.FileTypes })
                {
                    explore.ChangeChartColoring(kind, coloring);
                    await Idle();
                    await Task.Delay(150);
                    await Idle();
                    var chart = explore.ChartOnShowForTest;
                    string where = kind + " by " + coloring;
                    var key = explore.KeyForTest;
                    var colors = explore.ListColorsForTest;
                    bool items = coloring == ChartColoring.Items && kind != ChartKind.FolderMap && chart.Mode == ColorMode.Folder;
                    if (!items) Check(coloring == ChartColoring.Items || colors == null, where + ": the list keeps the colors of the kinds");
                    else
                    {
                        Check(colors != null && children.Take(4).Select(child => colors(child)).Distinct().Count() == Math.Min(4, children.Length), where + ": the largest items have colors of their own in the list");
                        if (kind == ChartKind.Bars)   // (which has no key: each bar begins in the color of its item)
                        {
                            var seen = Picture(chart).GroupBy(pixel => pixel & 0xFFFFFF).ToDictionary(one => (uint)one.Key, one => one.Count());
                            Check(colors != null && children.Take(4).All(child => seen.TryGetValue(colors(child).Value & 0xFFFFFF, out int pixels) && pixels > 40), where + ": they are those of the bars");
                        }
                        else Check(colors != null && explore.KeyItemsForTest.Any() && explore.KeyItemsForTest.All(entry => colors(entry.Node) == entry.Color), where + ": they are those of the key");
                    }
                    if (key.ChipsForTest.Count == 0) { report.Add("     " + where + ": its key leads into the folders, or there is none"); continue; }
                    var all = Picture(chart);
                    uint color = key.ChipsForTest[0].Color;
                    var time = System.Diagnostics.Stopwatch.StartNew();
                    key.PointForTest(color);
                    await Idle();
                    double drawn = time.Elapsed.TotalMilliseconds;
                    var alone = Picture(chart);
                    key.PointForTest(null);
                    await Idle();
                    var again = Picture(chart);
                    Check(Other(all, alone) > 200, $"{where}: a color of the key is alone on the chart while it is pointed at ({Other(all, alone)} pixels change, {drawn:0} ms)");
                    Check(Other(all, again) == 0, $"{where}: then all are there again ({Other(all, again)} pixels differ)");
                    key.Click(color);
                    await Idle();
                    bool kept = key.ShownForTest == color && Other(Picture(chart), alone) == 0;
                    key.Click(color);
                    await Idle();
                    Check(kept && key.ShownForTest == null && Other(Picture(chart), all) == 0, where + ": a click keeps it, a second one shows all");
                }
                explore.ChangeChartColoring(kind, ChartColoring.Items);
            }

            // Only the items plotted on the chart take its colors.
            explore.ShowChart(ChartKind.Sunburst);
            AppState.I.Navigate(inside);
            await Idle();
            var within = explore.ListColorsForTest;
            int first = tree.ChildList[tree.ChildStart[inside]], outside = children.First(child => child != inside);
            Check(within != null && within(first).HasValue && within(outside) == null && within(inside) == null,
                "Only the children of the charted folder get chart colors");
            var fileIcon = ItemSymbol.ForPath("movie.mp4", false);
            var folderIcon = ItemSymbol.ForPath("Folder", true);
            Check(ItemSymbol.In(within, outside, fileIcon) == fileIcon && ItemSymbol.In(within, inside, folderIcon) == folderIcon &&
                ItemSymbol.In(within, first, fileIcon).Color == within(first), "Other files and the chart root retain their normal icons and colors");
            var chosen = Settings.Current;
            uint saved = chosen.FolderInks[(int)FileCategory.Video];
            chosen.FolderInks[(int)FileCategory.Video] = 0xFF1155AA;
            var video = ItemSymbol.FolderFilledWith(FileCategory.Video);
            Check(video.Color == 0xFF1155AA && ItemSymbol.In(within, first, video) == video &&
                ItemSymbol.FolderFilledWith(FileCategory.Other) == folderIcon && fileIcon.Color == null, "folder swatches override the chart without recoloring files, Other falls back to the folder color");
            chosen.FolderInks[(int)FileCategory.Video] = saved;
            explore.ChartsForTest(false);
            await Idle();
            Check(explore.ListColorsForTest == null, "Without the chart the list has the colors of the kinds");
            explore.ChartsForTest(true);
            await Idle();
            Check(explore.ListColorsForTest != null, "With it those of the chart again");
            AppState.I.Navigate(root);
            await Idle();

            // a kind the mouse rests on in File types is lit as a click lights it
            ShowView("types");
            var types = GetView<FileTypesView>("types");
            await WaitForPage(() => types.List.Items.Count > 0 && types.Map.ChartForTest.IsVisible, 5);
            await types.Map.Painted();
            await Idle();
            var calm = Picture(types.Map.ChartForTest);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Rest(types.List, 0, true);
            await WaitForPage(() => types.Map.PreviewedForTest, 5);
            double took = clock.Elapsed.TotalMilliseconds;
            await types.Map.Painted();
            await Idle();
            var pointed = Picture(types.Map.ChartForTest);
            await Rest(types.List, 0, false);
            await types.Map.Painted();
            await Idle();
            Check(Other(calm, pointed) > 200, $"File types: the files of the row under the mouse are lit on the map ({Other(calm, pointed)} pixels change, {took:0} ms with the wait)");
            Check(!types.Map.PreviewedForTest && Other(calm, Picture(types.Map.ChartForTest)) == 0, "File types: all of them are lit again once the mouse has left");

            ShowView("delete");
            var delete = GetView<DeleteFilesView>("delete");
            ((IRenderPrep)delete).PrepareForRender("preview");
            await WaitForPage(() => delete.Picked.Files.Items.Count > 0 && delete.Map.ChartForTest.IsVisible, 5);
            await delete.Map.Painted();
            await Idle();
            await Rest(delete.Picked.Files, 0, true);
            int at = delete.Map.ChartForTest.PointedForTest;
            string path = ((QueueRow)delete.Picked.Files.Items[0]).Path;
            Check(at > 0 && path.StartsWith(delete.Map.Tree.GetPath(at), StringComparison.OrdinalIgnoreCase), $"Delete: the row under the mouse is outlined on the map ({path})");
            await Rest(delete.Picked.Files, 0, false);
            Check(delete.Map.ChartForTest.PointedForTest < 0, "Delete: no longer once the mouse has left");

            ShowView("clean");
            var clean = GetView<CleanupView>("clean");
            await WaitForPage(() => clean.Items.Items.OfType<CleanRow>().Any(row => clean.Map.BoxOf(row) >= 0), 5);
            await Idle();
            int listed = Enumerable.Range(0, clean.Items.Items.Count).FirstOrDefault(i => clean.Items.Items[i] is CleanRow row && clean.Map.BoxOf(row) >= 0);
            await Rest(clean.Items, listed, true);
            Check(clean.Map.PointedForTest != null && clean.Map.PointedForTest == clean.Items.Items[listed], "Cleanup: the row under the mouse is outlined on the map");
            await Rest(clean.Items, listed, false);
            Check(clean.Map.PointedForTest == null, "Cleanup: no longer once the mouse has left");

            // no number yet: a button that gets one
            ShowView("home");
            var home = GetView<HomeView>("home");
            await Idle();
            Button Asking(string words) => Descendants<Button>(home.Figures).FirstOrDefault(button => button.IsVisible && Equals(button.Content, Words.Get(words)));
            Check(Asking("Measure now") != null && Asking("Search now") != null, "Overview: where there is no number yet stands the button that gets it");
            var tops = new[] { "Measure now", "Search now", "Scheduled scans…" }.Select(Asking).Where(button => button != null).Select(button => button.TransformToAncestor(home.Figures).Transform(new Point()).Y).ToArray();
            Check(tops.Length == 3 && tops.Distinct().Count() == 1, $"Overview: the {tops.Length} buttons stand level");
            Asking("Measure now")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(_current == "clean", "Overview: Measure opens Cleanup, which measures");
            ShowView("home");
            await Idle();
            Asking("Scheduled scans…")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(_current == "settings", "Overview: Scheduled scans opens its settings");

            // one button for the logs
            ShowView("home");
            ErrorLog.Seen();
            ShowNewErrors();
            NavLogs.IsChecked = true;
            Check(_current == "log" && _sheet != null, "Logs opens the action log at first");
            ShowView("scans");
            NavLogs.IsChecked = false;
            Check(_sheet == null && _current == "home", "a second click closes it");
            NavLogs.IsChecked = true;
            Check(_current == "scans", "then the one used last");
            CloseSheet();
            Check(NavLogs.IsChecked == false, "the button is no longer lit");
            ErrorLog.Add("home", "Made for this check");
            await Idle();
            Check(NewErrors.IsVisible && NewErrors.Text == "1", "an error is counted on the button");
            await Capture(output + ".errors.png");
            NavLogs.IsChecked = true;
            Check(_current == "errors" && !NewErrors.IsVisible, "which opens the error log then, and counts from there");
            CloseSheet();

            return FinishCheck(output + ".colors.txt", report, "COLORS", report.All(line => !line.StartsWith("FAIL", StringComparison.Ordinal)));
        }
    }
}
#endif
