#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    public partial class ExploreView
    {
        internal void FillWindow() => SetRoom(ChartRoom.Window);
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Whatever loads shows the same bar at the same place at the top of the page, on every page, and the status line names it with
        /// how far it is; and the list of tasks leaves the page's buttons free and closes with the page.  Writes <c>&lt;output&gt;.loading.txt</c>, which ends
        /// with LOADING PASSED, and pictures.
        /// </summary>
        async Task<bool> CheckLoading(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            Task Idle() => Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            Rect Within(FrameworkElement part) => part.TransformToAncestor(RootGrid).TransformBounds(new Rect(part.RenderSize));
            ProgressBar[] Bars() => new[] { PageLoadingBar, WorkBar }.Where(bar => bar.IsVisible).ToArray();
            string Below() => TaskPeek.IsVisible ? PeekOpen.Content as string : PageActivity.IsVisible ? PageActivity.Text : "";
            bool Once() => !(PageActivity.IsVisible && TaskPeek.IsVisible && Below().StartsWith(PageActivity.Text, StringComparison.Ordinal));

            bool ReceivesClick(ButtonBase button)
            {
                var at = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), RootGrid);
                return button.IsVisible && button.IsEnabled && RootGrid.InputHitTest(at) is DependencyObject hit && (hit == button || button.IsAncestorOf(hit));
            }

            async Task Settled(string page)
            {
                ShowView(page);
                for (int i = 0; i < 200 && (Bars().Length > 0 || ToolActivities.Children.Count > 0); i++) await Task.Delay(50);
                await Idle();
            }

            var tree = AppState.I.Tree;
            var place = Rect.Empty;
            foreach (string page in EveryPage.Where(key => key is not "search"))
            {
                await Settled(page);
                Check(Bars().Length == 0 && Below() == "", $"{page}: no bar while nothing loads ({Below()})");
                var progress = new ScanProgress { BytesToRead = 100, BytesRead = 35 };
                BeginCheckFooter(tree, progress, () => { });
                await Idle();
                var bars = Bars();
                if (place.IsEmpty && bars.Length == 1) place = Within(bars[0]);
                Check(bars.Length == 1 && Within(bars[0]) == place && place.Height == 3 && bars[0].IsIndeterminate, $"{page}: a refresh shows the bar at the top ({bars.Length}, {(bars.Length > 0 ? Within(bars[0]) : Rect.Empty)})");
                Check(Below().StartsWith(ScanTitle.Text, StringComparison.Ordinal) && Below().Contains("35") && Once() && PeekMeter.IsVisible && PeekMeter.ActualHeight == 3, $"{page}: the status line names it with how far it is ({Below()})");
                if (page is "explore" or "clean") await Capture($"{output}.{page}-refresh.png");
                PauseScan.IsChecked = true;
                await Idle();
                Check(Bars().Length == 0, $"{page}: none while it is paused");
                if (page == "explore")
                {
                    SwitchToInstant.Visibility = Visibility.Visible;
                    StatusCommands.Width = 600;
                    ShowPeek();
                    await Idle();
                    Check(PeekPaused.IsVisible && ReceivesClick(PeekOpen) && ReceivesClick(PeekFast) && ReceivesClick(PeekPause) &&
                        ReceivesClick(PeekStop) && ReceivesClick(ActivityButton), "The Fast scan offer leaves room for the paused scan and all its controls");
                    StatusCommands.ClearValue(WidthProperty);
                    SwitchToInstant.Visibility = Visibility.Collapsed;
                }
                PauseScan.IsChecked = false;
                await Idle();
                Check(Bars().Length == 1, $"{page}: again once it goes on");
                EndCheckFooter(progress);
                await Idle();
                Check(Bars().Length == 0 && Below() == "", $"{page}: none once it is done ({Below()})");
                using (Loading.Begin((DependencyObject)ViewHost.Content, "Reading a list"))
                {
                    await Idle();
                    Check(Bars().Length == 1 && Within(Bars()[0]) == place && Below() == "Reading a list", $"{page}: what the page itself reads shows the same bar ({Below()})");
                    double text = Within(PageActivity).Bottom;
                    await Task.Delay(400);   // (it has a row among the tasks by now)
                    await Idle();
                    Check(Bars().Length == 1 && Within(Bars()[0]) == place && Below() == "Reading a list" && Once(), $"{page}: and is named once, also when it takes longer ({Below()})");
                    double now = TaskPeek.IsVisible && Find<TextBlock>(PeekOpen, t => t.IsVisible) is TextBlock said ? Within(said).Bottom : text;
                    Check(Math.Abs(now - text) < 0.6, FormattableString.Invariant($"{page}: its words stay on their line ({text:0.##}, {now:0.##})"));
                }
                await Idle();
            }

            // a task of one page: its bar is there, its words are everywhere
            await Settled("dupes");
            var row = StartActivity("dupes", "Comparing 12 of 40 files", () => { });
            row.Update("Comparing 12 of 40 files", () => { }, false, 0.3);
            await Idle();
            Check(Bars().Length == 1 && Within(Bars()[0]) == place && Below().StartsWith("Comparing 12 of 40 files", StringComparison.Ordinal) && Below().Contains("30"), $"A task shows the bar on its own page and is named below ({Below()})");
            ShowView("rename");
            await Idle();
            Check(Bars().Length == 0 && Below().StartsWith((string)NavDupes.Content, StringComparison.Ordinal), $"On another page the status line alone tells of it ({Below()})");
            RemoveActivity(row);

            // the chart on the whole window has neither the row with the path nor the status line
            await Settled("explore");
            var explore = GetView<ExploreView>("explore");
            var refresh = new ScanProgress { BytesToRead = 100, BytesRead = 35 };
            explore.FillWindow();
            BeginCheckFooter(tree, refresh, () => { });
            await Idle();
            Check(Bars().Length == 1 && Within(Bars()[0]) is Rect top && top.Height == 3 && Math.Abs(top.Top - Within(PageRoom).Top) < 1 && top.Width > ActualWidth * 0.9, $"With the chart on the whole window the bar is at its top ({(Bars().Length > 0 ? Within(Bars()[0]) : Rect.Empty)})");
            await Capture(output + ".chart.png");
            explore.LeaveFull();
            await Idle();
            Check(Bars().Length == 1 && Within(Bars()[0]) == place, "and back in its place with the page");

            // the list of tasks lies over the page, above its buttons, and is left with the page
            bool docked = Settings.Current.KeepTasksOpen;
            Settings.Current.KeepTasksOpen = false;
            _tasksOpen = false;
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            void Press(UIElement on) => on.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
            async Task Glided() { await Task.Delay(Settings.Current.GlideTime + 120); await Idle(); }
            Click(ActivityButton);
            await Glided();
            double high = Within(PageRoom).Height;
            Check(TasksPane.IsVisible && Bars().Length == 1, "Tasks opens the list, and the bar stays");
            Check(TasksHead.Background == FindResource("PathBg") && TasksPane.Background == FindResource("CardBg"), "Its head has the blue of the action log's, the list the ground it had");
            await Capture(output + ".tasks.png");
            Press(explore);
            await Glided();
            Check(TasksPane.IsVisible && _tasksOpen, "A click on the page behind it leaves the list open");
            foreach (string page in new[] { "rename", "copy", "commander", "delete", "files", "clean", "dupes", "recover", "drives", "explore" })
            {
                ShowView(page);
                await Glided();
                Check(!TasksPane.IsVisible && !_tasksOpen, page + ": another page closes it");
                Click(ActivityButton);
                await Glided();
                // (Duplicates and Recover have the strip only once something is found)
                var strips = Descendants<Border>(HostInUse).Where(b => b.IsVisible && b.Style == FindResource("PageStrip")).ToArray();
                Check(TasksPane.IsVisible && (strips.Length > 0 || page is "dupes" or "recover") && strips.All(s => !Within(s).IntersectsWith(Rect.Inflate(Within(TasksPane), 0, -1))),
                    page + ": the list ends above the buttons at the bottom of the page");
                await Capture(output + ".tasks-" + page + ".png");
            }
            ShowView("log");
            await Glided();
            Check(!TasksPane.IsVisible && !_tasksOpen, "The action log over the page closes it too");
            ShowView("explore");
            await Glided();
            Click(ActivityButton);
            await Glided();
            KeepTasks.IsChecked = true;
            KeepTasks.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Glided();
            Check(Equals(KeepTasks.Content, Words.Get("Dock at bottom")) && TasksPane.IsVisible && Within(PageRoom).Bottom <= Within(TasksPane).Top + 1 && Within(PageRoom).Height < high - 40, "Dock at bottom gives it a row of its own under the page");
            ShowView("rename");
            await Glided();
            Check(TasksPane.IsVisible && _tasksOpen, "There it stays on every page");
            ShowView("explore");
            await Glided();
            await Capture(output + ".tasks-docked.png");
            KeepTasks.IsChecked = false;
            KeepTasks.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Glided();
            Check(TasksPane.IsVisible && Math.Abs(Within(PageRoom).Height - high) < 1, "without it the list lies over the page again, still open");
            Click(ActivityButton);
            await Glided();
            Check(!TasksPane.IsVisible && !_tasksOpen, "Tasks closes it");
            Settings.Current.KeepTasksOpen = docked;
            EndCheckFooter(refresh);
            await Idle();
            Check(Bars().Length == 0 && Below() == "", "Nothing is left once all is done");

            // The paused badge and three translated counts can together take the room of the controls.
            var finish = SampleTasks("2+50");
            CloseTasks();
            await Glided();
            var counts = (OneLine)ActivityTotal.Parent;
            StatusCommands.Width = 370;   // (Logs is one button beside the tasks)
            await Idle();
            Check(PeekPaused.IsVisible && PeekOpen.ActualWidth > 40 && ReceivesClick(PeekOpen) && ReceivesClick(PeekPause) &&
                ReceivesClick(PeekStop) && ReceivesClick(ActivityButton), "A narrow footer keeps the paused task, Resume, Stop and Tasks clickable");
            Check(counts.LeavesOut(ActivityTotal) && !counts.LeavesOut(ActivityCount) && ActivityCount.Text == "52" &&
                ActivityButton.ToolTip.ToString().Contains(ActivityTotal.Text), "The total fits and the full counts are still in the tip");
            StatusCommands.ClearValue(WidthProperty);
            await Idle();
            Check(!counts.LeavesOut(ActivityTotal) && counts.LeavesOut(ActivityCount), "All three counts return with the room for them");
            finish();
            Settings.Current.KeepTasksOpen = docked;

            return FinishCheck(output + ".loading.txt", report, "LOADING", report.All(line => line.StartsWith("PASS", StringComparison.Ordinal)));
        }
    }
}
#endif
