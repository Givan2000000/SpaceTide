#if TESTS
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>Tasks that end in an unusual way: asked for twice, stopped as they are opened, taken off the list, their files
        /// gone, their window in the tray.  None is lost, and none stays.</summary>
        async Task CheckTaskEdges(Action<string, bool> check, Action<Button> click, string scratch, DuplicatesView dupes, string files)
        {
            string Folder(string name, int count = 6)
            {
                string made = Path.Combine(scratch, "edges", name);
                for (int i = 0; i < count; i++)
                {
                    string inner = Directory.CreateDirectory(Path.Combine(made, "part " + i % 3)).FullName;
                    File.WriteAllText(Path.Combine(inner, i + ".txt"), name + i);
                }
                return ScanSet.Canonical(made);
            }
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 300 && !done(); i++) await Task.Delay(20);
                return done();
            }
            async Task<RunningScan> Held(string path)
            {
                var run = new RunningScan(Settings.Current.ScanOptionsFor(path, ScanMethod.Enumerate), CreateLiveScan(path));
                run.Progress.Pause.Set(true);
                run.Behind = ScanBehind(run, "home");
                await Until(() => run.Scan != null);
                return run;
            }
            bool Kept(string path) => AppState.I.Trees.Values.Any(tree => tree.Target == path && tree.LiveSession == null);
            ToolActivity Row(string key) => ToolActivities.Children.OfType<ToolActivity>().Single(row => row.Key == key);
            bool Idle() => !IsBusy && _scanCts == null && _scansBehind.Count == 0 && _slots.Count == 0 && ToolActivities.Children.Count == 0;
            bool tray = Settings.Current.TrayMode;

            // a scan of the list that is to be shown
            string path = Folder("removed");
            var run = await Held(path);
            using (var hold = ScheduleWork("home", "Check", operation: "hold", resource: WorkResource.LiveBrowser))
            {
                var shown = ShowScan("explore", path);
                bool waits = await Until(() => _slots.Any(slot => slot.Waiting && slot.Key == path)) && !run.Scan.IsCompleted;
                _slots.FirstOrDefault(slot => slot.Waiting)?.Remove();
                await shown;
                check("A scan at work that waits to be shown ends when it is taken off the list", waits && await Until(() => run.Scan.IsCompleted) && !AppState.I.IsScanning && _slots.Count == 1);
            }
            path = Folder("stopped");
            run = await Held(path);
            Row(path).RequestStop();
            Row(path).RequestStop();
            await ShowScan("explore", path);
            check("A click on one that was just stopped reads the place anew", await Until(Idle) && Kept(path) && AppState.I.Tree.Target == path);
            string other = path;
            path = Folder("left");
            run = await Held(path);
            Task first = ShowScan("explore", path), second = OpenLocations("explore", other);
            await second;
            await Task.Delay(100);
            bool goes = (_shownScan == run || _scansBehind.TryGetValue(path, out var listed) && listed == run) && !run.Scan.IsCompleted && AppState.I.Tree.Target == other;
            run.Progress.Pause.Set(false);
            await first;
            check("One that was to be shown, and then something else was, goes on and is kept", goes && await Until(Idle) && Kept(path) && AppState.I.Tree.Target == other);

            // closing the window while only the scan in view is at work
            bool Leave(string answer)
            {
                bool listed = false;
                var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                look.Tick += (s, e) =>
                {
                    var button = OwnedWindows.Cast<Window>().Select(window => Find<Button>(window, one => Equals(one.Content, answer))).FirstOrDefault(one => one != null);
                    if (button == null) return;
                    look.Stop();
                    listed = Find<TextBlock>(Window.GetWindow(button), text => text.Text.Contains(Words.Label(path))) != null;
                    click(button);
                };
                look.Start();
                bool stays = StaysForTasks();
                look.Stop();
                return stays && listed;
            }
            async Task<Task> InView(string name)
            {
                run = await Held(path = Folder(name));
                var view = ShowScan("explore", path);
                await Until(() => _shownScan == run);
                return view;
            }
            Task inView = await InView("in view");
            Settings.Current.TrayMode = false;
            bool names = Leave("Cancel") && IsVisible && !run.Scan.IsCompleted;
            check("Closing the window asks about the scan in view too, and Cancel leaves it at work", names);
            bool goesOn = Leave("Keep in tray") && !IsVisible;
            if (!goesOn) run.Progress.Pause.Set(false);
            await inView;
            goesOn &= await Until(Idle) && Kept(path);
            await ShowFromTray();
            check("Kept in the tray it goes on, though it was paused, and is done", goesOn);
            inView = await InView("ended with the program");
            await StopTasks();
            _leaving = ScanHistory.Closing = false;
            check("Stop all and exit ends the scan in view before the program goes", inView.IsCompleted && run.Scan.IsCompleted && Idle());
            run.Progress.Pause.Set(false);
            await inView;
            path = Folder("twice at once");
            int scans = RunningScan.StartedForTests.Count;
            await Task.WhenAll(StartRequestedScan(path, ScanMethod.Enumerate), StartRequestedScan(path, ScanMethod.Enumerate), OpenLocations("explore", path));
            check("A place asked for three times at once is read once", await Until(Idle) && RunningScan.StartedForTests.Count == scans + 1 && Kept(path));
            path = Folder("gone");
            using (var hold = ScheduleWork("home", "Check", operation: "hold", resource: WorkResource.LiveBrowser))
            {
                var waiting = StartScanAsync(path, ScanMethod.Enumerate);
                await Until(() => _slots.Any(slot => slot.Waiting));
                Directory.Delete(path, true);
                hold.Dispose();
                await waiting;
            }
            check("One whose folder is gone before its turn says so and leaves the results on show", await Until(Idle) && ScanError.Visibility == Visibility.Visible && AppState.I.Tree.LiveSession == null);
            DismissScanError_Click(this, null);

            // copies
            var before = GetView("copy");
            CopyView page = null;
            async Task Fill(string from, string to)
            {
                page = CreateTransfer();
                page.To.Text = Path.Combine(scratch, "edges", to);
                await page.AddPaths(new[] { from });
                await Until(() => page.Go.IsEnabled);
            }
            BusyCard Card() => _cards.FirstOrDefault(card => card.Transfer == page && card.Pause != null);
            using var gate = new ManualResetEventSlim();
            CopyRun.AfterWriteForTests = (t, at, length) => gate.Wait(TimeSpan.FromSeconds(10));
            try
            {
                await Fill(Folder("copied", 200), "copy one");
                click(page.Go);
                bool runs = await Until(() => Card() != null);
                Card().Pause.Set(true);
                gate.Set();
                var row = ToolActivities.Children.OfType<ToolActivity>().Single(one => one.Page == "copy");
                await Task.Delay(300);
                bool held = page.Transferring;
                row.RequestStop();
                row.RequestStop();
                check("A paused copy that is stopped twice ends, and leaves no half file", runs && held && await Until(() => !page.Transferring) && !page.Listed.Any(item => item == null) &&
                    (!Directory.Exists(page.To.Text) || Directory.EnumerateFiles(page.To.Text, "*", SearchOption.AllDirectories).All(file => file.EndsWith(".txt") && new FileInfo(file).Length > 0)));
                ForgetTransfer(page);

                string source = Folder("taken away");
                await Fill(source, "copy two");
                bool said = false;
                using (var hold = ScheduleWork("rename", "Rename files", resource: WorkResource.FileChanges))
                {
                    click(page.Go);
                    bool waits = await Until(() => _slots.Any(slot => slot.Waiting));
                    Directory.Delete(source, true);
                    var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    look.Tick += (s, e) =>
                    {
                        if (OwnedWindows.Cast<Window>().Select(window => Find<Button>(window, one => Equals(one.Content, "OK"))).FirstOrDefault(one => one != null) is not Button ok) return;
                        said = true;
                        click(ok);
                    };
                    look.Start();
                    hold.Dispose();
                    check("A copy whose files are gone before its turn ends and says so", waits && await Until(() => !page.Transferring) && (said || page.Picked.Outcome != null) &&
                        (!Directory.Exists(page.To.Text) || !Directory.EnumerateFiles(page.To.Text, "*", SearchOption.AllDirectories).Any()));
                    look.Stop();
                }
                ForgetTransfer(page);

                // three at work while the window is in the tray
                gate.Reset();
                await Fill(Folder("copied in the tray"), "copy three");
                click(page.Go);
                await Until(() => Card() != null);
                path = Folder("scanned in the tray");
                run = await Held(path);
                var apps = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                dupes.SetLocations(files);
                dupes.WaitForTest = token => apps.Task;
                var search = dupes.RunSearchForTest();
                dupes.WaitForTest = null;
                BackgroundTasks.StayOnce();
                HideToTray();
                bool hidden = !IsVisible && page.Transferring && !run.Scan.IsCompleted && !search.IsCompleted;
                gate.Set();
                run.Progress.Pause.Set(false);
                apps.TrySetResult(true);
                bool done = await Until(Idle) && !IsVisible && !page.Transferring;
                await Task.Delay(300);
                await ShowFromTray();
                check("Three tasks that end while the window is in the tray are done and there to see when it comes back", hidden && done && Kept(path) && page.Picked.Outcome != null &&
                    Directory.EnumerateFiles(page.To.Text, "*", SearchOption.AllDirectories).Count() == 6 && GetView("dupes") == dupes && dupes.ResultSummary.Text.Contains("1 set"));
                ForgetTransfer(page);
            }
            finally
            {
                CopyRun.AfterWriteForTests = null;
                gate.Set();
                _views["copy"] = before;
                ShowView("about");
            }

            // a question while the window is in the tray stands alone: the window must not come up over it
            BackgroundTasks.StayOnce();
            HideToTray();
            _ = Dispatcher.BeginInvoke(new Action(() => Dialogs.Info(this, "Alone", "Asked while the window was closed.")));
            Window Alone() => Application.Current.Windows.Cast<Window>().FirstOrDefault(window => window != this && window.IsVisible && window.Title == "Alone");
            bool asked = await Until(() => Alone() != null) && Alone().Owner == null;
            await ShowFromTray();
            await Task.Delay(200);
            var alone = Alone();
            bool above = false;
            if (alone != null)
            {
                IntPtr mine = new WindowInteropHelper(this).Handle, box = new WindowInteropHelper(alone).Handle;
                for (IntPtr window = GetWindow(mine, 3); window != IntPtr.Zero && !above; window = GetWindow(window, 3)) above = window == box;   // (the one before it, towards the front)
                alone.Close();
            }
            check("A question asked while the window was closed stands in front of it when it comes back", asked && above);
            Settings.Current.TrayMode = tray;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr window, uint which);
    }
}
#endif
