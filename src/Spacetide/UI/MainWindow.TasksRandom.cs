#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--reopen-test with --tasks-at-random &lt;own folder&gt; --scan-also "C:\\One|D:\\Two": what a hasty person clicks, in any
        /// order: scans, stops, pauses, copies, searches, pages, the tray.  In the end nothing may be left at work, waiting or on
        /// show, and no place read twice at once.  --seed n (1), --clicks n (300), --no-copies.</summary>
        async Task<string> TasksAtRandom(string folder, string[] scans)
        {
            int seed = int.TryParse(Arg("--seed"), out int s0) ? s0 : 1, clicks = int.TryParse(Arg("--clicks"), out int c0) ? c0 : 300;
            var random = new Random(seed);
            string source = Path.Combine(folder, "to copy"), twice = Path.Combine(folder, "twice"), names = Path.Combine(folder, "names"), target = Path.Combine(folder, "random " + seed);
            await Task.Run(() => MakeTaskFiles(source, twice, names, Arg("--no-copies") == null));
            if (Directory.Exists(target)) await Task.Run(() => Directory.Delete(target, true));
            string log = Path.Combine(folder, $"random {seed}.txt");
            var said = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Say(string what) { said.Add($"{clock.ElapsedMilliseconds,7} {what}"); File.AppendAllText(log, said[said.Count - 1] + Environment.NewLine); }
            File.Delete(log);
            Settings.Current.TrayHintShown = true;
            var boxes = new List<string>();
            // a question or message is answered as Esc does
            var answers = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
            answers.Tick += (s, e) =>
            {
                foreach (var box in Application.Current.Windows.Cast<Window>().Where(w => w != this && w.IsVisible)   // (over a hidden window they stand alone)
                    .ToArray())
                {
                    string text = box.Title + ": " + string.Join(" | ", Descendants<TextBlock>(box).Select(t => t.Text).Where(t => t.Length > 0).Take(4));
                    boxes.Add(text);
                    Say("  box: " + text);
                    box.Close();
                }
            };
            answers.Start();
            void Click(ButtonBase button) { if (button.IsEnabled) button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
            T One<T>(IEnumerable<T> all) where T : class { var list = all.ToArray(); return list.Length == 0 ? null : list[random.Next(list.Length)]; }
            string[] pages = { "home", "explore", "files", "types", "dupes", "copy", "commander", "rename", "delete", "settings", "changes" };
            int copies = 0;
            var running = new List<Task>();
            async Task Copy()
            {
                var page = new CopyView(this);
                page.To.Text = Path.Combine(target, (++copies).ToString());
                await page.AddPaths(new[] { random.Next(4) == 0 ? Path.Combine(source, "large", "film " + random.Next(6) + ".bin") : Path.Combine(source, "folder " + random.Next(40)) });
                for (int i = 0; i < 100 && !page.Go.IsEnabled; i++) await Task.Delay(10);
                GetView("copy");   // (what another transfer ends beside; the tray may have let go of it)
                Click(page.Go);
            }
            var kinds = new (string Name, int Often, Action Do)[]
            {
                ("scan from Overview", 12, () => { string path = One(scans); Say("  " + path); running.Add(StartRequestedScan(path, ScanMethod.Enumerate)); }),
                ("open in Explore", 14, () => { string path = One(scans); Say("  " + path); running.Add(OpenLocations("explore", ScanSet.Canonical(path))); }),
                ("open in Largest files", 4, () => { string path = One(scans); Say("  " + path); running.Add(OpenLocations("files", ScanSet.Canonical(path))); }),
                ("scan several", 5, () => running.Add(OpenLocations("explore", ScanSet.Canonical(scans.OrderBy(_ => random.Next()).Take(2))))),
                ("F5", 6, () => Rescan()),
                ("full scan", 4, () => Rescan(true)),
                ("stop the scan in view", 8, () => { if (StopScan.IsVisible || !IsVisible) Click(StopScan); }),
                ("pause the scan in view", 5, () => { if (_scanPage != null) PauseScan.IsChecked = !(PauseScan.IsChecked == true); }),
                ("stop a task", 8, () => One(ToolActivities.Children.OfType<ToolActivity>())?.RequestStop()),
                ("pause a task", 6, () => { var row = One(ToolActivities.Children.OfType<ToolActivity>().Where(r => r.PauseToggle.IsEnabled && r.PauseToggle.IsVisible)); if (row != null) row.PauseToggle.IsChecked = !(row.PauseToggle.IsChecked == true); }),
                ("copy", 10, () => running.Add(Copy())),
                ("duplicates", 5, () => { var page = GetView<DuplicatesView>("dupes"); if (page.FindBtn.IsEnabled) { page.SetLocations(twice); running.Add(page.RunSearchForTest()); } }),
                ("list for Rename", 3, () => GetView<RenameView>("rename").AddPaths(new[] { names })),
                ("a page", 14, () => { string page = One(pages); Say("  " + page); ShowView(page); }),
                ("tasks", 4, () => Click(ActivityButton)),
                ("one at a time", 4, () => SetWorkMode((_atOnce + 1) % 4)),
                ("a waiting task: remove", 4, () => One(_slots.Where(slot => slot.Waiting))?.Remove()),
                ("a waiting task: start", 4, () => One(_slots.Where(slot => slot.Waiting))?.Start()),
                ("a waiting task: show", 3, () => One(_slots.Where(slot => slot.Waiting))?.Open()),
                ("the notice's button", 4, () => { if (ToastHost.Visibility == Visibility.Visible && _toastAct != null) ToastAction_Click(this, null); }),
                ("to the tray and back", 4, () => { Settings.Current.TrayMode = true; HideToTray(); running.Add(Back()); }),
                ("type in the search", 6, () => GetView<ExploreView>("explore").Find.Text = random.Next(3) == 0 ? "" : "win" + random.Next(9)),
            };
            if (Arg("--no-copies") != null) kinds = kinds.Where(kind => kind.Name != "copy").ToArray();
            async Task Back() { await Task.Delay(random.Next(4) * 150); await ShowFromTray(); Settings.Current.TrayMode = false; }
            int sum = kinds.Sum(kind => kind.Often), threw = 0;
            for (int click = 0; click < clicks; click++)
            {
                int at = random.Next(sum);
                var kind = kinds.First(one => (at -= one.Often) < 0);
                Say(kind.Name);
                try { kind.Do(); }
                catch (Exception ex) { threw++; Say("  THREW " + ex); }
                int wait = random.Next(10);
                if (wait < 3) await Dispatcher.Yield(DispatcherPriority.Input);
                else await Task.Delay(wait < 8 ? random.Next(60) : random.Next(600));
            }
            Say("end");
            if (!IsVisible) await ShowFromTray();
            SetWorkMode(0);
            bool Quiet() => _slots.Count == 0 && _cards.Count == 0 && _scansBehind.Count == 0 && ToolActivities.Children.Count == 0 && !IsBusy && _scanCts == null && _quietCts == null && _scanPage == null &&
                _foregroundFinished == null && _shownScan == null && _progress == null && running.All(task => task.IsCompleted);
            for (int i = 0; i < 600 && !Quiet(); i++)
            {
                if (PauseScan.IsChecked == true) PauseScan.IsChecked = false;
                foreach (var row in ToolActivities.Children.OfType<ToolActivity>()) row.Release();
                await Task.Delay(100);
            }
            await Task.Delay(1500);
            var wrong = new List<string>();
            void Must(bool ok, string what) { if (!ok) wrong.Add(what); }
            Must(Quiet(), $"left: {_slots.Count} slots ({string.Join(", ", _slots.Select(slot => slot.Title + (slot.Waiting ? " waits" : "")))}), {_cards.Count} cards ({string.Join(", ", _cards.Select(card => card.BusyText.Text))}), " +
                $"{_scansBehind.Count} scans behind, {ToolActivities.Children.Count} rows ({string.Join(", ", ToolActivities.Children.OfType<ToolActivity>().Select(row => row.Title))}), busy {IsBusy}, scan {_scanCts != null}, check {_quietCts != null}, " +
                $"page {_scanPage}, finished {_foregroundFinished == null}, shown {_shownScan == null}, progress {_progress == null}, {running.Count(task => !task.IsCompleted)} not ended");
            foreach (var task in running.Where(task => task.IsFaulted)) Must(false, "threw: " + task.Exception.InnerException);
            Must(ScanFooter.Visibility != Visibility.Visible, "the scan's row stays");
            Must(AppState.I.Tree?.LiveSession == null, "an unfinished scan stays on show: " + AppState.I.Tree?.Target);
            Must(AppState.I.Trees.All(pair => pair.Value.LiveSession == null), "unfinished scans kept: " + string.Join(", ", AppState.I.Trees.Where(pair => pair.Value.LiveSession != null).Select(pair => pair.Key)));
            Must(!_transfers.Any(page => page.Transferring), "a copy that does not end");
            var unheard = RunningScan.StartedForTests.Where(run => !run.Scan.IsCompleted).Select(run => run.Progress.Live.Target).ToArray();
            Must(unheard.Length == 0, "scans that go on and nobody hears of: " + string.Join(", ", unheard));
            Must(!Directory.Exists(target) || !Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories).Any(file => !file.EndsWith(".dat") && !file.EndsWith(".bin")), "unfinished files");
            Must(ReadTwiceForTest.Count == 0, "read twice at once: " + string.Join(", ", ReadTwiceForTest.Distinct()));
            Must(threw == 0, threw + " clicks threw");
            answers.Stop();
            if (Directory.Exists(target)) await Task.Run(() => Directory.Delete(target, true));
            return $"at random, seed {seed}: {clicks} clicks in {clock.Elapsed.TotalSeconds:N0} s, {copies} copies, {running.Count} tasks; boxes: {(boxes.Count == 0 ? "none" : string.Join("; ", boxes.Distinct()))}" + Environment.NewLine +
                (wrong.Count == 0 ? "NOTHING LEFT" : "WRONG" + Environment.NewLine + string.Join(Environment.NewLine, wrong)) + Environment.NewLine;
        }
    }
}
#endif
