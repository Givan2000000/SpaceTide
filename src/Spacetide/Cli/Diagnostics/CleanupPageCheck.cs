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
using Spacetide.Core.Recover;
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

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            var report = new List<string>();
            bool passed = true;
            void Check(bool ok, string what) { passed &= ok; report.Add((ok ? "PASS " : "FAIL ") + what); }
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
                string small = Path.Combine(root, "small");
                Make(small, "package.json", 40, old: false);
                Make(Path.Combine(small, "node_modules"), "index.js", 64_000, old: false);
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
                page.FilterForTest("cache");
                var apps = page.SectionForTest("Apps");
                long filteredBytes = Of("Cache check").Bytes;
                Check(filteredBytes > 0 && apps.Sum == filteredBytes, "the section adds up only the visible matches");
                Click(page.MeasureAgain);
                Check(!page.CanRefresh && apps.Sum == filteredBytes, $"the filtered size stays while measurement runs ({apps.Sum} of {filteredBytes})");
                for (int i = 0; i < 250 && !page.CanRefresh; i++) await Task.Delay(20);
                Check(page.CanRefresh && apps.Sum == filteredBytes, "the filtered size remains after measurement");
                page.FilterForTest("");
                var tree = await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = root, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
                AppState.I.SetTree(tree);
                await page.SetProjectSource(root);
                await Idle();
                for (int i = 0; i < 250 && !page.DevReady; i++) await Task.Delay(20);
                await Idle();

                CleanRow Of(string name) => page.RowsForTest.First(row => row.Name == name);
                CleanRow tempRow = Of("Temp check"), cacheRow = Of("Cache check"), usedRow = Of("Used check"), runningRow = Of("Running check"), build = page.RowsForTest.FirstOrDefault(row => row.Folder != null);
                Check(tempRow.Files == 2 && cacheRow.Files == 1 && build?.Path == packages, "the items are measured, only old files count in Temp, and the build folder is found (" + tempRow.Files + ", " + cacheRow.Files + ", " + build?.Path + ")");
                var projects = page.SectionForTest(CleanRow.Builds);
                string minimum = string.Format(Words.Get("At least {0}"), Format.Bytes(1L << 20));
                Check(projects.Under.Count == 1 && projects.Note == minimum && projects.NameTip?.Contains(minimum) == true,
                    "the build section gives the size cutoff and leaves smaller build folders out");
                Check(runningRow.HasBox && !runningRow.CanMark && !runningRow.CanAct && runningRow.Note == "Running", "what a running app uses cannot be marked or cleaned");
                Check(!page.Clean.IsEnabled && page.Marked.Text == "Nothing marked", "nothing is marked at first, and there is nothing to press");
                if (build == null) return false;
                var all = page.Figures.Children.OfType<UI.Controls.Figure>().Single(figure => figure.Caption == "Can be cleaned");
                Check(all.Value == Format.Bytes(page.RowsForTest.Sum(row => row.Bytes)) && page.Map.RowsForTest.OrderBy(row => row.Name).SequenceEqual(page.RowsForTest.OrderBy(row => row.Name)),
                    "what can be cleaned is what the groups of the list add up to, and the map shows all of it (" + all.Value + ")");
                // an item's size is unknown while it is measured again, which happens on another thread: the window can be laid out just then
                long known = tempRow.Item.Bytes;
                var boxes = page.Map.BoxesForTest;
                tempRow.Item.Bytes = -1;
                page.Map.InvalidateArrange();
                page.Map.UpdateLayout();
                Check(boxes.Length > 1 && boxes.All(box => box.Width > 0 && box.Height > 0) && page.Map.BoxesForTest.SequenceEqual(boxes), "the map keeps its boxes while an item is measured again");
                tempRow.Item.Bytes = known;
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
                Check(new[] { page.SizeColumn, page.ToolSizeColumn, folders.SizeColumn }.All(c => HeaderSort.Title(c) == Words.Get("Size")),
                    "cleanup lists describe file sizes and estimates as Size");
                var sort = HeaderSort.GetOf(folders.Files);
                var oldRows = folders.Files.Items.Cast<object>().ToArray();
                folders.Files.SelectAll();
                sort.Press("name");
                Check(oldRows.Length == 2 && folders.Files.SelectedItems.Count == 2 && oldRows.All(folders.Files.SelectedItems.Contains),
                    "sorting the folder preview keeps the selection");
                folders.Files.UnselectAll();

                folders.Show(new CleanRow(tempRow.Item), true, false);
                sort.Press("files");
                Check(!folders.Files.Items.Cast<object>().Intersect(oldRows).Any(), "sorting during a new preview cannot bring back the old folders");
                folders.Show(tempRow, false, false);
                for (int i = 0; i < 250 && folders.Files.Items.Count != 2; i++) await Task.Delay(20);
                await Idle();
                var box = Children<CheckBox>(folders.Files).FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == "installer");
                Check(box != null && folders.IsVisible, "the folders of Temp are listed beside the list");
                if (box == null) return false;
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

                // a heading's name finds what is under it, also what is clean; a tool is found too, though it has a table of its own beside the list
                await page.UseForTest(new List<CleanupItem> { tempRow.Item, cacheRow.Item,
                    new CleanupItem { Id = "tool", Group = CleanRow.Tools, Title = "Tool check", Action = CleanupAction.Open, ActionLabel = "Open", OpenTarget = "none" },
                    new CleanupItem { Id = "other", Group = CleanRow.Tools, Title = "Other check", Action = CleanupAction.Open, ActionLabel = "Open", OpenTarget = "none" } });
                await Idle();
                async Task<string> Left(string typed)
                {
                    page.FilterForTest(typed);
                    await Idle();
                    return string.Join(", ", page.Items.Items.Cast<CleanRow>().Select(row => row.Heading ? "[" + row.Group + "]" : row.Name));
                }
                Check(await Left("windows") == "[Windows], Temp check", "the name of a section leaves that section (" + await Left("windows") + ")");
                Check(await Left("already clean") == "[Already clean], Cache check" && await Left("apps") == "[Already clean], Cache check",
                    "what is clean is found by the heading it is under, and by the section it came from (" + await Left("already clean") + "; " + await Left("apps") + ")");
                Check(page.Tools.IsVisible && page.Tools.Items.Count == 2 && !(await Left("")).Contains("Tool check"), "the tools of Windows have their own table");
                Check(await Left("tool check") == "[Bigger wins], Tool check" && page.Tools.Items.Count == 2, "a tool that is typed is found in the list, and the table keeps all of them (" + await Left("tool check") + ")");
                Check(await Left("bigger wins") == "[Bigger wins], Other check, Tool check", "and so are all of them by the name of their section (" + await Left("bigger wins") + ")");
                Check(!(await Left("")).Contains("Tool check"), "without a filter they are in their table only");

                var zero = new CleanRow(new CleanupItem { Action = CleanupAction.EmptyRecycleBin, Bytes = 0, Files = 1 });
                Check(zero.CanMark && zero.Act != null, "the bin can be emptied when all its items have zero length");
                zero.Item.Files = 0;
                Check(!zero.CanMark && zero.Act == null, "an empty bin has no action");

                var review = new[] { "--review-recycle-bin" };
                Check(ShellIntegration.ReviewBin(review) && !CommandLine.IsHeadless(review) && MainWindow.ScanArgument(review) == null &&
                    !ShellIntegration.ReviewBin(Array.Empty<string>()) && !ShellIntegration.ReviewBin(new[] { review[0], root }) &&
                    !ShellIntegration.ReviewBin(new[] { review[0], "--yes" }), "Explorer can request a bin review only, without a path or an answer");
                bool safe = false;
                var question = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                question.Tick += (s, e) =>
                {
                    var dialog = main.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title.StartsWith("Empty the Recycle Bin?", StringComparison.Ordinal));
                    if (dialog == null) return;
                    question.Stop();
                    var buttons = Children<Button>(dialog).ToArray();
                    var cancel = buttons.FirstOrDefault(b => b.IsCancel);
                    safe = cancel?.IsDefault == true && buttons.Any(b => Equals(b.Content, "Empty Recycle Bin") && !b.IsDefault) &&
                        Children<TextBlock>(dialog).Any(t => t.Text.Contains("2 items") && t.Text.Contains("on all drives will be deleted permanently"));
                    if (cancel != null) Click(cancel); else dialog.Close();
                };
                question.Start();
                try { Check(!CleanupView.ConfirmBin(main, 2, 4096, null, true) && safe, "the bin review shows the permanent scope and defaults to Cancel"); }
                finally { question.Stop(); }

                // The real card with a worker that cannot touch the Windows Recycle Bin.
                var emptying = CleanupView.Emptying(main, "clean", 4096, true, (progress, stop) =>
                {
                    Interlocked.Add(ref progress.Files, 5);
                    Interlocked.Add(ref progress.Bytes, 1024);
                    Interlocked.Add(ref progress.Handled, 1024);
                    stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
                    stop.ThrowIfCancellationRequested();
                    return true;
                });
                if (main.BusyOverlay.Content is UI.Controls.BusyCard bin && bin.Pause != null)
                {
                    for (int i = 0; i < 100 && bin.BusySpeed.Text.Length == 0; i++) await Task.Delay(20);
                    Check(bin.BusyProgress.Value == 0.25 && bin.BusyDetail.Text.Contains("5 files removed") &&
                        bin.BusySpeed.Text.Contains("files/s"), "empty bin shows live file count, speed and progress");
                    bin.BusyPause.IsChecked = true;
                    Check(bin.Pause.Paused && bin.BusyCancel.IsEnabled, "empty bin can pause and still stop");
                    Click(bin.BusyCancel);
                }
                Check(await emptying == null, "stopping a paused bin does not report success");

                using (var finish = new ManualResetEventSlim())
                {
                    var shell = CleanupView.Emptying(main, "clean", 0, false, (_, stop) => finish.Wait(TimeSpan.FromSeconds(5), stop));
                    bool oneStep = main.BusyOverlay.Content is UI.Controls.BusyCard card && card.Pause == null &&
                        card.Stop == null && card.BusyPause.Visibility == Visibility.Collapsed && card.BusyCancel.Visibility == Visibility.Collapsed;
                    finish.Set();
                    Check(await shell == true && oneStep, "the Windows bin operation offers neither Pause nor Stop");
                }

                // Exercise the already-open window without asking any drive for its real bin.
                string excluded = Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES");
                try
                {
                    Environment.SetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES", "ABCDEFGHIJKLMNOPQRSTUVWXYZ");
                    if (VolumeInfo.LocalLetters().Count != 0) throw new InvalidOperationException("Expected no drives");
                    main.ShowView("rename");
                    BackgroundTasks.ShowMain(reviewBin: true);
                    var said = await Small("Recycle Bin");
                    Check(main.CurrentPage == "rename" && said != null && said.ShowInTaskbar && said.Owner == null &&
                        Children<TextBlock>(said).Any(t => t.Text == Words.Get("Could not empty the Recycle Bin")),
                        "an Explorer request leaves the open window as it is, and says in one of its own when no bin can be read");
                    if (said != null) await Press(Children<Button>(said).First(b => Equals(b.Content, "OK")));
                }
                finally { Environment.SetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES", excluded); }
                await SmallBin();

                // (the question it answers is gone before the check goes on)
                async Task Press(Button button)
                {
                    Click(button);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }

                async Task<Window> Small(string title, Window not = null)
                {
                    for (int i = 0; i < 400; i++)
                    {
                        var found = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != not && w.IsVisible && w.IsLoaded && w.Title == Words.Get(title));
                        if (found != null) return found;
                        await Task.Delay(20);
                    }
                    return null;
                }

                // From the question to the end, with a made-up bin in the folder of this check.
                async Task SmallBin()
                {
                    string made = Path.Combine(root, "small-bin"), own = Path.Combine(made, "$Recycle.Bin", RecycleBinList.UserSid());
                    Directory.CreateDirectory(own);
                    void Fill(int count)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            string key = i.ToString("D6");
                            File.WriteAllBytes(Path.Combine(own, "$I" + key + ".txt"), RecoverFixtures.BinNote(2, 4, DateTime.UtcNow, Path.GetPathRoot(root) + "test.txt"));
                            File.WriteAllBytes(Path.Combine(own, "$R" + key + ".txt"), new byte[4]);
                        }
                    }
                    int Left() => Directory.GetFiles(own, "$R*").Length;
                    BinWindow.Sample = item =>
                    {
                        var made3 = new RecycleBins(BinContents.Sample(made, 4));
                        (item.Files, item.Bytes) = (made3.Files, made3.Bytes);
                        return made3;
                    };
                    try
                    {
                        Fill(3);
                        var run = BinWindow.Run(main);
                        var asks = await Small("Empty the Recycle Bin?");
                        await BinWindow.Run(main);   // a second click on the command
                        Check(asks != null && Children<TextBlock>(asks).Any(t => t.Text.Contains("3 items")) && main.CurrentPage == "rename" &&
                            Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible && w.Title == asks.Title) == 1, "the small window asks once");
                        await Press(Children<Button>(asks).First(b => b.IsCancel));
                        await run;
                        Check(Left() == 3, "Cancel leaves the bin as it is");

                        run = BinWindow.Run(main);
                        asks = await Small("Empty the Recycle Bin?");
                        await Press(Children<Button>(asks).First(b => Equals(b.Content, "Empty Recycle Bin")));
                        await run;
                        Check(Left() == 0 && main.CurrentPage == "rename" && !main.Works, "the small window empties the bin and is gone, with the open window as it was");

                        Fill(12000);
                        BinWindow.Quick = 0;   // (its window at once, however fast this PC is)
                        run = BinWindow.Run(null);
                        asks = await Small("Empty the Recycle Bin?");
                        await Press(Children<Button>(asks).First(b => Equals(b.Content, "Empty Recycle Bin")));
                        var shows = await Small("Recycle Bin");
                        var small = shows == null ? null : Children<UI.Controls.BusyCard>(shows).FirstOrDefault();
                        System.Windows.Media.Imaging.RenderTargetBitmap Picture(string name)
                        {
                            var view = new System.Windows.Media.Imaging.RenderTargetBitmap((int)shows.ActualWidth, (int)shows.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                            view.Render((System.Windows.Media.Visual)shows.Content);
                            if (Environment.GetEnvironmentVariable("SPACETIDE_PICTURES") is string pictures)
                            {
                                using var file = File.Create(Path.Combine(pictures, name + ".png"));
                                new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(view) } }.Save(file);
                            }
                            return view;
                        }
                        // (the dots of a part that are not the card's own ground)
                        int Drawn(FrameworkElement part, System.Windows.Media.Imaging.BitmapSource view)
                        {
                            var at = part.TransformToAncestor((System.Windows.Media.Visual)shows.Content).TransformBounds(new Rect(part.RenderSize));
                            int wide = Math.Max(1, (int)at.Width), high = Math.Max(1, (int)at.Height);
                            var dots = new int[wide * high];
                            view.CopyPixels(new Int32Rect((int)at.X, (int)at.Y, wide, high), dots, wide * 4, 0);
                            return dots.Count(dot => dot != dots[0]);
                        }
                        if (small != null)
                        {
                            await Task.Delay(120);
                            var runs = Picture("small-bin-running");
                            int ring = Drawn(small.BusySpinner, runs), bar = Drawn(small.BusyProgress, runs);
                            Check(ring > 20 && bar > 20, $"its ring turns and its bar moves while it works ({ring}, {bar} dots; {Left()} left)");
                            small.BusyPause.IsChecked = true;
                        }
                        await Task.Delay(300);
                        int paused = Left();
                        await Task.Delay(300);
                        Check(small != null && shows.ShowInTaskbar && paused > 0 && Left() == paused, "its progress has a window with Pause");
                        if (small != null)
                        {
                            Picture("small-bin");
                            await Press(small.BusyCancel);
                            var stopped = await Small("Recycle Bin", shows);
                            Check(stopped != null && Children<TextBlock>(stopped).Any(t => t.Text.StartsWith("Stopped", StringComparison.Ordinal)) && Left() > 0, "Stop keeps the rest and says so");
                            if (stopped != null) await Press(Children<Button>(stopped).First(b => Equals(b.Content, "OK")));
                        }
                        await run;
                    }
                    finally { (BinWindow.Sample, BinWindow.Quick) = (null, 300); }
                }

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
                report.Add(passed ? "CLEANUP PAGE PASSED" : "CLEANUP PAGE FAILED");
                File.WriteAllLines(output + ".clean.txt", report);
            }
            return passed;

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
