using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Scanning;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view clean --action clean-check</c>: the Cleanup page in the real window, on files made for the
    /// purpose - marking, choosing folders, the one question and its answers, what goes and what stays.  Nothing of this PC is
    /// measured or cleaned.  Writes <c>x.png.clean.txt</c>, ending CLEANUP PAGE PASSED or CLEANUP PAGE FAILED.
    /// </summary>
    internal static class CleanupPageCheck
    {
        static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found) yield return found;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }

        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        internal static async Task Run(MainWindow main, string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS " : "FAIL ") + what);
            string root = Path.Combine(Path.GetTempPath(), "spacetide-clean-page-" + Guid.NewGuid().ToString("N"));
            string temp = Path.Combine(root, "temp"), cache = Path.Combine(root, "cache"), used = Path.Combine(root, "used"), running = Path.Combine(root, "running"),
                project = Path.Combine(root, "shop"), packages = Path.Combine(project, "node_modules");
            string Make(string folder, string name, int size, bool old = true)
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, name);
                File.WriteAllBytes(path, new byte[size]);
                if (!old) return path;
                File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-3));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
                return path;
            }
            try
            {
                string going = Make(Path.Combine(temp, "installer"), "setup.tmp", 900_000), kept = Make(Path.Combine(temp, "exports"), "report.tmp", 700_000),
                    young = Make(Path.Combine(temp, "installer"), "today.tmp", 300_000, old: false);
                string cached = Make(Path.Combine(cache, "deep"), "page.bin", 2_000_000, old: false), open = Make(used, "open.bin", 500_000, old: false), busy = Make(running, "live.bin", 400_000, old: false);
                string manifest = Make(project, "package.json", 40, old: false), bundle = Make(packages, "bundle.js", 3_000_000, old: false);
                using var held = new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.Read);

                main.ShowView("clean");
                var page = main.GetView<CleanupView>("clean");
                using (var self = Process.GetCurrentProcess())
                    await page.UseForTest(new List<CleanupItem>
                    {
                        new CleanupItem { Id = "temp", Group = "Windows", Title = "Temp check", Risk = Risk.Review, PreviewTempFiles = true, MinAge = TimeSpan.FromHours(24), ActionLabel = "Choose folders…", Folders = { temp } },
                        new CleanupItem { Id = "cache", Group = "Apps", Title = "Cache check", Folders = { cache } },
                        new CleanupItem { Id = "used", Group = "Apps", Title = "Used check", Folders = { used } },
                        new CleanupItem { Id = "running", Group = "Apps", Title = "Running check", Folders = { running }, BlockingProcesses = new[] { self.ProcessName }, BlockingName = "This app" },
                    });
                var tree = await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = root, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
                AppState.I.SetTree(tree);
                await page.SetProjectSource(root);
                await Idle();
                for (int i = 0; i < 250 && !page.DevReady; i++) await Task.Delay(20);
                await Idle();

                CleanRow Of(string name) => page.RowsForTest.First(row => row.Name == name);
                CleanRow tempRow = Of("Temp check"), cacheRow = Of("Cache check"), usedRow = Of("Used check"), runningRow = Of("Running check"), build = page.RowsForTest.FirstOrDefault(row => row.Folder != null);
                Check(tempRow.Files == 2 && cacheRow.Files == 1 && build?.Path == packages, "the items are measured, only old files count in Temp, and the build folder is found (" + tempRow.Files + ", " + cacheRow.Files + ", " + build?.Path + ")");
                Check(runningRow.HasBox && !runningRow.CanMark && !runningRow.CanAct && runningRow.Note == "Running", "what a running app uses cannot be marked or cleaned");
                Check(!page.Clean.IsEnabled && page.Marked.Text == "Nothing marked", "nothing is marked at first, and there is nothing to press");
                if (build == null) return;
                var all = page.Figures.Children.OfType<UI.Controls.Figure>().Single(figure => figure.Caption == "Can be cleaned");
                Check(all.Value == Format.Bytes(page.RowsForTest.Sum(row => row.Bytes)) && page.Map.RowsForTest.OrderBy(row => row.Name).SequenceEqual(page.RowsForTest.OrderBy(row => row.Name)),
                    "what can be cleaned is what the groups of the list add up to, and the map shows all of it (" + all.Value + ")");
                page.Items.SelectedItem = runningRow;
                await Idle();
                Check(page.Chosen.IsVisible && (page.Map.ActualHeight >= 90 || !page.Map.IsVisible) && !page.Items.Items.Cast<CleanRow>().Any(row => row.Group == CleanRow.Tools && !row.Heading),
                    "the details of a row leave the map large enough to be of use, and the tools of Windows out of the list");
                page.Items.UnselectAll();
                await Idle();

                Click(page.MarkSuggested);
                await Idle();
                Check(cacheRow.Marked == true && usedRow.Marked == true && tempRow.Marked == false && build.Marked == false && runningRow.Wanted && runningRow.Marked == false,
                    "Mark suggested leaves out what is to be reviewed, and what is running");
                Check(page.Marked.Text.StartsWith("2 items marked") && page.Marked.Text.Contains("Once This app is closed") && Equals(page.Clean.Content, "Clean 2 marked items…") && page.Clean.IsEnabled, "the strip counts what goes and says what waits (" + page.Clean.Content + ")");

                Click(BoxOf(page.Items, cacheRow));
                Click(BoxOf(page.Items, usedRow));
                await Idle();
                Check(!page.Clean.IsEnabled && runningRow.Wanted && page.ClearMarks.IsEnabled &&
                      page.ClearMarks.IsVisible && !page.Strip.IsAncestorOf(page.ClearMarks),
                    "the list can clear a mark even when only a running app is waiting");
                Click(page.ClearMarks);
                await Idle();
                Check(!runningRow.Wanted && !page.ClearMarks.IsEnabled && !page.Clean.IsEnabled,
                    "clearing marks also cancels the waiting mark");
                Click(page.MarkSuggested);
                await Idle();

                page.FilterForTest("cache");
                await Idle();
                Check(page.Map.RowsForTest.SequenceEqual(new[] { cacheRow }) && page.Items.Items.Contains(cacheRow) && !page.Items.Items.Contains(tempRow), "the map shows what the filter leaves in the list");
                page.FilterForTest("");
                await Idle();
                Check(page.Map.RowsForTest.Contains(tempRow) && page.Map.RowsForTest.Contains(cacheRow), "and all of it without the filter");
                Check(page.RowsForTest.Any(row => row.Lit) && page.RowsForTest.All(row => row.Lit
                    ? row.Icon.Ink == "ItemInkBox" + row.Box && ReferenceEquals(row.BarInk, Theme.Live("RowBarBox" + row.Box))
                    : !row.Icon.Ink.StartsWith("ItemInkBox") && ReferenceEquals(row.BarInk, Theme.Live("RowBarFolder"))), "each item has the color of its box in the list too");

                void DoubleClick(FrameworkElement source) => page.Items.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = Control.MouseDoubleClickEvent, Source = source });

                var tempBox = BoxOf(page.Items, tempRow);
                Click(tempBox);
                Check(tempRow.Marked == true && page.Folders.Row == null, "checking Temp marks it without opening the folder list");
                DoubleClick(tempBox);
                Click(tempBox);
                Check(tempRow.Marked == false && page.Folders.Row == null, "quickly unchecking Temp leaves the folder list closed");
                DoubleClick(InRow(page.Items, tempRow));
                Check(page.Folders.Row == tempRow, "double-clicking the Temp row opens the folder list");
                page.Items.UnselectAll();

                // one of the two folders of Temp, by its own box
                Click(ActOf(page.Items, tempRow));
                var folders = page.Folders;
                for (int i = 0; i < 250 && folders.Files.Items.Count != 2; i++) await Task.Delay(20);
                await Idle();
                var box = Children<CheckBox>(folders.Files).FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == "installer");
                Check(box != null && folders.IsVisible, "the folders of Temp are listed beside the list");
                if (box == null) return;
                box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Click(BoxOf(page.Items, build));
                await Idle();
                Check(tempRow.Marked == null && tempRow.MarkedFiles == 1 && build.Marked == true && Equals(page.Clean.Content, "Clean 4 marked items…"), "a part of Temp and a build folder are marked with the rest");

                var asked = new List<string>();
                await Answer("Cancel");
                Check(File.Exists(going) && File.Exists(cached) && File.Exists(bundle) && cacheRow.Marked == true && page.Clean.IsEnabled, "Cancel deletes nothing and keeps the marks");
                Check(asked.Count == 1 && asked[0].Contains("4 items with 4 files.") && asked[0].Contains("Running check"), "one question names how much goes and what is skipped");
                await Answer("Delete permanently");
                var (seen, orderly, shone, end, late) = await Washed();
                Check(seen && orderly && shone && end.Real < 1 && Math.Abs(end.Shown - end.Real) < .001,
                    "the picture in the card is washed as far as the files are gone, never back, and what is in use stays dirty (" + end + ")");
                Check(late < 1500, "the last stroke holds up the result for about a second at most (" + late + " ms)");
                await Task.Delay(300);
                await Idle();
                Check(!File.Exists(going) && !File.Exists(cached) && !Directory.Exists(packages), "what was marked is gone");
                Check(File.Exists(kept) && File.Exists(young) && File.Exists(busy) && File.Exists(manifest), "the folder left out, the young file, the running app's file and the project stay");
                Check(File.Exists(open) && page.Outcome.Rows.Items.Cast<CleanupOutcome.Line>().Single(line => line.Name == "Used check").InUse == 1, "a file in use stays, and is counted");
                Check(page.Outcome.IsVisible && page.Outcome.Rows.Items.Count == 4 && page.Marked.Text.StartsWith("Nothing marked"), "the result lists each item, and the marks are gone");
                Check(tree.FindByPath(packages) < 0 && page.RowsForTest.All(row => row.Folder == null), "the build folder left the scan and the list");
                Check(cacheRow.Bytes == 0 && tempRow.Files == 1 && !cacheRow.HasBox, "what is left is measured again");
                Click(page.MeasureAgain);
                bool stop = Equals(page.MeasureAgain.Content, "Stop") && !page.CanRefresh;
                Click(page.MeasureAgain);
                for (int i = 0; i < 250 && !page.CanRefresh; i++) await Task.Delay(20);
                await Idle();
                Check(stop && page.MeasureAgain.IsEnabled && Equals(page.MeasureAgain.Content, "Measure again"), "after Stop the items can be measured again with the same button");
                Click(page.MeasureAgain);
                for (int i = 0; i < 250 && !page.CanRefresh; i++) await Task.Delay(20);
                await Idle();
                Check(page.MeasureAgain.IsEnabled && tempRow.Files == 1 && !tempRow.Measuring, "and measuring runs to its end");
                Make(Path.Combine(cache, "deep"), "page.bin", 2_000_000, old: false);
                Click(page.MeasureAgain);
                for (int i = 0; i < 250 && !page.CanRefresh; i++) await Task.Delay(20);
                await Idle();
                Click(page.MarkSuggested);
                Settings.Current.WashAway = false;
                await Answer("Delete permanently");
                Check(!(await Washed()).Seen && !File.Exists(cached), "without the picture, which Settings can turn off, the same goes");
                Settings.Current.WashAway = true;
                await Idle();
                var issues = TextAlignCheck.Find(page, "Cleanup");
                Check(issues.Count == 0, "the page's text lines up");
                report.AddRange(issues);

                async Task<(bool Seen, bool Orderly, bool Shone, (double Shown, double Real, bool Shines) End, long Late)> Washed()
                {
                    bool was = false, orderly = true, shone = false;
                    var end = (Shown: 0.0, Real: 0.0, Shines: false);
                    var gone = new Stopwatch();
                    for (int i = 0; i < 500 && (main.BusyOverlay.IsVisible || !page.Outcome.IsVisible); i++)
                    {
                        if (!File.Exists(cached)) gone.Start();
                        if (Children<UI.Controls.Washing>(main.BusyOverlay).FirstOrDefault() is { } wash)
                        {
                            var now = wash.StateForTest;
                            orderly &= now.Shown >= end.Shown && now.Shown <= now.Real + 1e-9;
                            shone |= now.Shines;
                            (was, end) = (true, now);
                        }
                        await Task.Delay(15);
                    }
                    return (was, orderly, shone, end, gone.ElapsedMilliseconds);
                }

                async Task Answer(string answer)
                {
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                    timer.Tick += (s, e) =>
                    {
                        var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title.StartsWith("Clean about", StringComparison.Ordinal));
                        var button = dialog == null ? null : Children<Button>(dialog).FirstOrDefault(b => Equals(b.Content, answer));
                        if (button == null) return;
                        timer.Stop();
                        asked.Add(string.Join("\n", Children<TextBlock>(dialog).Select(t => t.Text)));
                        Check(Children<Button>(dialog).Single(b => b.IsDefault).IsCancel, "Enter keeps everything");
                        Click(button);
                    };
                    timer.Start();
                    Click(page.Clean);
                    for (int i = 0; i < 500 && timer.IsEnabled; i++) await Task.Delay(20);
                    timer.Stop();
                    await Idle();
                }
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                AppState.I.SetTree(null);
                try { Directory.Delete(root, true); } catch (IOException ex) { report.Add("left behind: " + ex.Message); }
                report.Add(report.Any(line => line.StartsWith("FAIL ", StringComparison.Ordinal)) ? "CLEANUP PAGE FAILED" : "CLEANUP PAGE PASSED");
                File.WriteAllLines(output + ".clean.txt", report);
            }

            Task Idle() => main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle).Task;

            FrameworkElement InRow(ListView list, CleanRow row)
            {
                list.ScrollIntoView(row);
                list.UpdateLayout();
                return (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(row);
            }
            Button ActOf(ListView list, CleanRow row) => Children<Button>(InRow(list, row)).Single();
            CheckBox BoxOf(ListView list, CleanRow row) => Children<CheckBox>(InRow(list, row)).Single();
        }

        static void Click(CheckBox box) => box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
}
