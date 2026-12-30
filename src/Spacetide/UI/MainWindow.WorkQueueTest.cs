#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <returns>What is not as it should be; empty when all is.</returns>
        async Task<string> CheckTaskAnimations(string scratch, FrameworkElement queued)
        {
            var shortcut = WorkMenu().Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Task animation…"));
            shortcut.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var settings = GetView("settings");
            using var read = Loading.Begin(settings, "Reading settings", report: false);
            var style = (Style)FindResource("TaskIndicator");
            Control Indicator(DependencyObject parent) => Find<Control>(parent, c => c.Style == style && c.IsVisible);
            RadioButton Tile(string group, string name) => Find<RadioButton>(settings, b => b.IsVisible && b.GroupName.EndsWith(group) && Equals(b.Tag, name));
            double Drawing(FrameworkElement part)
            {
                var picture = new RenderTargetBitmap((int)part.ActualWidth, (int)part.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                picture.Render(part);
                var pixels = new int[picture.PixelWidth * picture.PixelHeight];
                picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
                return pixels.Aggregate(0, (sum, pixel) => unchecked(sum * 31 + pixel));
            }
            double Frame(Control icon, TaskAnimation choice)
            {
                switch (choice)
                {
                    case TaskAnimation.Spinner:
                        return ((RotateTransform)Find<RingGauge>(icon, r => true).RenderTransform).Angle;
                    case TaskAnimation.Chomper:
                        return ((RotateTransform)Find<System.Windows.Shapes.Path>(icon, p => p.RenderTransform is RotateTransform).RenderTransform).Angle;
                    case TaskAnimation.Pulse:
                        return Find<Ellipse>(icon, dot => dot.Name == "First").Opacity;
                    case TaskAnimation.Tide:
                    case TaskAnimation.Orbit:
                    case TaskAnimation.Bars:
                        return Drawing(Find<Controls.DrawnTask>(icon, t => true));
                    default:
                        return Find<Ellipse>(icon, dot => true).HasAnimatedProperties ? 1 : 0;
                }
            }
            var wrong = new List<string>();
            void Must(bool ok, string what) { if (!ok) wrong.Add(what); }
            string ini = Path.Combine(App.DataDir, "settings.ini");
            foreach (TaskAnimation choice in Enum.GetValues(typeof(TaskAnimation)))
            {
                var tile = Tile("taskanimation", choice.ToString());
                tile.IsChecked = true;
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                var running = ToolActivities.Children.OfType<ToolActivity>().Select(Indicator).ToArray();
                var icons = running.Concat(new[] { Indicator(tile) })   // (each tile of Settings shows a kind of its own)
                    .ToArray();
                Must((NavDupes.Template.FindName("WorkRing", NavDupes) as FrameworkElement)?.IsVisible == true, choice + ": the line of the tab");
                if (running.Length < 2 || icons.Any(i => i == null || Loading.GetAnimation(i) != choice)) return choice + ": " + string.Join(", ", icons.Select(i => i == null ? "no indicator" : Loading.GetAnimation(i).ToString()));
                var frames = icons.Select(i => Frame(i, choice)).ToArray();
                bool AsChosen() => icons.Select((i, n) => choice == TaskAnimation.Still ? Frame(i, choice) == 0 && frames[n] == 0 :
                    Math.Abs(Frame(i, choice) - frames[n]) > 0.001).All(matches => matches);
                await Task.Delay(145);
                for (int more = 0; more < 6 && !AsChosen(); more++) await Task.Delay(145);   // (a busy PC draws late)
                Must(AsChosen(), choice + ": moving");
                Must(Indicator(queued) == null && Indicator(NavExplore) == null && AutomationProperties.GetItemStatus(NavExplore) == "1 queued", choice + ": a queued task stays still (" + AutomationProperties.GetItemStatus(NavExplore) + ")");
                Must(PageLoadingBar.IsVisible && (choice == TaskAnimation.Still
                    ? (PageLoadingBar.Template.FindName("Unknown", PageLoadingBar) as Border)?.IsVisible == true
                    : (PageLoadingBar.Template.FindName("SweepOffset", PageLoadingBar) as TranslateTransform)?.HasAnimatedProperties == true), choice + ": the page's bar");
                if (choice != TaskAnimation.Spinner) Must(Settings.Read(ini).Animation == choice, choice + ": saved");
                if (choice == TaskAnimation.Chomper) await Capture(Path.Combine(scratch, "task-animation.png"));
            }
            Tile("taskanimation", "Spinner").IsChecked = true;
            var moving = Tile("progress", "Chomper");
            moving.IsChecked = true;
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            var runner = PageLoadingBar.Template.FindName("Runner", PageLoadingBar) as ProgressRunner;
            if (!(runner?.Child.RenderTransform is TransformGroup group) || !runner.Travel) return "the moving chomper";
            double x = group.Value.OffsetX;
            await Task.Delay(180);
            Must(Math.Abs(group.Value.OffsetX - x) > 1 && Settings.Read(ini).ProgressStyle == BarMotion.Chomper, "the chomper moves and is saved");
            await Capture(Path.Combine(scratch, "progress-motion.png"));
            Tile("progress", "Blocks").IsChecked = true;
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            Must(PageLoadingBar.OpacityMask != null && Loading.GetMotion(PageLoadingBar) == BarMotion.Blocks, "blocks");
            Settings.Current.ProgressStyle = BarMotion.Automatic;
            ApplyTaskAnimation();
            Settings.Current.Save();
            var eta = new ProgressEstimate();
            Must(eta.Sample(0, 0) == "" && eta.Sample(0.2, 2) == "About 8 s left" &&
                  eta.Sample(0.2, 7) == "" && eta.Sample(0.4, 8, true) == "" &&
                  eta.Sample(0.5, 9) == "" && eta.Sample(0.7, 11, phase: "Next") == "" &&
                  eta.Sample(0.1, 12) == "" && eta.Sample(1, 15) == "", "the time left");
            string legacy = Path.Combine(scratch, "old-settings.ini");
            File.WriteAllText(legacy, "OneJobAtATime=True");
            Must(Settings.Read(legacy).Animation == TaskAnimation.Spinner && Settings.Read(legacy).TasksAtOnce == 1, "older settings");
            File.AppendAllText(legacy, Environment.NewLine + "TaskAnimation=99");
            Must(Settings.Read(legacy).Animation == TaskAnimation.Spinner && Settings.Read(ini).Animation == TaskAnimation.Spinner, "a value that does not exist");
            return string.Join("; ", wrong);
        }

        /// <summary>One task is stopped while two wait behind it.</summary>
        async Task CheckStopBeforeOthers(Action<string, bool> check, Action<Button> click)
        {
            int stops = 0;
            using var turn = ScheduleWork("rename", "Rename 3 files", resource: WorkResource.FileChanges);
            var row = StartActivity("rename", "Renaming", () => stops++);
            using var second = ScheduleWork("copy", "Copy notes", resource: WorkResource.FileChanges);
            using var third = ScheduleWork("delete", "Delete notes", resource: WorkResource.FileChanges);
            click(row.StopButton);
            check("Stop is taken once, says so in its row, and leaves what waits behind it alone",
                stops == 1 && !row.StopButton.IsEnabled && row.Left == "Stopping…" && second.Waiting && third.Waiting);
            RemoveActivity(row);
            turn.Dispose();
            bool one = await second.Ready && third.Waiting;
            await Task.Delay(700);
            check("Only the next one starts then, and the window names it", one && ToastHost.Visibility == Visibility.Visible &&
                ToastSaid.EndsWith("Next task started: Copy notes.") && ToastAction.Visibility == Visibility.Visible && Equals(ToastAction.Content, "Show"));
            ToastClose_Click(this, null);
            await Task.Delay(500);
            second.Dispose();
            bool other = await third.Ready;
            await Task.Delay(700);
            check("One that starts because the one before it is done is not announced", other && ToastHost.Visibility != Visibility.Visible);
        }

        /// <summary>Presses this button of the box that comes next.</summary>
        /// <param name="open">Told while the box is open.</param>
        void AnswerBox(string answer, Action<Button> click, Action open)
        {
            int tries = 0;
            var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            look.Tick += (s, e) =>
            {
                var button = OwnedWindows.Cast<Window>().Select(window => Find<Button>(window, one => Equals(one.Content, answer))).FirstOrDefault(one => one != null);
                if (button == null && ++tries < 50) return;
                look.Stop();
                if (button == null) return;
                open();
                click(button);
            };
            look.Start();
        }

        /// <summary>Undo is pressed twice while files are copied.</summary>
        async Task CheckUndoWaits(Action<string, bool> check, Action<Button> click)
        {
            using var copying = ScheduleWork("copy", "Copy notes", resource: WorkResource.FileChanges);
            bool asked = false;
            AnswerBox("Undo", click, () => asked = !_slots.Any(slot => slot.Waiting));
            Task<int> Undo() => UndoRuns.Moved(this, "log", "no such journal", "Moved 3 files", 3);
            var first = Undo();
            // (it looks first how the run goes back: neither that nor the question waits for the copy)
            for (int i = 0; i < 200 && !_slots.Any(slot => slot.Waiting); i++) await Task.Delay(20);
            var waiting = _slots.Where(slot => slot.Waiting).ToArray();
            const string said = "Undo: Moved 3 files. Waits for: Copy notes";
            check("Undo asks while the copy runs, then waits behind the copy and says so", asked && waiting.Length == 1 && waiting[0].Title == "Undo: Moved 3 files" && !first.IsCompleted &&
                ToastHost.Visibility == Visibility.Visible && ToastSaid == said);
            ToastClose_Click(this, null);
            check("A second click on it neither asks nor starts it again", await Undo() == -1 && _slots.Count(slot => slot.Waiting) == 1 && ToastHost.Visibility == Visibility.Visible && ToastSaid == said);
            foreach (var slot in waiting) slot.Remove();
            check("Taken off the list, it is over and no longer said to wait", await first == -1 && ToastHost.Visibility != Visibility.Visible);
        }

        /// <summary>Tasks that change files wait only for those they meet: at a file or folder, or while one is at work on the drive the other fills.</summary>
        async Task CheckPlaces(Action<string, bool> check, Action<Button> click, string scratch)
        {
            string At(string name) => Path.Combine(scratch, "places", name);
            Func<WorkPlaces> Changes(string path, bool frees = false, bool fills = false) => () =>
            {
                var places = new WorkPlaces(frees);
                places.Writes(path);
                if (fills) places.Fills(path);
                return places;
            };
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 200 && !done(); i++) await Task.Delay(20);
                return done();
            }
            string page = _current;
            var pause = new WorkPause();
            using var copy = ScheduleWork("copy", "Copy notes", resource: WorkResource.FileChanges, places: Changes(At("notes"), frees: true));
            var row = StartActivity("copy", "Copying", () => { }, pause);
            using (var other = ScheduleWork("rename", "Rename photos", resource: WorkResource.FileChanges, places: Changes(At("photos"))))
                check("A task that meets no other starts beside it, and nobody hears that it waited", await Until(() => !other.Waiting) && !other.Waited && ToastHost.Visibility != Visibility.Visible);
            ShowView("delete");
            using (var inside = ScheduleWork("delete", "Delete March", resource: WorkResource.FileChanges, places: Changes(At("notes\\March")), shows: true))
            {
                bool card = await Until(() => inside.Card != null);
                check("One inside the other waits, and its page says for what and where they meet", card && inside.Waiting && BusyOverlay.Content == inside.Card &&
                    inside.Card.BusyText.Text == "Delete March" && inside.Card.BusyDetail.Text == "Waits for: Copy notes\nBoth work on " + At("notes\\March") &&
                    !inside.Card.BusyStart.IsVisible && !inside.Startable && inside.Reason == WaitingRows.Why.Text);
                using var third = ScheduleWork("rename", "Rename March", resource: WorkResource.FileChanges, places: Changes(At("notes\\March\\1.txt")));
                using var fourth = ScheduleWork("rename", "Rename films", resource: WorkResource.FileChanges, places: Changes(At("films")));
                check("What does not meet them passes them in the queue; what does stays behind", await Until(() => !fourth.Waiting && third.Place != null) && third.Waiting);
                pause.Set(true);
                check("A paused task holds back what it meets, and is said to be paused", await Until(() => inside.Reason == "Waits for: Copy notes (paused)") && inside.Waiting);
                pause.Set(false);
                click(inside.Card.BusyCancel);
                check("Removed on its page, it is over, and its card with it", !await inside.Ready && BusyOverlay.Visibility != Visibility.Visible);
            }
            using (var filling = ScheduleWork("copy", "Copy films", resource: WorkResource.FileChanges, places: Changes(At("films"), fills: true), shows: true))
            {
                check("One that needs the room another frees waits for it, and can start all the same", await Until(() => filling.Card != null) && filling.Waiting && filling.Startable &&
                    filling.Card.BusyStart.Visibility == Visibility.Visible && filling.Card.BusyDetail.Text.EndsWith("Both work on " + Path.GetPathRoot(scratch)));
                pause.Set(true);
                check("It goes on by itself when the other is paused", await Until(() => !filling.Waiting) && filling.Card.BusyStart != null && !_cards.Contains(filling.Card));
                pause.Set(false);
            }
            RemoveActivity(row);
            ShowView(page);
        }

        /// <summary>What went wrong is said over the window in its own look, with nothing left waiting behind the box.</summary>
        async Task CheckErrorBoxes(Action<string, bool> check, Action<Button> click, string scratch)
        {
            bool free = false, looked = false;
            void Answer(Func<bool> then)
            {
                looked = free = false;
                AnswerBox("OK", click, () =>
                {
                    looked = true;
                    free = then();
                });
            }
            using (ScheduleWork("explore", "Browse", resource: WorkResource.LiveBrowser))
            {
                string missing = Path.Combine(scratch, "no such folder"), key = ScanSet.Canonical(missing);
                Answer(() => !_slots.Any(slot => slot.Key == key) && ToolActivities.Children.Count == 0);
                await StartRequestedScan(missing, ScanMethod.Enumerate);
                check("A scan that cannot be made gives up its turn and its row before it says why", looked && free);
            }
            Answer(() => true);
            check("An error nobody foresaw is said in the look of the program", Dialogs.Unforeseen("Something went wrong", App.Trouble("Sample")) && looked);
        }

        /// <summary>The list of tasks opens to whole rows, and the parts of its rows stand in columns.</summary>
        void CheckTaskRows(Action<string, bool> check)
        {
            int height = Settings.Current.TasksHeight;
            Settings.Current.TasksHeight = 0;
            Rect Of(FrameworkElement part, FrameworkElement within) => part.TransformToAncestor(within).TransformBounds(new Rect(part.RenderSize));
            bool Whole(FrameworkElement row, FrameworkElement within) => Of(row, within) is Rect at && (at.Bottom <= within.ActualHeight + 0.5 || at.Top >= within.ActualHeight - 1.5);   // (the list has an edge of 1)
            ToolActivity[] Running() => ToolActivities.Children.OfType<ToolActivity>().ToArray();
            bool AllWhole() => Running() is var rows && rows.Any(row => Of(row, ToolDetailsHost).Bottom <= ToolDetailsHost.ActualHeight + 0.5) && rows.All(row => Whole(row, ToolDetailsHost)) &&
                Enumerable.Range(0, WaitingRows.Rows.Items.Count).Select(n => WaitingRows.Rows.ItemContainerGenerator.ContainerFromIndex(n) as FrameworkElement).Where(row => row != null).All(row => Whole(row, WaitingRows.Rows)) &&
                Of(WaitingRows, TaskLists).Bottom <= TaskLists.ActualHeight + 0.5;
            foreach (string many in new[] { "1", "2+3", "5+3", "1+50", "50" })
            {
                if (_tasksOpen) CloseTasks();
                var end = SampleTasks(many);
                var rows = Running();
                check("The list of tasks opens to whole rows: " + many, AllWhole() && TaskLists.ActualHeight <= RootGrid.ActualHeight * 0.5);
                var wrong = new List<string>();
                foreach (var row in rows)
                {
                    var parts = row.Parts.Where(part => part.IsVisible && !(part is TextBlock { Text: "" })).ToArray();
                    for (int i = 1; i < parts.Length; i++)
                        if (Of(parts[i - 1], row).Right > Of(parts[i], row).Left - 4) wrong.Add(row.Title + ": part " + i);
                    for (int i = 0; i < row.Parts.Length; i++)
                        if (Math.Abs(i == 1 ? Of(row.Parts[i], row).Right - Of(rows[0].Parts[i], rows[0]).Right : Of(row.Parts[i], row).Left - Of(rows[0].Parts[i], rows[0]).Left) > 0.5) wrong.Add(row.Title + ": column " + i);
                }
                check("The parts of a task's row stand in columns with room between them: " + many + string.Concat(wrong.Take(5).Select(one => " (" + one + ")")), wrong.Count == 0);
                end();
            }
            foreach (int byHand in new[] { 0, 110, 170, 205 })
            {
                CloseTasks();
                Settings.Current.TasksHeight = byHand;
                var end = SampleTasks("2");
                double opened = TaskLists.Height;
                RefreshActivityCounts();
                bool still = TaskLists.Height == opened && AllWhole();
                var endMore = SampleTasks("0+3");
                double then = TaskLists.Height;
                check($"The open list of tasks {(byHand > 0 ? "stays as high as the user left it" : "gets room for what comes, and none is taken back")}, no row of it cut: {byHand} ({opened} to {then})",
                    still && AllWhole() && (byHand > 0 ? opened == byHand && then == byHand : then > opened));
                endMore();
                check("A task that goes moves nothing: " + byHand, TaskLists.Height == then);
                end();
            }
            CloseTasks();
            Settings.Current.TasksHeight = 0;
            int queue = Settings.Current.QueueRows;
            Settings.Current.QueueRows = 0;
            var endLong = SampleTasks("2+20");
            UpdateLayout();
            int usual = _queueRows;
            double low = TaskLists.Height;
            SizeQueue(2);
            UpdateLayout();
            check($"The queue dragged higher shows more of what waits, in whole rows ({usual} to {_queueRows})", _queueRows == usual + 2 && TaskLists.Height > low && AllWhole());
            SizeQueue(-4);
            UpdateLayout();
            check($"Dragged lower it shows less, and the panel gives the room back ({_queueRows})", _queueRows == usual - 2 && TaskLists.Height < low && AllWhole());
            SizeQueue(-100);
            check("One of what waits always stays in view", _queueRows == 1);
            SizeQueue(usual - 3);
            QueueSized(false);
            endLong();
            CloseTasks();
            endLong = SampleTasks("2+20");
            UpdateLayout();
            check($"It opens again as it was left ({_queueRows})", _queueRows == usual - 2 && Settings.Current.QueueRows == usual - 2 && AllWhole());
            QueueSized(true);
            UpdateLayout();
            check($"A double-click on its handle gives it its usual height again ({_queueRows})", _queueRows == usual && Settings.Current.QueueRows == 0 && AllWhole());
            endLong();
            CloseTasks();
            Settings.Current.QueueRows = queue;
            Settings.Current.TasksHeight = height;
        }

        /// <summary>With a number of tasks at once so many start, and the next as soon as one ends or the number is raised.</summary>
        async Task CheckAtOnce(Action<string, bool> check, string scratch)
        {
            Func<WorkPlaces> Alone(int n) => () =>
            {
                var places = new WorkPlaces(false);
                places.Writes(Path.Combine(scratch, "at once", n.ToString()));
                return places;
            };
            int before = _atOnce;
            foreach (int most in new[] { 2, 3, 4 })
            {
                SetWorkMode(most);
                var tasks = Enumerable.Range(0, most + 2).Select(n => ScheduleWork("rename", "Task " + n, resource: WorkResource.FileChanges, places: Alone(n))).ToArray();
                async Task<bool> Running(int count)
                {
                    for (int i = 0; i < 100 && tasks.Count(task => !task.Waiting) != count; i++) await Task.Delay(20);
                    await Task.Delay(100);   // (and no more than those)
                    return tasks.Count(task => !task.Waiting) == count && tasks.Take(count).All(task => !task.Waiting);
                }
                check($"{most} at once: so many start, the others wait", await Running(most));
                tasks[0].Dispose();
                check($"{most} at once: one that ends lets the next begin", await Running(most + 1));
                SetWorkMode(0);
                check($"{most} at once: with no number the rest starts too", await Running(most + 2));
                foreach (var task in tasks) task.Dispose();
            }
            SetWorkMode(before);
        }

        async Task<bool> CheckPaneQueue(string scratch, string files, DuplicatesView dupes)
        {
            var results = new List<string>();
            bool ok = true;
            // (written as they come: one that never ends is the one after the last)
            void Check(string name, bool passed) { results.Add((passed ? "PASS  " : "FAIL  ") + name); ok &= passed; File.WriteAllLines(Path.Combine(scratch, "queue-checks.txt"), results); }
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            WorkSlot Waiting(string page) => _slots.Single(s => s.Waiting && s.Page == page);
            Button ActionButton(FrameworkElement row, string name) => Find<Button>(row, b => b.Content as string == name || AutomationProperties.GetName(b).StartsWith(name + " "));
            ListBoxItem RowOf(WorkSlot slot)
            {
                WaitingRows.Rows.ScrollIntoView(slot);
                UpdateLayout();
                return (ListBoxItem)WaitingRows.Rows.ItemContainerGenerator.ContainerFromItem(slot);
            }
            string[] Order() => _slots.Where(s => s.Waiting).Select(s => s.Title).ToArray();
            bool Badge(RadioButton nav, string status)
            {
                nav.ApplyTemplate();
                var badge = (Border)nav.Template.FindName("ActivityBadge", nav);
                return badge.IsVisible && AutomationProperties.GetItemStatus(nav) == status;
            }

            int previousMode = _atOnce;
            var held = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                DismissScanError_Click(this, null);
                ShowView("dupes");
                dupes.SetLocations(files);
                UpdateLayout();
                var idleContent = dupes.FindBtn.Content;
                double width = dupes.FindBtn.ActualWidth;
                SetWorkMode(1);
                using (var blocker = ScheduleWork("about", "Hold duplicate search in queue"))
                {
                    var queued = dupes.RunSearchForTest();
                    UpdateLayout();
                    var runningWidth = dupes.FindBtn.ActualWidth;
                    Check($"Queued search shows Stop in the strip and holds the start button ({width:F2} to {runningWidth:F2} wide)",
                        dupes.StopBtn.IsVisible && dupes.StopBtn.IsEnabled && Equals(dupes.StopBtn.Content, "Stop") && !dupes.FindBtn.IsEnabled &&
                        runningWidth == width && dupes.StageText.Text == "Queued");
                    Click(dupes.StopBtn);
                    Check("Stopping the queued search acknowledges the click", !dupes.StopBtn.IsEnabled && Equals(dupes.StopBtn.Content, "Stopping…"));
                    await queued;
                    Check("The search button is back after a queued stop",
                        !dupes.StopBtn.IsVisible && dupes.FindBtn.Content == idleContent && dupes.FindBtn.IsEnabled && !_slots.Any(s => s.Page == "dupes"));
                }
                var apps = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                dupes.WaitForTest = token => apps.Task;
                var preparing = dupes.RunSearchForTest();
                UpdateLayout();
                double stripHeight = (double)FindResource("StripHeight");
                var duplicateRow = ToolActivities.Children.OfType<ToolActivity>().Single(r => r.Page == "dupes");
                bool steady = dupes.ProgressStrip.IsVisible && dupes.ProgressStrip.ActualHeight == stripHeight;
                Click(dupes.PauseBtn);
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                UpdateLayout();
                steady &= duplicateRow.Paused && Equals(dupes.PauseBtn.Content, "Resume") && dupes.ProgressStrip.ActualHeight == stripHeight;
                duplicateRow.PauseToggle.IsChecked = false;
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                Check($"Pause and Resume agree with Tasks and keep the same strip height ({dupes.ProgressStrip.ActualHeight} of {stripHeight}, {dupes.PauseBtn.Content})", steady &&
                    !duplicateRow.Paused && Equals(dupes.PauseBtn.Content, "Pause") && dupes.ProgressStrip.ActualHeight == stripHeight);
                Click(dupes.StopBtn);
                bool prompt = await Task.WhenAny(preparing, Task.Delay(3000)) == preparing;
                apps.TrySetResult(true);
                await preparing;
                Check("Stop returns control while the installed-app list is still loading", prompt &&
                    dupes.FindBtn.Content == idleContent && dupes.FindBtn.IsEnabled);
                SetWorkMode(previousMode);
                dupes.WaitForTest = token => held.Task;
                var search = dupes.RunSearchForTest();
                dupes.WaitForTest = null;
                ShowView("about");
                SetWorkMode(1);
                string next = Directory.CreateDirectory(Path.Combine(scratch, "next scan")).FullName;
                string extra = Directory.CreateDirectory(Path.Combine(scratch, "extra scan")).FullName;
                var scan = StartRequestedScan(next, ScanMethod.Enumerate);
                var added = StartRequestedScan(extra, ScanMethod.Enumerate);
                using var removed = ScheduleWork("rename", "Rename files");
                using var read = Loading.Begin(GetView("about"), "Reading file details");
                ShowView("settings");
                Click(ActivityButton);   // the list of tasks opens only when asked
                await Task.Delay(350);
                UpdateLayout();
                var first = Waiting("explore");
                var second = Waiting("home");
                var uneven = Cli.TextAlignCheck.Find(TaskLists, "footer");
                Check("Running and queued footer labels align with their actions" + string.Concat(uneven.Select(u => Environment.NewLine + "      " + u)), uneven.Count == 0);
                Check("Running and queued badges are visible on the section names", Badge(NavDupes, "1 running") &&
                    Badge(NavExplore, "1 queued") && Badge(NavHome, "1 queued") && Badge(NavAbout, "1 running"));
                Check("FIFO positions and controls appear before any queued scan reads a file",
                    ScanFooter.Visibility == Visibility.Collapsed && !scan.IsCompleted && !added.IsCompleted &&
                    Find<TextBlock>(RowOf(first), t => t.Text == "1") != null && Find<TextBlock>(RowOf(first), t => t.Text == first.Title) != null &&
                    Find<TextBlock>(RowOf(second), t => t.Text == "2") != null && WaitingRows.Total.Text == "3 queued");
                await Capture(Path.Combine(scratch, "queue.png"));
                string animations = await CheckTaskAnimations(scratch, RowOf(first));
                Check("Selecting each animation changes both running jobs and the preview, keeps queued clocks still, and saves the choice" +
                    (animations.Length == 0 ? "" : " (" + animations + ")"), animations.Length == 0);
                Click(ActivityButton);
                await Task.Delay(Settings.Current.GlideTime + 80);   // (it glides away)
                Check("Collapsing the footer preserves the counts and navigation badges", !ToolDetailsHost.IsVisible && ActivityButton.IsVisible && Badge(NavHome, "1 queued"));
                Click(ActivityButton);
                Click(ActionButton(RowOf(removed), "Remove"));
                Check("Remove skips only the selected job", !await removed.Ready && first.Waiting && second.Waiting);
                Click(ActionButton(RowOf(second), "Start now"));
                Check("Start now overlaps a separate drive scan with the held duplicate search", !second.Waiting && !search.IsCompleted && first.Waiting);
                await added;
                Check("Independent scan keeps the current pane and produces a browsable result",
                    _current == "settings" && AppState.I.Trees.Values.Any(t => t.FindByPath(extra) >= 0) && first.Waiting);
                SetWorkMode(0);
                Check("Switching to parallel tasks starts waiting work while another job continues", !first.Waiting && !search.IsCompleted);
                await scan;
                Check("A queued foreground scan finishing after navigation keeps the current pane",
                    _current == "settings" && AppState.I.Trees.Values.Any(t => t.FindByPath(next) >= 0));
                held.TrySetResult(true);
                await search;
                read.Dispose();
                Check("Completed scans and page reads clear their section counts", Loading.GetPending(NavDupes) == 0 &&
                    Loading.GetPending(NavExplore) == 0 && Loading.GetPending(NavAbout) == 0);
                SetWorkMode(1);
                bool askedOnce = true;
                using var head = ScheduleWork("about", "First");
                using var middle = ScheduleWork("about", "Second");
                using var tail = ScheduleWork("about", "Third");
                head.Dispose();
                Check("Only the first waiting job starts when the previous job finishes", await middle.Ready && tail.Waiting);
                middle.Dispose();
                Check("The final queued job starts automatically", await tail.Ready);

                tail.Dispose();

                // fifty: low rows, only those in view made, in any order, off the list one by one or all at once
                using var busy = ScheduleWork("about", "Busy");
                var many = Enumerable.Range(1, 50).Select(n => ScheduleWork("rename", "Task " + n)).ToArray();
                if (!TaskLists.IsVisible) Click(ActivityButton);
                UpdateLayout();
                int rows = Enumerable.Range(0, 50).Count(n => WaitingRows.Rows.ItemContainerGenerator.ContainerFromIndex(n) != null);
                Check($"Fifty queued tasks are one list of low rows; only those near the view are made ({rows})", rows > 0 && rows < 45 &&
                    WaitingRows.Total.Text == "50 queued" && WaitingRows.Why.Text == "They start one at a time, in this order." && TaskLists.ActualHeight <= RootGrid.ActualHeight * 0.6);
                await Capture(Path.Combine(scratch, "fifty.png"));
                WaitingRows.Rows.SelectedItems.Add(many[29]);
                WaitingRows.Rows.SelectedItems.Add(many[9]);
                Click(WaitingRows.NextButton);
                Check("Do next puts the picked tasks first, in their own order, and keeps them picked",
                    Order().Take(4).SequenceEqual(new[] { "Task 10", "Task 30", "Task 1", "Task 2" }) && WaitingRows.Rows.SelectedItems.Count == 2 &&
                    !WaitingRows.NextButton.IsEnabled && many[9].Place == "1" && many[0].Place == "3");
                await Capture(Path.Combine(scratch, "fifty-picked.png"));
                OrderQueue(new[] { busy }.Concat(_slots.Where(s => s.Waiting)).ToArray());
                Check("A new order leaves out a task that has started meanwhile", _slots.Count(s => s == busy) == 1 && _slots.Count == _slots.Distinct().Count() && Order().Length == 50);
                Check("Leaving with fifty tasks asks once, and Cancel keeps them", AskedToLeave("Cancel", "leaving-fifty.png") && _slots.Count(s => s.Waiting) == 50);
                foreach (var one in many) one.Remove();
                Check("An emptied queue leaves the list", WaitingRows.Visibility == Visibility.Collapsed && !_slots.Any(s => s.Waiting));
                busy.Dispose();
                SetWorkMode(0);
                using var edit = ScheduleWork("rename", "Rename files", resource: WorkResource.FileChanges);
                using var undo = ScheduleWork("settings", "Undo move", resource: WorkResource.FileChanges);
                Check("File changes wait for the preceding writer even in parallel mode", undo.Waiting && !ActionButton(RowOf(undo), "Start now").IsEnabled && WaitingRows.Why.Text == undo.Reason);
                edit.Dispose();
                Check("The waiting writer starts as soon as the first writer ends", await undo.Ready);
                undo.Dispose();
                await CheckStopBeforeOthers(Check, Click);
                await CheckUndoWaits(Check, Click);
                await CheckPlaces(Check, Click, scratch);
                await CheckTaskEdges(Check, Click, scratch, dupes, files);
                CheckTaskRows(Check);
                await CheckAtOnce(Check, scratch);
                await CheckErrorBoxes(Check, Click, scratch);

                using var holdDrive = new ManualResetEventSlim();
                var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Settings.Current.KeepHistory = true;
                Settings.Current.Apply();
                _holdHistoryPartForTest = (t, n, path, taken) =>
                {
                    if (path != next) return;
                    entered.TrySetResult(true);
                    holdDrive.Wait(TimeSpan.FromSeconds(10));
                };
                var foreground = StartScanAsync(ScanSet.Canonical(new[] { next, extra }), forceFull: true);
                _holdHistoryPartForTest = null;
                try
                {
                    bool started = await Task.WhenAny(entered.Task, Task.Delay(5000)) == entered.Task;
                    ShowView("about");
                    string parallel = Directory.CreateDirectory(Path.Combine(scratch, "parallel scan")).FullName;
                    await StartRequestedScan(parallel, ScanMethod.Enumerate);
                    Check("Two drive scans run together and finishing the second keeps the first alive",
                        started && !foreground.IsCompleted && !_scanCts.IsCancellationRequested && _current == "about" &&
                        AppState.I.Trees.Values.Any(t => t.FindByPath(parallel) >= 0));
                }
                finally { holdDrive.Set(); await foreground; }

                int a = 0, b = 0;
                var leftPause = new WorkPause();
                const string cannot = "This check cannot pause.";
                using var left = ShowBusy("dupes", "Verifying duplicates", () => a++, pause: leftPause);
                using var right = ShowBusy("about", "Checking files", () => b++, noPause: cannot);
                ShowView("dupes");
                right.Update(null, 0.5, "5 of 10 files");
                Check("Returning to a pane brings back its own progress card", BusyOverlay.Content == left && left.BusyDetail.Text.Length == 0);
                ShowView("settings");
                var rightRow = ToolActivities.Children.OfType<ToolActivity>().Single(r => r.Page == "about");
                var leftRow = ToolActivities.Children.OfType<ToolActivity>().Single(r => r.Page == "dupes");
                var stopLeft = ActionButton(leftRow, "Stop");
                var stopRight = ActionButton(rightRow, "Stop");
                var progress = new ScanProgress();
                BeginCheckFooter(AppState.I.Tree, progress, () => { });
                if (!_tasksOpen) Click(ActivityButton);
                await Task.Delay(Settings.Current.GlideTime + 80);
                UpdateLayout();
                Rect Bounds(FrameworkElement element) =>
                    element.TransformToAncestor(RootBorder).TransformBounds(new Rect(element.RenderSize));
                Rect pauseAt = Bounds(PauseScan), stopAt = Bounds(StopScan);
                Check($"Stop buttons sit after their task labels, in one column, with room between rows ({Bounds(ScanTitle)}, {pauseAt}, {stopAt}, {Bounds(stopLeft)}, {Bounds(stopRight)})",
                    pauseAt.Right < stopAt.Left && Bounds(ScanTitle).Right < pauseAt.Left &&
                    Bounds(stopLeft).Left > Bounds(ActionButton(leftRow, NavDupes.Content.ToString())).Right &&
                    Bounds(stopRight).Left > Bounds(ActionButton(rightRow, NavAbout.Content.ToString())).Right &&
                    Bounds(stopLeft).Left == Bounds(stopRight).Left &&
                    Bounds(stopRight).Top - Bounds(stopLeft).Bottom >= 4);
                // every running job has Pause next to Stop, as the card does; the names start in one column
                var pauseLeft = Find<ToggleButton>(leftRow, t => true);
                var pauseRight = Find<ToggleButton>(rightRow, t => true);
                var nameLeft = ActionButton(leftRow, NavDupes.Content.ToString());
                var nameRight = ActionButton(rightRow, NavAbout.Content.ToString());
                Rect pauseLeftAt = Bounds(pauseLeft);
                Check("Every running job in the list of tasks has Pause beside Stop, in one column, and the names start in one",
                    pauseLeft != null && pauseRight != null && pauseLeft.IsVisible && pauseRight.IsVisible &&
                    pauseLeftAt.Left == Bounds(pauseRight).Left && pauseLeftAt.Right < Bounds(stopLeft).Left &&
                    Math.Abs(Bounds(nameLeft).Left - Bounds(nameRight).Left) < 0.5);
                Check("A job that cannot pause shows its Pause greyed, saying why",
                    !pauseRight.IsEnabled && Equals(pauseRight.ToolTip, cannot) && ToolTipService.GetShowOnDisabled(pauseRight));
                ContentControl PausedBadgeOf(DependencyObject row) => Find<ContentControl>(row, c => c.Style == V.StyleOf("PausedBadge"));
                Rect stopLeftAt = Bounds(stopLeft), nameLeftAt = Bounds(nameLeft);
                pauseLeft.IsChecked = true;
                UpdateLayout();
                Check("Pausing a footer job holds it, says Paused by its name and on its card, and moves nothing",
                    leftPause.Paused && PausedBadgeOf(leftRow).IsVisible && left.BusyPausedBadge.Visibility == Visibility.Visible &&
                    Equals(pauseLeft.Content, "Resume " + NavDupes.Content) && Equals(left.BusyPause.Content, "Resume") &&
                    Bounds(stopLeft) == stopLeftAt && Bounds(nameLeft) == nameLeftAt && Bounds(pauseLeft).Left == pauseLeftAt.Left);
                bool NavMark(string name) => (NavDupes.Template.FindName(name, NavDupes) as FrameworkElement)?.IsVisible == true;
                Check("A paused-only section keeps its count and shows a pause mark without a spinner",
                    Badge(NavDupes, "1 paused") && NavMark("PauseMark") && !NavMark("WorkRing") &&
                    ActivityTotal.Text == "2 running, 1 paused");
                var secondPause = new WorkPause();
                var secondRow = StartActivity("dupes", "Checking another folder", () => { }, secondPause);
                SetWorkMode(1);
                using var ahead = ScheduleWork("about", "Ahead");
                var queuedDupe = ScheduleWork("dupes", "Queued");
                Check("Several tasks in a section keep independent states, including a queued task",
                    Badge(NavDupes, "1 running, 1 paused, 1 queued") && NavMark("PauseMark") && NavMark("WorkRing") &&
                    Loading.GetPending(NavDupes) == 3 && ActivityTotal.Text == "3 running, 1 paused, 1 queued");
                await Capture(Path.Combine(scratch, "mixed-section.png"));
                secondPause.Set(true);
                Check("The spinner disappears when the last running task in a section pauses",
                    Badge(NavDupes, "2 paused, 1 queued") && NavMark("PauseMark") && !NavMark("WorkRing"));
                RemoveActivity(secondRow);
                queuedDupe.Dispose();
                ahead.Dispose();
                SetWorkMode(0);
                await Capture(Path.Combine(scratch, "footer-paused.png"));
                // The extra queued task grew the panel. Close it before visiting the card so it reopens at its original height.
                Click(ActivityButton);
                await Task.Delay(Settings.Current.GlideTime + 80);
                ShowView("dupes");
                await Capture(Path.Combine(scratch, "card-paused.png"));
                ShowView("settings");
                UpdateLayout();
                left.BusyPause.IsChecked = false;
                UpdateLayout();
                Check("Resume on the card carries the job on and clears its row",
                    !leftPause.Paused && !PausedBadgeOf(leftRow).IsVisible && pauseLeft.IsChecked == false);
                Click(ActivityButton);
                await Task.Delay(Settings.Current.GlideTime + 80);
                UpdateLayout();
                Check("The scan controls are visible after returning from Duplicates", PauseScan.IsVisible && StopScan.IsVisible);
                await Capture(Path.Combine(scratch, "running-tasks.png"));
                string title = ScanTitle.Text;
                foreach (var (paused, said) in new[] { (true, "C:"), (false, new string('x', 300)), (true, title) })
                {
                    PauseScan.IsChecked = paused;
                    UpdateScanProgress();
                    ScanTitle.Text = said;   // pausing and resuming both replace the title
                    UpdateLayout();
                    string action = paused ? "Resume the check" : "Pause the check";
                    Check($"The check offers {action} with a {said.Length}-character title",
                        progress.Pause.Paused == paused && Equals(PauseScan.Content, action) && LiveNotice.Text.StartsWith("Paused.") == paused &&
                        ScanPausedBadge.IsVisible == paused && ScanPausedMark.IsVisible == paused && ScanSpinner.IsVisible != paused);
                    Check($"Pause and Stop stay in place with a {said.Length}-character title",
                        PauseScan.IsVisible && StopScan.IsVisible && Bounds(PauseScan) == pauseAt && Bounds(StopScan) == stopAt);
                }
                await Capture(Path.Combine(scratch, "running-tasks-paused.png"));
                // the question comes up in a window of its own: pictured, then answered
                bool AskedToLeave(string answer, string file = "leaving.png")
                {
                    var look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    look.Tick += (s, e) =>
                    {
                        var question = OwnedWindows.Cast<Window>().FirstOrDefault(window => Find<Button>(window, button => Equals(button.Content, answer)) != null);
                        if (question == null) return;
                        look.Stop();
                        // the taskbar can ask once more to close: still one question, and the window stays
                        int open = OwnedWindows.Count;
                        Close();
                        askedOnce &= StaysForTasks() && OwnedWindows.Count == open && IsVisible;
                        var face = (FrameworkElement)question.Content;
                        var picture = new RenderTargetBitmap((int)face.ActualWidth, (int)face.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        picture.Render(face);
                        Save(picture, Path.Combine(scratch, file));
                        Click(Find<Button>(question, button => Equals(button.Content, answer)));
                    };
                    look.Start();
                    return StaysForTasks();
                }
                Settings.Current.TrayHintShown = true;   // no notification on the tester's screen
                Check("Closing the window with tasks at work asks about them, and Cancel leaves everything as it is",
                    AskedToLeave("Cancel") && IsVisible && !BackgroundTasks.KeepsRunning && a == 0 && b == 0);
                // By the window's own cross: the question stands beside the window, not in the middle of its closing, where nobody
                // else could close it (Show refuses then, as Windows signing out and Setup were refused).
                bool closing = false, asked = false;
                var beside = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                beside.Tick += (s, e) =>
                {
                    var cancel = OwnedWindows.Cast<Window>().Select(window => Find<Button>(window, button => Equals(button.Content, "Cancel"))).FirstOrDefault(button => button != null);
                    if (cancel == null) return;
                    beside.Stop();
                    asked = true;
                    try { Show(); }
                    catch (InvalidOperationException) { closing = true; }
                    Click(cancel);
                };
                _asksOnClose = true;
                beside.Start();
                Close();
                for (int i = 0; i < 100 && !asked; i++) await Task.Delay(50);
                await Task.Delay(100);
                beside.Stop();
                _asksOnClose = false;
                Check("The question on closing leaves the window free to be closed by Windows or Setup", asked && !closing && IsVisible && !_asksToLeave && a == 0 && b == 0);
                bool kept = AskedToLeave("Keep in tray") && !IsVisible && BackgroundTasks.KeepsRunning && a == 0 && b == 0;
                await ShowFromTray();
                Check("Closing again while the question is open brings no second one", askedOnce);
                Check("Kept in the tray the window goes and its tasks stay, for this once", kept && IsVisible && !BackgroundTasks.KeepsRunning &&
                    ToolActivities.Children.OfType<ToolActivity>().Count() == 2);
                PauseScan.IsChecked = false;
                Check("Resume carries the check on", !progress.Pause.Paused && Equals(PauseScan.Content, "Pause the check") &&
                    !ScanPausedBadge.IsVisible && !LiveNotice.Text.StartsWith("Paused"));
                EndCheckFooter(progress);
                Click(stopRight);
                left.Dispose();
                ShowView("about");
                Check("Stop and completion in different panes leave the other card intact", a == 0 && b == 1 &&
                    BusyOverlay.Content == right && right.Stopping && right.BusyDetail.Text == "5 of 10 files");
                right.Dispose();
                Check("Returning to idle restores pane input", ViewHost.IsEnabled && BusyOverlay.Visibility == Visibility.Collapsed);
                ShowToolActivity(GetView("home"), "home", "Checking", operation: "saved-check");
                bool reading = ToolActivities.Children.Count == 1 && !StaysForTasks();
                ShowToolActivity(GetView("home"), "home", null, operation: "saved-check");
                Check("Closing asks nothing while a page is only being filled", reading && ToolActivities.Children.Count == 0);
                string organize = Directory.CreateDirectory(Path.Combine(scratch, "organize")).FullName;
                string original = Path.Combine(organize, "notes.txt");
                File.WriteAllText(original, "sample file");
                ShowView("explore");
                using var writer = ScheduleWork("rename", "Renaming", resource: WorkResource.FileChanges);
                SortFolder(organize);
                var sorting = GetView<CopyView>("copy");
                for (int i = 0; i < 150 && !sorting.Go.IsEnabled; i++) await Task.Delay(30);
                bool ready = _current == "copy" && sorting.Go.IsEnabled && sorting.Listed.Single().Path == original && sorting.InPlace.IsChecked == true;
                Click(sorting.Go);
                await Task.Delay(100);
                Check("A queued move waits its turn and leaves the original file in place",
                    ready && _slots.Any(s => s.Resource == WorkResource.FileChanges && s.Waiting) && File.Exists(original));
                ShowView("settings");
                writer.Dispose();
                string waits = string.Format(Words.Get("{0} waits for your answer"), Words.Get("Copy / Move"));
                for (int i = 0; i < 150 && ToastSaid != waits; i++) await Task.Delay(30);
                Window Question() => OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible && w.Title == "Review move");
                Check("A question about files does not open over another page, which says that it waits",
                    ToastSaid == waits && _toastAct != null && Question() == null && File.Exists(original));
                // (the question holds whoever opens it: it is answered from beside it)
                Button move = null;
                var answer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(30) };
                answer.Tick += (s, e) =>
                {
                    if (Question() is not Window review) return;
                    answer.Stop();
                    review.UpdateLayout();
                    move = Find<Button>(review, b => b.Content as string == "Move 1 file");
                    if (move != null) Click(move);
                    else review.Close();
                };
                answer.Start();
                _toastAct?.Invoke();
                for (int i = 0; i < 150 && move == null; i++) await Task.Delay(30);
                answer.Stop();
                ShowView("settings");
                for (int i = 0; i < 150 && _slots.Any(s => s.Resource == WorkResource.FileChanges); i++) await Task.Delay(30);
                Check("The move completes in its chosen folder while browsing another pane",
                    move != null && _current == "settings" && !File.Exists(original) && Directory.EnumerateFiles(organize, "notes.txt", SearchOption.AllDirectories)
                        .Any(file => File.ReadAllText(file) == "sample file"));
            }
            finally { held.TrySetResult(true); dupes.WaitForTest = null; SetWorkMode(previousMode); }
            return ok;
        }
    }
}
#endif
