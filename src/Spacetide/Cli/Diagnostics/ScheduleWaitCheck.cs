using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// --schedule-test: scheduled scans beside everything else.  Folders of one scratch folder stand for disks of their own.
        /// Those on different disks run at once; one whose disk is in use waits for that alone and starts by itself soon after;
        /// all of it with the window open, minimized and closed to the notification area.
        /// </summary>
        async Task<string> ScheduleTest(string report)
        {
            var sb = new StringBuilder();
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
                File.WriteAllText(report, sb.ToString());   // (how far it came, whatever happens then)
            }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            async Task<bool> Until(Func<bool> holds, int seconds = 10)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!holds() && clock.Elapsed.TotalSeconds < seconds) await Task.Delay(15);
                return holds();
            }

            string scratch = AppData.Sub("schedule-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string At(string place) => ScanSet.Canonical(Path.Combine(scratch, place));
            string a = At(@"one\a"), b = At(@"one\b"), c = At(@"two\c"), d = At(@"three\d"), e = At(@"four\e"), f = At(@"five\f"), group = ScanSet.Canonical(new[] { a, c });
            string driveIs = "elsewhere";   // the disk that the scratch folder's real drive stands for
            string Disk(string path) => path.StartsWith(scratch + "\\", StringComparison.OrdinalIgnoreCase) ? path.Substring(scratch.Length + 1).Split('\\')[0] : driveIs;
            string Name(string target) => ScanSet.IsSet(target) ? "a+c" : Path.GetFileName(target);
            string Names(IEnumerable<string> targets) => string.Join("", targets.Select(Name).OrderBy(name => name));
            int files = 0;
            void Add(string place) => File.WriteAllBytes(Path.Combine(place, "file " + ++files + ".bin"), new byte[1000 + files]);

            // what ran side by side at any moment, and the sign on the icon, seen from outside
            var together = new HashSet<string>();
            bool clash = false, signed = false;
            void Look()
            {
                var running = BackgroundTasks.RunningForTest;
                together.Add(Names(running));
                clash |= running.GroupBy(Disk).Any(disk => disk.Count() > 1);
                signed |= BackgroundTasks.SignedForTest;
            }
            void Forget() { together.Clear(); clash = signed = false; }

            Settings.Disabled = false;   // (in the data folder of this test: the clock that starts the scans is among what it switches on)
            var settings = Settings.Current;
            async Task Schedule(params string[] targets)
            {
                settings.ScheduleVolumes.Clear();
                settings.SchedulePlaces = Array.Empty<SchedulePlace>();
                foreach (string target in targets) await Settings.PutOnSchedule(target);
            }
            // each was scanned the day before, and has a new file since
            async Task MakeDue(params string[] targets)
            {
                if (_saving != null) await _saving;
                foreach (string target in targets)
                {
                    if (!ScanSet.IsSet(target)) Add(target);
                    await MakeScanOld(ScanCache.Find(target));
                }
            }
            string Due() => Names(BackgroundTasks.DueNow(DateTime.Now).Select(info => info.Target));
            async Task<bool> Finds(string target)   // its saved scan has every file that is there now
            {
                if (_saving != null) await _saving;
                return await Task.Run(() => ScanCache.LoadComplete(target, SizeMetric.OnDisk, 30) is { } tree && Directory.GetFiles(target).All(file => tree.FindByPath(file) >= 0));
            }
            async Task<BackgroundTasks.Planned> Plan(string target) => (await BackgroundTasks.Plan()).Find(one => BackgroundTasks.SameTarget(one.Target, target));
            async Task<string> Said(string target) => (await Plan(target))?.Said;
            string working = Words.Get("Scanning now"), waiting = Words.Get("Next scan is waiting"), next = string.Format(Words.Get("Next scan: {0}"), "").Trim();
            async Task<RunningScan> Asked(string path)   // a scan that somebody started, held at its beginning
            {
                var run = new RunningScan(settings.ScanOptionsFor(path, ScanMethod.Enumerate), CreateLiveScan(path));
                run.Progress.Pause.Set(true);
                run.Behind = ScanBehind(run, "home");
                await Until(() => run.Scan != null);
                return run;
            }
            async Task Finish(RunningScan run)
            {
                run.Progress.Pause.Set(false);
                await run.Behind;
            }

            var watch = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(5) };
            watch.Tick += (s, args) => Look();
            BackgroundTasks.PlanChanged += Look;
            try
            {
                foreach (string place in new[] { a, b, c, d, e, f })
                {
                    Directory.CreateDirectory(place);
                    for (int i = 0; i < 3; i++) Add(place);
                }
                await Task.Run(() =>
                {
                    foreach (string target in new[] { a, b, c, d, e, f, group })
                        ScanCache.Save(ScanEngine.Scan(new ScanOptions { Path = target, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None));
                });
                BackgroundTasks.DisksForTest = path => new[] { Disk(path) };
                settings.ScheduleSelected = true;
                settings.ScanSign = true;
                settings.Schedule = ScanSchedule.Parse("every 1");
                BackgroundTasks.Apply();
                watch.Start();
                await Idle();

                // several at once, on disks of their own
                await Schedule(a, b, c, d, e);
                await MakeDue(a, b, c, d, e);
                Check(Due() == "abcde", "five places scanned the day before are due (" + Due() + ")");
                BackgroundTasks.HoldChecksForTest = true;
                Forget();
                var round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 3);
                await Task.Delay(300);
                string running = Names(BackgroundTasks.RunningForTest);
                Check(running == "acd", "three on different disks are scanned at once, no more, and none beside another on its disk (" + running + ")");
                string plan = string.Join(", ", new[] { await Said(a), await Said(b), await Said(c) });
                Check(await Said(a) == working && await Said(c) == working && (await Plan(b)).Works == false, "Disk changes says so: " + plan);
                Check(signed && BackgroundTasks.SignedForTest, "the icon shows its dot");
                BackgroundTasks.LetGoForTest();
                await round;
                Check(!clash && Due() == "" && await Finds(a) && await Finds(b) && await Finds(c) && await Finds(d) && await Finds(e),
                    "then the others have their turn, two on one disk one after the other (" + string.Join(" ", together.Where(names => names != "")) + "), and every scan has the new file");
                Check(BackgroundTasks.SignedForTest && await Until(() => !BackgroundTasks.SignedForTest, 4), "the dot stays for a moment and goes");
                Check((await Said(a)).StartsWith(next) && (await Plan(a)).Due > DateTime.Now.AddMinutes(50), "the next one is an hour later: " + await Said(a));

                // beside a scan that somebody started
                await Schedule(a, c);
                await MakeDue(a, c);
                var asked = await Asked(d);
                await BackgroundTasks.CheckDueForTest();
                Check(Due() == "" && !asked.Scan.IsCompleted && await Finds(a) && await Finds(c), "a scan of another disk holds none of them up");
                await Finish(asked);

                await MakeDue(a, c);
                asked = await Asked(b);
                Forget();
                await BackgroundTasks.CheckDueForTest();
                Check(Due() == "a" && !together.Any(names => names.Contains("a")) && await Finds(c), "one of another folder on the same disk does: that place waits, the other is scanned");
                var waits = await Plan(a);
                Check(waits.Said == waiting && waits.Why != null && waits.Why.Contains(Words.Label(b)), "Disk changes says that it waits, and for what: " + waits.Said + " (" + waits.Why + ")");
                await Finish(asked);
                var since = System.Diagnostics.Stopwatch.StartNew();
                Check(await Until(() => Due() == "") && await Finds(a), $"the disk free again, it starts by itself ({since.Elapsed.TotalSeconds:0.0} s later)");
                await Until(() => BackgroundTasks.RunningForTest.Length == 0);
                Check((await Said(a)).StartsWith(next), "... and waits no more: " + await Said(a));

                // somebody starts one while two are at work
                await MakeDue(a, c);
                BackgroundTasks.HoldChecksForTest = true;
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 2);
                asked = await Asked(a);
                bool gave = await Until(() => Names(BackgroundTasks.RunningForTest) == "c");
                Check(gave && await Until(() => asked.Scan != null), "a scan somebody starts goes first: the scheduled one of that place gives way, the one of another disk goes on");
                BackgroundTasks.LetGoForTest();
                await round;
                Check(await Finds(c) && !asked.Scan.IsCompleted, "... to its end");
                await Finish(asked);
                Check(await Until(() => Due() == "") && await Finds(a), "and the place that gave way is up to date afterwards");
                await Until(() => BackgroundTasks.RunningForTest.Length == 0);

                await MakeDue(a, c);
                BackgroundTasks.HoldChecksForTest = true;
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 2);
                asked = await Asked(b);
                gave = await Until(() => Names(BackgroundTasks.RunningForTest) == "c");
                BackgroundTasks.LetGoForTest();
                await round;
                Check(gave && Due() == "a", "the same with a scan of another folder on that disk");
                await Finish(asked);
                Check(await Until(() => Due() == "") && await Finds(a), "... after which it is made");
                await Until(() => BackgroundTasks.RunningForTest.Length == 0);

                // beside a copy
                foreach (bool same in new[] { true, false })
                {
                    await MakeDue(a, c);
                    driveIs = same ? "one" : "elsewhere";
                    using (ScheduleWork("copy", "Copy", operation: "copy", places: () =>
                    {
                        var places = new WorkPlaces();
                        places.Writes(Path.Combine(scratch, "copied.bin"));
                        return places;
                    }))
                    {
                        await BackgroundTasks.CheckDueForTest();
                        Check(Due() == (same ? "a" : "") && await Finds(c), same ? "a copy on the same disk is waited for, by that place alone" : "a copy on another disk is not");
                    }
                    Check(await Until(() => Due() == "") && await Finds(a), same ? "... and once it has ended, that is made" : "... both are up to date");
                    await Until(() => BackgroundTasks.RunningForTest.Length == 0);
                }
                driveIs = "elsewhere";

                // the place on screen, while another one is scanned in view
                var shown = await Task.Run(() => ScanCache.LoadComplete(a, SizeMetric.OnDisk, 30));
                AppState.I.SetTree(shown);
                ShowView("explore");
                await Idle();
                await MakeDue(a, c);
                asked = await Asked(d);
                var view = ShowScan("explore", d);
                await Until(() => AppState.I.IsScanning);
                await BackgroundTasks.CheckDueForTest();
                Check(AppState.I.IsScanning && !asked.Scan.IsCompleted && Due() == "" && await Finds(a) && await Finds(c), "while another disk is scanned in view, the place that was on screen before is scanned too");
                asked.Progress.Pause.Set(false);
                await view;
                await Idle();
                Check(AppState.I.Tree?.Target == d && await Finds(d), "... and the scan in view comes to its end undisturbed");

                // the place on screen is brought up to date where it is
                shown = await Task.Run(() => ScanCache.LoadComplete(a, SizeMetric.OnDisk, 30));
                AppState.I.SetTree(shown);
                await Idle();
                await MakeDue(a, c);
                await BackgroundTasks.CheckDueForTest();
                await Idle();
                Check(Due() == "" && AppState.I.Tree?.Target == a && Directory.GetFiles(a).All(file => AppState.I.Tree.FindByPath(file) >= 0), "the place on screen has the new file at once, without a refresh");

                // by the clock alone
                foreach (string state in new[] { "open", "minimized", "closed, with the icon by the clock" })
                {
                    if (state == "minimized") WindowState = WindowState.Minimized;
                    if (state.StartsWith("closed"))
                    {
                        WindowState = WindowState.Normal;
                        settings.TrayMode = settings.TrayHintShown = true;
                        BackgroundTasks.Apply();
                        Close();
                        await Until(() => !IsVisible && AppState.I.Tree == null);
                        if (_hiddenSave != null) await _hiddenSave;
                    }
                    await Until(() => !BackgroundTasks.SignedForTest, 4);
                    await MakeDue(a, c);
                    Forget();
                    BackgroundTasks.TickSoonForTest();
                    bool made = await Until(() => Due() == "" && BackgroundTasks.RunningForTest.Length == 0) && await Finds(a) && await Finds(c);
                    Check(made && signed && (state == "open" ? IsVisible : state == "minimized" ? WindowState == WindowState.Minimized : !IsVisible),
                        "with the window " + state + " they are made when their time comes, with the dot on the icon");
                }
                BackgroundTasks.ShowMain();
                await _opening;
                await Until(() => AppState.I.Tree != null && !IsBusy);
                if (_saving != null) await _saving;
                await Idle();
                Check(IsVisible && AppState.I.Tree != null, "opened again, the window is as it was");

                settings.ScanSign = false;
                await Until(() => !BackgroundTasks.SignedForTest, 4);
                await MakeDue(a, c);
                Forget();
                await BackgroundTasks.CheckDueForTest();
                Check(!signed && Due() == "", "switched off in Settings, the icon stays as it is");
                settings.ScanSign = true;

                // changed while it works
                await Schedule(e, f);
                await MakeDue(e, f);
                int most = 0;
                BackgroundTasks.DisksForTest = path => new[] { "one disk" };
                BackgroundTasks.HoldChecksForTest = true;
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 1);
                most = BackgroundTasks.RunningForTest.Length;
                string first = BackgroundTasks.RunningForTest.FirstOrDefault(), second = first == e ? f : e;
                var chosen = settings.Animation;
                settings.Animation = TaskAnimation.Spinner;
                ApplyTaskAnimation();
                int from = BackgroundTasks.IconForTest.Shown;
                Check(await Until(() => BackgroundTasks.IconForTest.Kind == "ring" && BackgroundTasks.IconForTest.Shown > from + ScanSign.Steps, 5), "by the clock its ring turns");
                settings.Animation = TaskAnimation.Still;
                ApplyTaskAnimation();
                from = BackgroundTasks.IconForTest.Shown;
                await Task.Delay(400);
                Check(BackgroundTasks.IconForTest == ("dot", from), "with the running tasks set to stay still it has the dot, and nothing moves");
                settings.Animation = chosen;
                ApplyTaskAnimation();
                settings.Schedule = new ScanSchedule { Kind = ScheduleKind.Off };
                BackgroundTasks.LetGoForTest();
                await round;
                Check(most == 1 && first != null && !await Finds(second), "switched off while one is scanned, the next is not begun");
                await Until(() => !BackgroundTasks.SignedForTest, 4);
                from = BackgroundTasks.IconForTest.Shown;
                await Task.Delay(400);
                Check(BackgroundTasks.IconForTest == ("usual", from), "and once nothing is scanned the icon by the clock is as before, and still");
                settings.Schedule = ScanSchedule.Parse("every 1");
                BackgroundTasks.Apply();
                await MakeDue(e, f);
                BackgroundTasks.HoldChecksForTest = true;
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 1);
                first = BackgroundTasks.RunningForTest.FirstOrDefault();
                second = first == e ? f : e;
                settings.TakeOffSchedule(second);
                BackgroundTasks.LetGoForTest();
                await round;
                Check(await Finds(first) && !await Finds(second), "one that is taken off the list meanwhile is not scanned");
                BackgroundTasks.DisksForTest = path => new[] { Disk(path) };

                // a group of drives and folders
                AppState.I.SetTree(await Task.Run(() => ScanCache.LoadComplete(d, SizeMetric.OnDisk, 30)));
                await Idle();
                await Schedule(group);
                await MakeDue(a, c, group);
                Check(Due() == "a+c", "a group is due as one (" + Due() + ")");
                asked = await Asked(b);
                Forget();
                await BackgroundTasks.CheckDueForTest();
                Check(Due() == "a+c" && await Finds(c) && !await Finds(a), "a place of it whose disk is in use waits, the others are scanned");
                Check(await Said(group) == waiting, "... and the group says so: " + await Said(group));
                var checkedAt = ScanCache.Find(c).CheckedAt;
                Forget();
                await Finish(asked);
                Check(await Until(() => Due() == "") && await Finds(a) && ScanCache.Find(c).CheckedAt == checkedAt && !together.Any(names => names.Contains("c")),
                    "then that one alone is made, and the group is done (" + string.Join(" ", together.Where(names => names != "")) + ")");
                await Until(() => BackgroundTasks.RunningForTest.Length == 0);

                string gone = At(@"six\g"), three = ScanSet.Canonical(new[] { a, c, gone });
                Directory.CreateDirectory(gone);
                await Task.Run(() => ScanCache.Save(ScanEngine.Scan(new ScanOptions { Path = three, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None)));
                await Schedule(three);
                Directory.Delete(gone, recursive: true);
                Add(a);
                await MakeDue(a, c, three);
                await BackgroundTasks.CheckDueForTest();
                Check(Due() == "" && await Finds(a) && await Finds(c), "a folder of a group that is gone holds the others up neither now nor the next time (" + Due() + ")");

                // the disk behind the letter is another one now
                await MakeDue(a);
                settings.SchedulePlaces = new[] { SchedulePlace.Parse(char.ToUpperInvariant(a[0]) + @"=\\?\Volume{00000000-0000-0000-0000-000000000000}\>" + a) };
                Forget();
                await BackgroundTasks.CheckDueForTest();
                Check(Due() == "" && together.All(names => names == "") && !await Finds(a), "what is in the place of a disk that was taken away is not scanned in its stead");

                // taken off by hand
                await Schedule(a, c);
                await MakeDue(a, c);
                BackgroundTasks.HoldChecksForTest = true;
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.RunningForTest.Length == 2);
                BackgroundTasks.StopChecks();
                await round;
                Check(Due() == "" && !await Finds(a) && !await Finds(c), "stopped by hand, all of them wait for their next time");
                Check(!clash, "at no moment were two on one disk");
            }
            finally
            {
                watch.Stop();
                BackgroundTasks.PlanChanged -= Look;
                BackgroundTasks.LetGoForTest();
                BackgroundTasks.DisksForTest = null;
                settings.Schedule = new ScanSchedule { Kind = ScheduleKind.Off };
                BackgroundTasks.Apply();
                if (_saving != null) await _saving;
                Directory.Delete(scratch, recursive: true);
            }
            sb.AppendLine(ok ? "SCHEDULE TEST PASSED" : "SCHEDULE TEST FAILED");
            return sb.ToString();
        }
    }
}
