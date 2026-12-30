#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>Pictures: tasks at work in every state, and others that wait ("5+3": how many of each).</summary>
        /// <returns>Ends them.</returns>
        Action SampleTasks(string counts)
        {
            var before = ToolActivities.Children.OfType<ToolActivity>().ToArray();
            var waiting = _slots.ToArray();
            var many = counts.Split('+').Select(int.Parse).ToArray();
            string Bytes(double gigabytes) => Format.Bytes((long)(gigabytes * (1L << 30)));
            string Of(string done, string all) => string.Format(Words.Get("{0} of {1}"), done, all);
            for (int i = 0; i < many[0]; i++)
            {
                int kind = i % 7;
                var pause = new WorkPause();
                void Stop() { }
                if (kind == 0)
                {
                    var card = ShowBusy("copy", Words.Get("Copying"), Stop, pause: pause);
                    card.Update(null, 0.42, Of(Bytes(12.4), Bytes(30.1)) + "\nD:\\Photos\\2024\\Summer in the mountains\\Second week\\IMG_20240715_143207.CR3", Format.Bytes(412L << 20) + "/s");
                    card.Minimize();
                }
                else if (kind == 1)
                {
                    var card = ShowBusy("rename", Words.Get("Reading folder contents"), Stop, pause: pause);
                    card.Update(null, 0.04, string.Format(Words.Get("{0} of {1} done"), 26208.ToString("N0"), ToolList.Items(606096, 606096)) + "\n" + Words.Get("Selected items") + "  " + 7465951.ToString("N0"));
                    card.Minimize();
                    pause.Set(true);
                }
                else
                {
                    var row = AddActivity(kind == 2 ? "dupes" : kind == 3 ? "clean" : kind == 4 ? "drives" : kind == 5 ? "recover" : "home");
                    if (kind == 2) row.Update(Words.Get("Comparing full contents"), Stop, false, 0.61, pause: pause, now: @"E:\Backup\Projects\Archive 2023\Interviews\session-04-final-mix.wav", time: string.Format(Words.Get("about {0} left"), "12 min"),
                        done: string.Format(Words.Get("{0} sampled, {1} of {2} files checked, {3} read"), 18240.ToString("N0"), 1033.ToString("N0"), 4120.ToString("N0"), Bytes(81.7)));
                    else if (kind == 3) row.Update(string.Format(Words.Get("Cleaning {0} ({1} of {2})…"), Words.Get("Temporary files (Windows)"), 3, 11), Stop, true, 0.27, pause: pause, done: Of(Bytes(1.4), Bytes(5.2)));
                    else if (kind == 4) row.Update(string.Format(Words.Get("Testing {0}:"), "D"), Stop, false, 2 / 7.0, noPause: Words.Get("A speed test cannot pause: the drive would rest in the middle, and the result would not be its own speed."), done: string.Format(Words.Get("{0} ({1} of {2})"), "Sequential write", 3, 7));
                    else if (kind == 5)
                    {
                        row.Update(string.Format(Words.Get("Searching the free space of {0}"), "F:\\"), Stop, false, 0.18, pause: pause, done: ToolList.Count(1203, "file found", "files found"), time: string.Format(Words.Get("about {0} left"), "48 min"));
                        row.AddDriveMap(out var latest).Fill(0.18);
                        latest.Text = string.Format(Words.Get("Just found: a .{0} of {1}"), "jpg", Format.Bytes(3 << 20));
                    }
                    else row.Update(Words.Get("Reading drive health"), null, false);
                }
            }
            if (many.Length > 1)
            {
                ScheduleWork("clean", Words.Get("Cleanup"), resource: WorkResource.FileChanges);
                for (int i = 0; i < many[1]; i++)
                    ScheduleWork(i % 3 == 0 ? "copy" : i % 3 == 1 ? "dupes" : "home", string.Format(Words.Get(i % 3 == 0 ? "Copy {0}" : i % 3 == 1 ? "Find duplicates in {0}" : "Scan {0}"), @"D:\Photos\" + (1975 + i)), resource: WorkResource.FileChanges);
            }
            RefreshActivityCounts();
            UpdateLayout();
            _tasksOpen = true;
            ShowTasks();
            UpdateLayout();
            return () =>
            {
                foreach (var card in _cards.Where(card => !before.Contains(card.Row)).ToArray()) card.Dispose();
                foreach (var row in ToolActivities.Children.OfType<ToolActivity>().Except(before).ToArray()) RemoveActivity(row);
                foreach (var slot in _slots.Except(waiting).Reverse().ToArray()) slot.Dispose();
            };
        }

        async Task<bool> CheckPendingSaves(string scratch)
        {
            if (_saving != null) await _saving;
            string a = Directory.CreateDirectory(Path.Combine(scratch, "queued-a")).FullName;
            string b = Directory.CreateDirectory(Path.Combine(scratch, "queued-b")).FullName;
            FileTree Scan(string path) => ScanEngine.Scan(new ScanOptions { Path = path, Method = ScanMethod.Enumerate },
                new ScanProgress(), CancellationToken.None);
            var manual = Scan(a);
            var old = Scan(a);
            File.WriteAllText(Path.Combine(a, "added.txt"), "added");
            var latest = Scan(a);
            var other = Scan(b);

            // Hold the writer so neither the order nor the result depends on disk speed.
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _saving = gate.Task;
            try
            {
                RememberScan(manual, trackOpen: false);
                RememberScan(old, trackOpen: false, fileChange: true);
                RememberScan(latest, trackOpen: false, fileChange: true);
                RememberScan(other, trackOpen: false, fileChange: true);
            }
            finally { gate.TrySetResult(true); }
            await _saving;
            bool order = manual.Saved != null && old.Saved == null && latest.Saved != null && other.Saved != null &&
                ScanCache.Load(ScanCache.FileFor(a), latest.RecentDays).FindByPath(Path.Combine(a, "added.txt")) >= 0;

            // Changes in a row wait for each other and are written once; what needs the file ends the wait.
            FileTree one = Scan(b), two = Scan(b), three = Scan(b), four = Scan(b), five = Scan(b);
            RememberScan(one, trackOpen: false, fileChange: true);
            RememberScan(two, trackOpen: false, fileChange: true);
            await Task.Delay(300);
            bool waits = !_saving.IsCompleted && one.Saved == null && two.Saved == null;
            var asked = System.Diagnostics.Stopwatch.StartNew();
            SaveNow();
            await _saving;
            bool now = asked.Elapsed < BetweenChanges && one.Saved == null && two.Saved != null;
            RememberScan(three, trackOpen: false, fileChange: true);
            RememberScan(four, trackOpen: false);   // (a save that is not of a change waits for nothing)
            asked.Restart();
            await _saving;
            bool next = asked.Elapsed < BetweenChanges && four.Saved != null;
            RememberScan(five, trackOpen: false, fileChange: true);
            DropHeldSave();
            await _saving;
            return order && waits && now && next && five.Saved == null;
        }

        async Task<string> CheckScanActivity(string scratch)
        {
            scratch = Path.GetFullPath(scratch);
            if (Directory.Exists(scratch)) throw new IOException("The activity test needs a new folder.");
            string data = Directory.CreateDirectory(Path.Combine(scratch, "files")).FullName;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "settings"));
            Settings.Current.TrayHintShown = true;
            var bytes = new byte[256 * 1024];
            File.WriteAllBytes(Path.Combine(data, "a.bin"), bytes);
            File.WriteAllBytes(Path.Combine(data, "b.bin"), bytes);
            var old = ScanEngine.Scan(new ScanOptions { Path = data, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            ScanCache.Save(old);
            Settings.Disabled = false;
            Settings.Current.TrayMode = true;
            await StartScanAsync(data, ScanMethod.Enumerate);
            ShowView("dupes");
            var page = GetView<DuplicatesView>("dupes");
            page.SetLocations(data);
            var first = page.RunSearchForTest();
            ShowView("about");
            var row = ToolActivities.Children.OfType<Controls.ToolActivity>().Single(a => a.Key == "dupes");
            bool away = TaskPeek.IsVisible && _peek == row && ((string)PeekOpen.Content).StartsWith("Duplicates") && HasActiveWork;
            WindowState = WindowState.Minimized;
            bool kept = !IsVisible && AppState.I.Tree != null && ToolActivities.Children.Contains(row);
            await first;
            bool finishedHidden = !IsVisible && page.ResultSummary.Text.Contains("1 set") && !ToolActivities.Children.Contains(row);
            await ShowFromTray();
            ShowView("dupes");
            page.WaitForTest = token => Task.Delay(Timeout.Infinite, token);
            var second = page.RunSearchForTest();
            page.WaitForTest = null;
            ShowView("about");
            row = ToolActivities.Children.OfType<Controls.ToolActivity>().Single(a => a.Key == "dupes");
            var stop = Find<Button>(row, b => b.Content as string == "Stop");
            stop.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await second;
            bool stopped = _current == "about" && !ToolActivities.Children.Contains(row);
            string absent = Path.Combine(scratch, "absent");
            await StartScanAsync(absent, ScanMethod.Enumerate);
            // Missing media has its own status. Exercise a failed scan separately with an invalid path.
            string invalid = absent + "<", failure = null;
            try
            {
                ScanEngine.Scan(new ScanOptions { Path = invalid, Method = ScanMethod.Enumerate, HistoryName = "Drive or folder scan" },
                    new ScanProgress(), CancellationToken.None);
            }
            catch (ArgumentException ex) { failure = ex.Message; }
            var logs = ScanHistory.Read(0, 20);
            bool imported = logs.Count(r => r.Kind == "Earlier saved scan" && r.Target == data && r.Duration == old.Elapsed) == 1;
            bool history = imported && logs.Count(r => r.Kind == "Duplicate search" && r.Target == data && r.Duration.HasValue) == 2 &&
                logs.Any(r => r.Kind == "Duplicate search" && r.Status == "Completed" && r.Detail.Contains("1 set containing 2 files")) &&
                logs.Any(r => r.Kind == "Duplicate search" && r.Status == "Stopped") &&
                logs.Any(r => r.Kind == "Drive or folder scan" && r.Target == absent && r.Status == "Unavailable" && r.Detail.Contains(absent)) &&
                failure != null && logs.Any(r => r.Kind == "Drive or folder scan" && r.Target == invalid && r.Status == "Failed" && r.Detail == failure);
            NavScans.IsChecked = true;
            var scans = GetView<LogView>("scans");
            await scans.Settled();
            history &= _current == "scans" && scans.ShownForTest.Count == logs.Count;
            ShowView("about");
            Settings.Current.TrayMode = false;
            bool queue = await CheckPaneQueue(scratch, data, page);
            bool saves = await CheckPendingSaves(scratch);
            Settings.Disabled = true;
            return $"Progress visible away from Duplicates {away}, workers retained in tray {kept}, verified match completed in tray {finishedHidden}, " +
                $"Stop from another pane {stopped}, completed, stopped and failed runs on disk {history}{(history ? "" : " (" + string.Join("; ", logs.Select(r => $"{r.Kind} {r.Status} {r.Target} {r.Detail}")) + ")")}, concurrent and queued work {queue}, queued scan saves {saves}." + Environment.NewLine +
                (away && kept && finishedHidden && stopped && history && queue && saves ? "SCAN ACTIVITY PASSED" : "SCAN ACTIVITY FAILED");
        }

        async Task<string> CheckRefreshDuringScan(string scratch)
        {
            if (Directory.Exists(scratch)) throw new IOException("The refresh test needs a new scratch folder.");
            string first = Directory.CreateDirectory(Path.Combine(scratch, "First")).FullName;
            string second = Directory.CreateDirectory(Path.Combine(scratch, "Second")).FullName;
            string target = ScanSet.Canonical(new[] { first, second });
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "data"));
            Settings.Disabled = false;
            Settings.Current.ReopenLastScan = false;
            Settings.Current.KeepHistory = true;
            Settings.Current.ScanWith = ScanMethod.Enumerate;
            Settings.Current.Apply();

            async Task<Task> HeldScan(bool full, WaitHandle release = null)
            {
                using var entered = new ManualResetEventSlim();
                _holdHistoryPartForTest = (t, n, path, taken) =>
                {
                    if (path != first) return;
                    var cancel = _scanCts ?? _quietCts;
                    entered.Set();
                    if (release == null) cancel.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(15));
                    else WaitHandle.WaitAny(new[] { cancel.Token.WaitHandle, release }, TimeSpan.FromSeconds(15));
                };
                var running = StartScanAsync(target, forceFull: full, resultView: "explore");
                _holdHistoryPartForTest = null;
                for (int i = 0; i < 500 && !entered.IsSet && !running.IsCompleted; i++) await Task.Delay(10);
                if (!entered.IsSet) throw new InvalidOperationException("The first location did not start.");
                return running;
            }

            bool clicked = true;
            void NextDialog(string title, Action<Window> action)
            {
                var deadline = DateTime.UtcNow.AddSeconds(10);
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += (s, e) =>
                {
                    var w = OwnedWindows.OfType<Window>().FirstOrDefault(window => window.Title == title);
                    if (w == null && DateTime.UtcNow < deadline) return;
                    timer.Stop();
                    if (w == null) { clicked = false; return; }
                    w.UpdateLayout();
                    action(w);
                };
                timer.Start();
            }
            void Click(Window w, string label)
            {
                var b = Find<Button>(w, button => button.Content as string == label ||
                    System.Windows.Automation.AutomationProperties.GetName(button) == label);
                if (b == null) { clicked = false; w.Close(); return; }
                b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            void Choose(string label) => NextDialog("Scan in progress", w => Click(w, label));

            async Task<bool> FinishesWithPromptOpen(bool full)
            {
                using var release = new ManualResetEvent(false);
                var running = await HeldScan(full, release);
                Window prompt = null;
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                bool expired = false;
                timeout.Tick += (s, e) => { expired = true; timeout.Stop(); if (prompt?.IsVisible == true) prompt.Close(); };
                NextDialog("Scan in progress", w => { prompt = w; release.Set(); timeout.Start(); });
                await RescanAsync(interactive: true);
                timeout.Stop();
                await running;
                return prompt != null && !prompt.IsVisible && !expired && !IsBusy && AppState.I.Tree?.Target == target;
            }

            var original = await HeldScan(true);
            Choose("Keep scanning");
            await RescanAsync(interactive: true);
            bool kept = !original.IsCompleted && !_scanCts.IsCancellationRequested;
            NextDialog("Scan in progress", w =>
            {
                Click(w, "Choose locations…");
                NextDialog("Choose what to scan", picker =>
                {
                    var chosen = Find<ListView>(picker, list => System.Windows.Automation.AutomationProperties.GetName(list) == "Chosen and recent folders");
                    if (Find<CheckBox>(chosen, box => box.IsVisible && box.DataContext is Places.Spot spot && spot.Path == second) is CheckBox mark) mark.IsChecked = false;
                    else clicked = false;
                    Click(picker, "Start scan");
                });
            });
            await RescanAsync(interactive: true);
            await original;
            var one = AppState.I.Tree;
            bool narrowed = one?.Target == first && one.LiveSession == null;

            var wide = await HeldScan(true);
            BrowseLocation(first);
            File.WriteAllText(Path.Combine(first, "scoped.txt"), "in scope");
            Choose("Stop and refresh");
            await RescanAsync(interactive: true);
            await wide;
            one = AppState.I.Tree;
            bool scoped = one?.Target == first && one.FindByPath(Path.Combine(first, "scoped.txt")) >= 0 &&
                one.LiveSession == null && _current == "explore";

            var stopped = await HeldScan(true);
            Choose("Stop scan");
            await RescanAsync(interactive: true);
            await stopped;
            // (the first location was done: it is kept, and the other is named)
            var part = AppState.I.Tree;
            bool kept1 = !IsBusy && part.Target == target && part.LiveSession == null && part.Parts.SequenceEqual(new[] { first }) &&
                part.MissingParts.SequenceEqual(new[] { second }) && ToastSaid.Contains(second) && StatusNote.Text.Contains("Not scanned: " + second);
            // the notice of a scan that ran in the list opens what there is, and reads nothing again
            await StartScanAsync(first, forceFull: true);
            OpenKept(part);
            await Task.Delay(100);
            kept1 &= !IsBusy && AppState.I.Tree == part && _current == "explore";
            bool restored = kept1 && await StopsRefresh();

            async Task<bool> StopsRefresh()
            {
                await StartScanAsync(target, forceFull: true);
                foreach (string place in new[] { first, second }) File.WriteAllText(Path.Combine(place, "later.txt"), "later");
                var before = AppState.I.Tree;
                var checking = await HeldScan(false);
                // closing the window would ask about it, also while it ends
                string Listed()
                {
                    var tasks = LeavingTasks();
                    string said = string.Join("; ", tasks.Select(task => task.Title + ": " + task.Now));
                    foreach (var task in tasks) task.Leave();
                    return said;
                }
                bool asks = Listed().StartsWith(string.Format(Words.Get("Refresh {0}"), Words.Label(target)), StringComparison.Ordinal);
                CancelScan_Click(StopScan, null);
                asks &= Listed().EndsWith(Words.Get("Stopping…"), StringComparison.Ordinal);
                CancelScan_Click(StopScan, null);   // (a second press while it ends)
                await checking;
                var shown = AppState.I.Tree;
                AppState.I.OpenExploreLocation(shown.Root);
                UpdateStatus();
                return asks && Listed() == "" && !IsBusy && shown != before && shown.MissingParts.Length == 0 && shown.StoppedParts.SequenceEqual(new[] { second }) &&
                    shown.ScannedAt == before.ScannedAt && shown.FindByPath(Path.Combine(first, "later.txt")) >= 0 &&
                    shown.FindByPath(Path.Combine(second, "later.txt")) < 0 && ToastSaid.Contains(second) && StatusNote.Text.Contains("Not refreshed: " + second);
            }

            await StartScanAsync(target, forceFull: true);
            var savedCheck = await HeldScan(false);
            bool quiet = _quietUpdate;
            UpdateScanProgress();
            bool tasksOpen = _tasksOpen;
            _tasksOpen = true;
            ShowTasks();
            ScanLocationsProgress.Toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool finishedMethod = ScanLocationsProgress.Rows.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem finishedRow &&
                Find<TextBlock>(finishedRow, t => t.IsVisible && t.Text == "Finished") != null &&
                Find<TextBlock>(finishedRow, t => t.IsVisible && t.Text == "Standard scan") != null;
            _tasksOpen = tasksOpen;
            ShowTasks();
            File.WriteAllText(Path.Combine(first, "new.txt"), "new");
            Choose("Stop and rescan");
            await RescanAsync(full: true, interactive: true);
            await savedCheck;
            var tree = AppState.I.Tree;
            bool fresh = quiet && !IsBusy && tree.Target == target && tree.LiveSession == null &&
                tree.FindByPath(Path.Combine(first, "new.txt")) >= 0 && tree.DriveTimes?.Length == 1;
            // the time is a button only when it has more to tell: of one drive it stands there as plain words
            bool plain = !ScanTimes.IsVisible && StatusTook.IsVisible;
            tree.DriveTimes = tree.DriveTimes.Append((@"Z:\", TimeSpan.FromSeconds(1))).ToArray();
            UpdateStatus();
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool times = false;
            NextDialog("Scan times", w =>
            {
                times = plain && ScanTimes.IsVisible && Find<TextBlock>(w, block => block.Text.Contains("Total elapsed time") &&
                    block.Text.Contains(Format.Duration(tree.DriveTimes[0].Elapsed)) && block.Text.Contains(tree.DriveTimes[0].Drive)) != null;
                Click(w, "OK");
            });
            ScanTimes.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            bool dismissed = await FinishesWithPromptOpen(true) && await FinishesWithPromptOpen(false);
            return $"Keep scanning {kept}, refresh fewer locations {narrowed}, refresh current scope {scoped}, stop and keep the finished location {restored}, " +
                $"replace saved-scan check with full scan {fresh}, finished location shows its scan method {finishedMethod}, drive timing dialog {times}, prompt closes on scan and saved-check completion {dismissed}." + Environment.NewLine +
                (clicked && kept && narrowed && scoped && restored && fresh && finishedMethod && times && dismissed ? "SCAN INTERRUPTION PASSED" : "SCAN INTERRUPTION FAILED");
        }

        async Task<string> CheckTreeScanBadges(string image)
        {
            var state = AppState.I;
            var finished = state.Tree;
            var paths = new[] { @"C:\", @"D:\", @"E:\", @"F:\", @"G:\Projects\A long folder name that exceeds the name column" };
            var statuses = new[] { "Ready", "Scanning", "Checking", "Unavailable", "Queued" };
            var scan = new LiveScan(ScanSet.Canonical(paths), trackFolders: false);
            void Finish(int i)
            {
                var part = scan.For(paths[i]);
                var b = new TreeBuilder(1, part.Path.Length, false);
                int node = b.AddNode(-1, part.Path, NodeFlags.Directory);
                b.Alloc[node] = 3L << 40;
                part.Ready = FileTree.Build(b, node, part.Path, finished.Metric, finished.RecentDays);
            }
            FileTree Published() => scan.Snapshot(finished.Metric, finished.RecentDays, null, System.Threading.CancellationToken.None);
            Finish(0);
            var pause = new WorkPause();
            scan.For(paths[1]).Progress = new ScanProgress { Pause = pause };
            scan.For(paths[2]).Progress = new ScanProgress { Pause = pause };
            scan.For(paths[2]).Checking = true;
            scan.For(paths[3]).Unavailable = true;
            var progress = new ScanProgress { Live = scan, Pause = pause };
            // Refresh belongs to the page that started it, including while another page is showing.
            ShowView("explore");
            BeginCheckFooter(finished, progress, () => { });
            ShowView("about");
            bool follows = System.Windows.Automation.AutomationProperties.GetItemStatus(NavExplore) == "1 running";
            var page = GetView<ExploreView>("explore");
            // At minimum height the stacked chart leaves most locations offscreen and WPF virtualizes their badges.
            bool chartVisible = Settings.Current.ExploreChartVisible;
            Settings.Current.ExploreChartVisible = false;
            page.ApplyPaneLayout();
            // The view a scan opens with holds no results: a location already done is not Ready there beside no
            // sizes ("Ready" at 0 B). It says so with the first view that holds its sizes.
            state.SetTree(scan.Snapshot(finished.Metric, finished.RecentDays, null, System.Threading.CancellationToken.None, shell: true));
            ShowView("explore");
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            string Named(string path) => ScanSet.IsDriveRoot(path) ? path : ScanSet.ShortName(path);
            bool early = page.TreeList.Items.OfType<TreeRow>().Any(r => r.Name == Named(paths[0]) && r.ScanStatus == "Scanning" && r.SizeText == Format.Unknown);
            state.SetTree(Published());
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var misplaced = new List<string>();
            double? badgeLeft = null;
            var columns = ((GridView)page.TreeList.View).Columns;
            var shown = columns.ToArray();
            var widths = columns.Select(c => c.Width).ToArray();
            for (int i = 0; i < paths.Length; i++)
            {
                var row = page.TreeList.Items.OfType<TreeRow>().SingleOrDefault(r => r.Name == Named(paths[i]));
                if (row == null || row.ScanStatus != statuses[i] || !(page.TreeList.ItemContainerGenerator.ContainerFromItem(row) is ListViewItem item))
                { misplaced.Add(statuses[i] + ": " + (row == null ? "no row" : row.ScanStatus != statuses[i] ? "says " + row.ScanStatus : "not in view")); continue; }
                // the scan's state stands where the location's size bar will be, in that column, not beside the name
                var name = Find<TextBlock>(item, t => t.Text == row.Name);
                var badge = Find<TextBlock>(item, t => t.Text == row.ScanStatus);
                bool fits = name != null && (row.ScanStatus == "Ready" ? badge == null && Find<Controls.FolderShareBar>(item, bar => bar.IsVisible) != null &&
                    row.SizeText != Format.Unknown : badge?.IsVisible == true &&
                    Area(badge, item).Left >= page.NameColumn.ActualWidth &&
                    Area(badge, item).Right <= page.NameColumn.ActualWidth + page.BarColumn.ActualWidth + 1);
                if (badge != null && row.ScanStatus != "Ready")
                {
                    double left = Area(badge, item).Left;
                    badgeLeft ??= left;
                    fits &= Math.Abs(left - badgeLeft.Value) <= 1;
                }
                if (!fits) misplaced.Add(statuses[i] + (badge == null ? " without its word" : FormattableString.Invariant($" at {Area(badge, item).Left:0}-{Area(badge, item).Right:0}, the name ends at {page.NameColumn.ActualWidth:0}, the bars at {page.NameColumn.ActualWidth + page.BarColumn.ActualWidth:0}")));
            }
            await Task.Delay(180); // let the page transition finish before taking the picture
            await Capture(image + ".tree.png");
            PauseScan.IsChecked = true;
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var label = (ContentPresenter)NavExplore.Template.FindName("NavLabel", NavExplore);
            var sign = (FrameworkElement)NavExplore.Template.FindName("Ic", NavExplore);
            var badgeFrame = (Border)NavExplore.Template.FindName("ActivityBadge", NavExplore);
            // the mark of a page at work is the dot on the upper right corner of its icon, clear of the letters and of the tab's edges
            bool BadgePlaced()
            {
                var dot = Area(badgeFrame, NavExplore);
                var icon = Area(sign, NavExplore);
                double words = Area(label, NavExplore).Left;
                return dot.Width == 6 && dot.Height == 6 && dot.Contains(icon.TopRight) && dot.Right <= words && dot.Top >= 4 && dot.Bottom < NavExplore.ActualHeight / 2;
            }
            bool navPaused = System.Windows.Automation.AutomationProperties.GetItemStatus(NavExplore) == "1 paused" &&
                ActivityTotal.Text == "1 paused" && badgeFrame.IsVisible && BadgePlaced() &&
                ((FrameworkElement)NavExplore.Template.FindName("PauseMark", NavExplore)).IsVisible &&
                !((Control)NavExplore.Template.FindName("WorkRing", NavExplore)).IsVisible;
            var pausedRows = page.TreeList.Items.OfType<TreeRow>().Where(r => r.ScanStatus == "Paused").ToArray();
            bool held = pausedRows.Length == 2 && pausedRows.All(row =>
                page.TreeList.ItemContainerGenerator.ContainerFromItem(row) is ListViewItem item &&
                Find<TextBlock>(item, t => t.IsVisible && t.Text == "Paused") != null &&
                Find<Control>(item, c => c.IsVisible && c.Style == V.StyleOf("TaskIndicator")) == null) &&
                page.TreeList.Items.OfType<TreeRow>().Any(r => r.Name == Named(paths[4]) && r.ScanStatus == "Queued");
            await Capture(image + ".tree-paused.png");
            PauseScan.IsChecked = false;
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool navRunning = follows && System.Windows.Automation.AutomationProperties.GetItemStatus(NavExplore) == "1 running" &&
                ActivityTotal.Text == "1 running" && badgeFrame.IsVisible && BadgePlaced() &&
                ((Control)NavExplore.Template.FindName("WorkRing", NavExplore)).IsVisible &&
                !((FrameworkElement)NavExplore.Template.FindName("PauseMark", NavExplore)).IsVisible;
            // A location that finishes after the view shown was made waits for the view with its sizes.
            Finish(1);
            page.UpdateScanStates();
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool waits = page.TreeList.Items.OfType<TreeRow>().Any(r => r.Name == Named(paths[1]) && r.ScanStatus == "Scanning");
            state.SetTree(Published());
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool changed = early && waits && page.TreeList.Items.OfType<TreeRow>().Count(r => r.ScanStatus == "Ready") == 2 &&
                page.TreeList.Items.OfType<TreeRow>().Any(r => r.Name == Named(paths[2]) && r.ScanStatus == "Checking") &&
                Find<TextBlock>(page.TreeList, t => t.IsVisible && t.Text == "Scanning") == null;
            var final = state.Tree;
            final.Files[final.Root] = 13_478_407;
            final.Alloc[final.Root] = 35L << 40;
            final.LiveSession = null;
            final.DriveTimes = paths.Take(2).Select(drive => (drive, TimeSpan.FromSeconds(2))).ToArray();
            state.SetTree(final);
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var after = columns.Select(c => c.Width).ToArray();
            // The space left by Status returns to the name and to any columns that fit again.
            // The other figures keep their order and widths, including in the look with a separate bar.
            bool behind = ShareBars.BehindRows;
            var kept = shown.Skip(2).ToArray();
            double regained = behind ? widths[1] : 0;
            double restored = columns.Except(shown).Sum(c => c.Width);
            if (shown[0] != page.NameColumn || shown[1] != page.BarColumn || columns[0] != page.NameColumn ||
                (behind ? columns.Contains(page.BarColumn) : columns[1] != page.BarColumn || after[1] != widths[1]) ||
                !columns.Where(kept.Contains).SequenceEqual(kept) || kept.Any(c => c.Width != widths[Array.IndexOf(shown, c)]) ||
                Math.Abs(widths[0] + regained - restored - after[0]) > 1)
                misplaced.Add("columns from " + string.Join(" ", widths.Select(w => w.ToString("0"))) + " to " + string.Join(" ", after.Select(w => w.ToString("0"))));
            bool times = ScanTimes.IsVisible;
            EndCheckFooter(progress);
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool navCleared = !badgeFrame.IsVisible && ActivityTotal.Text.Length == 0 &&
                System.Windows.Automation.AutomationProperties.GetItemStatus(NavExplore) == "";
            string missed = string.Join(", ", new[] { (misplaced.Count == 0, "rows and columns: " + string.Join("; ", misplaced)), (held, "paused"), (early, "early"), (waits, "waits"), (changed, "changed"), (navPaused, "mark paused"),
                (navRunning, "mark running"), (navCleared, "mark cleared"), (times, "scan times") }.Where(part => !part.Item1).Select(part => part.Item2));
            state.SetTree(finished);
            Settings.Current.ExploreChartVisible = chartVisible;
            page.ApplyPaneLayout();
            return (missed + (page.TreeList.Items.OfType<TreeRow>().All(r => r.ScanStatus == null) ? "" : ", states left")).TrimStart(',', ' ');
        }

        // Drive the refresh footer through its normal timer updates. No drive access.
        async Task<string> CheckRefreshFooter(string image)
        {
            Rect Bounds(FrameworkElement element) =>
                element.TransformToAncestor(RootBorder).TransformBounds(new Rect(element.RenderSize));
            bool Centered(FrameworkElement child)
            {
                var badge = Bounds(ScanModeBadge);
                var item = Bounds(child);
                return badge.Contains(item) && Math.Abs((item.Top + item.Bottom) - (badge.Top + badge.Bottom)) <= 2;
            }
            var paths = new[] { @"C:\", @"D:\", @"E:\", @"F:\", @"G:\" };
            var live = new LiveScan(ScanSet.Canonical(paths), trackFolders: false);
            var saved = new FileTree { Parts = paths, RequestedPath = live.Target, FileSystem = "NTFS" };
            var p = new ScanProgress { Live = live, Phase = "Scanning 5 drives at once" };
            bool stopped = false;
            BeginCheckFooter(saved, p, () => stopped = true);
            bool tasksOpen = _tasksOpen;
            _tasksOpen = true;
            ShowTasks();
            var not = new List<string>();
            void Check(bool holds, string what) { if (!holds) not.Add(what); }
            try
            {
                UpdateLayout();
                Rect stop = Bounds(StopScan), pause = Bounds(PauseScan);
                void Steady(string when)
                {
                    UpdateScanProgress();
                    UpdateLayout();
                    Check(Bounds(StopScan) == stop && Bounds(PauseScan) == pause, FormattableString.Invariant($"{when}: Stop and Pause moved by {Bounds(StopScan).Left - stop.Left:0.#},{Bounds(StopScan).Top - stop.Top:0.#}, the strip is {ScanFooter.ActualHeight:0.#} of {TaskLists.Height:0.#} high"));
                    Check(Bounds(ScanTitle).Right < pause.Left && pause.Right < stop.Left, when + ": the title runs into Pause or Stop");
                }
                foreach (var part in live.Parts)
                {
                    part.Volume = new VolumeInfo { Root = part.Path, Letter = part.Path[0], Kind = DriveKind.Fixed, FileSystem = "NTFS" };
                    part.Progress = new ScanProgress { Pause = p.Pause, Method = "NTFS MFT" };
                }
                p.Method = "NTFS MFT";
                p.BytesToRead = 100;
                p.Files = 8_000_000;
                p.Dirs = 900_000;
                p.Bytes = 20L << 40;
                for (int i = 0; i < 3; i++) live.Parts[i].Ready = new FileTree { ScanMethod = p.Method };
                foreach (int percent in new[] { 1, 70, 100 })
                {
                    p.BytesRead = percent;
                    Steady(percent + " %");
                    Check(ScanModeBadge.IsVisible && ScanMethodText.Text == "Fast scan on NTFS", percent + " %: the method says " + ScanMethodText.Text);
                    Check(Centered(ScanMethodText) && Centered(ScanMethodIcon), percent + " %: the method's text and icon are not in its middle");
                    Check(!BrowseScan.IsVisible && !SwitchToInstant.IsVisible, percent + " %: buttons that do not belong here");
                    if (percent == 70) await Capture(image + ".refresh.png");
                }
                PauseScan.IsChecked = true;
                Steady("paused");
                Check(ScanPausedBadge.IsVisible, "Paused is not shown");
                PauseScan.IsChecked = false;
                ScanTitle.Text = new string('x', 300);
                LiveNotice.Text += "\n" + LiveNotice.Text;
                p.Method = ScanEngine.MixedMethod;
                Steady("long title");
                Check(ScanMethodText.Text == "Fast and standard scans on NTFS", "both methods: " + ScanMethodText.Text);
                p.Method = "Directory enumeration";
                Steady("standard scan");
                Check(ScanMethodText.Text == "Standard scan on NTFS", "standard scan: " + ScanMethodText.Text);
                StopScan.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Steady("stopping");
                Check(stopped && !StopScan.IsEnabled, "Stop did not stop");
            }
            finally { EndCheckFooter(p); }

            // A single journal refresh has no per-drive volume list to supply the filesystem.
            var drive = new FileTree { RootPath = paths[0], FileSystem = "NTFS" };
            var journal = new ScanProgress { Method = "NTFS MFT" };
            BeginCheckFooter(drive, journal, () => { }, journal: true);
            try
            {
                UpdateLayout();
                Check(ScanModeBadge.IsVisible && ScanMethodText.Text == "Fast scan on NTFS", "one drive: " + ScanMethodText.Text);
                journal.Method = "Change journal";
                UpdateScanProgress();
                Check(ScanMethodText.Text == "Quick refresh on NTFS" && !ScanMethodWhy.Text.Contains("failed"), "change journal: " + ScanMethodText.Text);
            }
            finally { EndCheckFooter(journal); }
            _tasksOpen = tasksOpen;
            ShowTasks();
            return string.Join("; ", not);
        }

        // --render <image> --sample-data --view explore --action progress-layout --size 1040x640
        async Task<bool> CheckProgressLayout(string image)
        {
            string badges = await CheckTreeScanBadges(image);
            string refresh = await CheckRefreshFooter(image);
            string[] paths = Enumerable.Range('C', 20).Select(i => (char)i + @":\").ToArray();
            var scan = new LiveScan(ScanSet.Canonical(paths), trackFolders: false);
            for (int i = 0; i < paths.Length; i++)
            {
                var part = scan.Parts[i];
                if (i < 3) part.Ready = AppState.I.Tree;
                else if (i == 3) part.Unavailable = true;
                else if (i < 17) part.Progress = new ScanProgress { Method = i == 10 ? "Directory enumeration" : "NTFS MFT",
                    Phase = i == 10 ? "Scanning folders" : "Reading records", BytesRead = i, BytesToRead = i % 3 == 0 ? 0 : 20,
                    CurrentPath = part.Path + @"Projects\Archive" };
            }
            var progress = new ScanProgress { Live = scan };
            BeginCheckFooter(AppState.I.Tree, progress, () => { });
            foreach (var part in scan.Parts)
                if (part.Progress != null) part.Progress.Pause = progress.Pause;
            bool tasksOpen = _tasksOpen;
            _tasksOpen = true;
            ShowTasks();
            ScanTitle.Text = "Checking saved scans for 20 drives";
            ScanModeBadge.Visibility = BrowseScan.Visibility = SwitchToInstant.Visibility = Visibility.Visible;
            ShowScanMode("Directory enumeration");
            UpdateLayout();
            double badgeContentHeight = ScanModeBadge.Child.DesiredSize.Height + ScanModeBadge.Padding.Top + ScanModeBadge.Padding.Bottom;
            const double Control = 28;   // (as high as every control of the window)
            bool headerFits = ScanModeBadge.IsVisible && BrowseScan.IsVisible && SwitchToInstant.IsVisible &&
                Math.Abs(ScanModeBadge.ActualHeight - badgeContentHeight) <= 1 &&
                BrowseScan.ActualHeight <= Control && SwitchToInstant.ActualHeight <= Control;
            ScanModeBadge.Visibility = BrowseScan.Visibility = SwitchToInstant.Visibility = Visibility.Collapsed;
            bool compact = ScanLocationsProgress.Rows.Visibility == Visibility.Collapsed &&
                ScanLocationsProgress.Summary.Text.StartsWith("Mixed scan methods", StringComparison.Ordinal);
            ScanLocationsProgress.Toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            UpdateLayout();
            var rows = ScanLocationsProgress.Rows;
            rows.ScrollIntoView(rows.Items[19]);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            bool bounded = rows.ActualHeight <= rows.MaxHeight && rows.Items.Count == 20 && ViewHost.ActualHeight > 200 &&
                rows.ItemContainerGenerator.ContainerFromIndex(19) is FrameworkElement last &&
                last.TranslatePoint(new Point(0, last.ActualHeight), rows).Y <= rows.ActualHeight + 1;
            rows.ScrollIntoView(rows.Items[10]);
            await Task.Delay(180); // allow the page transition to finish before taking its picture
            await Capture(image + ".locations.png");
            PauseScan.IsChecked = true;
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool held = rows.ItemContainerGenerator.ContainerFromIndex(10) is ListBoxItem pausedRow &&
                Find<TextBlock>(pausedRow, t => t.IsVisible && t.Text == "Paused") != null &&
                Find<TextBlock>(pausedRow, t => t.IsVisible && t.Text == "Standard scan") != null &&
                Find<Control>(pausedRow, c => c.IsVisible && c.Style == V.StyleOf("TaskIndicator")) == null &&
                Find<ProgressBar>(pausedRow, p => p.IsVisible && !p.IsIndeterminate) != null;
            await Capture(image + ".locations-paused.png");
            PauseScan.IsChecked = false;
            EndCheckFooter(progress);
            _tasksOpen = tasksOpen;
            ShowTasks();
            ShowView("about");
            var page = GetView("about");
            var earlier = Loading.Begin(page, "Reading folders");
            using (Loading.Begin(page, "Comparing files"))
            {
                earlier.Dispose();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                compact &= PageActivity.Text == "Comparing files" && PageActivity.IsVisible;
                ShowView("settings");
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                compact &= !PageActivity.IsVisible;
                ShowView("about");
            }
            bool delayed;
            using (Loading.Begin(page, "Reading available drives", report: false, delayBar: true))
            {
                UpdateLayout();
                delayed = !PageLoadingBar.IsVisible && !PageActivity.IsVisible && Loading.GetPending(page) == 1;
            }
            using (Loading.Begin(page, "Opening scan results", report: false, delayBar: true))
            {
                await Task.Delay(360);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                delayed &= PageLoadingBar.IsVisible && PageActivity.IsVisible;
                using (Loading.Begin(page, "Reading available drives", report: false, delayBar: true)) { }
                delayed &= PageLoadingBar.IsVisible;
            }
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            delayed &= !PageLoadingBar.IsVisible && !PageActivity.IsVisible;
            var busy = ShowBusy(_current, "Checking files", () => { });
            Rect StopBounds()
            {
                UpdateLayout();
                return new Rect(busy.BusyCancel.TranslatePoint(new Point(), this), busy.BusyCancel.RenderSize);
            }
            var stopBounds = StopBounds();
            busy.Update(null, 0.42, "42 of 100 files checked");
            bool measured = !busy.BusyProgress.IsIndeterminate && busy.BusyPercent.Text == Format.Done(busy.BusyProgress.Value);
            bool steady = StopBounds() == stopBounds;
            busy.Update(null, -1, "Reading file records\n" + new string('x', 250));
            steady &= StopBounds() == stopBounds;
            measured &= busy.BusyProgress.IsIndeterminate && busy.BusyPercent.Text.Length == 0;
            busy.Dispose();
            // while a card keeps the page from use, a list on it stays in the look's colours
            bool themed = new ItemsControl[] { new ListView { View = new GridView() }, new ListBox() }.All(list =>
            {
                list.BeginInit();
                list.Style = (Style)FindResource(list.GetType());
                list.IsEnabled = false;
                list.EndInit();
                list.ApplyTemplate();
                var behind = VisualTreeHelper.GetChild(list, 0);
                return Equals(behind is Border border ? border.Background : ((Control)behind).Background, list.Background);
            });
            bool items = await CheckBusyItems(image + ".items.png");
            ShowView("recover");
            bool recovery = await GetView<RecoverView>("recover").CheckManyDriveLayout(paths, image + ".recover.png");
            bool passed = refresh.Length == 0 && headerFits && compact && bounded && held && measured && recovery && badges.Length == 0 && steady && delayed && items && themed;
            File.WriteAllText(image + ".progress.txt",
                $"Twenty locations: compact summary and activity follows the page {compact}, scroll to final location with room to browse {bounded}, measured and unknown progress {measured}, recovery layout and final drive filter {recovery}." +
                Environment.NewLine + $"Scan footer actions stay compact and the mode badge fits its content: {headerFits}." +
                Environment.NewLine + $"Refresh reports the active method, centers its badge and keeps Stop and Pause in place: {refresh.Length == 0}{(refresh.Length > 0 ? " (not so: " + refresh + ")" : "")}." +
                Environment.NewLine + $"Location rows show Paused with static progress: {held}. The tree and Explore rail badges align, pause, resume and clear: {badges.Length == 0}{(badges.Length == 0 ? "" : " (not so: " + badges + ")")}." +
                Environment.NewLine + $"The progress action keeps its bounds with zero, one and two detail lines: {steady}." +
                Environment.NewLine + $"Location progress stays hidden for quick reads, appears for longer reads and clears when done: {delayed}." +
                Environment.NewLine + $"A list behind the card of a task stays in the look's colours: {themed}." +
                Environment.NewLine + $"A transfer's items each show how far they got, with a Pause and a Remove of their own while there is something left to do: {items}." +
                Environment.NewLine + (passed ? "PROGRESS LAYOUT PASSED" : "PROGRESS LAYOUT FAILED"));
            return passed;
        }

        /// <summary>The progress card of a transfer of several items: each item's line, its own Pause (Play while it
        /// is held) and Remove, none on what is finished, and the count above them.</summary>
        async Task<bool> CheckBusyItems(string picture)
        {
            ShowView("copy");
            var busy = ShowBusy("copy", Words.Get("Copying"), () => { }, Words.Get("Stop"), pause: new WorkPause());
            var rows = new[]
            {
                new BusyItem(0, "Photos 2024", @"D:\Photos 2024", true), new BusyItem(1, "Projects", @"D:\Projects", true),
                new BusyItem(2, "Windows 11.iso", @"D:\Windows 11.iso", false), new BusyItem(3, "Old backups", @"D:\Old backups", true),
                new BusyItem(4, "Documents", @"D:\Documents", true), new BusyItem(5, "Music", @"D:\Music", true),
            };
            var asked = new List<string>();
            busy.ShowItems(rows, (row, hold) => asked.Add((hold ? "hold " : "go on ") + row.Index), row => asked.Add("remove " + row.Index));
            rows[0].Show(Words.Get("Done"), "Done", 1, true);
            rows[1].Show("12.4 GB of 30.1 GB", "", 0.41, false);
            rows[2].Show(Words.Get("Paused") + ", 1.1 GB of 5.6 GB", "Held", 0.2, false);
            rows[3].Show(Words.Get("Removed"), "Off", -1, true);
            rows[4].Show("2 files not copied", "Failed", 1, true);
            rows[5].Show(Words.Get("Waiting"), "", -1, false);
            busy.ItemsShown();
            for (int i = 0; i <= 38; i++)
                busy.Update(Words.Get("Copying"), i / 100d, "1,204 of 3,310 files done, 13.6 GB of 35.6 GB\nD:\\Projects\\engine\\assets", "1.4 GB/s", 1.4e9 + 3e8 * Math.Sin(i / 2d) - (i % 11 == 7 ? 5e8 : 0));
            await Task.Delay(400);
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            Button ButtonOf(int index, string style) => busy.BusyItems.ItemContainerGenerator.ContainerFromIndex(index) is DependencyObject row
                ? Find<Button>(row, b => b.Style == busy.Resources[style]) : null;
            bool ok = busy.BusyBox.ActualWidth == 720 && busy.BusyItemsText.Text == "2 of 6 done, 1 paused, 1 removed";
            ok &= Enumerable.Range(0, rows.Length).All(i =>
                ButtonOf(i, "ItemPause") is Button pause && ButtonOf(i, "ItemRemove") is Button remove &&
                pause.IsVisible == !rows[i].Finished && remove.IsVisible == !rows[i].Finished);
            ok &= ButtonOf(2, "ItemPause")?.Tag == FindResource("IcTaskPlay") && ButtonOf(1, "ItemPause")?.Tag == FindResource("IcTaskPause");
            await Capture(picture);
            ButtonOf(2, "ItemPause")?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ButtonOf(5, "ItemRemove")?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ButtonOf(0, "ItemRemove")?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ok &= string.Join(", ", asked) == "go on 2, remove 5";
            busy.Dispose();
            return ok;
        }
    }
}
#endif
