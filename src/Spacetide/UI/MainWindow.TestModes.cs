using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// Modes in which the window runs by itself and exits, for screenshots and for timing:
    ///   --render <file.png> [--scan <folder>] [--view <page>] [--chart ...]   one picture of one page
    ///   --render-all <folder> [--scan <folder>]   every page and the main interactions, with timings
    ///   --walk <folder>                            the program as it is, worked by another one on a desktop nobody sees (Cli.Walk)
    ///   --dump-texts                              (with --render or --render-all) every text on screen beside each picture;
    ///                                             with --pseudo-words, text the language files never see has no ⟦ ⟧
    ///   --from-right                              (with any of them) English pages laid out from right to left, as Arabic,
    ///                                             Persian and Urdu ones are: for the checks that read English texts
    ///   --scan <folder> --scan-test <report>      a scan through the window: where the time went until results showed
    ///   --reopen-test <report> [--memory]         the start-up path with the saved scan; --memory adds the memory after
    ///                                             a full collection and the arrays of 256 KB or more that hold it
    ///   --tray-test <report>                      closing to the notification area: the scan let go of, a check with
    ///                                             the window closed, the window and the scan back (memory at each step)
    ///   --schedule-test <report>                  scheduled scans beside other scans, copies and each other, on several disks,
    ///                                             with the window open, minimized and closed
    ///   --offscreen                               the normal window, placed off-screen
    ///   --warm-up                                 (with --render, --render-all or --scan-test) first compile ahead what
    ///                                             the window compiles in its idle time after a start (WarmUp)
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>--render ... --scroll "What changed": the page's scroll area moved so that the first text that reads
        /// exactly so is near the top.</summary>
        static void ScrollToText(FrameworkElement page, string text)
        {
            var target = Find<TextBlock>(page, tb => tb.Text == text);
            var sv = Find<ScrollViewer>(page, one => target == null || one.Content is Visual inside && target.IsDescendantOf(inside));
            if (sv == null || target == null || !(sv.Content is UIElement inner)) return;
            sv.ScrollToVerticalOffset(Math.Max(0, target.TranslatePoint(new Point(0, 0), inner).Y - 40));
        }

        static T Find<T>(DependencyObject parent, Func<T, bool> match) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T t && match(t)) return t;
                var found = Find(child, match);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Places the window off-screen for these modes.  True for the timing modes, which must not
        /// remember the window's position either.</summary>
        partial void PrepareTestWindow(ref bool timingTest) => timingTest = PrepareTestWindow();

        partial void RunTestMode(string scan, ref Task<bool> handled) => handled = RunTestModeAsync(scan);

        bool PrepareTestWindow()
        {
            bool render = Arg("--render") != null || Arg("--render-all") != null;
            if (render) DriveLabel.InsteadForTest = (root, label) => 0;   // (a picture or a check gives no drive another name)
            if (render && (Arg("--sample-data") != null || Arg("--demo") != null || Arg("--fake-drives") != null))
                PrepareSampleDrives();
            bool timing = Arg("--reopen-test") != null || Arg("--scan-test") != null || Arg("--tray-test") != null || Arg("--schedule-test") != null;
            if (render || timing || Arg("--offscreen") != null)
            {
                ShowActivated = false;
                ShowInTaskbar = false;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = Cli.Walk.OffScreen;
                Top = 0;
            }
            // A picture or a check (--render, --render-all, docs\screenshots\make.ps1) never takes the keyboard of the
            // person at the PC.  A page that puts the caret in a box - Search does, each time it is shown - has WPF call
            // SetFocus, and Windows then activated the window: off the screen and not shown as activated, it still came
            // to the front whenever its process was allowed to (started from the program being typed in), for about
            // half of a picture's making - 90 of 179 and 88 of 137 looks - and got that person's keys: one ended in the
            // search box of a picture ("*.mp4d", nothing found).  Windows does not activate a window of this style.
            // WPF then gives a box the keyboard's focus only while the window holds Windows' focus already, so the
            // window is given it here, once, within its own program: the caret, the box's outline and the checks that
            // typing goes on in a box are as before, and the window stayed out of the front (0 of 636 looks, four
            // pictures).  (Not for --input-test and --cover-test, which are there to be worked on the real screen.)
            if ((render || timing) && Arg("--input-test") == null && Arg("--cover-test") == null)
                SourceInitialized += (s, e) => SetFocus(KeepInactive(this));
            // --dpi 144: the window is told that it came to a screen of 150 %, as Windows tells it
            if (int.TryParse(Arg("--dpi"), out int dots))
                Loaded += (s, e) =>
                {
                    var window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    var place = new RECT { Left = (int)Left, Top = (int)Top, Right = (int)Left + (int)(ActualWidth * dots / 96), Bottom = (int)Top + (int)(ActualHeight * dots / 96) };
                    SendMessage(window, 0x02E0 /* WM_DPICHANGED */, (IntPtr)(dots | dots << 16), ref place);
                };
            if (render)
            {
                var parts = (Arg("--size") ?? "1500x940").Split('x');
                if (parts.Length == 2 && double.TryParse(parts[0], out double w) && double.TryParse(parts[1], out double h))
                {
                    Width = w;
                    Height = h;
                }
            }
            return timing;
        }

        internal static IntPtr KeepInactive(Window shown)
        {
            var window = new System.Windows.Interop.WindowInteropHelper(shown).Handle;
            const int extendedStyle = -20, noActivate = 0x08000000;   // GWL_EXSTYLE, WS_EX_NOACTIVATE
            SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | noActivate);
            return window;
        }

        Action<FileTree, int, string, DateTime> _holdHistoryPartForTest;

        internal async Task CheckLivePaste(string scratch, Action<bool, string> check)
        {
            await DuringScan("Copy", transfer: true);
            await DuringScan("Already visible", preview: true);
            await DuringScan("Move", transfer: true, move: true);
            await DuringScan("Choose another", changeSelection: true);
            await DuringScan("Stop", stop: true);

            async Task DuringScan(string name, bool transfer = false, bool move = false, bool preview = false,
                bool changeSelection = false, bool stop = false)
            {
                string source = Path.Combine(scratch, name + " original.txt");
                File.WriteAllText(source, "new contents");
                string root = Path.Combine(scratch, "Live " + name);
                string folder = Directory.CreateDirectory(move ? Path.Combine(root, "Nested") : root).FullName;
                string first = Path.Combine(folder, "First.txt"), added = Path.Combine(folder, Path.GetFileName(source));
                File.WriteAllText(first, "first");
                using var resume = new ManualResetEventSlim();
                var listed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var live = new LiveScan(root);
                live.ListedForTest = (_, node) =>
                {
                    if (move && node == 0) return;
                    listed.TrySetResult(true);
                    resume.Wait(TimeSpan.FromSeconds(15));
                };
                var state = AppState.I;
                var previous = state.Tree;
                var running = StartScanAsync(root, ScanMethod.Enumerate, forceFull: true, resultView: "explore", switching: live);
                bool Selected(string path) => state.Selected >= 0 && state.Tree.FindByPath(path) == state.Selected;
                Task opening = Task.CompletedTask;
                try
                {
                    if (await Task.WhenAny(listed.Task, running, Task.Delay(5000)) != listed.Task)
                        throw new TimeoutException("The live scan did not list the test folder.");
                    if (move) await OpenLocations("explore", folder);
                    await _folderRead;
                    check(ActiveScan == live && state.Tree.FindByPath(first) >= 0 && state.Tree.FindByPath(added) < 0,
                        name + " — the scan has already listed the paste destination");
                    if (transfer)
                    {
                        var result = await Task.Run(() =>
                        {
                            var plan = CopyPlan.Make(new[] { source }, folder, CopyClash.Skip, 4, CancellationToken.None, null, move: move);
                            var options = new CopyOptions { Move = move, RecordUndo = move, Verify = true };
                            return CopyRun.Run(plan, options, CancellationToken.None);
                        });
                        check(result.Failed == 0 && !result.Stopped && (move ? result.Moved == 1 : result.Files == 1 && result.Verified),
                            name + " — SpaceTide finishes the transfer before the scan resumes");
                    }
                    else File.Copy(source, added);
                    if (preview) await RequestLiveFolder(folder, refresh: true);
                    opening = OpenExplorerItem(added);
                    for (int i = 0; i < 200 && !Selected(added) && !opening.IsCompleted; i++) await Task.Delay(10);
                    check(Selected(added) && ActiveScan == live && !running.IsCompleted &&
                        File.Exists(source) == !move && File.ReadAllText(added) == "new contents",
                        name + " — Explore selects the pasted file while the original scan is still running");
                    if (changeSelection) state.Select(state.Tree.FindByPath(first));
                    if (stop) CancelScan_Click(this, null);
                }
                finally { resume.Set(); await running; }
                await opening;
                if (stop)
                    check(state.Tree == previous && !IsBusy && File.ReadAllText(added) == "new contents",
                        "stopping the scan restores the previous results and leaves the pasted file alone");
                else
                    check(Selected(changeSelection ? first : added), changeSelection
                        ? "finishing the scan respects a newer selection"
                        : name + " — the pasted file stays selected after the final scan replaces the live results");
            }
        }

        async Task<(string Report, bool Passed)> CheckLiveChanges(string scratch)
        {
            if (Directory.Exists(scratch)) throw new IOException("The history test needs a new scratch folder.");
            string first = Directory.CreateDirectory(Path.Combine(scratch, "First")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(scratch, "Second")).FullName;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "data"));
            // Exercise normal history preferences and writes, all beneath this test's new data directory.
            Settings.Disabled = false;
            Settings.Current.ReopenLastScan = false;
            Settings.Current.KeepHistory = true;
            Settings.Current.Apply();
            string earlier = Directory.CreateDirectory(Path.Combine(scratch, "Earlier")).FullName;
            ScanCache.Save(ScanEngine.Scan(new ScanOptions { Path = earlier, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
            using var resume = new ManualResetEventSlim();
            _holdHistoryPartForTest = (tree, node, path, taken) =>
            {
                if (path == first) resume.Wait(TimeSpan.FromSeconds(15));
            };
            string set = ScanSet.Canonical(new[] { first, second });
            ShowView("changes");
            var running = StartScanAsync(set, ScanMethod.Enumerate, resultView: "changes");
            var page = GetView<GrowthView>("changes");
            Button open = null;
            bool recorded, opened, reopened;
            try
            {
                while (!running.IsCompleted && (open == null || Snapshots.List(first).Count == 0))
                {
                    await Task.Delay(30);
                    open = Find<Button>(page, b => b.IsEnabled && b.ToolTip as string == first);
                }
                recorded = !running.IsCompleted && Snapshots.List(first).Count == 1 &&
                    Snapshots.List(second).Count == 0 && Snapshots.List(set).Count == 0;
                await OpenSavedScan(ScanCache.Find(earlier));
                reopened = !running.IsCompleted && ViewHost.Content is ExploreView && AppState.I.Tree?.Target == earlier;
                ShowView("changes");
                open = Find<Button>(page, b => b.IsEnabled && b.ToolTip as string == first);
                open?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                while (!running.IsCompleted && open != null && AppState.I.Tree?.Target != first) await Task.Delay(20);
                opened = !running.IsCompleted && _current == "changes" && AppState.I.Tree?.Target == first;
            }
            finally { resume.Set(); _holdHistoryPartForTest = null; }
            await running;
            SaveHistoryNow();
            bool combined = Snapshots.List(set).Count == 1 && Snapshots.List(first).Count == 1 && Snapshots.List(second).Count == 1;
            File.WriteAllBytes(Path.Combine(first, "growth.bin"), new byte[2 << 20]);
            await RescanAsync();
            SaveHistoryNow();
            await RescanAsync();
            SaveHistoryNow();
            var points = Snapshots.List(first);
            for (int wait = 0; wait < 100 && page.EarlierPointsForTest.Count < 2; wait++) await Task.Delay(20);
            async Task<bool> Lists(string file, string change, bool alone = false)
            {
                bool Listed() => page.ListedForTest.Contains(file + " " + change) && (!alone || page.ListedForTest.Length == 1);
                for (int wait = 0; wait < 100 && !Listed(); wait++) await Task.Delay(20);
                return Listed();
            }
            // (what is compared stays: still with the first scan, until the next one is picked)
            bool since = await Lists("growth.bin", "+2.00 MB") && page.ListedForTest.Length == 1;
            Find<Controls.TideChart>(page, _ => true).StepEndpoint(1);
            bool NoChanges() => Find<TextBlock>(page, text => text.IsVisible && text.Text == "No files changed.") != null;
            for (int wait = 0; wait < 100 && !NoChanges(); wait++) await Task.Delay(20);
            bool refreshed = _current == "changes" && page.EarlierPointsForTest.Count == 2 && points.Count == 3 && points[0].Files == 1 && points[2].Files == 0 && since && NoChanges();

            // a small file, then a refresh of the folder, of the folder inside it, and of the locations it belongs to: each time Disk changes names what came
            File.WriteAllBytes(Path.Combine(first, "small.txt"), new byte[28 << 10]);
            await RescanAsync();
            SaveHistoryNow();
            bool small = _current == "changes" && await Lists("small.txt", "+28.0 KB");

            string nested = Directory.CreateDirectory(Path.Combine(first, "Nested")).FullName;
            string sibling = Directory.CreateDirectory(Path.Combine(second, "Sibling")).FullName;
            File.WriteAllBytes(Path.Combine(sibling, "sibling.bin"), new byte[12 << 20]);
            await StartScanAsync(set, ScanMethod.Enumerate, resultView: "explore");
            var combinedTree = AppState.I.Tree;
            await OpenLocations("explore", first);
            ShowView("changes");
            string added = Words.Alone(Words.Get("new"));
            bool folder = await Lists("Nested", added);
            var chart = Find<Controls.TideChart>(page, _ => true);
            // The whole range starts at the first scan. Then pick the previous scan and check just the new folder.
            bool range = folder && chart?.From == 0 && chart.To == 4 && page.ListedForTest.Length == 3 &&
                page.ListedForTest.Contains("growth.bin +2.00 MB") && page.ListedForTest.Contains("small.txt +28.0 KB");
            for (int step = 0; step < 3; step++) chart?.StepEndpoint(1);
            bool previous = await Lists("Nested", added, alone: true);
            bool scoped = range && previous && chart?.From == 3 && chart.To == 4 && AppState.I.Tree == combinedTree && page.EarlierPointsForTest.Count == 4 && chart?.Points.Count == 5 &&
                chart.Points.Take(4).All(p => p.Tag is Snapshots.Moment { Scan: { } info } && info.RootPath == first) &&
                chart.Points[4].Value == combinedTree.Alloc[combinedTree.FindByPath(first)] &&
                chart.Points[4].Value < combinedTree.Alloc[combinedTree.Root];

            File.WriteAllBytes(Path.Combine(first, "with both.txt"), new byte[12 << 10]);
            await StartScanAsync(set, ScanMethod.Enumerate, resultView: "explore");
            SaveHistoryNow();
            await OpenLocations("changes", first);
            bool together = await Lists("with both.txt", "+12.0 KB");
            await OpenLocations("changes", nested);
            await RescanAsync(interactive: true);
            SaveHistoryNow();
            bool rescanned = _current == "changes" && AppState.I.Tree?.Target == nested && Snapshots.List(nested).Count == 1;
            File.WriteAllBytes(Path.Combine(nested, "inside.txt"), new byte[8 << 10]);
            await RescanAsync(interactive: true);
            SaveHistoryNow();
            bool inside = await Lists("inside.txt", "+8.00 KB");
            string why = $"{Snapshots.List(nested).Count} scans, {page.EarlierPointsForTest.Count} earlier points";
            bool passed = recorded && reopened && opened && combined && refreshed && small && scoped && together && rescanned && inside;
            return ($"History before the second location finished: {recorded}; reopened an earlier scan: {reopened}; opened the ready folder in Disk changes: {opened}; combined point saved once: {combined}; two rapid F5 points on Changes: {refreshed} (the same comparison after them: {since}); a small file is named: {small}; scoped history and current size: {scoped} (whole range: {range}, previous scan: {previous}); named after a scan of both locations: {together}; F5 records the scoped folder: {rescanned}; and names what came inside: {inside} ({string.Join(", ", page.ListedForTest)}; {why}). " +
                (passed ? "LIVE CHANGES PASSED" : "LIVE CHANGES FAILED"), passed);
        }

        async Task<string> CheckLiveTools(string scratch)
        {
            if (Directory.Exists(scratch)) throw new IOException("The live tools test needs a new folder.");
            string first = Directory.CreateDirectory(Path.Combine(scratch, "First")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(scratch, "Second")).FullName;
            string[] others = new[] { "Third", "Fourth", "Fifth" }.Select(name => Directory.CreateDirectory(Path.Combine(scratch, name)).FullName).ToArray();
            string alternate = Directory.CreateDirectory(Path.Combine(second, "Earlier request")).FullName;
            File.WriteAllText(Path.Combine(first, "shared-one.txt"), "one");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(second, "nested")).FullName, "shared-two.txt"), "two");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "data"));
            Settings.Disabled = false;
            Settings.Current.KeepHistory = true;
            Settings.Current.Apply();
            string previous = ScanSet.Canonical(new[] { first, others[0], others[1] });
            await StartScanAsync(previous, ScanMethod.Enumerate, resultView: "explore");
            // This test holds publication of a freshly read first folder. Give it an actual change,
            // so it cannot come straight from the previous selection.
            Directory.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddHours(-1));
            var explore = GetView<ExploreView>("explore");
            var search = SearchFor("shared");
            string target = ScanSet.Canonical(new[] { first, second }.Concat(others));
            using var resume = new ManualResetEventSlim();
            _holdHistoryPartForTest = (t, node, path, time) => { if (path == first) resume.Wait(TimeSpan.FromSeconds(15)); };
            var running = OpenLocations("explore", target);
            for (int i = 0; i < 25 && AppState.I.Tree.Target != target; i++) await Task.Delay(20);   // (Explore looks for saved results first)
            bool immediate = AppState.I.Tree.Target == target && ScanSet.Parts(target).All(p => ((FrameworkElement)PageLocation.Content).ToolTip.ToString().Contains(p)) && TaskPeek.IsVisible;
            bool partial, otherTool, chart, priority;
            string detail;
            try
            {
                for (int i = 0; i < 150 && (search.List.Items.Count != 1 || ActiveScan?.For(first)?.Ready == null); i++) await Task.Delay(20);
                partial = !running.IsCompleted && search.List.Items.Count == 1 && AppState.I.Tree.FindByPath(Path.Combine(first, "shared-one.txt")) >= 0;
                detail = $"search rows {search.List.Items.Count}, scan active {ActiveScan != null}";
                await OpenLocations("files", target);
                var largest = GetView<LargestFilesView>("files");
                for (int i = 0; i < 100 && largest.List.Items.Count == 0; i++) await Task.Delay(20);
                otherTool = !running.IsCompleted && largest.List.Items.Count == 1 && TaskPeek.IsVisible;
                detail += $", largest rows {largest.List.Items.Count}";
                await OpenLocations("explore", target);
                explore.ShowChart(ChartKind.Bars);
                await Dispatcher.InvokeAsync(() => UpdateLayout(), DispatcherPriority.ApplicationIdle);
                chart = !running.IsCompleted && explore.Bars.IsVisible && explore.ChartTools.IsVisible;
                detail += $", bars {explore.Bars.IsVisible}, chart toolbar {explore.ChartTools.IsVisible}";
                await _publishing;
                using var entered = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                var session = ActiveScan;
                var queued = session.For(second);
                queued.Progress = new ScanProgress { FatIndex = (metric, days, listings) =>
                {
                    entered.Set();
                    release.Wait(TimeSpan.FromSeconds(10));
                    return null;
                } };
                _publishedReady = -1;
                PublishAvailable(_progress);
                try
                {
                    for (int i = 0; i < 100 && !entered.IsSet; i++) await Task.Delay(10);
                    var stale = OpenLocations("explore", alternate);
                    string folder = Path.Combine(second, "nested");
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    await OpenLocations("files", folder);
                    await stale;
                    for (int i = 0; i < 100 && largest.List.Items.Count != 1; i++) await Task.Delay(10);
                    var liveTree = AppState.I.Tree;
                    priority = entered.IsSet && !_publishing.IsCompleted && !running.IsCompleted && _current == "files" &&
                        liveTree.GetPath(AppState.I.ExploreRoot) == folder && largest.List.Items.Count == 1 &&
                        liveTree.FindByPath(Path.Combine(folder, "shared-two.txt")) >= 0 &&
                        liveTree.FindByPath(Path.Combine(first, "shared-one.txt")) >= 0;
                    detail += $", requested nested folder shown in {watch.ElapsedMilliseconds} ms with unrelated publication blocked {priority}";
                }
                finally { release.Set(); await _publishing; queued.Progress = null; }
                await OpenLocations("explore", target);
            }
            finally { resume.Set(); _holdHistoryPartForTest = null; }
            await running;
            chart &= ViewHost.Content == explore && explore.Bars.IsVisible && !TaskPeek.IsVisible;
            for (int i = 0; i < 100 && search.List.Items.Count != 2; i++) await Task.Delay(20);
            bool final = explore.Find.Text == "shared" && search.IsVisible && search.List.Items.Count == 2 && AppState.I.Tree.Target == target;
            string outside = Directory.CreateDirectory(Path.Combine(scratch, "Outside")).FullName;
            string marker = Path.Combine(outside, "requested.txt");
            File.WriteAllText(marker, "ready");
            using var stopping = new ManualResetEventSlim();
            using var releaseOld = new ManualResetEventSlim();
            _holdHistoryPartForTest = (t, node, path, time) => { stopping.Set(); releaseOld.Wait(TimeSpan.FromSeconds(10)); };
            var oldScan = StartScanAsync(target, ScanMethod.Enumerate, forceFull: true);
            bool switched, kept;
            Task opening = Task.CompletedTask;
            try
            {
                for (int i = 0; i < 150 && !stopping.IsSet; i++) await Task.Delay(10);
                opening = OpenLocations("explore", outside);
                for (int i = 0; i < 150 && AppState.I.Tree.FindByPath(marker) < 0; i++) await Task.Delay(10);
                switched = stopping.IsSet && AppState.I.Tree.FindByPath(marker) >= 0;
                kept = _scansBehind.TryGetValue(target, out var behind) && !behind.Scan.IsCompleted && !behind.Stop.IsCancellationRequested;
                AppState.I.Trees.Remove(target);
            }
            finally { releaseOld.Set(); _holdHistoryPartForTest = null; }
            await Task.WhenAll(oldScan, opening);
            for (int i = 0; i < 300 && _scansBehind.Count > 0; i++) await Task.Delay(10);
            kept &= AppState.I.Trees.TryGetValue(target, out var beside) && beside.Files[beside.Root] >= 2;
            switched &= AppState.I.Tree.Target == outside && AppState.I.Tree.LiveSession == null;
            detail += $", new location visible while the old scan goes on {switched}, its results kept {kept}";
            // Refresh a group, then choose a different group that includes some of the same folders.
            await OpenLocations("explore", target);
            string smaller = ScanSet.Canonical(new[] { first, second });
            using var held = new ManualResetEventSlim();
            using var releaseRefresh = new ManualResetEventSlim();
            _holdHistoryPartForTest = (t, node, path, time) => { if (path == first) { held.Set(); releaseRefresh.Wait(TimeSpan.FromSeconds(10)); } };
            var refresh = RescanAsync(full: true, interactive: true);
            bool replaced;
            try
            {
                for (int i = 0; i < 150 && !held.IsSet; i++) await Task.Delay(10);
                _holdHistoryPartForTest = null;
                var old = _shownScan;
                opening = OpenLocations("explore", smaller);
                replaced = held.IsSet && old != null && old.Stop.IsCancellationRequested && _shownScan == old &&
                    !_scansBehind.ContainsKey(target) && AppState.I.Tree.Target == smaller;
            }
            finally { releaseRefresh.Set(); _holdHistoryPartForTest = null; }
            await Task.WhenAll(refresh, opening);
            replaced &= !AppState.I.IsScanning && _scansBehind.Count == 0 && AppState.I.Tree.Target == smaller &&
                AppState.I.Tree.LiveSession == null && AppState.I.Tree.Files[AppState.I.Tree.Root] == 2;
            detail += $", an overlapping group replaces the refresh and completes on its own {replaced}";
            var adaptive = await CheckDriveChanges(scratch);
            var siblings = await CheckFolderChanges(scratch);
            detail += ", " + adaptive.Detail + ", " + siblings.Detail;
            return $"All locations selected immediately: {immediate}; ready results searchable: {partial}; largest files live: {otherTool}; chart kept: {chart}; same query found both files: {final}. {detail}. " +
                (immediate && partial && otherTool && chart && final && priority && switched && kept && replaced && adaptive.Passed && siblings.Passed ? "LIVE TOOLS PASSED" : "LIVE TOOLS FAILED");
        }

        // Independent selected folders share one reader on a real drive. Count every start, including a
        // sibling with a common name prefix, and compare the combined results with an explicit refresh.
        async Task<(bool Passed, string Detail)> CheckFolderChanges(string scratch)
        {
            var paths = new[] { "Photos", "Photos old", "Audio", "Video" }
                .Select(name => Directory.CreateDirectory(Path.Combine(scratch, name)).FullName).ToArray();
            foreach (string path in paths) File.WriteAllText(Path.Combine(path, "one.txt"), "one");
            string nested = Directory.CreateDirectory(Path.Combine(paths[0], "nested")).FullName;
            var reads = new int[paths.Length];
            bool Check(params int[] expected)
            {
                bool match = reads.SequenceEqual(expected);
                Array.Clear(reads, 0, reads.Length);
                return match;
            }
            try
            {
                ScanEngine.StartedForTests = path =>
                {
                    int i = Array.IndexOf(paths, path);
                    if (i >= 0) Interlocked.Increment(ref reads[i]);
                };
                await StartScanAsync(paths[0], forceFull: true, resultView: "explore");
                await OpenLocations("explore", ScanSet.Canonical(paths.Take(3)));
                bool first = Check(0, 1, 1, 0) && AppState.I.Tree.FindByPath(nested) >= 0;
                await OpenLocations("explore", ScanSet.Canonical(paths));
                bool added = Check(0, 0, 0, 1);
                string file = Path.Combine(nested, "new.txt");
                File.WriteAllText(file, "two");
                await RescanAsync(changed: new[] { file });
                bool targeted = Check(1, 0, 0, 0) && AppState.I.Tree.FindByPath(file) >= 0;
                string moved = Path.Combine(paths[2], "moved.txt");
                File.Move(file, moved);
                await RescanAsync(changed: new[] { file, moved });
                bool both = Check(1, 0, 1, 0) && AppState.I.Tree.FindByPath(file) < 0 && AppState.I.Tree.FindByPath(moved) >= 0;
                Directory.Move(paths[1], paths[1] + " replaced");
                Directory.CreateDirectory(paths[1]);
                string replacement = Path.Combine(paths[1], "different.txt");
                File.WriteAllText(replacement, "different");
                await RescanAsync(changed: new[] { paths[3] });
                var after = AppState.I.Tree;
                bool replaced = Check(0, 1, 0, 1) && after.FindByPath(replacement) >= 0;
                await RescanAsync(interactive: true);
                bool full = Check(1, 1, 1, 1) && after.CheckStructure() == "" &&
                    Cli.RefreshCheck.Compare(new System.Text.StringBuilder(), after, AppState.I.Tree, excuseLaterChanges: false);
                await RescanAsync(changed: new[] { scratch });
                bool parent = Check(1, 1, 1, 1);
                return (first && added && targeted && both && replaced && full && parent,
                    $"same drive: single to three {first}, add one {added}, nested change {targeted}, move {both}, replacement {replaced}, matches F5 {full}, parent {parent}");
            }
            finally { ScanEngine.StartedForTests = null; }
        }

        // Each sample folder stands for a different drive. Hold the fifth while the set grows and shrinks.
        async Task<(bool Passed, string Detail)> CheckDriveChanges(string scratch)
        {
            var paths = Enumerable.Range(1, 7).Select(i => Directory.CreateDirectory(Path.Combine(scratch, "Drive " + i)).FullName).ToArray();
            foreach (string path in paths) File.WriteAllText(Path.Combine(path, "one.txt"), "one");
            string left = Directory.CreateDirectory(Path.Combine(paths[0], "source")).FullName;
            string right = Directory.CreateDirectory(Path.Combine(paths[5], "target")).FullName;
            string sibling = Directory.CreateDirectory(Path.Combine(paths[0], "unrelated")).FullName;
            string five = ScanSet.Canonical(paths.Take(5)), seven = ScanSet.Canonical(paths);
            var reads = new int[7];
            bool journal = Settings.Current.JournalRefresh;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var release = new ManualResetEventSlim();
            async Task<bool> Until(Func<bool> ready)
            {
                for (int i = 0; i < 250 && !ready(); i++) await Task.Delay(10);
                return ready();
            }
            try
            {
                ScanEngine.DriveForTests = path => path + "\\";
                ScanEngine.StartedForTests = path =>
                {
                    int i = Array.IndexOf(paths, path);
                    if (i >= 0 && Interlocked.Increment(ref reads[i]) == 1 && i >= 4) release.Wait(15_000);
                };
                var first = StartScanAsync(five, forceFull: true, resultView: "explore");
                bool ready = await Until(() => ActiveScan?.Parts.Count(p => p.Ready != null) == 4 && reads[4] == 1);
                var fifth = ActiveScan?.For(paths[4]);
                var complete = ActiveScan?.For(paths[0])?.Ready;
                var added = OpenLocations("explore", seven);
                bool more = await Until(() => ActiveScan?.Target == seven && reads[5] > 0 && reads[6] > 0);
                more &= ActiveScan?.For(paths[4]) == fifth && complete != null && ActiveScan?.For(paths[0])?.Ready == complete;
                var removed = ActiveScan?.For(paths[6]);
                var reduced = OpenLocations("explore", five);
                bool fewer = await Until(() => ActiveScan?.Target == five && AppState.I.Tree.Target == five);
                fewer &= ActiveScan?.For(paths[4]) == fifth && ActiveScan?.For(paths[0])?.Ready == complete;
                release.Set();
                await Task.WhenAll(first, added, reduced);
                var current = AppState.I.Tree;
                bool exact = reads.All(n => n == 1) && current.Target == five && current.Files[current.Root] == 5 &&
                    current.CheckStructure() == "" && current.FindByPath(paths[6]) < 0 && removed?.Ready == null && _scansBehind.Count == 0;
                string detail = $"5 to 7 to 5 in {clock.ElapsedMilliseconds} ms, ready {ready}, expanded {more}, reduced {fewer}, read counts {string.Join(",", reads)}, exact {exact}";
                Array.Clear(reads, 0, reads.Length);
                await OpenLocations("explore", seven);
                current = AppState.I.Tree;
                bool expanded = reads.SequenceEqual(new[] { 0, 0, 0, 0, 0, 1, 1 }) && current.Target == seven &&
                    current.Files[current.Root] == 7 && current.CheckStructure() == "";
                detail += $", expanding finished set {expanded} ({string.Join(",", reads)})";
                bool changed = true;
                foreach (bool enabled in new[] { false, true })
                {
                    Settings.Current.JournalRefresh = enabled;
                    string addedFile = Path.Combine(paths[1], "new " + enabled);
                    File.WriteAllText(addedFile, "two");
                    Array.Clear(reads, 0, reads.Length);
                    await RescanAsync(changed: new[] { addedFile });
                    current = AppState.I.Tree;
                    changed &= reads.SequenceEqual(new[] { 0, 1, 0, 0, 0, 0, 0 }) && current.FindByPath(addedFile) >= 0 &&
                        current.Target == seven && current.Files[current.Root] == (enabled ? 9 : 8) && current.CheckStructure() == "";
                    detail += $", journal {enabled} after tool ({string.Join(",", reads)})";
                }
                string from = Path.Combine(left, "test.txt"), to = Path.Combine(right, "test.txt");
                File.WriteAllText(from, "moved");
                await RescanAsync(changed: new[] { left });
                string outside = Path.Combine(sibling, "other.txt");
                File.WriteAllText(outside, "outside");
                File.Move(from, to);
                Array.Clear(reads, 0, reads.Length);
                RefreshAfterFileChanges(new[] { from, to });
                bool done = await Until(() => !_takingChanges);
                current = AppState.I.Tree;
                bool patched = done && reads.SequenceEqual(new[] { 1, 0, 0, 0, 0, 1, 0 }) &&
                    current.RefreshFolders == 2 && current.FindByPath(from) < 0 && current.FindByPath(to) >= 0 &&
                    current.FindByPath(outside) < 0 && current.Files[current.Root] == 10 && current.CheckStructure() == "";
                detail += $", pending {!done}, reads {string.Join(",", reads)}, folders {current.RefreshFolders}, " +
                    $"old {current.FindByPath(from)}, new {current.FindByPath(to)}, unrelated {current.FindByPath(outside)}, files {current.Files[current.Root]}";
                Array.Clear(reads, 0, reads.Length);
                RefreshBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool manual = await Until(() => !AppState.I.IsScanning && !_quietUpdate && AppState.I.Tree.FindByPath(outside) >= 0);
                manual &= reads.All(n => n == 1) && AppState.I.Tree.Files[AppState.I.Tree.Root] == 11;
                detail += $", only two folders after move {patched}, F5 finds other file {manual}";
                changed &= patched && manual;
                File.Delete(outside);
                File.Delete(to);
                Array.Clear(reads, 0, reads.Length);
                await RescanAsync(full: true, interactive: true);
                bool full = reads.All(n => n == 1) && AppState.I.Tree.Files[AppState.I.Tree.Root] == 9;
                // A background refresh displays the earlier results while it checks. Changing that group must also keep a paused reader.
                Array.Clear(reads, 0, reads.Length);
                using var resume = new ManualResetEventSlim();
                ScanEngine.StartedForTests = path =>
                {
                    int i = Array.IndexOf(paths, path);
                    if (i >= 0 && Interlocked.Increment(ref reads[i]) == 1 && i == 4) resume.Wait(15_000);
                };
                var check = RescanAsync(interactive: true);
                bool checking = await Until(() => ActiveScan?.Parts.Count(p => p.Ready != null) == 6 && reads[4] == 1);
                var held = ActiveScan?.For(paths[4]);
                var pause = _progress?.Pause;
                PauseScan.IsChecked = true;
                var shrink = OpenLocations("explore", five);
                bool paused;
                try
                {
                    paused = await Until(() => ActiveScan?.Target == five);
                    paused &= pause?.Paused == true && _progress?.Pause == pause && ActiveScan?.For(paths[4]) == held;
                }
                finally
                {
                    PauseScan.IsChecked = false;
                    pause?.Set(false);
                    resume.Set();
                }
                await Task.WhenAll(check, shrink);
                bool resumed = reads.All(n => n == 1) && AppState.I.Tree.Target == five && AppState.I.Tree.Files[AppState.I.Tree.Root] == 7;
                detail += $", full refresh {full}, regular refresh {checking}, pause kept {paused}, resumed {resumed}";
                // The same seven locations on Overview. One scan owns one tab, even with live results in Explore.
                var made = HomeView.FakeDrives;
                using var finish = new ManualResetEventSlim();
                bool overview;
                try
                {
                    HomeView.FakeDrives = paths.Select((p, i) => new VolumeInfo { Root = p, Letter = (char)('Q' + i), Kind = DriveKind.Fixed,
                        IsReady = true, TotalBytes = 1L << 30, FreeBytes = 1L << 29 }).ToList();
                    ShowView("home");
                    var home = GetView<HomeView>("home");
                    if (!await Until(() => home.LocalTarget == seven)) throw new IOException("Expected seven sample locations on Overview.");
                    ScanEngine.StartedForTests = path => { if (path == paths[4]) finish.Wait(15_000); };
                    home.ScanAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    overview = await Until(() => ActiveScan?.Target == seven) && _current == "home" && PageLocation.Content == null &&
                        Loading.GetPending(NavHome) == 1 && Loading.GetPending(NavExplore) == 0;
                    finish.Set();
                    overview &= await Until(() => !AppState.I.IsScanning && !_quietUpdate && AppState.I.Tree.Target == seven) &&
                        _current == "home" && Loading.GetPending(NavHome) == 0 && Loading.GetPending(NavExplore) == 0;
                    detail += $", scan stayed on Overview with one badge {overview}";
                    bool regular = Answer("F5", false, false, false) && _quietUpdate;
                    await _quietFinished;
                    Array.Clear(reads, 0, reads.Length);
                    finish.Reset();
                    ScanEngine.StartedForTests = path =>
                    {
                        int i = Array.IndexOf(paths, path);
                        if (i >= 0 && Interlocked.Increment(ref reads[i]) == 1 && i == 4) finish.Wait(15_000);
                    };
                    bool accepted = Answer("Ctrl+F5", false, false, false);
                    bool hard = accepted && await Until(() => AppState.I.IsScanning && !_quietUpdate && reads[4] == 1);
                    finish.Set();
                    hard &= await Until(() => !AppState.I.IsScanning && !_quietUpdate) && _current == "home" && AppState.I.Tree.Target == seven &&
                        reads.All(n => n == 1);
                    detail += $", F5 refresh {regular}, Ctrl+F5 full scan {hard} (accepted {accepted}, page {_current}, reads {string.Join(",", reads)})";
                    overview &= regular && hard;
                    ShowView("explore");
                }
                finally { finish.Set(); HomeView.FakeDrives = made; }
                return (ready && more && fewer && exact && expanded && changed && full && checking && paused && resumed && overview, detail);
            }
            finally
            {
                release.Set();
                Settings.Current.JournalRefresh = journal;
                ScanEngine.StartedForTests = null;
                ScanEngine.DriveForTests = null;
            }
        }

        /// <summary>Runs the mode the command line asks for, if any; true when it did (the window then closes).</summary>
        async Task<bool> RunTestModeAsync(string scan)
        {
            if (Arg("--render") != null || Arg("--render-all") != null)
            {
                await RenderToPng();
                return true;
            }
            if (!string.IsNullOrEmpty(scan) && Arg("--scan-test") != null)
            {
                if (Arg("--activity-test") is string activityScratch)
                {
                    File.WriteAllText(Arg("--scan-test"), await CheckScanActivity(activityScratch));
                    BackgroundTasks.Exit();
                    return true;
                }
                if (Arg("--interrupt-test") is string interruptScratch)
                {
                    File.WriteAllText(Arg("--scan-test"), await CheckRefreshDuringScan(interruptScratch));
                    Close();
                    return true;
                }
                if (Arg("--explore-controls-test") != null)
                {
                    if (await CheckExploreControls(Arg("--scan-test"))) Close();
                    else Application.Current.Shutdown(1);
                    return true;
                }
                if (Arg("--tree-times") != null)
                {
                    File.WriteAllText(Arg("--scan-test"), await TimeExploreRows());
                    Close();
                    return true;
                }
                if (Arg("--location-test") is string locationScratch)
                {
                    File.WriteAllText(Arg("--scan-test"), await CheckLocationSwitch(locationScratch));
                    Close();
                    return true;
                }
                if (Arg("--history-test") is string scratch)
                {
                    var check = await CheckLiveChanges(scratch);
                    File.WriteAllText(Arg("--scan-test"), check.Report);
                    if (check.Passed) Close();
                    else Application.Current.Shutdown(1);
                    return true;
                }
                if (Arg("--live-tools-test") is string toolScratch)
                {
                    File.WriteAllText(Arg("--scan-test"), await CheckLiveTools(toolScratch));
                    Close();
                    return true;
                }
                // a real scan through the window, then where the time went
                if (Arg("--no-journal-refresh") != null) Settings.Current.JournalRefresh = false;
                string warmed = await WarmUpForTest();
                var running = StartScanAsync(scan, Arg("--time-f5") == "standard" ? ScanMethod.Enumerate : ScanMethod.Auto);
                string browseReport = warmed.Length > 0 ? "\n" + warmed : "";
                bool scanPassed = true;
                if (Arg("--browse-test") != null)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var browser = ViewHost.Content as ExploreView;
                    var state = AppState.I;
                    bool footer = TaskPeek.IsVisible && ScanFooter.Visibility == Visibility.Visible && BusyOverlay.Visibility != Visibility.Visible;
                    string openedFolder = null;
                    if (Arg("--browse-folder") is string chosen)
                    {
                        await OpenLocations("explore", chosen);
                        if (string.Equals(state.Tree?.GetPath(state.Folder), chosen, StringComparison.OrdinalIgnoreCase)) openedFolder = chosen;
                        else throw new InvalidOperationException("The requested folder did not open: " + chosen);
                    }
                    while (!running.IsCompleted && openedFolder == null)
                    {
                        var tree = state.Tree;
                        // A folder in a shallow listing may really be empty. Exercise a folder with contents.
                        int child = tree.Children(tree.Root).FirstOrDefault(n => tree.IsDir(n) &&
                                !tree.Has(n, NodeFlags.Junction | NodeFlags.Denied) && HasFilesToBrowse(tree.GetPath(n)));
                        if (child != tree.Root && child > 0)
                        {
                            openedFolder = tree.GetPath(child);
                            ShowScanLocation("explore", tree, openedFolder, chooseRoot: false);
                        }
                        else await Task.Delay(25);
                    }
                    long opened = watch.ElapsedMilliseconds;
                    while (!running.IsCompleted && state.Tree.ChildCount[state.Folder] == 0) await Task.Delay(25);
                    bool live = !running.IsCompleted && browser != null && state.Tree.ChildCount[state.Folder] > 0 && openedFolder != ActiveScan?.Target;
                    long listed = watch.ElapsedMilliseconds;
                    ShowView("home");
                    bool home = ViewHost.Content is HomeView && TaskPeek.IsVisible;
                    ShowView("settings");
                    // the status line names the scan on every page
                    bool settings = _current == "settings" && !ScanFooter.IsVisible && TaskPeek.IsVisible && ((string)PeekOpen.Content).StartsWith(ScanTitle.Text, StringComparison.Ordinal);
                    BrowseScan_Click(this, null);
                    bool returned = ViewHost.Content == browser && state.Tree.GetPath(state.Folder) == openedFolder;
                    bool cancel = Arg("--browse-test") == "cancel", stay = Arg("--browse-test") == "stay";
                    if (stay) ShowView("settings");
                    if (cancel) CancelScan_Click(this, null);
                    await running;
                    var result = AppState.I.Tree;
                    bool kept = cancel ? result == null && _current == "home" && !AppState.I.IsScanning && AppState.I.Trees.Count == 0
                        : result != null && result.FindByPath(openedFolder) == AppState.I.Folder && (stay ? _current == "settings" : ViewHost.Content is ExploreView);
                    scanPassed = footer && live && home && settings && returned && kept;
                    browseReport = $"\nLive browse: footer {footer}, opened {opened} ms, contents {listed} ms, during scan {live}, Overview {home}, Settings {settings}, returned {returned}, final page and scan {kept}. " +
                        (scanPassed ? "LIVE BROWSE PASSED" : "LIVE BROWSE FAILED");
                }
                await running;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(300);
                var t = AppState.I.Tree;
                string report = (t == null ? "no scan" : $"{t.RootPath}: {t.Files[t.Root]:N0} files, {t.Count:N0} entries; {_scanTimings}") +
                                browseReport + Environment.NewLine + string.Join(Environment.NewLine, t?.Notes ?? new List<string>());
                if (t == null && (Arg("--browse-test") != "cancel" || Arg("--time-f5") != null || Arg("--add-location-test") != null || Arg("--repeat-scan") != null)) scanPassed = false;
                if (t != null && Arg("--time-f5") != null)
                {
                    report += $"\nAdministrator: {Elevation.IsAdministrator}; full scan method: {t.ScanMethod}";
                    File.WriteAllText(Arg("--scan-test"), report);
                    for (int pass = 1; pass <= 3; pass++)
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        await RescanAsync(interactive: true);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var current = AppState.I.Tree;
                        report += $"\nF5 #{pass}: {watch.ElapsedMilliseconds:N0} ms to paint; {ToastSaid}\n" +
                                  $"{current.RefreshNote} ({current.Files[current.Root]:N0} files, {current.ScanMethod}, {current.DeniedCount:N0} folders not read)";
                    }
                }
                if (t != null && Arg("--add-location-test") is string extra)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    await StartScanAsync(ScanSet.Canonical(new[] { t.Target, extra }));
                    var combined = AppState.I.Tree;
                    bool reused = combined.IsSet && combined.Notes.Any(n => n.Contains("checked against the change journal"));
                    scanPassed &= reused;
                    report += $"\nExpanded selection: {watch.ElapsedMilliseconds:N0} ms. " +
                        string.Join("\n", combined.Notes) + (reused ? "\nDRIVE REUSE PASSED" : "\nDRIVE REUSE FAILED");
                }
                if (t != null && Arg("--repeat-scan") != null)
                {
                    t = AppState.I.Tree; // --time-f5 may have replaced the scan shown since the first pass
                    ShowView("home");
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var repeat = StartScanAsync(t.Target);
                    bool usable = _current == "explore" && ReferenceEquals(AppState.I.Tree, t) &&
                                  ViewHost.Content is ExploreView && BusyOverlay.Visibility != Visibility.Visible &&
                                  Refreshes && TaskPeek.IsVisible && ScanFooter.Visibility == Visibility.Visible && UpdatingChip.Visibility == Visibility.Collapsed;
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    long shown = watch.ElapsedMilliseconds;
                    await repeat;
                    var checkedTree = AppState.I.Tree;
                    bool finished = !_quietUpdate && ScanFooter.Visibility == Visibility.Collapsed && checkedTree != null && (checkedTree != t || t.RefreshNote.Length > 0);
                    scanPassed &= usable && finished;
                    report += $"\nRepeat: previous results painted at {shown} ms; check finished at {watch.ElapsedMilliseconds} ms. " +
                              (usable && finished ? "REPEAT PASSED" : $"REPEAT FAILED (usable {usable}, finished {finished})") +
                              "\n" + string.Join("\n", checkedTree?.Notes ?? new List<string>());
                }
                File.WriteAllText(Arg("--scan-test"), report);
                if (scanPassed) Close();
                else Application.Current.Shutdown(1);
                return true;
            }
            if (string.IsNullOrEmpty(scan) && Arg("--reopen-test") != null)
            {
                // the real start-up path (open the saved scan, bring it up to date), then how long it took, and the
                // longest the window could not respond meanwhile (a timer that should tick every 10 ms)
                FullUpdateForTest = Arg("--full") != null;
                // how long the start itself took: from the process being made (the runtime and WPF loading included)
                // to the window being there, and to the page being drawn with nothing left to do
                var me = System.Diagnostics.Process.GetCurrentProcess();
                double loadedMs = (DateTime.Now - me.StartTime).TotalMilliseconds, firstFrameMs = 0;
                ContentRendered += (s, e) => firstFrameMs = (DateTime.Now - me.StartTime).TotalMilliseconds;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string report;
                bool passed = true;
                double worst = 0, worstAt = 0, worstWarming = 0;
                int stalls = 0;
                double lastTick = StartClock.Elapsed.TotalMilliseconds;   // the same clock as the marks
                int lastGen2 = GC.CollectionCount(2);
                var pauses = new List<string>();
                var watch = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(10) };
                watch.Tick += (s, e) =>
                {
                    double now = StartClock.Elapsed.TotalMilliseconds, gap = now - lastTick;
                    int gen2 = GC.CollectionCount(2);
                    if (gap > 100)
                    {
                        stalls++;
                        pauses.Add($"{gap:N0} ms at {lastTick:N0} ms{(gen2 > lastGen2 ? $" ({gen2 - lastGen2} full garbage collection)" : "")}");
                    }
                    lastGen2 = gen2;
                    if (gap > worst) { worst = gap; worstAt = lastTick; }
                    if (WarmUp.Started && !WarmUp.Done) worstWarming = Math.Max(worstWarming, gap);
                    lastTick = now;
                };
                watch.Start();
                if (Arg("--stalls") != null) _stalls = new Cli.Stalls { Doing = "the start" };
                try
                {
                    await OpenLastScanAtStartup();
                    if (AppState.I.Tree == null) StartWarmUp();   // (as OnLoaded does)
                    while (_refreshing) await Task.Delay(50);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    double idleMs = (DateTime.Now - me.StartTime).TotalMilliseconds;
                    var t = AppState.I.Tree;
                    report = t == null ? "no saved scan was opened"
                        : $"opened {t.RootPath}: {t.Files[t.Root]:N0} files, {t.Dirs[t.Root]:N0} folders; on screen after {_shownAfterMs:N0} ms, {(t.FromCache ? "saved results ready" : "up to date")} after {sw.ElapsedMilliseconds:N0} ms; " +
                          $"refreshes since full scan: {t.RefreshCount}; from cache flag: {t.FromCache}; {t.ScanMethod}; view: {_current}" + Environment.NewLine +
                          $"toast: {ToastSaid}" + Environment.NewLine + $"status: {StatusLeft.Text} {StatusTook.Text}{DrivesTook.Text}" + Environment.NewLine +
                          $"longest the window could not respond: {worst:N0} ms (from {worstAt:N0} ms); pauses over 100 ms: {stalls}: {string.Join("; ", pauses)}" + Environment.NewLine +
                          $"full garbage collections: {GC.CollectionCount(2)}; marks: {string.Join(", ", StartMarks)}";
                    me.Refresh();
                    report += Environment.NewLine + $"start: window there {loadedMs:N0} ms after the process was made, first frame after {firstFrameMs:N0} ms, page drawn and idle after {idleMs:N0} ms; " +
                              $"managed {GC.GetTotalMemory(false) / 1048576.0:N1} MB, private {me.PrivateMemorySize64 / 1048576.0:N1} MB, working set {me.WorkingSet64 / 1048576.0:N1} MB, " +
                              $"{AppDomain.CurrentDomain.GetAssemblies().Length} assemblies loaded" + Environment.NewLine +
                              $"Overview drive discovery started: {GetView<HomeView>("home").StartedDriveDiscovery}";
                    // the code compiled ahead once the page was drawn (WarmUp), and how the window answered meanwhile
                    var warming = System.Diagnostics.Stopwatch.StartNew();
                    while (WarmUp.Started && !WarmUp.Done && warming.ElapsedMilliseconds < 60000) await Task.Delay(50);
                    report += Environment.NewLine + (WarmUp.Started
                        ? $"warm-up: {WarmUp.Compiled:N0} methods compiled in {WarmUp.BusyMs:N0} ms of the window's time; the longest the window could not respond meanwhile: {worstWarming:N0} ms; " +
                          $"longest slice {WarmUp.LongestSliceMs:N0} ms"
                        : "warm-up: not started");
                    if (Arg("--list-times") != null) report += Environment.NewLine + await ListTimes();
                    string openings = Arg("--record-openings");
                    if (openings != null) Cli.OpeningsList.Begin();
                    if (Arg("--page-times") != null) report += Environment.NewLine + await PageTimes();
                    if (Arg("--first-steps") is string steps) report += Environment.NewLine + await FirstSteps(steps);
                    if (openings != null) Cli.OpeningsList.End(openings);
                    if (Arg("--tasks-at-random") is string any) report += Environment.NewLine + await TasksAtRandom(any, Arg("--scan-also").Split('|'));
                    if (Arg("--several-tasks") is string own) report += Environment.NewLine + await SeveralTasks(own, Arg("--scan-also").Split('|'));
                    if (Arg("--typing-times") is string boxes)
                    {
                        var typing = await TypingTimes(boxes);
                        report += Environment.NewLine + typing.Report;
                        passed = typing.Passed;
                    }
                    if (Arg("--memory") != null)
                    {
                        long wsBefore = UI.Controls.MemoryReadout.Read(out _), heapBefore = GC.GetTotalMemory(false);
                        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                        long heapAfter = GC.GetTotalMemory(true), wsAfter = UI.Controls.MemoryReadout.Read(out _);
                        var large = new List<KeyValuePair<long, string>>();
                        FindPath(new object(), large, 1 << 18);
                        report += Environment.NewLine + $"memory: private working set {wsBefore / 1048576.0:N1} MB, managed {heapBefore / 1048576.0:N1} MB; after a full collection {wsAfter / 1048576.0:N1} MB and {heapAfter / 1048576.0:N1} MB live; " +
                                  $"native arenas {NativeArena.LiveCount} ({NativeArena.LiveBytes / 1048576.0:N1} MB mapped, {NativeArena.LiveFileBackedBytes / 1048576.0:N1} MB file-backed); " +
                                  $"collections {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}; arrays of 256 KB or more: {large.Sum(l => l.Key) / 1048576.0:N1} MB in {large.Count}";
                        foreach (var l in large.OrderByDescending(l => l.Key).Take(40)) report += Environment.NewLine + $"    {l.Key / 1048576.0,6:N1} MB  {l.Value}";
                    }
                }
                catch (Exception ex) { passed = false; report = "FAILED: " + ex; }
                if (_stalls != null) report += Environment.NewLine + _stalls.Report();
                File.WriteAllText(Arg("--reopen-test"), report);
                if (passed) Close();
                else Application.Current.Shutdown(1);
                return true;
            }
            if (string.IsNullOrEmpty(scan) && (Arg("--tray-test") ?? Arg("--schedule-test")) is string trayReport)
            {
                string report = null;
                bool tray = Arg("--tray-test") != null;
                // a program that ends before its report is written says so, and where it was told to
                string closed = "with its window open";
                Closed += (s, e) => closed = $"with its window, closed (stays in the notification area: {BackgroundTasks.KeepsRunning})" + Environment.NewLine + Environment.StackTrace;
                Application.Current.Exit += (s, e) =>
                {
                    if (report?.TrimEnd().EndsWith(tray ? "TRAY TEST PASSED" : "SCHEDULE TEST PASSED", StringComparison.Ordinal) != true)
                        e.ApplicationExitCode = 1;
                    if (report == null) File.WriteAllText(trayReport, "FAILED: the program ended before the test did, " + closed);
                };
                try { report = await (tray ? TrayTest() : ScheduleTest(trayReport)); }
                catch (Exception ex) { report = "FAILED: " + ex; }
                File.WriteAllText(trayReport, report);
                BackgroundTasks.Exit();
                return true;
            }
            return false;
        }

        /// <summary>--reopen-test with --list-times: Largest files put in the order of each column, and the other pages opened, with
        /// the saved scan; how long each took until its rows were there, and what the program holds after it.</summary>
        async Task<string> ListTimes()
        {
            var lines = new List<string>();
            async Task Step(string name, Action act, Func<bool> ready = null)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                act();
                while (ready != null && !ready() && clock.ElapsedMilliseconds < 120000) await Task.Delay(5);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var me = System.Diagnostics.Process.GetCurrentProcess();
                lines.Add($"{name,-34} {clock.ElapsedMilliseconds,7:N0} ms   private {me.PrivateMemorySize64 / 1048576,6:N0} MB, managed {GC.GetTotalMemory(false) / 1048576,6:N0} MB");
            }
            var files = GetView<LargestFilesView>("files");
            await Step("open files", () => ShowView("files"), () => files.IsReady);
            foreach (string key in new[] { "name", "name", "folder", "folder", "age", "age", "type", "type", "size", "size", "name", "size" })
                await Step("sort by " + key, () => files.SortForTest(key), () => files.IsReady);
            foreach (string page in new[] { "types", "changes", "home", "explore", "files" })
                await Step("open " + page, () => ShowView(page), page == "types" ? () => ((FileTypesView)GetView("types")).IsReady : page == "files" ? () => files.IsReady : (Func<bool>)null);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            await Step("after a full collection", () => { });
            return string.Join(Environment.NewLine, lines);
        }

        /// <summary>--reopen-test with --page-times: every page opened by its name and opened again, with the saved scan: how long until
        /// it is drawn, until nothing on it is loading any more, and the longest time the window gave no answer.</summary>
        Cli.Stalls _stalls;
        async Task<string> PageTimes()
        {
            var lines = new List<string> { $"rendering tier {System.Windows.Media.RenderCapability.Tier >> 16}", $"{"page",-12} {"drawn",8} {"filled",8} {"frozen",8}   {"again: drawn",12} {"filled",8} {"frozen",8}" };
            async Task<string> Open(string page)
            {
                if (_stalls != null) _stalls.Doing = page;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                long last = 0, frozen = 0;
                int collected = GC.CollectionCount(2);
                string where = "";
                var beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
                beat.Tick += (s, e) =>
                {
                    long now = clock.ElapsedMilliseconds;
                    int full = GC.CollectionCount(2) - collected;
                    collected += full;
                    if (now - last > frozen) (frozen, where) = (now - last, now - last < 60 ? "" : $" (from {last:N0} ms{(full > 0 ? ", " + full + " full collections" : "")})");
                    last = now;
                };
                beat.Start();
                ShowView(page);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                long drawn = clock.ElapsedMilliseconds, filled = 0;
                for (int calm = 0; calm < 12 && clock.ElapsedMilliseconds < 60000; calm++)   // (what a page starts only once it is drawn counts too)
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (calm == 0) filled = clock.ElapsedMilliseconds;
                    if (HasActiveWork) calm = -1;
                    await Task.Delay(10);
                }
                beat.Stop();
                return $"{drawn,8:N0} {filled,8:N0} {frozen,8:N0}{where}";
            }
            await Task.Delay(4000);
            foreach (string page in new[] { "files", "types", "changes", "home", "explore", "rename", "copy", "commander", "delete", "dupes", "clean", "apps", "drives", "recover", "log", "scans", "errors", "notifications", "settings", "about" })
            {
                string first = await Open(page);
                await Open(page == "explore" ? "about" : "explore");
                lines.Add($"{page,-12} {first}   {"",4}{await Open(page)}");
            }
            // the files of one kind on the map: among all others, and alone
            ShowView("files");
            GetView<LargestFilesView>("files").ShowExtension("jpg");
            await Task.Delay(3000);
            if (V.All<Controls.MapPane>(ViewHost).FirstOrDefault() is { } map)
                foreach (bool rest in new[] { false, true, false, true, false })
                {
                    await Task.Delay(rest ? 200 : 3500);   // (the second time what the folders hold is still known, after three seconds not)
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    map.RestForTest = rest;
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                    lines.Add($"map of .jpg {(rest ? "among all" : "alone")}: {clock.Elapsed.TotalMilliseconds:0.0} ms");
                }
            return string.Join(Environment.NewLine, lines);
        }

        static bool HasFilesToBrowse(string path)
        {
            try { return Directory.EnumerateFileSystemEntries(path).Any(); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// The notification-area round trip through the real code: open the saved scan, close the window (it hides
        /// and lets go of the scan), check the drive with the window closed, open the window again.  Settings are the
        /// test's own (SPACETIDE_DATA); the icon shows by the clock for the few seconds this takes.
        /// </summary>
        /// <summary>Test aid: the chain of fields from a root (a static field, this window, the application) to an object;
        /// on the way, every array of <paramref name="largeFrom"/> bytes or more goes into <paramref name="large"/>.</summary>
        string FindPath(object target, List<KeyValuePair<long, string>> large = null, long largeFrom = 1 << 20, IEnumerable<KeyValuePair<string, WeakReference>> dropped = null)
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var seen = new HashSet<object>(new RefEq());
            var queue = new Queue<(object Obj, string Path)>();
            void Push(object o, string p) { if (o != null && !(o is string) && !o.GetType().IsPrimitive && !(o is System.Reflection.Pointer) && seen.Add(o)) queue.Enqueue((o, p)); }
            Push(this, "MainWindow");
            Push(Application.Current, "Application");
            foreach (var asm in new[] { typeof(MainWindow).Assembly, typeof(Window).Assembly, typeof(System.Windows.Threading.Dispatcher).Assembly })
                foreach (var type in asm.GetTypes())
                {
                    if (type.ContainsGenericParameters) continue;
                    foreach (var f in type.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    {
                        try { if (!f.FieldType.IsPrimitive) Push(f.GetValue(null), type.Name + "." + f.Name); } catch { }
                    }
                }
            // (last: pages that were let go of and that something still running holds, which no field leads to)
            if (dropped != null) foreach (var page in dropped) Push(page.Value.Target, "the dropped page " + page.Key);
            int visited = 0;
            while (queue.Count > 0 && visited++ < 3000000)
            {
                var (o, p) = queue.Dequeue();
                if (ReferenceEquals(o, target)) return p;
                if (o is Array arr)
                {
                    // on the way, for "what is still held": every array of a megabyte or more, with how it is reached
                    var of = arr.GetType().GetElementType();
                    if (large != null)
                    {
                        long bytes = 0;
                        try { bytes = !of.IsValueType ? (long)arr.Length * IntPtr.Size : of.IsPrimitive ? Buffer.ByteLength(arr) : (long)arr.Length * System.Runtime.InteropServices.Marshal.SizeOf(of); } catch { }
                        if (bytes >= largeFrom) large.Add(new KeyValuePair<long, string>(bytes, p + "<" + of.Name + "[" + arr.Length + "]>"));
                    }
                    if (of.IsPrimitive) continue;
                    int i = 0;
                    foreach (var e in arr) { Push(e, p + "[" + i + "]"); if (++i > 20000) break; }
                    continue;
                }
                for (var ty = o.GetType(); ty != null; ty = ty.BaseType)
                    foreach (var f in ty.GetFields(flags | System.Reflection.BindingFlags.DeclaredOnly))
                    {
                        if (f.FieldType.IsPrimitive || f.FieldType.IsPointer) continue;
                        try { var v = f.GetValue(o); Push(v, p + "." + f.Name + (v == null ? "" : "<" + v.GetType().Name + ">")); } catch { }
                    }
            }
            return "not found from the roots searched (" + visited + " objects)";
        }

        sealed class RefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        /// <summary>Test aid: a click on a list's column header, raised the way a mouse click raises it.</summary>
        static void ClickHeader(ListView list, GridViewColumn column)
        {
            foreach (var h in Descendants<GridViewColumnHeader>(list))
                if (ReferenceEquals(h.Column, column))
                {
                    h.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, h));
                    return;
                }
        }

        /// <summary>The area a part covers, from the edge the other one begins at.  (A corner of its own would be the wrong
        /// one where the two run different ways, as a Latin name does on a page from right to left.)</summary>
        internal static Rect Area(FrameworkElement part, Visual within) =>
            part.TransformToVisual(within).TransformBounds(new Rect(part.RenderSize));

        internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T t) yield return t;
                foreach (var d in Descendants<T>(c)) yield return d;
            }
        }

        async Task<string> TrayTest()
        {
            if (Settings.Disabled) return "TRAY TEST FAILED: the tray is disabled in unattended mode. Run without --offscreen.";
            string Mem()
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var p = System.Diagnostics.Process.GetCurrentProcess();
                long privWs = UI.Controls.MemoryReadout.Read(out _);
                return $"managed {GC.GetTotalMemory(false) / 1048576.0:N1} MB, private WS {privWs / 1048576.0:N1} MB, private commit {p.PrivateMemorySize64 / 1048576.0:N1} MB, working set {p.WorkingSet64 / 1048576.0:N1} MB, native arenas {NativeArena.LiveCount} ({NativeArena.LiveBytes / 1048576.0:N1} MB)";
            }
            // for this test only: the settings are saved along the way (the scan on screen is remembered), and a later
            // test in the same data folder must not find the icon switched on
            bool trayBefore = Settings.Current.TrayMode;
            try { return await TrayRoundTrip(Mem); }
            finally
            {
                Settings.Current.TrayMode = trayBefore;
                Settings.Current.Save();
            }
        }

        async Task<string> TrayRoundTrip(Func<string> Mem)
        {
            var sb = new System.Text.StringBuilder();
            bool stays = await CheckIconStays(sb);
            Settings.Current.TrayMode = true;
            Settings.Current.TrayHintShown = true;   // no "still running here" notification on the tester's screen
            BackgroundTasks.Apply();
            await OpenLastScan();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var t = AppState.I.Tree;
            if (t == null) return "no saved scan to open: make one with --bench-cache <folder> first";
            sb.AppendLine($"open, with the scan of {t.RootPath} ({t.Count:N0} entries): {Mem()}");
            var weak = new WeakReference(t);
            // one file less, as after a delete in Explore: the saved scan must know it by the time the window is closed
            string target = t.Target, taken = TakeOneFile(t);
            t = null;
            // every page has been open: none of them may hold on to the scan
            foreach (string page in new[] { "home", "files", "types", "changes", "rename", "copy", "commander", "delete", "clean", "dupes", "recover", "apps", "drives", "settings", "log", "explore" })
            {
                ShowView(page);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }
            for (int i = 0; i < 300 && HasActiveWork; i++) await Task.Delay(100);
            bool row = await RowHasKeyboard();
            sb.AppendLine((row ? "PASS  " : "FAIL  ") + "a row of the page has the keyboard as the window is closed");
            var pages = _views.ToDictionary(page => page.Key, page => new WeakReference(page.Value));
            Close();   // the close button: with the icon on, the window hides
            for (int i = 0; i < 50 && AppState.I.Tree != null; i++) await Task.Delay(100);
            var released = System.Diagnostics.Stopwatch.StartNew();
            if (_hiddenSave != null) await _hiddenSave;   // the scan is only freed once its save is written
            await Task.Delay(300);
            sb.AppendLine($"  (the save made on closing finished {released.ElapsedMilliseconds:N0} ms after the scan was let go of)");
            bool hidden = !IsVisible && AppState.I.Tree == null && AppState.I.Trees.Count == 0;
            bool saved = taken != null && SavedWithout(target, taken);
            sb.AppendLine((saved ? "PASS  " : "FAIL  ") + "what was deleted since the last save is not in the scan saved on closing");
            // (the program itself gives the memory back; the test does not help)
            for (int i = 0; i < 100 && weak.IsAlive; i++) await Task.Delay(100);
            sb.AppendLine($"  (the scan that was shown is still alive: {weak.IsAlive}, {released.ElapsedMilliseconds:N0} ms after closing)");
            if (weak.IsAlive) sb.AppendLine("  path: " + FindPath(weak.Target, dropped: pages) + "; pages still held: " + string.Join(", ", pages.Where(page => page.Value.IsAlive).Select(page => page.Key)));
            hidden &= !weak.IsAlive;   // let go of for real: nothing may still reach the scan
            Mem();   // (it collects: a page without a scan is small, and the program leaves it to the next collection)
            foreach (var page in pages.Where(page => page.Value.IsAlive))
            {
                sb.AppendLine($"  (still held: {page.Key}, by {FindPath(page.Value.Target)})");
                hidden = false;
            }
            if (!hidden) sb.AppendLine($"  (visible {IsVisible}, scan held {AppState.I.Tree != null}, trees {AppState.I.Trees.Count}, busy {IsBusy}, refreshing {_refreshing}, quiet update {_quietUpdate}, overlay {BusyOverlay.Visibility}, scanning {AppState.I.IsScanning}, work " + string.Join(", ", ToolActivities.Children.OfType<UI.Controls.ToolActivity>().Select(row => row.Page + "/" + row.Key)) + ")");
            sb.AppendLine((hidden ? "PASS  " : "FAIL  ") + $"closed: the window is hidden and no scan is held: {Mem()}");
            var large = new List<KeyValuePair<long, string>>();
            FindPath(new object(), large);
            sb.AppendLine("  arrays of 1 MB or more still held: " + (large.Count == 0 ? "none" : $"{large.Sum(l => l.Key) / 1048576.0:N0} MB in {large.Count}"));
            foreach (var l in large.OrderByDescending(l => l.Key).Take(14)) sb.AppendLine($"    {l.Key / 1048576.0,6:N1} MB  {l.Value}");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            // "Check now" from the icon's menu, the way the timer runs it: the last scan and every set on Overview
            int watched = BackgroundTasks.Watched().Count;
            int checkedNow = await BackgroundTasks.CheckNowForTest();
            bool r = checkedNow == watched && watched > 0;
            sb.AppendLine((r ? "PASS  " : "FAIL  ") + $"a check with the window closed: {checkedNow} of {watched} watched scans checked ({BackgroundTasks.LastCheck}) in {sw.ElapsedMilliseconds:N0} ms; afterwards {Mem()}");
            bool menu = await CheckTrayMenu(sb);
            // a page of the icon's menu: it comes at once, and with the scan
            bool keeps;
            BackgroundTasks.ShowMain("changes");
            for (int i = 0; i < 150 && (AppState.I.Tree == null || IsBusy); i++) await Task.Delay(100);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            bool asked = IsVisible && AppState.I.Tree != null && _current == "changes";
            sb.AppendLine((asked ? "PASS  " : "FAIL  ") + $"Disk changes, chosen in the icon's menu, opens and gets the scan ({_current}, scan held {AppState.I.Tree != null})");
            // closed while the scan is checked: it stays until that is done, not until the window is closed the next time
            using (var reading = Loading.Begin((DependencyObject)ViewHost.Content, "Reading"))
            {
                ShowToolActivity(GetView("home"), "home", "Checking");
                Close();
                await Task.Delay(500);
                bool kept = !IsVisible && AppState.I.Tree != null && _loads.ContainsKey(reading);
                ShowToolActivity(GetView("home"), "home", null);
                RestLater();
                for (int i = 0; i < 80 && (AppState.I.Tree != null || _hiddenSave != null); i++) await Task.Delay(100);
                keeps = kept && AppState.I.Tree == null && AppState.I.Trees.Count == 0 && !_loads.ContainsKey(reading);
            }
            sb.AppendLine((keeps ? "PASS  " : "FAIL  ") + "closed while the scan is checked: it is let go of once that is done, whatever a page still reads");
            BackgroundTasks.ShowMain();
            for (int i = 0; i < 150 && AppState.I.Tree == null; i++) await Task.Delay(100);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            bool back = IsVisible && AppState.I.Tree != null;
            if (!(IsVisible && AppState.I.Tree != null)) sb.AppendLine($"  (visible {IsVisible}, scan held {AppState.I.Tree != null}, view {_current})");
            sb.AppendLine((back ? "PASS  " : "FAIL  ") + $"opened again from the icon: the window shows the scan again ({_current}): {Mem()}");
            // The window, opened again, brings its scan up to date and saves it.  The next step is about a check, not
            // about one that arrives in the middle of that (it steps aside for the update, and the saved scan cannot
            // be read in the moment it is replaced): wait until the window has finished.
            while (_refreshing) await Task.Delay(50);
            if (_saving != null) await _saving;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // the same with the window open: the scan on screen behind the page, the others without the window
            var shownBefore = AppState.I.Tree;
            sw.Restart();
            int watchedOpen = BackgroundTasks.Watched().Count;
            int checkedOpen = await BackgroundTasks.CheckNowForTest();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            bool open = checkedOpen == watchedOpen && watchedOpen > 0 && IsVisible && AppState.I.Tree != null && string.Equals(AppState.I.Tree.Target, shownBefore?.Target, StringComparison.OrdinalIgnoreCase);
            sb.AppendLine((open ? "PASS  " : "FAIL  ") + $"a check with the window open: {checkedOpen} of {watchedOpen} watched scans checked, the scan on screen stays ({_current}) in {sw.ElapsedMilliseconds:N0} ms: {Mem()}");
            if (!open) sb.AppendLine($"  (busy {IsBusy}, refreshing {_refreshing}, work {string.Join(", ", ToolActivities.Children.OfType<UI.Controls.ToolActivity>().Select(row => row.Page + "/" + row.Key))}, waiting {string.Join(", ", _slots.Select(slot => slot.Page + "/" + slot.Key + "/" + slot.Title))})");
            bool work = await CheckKeptWork(sb);
            bool due = await CheckDueWithWindow(sb);
            bool record = await CheckRecordWhileShown(sb);
            sb.AppendLine(stays && saved && row && hidden && r && menu && asked && keeps && back && open && work && due && record ? "TRAY TEST PASSED" : "TRAY TEST FAILED");
            return sb.ToString();
        }

        /// <summary>Gives the keyboard to a row of a list, as a click on it does.</summary>
        async Task<bool> RowHasKeyboard()
        {
            ShowView("files");
            ListBoxItem row = null;
            for (int i = 0; i < 100 && row == null; i++)
            {
                await Task.Delay(50);
                row = Find<ListBoxItem>(ViewHost, item => item.IsVisible);
            }
            return row?.Focus() == true && IsKeyboardFocusWithin;
        }

        /// <summary>Takes the first file out of the scan (not off the disk).</summary>
        static string TakeOneFile(FileTree tree)
        {
            for (int i = 1; i < tree.Count; i++)
                if (tree.IsAlive(i) && !tree.IsDir(i))
                {
                    string path = tree.GetPath(i);
                    tree.Remove(i);
                    return path;
                }
            return null;
        }

        static bool SavedWithout(string target, string path)
        {
            var file = ScanCache.Find(target);
            var saved = file == null ? null : ScanCache.Load(file.File, Settings.Current.RecentDays);
            return saved != null && saved.FindByPath(path) < 0 && saved.FindByPath(Path.GetDirectoryName(path)) >= 0;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr window, out RECT rect);

        static string Say(RECT r) => $"{r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}";

        static bool Same(RECT a, RECT b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

        /// <summary>
        /// Full screen as F11 makes it, on the real screen (the one time a test window shows itself, for a moment):
        /// from a window and from a maximised one.  The window must cover its whole screen without a native caption,
        /// its top edge must belong to the page, and exiting must restore the original window and its frame.
        /// </summary>
        async Task<string> CoverTest(ExploreView page)
        {
            var sb = new System.Text.StringBuilder();
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
            var resizeBorder = chrome.ResizeBorderThickness;
            async Task Settle()
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(250);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            const int windowStyle = -16, nativeCaption = 0x00C00000; // GWL_STYLE, WS_CAPTION
            int HitAt(RECT r, int down, int? across = null) => (int)SendMessage(hwnd, 0x0084 /* which part of the window is here? */, IntPtr.Zero,
                (IntPtr)(((r.Top + down) << 16) | ((r.Left + (across ?? (r.Right - r.Left) / 2)) & 0xFFFF)));
            bool all = true;
            // Every place and size the window takes on the way: one step each way, or it flickers (a maximised window
            // that is first restored to its own size, then grown to the screen, shows both).
            var steps = new List<RECT>();
            IntPtr Watch(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
            {
                if (message == 0x0047 /* moved or sized */ && GetWindowRect(h, out RECT now) && (steps.Count == 0 || !Same(steps[steps.Count - 1], now)))
                    steps.Add(now);
                return IntPtr.Zero;
            }
            var source = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
            source.AddHook(Watch);
            string Steps() => string.Join(" > ", steps.Select(Say));
            // and every size the chart is drawn at, frame by frame
            var frames = new List<string>();
            void Frame(object s, EventArgs e)
            {
                var chart = page.ShownChartForTest;
                string now = chart == null ? "none" : $"{chart.ActualWidth:0}x{chart.ActualHeight:0}";
                if (frames.Count == 0 || frames[frames.Count - 1] != now) frames.Add(now);
            }
            CompositionTarget.Rendering += Frame;
            // on the screen, as a person has it (Windows puts a window that was nowhere on a screen back onto one, so
            // from off-screen it could not come back where it was)
            double offScreen = Left;
            Left = 60;
            Top = 40;
            foreach (bool maximized in new[] { false, true })
            {
                WindowState = maximized ? WindowState.Maximized : WindowState.Normal;
                await Settle();
                GetWindowRect(hwnd, out RECT before);
                int styleBefore = GetWindowLong(hwnd, windowStyle);
                int titleBefore = HitAt(before, 20);
                steps.Clear();
                frames.Clear();
                page.ToggleFullScreen();
                await Settle();
                string into = Steps() + ", chart drawn at " + string.Join(" > ", frames);
                // (the first may be where it was, for a change of its frame alone)
                bool oneStepIn = steps.SkipWhile(r => Same(r, before)).Count() == 1 && frames.Count == 1;
                GetWindowRect(hwnd, out RECT during);
                var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
                GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info);
                int top = HitAt(during, 20);
                int topEdge = HitAt(during, 1), topRight = HitAt(during, 1, during.Right - during.Left - 2);
                bool hasCaption = (GetWindowLong(hwnd, windowStyle) & nativeCaption) != 0;
                bool covers = Same(during, info.rcMonitor) && TitleBar.Visibility != Visibility.Visible && ResizeMode == ResizeMode.NoResize && WindowState == WindowState.Normal;
                steps.Clear();
                frames.Clear();
                page.LeaveEnlarged();
                await Settle();
                string outOf = Steps() + ", chart drawn at " + string.Join(" > ", frames);
                bool oneStepOut = steps.SkipWhile(r => Same(r, during)).Count() == 1 && frames.Count == 1;
                GetWindowRect(hwnd, out RECT after);
                bool back = Same(after, before) && WindowState == (maximized ? WindowState.Maximized : WindowState.Normal) && ResizeMode == ResizeMode.CanResize &&
                            !Topmost && TitleBar.Visibility == Visibility.Visible && chrome.CaptionHeight > 0 && HitAt(after, 20) == titleBefore &&
                            chrome.ResizeBorderThickness == resizeBorder && GetWindowLong(hwnd, windowStyle) == styleBefore;
                bool ok = covers && !hasCaption && top == 1 && topEdge == 1 && topRight == 1 && titleBefore == 2 && back && oneStepIn && oneStepOut;
                all &= ok;
                sb.AppendLine((ok ? "PASS  " : "FAIL  ") + $"from a {(maximized ? "maximised window" : "window")} ({Say(before)}): on the whole screen it is {Say(during)}, the screen is {Say(info.rcMonitor)}; " +
                              $"native caption: {hasCaption}; hit tests at the top, edge and corner: {top}, {topEdge}, {topRight} (1 = page); " +
                              $"afterwards {Say(after)}, {WindowState}, fully restored: {back}; on the way in {into}, on the way out {outOf} (one step each: {oneStepIn && oneStepOut})");
            }
            source.RemoveHook(Watch);
            CompositionTarget.Rendering -= Frame;
            WindowState = WindowState.Normal;
            Left = offScreen;
            sb.AppendLine(all ? "COVER TEST PASSED" : "COVER TEST FAILED");
            return sb.ToString();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetCursorPos(int x, int y);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(POINT point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr window, uint which);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr FindWindow(string className, string title);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize, dwTime; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO last);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SetFocus(IntPtr window);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int GetWindowLong(IntPtr window, int index);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetWindowLong(IntPtr window, int index, int value);

        /// <summary>
        /// A place in the chart on show over a folder of the folder on show - not the largest one when more are
        /// drawn, so that "the largest" cannot pass for "the one under the mouse".  The chart itself says what is
        /// drawn where; of a folder's points the middle one is taken.  Folder is -1 when no folder is drawn.
        /// </summary>
        static (int Folder, Point At, int Drawn) FolderSpot(ExploreView page)
        {
            var t = AppState.I.Tree;
            var chart = page.ChartForTest;
            var el = (FrameworkElement)chart;
            int top = AppState.I.Folder;
            var points = new Dictionary<int, List<Point>>();
            for (double y = 3; y < el.ActualHeight; y += 5)
                for (double x = 3; x < el.ActualWidth; x += 5)
                {
                    int n = chart.NodeAt(new Point(x, y));
                    while (n >= 0 && n != t.Root && n != top && t.Parent[n] != top) n = t.Parent[n];
                    if (n < 0 || n == t.Root || n == top || !t.IsDir(n) || t.ChildCount[n] == 0) continue;
                    if (!points.TryGetValue(n, out var list)) points[n] = list = new List<Point>();
                    list.Add(new Point(x, y));
                }
            if (points.Count == 0) return (-1, new Point(), 0);
            var folders = points.Keys.OrderByDescending(n => t.MetricOf(n)).ToList();
            int folder = folders[Math.Min(1, folders.Count - 1)];
            return (folder, points[folder][points[folder].Count / 2], folders.Count);
        }

        static bool ChartMenuGroups(ContextMenu menu) => menu.Items.Count == Charts.All.Length + 3 &&
            menu.Items[Charts.ShortcutCount] is Separator && menu.Items[menu.Items.Count - 2] is Separator &&
            menu.Items[menu.Items.Count - 1] is MenuItem arrange && Equals(arrange.Header, "Arrange chart shortcuts…");

        static string NameOn(MenuItem item) => ((item.Header as StackPanel)?.Children[0] as TextBlock)?.Text;

        static bool Marked(MenuItem item) => ((item.Header as StackPanel)?.Children[0] as TextBlock)?.FontWeight == FontWeights.SemiBold;

        /// <summary>
        /// Tests each chart's click and wheel gestures with --render-all, including selection and zooming
        /// in the treemap. The other charts must zoom towards the pointer. The menu must mark the current chart.
        /// The point is handed to the page and to the chart as the mouse's place - the window is off-screen, and
        /// where the real mouse is must not matter.  (Mouse messages sent to the off-screen window were tried
        /// instead: WPF also asks Windows where the real mouse is, and with someone using the PC three runs in five
        /// failed.  --input-test does it all with the real mouse.)
        /// </summary>
        async Task<string> ChartInputCheck(ExploreView page)
        {
            var sb = new System.Text.StringBuilder();
            var t = AppState.I.Tree;
            bool all = true;
            void Line(bool ok, string text)
            {
                all &= ok;
                sb.AppendLine((ok ? "PASS  " : "FAIL  ") + text);
            }
            async Task Idle(int ms)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(ms);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            string Named(int node) => node < 0 ? "nothing" : node == t.Root ? t.GetPath(t.Root) : t.GetName(node);
            // FolderSpot groups points by their parent folder. The tile at the point can be a real file.
            string DoubleClick(Point at)
            {
                string openedPath = null;
                var previous = page.OpenFileForTest;
                page.OpenFileForTest = path => openedPath = path;
                try { page.ChartForTest.DoubleClickAt(at); }
                finally { page.OpenFileForTest = previous; }
                return openedPath;
            }
            ShowView("explore");
            foreach (var kind in Charts.All)
            {
                page.ShowChart(kind.Kind);
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Idle(500);   // drawn, and still
                if (kind.Kind == ChartKind.Treemap)
                {
                    var map = page.Treemap;
                    var pixels = map.TilePixels();
                    bool showNames = map.ShowNames;
                    map.ShowNames = !showNames;
                    map.Refresh();
                    await Idle(60);
                    Line(pixels.SequenceEqual(map.TilePixels()), "Treemap: switching labels preserves every tile's position, size and lighting");
                    map.ShowNames = showNames;
                    map.Refresh();
                    await Idle(60);
                }
                var spot = FolderSpot(page);
                if (spot.Folder < 0)
                {
                    // a folder with nothing but files in it has no folder to open: that is no fault of the chart
                    bool none = !Enumerable.Range(t.ChildStart[t.Root], t.ChildCount[t.Root]).Select(i => t.ChildList[i]).Any(d => t.IsDir(d) && t.ChildCount[d] > 0 && t.MetricOf(d) > 0);
                    Line(none, $"{kind.Name}: no folder is drawn in it" + (none ? " (there is none with anything in it)" : ""));
                    continue;
                }
                if (kind.Kind == ChartKind.Treemap)
                {
                    var state = AppState.I;
                    int tile = page.Treemap.NodeAt(spot.At);
                    page.Treemap.ClickAt(spot.At);
                    bool selected = state.Selected == tile && state.Folder == t.Root;
                    page.WheelAt(120, spot.At, control: true);
                    bool parent = state.Selected == t.Parent[tile] && state.Folder == t.Root;
                    page.WheelAt(-120, spot.At, control: true);
                    page.WheelAt(120, spot.At);
                    int zoom = tile;
                    while (t.Parent[zoom] != t.Root) zoom = t.Parent[zoom];
                    bool inside = state.Folder == zoom && state.Selected == tile;
                    page.WheelAt(-120, spot.At);
                    Line(selected && parent && inside && state.Selected == tile && state.Folder == t.Root,
                        "Treemap: click selects, Ctrl+wheel selects parent and child, the wheel zooms to the folder under it and out again");
                    continue;
                }
                page.WheelAt(120, spot.At);   // one step forwards
                await Idle(200);              // (turns that follow at once are one turn to the page)
                int zoomedTo = AppState.I.Folder;
                page.WheelAt(-120, spot.At);
                await Idle(200);
                int backTo = AppState.I.Folder;
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Idle(500);
                int under = page.ChartForTest.NodeAt(spot.At);
                page.ChartForTest.ClickAt(spot.At);
                await Idle(100);
                bool opened = under >= 0 && AppState.I.Selected == under && (!(t.IsDir(under) && t.ChildCount[under] > 0) || AppState.I.Folder == under);
                Line(zoomedTo == spot.Folder && backTo == t.Root && opened,
                    $"{kind.Name}: the wheel forwards over {Named(spot.Folder)} ({(spot.Drawn > 1 ? $"the second largest of {spot.Drawn} folders drawn" : "the one folder drawn")}) opened {Named(zoomedTo)}, backwards {Named(backTo)}; " +
                    $"a click there, on {Named(under)}, chose {Named(AppState.I.Selected)} and shows {Named(AppState.I.Folder)}");
                // A double-click opens what one click opens: its second press is not a click in the folder the first
                // one opened.
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Idle(300);
                string spotPath = DoubleClick(spot.At);
                await Idle(100);
                int doubled = AppState.I.Folder;
                bool once = under >= 0 && AppState.I.Selected == under &&
                    doubled == (t.IsDir(under) && t.ChildCount[under] > 0 ? under : t.Root) &&
                    spotPath == (t.IsDir(under) || t.Has(under, NodeFlags.Virtual) ? null : t.GetPath(under));
                // Two notches at once go two folders in (when there is one under the pointer in the first) and two out.
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                page.WheelAt(120, spot.At);
                Line(AppState.I.Folder == spot.Folder,
                    $"{kind.Name}: turning immediately after going back opens {Named(AppState.I.Folder)} at the point over {Named(spot.Folder)}");
                int second = page.ChartForTest.NodeAt(spot.At);   // laid out on demand, before it is drawn
                while (second >= 0 && second != t.Root && t.Parent[second] != spot.Folder) second = t.Parent[second];
                bool deeper = second >= 0 && second != t.Root && t.Parent[second] == spot.Folder && t.IsDir(second) && t.ChildCount[second] > 0;
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Idle(400);   // a new turn, not the rest of the last one
                page.WheelAt(240, spot.At);
                int two = AppState.I.Folder;
                page.WheelAt(-240, spot.At);
                bool twice = two == (deeper ? second : spot.Folder) && AppState.I.Folder == t.Root;
                // A double-click on a file opens it.
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Idle(300);
                var plot = (FrameworkElement)page.ChartForTest;
                int file = -1;
                var fileAt = new Point();
                for (double y = 3; y < plot.ActualHeight && file < 0; y += 5)
                    for (double x = 3; x < plot.ActualWidth; x += 5)
                    {
                        int n = page.ChartForTest.NodeAt(new Point(x, y));
                        if (n >= 0 && !t.IsDir(n) && !t.Has(n, NodeFlags.Virtual)) { file = n; fileAt = new Point(x, y); break; }
                    }
                string openedPath = file < 0 ? null : DoubleClick(fileAt);
                bool fileOpened = file < 0 || openedPath == t.GetPath(file);
                Line(once && twice && fileOpened,
                    $"{kind.Name}: a double-click on {Named(under)} shows {Named(doubled)} (what one click opens); two notches at once went to {Named(two)}" +
                    $"{(deeper ? "" : " (no folder under the pointer below it)")} and two back to {Named(AppState.I.Folder)}; " +
                    (file < 0 ? "no file is drawn by itself at the top" : $"a double-click on the file {Named(file)} opened {(openedPath == null ? "nothing" : Path.GetFileName(openedPath))}"));
            }
            await PanelsCheck(page, Idle, Line);
            AppState.I.Navigate(t.Root);
            AppState.I.Select(t.Root);
            // the menu of charts, as its button makes it (not opened: an open menu would show on the real screen)
            page.ShowChart(ChartKind.Icicle);
            var menu = page.ChartMenu();
            var items = menu.Items.OfType<MenuItem>().Where(i => i.Tag is ChartKind).ToList();
            bool names = items.Select(NameOn).SequenceEqual(Settings.Current.ChartOrder.Select(k => Charts.Of(k).Name));
            bool split = ChartMenuGroups(menu);
            string marked = string.Join(", ", items.Where(Marked).Select(NameOn));
            var shown = new List<ChartKind>();
            foreach (var item in items)
            {
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
                shown.Add(Settings.Current.Chart);
            }
            bool picks = shown.SequenceEqual(Settings.Current.ChartOrder);
            string markedLast = string.Join(", ", page.ChartMenu().Items.OfType<MenuItem>().Where(Marked).Select(NameOn));
            Line(names && split && marked == "Icicle" && picks && markedLast == Charts.Of(Settings.Current.ChartOrder.Last()).Name && page.ViewMore.IsChecked == true,
                $"the menu of charts lists the {items.Count} charts in their order ({names}), a line after the fourth ({split}), the chart on show marked ({marked}); " +
                $"each line shows its chart ({picks}), and the menu then marks that one ({markedLast}) and its button is the marked one ({page.ViewMore.IsChecked == true})");
            page.ShowChart(ChartKind.Sunburst);
            sb.AppendLine(all ? "CHART INPUT PASSED" : "CHART INPUT FAILED");
            return sb.ToString();
        }

        /// <summary>
        /// Explore's charts worked with the real mouse and keyboard on the real screen (--input-test [minutes]: the
        /// mouse is the person's, so this starts only once mouse and keyboard have been still for half a minute -
        /// waiting up to the minutes given for that - takes them for about forty seconds, and stops at once and
        /// steps aside when either is touched meanwhile).  The menu of charts is opened with a click and a chart
        /// picked from it; the wheel and click gestures are checked on every chart, then the whole window by its menu and
        /// the whole screen with F11 - where the taskbar must be under the window and the menu of charts above it -
        /// and back with Esc.  Nothing is clicked where another program's window is in the way, and no key is
        /// pressed while another program has the keyboard.
        /// </summary>
        async Task<string> InputTest(ExploreView page, string output)
        {
            const int StillFor = 30000;
            var sb = new System.Text.StringBuilder();
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var t = AppState.I.Tree;
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            bool all = true;
            void Line(bool ok, string text)
            {
                all &= ok;
                sb.AppendLine((ok ? "PASS  " : "FAIL  ") + text);
            }
            async Task Settle(int ms = 250)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(ms);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            uint InputAt()
            {
                var last = new LASTINPUTINFO { cbSize = 8 };
                GetLastInputInfo(ref last);
                return last.dwTime;
            }
            // not while the person is at the PC
            int minutes = int.TryParse(Arg("--input-test"), out int given) ? given : 0;
            var giveUp = DateTime.UtcNow.AddMinutes(minutes);
            while (unchecked((uint)Environment.TickCount - InputAt()) < StillFor)
            {
                if (DateTime.UtcNow >= giveUp)
                    return $"The mouse or keyboard is in use (they must have been still for {StillFor / 1000} seconds): nothing was tried." + Environment.NewLine + "INPUT TEST NOT RUN" + Environment.NewLine;
                await Task.Delay(1000);
            }
            // ...and no further than the moment they come back: input later than the test's own, or the mouse
            // somewhere else than where the test left it, is theirs
            uint ownAt = (uint)Environment.TickCount;
            GetCursorPos(out POINT mouseWas);
            POINT put = mouseWas;
            void Theirs()
            {
                GetCursorPos(out POINT now);
                if (unchecked((int)(InputAt() - ownAt)) > 40 || now.X != put.X || now.Y != put.Y) throw new OperationCanceledException();
            }
            void Own()
            {
                GetCursorPos(out put);
                ownAt = (uint)Environment.TickCount;
            }
            IntPtr WindowAt(Point screen) => WindowFromPoint(new POINT { X = (int)screen.X, Y = (int)screen.Y });
            bool Ours(Point screen)
            {
                GetWindowThreadProcessId(WindowAt(screen), out uint process);
                return process == me;
            }
            Point Middle(FrameworkElement of) => new Point(of.ActualWidth / 2, of.ActualHeight / 2);
            // the real mouse put on a point of something in the window and used there, in one go; false (and nothing
            // done) when another program's window is at that point
            bool MouseAt(FrameworkElement on, Point at, Action use)
            {
                Theirs();
                var p = on.PointToScreen(at);
                if (!Ours(p)) return false;
                SetCursorPos((int)p.X, (int)p.Y);
                use();
                Own();
                return true;
            }
            async Task<bool> Click(FrameworkElement on, Point? at = null)
            {
                bool done = MouseAt(on, at ?? Middle(on), () =>
                {
                    mouse_event(0x0002 /* left button down */, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(0x0004 /* and up */, 0, 0, 0, UIntPtr.Zero);
                });
                await Settle(350);
                return done;
            }
            async Task<bool> Wheel(FrameworkElement on, Point at, int steps)
            {
                bool done = MouseAt(on, at, () => mouse_event(0x0800 /* the wheel */, 0, 0, unchecked((uint)(steps * 120)), UIntPtr.Zero));
                await Settle(300);
                return done;
            }
            async Task<bool> Press(byte key, bool shift = false)
            {
                Theirs();
                if (GetForegroundWindow() != hwnd) return false;
                if (shift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, 2 /* released */, UIntPtr.Zero);
                if (shift) keybd_event(0x10, 0, 2, UIntPtr.Zero);
                Own();
                await Settle(350);
                return true;
            }
            void Grab(RECT r, string file)
            {
                using (var picture = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top))
                {
                    using (var g = System.Drawing.Graphics.FromImage(picture)) g.CopyFromScreen(r.Left, r.Top, 0, 0, picture.Size);
                    picture.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            // the menu of charts, when it is open (it is a window of its own)
            ContextMenu OpenMenu() => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).Where(v => v != null)
                .SelectMany(v => Descendants<ContextMenu>(v)).FirstOrDefault(m => m.IsOpen);
            bool Shown(FrameworkElement e) => e.Visibility == Visibility.Visible;
            string Named(int node) => node < 0 ? "nothing" : node == t.Root ? t.GetPath(t.Root) : t.GetName(node);

            double offScreen = Left;
            IntPtr inFront = GetForegroundWindow();   // the person's window: it gets the keyboard back afterwards
            bool stopped = false;
            try
            {
                Left = 60;
                Top = 40;
                WindowState = WindowState.Normal;
                Topmost = true;   // above whatever else is open, until the first click has made it the active window
                AppState.I.Navigate(t.Root);
                page.ShowChart(ChartKind.Sunburst);
                await Settle(600);
                GetWindowRect(hwnd, out RECT home);
                var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
                GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info);
                var screen = info.rcMonitor;

                // 1. the menu of charts: opened with a click, a chart picked from it, opened again and left with Esc
                bool reached = await Click(page.ViewMore);
                bool active = IsActive;
                if (active) Topmost = false;
                var menu = OpenMenu();
                if (menu == null) Line(false, "the menu of charts: a click on its button opened " + (reached ? "nothing" : "nothing - another program's window was over the button"));
                else
                {
                    var items = menu.Items.OfType<MenuItem>().Where(i => i.Tag is ChartKind).ToList();
                    bool names = items.Select(NameOn).SequenceEqual(Settings.Current.ChartOrder.Select(k => Charts.Of(k).Name));
                    bool split = ChartMenuGroups(menu);
                    string marked = string.Join(", ", items.Where(Marked).Select(NameOn));
                    // where it is: under its button, the whole of it on the screen, and nothing over any line of it
                    var first = items[0].PointToScreen(new Point(0, 0));
                    var lastItem = items[items.Count - 1];
                    var last = lastItem.PointToScreen(new Point(lastItem.ActualWidth, lastItem.ActualHeight));
                    var button = page.ViewMore.PointToScreen(new Point(0, page.ViewMore.ActualHeight));
                    bool placed = first.Y >= button.Y - 2 && first.X >= screen.Left && last.X <= screen.Right && last.Y <= screen.Bottom &&
                                  items.All(i => Ours(i.PointToScreen(Middle(i))) && WindowAt(i.PointToScreen(Middle(i))) != hwnd);
                    Grab(new RECT { Left = home.Left, Top = home.Top, Right = Math.Max(home.Right, (int)last.X + 8), Bottom = Math.Max(home.Bottom, (int)last.Y + 8) }, output + ".menu.png");
                    Line(active && names && split && marked == "Sunburst" && placed,
                        $"the menu of charts: a click on its button opened it and made the window the active one ({active}); it lists the {items.Count} charts in their order ({names}), " +
                        $"a line after the fourth ({split}), the chart on show marked ({marked}); it is under its button, wholly on the screen and nothing is over it ({placed}: {first.X:0},{first.Y:0} to {last.X:0},{last.Y:0})");
                    bool picked = await Click(items.Single(i => Equals(i.Tag, ChartKind.Squares)));
                    Line(picked && Settings.Current.Chart == ChartKind.Squares && !menu.IsOpen && Shown(page.Squares) && !Shown(page.Sunburst) && page.ViewMore.IsChecked == true && page.ChartShortcuts.Children.OfType<RadioButton>().All(b => b.IsChecked != true),
                        $"a click on Squares in it: the chart is {Charts.Of(Settings.Current.Chart).Name}, the menu is closed ({!menu.IsOpen}) and its button is the marked one ({page.ViewMore.IsChecked == true})");
                    await Click(page.ViewMore);
                    var again = OpenMenu();
                    string markedNow = again == null ? "not open" : string.Join(", ", again.Items.OfType<MenuItem>().Where(Marked).Select(NameOn));
                    bool left = again != null && await Press(0x1B /* Esc */) && !again.IsOpen;
                    Line(markedNow == "Squares" && left && Settings.Current.Chart == ChartKind.Squares && page.ViewMore.IsChecked == true,
                        $"opened again it marks {markedNow}; Esc closes it ({left}) and the chart stays {Charts.Of(Settings.Current.Chart).Name}, its button marked ({page.ViewMore.IsChecked == true})");
                }

                // 2. Use each chart's click and wheel gestures with the real pointer.
                foreach (var kind in Charts.All)
                {
                    page.ShowChart(kind.Kind);
                    AppState.I.Navigate(t.Root);
                    AppState.I.Select(t.Root);
                    await Settle(600);   // drawn, and still
                    var el = (FrameworkElement)page.ChartForTest;
                    var spot = FolderSpot(page);
                    if (spot.Folder < 0)
                    {
                        Line(false, $"{kind.Name}: no folder is drawn in it");
                        continue;
                    }
                    if (kind.Kind == ChartKind.Treemap)
                    {
                        int tile = page.Treemap.NodeAt(spot.At);
                        bool selected = await Click(el, spot.At) && AppState.I.Selected == tile && AppState.I.Folder == t.Root;
                        bool inside = await Wheel(el, spot.At, 1) && AppState.I.Folder != t.Root && t.IsAncestorOrSelf(AppState.I.Folder, tile);
                        bool back = await Wheel(el, spot.At, -1) && AppState.I.Folder == t.Root;
                        Line(selected && inside && back && AppState.I.Selected == tile, "Treemap: a click selects the tile, and the wheel zooms to its folder and out again");
                        continue;
                    }
                    bool turned = await Wheel(el, spot.At, 1);
                    int zoomedTo = AppState.I.Folder;
                    await Wheel(el, spot.At, -1);
                    int backTo = AppState.I.Folder;
                    AppState.I.Navigate(t.Root);
                    AppState.I.Select(t.Root);
                    await Settle(600);
                    int under = page.ChartForTest.NodeAt(spot.At);
                    bool clicked = await Click(el, spot.At);
                    bool opened = clicked && under >= 0 && AppState.I.Selected == under && (!(t.IsDir(under) && t.ChildCount[under] > 0) || AppState.I.Folder == under);
                    Line(turned && zoomedTo == spot.Folder && backTo == t.Root && opened,
                        $"{kind.Name}: the wheel forwards over {Named(spot.Folder)} ({(spot.Drawn > 1 ? $"the second largest of {spot.Drawn} folders drawn" : "the one folder drawn")}) opened {Named(zoomedTo)}, backwards {Named(backTo)}; " +
                        $"a click there, on {Named(under)}, chose {Named(AppState.I.Selected)} and shows {Named(AppState.I.Folder)}" + (turned && clicked ? "" : " - another program's window was in the way"));
                }

                // 3. the whole window by its menu, the whole screen with F11, the wheel and the menu there, and back
                page.ShowChart(ChartKind.Bubbles);
                AppState.I.Navigate(t.Root);
                AppState.I.Select(t.Root);
                await Settle(500);
                page.ChartsOnlyMenuForTest().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settle(300);
                bool wide = page.ChartsOnlyForTest && !Shown(NavigationBand) && !Shown(StatusBar) && Shown(TitleBar) && !Shown(page.ListCard);
                GetWindowRect(hwnd, out RECT asWindow);
                bool f11 = await Press(0x7A /* F11 */);
                await Settle(300);
                GetWindowRect(hwnd, out RECT during);
                bool covers = f11 && Same(during, screen) && !Shown(TitleBar) && Topmost;
                Line(wide && Same(asWindow, home) && covers, $"the menu gave the charts the whole window ({wide}, the window where it was: {Same(asWindow, home)}); F11 the whole screen: the window is {Say(during)}, the screen {Say(screen)}, the title bar gone ({!Shown(TitleBar)})");
                // the taskbar: what is on top where it lies?
                IntPtr bar = FindWindow("Shell_TrayWnd", null);
                if (bar == IntPtr.Zero || !GetWindowRect(bar, out RECT barAt)) Line(true, "no taskbar was found to look under");
                else
                {
                    int l = Math.Max(barAt.Left, screen.Left), r = Math.Min(barAt.Right, screen.Right), up = Math.Max(barAt.Top, screen.Top), down = Math.Min(barAt.Bottom, screen.Bottom);
                    if (r - l < 40 || down - up < 8) Line(true, $"the taskbar ({Say(barAt)}) is not on this screen, or hides itself");
                    else
                    {
                        var places = new[] { new Point(l + 20, (up + down) / 2), new Point((l + r) / 2, (up + down) / 2), new Point(r - 20, (up + down) / 2) };
                        bool below = places.All(p => GetAncestor(WindowAt(p), 2 /* the window it belongs to */) == hwnd);
                        Line(below, $"the taskbar ({Say(barAt)}) is under the window at its left end, its middle and its right end: {below}");
                    }
                }
                Grab(screen, output + ".screen.png");
                var inScreen = FolderSpot(page);
                var bubbles = (FrameworkElement)page.ChartForTest;
                bool turnedThere = inScreen.Folder >= 0 && await Wheel(bubbles, inScreen.At, 1);
                int zoomedThere = AppState.I.Folder;
                if (inScreen.Folder >= 0) await Wheel(bubbles, inScreen.At, -1);
                Line(turnedThere && zoomedThere == inScreen.Folder && AppState.I.Folder == t.Root,
                    $"on the whole screen the wheel forwards over {Named(inScreen.Folder)} opened {Named(zoomedThere)}, and backwards {Named(AppState.I.Folder)}");
                // its buttons are at the very top of the screen now, where a title bar would take the click
                bool reachedThere = await Click(page.ViewMore);
                var menuThere = OpenMenu();
                if (menuThere == null) Line(false, "on the whole screen a click on the menu's button opened nothing" + (reachedThere ? "" : " - another program's window was over the button"));
                else
                {
                    var items = menuThere.Items.OfType<MenuItem>().ToList();
                    bool above = items.All(i => Ours(i.PointToScreen(Middle(i))) && WindowAt(i.PointToScreen(Middle(i))) != hwnd);
                    Grab(screen, output + ".screen-menu.png");
                    bool picked = await Click(items.Single(i => Equals(i.Tag, ChartKind.Flow)));
                    GetWindowRect(hwnd, out RECT still);
                    Line(above && picked && Settings.Current.Chart == ChartKind.Flow && Shown(page.Flow) && Same(still, screen),
                        $"on the whole screen the menu of charts opens above the window ({above}); a click on Flow shows {Charts.Of(Settings.Current.Chart).Name}, still on the whole screen ({Same(still, screen)})");
                }
                bool next = await Press(0x43 /* C */);
                var afterC = Settings.Current.Chart;
                bool before = await Press(0x43, shift: true);
                Line(next && afterC == ChartKind.Squares && before && Settings.Current.Chart == ChartKind.Flow, $"the C key went on to {Charts.Of(afterC).Name}, Shift+C back to {Charts.Of(Settings.Current.Chart).Name}");
                bool esc1 = await Press(0x1B);
                await Settle(300);
                GetWindowRect(hwnd, out RECT afterEsc);
                bool toWindow = esc1 && Same(afterEsc, home) && Shown(TitleBar) && !Shown(NavigationBand) && !Topmost;
                bool esc2 = await Press(0x1B);
                bool toPage = esc2 && Shown(NavigationBand) && Shown(StatusBar) && Shown(page.ListCard);
                Line(toWindow && toPage, $"Esc went back to the whole window ({toWindow}: the window is {Say(afterEsc)}, before {Say(home)}), Esc again to the page ({toPage})");
                // F11 from the page itself, and out with the button the chart shows meanwhile
                bool f11Again = await Press(0x7A);
                await Settle(300);
                GetWindowRect(hwnd, out RECT duringAgain);
                bool leftByButton = await Click(page.LeaveFullBtn);
                await Settle(300);
                GetWindowRect(hwnd, out RECT atEnd);
                Line(f11Again && Same(duringAgain, screen) && leftByButton && Same(atEnd, home) && Shown(NavigationBand) && Shown(TitleBar) && Shown(page.ListCard) && !Topmost,
                    $"F11 from the page covered the screen ({Same(duringAgain, screen)}); a click on the button that leaves gave the page back ({leftByButton && Shown(NavigationBand) && Shown(page.ListCard)}), the window {Say(atEnd)} as before ({Same(atEnd, home)})");

                // 4. the window moved by a tab, by the empty end of the row below, and not at all by a click on a tab
                async Task<string> Drag(FrameworkElement on, Point at, int by)
                {
                    GetWindowRect(hwnd, out RECT from);
                    if (!MouseAt(on, at, () => mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero))) return "another program's window was in the way";
                    // (moved from another thread: this one is Windows' while it watches where the held window goes)
                    await Task.Run(() =>
                    {
                        try
                        {
                            for (int i = 1; i <= 6; i++)
                            {
                                System.Threading.Thread.Sleep(40);
                                Theirs();
                                SetCursorPos(put.X + by / 6, put.Y + by / 12);
                                Own();
                            }
                            System.Threading.Thread.Sleep(60);
                        }
                        finally { mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); }
                        Own();
                    });
                    await Settle(300);
                    GetWindowRect(hwnd, out RECT to);
                    return $"{to.Left - from.Left},{to.Top - from.Top}";
                }
                string page0 = _current;
                // (the first of its six steps may be what tells the drag from a click)
                string byTab = await Drag(NavRename, Middle(NavRename), 60);
                bool stayed = _current == page0;
                // (its last pixels belong to the window's edge, which sizes it)
                var free = Enumerable.Range(2, (int)NavigationBand.ActualWidth / 10 - 4).Select(i => new Point(NavigationBand.ActualWidth - i * 10, 19)).First(p => IsEmpty(NavigationBand, p));
                string byRow = await Drag(NavigationBand, free, -60);
                string unsteady = await Drag(NavRename, Middle(NavRename), 6);
                Line(byTab is "60,30" or "50,25" && stayed && byRow != "0,0" && byRow.EndsWith("-30") && unsteady == "0,0" && _current == "rename",
                    $"dragging the tab Rename moved the window by {byTab} and opened nothing ({stayed}); the empty end of the row below moved it by {byRow}; a click with an unsteady hand moved it by {unsteady} and opened {_current}");
            }
            catch (OperationCanceledException)
            {
                stopped = true;
            }
            finally
            {
                // out of the way, whatever state it was in; the keyboard back to the window that had it; and the
                // mouse where it was, unless the person has it again
                page.LeaveFull();
                Topmost = false;
                WindowState = WindowState.Normal;
                Left = offScreen;
                if (GetForegroundWindow() == hwnd && inFront != IntPtr.Zero) SetForegroundWindow(inFront);
                if (!stopped) SetCursorPos(mouseWas.X, mouseWas.Y);
            }
            sb.AppendLine(stopped ? "The mouse or keyboard was used meanwhile: the test stopped there and stepped aside." + Environment.NewLine + "INPUT TEST NOT FINISHED"
                : all ? "INPUT TEST PASSED" : "INPUT TEST FAILED");
            return sb.ToString();
        }

        /// <summary>
        /// Charts beside the chart of the toolbar: four at once and no more, following the folder that a click in any of
        /// them opens, each answering the wheel itself, another chosen in one, and all closed again.
        /// </summary>
        async Task PanelsCheck(ExploreView page, Func<int, Task> idle, Action<bool, string> line)
        {
            var s = AppState.I;
            var t = s.Tree;
            page.ShowChart(ChartKind.Sunburst);
            s.Navigate(t.Root);
            s.Select(t.Root);
            for (int i = 0; i <= Charts.MostPanels; i++) page.AddChartPanel();
            await idle(500);
            int count = page.PanelCountForTest;
            var kinds = Enumerable.Range(0, count).Select(page.PanelKindForTest).ToList();
            var plots = Enumerable.Range(0, count).Select(i => (FrameworkElement)page.PanelChartForTest(i)).ToList();
            bool added = count == Charts.MostPanels && !page.AddChartBtn.IsEnabled && !kinds.Contains(ChartKind.Sunburst) &&
                kinds.Distinct().Count() == count && Settings.Current.ExtraCharts.SequenceEqual(kinds) && page.MainHeading.IsVisible;
            bool laidOut = plots.All(e => e.ActualWidth > 80 && e.ActualHeight > 60) && page.Sunburst.ActualWidth > 80 && page.Sunburst.ActualHeight > 60;
            line(added && laidOut, $"Four charts at once: the sunburst ({(int)page.Sunburst.ActualWidth}x{(int)page.Sunburst.ActualHeight}) and " +
                string.Join(", ", kinds.Select((k, i) => $"{Charts.Of(k).Name} ({(int)plots[i].ActualWidth}x{(int)plots[i].ActualHeight})")) +
                $"; a fifth is not added ({count} added)");
            line(!page.ChartShortcuts.IsVisible && !page.ViewMore.IsVisible && !page.ChartOptions.IsVisible &&
                page.PanelSettingsButtonForTest(-1).IsVisible && Enumerable.Range(0, count).All(i => page.PanelSettingsButtonForTest(i).IsVisible),
                "With several charts, each panel has its own picker and settings menu.");
            // a click on a folder in an added chart (not the treemap, where a click only selects) opens it in all of them
            int which = kinds.FindIndex(k => k != ChartKind.Treemap);
            var chart = page.PanelChartForTest(which);
            int folder = -1;
            var at = new Point();
            for (double y = 3; y < plots[which].ActualHeight && folder < 0; y += 5)
                for (double x = 3; x < plots[which].ActualWidth; x += 5)
                {
                    int n = chart.NodeAt(new Point(x, y));
                    if (n >= 0 && n != t.Root && t.Parent[n] == t.Root && t.IsDir(n) && t.ChildCount[n] > 0) { folder = n; at = new Point(x, y); break; }
                }
            bool follows = false, wheeled = false;
            int inside = 0, outside = 0, opened = -1;
            if (folder >= 0)
            {
                chart.ClickAt(at);
                await idle(200);
                opened = s.Folder;
                foreach (var c in Enumerable.Range(0, count).Select(page.PanelChartForTest).Append(page.ChartForTest))
                {
                    var e = (FrameworkElement)c;
                    for (double y = 3; y < e.ActualHeight; y += 9)
                        for (double x = 3; x < e.ActualWidth; x += 9)
                        {
                            int n = c.NodeAt(new Point(x, y));
                            if (n < 0) continue;
                            if (t.IsAncestorOrSelf(folder, n)) inside++;
                            else outside++;
                        }
                }
                follows = s.Folder == folder && inside > 0 && outside == 0;
                // the wheel turned back over the added chart, through the page's own handler, goes up one folder
                ((UIElement)chart).RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
                await idle(100);
                wheeled = s.Folder == t.Root;
            }
            line(follows && wheeled, folder < 0 ? $"{Charts.Of(kinds[which]).Name} beside the sunburst draws no folder to click" :
                $"a click on {t.GetName(folder)} in the {Charts.Of(kinds[which]).Name} beside the sunburst opened {(opened < 0 ? "nothing" : t.GetPath(opened))} in all four " +
                $"({inside:N0} points of them inside it, {outside:N0} outside); the wheel turned back over it went up to {t.GetPath(s.Folder)}");
            // Narrow panels put the chart name on the menu. Give all four panels the window
            // before testing a shortcut, so the test clicks a control a person could see.
            bool compact = !page.PanelShortcutsForTest(0).Any(b => b.IsVisible);
            if (compact)
            {
                var menu = page.PanelTypeButtonForTest(0);
                line(menu.IsVisible && menu.IsChecked == true && page.PanelNameForTest(0).Text == Charts.Of(kinds[0]).Name,
                    "The compact chart menu identifies the selected chart.");
                page.ChartsOnlyMenuForTest().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await idle(100);
            }
            var shortcut = page.PanelShortcutsForTest(0).First(b =>
                b.IsVisible && b.IsChecked != true && (ChartKind)b.Tag != ChartKind.Sunburst);
            var chosenKind = (ChartKind)shortcut.Tag;
            shortcut.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await idle(100);
            line(shortcut.IsChecked == true && page.PanelKindForTest(0) == chosenKind && Settings.Current.ExtraCharts[0] == chosenKind &&
                ReferenceEquals(page.ChartForTest, page.Sunburst) && ((FrameworkElement)page.PanelChartForTest(0)).ActualWidth > 80,
                "A shortcut changes its own chart and leaves the first chart in place.");
            if (compact)
            {
                page.LeaveEnlarged();
                await idle(100);
            }
            while (page.PanelCountForTest > 1) page.RemovePanelForTest(page.PanelCountForTest - 1);
            page.MainCloseForTest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await idle(100);
            line(page.AddChartBtn.IsEnabled && Settings.Current.ExtraCharts.Length == 0 && !page.MainHeading.IsVisible &&
                Settings.Current.Chart == chosenKind && page.ViewMore.IsVisible,
                "Closing the first chart gives the card and toolbar picker to the remaining chart.");
            page.CloseChartBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await idle(100);
            line(!page.ChartCard.IsVisible && page.ListCard.IsVisible && !Settings.Current.ExploreChartVisible &&
                page.Edge.IsVisible && Math.Abs(page.ListCard.ActualWidth + page.Edge.DesiredSize.Width - page.Body.ActualWidth) < 1,
                $"Closing the last chart gives the entire pane to the folder tree, but for the edge that brings the chart back ({page.ListCard.ActualWidth:N0} and {page.Edge.DesiredSize.Width:N0} of {page.Body.ActualWidth:N0}).");
            Pick(_top.Menu(), "Charts");
            await idle(100);
            line(page.ChartCard.IsVisible && page.ListCard.IsVisible && Settings.Current.ExploreChartVisible &&
                Settings.Current.Chart == chosenKind, "Charts in the Options restores the last chart and the split layout.");
        }

        /// <summary>
        /// --chart-times: every chart of the folder on show put on, and all of them a second time, with the time
        /// from the click until the chart is drawn.  (The first time, a chart of columns counts every file below the
        /// folder; the second time it knows them.)
        /// </summary>
        async Task<List<string>> ChartTimes(ExploreView page)
        {
            var t = AppState.I.Tree;
            int folder = AppState.I.Folder >= 0 ? AppState.I.Folder : t.Root;
            var times = new long[2, Charts.All.Length];
            var placed = new long[2];
            for (int round = 0; round < 2; round++)
                foreach (var kind in Charts.All)
                {
                    var drawn = System.Diagnostics.Stopwatch.StartNew();
                    page.ShowChart(kind.Kind);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    times[round, (int)kind.Kind] = drawn.ElapsedMilliseconds;
                    await NamesPlaced(page);
                    if (kind.Kind == ChartKind.Cloud) placed[round] = drawn.ElapsedMilliseconds;
                    await Task.Delay(300);
                }
            var lines = new List<string> { $"each chart of {t.GetPath(folder)} ({t.Files[folder]:N0} files below it; {t.Count:N0} entries in the scan), from the click until it is drawn - the first time, and again:" };
            foreach (var kind in Charts.All)
                lines.Add($"{kind.Name,-12} {times[0, (int)kind.Kind],6:N0} ms {times[1, (int)kind.Kind],6:N0} ms");
            lines.Add($"the name cloud tried every name after {placed[0]:N0} ms and {placed[1]:N0} ms");
            return lines;
        }

        /// <summary>
        /// --wheel-times: the wheel turned in the chart on show, into the largest folder below as far down as there
        /// are folders, and back out to where it started - three times - with the time from each turn until the page
        /// takes input again (the chart, the list and the path all up to date).
        /// </summary>
        async Task<List<string>> WheelTimes(ExploreView page)
        {
            var s = AppState.I;
            var t = s.Tree;
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // the chart is drawn in the render pass, before anything waiting at Loaded
            async Task Drawn() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            await Idle();
            var into = new List<long>();
            var outOf = new List<long>();
            var intoDrawn = new List<long>();
            var outDrawn = new List<long>();
            var intoPlaced = new List<long>();
            var outPlaced = new List<long>();
            int start = s.Folder, depth = 0;
            for (int round = 0; round < 3; round++)
            {
                while (true)
                {
                    int next = -1;
                    for (int i = 0, c = t.ChildCount[s.Folder]; i < c; i++)
                    {
                        int child = t.ChildList[t.ChildStart[s.Folder] + i];
                        if (t.IsDir(child) && t.ChildCount[child] > 0) { next = child; break; }   // largest first
                    }
                    if (next < 0) break;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    page.WheelInto(next);
                    await Drawn();
                    intoDrawn.Add(sw.ElapsedTicks);
                    await Idle();
                    into.Add(sw.ElapsedTicks);
                    await NamesPlaced(page);
                    intoPlaced.Add(sw.ElapsedTicks);
                }
                depth = Math.Max(depth, into.Count / (round + 1));
                while (s.Folder != start && s.Folder != s.ExploreRoot)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    page.WheelOut();
                    await Drawn();
                    outDrawn.Add(sw.ElapsedTicks);
                    await Idle();
                    outOf.Add(sw.ElapsedTicks);
                    await NamesPlaced(page);
                    outPlaced.Add(sw.ElapsedTicks);
                }
            }
            string Ms(IEnumerable<long> ticks) => (ticks.Any() ? ticks.Average() * 1000.0 / System.Diagnostics.Stopwatch.Frequency : 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            string Max(IEnumerable<long> ticks) => (ticks.Any() ? ticks.Max() * 1000.0 / System.Diagnostics.Stopwatch.Frequency : 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            // A quick spin as a hand gives it: twelve notches 25 ms apart with the pointer still, over the largest
            // folder of the inner ring - how many levels it goes, and how many frames are drawn meanwhile.
            var chart = (FrameworkElement)page.ChartForTest;
            Point spot = new Point(-1, -1);
            for (double r = 4; r < Math.Min(chart.ActualWidth, chart.ActualHeight) / 2; r += 2)
            {
                var p = new Point(chart.ActualWidth / 2 + r * Math.Sin(0.09), chart.ActualHeight / 2 - r * Math.Cos(0.09));
                int n = page.ChartForTest.NodeAt(p);
                if (n >= 0 && n != start && t.Parent[n] == start && t.IsDir(n)) { spot = p; break; }
            }
            var spins = new List<string>();
            int frames = 0;
            EventHandler counted = (o, e) => frames++;
            for (int round = 0; round < 3 && spot.X >= 0; round++)
            {
                s.Navigate(start);
                s.Select(start);
                await Idle();
                await Task.Delay(500);
                frames = 0;
                System.Windows.Media.CompositionTarget.Rendering += counted;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int turn = 0; turn < 12; turn++)
                {
                    page.QueueTurnForTest(120, spot);   // as the mouse's turns come in
                    await Task.Delay(25);
                }
                await Idle();
                long spun = sw.ElapsedMilliseconds;
                await Task.Delay(400);   // what the last turn sets going
                System.Windows.Media.CompositionTarget.Rendering -= counted;
                int levels = 0;
                for (int v = s.Folder; v >= 0 && v != start; v = t.Parent[v]) levels++;
                spins.Add($"quick spin     12 turns in {spun} ms: {levels} levels down, {frames} frames drawn in the {sw.ElapsedMilliseconds} ms until it stood still");
            }
            s.Navigate(start);
            s.Select(start);
            var lines = new List<string>
            {
                $"the wheel in the {Settings.Current.Chart} chart of {t.GetPath(start)} ({t.Count:N0} entries in the scan), {depth} levels down and back, three times:",
                $"into a folder  {into.Count,3} turns, drawn in {Ms(intoDrawn)} ms on average ({Max(intoDrawn)} ms the slowest), all up to date in {Ms(into)} ms ({Max(into)} ms)",
                $"out of it      {outOf.Count,3} turns, drawn in {Ms(outDrawn)} ms on average ({Max(outDrawn)} ms the slowest), all up to date in {Ms(outOf)} ms ({Max(outOf)} ms)",
            };
            if (ChartsOnShow(page).Any(c => c is Controls.CloudChart))
                lines.Add($"name cloud     every name tried: into a folder in {Ms(intoPlaced)} ms on average ({Max(intoPlaced)} ms the slowest), out of it in {Ms(outPlaced)} ms ({Max(outPlaced)} ms)");
            lines.AddRange(spins);
            return lines;
        }

        /// <summary>The chart of the toolbar and those beside it.</summary>
        static IEnumerable<Controls.IFolderChart> ChartsOnShow(ExploreView page)
        {
            yield return page.ChartForTest;
            for (int i = 0; i < page.PanelCountForTest; i++) yield return page.PanelChartForTest(i);
        }

        /// <summary>Until a name cloud on show has tried every name of its folder (it places them a few at a time, while
        /// the window is idle).</summary>
        async Task NamesPlaced(ExploreView page)
        {
            while (ChartsOnShow(page).Any(c => c is Controls.CloudChart cloud && cloud.Placing))
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }

        /// <summary>--dump-texts: every text of every open window, menu and popup at a picture, a line each (kind, text):
        /// with --pseudo-words, the lines without ⟦ ⟧ are words that never reach the language files.  "cut" are texts that do
        /// not fit where they stand, "over" two that stand in the same place, "tall" buttons stretched by what is beside them,
        /// "noname" rows of which a screen reader would say the class: compare them with those of an English run.</summary>
        static void DumpTexts(string file)
        {
            var lines = new SortedSet<string>(StringComparer.Ordinal);
            void Add(string kind, string text)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                lines.Add(kind + "\t" + text.Replace("\r", "").Replace("\n", "\\n"));
            }
            void Walk(DependencyObject d)
            {
                if (d is TextBlock block && block.IsVisible)
                {
                    Add("text", block.Text);
                    if (IsCut(block)) Add("cut", block.Text);
                }
                if (d is Controls.NameText { IsVisible: true, Child: TextBlock { Text: string said } } name && said != name.NameOfItem && VisualTreeHelper.GetParent(name) is Controls.ChosenCard)
                    Add("cut", name.NameOfItem + " -> " + said);
                if (d is AccessText access && access.IsVisible) Add("text", access.Text);
                if (d is FrameworkElement element)
                {
                    if (IsStretched(element)) Add("tall", ((ContentControl)element).Content as string ?? System.Windows.Automation.AutomationProperties.GetName(element));
                    if (element.ToolTip is string tip) Add("tooltip", tip);
                    else if (element.ToolTip is ToolTip { Content: string inner }) Add("tooltip", inner);
                    Add("name", System.Windows.Automation.AutomationProperties.GetName(element));
                    Add("help", System.Windows.Automation.AutomationProperties.GetHelpText(element));
                    if (element is ListBoxItem { Content: object row } && row.ToString() == row.GetType().ToString() && System.Windows.Automation.AutomationProperties.GetName(element).Length == 0)
                        Add("noname", row.ToString());
                    if (element is HeaderedItemsControl { Header: string header }) Add("header", header);
                    if (element is ItemsControl items && !(element is TreeView) && !(element is ListView))
                        foreach (object item in items.Items) if (item is string word) Add("item", word);
                }
                int count = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(d) : 0;
                for (int i = 0; i < count; i++) Walk(VisualTreeHelper.GetChild(d, i));
            }
            foreach (PresentationSource source in PresentationSource.CurrentSources)
                if (source.RootVisual != null)
                {
                    Walk(source.RootVisual);
                    foreach (string pair in Overlaps((Visual)source.RootVisual)) Add("over", pair);
                }
            File.WriteAllLines(file, lines);
        }

        /// <summary>A button with a word on it that is as tall as what stands beside it.</summary>
        static bool IsStretched(FrameworkElement element) =>
            element is System.Windows.Controls.Primitives.ButtonBase { IsVisible: true, Content: string or TextBlock, Height: double.NaN } button && button.ActualHeight > 3.4 * button.FontSize;

        /// <summary>Whether a text ends in "…", is cut off by what it stands in, or has a word broken in two for want of room.</summary>
        static bool IsCut(TextBlock block)
        {
            if (string.IsNullOrWhiteSpace(block.Text) || block.ActualWidth <= 0) return false;
            bool wraps = block.TextWrapping != TextWrapping.NoWrap;
            var whole = new TextBlock
            {
                Text = block.Text, FontFamily = block.FontFamily, FontSize = block.FontSize, FontWeight = block.FontWeight, FontStyle = block.FontStyle,
                Padding = block.Padding, TextWrapping = block.TextWrapping, LineHeight = block.LineHeight,
            };
            TextOptions.SetTextFormattingMode(whole, TextOptions.GetTextFormattingMode(block));
            if (wraps && new FormattedText(block.Text, System.Globalization.CultureInfo.CurrentUICulture, block.FlowDirection,
                    new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, Brushes.Black, null,
                    TextOptions.GetTextFormattingMode(block), VisualTreeHelper.GetDpi(block).PixelsPerDip).MinWidth
                > block.ActualWidth - block.Padding.Left - block.Padding.Right + 1.5) return true;
            whole.Measure(new Size(wraps ? block.ActualWidth + 0.5 : double.PositiveInfinity, double.PositiveInfinity));
            var room = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(block)?.Bounds.Size ?? new Size(block.ActualWidth, block.ActualHeight);
            if (whole.DesiredSize.Width > room.Width + 1.5 || whole.DesiredSize.Height > room.Height + 2) return true;

            // what it stands in may be the smaller one (not a list: that goes on when it is scrolled)
            var words = new Rect(0, 0, Math.Min(whole.DesiredSize.Width, block.ActualWidth), Math.Min(whole.DesiredSize.Height, block.ActualHeight));
            for (DependencyObject at = VisualTreeHelper.GetParent(block); at is Visual around && !(at is ScrollContentPresenter); at = VisualTreeHelper.GetParent(at))
            {
                var clip = VisualTreeHelper.GetClip(around)?.Bounds ??
                           (around is FrameworkElement { ClipToBounds: true } box ? new Rect(box.RenderSize) : Rect.Empty);
                if (clip.IsEmpty) continue;
                var seen = block.TransformToAncestor(around).TransformBounds(words);
                double wide = seen.Width, high = seen.Height;
                seen.Intersect(clip);
                if (seen.IsEmpty) return false;   // (left out as a whole: OneLine, a folded part)
                if (seen.Width < wide - 1.5 || seen.Height < high - 3) return true;
            }
            return false;
        }

        /// <summary>Texts of one page, card or menu that are drawn over each other.</summary>
        static IEnumerable<string> Overlaps(Visual root)
        {
            var seen = new List<(TextBlock Text, Rect Area)>();
            void Walk(DependencyObject d, Rect view)
            {
                if (d is UIElement { IsVisible: false } || d is UIElement { Opacity: 0 }) return;
                if (d is FrameworkElement element && element.ActualWidth > 0)
                {
                    var area = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
                    if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(element) is Geometry clip) view.Intersect(element.TransformToAncestor(root).TransformBounds(clip.Bounds));
                    else if (element.ClipToBounds || element is ScrollContentPresenter) view.Intersect(area);
                    if (view.IsEmpty) return;
                    if (element is TextBlock block && !string.IsNullOrWhiteSpace(block.Text))
                    {
                        area.Intersect(view);
                        if (!area.IsEmpty) seen.Add((block, area));
                    }
                }
                int count = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < count; i++) Walk(VisualTreeHelper.GetChild(d, i), view);
            }
            Walk(root, new Rect(0, 0, double.MaxValue, double.MaxValue));
            for (int a = 0; a < seen.Count; a++)
                for (int b = a + 1; b < seen.Count; b++)
                {
                    var both = Rect.Intersect(seen[a].Area, seen[b].Area);
                    if (!both.IsEmpty && both.Width > 3 && both.Height > 5 && seen[a].Text.FindCommonVisualAncestor(seen[b].Text) is FrameworkElement { Name: not "RootGrid" })
                        yield return seen[a].Text.Text + "  |  " + seen[b].Text.Text;
                }
        }

        /// <summary>--live-region: the region is changed with the page open; it has to look as after a start with --region.
        /// (In an operation of its own, as a click on the setting is: what an async method sets ends with its next pause.)</summary>
        async Task ChangeRegion(string name)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                Core.Region.Use(name);
                FormatsChanged();
            });
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }

        /// <summary>What was found is counted, the maps have their colors and the cloud has tried every name: all of it away from the window.</summary>
        async Task Drawn()
        {
            if (_views.TryGetValue("explore", out var explore) && explore is ExploreView page)
            {
                await page.CountedForTest;
                await NamesPlaced(page);
            }
            foreach (var map in Descendants<Controls.MapPane>(this).ToList()) await map.Lighting;
            foreach (var map in Descendants<Controls.TreemapChart>(this).ToList()) await map.Lighting;
            UpdateLayout();
        }

        internal async Task Capture(string file, FrameworkElement surface = null, bool includeAdorners = false)
        {
            string live = Arg("--live-region"), started = Core.Region.Chosen;   // (for this picture only)
            if (live != null) await ChangeRegion(live);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Drawn();
            SaveShown(file, surface, includeAdorners);
            if (live != null) await ChangeRegion(started);
        }

        /// <summary>The tasks open, as they are now.</summary>
        internal async Task PictureOfTasks()
        {
            _tasksOpen = true;
            ShowTasks();
            await Task.Delay(400);
            SaveShown(Arg("--render") + ".busy.png");
        }

        /// <summary>What is on show, with the menus and cards that are open beside it (they stand in windows of their own).</summary>
        void SaveShown(string file, FrameworkElement surface = null, bool includeAdorners = false)
        {
            Save(Picture(surface, includeAdorners), file);
            int open = 0;
            foreach (var card in PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<FrameworkElement>()
                         .Where(root => root.GetType().Name == "PopupRoot" && root.ActualWidth > 0).ToList())
            {
                double scale = VisualTreeHelper.GetDpi(card).DpiScaleX;
                var picture = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * scale), (int)Math.Ceiling(card.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                picture.Render(card);
                Save(picture, $"{file}.open{++open}.png");
            }
            if (CompareWindow.Open?.Frame is Border compared)
            {
                var dpi = VisualTreeHelper.GetDpi(compared);
                var picture = new RenderTargetBitmap((int)(compared.ActualWidth * dpi.DpiScaleX), (int)(compared.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
                picture.Render(compared);
                Save(picture, file + ".compare.png");
            }
            if (Arg("--dump-texts") != null) DumpTexts(file + ".texts.txt");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr words, ref RECT place);

        static void Save(BitmapSource picture, string file)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(picture));
            using var fs = File.Create(file);
            enc.Save(fs);
        }

        /// <summary>The window as it is on the screen, or a part of it.</summary>
        BitmapSource Picture(FrameworkElement surface = null, bool includeAdorners = false)
        {
            var root = includeAdorners ? (FrameworkElement)PresentationSource.FromVisual(this).RootVisual : RootBorder;
            var dpi = VisualTreeHelper.GetDpi(root);
            var rtb = new RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY),
                96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            rtb.Render(root);
            if (surface == null || surface == root) return rtb;
            var bounds = Area(surface, root);
            if (root.FlowDirection == FlowDirection.RightToLeft) bounds.X = root.ActualWidth - bounds.Right;   // (it counts from its right)
            int x = Math.Max(0, (int)Math.Floor(bounds.Left * dpi.DpiScaleX));
            int y = Math.Max(0, (int)Math.Floor(bounds.Top * dpi.DpiScaleY));
            int right = Math.Min(rtb.PixelWidth, (int)Math.Ceiling(bounds.Right * dpi.DpiScaleX));
            int bottom = Math.Min(rtb.PixelHeight, (int)Math.Ceiling(bounds.Bottom * dpi.DpiScaleY));
            return new CroppedBitmap(rtb, new Int32Rect(x, y, right - x, bottom - y));
        }

        /// <summary>
        /// --render ... --view search --type "words" --typing-times: the words typed a key at a time, 120 ms apart as a
        /// quick typist types them, eight times over (the box emptied in between). Each key is handed to the window from
        /// another thread at its moment, so how long it waited for the window is measured: that is how late the letter
        /// showed in the box. Each round says how long after the last key the results for the whole words were laid out,
        /// how long the longest key waited, and how many lists the page showed on the way.
        /// </summary>
        async Task<List<string>> TypingTimes(string view, Controls.SearchBox box, string words)
        {
            const int Gap = 120, Rounds = 8;
            if (words.Length == 0) throw new ArgumentException("A typing test needs at least one character.");
            Func<bool> shown;
            Func<int> lists;
            if (view == "search" && GetView<ExploreView>("explore").Results is SearchView search) { shown = () => search.ShowsResultsFor(words); lists = () => search.ListsShown; }
            else if (GetView(view) is LargestFilesView files) { shown = () => files.ShowsResultsFor(words); lists = () => files.ListsShown; }
            else throw new ArgumentException("--typing-times types into Search or Largest files.");
            var lines = new List<string> { $"\"{words}\" typed into {view}, a key every {Gap} ms, {Rounds} times; {AppState.I.Tree?.Count:N0} entries in the scan" };
            var results = new List<double>();
            var waits = new List<double>();
            for (int round = 1; round <= Rounds; round++)
            {
                TypeKey(box, "");
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(400);
                int before = lists(), gen2 = GC.CollectionCount(2), gen0 = GC.CollectionCount(0);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double longest = 0;
                var lastHandled = new TaskCompletionSource<double>();
                _ = Task.Run(() =>
                {
                    for (int i = 0; i < words.Length; i++)
                    {
                        while (clock.Elapsed.TotalMilliseconds < i * Gap) Thread.SpinWait(20);
                        double posted = clock.Elapsed.TotalMilliseconds;
                        string text = words.Substring(0, i + 1);
                        bool last = i == words.Length - 1;
                        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                        {
                            double now = clock.Elapsed.TotalMilliseconds;
                            longest = Math.Max(longest, now - posted);
                            TypeKey(box, text);
                            if (last) lastHandled.SetResult(now);
                        }));
                    }
                });
                double lastKey = await lastHandled.Task;
                while (!shown())
                {
                    if (clock.Elapsed.TotalMilliseconds - lastKey >= 30000)
                        throw new TimeoutException("The expected results did not appear for " + words);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);   // laid out
                double after = clock.Elapsed.TotalMilliseconds - lastKey;
                lines.Add($"round {round}: results {after:N1} ms after the last key; longest wait of a key {longest:N1} ms; {lists() - before} lists shown" +
                          $" ({GC.CollectionCount(0) - gen0} quick and {GC.CollectionCount(2) - gen2} full collections of memory)");
                if (round > 1) { results.Add(after); waits.Add(longest); }
            }
            results.Sort();
            waits.Sort();
            lines.Add($"rounds 2-{Rounds}, median: results {results[results.Count / 2]:N1} ms after the last key, longest wait of a key {waits[waits.Count / 2]:N1} ms");
            return lines;
        }

        async Task TimeSettings(string output)
        {
            await WarmUpForTest();
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var rows = new List<string> { "action\tround\tquery\tlayout_ms\tidle_ms\tmax_gap_after_layout_ms" };
            var watch = new System.Diagnostics.Stopwatch();
            for (int i = 1; i <= 7; i++)
            {
                ShowView("home");
                await Idle();
                watch.Restart();
                ShowView("settings");
                UpdateLayout();
                double layout = watch.Elapsed.TotalMilliseconds;
                await Idle();
                rows.Add(FormattableString.Invariant($"open\t{i}\t\t{layout:F2}\t{watch.Elapsed.TotalMilliseconds:F2}\t"));
            }

            var field = GetView<SettingsView>("settings").SearchField;
            field.Focus();   // (as a click on it does)
            await Idle();
            var pulse = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(1) };
            double last = 0, longest = 0;
            void Sample()
            {
                double now = watch.Elapsed.TotalMilliseconds;
                longest = Math.Max(longest, now - last);
                last = now;
            }
            pulse.Tick += (s, e) => Sample();
            for (int i = 1; i <= 3; i++)
            {
                foreach (string query in new[] { "t", "th", "the", "them", "theme", "" })
                {
                    watch.Restart();
                    field.Text = query;
                    UpdateLayout();
                    double layout = last = watch.Elapsed.TotalMilliseconds;
                    longest = 0;
                    pulse.Start();
                    try { await Idle(); }
                    finally { pulse.Stop(); }
                    Sample();
                    string action = query.Length == 0 ? "clear" : "type";
                    rows.Add(FormattableString.Invariant($"{action}\t{i}\t{query}\t{layout:F2}\t{last:F2}\t{longest:F2}"));
                }
            }
            File.WriteAllLines(output, rows);
        }

        /// <summary>--warm-up: before the timing starts, what the window does by itself once the first page is drawn and
        /// it has a few idle seconds (<see cref="WarmUp"/>), so that a run times openings as a user who did not click at
        /// once gets them. Without it a run times first openings, compiling included.</summary>
        async Task<string> WarmUpForTest()
        {
            if (Arg("--warm-up") == null) return "";
            WarmUp.Start(Dispatcher);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!WarmUp.Done && clock.ElapsedMilliseconds < 60000) await Task.Delay(20);
            return $"warm-up: {WarmUp.Compiled:N0} methods compiled in {WarmUp.BusyMs:N0} ms of the window's time, {clock.ElapsedMilliseconds:N0} ms in all";
        }

        /// <summary>Explore with what a search in its box finds, as after typing the words.</summary>
        Views.SearchView SearchFor(string words, bool regex = false)
        {
            ShowView("explore");
            var explore = GetView<ExploreView>("explore");
            explore.SearchNow(words, regex);
            UpdateLayout();
            return explore.Results;
        }

        /// <summary>Chooses an entry of a menu as a click on it does.</summary>
        internal static void Pick(ContextMenu menu, params string[] path)
        {
            ItemsControl within = menu;
            foreach (string name in path) within = within.Items.OfType<MenuItem>().Single(item => (Equals(item.Header, name) || Equals(item.Header, Words.Get(name))) && item.Style != Application.Current.Resources["MenuHeading"]);
            within.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        async Task<bool> CheckSidebar(string output)
        {
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var page = ViewHost.Content;
            int folder = AppState.I.Folder, selected = AppState.I.Selected, width = Settings.Current.SidebarWidth;
            bool side = Settings.Current.PagesAtSide;
            SetPagesAtSide(true);
            SetSidebarWidth(SidebarMin);
            await Idle();
            double before = ViewHost.ActualWidth, sidebar = NavRail.ActualWidth;
            bool listed = NavRail.IsVisible && SidebarSplitter.IsVisible && SidebarButton.IsVisible && NavHome.Parent == RailBrowse && NavRename.Parent == RailTools && NavAbout.Parent == RailApp;
            SidebarButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Idle();
            double expanded = ViewHost.ActualWidth;
            bool hidden = listed && !NavRail.IsVisible && !SidebarSplitter.IsVisible && StatusBar.IsVisible &&
                          NavHome.Parent == Tabs && NavAbout.Parent == OwnTabs && NavHome.IsVisible && NavHome.ActualWidth > 0 &&
                          System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(NavHome) &&
                          RootGrid.ColumnDefinitions[0].ActualWidth == 0 && Math.Abs(expanded - before - sidebar) < 1;
            await Capture(output + ".hidden.png");
            bool chart = true;
            if (page is ExploreView explore && AppState.I.Tree != null && Settings.Current.ExploreChartVisible)
            {
                explore.ChartsOnlyMenuForTest().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle();
                chart = !NavigationBand.IsVisible && !StatusBar.IsVisible && explore.LeaveEnlarged();
                await Idle();
                chart &= !NavRail.IsVisible && NavigationBand.IsVisible && StatusBar.IsVisible;
            }
            ToggleSidebar();   // Ctrl+B
            await Idle();
            bool restored = NavRail.IsVisible && SidebarSplitter.IsVisible && NavRail.ActualWidth == sidebar &&
                            SidebarButton.IsVisible && NavHome.Parent == RailBrowse &&
                            ViewHost.ActualWidth == before && ReferenceEquals(page, ViewHost.Content) &&
                            AppState.I.Folder == folder && AppState.I.Selected == selected;
            SetSidebarWidth(width);
            SetPagesAtSide(side);
            bool passed = hidden && chart && restored;
            File.WriteAllText(output + ".txt", $"Page width {before} to {expanded}, sidebar {sidebar}. Full width {hidden}, chart {chart}, restored {restored}." +
                Environment.NewLine + (passed ? "SIDEBAR PASSED" : "SIDEBAR FAILED"));
            return passed;
        }

        /// <summary>Smoke test: drives navigation, selection, metric / chart switches and a duplicate search, capturing every page.</summary>
        async Task RenderAll(string dir, string scan)
        {
            Directory.CreateDirectory(dir);
            var tree = await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = scan }, new ScanProgress(), CancellationToken.None));
            AppState.I.SetTree(tree);
            if (AppState.I.AppsLoading != null) await AppState.I.AppsLoading;
            var s = AppState.I;
            // Every step is timed until the UI is idle again (and, for pages that compute in the background, until
            // their results are shown) - this is what the user perceives as "responsiveness".
            var times = new List<string> { $"Tree: {tree.Count:N0} entries" };
            string warmed = await WarmUpForTest();
            if (warmed.Length > 0) times.Add(warmed);
            async Task Step(string name, Action action, Func<bool> ready = null)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                action();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                if (ready != null)
                    while (!ready() && sw.ElapsedMilliseconds < 30000)
                    {
                        await Task.Delay(5);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                sw.Stop();
                times.Add($"{name,-46} {sw.ElapsedMilliseconds,7:N0} ms");
            }
            Func<bool> ReadyOf(string key) => key == "files" ? () => GetView<LargestFilesView>("files").IsReady
                : key == "drives" ? () => ((DrivesView)GetView("drives")).IsReady
                : key == "types" ? () => ((FileTypesView)GetView("types")).IsReady
                : key == "clean" ? () => ((CleanupView)GetView("clean")).DevReady : (Func<bool>)null;
            foreach (var key in new[] { "home", "explore", "rename", "copy", "commander", "files", "types", "apps", "dupes", "delete", "clean", "changes", "drives", "settings", "about" })
            {
                await Step("open " + key + " (first time)", () => ShowView(key), ReadyOf(key));
                await Task.Delay(key == "clean" ? 4000 : 300);
                await Capture(Path.Combine(dir, key + ".png"));
                if (key == "clean")
                {
                    ((CleanupView)GetView("clean")).ScrollToDev();
                    await Task.Delay(300);
                    await Capture(Path.Combine(dir, "clean-dev.png"));
                }
                if (key == "settings")   // the first section is above; then each of the others
                {
                    var sections = GetView<SettingsView>("settings");
                    foreach (string section in sections.CategoryKeys.Skip(1))
                    {
                        sections.ShowCategory(section);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        await Capture(Path.Combine(dir, "settings-" + section + ".png"));
                    }
                    sections.ShowCategory(sections.CategoryKeys.First());
                }
            }
            // Text level with its row on every page and on the window's own bars: in the middle of its button, level with
            // the icon, swatch or control beside it, on the baseline of the text beside it.  The checker is first shown
            // rows made wrong, each of which it must catch, and the same rows made right, which it must pass.
            {
                var (madeWrong, madeRight) = Cli.TextAlignCheck.SelfCheck(RootGrid);
                bool catches = madeWrong.Any(p => p.Contains("\"Windows\"") && p.Contains("icon")) && madeWrong.Any(p => p.Contains("\"Month\"")) &&
                               madeWrong.Any(p => p.Contains("\"System\"") && p.Contains("baseline")) &&
                               madeWrong.Any(p => p.Contains("\"565 GB\"") && p.Contains("two-line text"));
                var found = new Dictionary<string, List<string>>();   // what is wrong -> the pages it shows on
                var pages = new[] { "home", "explore", "rename", "copy", "commander", "files", "types", "apps", "dupes", "delete", "clean", "recover", "changes", "drives", "settings", "about" };
                void Record(string where, string what)
                {
                    if (!found.TryGetValue(what, out var on)) found[what] = on = new List<string>();
                    on.Add(where);
                }
                void Check(string where)
                {
                    foreach (var problem in Cli.TextAlignCheck.Find(this, where))
                        Record(where, problem.Substring(problem.IndexOf(" > ", StringComparison.Ordinal) + 3));
                }
                foreach (var key in pages)
                {
                    ShowView(key);
                    var ready = ReadyOf(key);
                    for (int i = 0; i < 600 && ready != null && !ready(); i++) await Task.Delay(5);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    // Settings shows one section at a time: each is looked at
                    var sections = key == "settings" ? GetView<SettingsView>(key).CategoryKeys.ToArray() : new string[] { null };
                    foreach (string section in sections)
                    {
                        if (section != null)
                        {
                            GetView<SettingsView>(key).ShowCategory(section);
                            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        }
                        Check(section == null ? key : key + " (" + section + ")");
                    }
                    if (key == "settings")
                    {
                        var settings = GetView<SettingsView>(key);
                        foreach (string query in new[] { Words.Get("Icicle"), Words.Get("Theme"), "e" })
                        {
                            string where = $"settings (search {query})";
                            settings.SearchField.Text = query;
                            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                            Check(where);
                            var matched = Descendants<RadioButton>(settings).Where(r => r.GroupName == "settings-section" && r.IsEnabled).ToArray();
                            if (matched.Length == 0) Record(where, "No section counts to check");
                            foreach (var item in matched)
                            {
                                var labels = Descendants<TextBlock>(item).Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)).ToArray();
                                if (labels.Length != 2 || !Cli.TextAlignCheck.ShareBaseline(labels[0], labels[1], settings))
                                    Record(where, "Section name and count do not share a baseline for " + System.Windows.Automation.AutomationProperties.GetName(item));
                            }
                        }
                        settings.SearchField.Clear();
                        settings.ShowCategory(sections[0]);
                    }
                }
                foreach (string words in new[] { "*", "size:>1kb", "no-such-name" })
                {
                    SearchFor(words);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check($"explore (search {words})");
                }
                SearchFor("");
                File.WriteAllLines(Path.Combine(dir, "align.txt"),
                    new[] { $"pages looked at: {pages.Length}, each Settings section and Settings search results; the checker catches rows made wrong: {catches} ({madeWrong.Count} found); passes them made right: {madeRight.Count == 0}" }
                    .Concat(madeRight.Select(p => "  made right, yet: " + p))
                    .Concat(found.Select(f => $"{(f.Value.Select(w => w.Split(' ')[0]).Distinct().Count() == pages.Length ? "every page" : string.Join(", ", f.Value))} > {f.Key}"))
                    .Concat(new[] { catches && madeRight.Count == 0 && found.Count == 0 ? "ALIGN PASSED" : "ALIGN FAILED" }));
            }
            foreach (var key in new[] { "explore", "files", "types", "apps" })
                await Step("open " + key + " (again)", () => ShowView(key), ReadyOf(key));
            int biggest = tree.ChildCount[tree.Root] > 0 ? tree.ChildList[tree.ChildStart[tree.Root]] : tree.Root;
            // "Largest files" of one folder, as opened from a folder in Explore
            if (tree.IsDir(biggest))
            {
                await Step("largest files inside one folder", () => ShowLargestFilesIn(biggest), ReadyOf("files"));
                await Task.Delay(200);
                await Capture(Path.Combine(dir, "files-folder.png"));
                await Step("largest files: back to the whole scan", () => ShowLargestFilesIn(tree.Root), ReadyOf("files"));
            }
            // explore interactions
            ShowView("explore");
            var ev = GetView<ExploreView>("explore");
            if (tree.IsDir(biggest))
            {
                await Step("click biggest folder (zoom in)", () => { s.Select(biggest); s.Navigate(biggest); });
                int file = -1;
                foreach (int d in tree.Descendants(biggest)) if (!tree.IsDir(d)) { file = d; break; }
                if (file >= 0) await Step("select a file", () => s.Select(file));
            }
            await Task.Delay(400);
            await Capture(Path.Combine(dir, "explore-zoomed.png"));
            // the mouse over a small segment (its name appears at the cursor), then over the centre (the way up)
            if (tree.IsDir(biggest) && tree.ChildCount[biggest] > 3)
            {
                int small = tree.ChildList[tree.ChildStart[biggest] + 3];
                ev.HoverForRender(small);
                await Capture(Path.Combine(dir, "explore-hover.png"));
                ev.HoverForRender(-2);
                await Capture(Path.Combine(dir, "explore-up.png"));
                Toast(Words.Get("Fast scan is on"));
                await Task.Delay(400);
                await Capture(Path.Combine(dir, "toast.png"));
            }
            foreach (var kind in new[] { ChartKind.Treemap, ChartKind.Icicle, ChartKind.Bars }) ev.ChangeChartColoring(kind, ChartColoring.FileTypes);
            await Step("switch to treemap", () => ev.ShowChart(ChartKind.Treemap));
            await Capture(Path.Combine(dir, "explore-treemap.png"));
            await Step("switch to icicle", () => ev.ShowChart(ChartKind.Icicle));
            await Capture(Path.Combine(dir, "explore-icicle-types.png"));
            await Step("switch to bars", () => ev.ShowChart(ChartKind.Bars));
            await Capture(Path.Combine(dir, "explore-bars-types.png"));
            await Step("switch back to treemap", () => ev.ShowChart(ChartKind.Treemap));
            await Step("switch size: on disk -> logical", () => { s.SetMetric(SizeMetric.Logical); s.NotifyDataChanged(); });
            await Capture(Path.Combine(dir, "explore-logical.png"));
            await Step("switch size back", () => { s.SetMetric(SizeMetric.OnDisk); s.NotifyDataChanged(); });
            await Step("go back", () => s.GoBack());
            await Step("go up to the root", () => { s.GoUp(); s.Navigate(tree.Root); });
            foreach (var kind in new[] { ChartKind.Treemap, ChartKind.Icicle, ChartKind.Bars }) ev.ChangeChartColoring(kind, ChartColoring.Items);
            await Step("switch to icicle (root)", () => ev.ShowChart(ChartKind.Icicle));
            await Task.Delay(300);
            await Capture(Path.Combine(dir, "explore-icicle.png"));
            await Step("switch to bars (root)", () => ev.ShowChart(ChartKind.Bars));
            await Task.Delay(300);
            await Capture(Path.Combine(dir, "explore-bars.png"));
            await Step("switch to sunburst", () => ev.ShowChart(ChartKind.Sunburst));
            await Step("switch to Activity coloring", () => ev.ChangeChartColoring(ChartKind.Sunburst, ChartColoring.Activity));
            // F5: refresh from the change journal.  In a scratch folder a file is added first, so there is a change to find.
            {
                string probe = null;
                bool scratch = Safety.Holds(Path.GetTempPath(), tree.RootPath);
                if (scratch)
                {
                    probe = Path.Combine(tree.RootPath, "refresh-" + Guid.NewGuid().ToString("N") + ".tmp");
                    using (var file = new FileStream(probe, FileMode.CreateNew, FileAccess.Write)) file.SetLength(123456);
                }
                int folderBefore = s.Folder;
                string folderPath = s.Tree.GetPath(folderBefore);
                bool handled = false;
                await Step("refresh (F5) after a change", () => { var _t = RefreshAsync().ContinueWith(r => handled = r.Result); }, () => !_refreshing && BusyOverlay.Visibility != Visibility.Visible);
                await Task.Delay(100);
                var now = s.Tree;
                string result = $"refresh: handled={handled}, {_lastRefresh}";
                if (probe != null)
                {
                    int pn = now.FindByPath(probe);
                    result += $"; probe file {(pn >= 0 ? "found, " + now.Size[pn] + " bytes" : "MISSING")}; same folder shown: {now.GetPath(s.Folder) == folderPath}; new scan object: {!ReferenceEquals(now, tree)}";
                    File.Delete(probe);
                    await Step("refresh (F5) after removing it again", () => { var _t = RefreshAsync(); }, () => !_refreshing && BusyOverlay.Visibility != Visibility.Visible);
                    result += $"; after delete: {_lastRefresh}, probe {(s.Tree.FindByPath(probe) < 0 ? "gone" : "STILL THERE")}";
                }
                times.Add(result);
                tree = s.Tree;
                await Capture(Path.Combine(dir, "refreshed.png"));
            }
            File.WriteAllLines(Path.Combine(dir, "timings.txt"), times);
            // Deleting for good from a list, several at once - two files, a folder and a file inside that folder - the
            // way Explore, Search and Largest files all do it.  Only in a scratch folder, and only files made here.
            bool checkDelete = Safety.Holds(Path.GetTempPath(), tree.RootPath);
            if (checkDelete)
            {
                async Task Settled()
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    for (int i = 0; i < 600 && (_refreshing || BusyOverlay.Visibility == Visibility.Visible); i++) await Task.Delay(50);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                int filesBefore = s.Tree.Files[s.Tree.Root];
                long bytesBefore = s.Tree.Size[s.Tree.Root];
                string box = Path.Combine(tree.RootPath, "delete-probe-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(box, "inner.delete-probe"));
                File.WriteAllBytes(Path.Combine(box, "one.delete-probe"), new byte[1000]);
                File.WriteAllBytes(Path.Combine(box, "two.delete-probe"), new byte[2000]);
                File.WriteAllBytes(Path.Combine(box, @"inner.delete-probe\three.delete-probe"), new byte[3000]);
                File.WriteAllBytes(Path.Combine(box, "stays.txt"), new byte[40]);
                var added = RefreshAsync();
                await Settled();
                await added;
                var dt = s.Tree;
                var nodes = new[] { "one.delete-probe", @"inner.delete-probe\three.delete-probe", "inner.delete-probe", "two.delete-probe" }.Select(n => dt.FindByPath(Path.Combine(box, n))).ToList();
                bool known = nodes.All(n => n >= 0) && dt.Files[dt.Root] == filesBefore + 4;
                // The folder as well as the three files has to match the search by name.
                var found = SearchFor(".delete-probe");
                await found.GatheringForTest;
                found.List.Pick(0, found.TotalForTest - 1);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                bool offered = found.ChosenMenu() is ContextMenu options && ItemMenu.All(options).Any(i => i.InputGestureText == "Del" && i.IsEnabled) &&
                    found.PickedNodes().OrderBy(n => n).SequenceEqual(nodes.OrderBy(n => n));
                await Task.Delay(400);   // the page has faded in
                await Capture(Path.Combine(dir, "search-delete.png"));
                bool deleted = false, totals = false, sameAfterScan = false, staleSelectionKept = false;
                if (known)
                {
                    // A menu from another scan can carry the very same numeric row as a live file.
                    var earlier = await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = box, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
                    Actions.DeletePermanently(this, earlier, nodes, ask: false);
                    await Settled();
                    staleSelectionKept = File.Exists(Path.Combine(box, "one.delete-probe")) && File.Exists(Path.Combine(box, @"inner.delete-probe\three.delete-probe"));
                    Actions.DeletePermanently(this, dt, nodes, ask: false);   // the question is the only part left out
                    await Settled();
                    deleted = !File.Exists(Path.Combine(box, "one.delete-probe")) && !File.Exists(Path.Combine(box, "two.delete-probe")) &&
                              !Directory.Exists(Path.Combine(box, "inner.delete-probe")) && File.Exists(Path.Combine(box, "stays.txt"));
                    totals = ReferenceEquals(dt, s.Tree) && dt.Files[dt.Root] == filesBefore + 1 && dt.Size[dt.Root] == bytesBefore + 40 && nodes.All(n => !dt.IsAlive(n));
                    // and a scan of what is on the disk now agrees with the scan they were taken off
                    var again = await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = scan }, new ScanProgress(), CancellationToken.None));
                    sameAfterScan = again.Files[again.Root] == dt.Files[dt.Root] && again.Size[again.Root] == dt.Size[dt.Root];
                }
                await Capture(Path.Combine(dir, "search-deleted.png"));
                // The search belongs to Explore now. Leave the folder list visible for the next checks.
                SearchFor("");
                try { File.Delete(Path.Combine(box, "stays.txt")); Directory.Delete(box); } catch { }
                var gone = RefreshAsync();
                await Settled();
                await gone;
                File.WriteAllText(Path.Combine(dir, "delete.txt"),
                    $"the files made for this were in the scan: {known}; Search offered: {offered}; deleted from the disk, what was not picked left: {deleted}; " +
                    $"a selection from another scan left the files intact: {staleSelectionKept}; taken off the scan with its totals right: {totals}; a new scan agrees: {sameAfterScan}; toast: {ToastSaid}" + Environment.NewLine +
                    (known && offered && deleted && totals && sameAfterScan && staleSelectionKept ? "DELETE PASSED" : "DELETE FAILED"));
            }
            // duplicates on the scanned root (only for small test trees - it reads file contents)
            if (tree.Files[tree.Root] < 50000)
            {
                ShowView("dupes");
                var dv = GetView<DuplicatesView>("dupes");
                dv.SetFolder(tree.Root);
                await dv.RunSearchForTest();
                await Capture(Path.Combine(dir, "dupes-results.png"));
            }
            // progress overlay used by long operations
            ShowView("explore");
            var busy = ShowBusy(_current, string.Format(Words.Get("Deleting {0}…"), "eXoDOS"), () => { });
            busy.Update(null, 0.42, string.Format(Words.Get("{0} of {1} files ({2}) at {3} files/s"), 37456.ToString("N0"), 89182.ToString("N0"),
                Format.Bytes(11_489_037_516), 21850.ToString("N0")) + ", " + string.Format(Words.Get("about {0} left"), Format.Duration(TimeSpan.FromSeconds(2.4))));
            await Task.Delay(400);
            await Capture(Path.Combine(dir, "busy-progress.png"));
            busy.Dispose();
            // the mouse over the largest thing in each chart: it is brightened, and its name stays readable
            {
                ShowView("explore");
                var hv = GetView<ExploreView>("explore");
                var ht = AppState.I.Tree;
                int hf = AppState.I.Folder >= 0 ? AppState.I.Folder : ht.Root;
                int largest = ht.ChildCount[hf] > 0 ? ht.ChildList[ht.ChildStart[hf]] : -1;
                var chartTimes = new List<string> { $"each chart of {ht.GetPath(hf)} ({ht.Files[hf]:N0} files below it), from the click until it is drawn:" };
                foreach (ChartKind kind in Enum.GetValues(typeof(ChartKind)))
                {
                    var drawn = System.Diagnostics.Stopwatch.StartNew();
                    hv.ShowChart(kind);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    chartTimes.Add($"{Charts.Of(kind).Name,-12} {drawn.ElapsedMilliseconds,6:N0} ms");
                    await Task.Delay(600);
                    bool shown = largest >= 0 && hv.HoverForRender(largest);
                    await Task.Delay(150);
                    await Capture(Path.Combine(dir, "hover-" + kind.ToString().ToLowerInvariant() + (shown ? "" : "-none") + ".png"));
                }
                File.WriteAllLines(Path.Combine(dir, "chart-timings.txt"), chartTimes);
                hv.ShowChart(ChartKind.Sunburst);
            }
            if (Words.Translated)   // what follows finds buttons and entries by their English words
            {
                FinishRender(dir, checkDelete, translated: true);
                return;
            }

            // The chart on the whole window, then on the whole screen, and back the way Esc goes; the wheel in it;
            // every chart reached with the C key; and another page opened meanwhile, which gives the window back.
            // (The window is drawn off-screen here and is not moved: what is checked is what shows and what hides.)
            {
                bool Shown(FrameworkElement e) => e.Visibility == Visibility.Visible;
                async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                ShowView("explore");
                var cv = GetView<ExploreView>("explore");
                var ct = AppState.I.Tree;
                AppState.I.Navigate(ct.Root);
                cv.ShowChart(ChartKind.Bubbles);
                cv.ChartsOnlyMenuForTest().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle();
                bool window = !Shown(NavigationBand) && !Shown(StatusBar) && Shown(TitleBar) && !Shown(cv.ListCard) && Shown(cv.FullInfo) && Shown(cv.LeaveFullBtn) && cv.FullInfo.Text.Length > 0;
                await Task.Delay(400);
                await Capture(Path.Combine(dir, "chart-window.png"));
                cv.ToggleFullScreen();   // F11
                await Idle();
                bool screen = !Shown(TitleBar) && !Shown(NavigationBand) && cv.LeaveFullBtn.ToolTip as string == "Exit full screen (Esc)" && cv.ChartsOnlyForTest;
                // the note on how to leave is up, and once it has slid in it lies on nothing that is read meanwhile:
                // not on the legend, not on the line under the chart, not on the page's buttons
                await Task.Delay(320);
                Rect Place(FrameworkElement e) => e.TransformToAncestor(this).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
                var note = Shown(ToastHost) ? Place(ToastHost) : Rect.Empty;
                bool noteClear = !note.IsEmpty && note.Height > 20 && ToastSaid.Contains("F11") && Shown(cv.Legend) && cv.Legend.ActualHeight > 0 &&
                                 !note.IntersectsWith(Place(cv.Legend)) && !note.IntersectsWith(Place(cv.FullInfo)) && !note.IntersectsWith(Place(cv.Toolbar));
                // browsing in it: into the largest folder, and the wheel turned back goes up again
                int into = ct.ChildCount[ct.Root] > 0 ? ct.ChildList[ct.ChildStart[ct.Root]] : -1;
                bool browsed = false;
                if (into >= 0 && ct.IsDir(into))
                {
                    AppState.I.Select(into);
                    AppState.I.Navigate(into);
                    await Idle();
                    bool inside = AppState.I.Folder == into && cv.FullInfo.Text.Contains(ct.GetName(into));
                    await Task.Delay(300);
                    await Capture(Path.Combine(dir, "chart-screen.png"));
                    cv.ChartBody.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
                    await Idle();
                    browsed = inside && AppState.I.Folder == ct.Root;
                }
                // the three charts of columns count every file below the folder once, whatever they sort it by
                long allBytes = 0, allFiles = 0;
                foreach (int d in ct.Descendants(ct.Root))
                    if (!ct.IsDir(d) && ct.MetricOf(d) > 0) { allBytes += ct.MetricOf(d); allFiles++; }
                bool counted = AppState.I.Folder == ct.Root;
                string countedHow = $"{allFiles:N0} files, {Format.Bytes(allBytes)}";
                foreach (var (kind, chart) in new[] { (ChartKind.Timeline, cv.Timeline), (ChartKind.Sizes, cv.Sizes), (ChartKind.Kinds, cv.Kinds) })
                {
                    cv.ShowChart(kind);
                    await Idle();
                    var got = chart.CountedForTest();
                    if (got.Bytes == allBytes && got.Files == allFiles) continue;
                    counted = false;
                    countedHow += $"; {kind}: {got.Files:N0} files, {Format.Bytes(got.Bytes)}";
                }
                cv.ShowChart(ChartKind.Bubbles);
                // C: every chart in turn, and round to the first
                var seen = new List<ChartKind>();
                for (int i = 0; i < Charts.All.Length; i++)
                {
                    cv.NextChart(1);
                    await Idle();
                    seen.Add(Settings.Current.Chart);
                }
                bool cycled = seen.Distinct().Count() == Charts.All.Length && seen.Last() == ChartKind.Bubbles;
                bool toWindow = cv.LeaveEnlarged() && Shown(TitleBar) && !Shown(NavigationBand) && cv.LeaveFullBtn.ToolTip as string != "Exit full screen (Esc)";   // Esc: the screen, then...
                bool toPage = cv.LeaveEnlarged() && Shown(NavigationBand) && Shown(StatusBar) && Shown(cv.ListCard) && !Shown(cv.LeaveFullBtn) && !cv.LeaveEnlarged();   // ...the window; then nothing is left to leave
                cv.ToggleFullScreen();   // F11 from the page, and another page opens
                await Idle();
                ShowView("files");
                await Idle();
                bool gaveBack = Shown(NavigationBand) && Shown(TitleBar) && Shown(StatusBar) && _current == "files";
                ShowView("explore");
                await Idle();
                bool asBefore = Shown(cv.ListCard) && !cv.ChartsOnlyForTest && !Shown(cv.LeaveFullBtn);
                cv.ShowChart(ChartKind.Sunburst);
                File.WriteAllText(Path.Combine(dir, "chart-room.txt"),
                    $"on the whole window, the row of the place, the status line and the folder list step aside: {window}; on the whole screen the title bar too: {screen}, " +
                    $"and the note on how to leave lies clear of the legend, the line under the chart and the page's buttons: {noteClear} ({(note.IsEmpty ? "not shown" : $"{note.X:0},{note.Y:0} {note.Width:0}x{note.Height:0}")}); " +
                    $"a folder opened in it and the wheel back up: {browsed}; the timeline, the file sizes and the kinds each add up to the folder ({countedHow}): {counted}; " +
                    $"C shows every chart in turn ({seen.Distinct().Count()} of {Charts.All.Length}): {cycled}; " +
                    $"Esc goes to the window: {toWindow}, then to the page: {toPage}; another page gives the window back: {gaveBack}, and Explore is as before: {asBefore}" + Environment.NewLine +
                    (window && screen && noteClear && browsed && counted && cycled && toWindow && toPage && gaveBack && asBefore ? "CHART ROOM PASSED" : "CHART ROOM FAILED"));
            }

            await CheckSidebar(Path.Combine(dir, "sidebar"));

            // the wheel and a click on every chart, as the window's own mouse messages, and the menu of charts
            File.WriteAllText(Path.Combine(dir, "chart-input.txt"), await ChartInputCheck(GetView<ExploreView>("explore")));

            // column headers sort: a click as a mouse would make it, on Explore, Largest files and Apps & games
            {
                ShowView("explore");
                var exv = GetView<ExploreView>("explore");
                await Task.Delay(300);
                ClickHeader(exv.TreeList, exv.NameColumn);
                await Task.Delay(400);
                await Capture(Path.Combine(dir, "sorted-explore-name.png"));
                ClickHeader(exv.TreeList, exv.SizeColumn);   // back to largest first
                ShowView("files");
                var lf = GetView<LargestFilesView>("files");
                await Task.Delay(800);
                ClickHeader(lf.List, lf.AgeColumn);
                await Task.Delay(400);
                await Capture(Path.Combine(dir, "sorted-files-age.png"));
                ShowView("apps");
                var av = GetView<AppsView>("apps");
                await Task.Delay(800);
                ClickHeader(av.List, av.AppColumn);
                ClickHeader(av.List, av.AppColumn);   // twice: Z to A
                await Task.Delay(400);
                await Capture(Path.Combine(dir, "sorted-apps-name-desc.png"));
            }

            // switching the theme while the app runs, from half way down Settings - as the user does it: every page
            // takes the other colours where it is (none is built again), Settings stays where it was scrolled to, and
            // Explore still shows the same folder.  Pictures of the pages afterwards show anything left in the old colours.
            int folder = AppState.I.Folder;
            ShowView("explore");
            var oldExplore = GetView<ExploreView>("explore");
            ShowView("settings");
            var themePage = GetView<SettingsView>("settings");
            themePage.ShowCategory("theme");   // where "Light or dark" is
            await Task.Delay(300);
            // The shorter Classic settings can fit in full. Exercise a real scroll in that layout too.
            double heightBeforeSwitch = Height;
            var scroll = themePage.Scroller;
            if (scroll.ScrollableHeight == 0)
            {
                Height = MinHeight;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            scroll?.ScrollToVerticalOffset(scroll.ScrollableHeight / 2);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            double before = scroll?.VerticalOffset ?? -1;
            var bg = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color;
            // every colour of the theme as pages built in code hold it (Theme.Live)
            var themeKeys = Application.Current.Resources.Keys.OfType<string>().Where(k => Application.Current.Resources[k] is SolidColorBrush).OrderBy(k => k).ToList();
            foreach (var k in themeKeys) Theme.Live(k);
            bool NoticeMatches() => ToastCard.IsVisible && ToastCard.Background == FindResource(Theme.IsLight ? "SelectionBg" : "PathBg") &&
                ToastCard.BorderBrush == FindResource("Accent") && Theme.ColorOf(ToastTitle.Foreground) == Theme.ColorOf((Brush)FindResource(Theme.IsLight ? "OnPick" : "Text")) &&
                Theme.ColorOf(ToastSign.Fill) == Theme.ColorOf((Brush)FindResource(Theme.IsLight ? "OnPickSoft" : "Text2"));
            Toast("Theme check");
            bool notice = NoticeMatches();
            // picked in Settings' own "Light or dark", which also shows the other side's themes to choose from
            var otherSide = Descendants<RadioButton>(GetView("settings")).FirstOrDefault(b => b.Content as string == (Theme.IsLight ? "Dark" : "Light"));
            if (otherSide != null) otherSide.IsChecked = true;
            await Task.Delay(400);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            double after = scroll?.VerticalOffset ?? -2;
            notice &= NoticeMatches();
            ToastClose_Click(null, null);
            await Capture(Path.Combine(dir, "theme-switched-settings.png"));
            Height = heightBeforeSwitch;
            foreach (var key in new[] { "home", "explore", "changes", "clean" })
            {
                ShowView(key);
                await Task.Delay(500);
                await Capture(Path.Combine(dir, "theme-switched-" + key + ".png"));
            }
            bool samePage = ReferenceEquals(oldExplore, GetView<ExploreView>("explore"));
            var stale = themeKeys.Where(k => !(Theme.Live(k) is SolidColorBrush live) || live.IsFrozen ||
                                             live.Color != ((SolidColorBrush)Application.Current.Resources[k]).Color).ToList();
            bool recoloured = ((SolidColorBrush)Application.Current.Resources["Bg"]).Color != bg;
            File.WriteAllText(Path.Combine(dir, "theme-switch.txt"),
                $"now light: {Theme.IsLight}; colors changed: {recoloured}; notification follows theme: {notice}; same Explore page (not built again): {samePage}; " +
                $"Settings scroll kept: {Math.Abs(after - before) < 1} ({before:N0} -> {after:N0}); same folder: {AppState.I.Folder == folder}; view: {_current}" +
                Environment.NewLine + "colors a page built in code would keep from the old theme: " + (stale.Count == 0 ? "none" : string.Join(", ", stale)) +
                Environment.NewLine + (stale.Count == 0 && recoloured && notice && samePage && Math.Abs(after - before) < 1 && before > 0 && AppState.I.Folder == folder ? "THEME SWITCH PASSED" : "THEME SWITCH FAILED"));

            // Every look, one after the other, the way picking it in Settings puts it on: the colours are that look's,
            // no page is built again, and none built in code keeps a colour of the look before.  A picture of Explore
            // and of Overview in each shows what it is like.
            {
                var wrong = new List<string>();
                string darkWas = Theme.DarkName, lightWas = Theme.LightName;
                bool wasLight = Theme.IsLight;
                int shown = 0;
                foreach (bool light in new[] { false, true })
                    foreach (var look in Theme.Looks(light))
                    {
                        if (light) Theme.LightName = look.Name; else Theme.DarkName = look.Name;
                        Theme.Apply(light ? ThemeMode.Light : ThemeMode.Dark);
                        Recolor();
                        string name = "look-" + look.Name.Replace(' ', '-').ToLowerInvariant();
                        foreach (string page in new[] { "explore", "home" })
                        {
                            ShowView(page);
                            await Task.Delay(350);
                            await Capture(Path.Combine(dir, name + "-" + page + ".png"));
                        }
                        var left = themeKeys.Where(k => Theme.ColorOf(Theme.Live(k)) != Theme.ColorOf((Brush)Application.Current.Resources[k])).ToList();
                        if (((SolidColorBrush)Application.Current.Resources["Bg"]).Color != Visuals.FromArgb(look.Bg) || Theme.IsLight != light || left.Count > 0 ||
                            !ReferenceEquals(oldExplore, GetView<ExploreView>("explore")))
                            wrong.Add(look.Name + (left.Count > 0 ? " (" + string.Join(", ", left) + ")" : ""));
                        shown++;
                    }
                Theme.DarkName = darkWas;
                Theme.LightName = lightWas;
                Theme.Apply(wasLight ? ThemeMode.Light : ThemeMode.Dark);
                Recolor();
                File.WriteAllText(Path.Combine(dir, "looks.txt"),
                    $"looks put on one after the other: {shown}; not as they should be: " + (wrong.Count == 0 ? "none" : string.Join("; ", wrong)) + Environment.NewLine +
                    (shown == Theme.Looks(false).Count + Theme.Looks(true).Count && shown >= 6 && wrong.Count == 0 ? "LOOKS PASSED" : "LOOKS FAILED"));
            }

            // The simple view, through its own switch ("More tools" / "Fewer tools" under the list of tools): the
            // list shortens and comes back, Explore and Overview leave out and get back what the simple view does
            // without, a tool opened another way joins the list - and the page and its folder stay as they were.
            {
                ShowView("explore");
                var explore = GetView<ExploreView>("explore");
                var home = GetView<HomeView>("home");
                int shownFolder = AppState.I.Folder;
                // a tab without room in the row is hidden there and stands in the menu of More tools; a tool that is left out is collapsed
                int Listed() => _navMap.Values.Count(b => b.Visibility != Visibility.Collapsed);
                // A real cleanup measurement can still be running when this check reaches the short list.
                var basic = new HashSet<string> { "home", "explore", "rename", "settings", "about", "log", "scans", "errors", "notifications" };
                bool ShortListMatches(string opened = null) => _navMap.All(entry =>
                    (entry.Value.Visibility != Visibility.Collapsed) == (basic.Contains(entry.Key) ||
                    entry.Key == opened || Loading.GetPending(entry.Value) > 0));
                async Task ClickMore()   // marked, as a click, a key or a screen reader marks it
                {
                    NavMore.IsChecked = true;
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                int all = Listed();
                await ClickMore();
                int few = Listed();
                bool shortList = ShortListMatches();
                bool bare = Settings.Current.Simple && explore.Switches.Visibility != Visibility.Visible && (string)NavMore.Content == "More tools";
                int pending = Loading.GetPending(NavCommander);
                var panel = AddActivity("commander");
                RefreshActivityCounts();
                bool shared = Loading.GetPending(NavCommander) == pending + 1 && NavCommander.Visibility != Visibility.Collapsed;
                var compare = AddActivity(CompareView.Page);
                RefreshActivityCounts();
                shared &= Loading.GetPending(NavCommander) == pending + 2;
                RemoveActivity(panel);
                shared &= Loading.GetPending(NavCommander) == pending + 1;
                RemoveActivity(compare);
                shared &= Loading.GetPending(NavCommander) == pending && ShortListMatches();
                await Capture(Path.Combine(dir, "simple-explore.png"));
                ShowView("home");
                await Task.Delay(300);
                await Capture(Path.Combine(dir, "simple-home.png"));
                ShowView("dupes");   // as "Add to Duplicates…" opens it
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                bool joined = ShortListMatches("dupes") && NavDupes.Visibility == Visibility.Visible && NavDupes.IsChecked == true;
                ShowView("explore");
                await ClickMore();
                bool back = !Settings.Current.Simple && Listed() == all && explore.Switches.Visibility == Visibility.Visible &&
                            (string)NavMore.Content == "Fewer tools" && ReferenceEquals(explore, GetView<ExploreView>("explore")) && AppState.I.Folder == shownFolder && _current == "explore";
                File.WriteAllText(Path.Combine(dir, "simple-view.txt"),
                    $"tools in the list: {all}; in the simple view: {few}; what the simple view leaves out is left out: {bare}; Duplicates, opened another way, joined the list: {joined}; " +
                    $"Commander and Compare share one tab and task count: {shared}; everything back, same Explore page and folder: {back}" + Environment.NewLine +
                    (all == 20 && shortList && bare && shared && joined && back ? "SIMPLE VIEW PASSED" : "SIMPLE VIEW FAILED"));
            }

            await CheckExploreOptions(dir);   // Explore's filters, its bars by level and the treemap's light
            await CheckMemoryCard(dir);       // the memory figure in the title bar and the card that opens on pointing at it

            await CheckSettings(dir);

            // Two reads on one page, then a visit to a different page while the second read is still running.
            ShowView("about");
            var about = GetView("about");
            async Task<bool> LoadingMoves()
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var sweep = PageLoadingBar.Template?.FindName("SweepOffset", PageLoadingBar) as TranslateTransform;
                return PageLoadingBar.IsVisible && sweep?.HasAnimatedProperties == true;
            }
            using (Loading.Begin(about))
            {
                using (Loading.Begin(about)) { }
                if (!await LoadingMoves()) throw new InvalidOperationException("Completing one read stopped the other read's animation.");
                ShowView("settings");
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                if (PageLoadingBar.IsVisible) throw new InvalidOperationException("Loading appeared on an idle page.");
                ShowView("about");
                if (!await LoadingMoves()) throw new InvalidOperationException("Returning to a busy page lost its animation.");
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (PageLoadingBar.IsVisible) throw new InvalidOperationException("Loading stayed visible after the last read.");
            FinishRender(dir, checkDelete, translated: false);
        }

        // A picture can be written even when the checks beside it failed. Keep all
        // the pictures and reports, but signal success only when each check passed.
        static void FinishRender(string dir, bool checkDelete, bool translated)
        {
            var reports = new List<string> { "align" };
            if (checkDelete) reports.Add("delete");
            if (!translated) reports.AddRange(new[] { "chart-room", "sidebar", "chart-input", "theme-switch", "looks",
                "simple-view", "explore-options", "memory-card", "chart-previews", "settings-search" });
            foreach (string name in reports)
            {
                string path = Path.Combine(dir, name + ".txt");
                if (File.ReadLines(path).LastOrDefault() != name.Replace('-', ' ').ToUpperInvariant() + " PASSED")
                    throw new InvalidOperationException("Check failed. See " + name + ".txt.");
            }
            File.WriteAllText(Path.Combine(dir, "render-all.ok"), "ok");
        }

        // Set these before Home starts its first read. No sample picture needs to wait on a real device.
        void PrepareSampleDrives()
        {
            // The shared address bar also shows volume names, so every sample screenshot uses the same made-up PC.
            HomeView.FakeDrives = new List<VolumeInfo>
            {
                new VolumeInfo { Root = @"C:\", Letter = 'C', Label = "Windows", FileSystem = "NTFS", TotalBytes = 931L << 30, FreeBytes = 464L << 30, Kind = DriveKind.Fixed, SeekPenalty = false, Trim = true, BusType = "NVMe", IsReady = true, JournalActive = true },
                new VolumeInfo { Root = @"D:\", Letter = 'D', Label = "Data", FileSystem = "NTFS", TotalBytes = 1863L << 30, FreeBytes = 642L << 30, Kind = DriveKind.Fixed, SeekPenalty = true, Trim = false, BusType = "SATA", IsReady = true, JournalActive = false },
                new VolumeInfo { Root = @"E:\", Letter = 'E', Label = "Backup", FileSystem = "exFAT", TotalBytes = 931L << 30, FreeBytes = 212L << 30, Kind = DriveKind.Removable, BusType = "USB", IsReady = true, Eject = new Core.Drives.DriveReader.EjectTarget("demo-volume", "demo-device", 2) },
            };
            if (int.TryParse(Arg("--fake-drives"), out int many) && many >= 0)   // (so many of them)
            {
                while (HomeView.FakeDrives.Count > many) HomeView.FakeDrives.RemoveAt(HomeView.FakeDrives.Count - 1);
                for (int i = HomeView.FakeDrives.Count; i < many; i++)
                    HomeView.FakeDrives.Add(new VolumeInfo { Root = (char)('C' + i) + @":\", Letter = (char)('C' + i), Label = "Archive " + i, FileSystem = "NTFS", TotalBytes = (long)(i + 1) * 931 << 30, FreeBytes = (long)(i * 97 % 700) << 30, Kind = DriveKind.Fixed, BusType = "SATA", IsReady = true });
            }
            if (Arg("--slow-drives") is string slow)   // (letters of drives that are still to answer)
                DriveWatch.SlowForTest = slow.ToDictionary(letter => letter + @":\", _ => new TaskCompletionSource<VolumeInfo>());
            // and a made-up Linux distro beside them (never this PC's own in a picture)
            HomeView.FakeDistros = new List<WslDistro>
            {
                new WslDistro { Name = "Ubuntu-24.04", Version = 2, IsDefault = true, DiskFile = @"C:\Users\Alex\AppData\Local\wsl\ubuntu\ext4.vhdx", DiskFileBytes = 23L * (1L << 30) + (612L << 20) },
            };
            if (int.TryParse(Arg("--demo-drive"), out int large))   // (the made-up C: this large, with the same files on it)
            {
                Spacetide.Cli.DemoTree.DriveGB = large;
                HomeView.FakeDrives[0].TotalBytes = (long)large << 30;
                HomeView.FakeDrives[0].FreeBytes = (long)(large - 470) << 30;
                Spacetide.Cli.DemoTree.FilmFreeGB = large - 470;   // (its scan says the same)
            }
            if (Arg("--action")?.StartsWith("readable-check") == true) HomeView.FakeDrives[0].FreeBytes = HomeView.FakeDrives[0].TotalBytes / 50;   // (its warning is read too)
            if (Arg("--demo-tree") is string film)   // (a drive of its own for a film, and exactly this much free on it)
            {
                Spacetide.Cli.DemoTree.FilmLines = File.ReadAllLines(film);
                if (double.TryParse(Arg("--demo-free"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double free))
                {
                    Spacetide.Cli.DemoTree.FilmFreeGB = free;
                    HomeView.FakeDrives[0].FreeBytes = (long)(free * (1L << 30));
                }
                Actions.Film = HomeView.FakeDrives[0];
                if (Arg("--action")?.StartsWith("real:R") == true)   // (a second drive, whose files are really copied)
                    HomeView.FakeDrives.Add(new VolumeInfo { Root = @"R:\", Letter = 'R', Label = "Media", FileSystem = "NTFS", TotalBytes = 1863L << 30, FreeBytes = 64L << 30, Kind = DriveKind.Fixed, SeekPenalty = false, Trim = true, BusType = "NVMe", IsReady = true });
            }
            DrivesView.Fake = Spacetide.Cli.DemoDrives.Make(DateTime.Now);
            DrivesView.FakeTests = Spacetide.Cli.DemoDrives.Tests(DateTime.Now, DrivesView.Fake);
            DrivesView.FakeRecord = Spacetide.Cli.DemoDrives.Record(DateTime.Now, DrivesView.Fake);
        }

        // A failed check must also fail the process, even if its screenshot was saved.
        internal static bool FinishCheck(string file, List<string> report, string name, bool passed)
        {
            report.Add(name + (passed ? " PASSED" : " FAILED"));
            File.WriteAllLines(file, report);
            return passed;
        }

        async Task RenderToPng()
        {
            string all = Arg("--render-all");
            if (all != null)
            {
                try { await RenderAll(all, Arg("--scan") ?? "C:\\Windows"); }
                catch (Exception ex)
                {
                    App.WriteCrash("render-all", ex);
                    File.WriteAllText(Path.Combine(all, "render-all.error.txt"), ex.ToString());
                    Application.Current.Shutdown(1);
                    return;
                }
                Application.Current.Shutdown();
                return;
            }
            string output = Arg("--render");
            bool checksPassed = true;
            try
            {
                if (Arg("--dialog") == "permissions")
                {
                    await PermissionReportDialog.PreviewForDocs(this, output, Arg("--narrow") != null);
                    Application.Current.Shutdown();
                    return;
                }
                bool sampleData = Arg("--sample-data") != null || Arg("--demo") != null;
                // --schedule "weekly 68 01:00": the Settings page as it is with that schedule of all drives (nothing is saved)
                if (Arg("--schedule") is string picturedSchedule)
                {
                    Settings.Current.Schedule = ScanSchedule.Parse(picturedSchedule);
                    if (sampleData) BackgroundTasks.PlanForPictures = () => BackgroundTasks.SamplePlan(Arg("--plan"));   // --plan works, waits
                    Settings.Current.ScheduleAllDrives = !Settings.Current.ScheduleSelected;
                    if (sampleData && Arg("--schedule-drives") is string letters)
                    {
                        Settings.Current.ScheduleAllDrives = false;
                        Settings.Current.ScheduleSelected = true;
                        Settings.Current.TrayMode = Settings.Current.StartInTray = true;
                        foreach (var disk in HomeView.FakeDrives.Where(item => letters.Contains(item.Letter)))
                            Settings.Current.ScheduleVolumes[disk.Letter] = "sample-" + disk.Letter;
                    }
                }
                string scan = Arg("--scan");
                if (Arg("--folds-open") != null) Views.V.OpenAllFolds = true;   // every "more settings" open, to see what is under them
                if (Arg("--simple") != null)   // the optional simple view
                {
                    Settings.Current.Simple = true;
                    ApplySimple();
                }
                CleanupView.NothingRunningForScreenshots = sampleData;
                // the made-up drive's searches, for the Search page as it opens (settings are not saved in render runs)
                if (sampleData && Settings.Current.RecentSearches.Count == 0)
                    Settings.Current.RecentSearches.AddRange(new[] { "*.mp4", "budget 2025", "IMG_2024", "*.iso", "invoice", "node_modules" });
                if (!string.IsNullOrEmpty(scan) || sampleData)
                {
                    var tree = sampleData ? Spacetide.Cli.DemoTree.Make(DateTime.Now)
                                    : await Task.Run(() => ScanEngine.Scan(new ScanOptions { Path = scan, Method = ScanMethod.Auto }, new ScanProgress(), CancellationToken.None));
                    if (sampleData && Arg("--view") == "changes") Spacetide.Cli.DemoHistory.Follow(tree);
                    AppState.I.SetTree(tree);
                    if (tree.IsSet) Settings.Current.RememberSet(tree.Target);   // its card on Overview (kept in memory only here)
                    if (AppState.I.AppsLoading != null) await AppState.I.AppsLoading;
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                    AppState.I.Apps.Attach(sampleData ? null : tree);   // the made-up drive never shows the apps of this PC
                    string folder = Arg("--folder");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        int n = tree.FindByPath(folder);
                        if (n >= 0)
                        {
                            AppState.I.Select(n);
                            AppState.I.Navigate(n);
                        }
                    }
                }
                string color = Arg("--color");
                if (Enum.TryParse(Arg("--chart-theme"), true, out ChartTheme chartTheme) && Enum.IsDefined(typeof(ChartTheme), chartTheme))
                    foreach (var info in Charts.All)
                        if (info.Kind != ChartKind.Treemap || chartTheme != ChartTheme.Original) Settings.Current.Appearance(info.Kind).SelectTheme(chartTheme);
                if (Arg("--chart-beside") != null) Settings.Current.ExploreChartPosition = ChartPosition.Right;
                if (Arg("--chart-below") != null) Settings.Current.ExploreChartPosition = ChartPosition.Bottom;
                if (Arg("--closed") == "folders") Settings.Current.ExploreTreeVisible = false;
                else if (Arg("--closed") == "charts") Settings.Current.ExploreChartVisible = false;
                if (Arg("--chart-capacity") != null) Settings.Current.TreemapFreeSpace = Settings.Current.TreemapOtherSpace = true;
                if (Arg("--no-free-space") != null) Settings.Current.TreemapFreeSpace = Settings.Current.FolderMapFreeSpace = false;   // a chart of the files alone
                if (Arg("--no-sidebar") != null) { Settings.Current.PagesAtSide = false; ApplySidebar(); }
                if (Arg("--pages-at-side") != null) { Settings.Current.PagesAtSide = true; ApplySidebar(); }   // as Ctrl+B shows it
                if (Arg("--settings-times") != null) await TimeSettings(output + ".settings-times.tsv");
                string view = Arg("--view") ?? (AppState.I.Tree != null ? "explore" : "home");
                string locations = Arg("--locations");
                if (view == "recover" && locations != null) GetView<RecoverView>(view).InitialLocations = ScanSet.Canonical(locations);
                if (int.TryParse(Arg("--pins"), out int pins) && AppState.I.Tree != null) PinForPicture(pins);
                ShowView(view);
                if (GetView("explore") is ExploreView ev)
                {
                    ev.ApplyPaneLayout();
                    if (color == "type" || color == "age")
                    {
                        var coloring = color == "type" ? ChartColoring.FileTypes : ChartColoring.Activity;
                        foreach (var info in Charts.All)
                            if (info.Kind != ChartKind.FolderMap) ev.ChangeChartColoring(info.Kind, coloring);
                    }
                    else if (color == "folder" || color == "extensions")
                        ev.ChangeChartColoring(ChartKind.Treemap, color == "extensions" ? ChartColoring.Extensions : ChartColoring.Items);
                    else if (color == "folders" || color == "files")
                        ev.ChangeChartColoring(ChartKind.Sunburst, color == "folders" ? ChartColoring.Folders : ChartColoring.Files);
                    if (Arg("--names") == "off") ev.ToggleNames();
                    if (Arg("--enlarge") != null) ev.ChartsOnlyMenuForTest().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));   // the chart on the whole window
                    if (Arg("--fullscreen") != null) ev.ToggleFullScreen();            // ...on the whole screen (as it is laid out: the window stays where it is)
                    if (Arg("--treemap") != null) ev.ShowChart(ChartKind.Treemap);
                    else if (Enum.TryParse(Arg("--chart") ?? "", true, out ChartKind chart) && Enum.IsDefined(typeof(ChartKind), chart)) ev.ShowChart(chart);
                    if (Arg("--add-charts") is string added)   // charts beside it, as its button adds them: --add-charts treemap,bars
                        foreach (var kind in Charts.ReadPanels(added)) ev.AddChartPanel(kind);
                    string pick = Arg("--select");   // selected only, as with a click in the list: the chart marks it
                    if (!string.IsNullOrEmpty(pick) && AppState.I.Tree?.FindByPath(pick) is int p && p >= 0) AppState.I.Select(p);
                    if (Arg("--action") == "lines") Controls.FolderLines.Of(GetView<ExploreView>("explore").Folders).Over(true);   // (as with the mouse over the list)
                }
                // Exercise the same accepted locations as the picker, without opening a native dialog during renders.
                if (locations is string chosen)
                {
                    if (view == "dupes")
                    {
                        var dupes = GetView<DuplicatesView>(view);
                        dupes.SetLocations(ScanSet.Canonical(chosen));
                        await dupes.RunSearchForTest();
                    }
                    else if (view == "rename") GetView<RenameView>(view).AddPaths(ScanSet.Parts(chosen));
                    else if (view == "apps") GetView<AppsView>(view).Locations.SetTarget(ScanSet.Canonical(chosen));
                    else if (view == "drives") GetView<DrivesView>(view).ShowDrives(ScanSet.Canonical(chosen));
                    else if (view != "recover") await OpenLocations(view, ScanSet.Canonical(chosen));
                }
                await WarmUpForTest();   // --warm-up: the page as a user finds it a few seconds after the start (a search's time)
                Dialogs.PictureIn = Arg("--action")?.EndsWith("-check") == true || Arg("--film") != null ? null : RootGrid;   // (a check answers the real windows)
                if (view == "search") SearchFor(Arg("--action") is string words && words != "rename-import-check" ? words : "");
                // The cross-page refresh check starts with an empty list. Rename treats other actions as a starting folder.
                else if (Arg("--action") != "refresh-check" && (view != "recover" || locations == null || Arg("--action") != null))
                    (GetView(view) as IRenderPrep)?.PrepareForRender(Arg("--action"));
                if (view == "recover") await GetView<RecoverView>(view).LabForRender;
                if (view == "rename") checksPassed &= await GetView<RenameView>(view).RenderSteps;
                if (view == "drives") checksPassed &= await GetView<DrivesView>(view).RenderSteps;
                if (view == "commander") await GetView<CommanderView>(view).RenderSteps;
                if (GetView(view) is LogView log) await log.Prepared;
                if (Arg("--dialog") is "set" or "add" or "restore-to" or "folder")
                {
                    // Dialogs over the page, as they open. --dialog-drives N: with so many made-up drives
                    if (int.TryParse(Arg("--dialog-drives"), out int driveCount))
                        HomeView.FakeDrives = Enumerable.Range(0, driveCount).Select(i => i < HomeView.FakeDrives.Count ? HomeView.FakeDrives[i] : new VolumeInfo
                        {
                            Root = (char)('C' + i) + @":\", Letter = (char)('C' + i), Label = i == 4 ? "A drive with a rather long name for its place" : "Disk " + (i + 1), FileSystem = "NTFS",
                            Kind = DriveKind.Fixed, TotalBytes = 256L << 30, FreeBytes = (i == 4 ? 9L : 80L) << 30, IsReady = true,
                        }).ToList();
                    var cur = AppState.I.Tree;
                    FrameworkElement card;
                    if (Arg("--dialog") == "add")
                        card = ScanSetDialog.ForRender(Arg("--dialog-target"), new List<VolumeInfo>(), view == "delete" ? LocationUse.Delete : view == "copy" ? LocationUse.Copy : LocationUse.Add, Arg("--action"));
                    else if (Arg("--dialog") == "folder")
                        card = ScanSetDialog.ForRender(Arg("--dialog-target"), new List<VolumeInfo>(HomeView.FakeDrives ?? ScanSet.LocalDrives()), LocationUse.Folder, Arg("--dialog-steps"));
                    else if (Arg("--dialog") == "restore-to")
                        card = GetView<RecoverView>("recover").WhereForRender(HomeView.FakeDrives != null ? DriveWatch.List() : new List<VolumeInfo>(), Arg("--dialog-target"));
                    else card = ScanSetDialog.ForRender(Arg("--dialog-target") ?? (cur != null && cur.IsSet ? cur.Target : null), new List<VolumeInfo>(HomeView.FakeDrives ?? ScanSet.LocalDrives()),
                        view switch
                        {
                            "recover" => LocationUse.Recover,
                            "explore" or "files" or "types" => LocationUse.Browse,
                            "rename" or "delete" => LocationUse.FindFiles,
                            "dupes" => LocationUse.Compare,
                            "drives" => LocationUse.Drives,
                            "copy" => LocationUse.Organize,
                            "changes" => LocationUse.Filter,
                            _ => LocationUse.Scan
                        }, Arg("--dialog-steps"));
                    card.HorizontalAlignment = HorizontalAlignment.Center;
                    card.VerticalAlignment = VerticalAlignment.Center;
                    var overlay = new Grid { Background = (Brush)FindResource("Scrim") };
                    Grid.SetRowSpan(overlay, RootGrid.RowDefinitions.Count);
                    Grid.SetColumnSpan(overlay, 2);
                    overlay.Children.Add(card);
                    RootGrid.Children.Add(overlay);
                }
                if (Arg("--dialog") == "scan-offer") await PictureScanOffer(Arg("--dialog-target"), Arg("--dialog-steps"));
                if (Arg("--dialog") == "space-alert") await PictureSpaceAlert(Arg("--dialog-steps"));
                if (Arg("--dialog") is "search-guide" or "search-start" or "search-ask")
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (Arg("--dialog") == "search-guide") ToggleSearchGuide();
                    else OpenStart();
                    if (Arg("--dialog") == "search-ask")
                    {
                        await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                        Descendants<Button>(_start).First(b => b.Style == V.StyleOf("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                }
                if (Arg("--dialog") == "order") ChartOrderDialog.Choose(this, Settings.Current.ChartOrder, Settings.Current.Chart);
                if (Arg("--dialog") == "toast") Toast(Words.Get("List cleared. No files were deleted."), Words.Get("Undo"), () => { });
                if (Arg("--dialog") == "toast-next") Toast(Words.Get("Stopped") + "\n" + string.Format(Words.Get("Next task started: {0}."), string.Format(Words.Get("Copy {0}"), @"D:\Photos\2024")), Words.Get("Show"), () => { });
                if (Arg("--dialog") is string pin && pin.StartsWith("pin:")) { Pins.Open(this, pin.Substring(4)); await Task.Delay(400); }   // (what is said of one that is not there)
                if (Arg("--dialog") == "toast-long") Toast(string.Format(Words.Get("Scanned {0} files in {1} with a standard scan"), 307912, Format.Duration(TimeSpan.FromSeconds(41))) + ". " + Words.Get(ScanEngine.FolderReason));
                if (Arg("--dialog") == "traymenu")
                {
                    // the notification-area icon's menu, drawn where it opens (bottom right), without opening it: a
                    // context menu cannot sit in a page, so its lines move into a box drawn as the menu's template is
                    var context = new ContextMenu();
                    BackgroundTasks.Fill(context, BackgroundTasks.FactsForPicture(Arg("--action")));
                    var lines = context.Items.Cast<object>().ToList();
                    context.Items.Clear();
                    var stack = new StackPanel { MinWidth = 200 };
                    foreach (var line in lines) stack.Children.Add((UIElement)line);
                    var menu = new Border
                    {
                        Background = (Brush)FindResource("Elevated"),
                        BorderBrush = (Brush)FindResource("BorderBrush"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(5),
                        Child = stack,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 24, 40),
                    };
                    System.Windows.Documents.TextElement.SetFontSize(menu, 13);
                    var overlay = new Grid();
                    Grid.SetRowSpan(overlay, RootGrid.RowDefinitions.Count);
                    Grid.SetColumnSpan(overlay, 2);
                    overlay.Children.Add(menu);
                    RootGrid.Children.Add(overlay);
                }
                if (Arg("--dialog") == "arrange")
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    SetArranging(true);
                    UpdateLayout();
                }
                if (Arg("--dialog") is "layout" or "dock" or "refresh" or "locations" && GetView("explore") is ExploreView arranged)
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (Arg("--dialog") == "dock")
                    {
                        SetArranging(true);
                        UpdateLayout();
                        var grip = arranged.ChartGrip;
                        var start = new Point(grip.ActualWidth / 2, grip.ActualHeight / 2);
                        var target = Arg("--dialog-target") == "left" ? new Point(4, arranged.Body.ActualHeight / 2)
                            : new Point(arranged.Body.ActualWidth / 2, arranged.Body.ActualHeight - 4);
                        var delta = target - grip.TranslatePoint(start, arranged.Body);
                        grip.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(start.X, start.Y));
                        grip.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(delta.X, delta.Y));
                    }
                    else
                    {
                        // the View menu, the one beside Refresh or the one with the locations, drawn under its button without opening it (as the tray menu above)
                        bool refresh = Arg("--dialog") == "refresh", places = Arg("--dialog") == "locations";
                        var panel = view == "commander" ? Descendants<Controls.FilePanel>(this).First() : null;
                        if (places)
                        {
                            if (panel != null) panel.ChoosePlace();
                            else OfferLocations(arranged.Locations, "explore");
                            await Task.Delay(500);   // (its drives come when they were read)
                        }
                        if (refresh && AppState.I.Tree?.FullIndex is FileTree sample)   // (the made-up scan does not say how its drive was read)
                            sample.FactsByDrive ??= new System.Collections.Generic.Dictionary<string, FileTree.DriveFacts> { [sample.RootPath] = new FileTree.DriveFacts() };
                        FrameworkElement under = panel != null ? panel.Place : places ? arranged.Locations : refresh ? RefreshMore : ViewMenu;
                        var context = places ? under.ContextMenu : refresh ? BuildRefreshMenu() : BuildViewMenu();
                        var lines = context.Items.Cast<object>().ToList();
                        context.Items.Clear();
                        var stack = new StackPanel { MinWidth = 200 };
                        foreach (var line in lines) stack.Children.Add((UIElement)line);
                        var at = under.TranslatePoint(new Point(0, under.ActualHeight + ButtonMenu.Gap), RootGrid);
                        var menu = new Border
                        {
                            Background = (Brush)FindResource("Elevated"), BorderBrush = (Brush)FindResource("BorderBrush"),
                            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(5), Child = stack,
                            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(at.X, at.Y, 0, 0),
                        };
                        System.Windows.Documents.TextElement.SetFontSize(menu, 13);
                        var overlay = new Grid();
                        Grid.SetRowSpan(overlay, RootGrid.RowDefinitions.Count);
                        Grid.SetColumnSpan(overlay, 2);
                        overlay.Children.Add(menu);
                        RootGrid.Children.Add(overlay);
                    }
                }
                if (Arg("--dialog") is "confirm" or "info" or "error" or "unforeseen" or "tracking" or "paste-copy")
                {
                    // a message box over the page, as it opens
                    var card = Dialogs.ForRender(Arg("--dialog"));
                    card.LayoutTransform = null;
                    card.HorizontalAlignment = HorizontalAlignment.Center;
                    card.VerticalAlignment = VerticalAlignment.Center;
                    var overlay = new Grid { Background = (Brush)FindResource("Scrim") };
                    Grid.SetRowSpan(overlay, RootGrid.RowDefinitions.Count);
                    Grid.SetColumnSpan(overlay, 2);
                    overlay.Children.Add(card);
                    RootGrid.Children.Add(overlay);
                }
                // Scan cards as a drive is read: "scan" and "scan-hdd" for Fast scan, and "scan-slow", "scan-off"
                // and "scan-other" for the reasons a standard scan is used.
                string scanCard = Arg("--dialog") ?? "";
                if (scanCard == "scan" || scanCard.StartsWith("scan-", StringComparison.Ordinal))
                {
                    _scanHasNtfsHardDisk = scanCard == "scan-hdd";
                    bool slowCard = scanCard != "scan" && !_scanHasNtfsHardDisk;
                    ScanTitle.Text = string.Format(Words.Get("Scanning {0}"), Words.Label(scanCard == "scan-other" ? @"N:\" : _scanHasNtfsHardDisk ? @"D:\" : @"C:\"));
                    ShowScanCounts(slowCard ? 412380 : 1284332, slowCard ? 58214 : 181204, (slowCard ? 96L : 312L) << 30);
                    _scanWhySlow = scanCard == "scan-slow" ? ScanEngine.NeedsAdministrator
                                 : scanCard == "scan-off" ? "Fast scan is switched off"
                                 : scanCard == "scan-other" ? "Fast scan cannot read N: (ReFS): it reads NTFS, exFAT and FAT drives" : null;
                    SwitchToInstant.Visibility = scanCard == "scan-slow" ? Visibility.Visible : Visibility.Collapsed;
                    _scanFileSystem = scanCard == "scan-other" ? "ReFS" : "NTFS";
                    _scanModeShown = null;
                    ShowScanMode(slowCard ? "Directory enumeration" : "NTFS MFT");
                    ShowScanFraction(slowCard ? -1 : 0.62);
                    ScanPath.Text = slowCard ? @"C:\Users\Alex\AppData\Local\Packages\Microsoft.WindowsStore" : ScanProgress.Said("Reading the drive", Words.Get) + "…";
                    if (scanCard == "scan-other") ScanPath.Text = @"N:\Projects\website\node_modules";
                    else if (scanCard == "scan-linux")
                    {
                        // "scan-linux": a Linux distro of WSL listing itself
                        ScanTitle.Text = string.Format(Words.Get("Scanning {0}"), Words.Label(@"\\wsl.localhost\Ubuntu-24.04"));
                        _scanFileSystem = "WSL";
                        _scanModeShown = null;
                        ShowScanMode(WslScanner.Method);
                        ScanPath.Text = @"\\wsl.localhost\Ubuntu-24.04\home\sam\projects\api\node_modules";
                    }
                    // (the scan behind the card was made the same way: this is the drive being scanned again)
                    else if (slowCard) StatusTook.Text = StatusTook.Text.Replace("Fast scan in 2.8 s", "Standard scan in 41 s");
                    ScanFooter.Visibility = Visibility.Visible;
                    TrackScan("explore");
                    if (sampleData && _current == "explore" && (scanCard == "scan" || scanCard == "scan-slow"))
                    {
                        var sample = AppState.I.Tree;
                        if (!slowCard)
                        {
                            var live = new LiveScan(ScanSet.Canonical(new[] { sample.RootPath, @"D:\" }));
                            live.Parts[0].Ready = sample;
                            live.Parts[0].Volume = new VolumeInfo { Root = sample.RootPath, TotalBytes = sample.VolumeTotalBytes, FreeBytes = sample.VolumeFreeBytes };
                            var drive = live.Parts[1];
                            drive.Previous = sample;
                            drive.PreviousRoot = sample.FindByPath(@"C:\Users\Alex");
                            drive.Progress = new ScanProgress();
                            drive.Volume = new VolumeInfo { Root = drive.Path, TotalBytes = 500L << 30, FreeBytes = 128L << 30 };
                            sample = live.Snapshot(sample.Metric, sample.RecentDays, null, CancellationToken.None);
                            ScanTitle.Text = string.Format(Words.Get("Scanning {0}"), Words.Label(live.Target));
                            ScanPath.Text = ScanProgress.Said(string.Format(ScanProgress.DrivesAtOnce, live.Parts.Length), Words.Get);
                        }
                        else
                        {
                            sample.LiveSession = new LiveScan(sample.Target);
                            sample.LiveSession.Parts[0].Progress = new ScanProgress();
                        }
                        AppState.I.SetTree(sample);
                        ShowScanCounts(sample.Files[sample.Root], sample.Dirs[sample.Root], sample.Alloc[sample.Root]);
                        UpdateStatus();
                    }
                }
                // the page behind the card of a task, which keeps it from use
                if (Arg("--action") == "busy") ShowBusy(_current, Words.Get("Copying"), () => { }, Words.Get("Stop"), pause: new WorkPause()).Update(null, 0.42, "12.4 GB / 30.1 GB");
                if (Arg("--action") is string tasks && tasks.StartsWith("tasks:")) SampleTasks(tasks.Substring(6));
                // the question before the program ends, with some of its tasks at work
                if (Arg("--action") is string leaving && leaving.StartsWith("leaving:"))
                {
                    SampleTasks(leaving.Substring(8));
                    CloseTasks();
                    AskLeaving(LeavingTasks(), out _);
                }
                if (Arg("--action") is "folder-menu" or "file-menu" && AppState.I.Tree is FileTree menuTree)
                {
                    int at = menuTree.Root;   // (the largest folder, or the largest file, from the top down)
                    bool wantsFile = Arg("--action") == "file-menu";
                    do at = menuTree.Children(at).OrderByDescending(n => menuTree.Alloc[n]).First(); while (wantsFile && menuTree.IsDir(at));
                    Dialogs.PictureIn = RootGrid;
                    CleanupView.DrawMenu(GetView<ExploreView>("explore").MenuOf(at, keys: true), new Point(260, 60));
                }
                bool caretsPassed = Arg("--caret-test") == null || await CheckTextCarets(output);
                if (view == "delete" && Arg("--action") == "delete-check") checksPassed = await Cli.DeleteFilesPageCheck.Run(this, output);
                if (view == "log" && Arg("--action") == "log-check") checksPassed = await CheckLogs(output);
                if (view == "explore" && Arg("--action") == "pins-check") checksPassed = await CheckPins(output);
                if (view == "explore" && Arg("--action") == "found-charts-check") checksPassed = await CheckFoundCharts(output);
                if (view == "explore" && Arg("--action") == "undo-check") checksPassed = await CheckUndoNote(output);
                if (view == "explore" && Arg("--action") == "files-check") checksPassed = await CheckFilesInOut(output);
                if (view == "explore" && Arg("--action") == "given-paths-check") checksPassed = await CheckGivenPaths(output);
                if (view == "explore" && Arg("--action") == "keys-check") checksPassed = await CheckKeys(output);
                if (view == "explore" && Arg("--action") == "row-click-check") checksPassed = await CheckRowClicks(output);
                if (view == "settings" && Arg("--action") == "page-charts-check") checksPassed = await GetView<SettingsView>("settings").CheckPageCharts(output);
                if (view == "copy" && Arg("--action") == "copy-check") checksPassed = await Cli.CopyPageCheck.Run(this, output);
                if (view == "commander" && Arg("--action") == "commander-check") checksPassed = await Cli.CommanderPageCheck.Run(this, output);
                if (view == "commander" && Arg("--action") == "commander-search") checksPassed = await Cli.CommanderSearchCheck.Run(this, output);
                if (view == "commander" && Arg("--action") == "commander-clicks") checksPassed = await Cli.CommanderClickCheck.Run(this, output);
                if (view == "commander" && Arg("--action") == "commander-copies") checksPassed = await Cli.CommanderCopies.Run(this, output);
                if (view == "commander" && Arg("--action") == "compare-times") checksPassed = await CompareTimes(output);
                if (Arg("--action") is "admin-notice" or "admin-notice-ticked" or "admin-notice-closing" or "scan-notice")
                {
                    AdminNotice.Visibility = Visibility.Visible;
                    AdminNotice.Tag = Arg("--action") == "scan-notice" ? "Off" : Arg("--action") == "admin-notice-closing" ? "Closing" : null;
                    AdminNotice.DataContext = Arg("--action") == "admin-notice-ticked";
                }
                if (view == "dupes" && Arg("--action") is string livecheck && livecheck.StartsWith("live-check")) checksPassed = await GetView<DuplicatesView>("dupes").CheckLive(output, int.TryParse(livecheck.Split(':').Last(), out int livesets) ? livesets : 11989);
                if (view == "clean" && Arg("--action") == "clean-check") checksPassed = await Cli.CleanupPageCheck.Run(this, output);
                if (view == "clean" && Arg("--action") == "clean-lists-check") checksPassed = await Cli.CleaningListsCheck.Run(this, output);
                if (view == "apps" && Arg("--action") == "apps-check") checksPassed = await Cli.AppsPageCheck.Run(this, output);
                if (Arg("--action") == "progress-layout") checksPassed = await CheckProgressLayout(output);
                if (Arg("--action") == "explorer-menu-check") checksPassed = await CheckExplorerMenu(output);
                if (sampleData && view == "search" && Arg("--action") == "rename-import-check") await CheckRenameImport(output);
                if (Arg("--action") == "refresh-check") await CheckRefresh(output);
                if (HomeView.FakeDrives != null && Arg("--action") == "overview-check") await CheckOverview(output);
                if (Arg("--action") == "filters")   // some of Explore's own, and a folder on the ignore list
                {
                    var rules = Settings.Current.ExploreFilter;
                    (rules.HideFiles, rules.HideHidden) = ("*.mp4", true);
                    SetExclusions(new IgnoredPaths(new[] { @"C:\Users\Alex\Documents" }));
                    ExploreScope.I.FiltersChanged();
                    EndToast(ToastSaid);
                    await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                }
                if (Arg("--action") == "exclusions-check") checksPassed = await CheckExclusions(output);
                if (HomeView.FakeDrives != null && Arg("--action") == "drive-name-check") await CheckDriveNames(output);
                if (sampleData && view == "recover" && Arg("--action") == "filter-layout") checksPassed = await CheckFilterLayout(output);
                if (Arg("--action") == "menu-gaps") checksPassed = await CheckMenuGaps(output);
                if (Arg("--action") == "outline-check") checksPassed = await CheckOutlines(output);
                if (Arg("--action") == "buttons-check") checksPassed = await CheckButtons(output);
                if (Arg("--action") == "colors-check") checksPassed = await CheckColors(output);
                if (Arg("--action") == "steady-check") checksPassed = await CheckSteady(output);
                if (Arg("--action") is string readable && readable.StartsWith("readable-check")) checksPassed = await CheckReadable(output, readable.Split('|').Skip(1).ToArray());
                if (Arg("--action") is string hover && hover.StartsWith("hover-check")) checksPassed = await CheckHover(output, hover.Split('|').Skip(1).ToArray());
                if (Arg("--action") == "close-check") checksPassed = await CheckClosing(output);
                if (Arg("--action") == "scan-offer-check") checksPassed = await CheckScanOffer(output);
                if (Arg("--action") == "space-alert-check") checksPassed = await CheckSpaceAlerts(output);
                if (Arg("--action") == "scan-once-check") checksPassed = await CheckScannedOnce(output);
                if (Arg("--action") == "drive-lists-check") checksPassed = await CheckDriveLists(output);
                if (Arg("--action") == "search-start-check") checksPassed = await CheckSearchStart(output);
                if (Arg("--action") == "loading-check") checksPassed = await CheckLoading(output);
                if (Arg("--action") == "move-check") checksPassed = await CheckMoving(output);
                if (Arg("--action") == "pages-check") checksPassed = await CheckPages(output);
                if (view == "settings" && Arg("--action") == "region-check") await CheckRegion(output);
                if (Arg("--action") == "units-check") checksPassed = await CheckUnits(output);
                if (Arg("--action") == "figures-check") checksPassed = await CheckFigures(output);
                if (Arg("--action") == "storage-check") await CompressionDialog.Check(this, output);
                if (Arg("--action") == "memory-card") await CheckMemoryCard(Path.GetDirectoryName(Path.GetFullPath(output)));
                if (Arg("--action") == "update-check") checksPassed = await CheckUpdateNotice(output);
                int delay = int.TryParse(Arg("--delay"), out int d) ? d : 1500;
                await Task.Delay(delay);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                // --pick N: the first N rows of the page's list picked, as with Ctrl+click (the bar under it then says so)
                if (int.TryParse(Arg("--pick"), out int pickRows) && pickRows > 0 && GetView(view) is FrameworkElement listPage && listPage.FindName("List") is ListView pickList)
                {
                    if (pickList is Controls.RangeList ranges) ranges.Pick(0, Math.Min(pickRows, pickList.Items.Count) - 1);
                    else for (int i = 0; i < pickRows && i < pickList.Items.Count; i++) pickList.SelectedItems.Add(pickList.Items[i]);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                // --sort NameColumn [--sort-twice]: a click on that column's header of the page's list (twice: the other way round)
                if (Arg("--sort") is string sortColumn && GetView(view) is FrameworkElement sortPage && sortPage.FindName(sortColumn) is GridViewColumn clicked && sortPage.FindName("List") is ListView sortList)
                {
                    ClickHeader(sortList, clicked);
                    if (Arg("--sort-twice") != null) ClickHeader(sortList, clicked);
                    await Task.Delay(400);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                // --press RenameBtn: a button of the page pressed, as a click does it (and what it opens pictured: Search's
                // and Largest files' Rename send their files to the Rename page)
                if (Arg("--press") is string press && GetView(view) is FrameworkElement pressPage && (pressPage.FindName(press) ?? FindName(press)) is Button pressed && pressed.IsEnabled)
                {
                    pressed.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    await Task.Delay(delay);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                // --section appearance: the section of Settings on show; charts:Bars, charts:-5: with that chart to customize
                if (Arg("--section") is string section && GetView(view) is SettingsView sections)
                {
                    bool panelPreview = sampleData && section == "commander" && Arg("--action") == "panel-preview";
                    if (panelPreview)
                    {
                        Settings.Current.CommanderPlaces = Controls.PanelView.Photos;
                        Settings.Current.CommanderFolderView = Controls.PanelView.Details;
                        Settings.Current.CommanderCounts = true;
                        Settings.Current.ColumnWidths["commander"] = "name:404";
                        Settings.Current.ColumnWidths["commander.columns"] = "name:100,size:101,changed:102,type:103";
                    }
                    if (section.StartsWith("charts:")) sections.EditChart(Enum.TryParse(section.Substring(7), out ChartKind edited) ? edited : PageCharts.On(section.Substring(7))[0]);
                    else sections.ShowCategory(section);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (panelPreview)
                    {
                        var table = Descendants<Grid>(sections).FirstOrDefault(g => g.IsVisible && g.ColumnDefinitions.Count == 4 &&
                            g.RowDefinitions.Count >= 4 && g.Children.OfType<TextBlock>().Any(t => t.Text.Contains(Words.Get("Last change"))));
                        checksPassed &= table != null && table.RowDefinitions.All(r => r.ActualHeight > 0 && r.ActualHeight < 40) &&
                            table.ColumnDefinitions.All(c => c.ActualWidth >= 60);
                    }
                }
                if (sampleData && view == "settings" && Arg("--action") == "icon-check") checksPassed &= await CheckIconThemes(output);
                if (sampleData && Arg("--action") == "options-check") await CheckExploreOptions(Path.GetDirectoryName(Path.GetFullPath(output)));
                if (sampleData && Arg("--action") == "settings-check") await CheckSettings(Path.GetDirectoryName(Path.GetFullPath(output)));
                // --type "words": typed into the page's search box (Settings, Apps & games, Largest files, Disk changes)
                if (Arg("--type") is string typed && (PageBox ?? Descendants<Controls.SearchBox>(GetView(view)).FirstOrDefault()) is Controls.SearchBox typeBox)
                {
                    // --typing-times (Search, Largest files): a key at a time, timed - output.typing.txt
                    if (Arg("--typing-times") != null) File.WriteAllLines(output + ".typing.txt", await TypingTimes(view, typeBox, typed));
                    typeBox.Text = typed;
                    typeBox.CaretIndex = typed.Length;   // as if just typed
                    await Task.Delay(delay);   // (what is typed is answered off the window's thread)
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                else if (Arg("--typing-times") != null) throw new ArgumentException("--typing-times needs --type and a search box.");
                // --choose "Audio|Older than 3 years": each picked from the picker of the page that has it, as a click on the picker
                // and then on the choice does it - output.picker.txt says how each went and ends with PICKER PASSED
                if (Arg("--choose") is string choose)
                {
                    var went = new List<string>();
                    bool picked = true;
                    foreach (string want in choose.Split('|'))
                    {
                        bool passed = false;
                        var result = Descendants<Controls.Picker>(GetView(view)).Select(p => p.PickForTest(want, out passed)).FirstOrDefault(r => r != null)
                            ?? Descendants<Controls.FilterMenu>(GetView(view)).Select(f => f.PickForTest(want, out passed)).FirstOrDefault(r => r != null);
                        went.Add(result ?? $"no picker of this page has \"{want}\"");
                        picked &= passed;
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                    went.Add(picked ? "PICKER PASSED" : "PICKER FAILED");
                    checksPassed &= picked;
                    File.WriteAllLines(output + ".picker.txt", went);
                    await Task.Delay(delay);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                string scrollTo = Arg("--scroll");   // the page scrolled to the heading or text named (to see a page's lower part)
                if (!string.IsNullOrEmpty(scrollTo) && GetView(view) is FrameworkElement page)
                {
                    ScrollToText(page, scrollTo);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (Arg("--live-region") is string changed)
                {
                    await ChangeRegion(changed);
                    await Task.Delay(delay);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (sampleData && view != "clean")   // Cleanup shows which actions need elevation in the current process.
                {
                    // the made-up drive as most people see the app: started as administrator
                    ShowAccessStatus(scanCard != "scan-slow");
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (Arg("--keys") is string shownKeys) await ShowKeysForPicture(shownKeys);
                await Drawn();
                if (Arg("--warm-up") != null)
                {
                    // read once a second: the figure of this moment, not the one from before the warm-up handed memory back
                    MemoryUse.ReadForTest();
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
                if (Arg("--film") is string film) await Cli.Film.Run(this, film, output, Arg);
                else SaveShown(output);
                checksPassed &= caretsPassed;
                if (sampleData && Arg("--section-check") != null) checksPassed &= await CheckSections(GetView(view), output);
                if (Arg("--sidebar-test") != null) checksPassed &= await CheckSidebar(output + ".sidebar");
                if (RenameView.RenderReport.Count > 0) File.WriteAllLines(output + ".rename.txt", RenameView.RenderReport);
                if (DrivesView.RenderReport.Count > 0) File.WriteAllLines(output + ".drives.txt", DrivesView.RenderReport);
                // --cover-test: after the picture, the chart on the whole screen for real - output.cover.txt says
                // whether the window covered its screen and came back where it was
                if (Arg("--cover-test") != null && GetView("explore") is ExploreView coverPage) File.WriteAllText(output + ".cover.txt", await CoverTest(coverPage));
                // --input-test: the charts worked with the real mouse and keyboard - output.input.txt says how it went
                if (Arg("--input-test") != null && GetView("explore") is ExploreView inputPage) File.WriteAllText(output + ".input.txt", await InputTest(inputPage, output));
                // --chart-times: how long each chart of the folder takes to show - output.charts.txt
                if (Arg("--chart-times") != null && GetView("explore") is ExploreView timedPage) File.WriteAllLines(output + ".charts.txt", await ChartTimes(timedPage));
                // --wheel-times: the wheel turned into the chart level by level and out again - output.wheel.txt
                if (Arg("--wheel-times") != null && GetView("explore") is ExploreView wheelPage) File.WriteAllLines(output + ".wheel.txt", await WheelTimes(wheelPage));
            }
            catch (Exception ex)
            {
                App.WriteCrash("render", ex);
                try { File.WriteAllText(output + ".error.txt", ex.ToString()); } catch { }
                Application.Current.Shutdown(1);
                return;
            }
            Application.Current.Shutdown(checksPassed ? 0 : 1);
        }
    }
}
