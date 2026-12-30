using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.UI
{
    // The rounds of the schedule: what is due, what it waits for, and what runs beside what.
    public static partial class BackgroundTasks
    {
        /// <summary>One location that is checked now.</summary>
        sealed class Run
        {
            internal ScanCache.Info Info;
            internal string[] Disks;
            internal Task<bool> Work;            // false: it gave way, or could not begin, and is still due
            internal CancellationTokenSource Stop;
            internal ScanProgress Progress;      // of a check without the window; the one on screen has its own (MainWindow.QuietProgress)
        }

        /// <summary>So many at a time, each on a disk of its own: an opened scan of millions of files takes some hundred megabytes.</summary>
        const int MostAtOnce = 3;

        static readonly List<Run> _runs = new List<Run>();
        static List<(string Target, string For)> _held = new List<(string, string)>();   // due, but something else works on their disks
        static bool _stopped;

        /// <summary>What the checks that run now are of, and how far they are.</summary>
        static List<(string Target, ScanProgress Progress)> Checks() =>
            _runs.Select(run => (run.Info.Target, Progress: run.Progress ?? Main?.QuietProgress)).Where(run => run.Progress != null).ToList();

        /// <summary>Stop, in the footer or the icon's menu: what is left of this round waits for its next time.</summary>
        internal static void StopChecks()
        {
            _stopped = true;
            foreach (var run in _runs.ToArray()) run.Stop?.Cancel();
            Main?.StopQuietUpdate();
        }

        /// <summary>The user started something (a scan, F5): a check without the window on the same disk stops and is done later.</summary>
        /// <param name="target">null: whatever is checked.</param>
        public static async void YieldToUser(string target = null)
        {
            var runs = _runs.Where(run => run.Stop != null).ToArray();
            if (runs.Length == 0) return;
            foreach (var run in runs.Where(run => target == null || ScanSet.Overlaps(run.Info.Target, target))) run.Stop?.Cancel();
            if (target == null) return;
            var disks = await Task.Run(() => DisksOf(target));
            foreach (var run in runs.Where(run => run.Disks.Intersect(disks).Any() && _runs.Contains(run))) run.Stop?.Cancel();
        }

        /// <summary>A task ended: a location that waited for its disk need not wait for the next minute as well.</summary>
        internal static void WorkEnded()
        {
            if (_held.Count == 0 || _timer == null) return;
            _look = false;   // (after a change in Settings the next tick would only look)
            if (_timer.Interval > TimeSpan.FromSeconds(2)) _timer.Interval = TimeSpan.FromSeconds(2);
        }

        /// <summary>The disks that a drive, a folder or a set of them is on.  Asking wakes none that sleeps.</summary>
        internal static string[] DisksOf(string target)
        {
#if TESTS
            if (DisksForTest != null) return ScanSet.Parts(target).SelectMany(DisksForTest).Distinct().ToArray();
#endif
            return ScanSet.Parts(target).Select(Core.Copy.PasteQueue.DiskOf).Distinct().ToArray();
        }

        /// <summary>"Check now" in the icon's menu: every watched scan, due or not.</summary>
        public static void CheckNow() => _ = Check(dueOnly: false);

#if TESTS   // the developer copy only: tests and screenshots use it
        /// <summary>The tray test: "Check now", awaited; how many scans it checked.</summary>
        internal static async Task<int> CheckNowForTest()
        {
            await Check(dueOnly: false);
            return _lastCheckCount;
        }

        internal static Task CheckDueForTest() => Check(dueOnly: true);
        internal static bool HoldChecksForTest;   // a check without the window begins paused
        internal static bool Holding => _runs.Any(run => run.Progress?.Pause.Paused == true);
        internal static string[] RunningForTest => _runs.Select(run => run.Info.Target).ToArray();
        internal static Func<string, string[]> DisksForTest;   // folders of one drive stand for drives of their own
        internal static void ForgetChecksForTest() => CheckedAt.Clear();

        /// <summary>The checks held at their beginning go on.</summary>
        internal static void LetGoForTest()
        {
            HoldChecksForTest = false;
            foreach (var run in _runs) run.Progress?.Pause.Set(false);
        }

        /// <summary>The clock's next look, now instead of within the minute.</summary>
        internal static void TickSoonForTest()
        {
            _look = false;
            _nextCheck = default;
            if (_timer != null) _timer.Interval = TimeSpan.FromSeconds(1);
        }
#endif

        static int _lastCheckCount;

        /// <summary>Several times a day: then little is written at a time (<see cref="ScanCache.SaveOrWait"/>).</summary>
        internal static bool Often => Settings.Current.Schedule is { Kind: ScheduleKind.Every, Hours: < 24 };

        /// <summary>
        /// Brings the watched scans up to date: the one on screen behind the page, every other one without the window (loaded,
        /// updated, saved, let go of) at background priority.  Those on different disks side by side; one whose disk is in use
        /// waits for that alone, and is looked at again when a task ends or a minute later.
        /// </summary>
        static async Task Check(bool dueOnly, bool look = false)
        {
            if (_checking || (dueOnly && Settings.Current.Schedule.IsOff)) return;
            _checking = true;
            _stopped = false;
            try
            {
                var settings = Settings.Current;
                var since = settings.ScheduleSince;
                bool Changed() => settings != Settings.Current || since != settings.ScheduleSince || dueOnly && settings.Schedule.IsOff;
                _nextCheck = default;
                // (it reads every saved scan's head and asks the drives: a sleeping disk must not hold the window up every quarter of an hour)
                var targets = await Task.Run(Watched);
                if (Changed()) return;
                if (dueOnly)
                {
                    var now = DateTime.Now;
                    var next = now.AddMinutes(15);
                    targets.RemoveAll(info =>
                    {
                        var due = NextCheck(info, now);
                        if (due <= now) return false;
                        if (due < next) next = due.Value;
                        return true;
                    });
                    if (targets.Count == 0)
                    {
                        _held.Clear();
                        _nextCheck = next;
                        if (_timer != null) TickAt(next, now);
                    }
                    if (look || targets.Count == 0) return;
                }
                var (waiting, sets, missing, started) = await Task.Run(() => Apart(targets, dueOnly));
                int done = 0;
                var held = new List<(ScanCache.Info Info, string For)>();
                while (waiting.Count > 0 || _runs.Count > 0)
                {
                    // A previous scan may have taken hours. Recheck the schedule and the drive before each turn.
                    if (_stopped || Changed()) waiting.Clear();
                    Run next = null;
                    if (_runs.Count < MostAtOnce)
                        foreach (var info in waiting.ToArray())
                        {
                            var disks = await Task.Run(() => DisksOf(info.Target));
                            if (_runs.Any(run => run.Disks.Intersect(disks).Any())) continue;
                            waiting.Remove(info);
                            if (!settings.WatchesPlace(info.Target)) continue;
                            // a check saves the scan and a snapshot: none while SpaceTide's data drive is searched for deleted files
                            string busy = Core.AppData.WritesHeld ? "" : Main is { } window ? await window.HoldsBack(info.Target, disks) : null;
                            if (busy != null) { held.Add((info, busy)); continue; }
                            next = new Run { Info = info, Disks = disks };
                            break;
                        }
                    if (next != null)
                    {
                        _runs.Add(next);
                        next.Work = CheckOne(next, dueOnly);
                        ShowRuns();
                        continue;
                    }
                    if (_runs.Count == 0) break;
                    await Task.WhenAny(_runs.Select(run => run.Work));
                    foreach (var run in _runs.Where(run => run.Work.IsCompleted).ToArray())
                    {
                        _runs.Remove(run);
                        bool through = true;   // (one that failed waits for its next time, and the others go on)
                        try { through = await run.Work; }
                        catch (Exception ex) { App.WriteCrash("background check of " + run.Info.Target, ex); }
                        if (!through && !_stopped) { held.Add((run.Info, "")); continue; }
                        CheckedAt[run.Info.Target] = DateTime.Now;
                        done++;
                    }
                    ShowRuns();
                }
                if (_stopped)
                {
                    foreach (var info in targets.Concat(held.Select(one => one.Info))) CheckedAt[info.Target] = DateTime.Now;
                    held.Clear();
                }
                // (a set is done when each of its drives and folders is; what is said of it is saved when none of them failed)
                // (a drive or folder that is not there holds none of them up)
                foreach (var set in sets.Where(set => !_stopped && ScanSet.Parts(set.Target).All(part => CheckedSince(part, started) || missing.Contains(part))))
                {
                    CheckedAt[set.Target] = DateTime.Now;
                    await Task.Run(() =>
                    {
                        if (ScanSet.Parts(set.Target).All(part => ScanCache.Find(part)?.CheckedAt >= started)) ScanCache.NoteChecked(set.Target, DateTime.Now);
                    });
                }
                _held = held.ConvertAll(one => (one.Info.Target, one.For));
                _lastCheckCount = done;
                if (done > 0)
                {
                    UpdateTip();
                    if (Application.Current.MainWindow is MainWindow mw && mw.IsVisible) mw.RefreshOverview();
                    else MainWindow.TrimWorkingSet();
                }
            }
            catch (Exception ex) { App.WriteCrash("background check", ex); }
            finally
            {
                _checking = false;
                _runs.Clear();
                ShowRuns();
            }
        }

        /// <summary>
        /// With several checks a day the drives and folders of a set go each by themselves: put together and saved as one, all of it
        /// would be written again every time.  The scan on screen is brought up to date as it is.
        /// </summary>
        /// <returns>Also since when a drive or folder of a set counts as checked for this round.</returns>
        static (List<ScanCache.Info> Each, List<ScanCache.Info> Sets, HashSet<string> Missing, DateTime Since) Apart(List<ScanCache.Info> targets, bool dueOnly)
        {
            var each = new List<ScanCache.Info>();
            var sets = new List<ScanCache.Info>();
            var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string shown = AppState.I.Tree?.Target;
            void Add(ScanCache.Info info)
            {
                if (!each.Any(other => SameTarget(other.Target, info.Target))) each.Add(info);
            }
            // (one of them had to wait and the others were done: they are not read again for it)
            var now = DateTime.Now;
            var since = now - TimeSpan.FromMinutes(Math.Max(1, Settings.Current.Schedule.Hours) * 60 - 5);
            foreach (var info in targets)
                if (!dueOnly || !Often || !info.IsSet || string.IsNullOrEmpty(info.File) || SameTarget(shown, info.Target)) Add(info);   // (its first scan is saved as a whole)
                else
                {
                    sets.Add(info);
                    foreach (string part in ScanSet.Parts(info.Target))
                    {
                        if (!System.IO.Directory.Exists(part)) { missing.Add(part); continue; }
                        var one = ScanCache.Find(part) ?? new ScanCache.Info { RootPath = part, VolumeRoot = part };
                        if (!CheckedSince(part, since) && !(one.CheckedAt >= since)) Add(one);
                    }
                }
            return (each, sets, missing, since);
        }

        static bool CheckedSince(string target, DateTime since) => CheckedAt.TryGetValue(target, out var at) && at >= since || ScanCache.Find(target)?.CheckedAt >= since;

        /// <returns>False when it gave way to something the person began, or never came to its turn: it is still due.</returns>
        static async Task<bool> CheckOne(Run run, bool dueOnly)
        {
            var info = run.Info;
            var w = Application.Current.MainWindow as MainWindow;
            bool open = w != null && !w.IsClosed, visible = open && w.IsVisible;
            var shown = AppState.I.Tree;
            if (open && shown != null && SameTarget(shown.Target, info.Target) && !w.ScansElsewhere(info.Target))   // (closed, too, while it keeps the results of its work)
            {
                long usedBefore = Measure(shown);
                if (!await w.CheckQuietly(dueOnly)) return false;
                var after = AppState.I.Tree;
                // a set with a drive missing on either side: its total says nothing about growth
                if (after != null && SameTarget(after.Target, shown.Target))
                    Report(after.Target, after.IsSet, shown.MissingParts.Length == 0 && after.MissingParts.Length == 0 ? usedBefore : 0,
                        Measure(after), after.VolumeTotalBytes, after.ScannedAt - shown.ScannedAt, DrivesIn(after, part => UsedOf(shown, part)));
                return true;
            }
            using var cts = new CancellationTokenSource();
            run.Stop = cts;
            try { return await CheckHidden(run, w, open, visible, shown, dueOnly, cts); }
            finally { run.Stop = null; }   // (before it is disposed of: YieldToUser would cancel what is gone)
        }

        static async Task<bool> CheckHidden(Run run, MainWindow w, bool open, bool visible, FileTree shown, bool dueOnly, CancellationTokenSource cts)
        {
            var info = run.Info;
            using var turn = !open ? null :
                w.ScheduleWork("home", string.Format(Words.Get("Check {0}"), Words.Label(info.Target)), cts.Token, "background-check", reads: info.Target);
            if (turn != null) turn.GivesWay = true;
            if (turn != null && !await turn.Ready)
            {
                _stopped |= !cts.IsCancellationRequested && !w.IsClosed;   // (taken off the footer's list by hand)
                return false;
            }
            if (!Settings.Current.WatchesPlace(info.Target)) return true;
            var progress = new ScanProgress { Pause = new WorkPause() };
#if TESTS
            progress.Pause.Set(HoldChecksForTest);
#endif
            run.Progress = progress;
            ShowRuns();
            // (the scan on screen takes what was found from the saved ones)
            bool mayWait = dueOnly && Often && !(open && shown != null && ScanSet.Overlaps(shown.Target, info.Target));
            CheckResult r = null;
            // one scan that cannot be made - its drive was unplugged, say - must not hold up the others,
            // nor be tried again every minute: it waits for its next time
            // (background priority is for the whole process: only while there is no window to slow down)
            try { r = await Task.Run(() => CheckWithoutWindow(info, cts.Token, lowPriority: !visible, progress, scheduled: dueOnly, mayWait: mayWait)); }
            catch (Exception ex) { App.WriteCrash("background check of " + info.Target, ex); }
            run.Stop = null;
            if (cts.IsCancellationRequested) return false;   // yielded to the user: done later
            if (r == null) return true;
            Report(r.Target, r.IsSet, r.Incomplete ? 0 : r.UsedBefore, r.UsedNow, r.Total, r.Since, r.Drives);
            // a copy of it from earlier in this session is out of date now: Overview opens the saved one
            AppState.I.Forget(info.Target);
            Main?.RecordedElsewhere(info.Target);
            return true;
        }

        static DispatcherTimer _showing;

        static bool _signed;
        static DateTime _signedAt;
        static DispatcherTimer _signOff;

        /// <summary>The icon by the clock turns, and the taskbar button has a dot, while something is scanned, for two seconds at least: many checks take less than one.</summary>
        internal static void ShowWorking()
        {
            bool wanted = Settings.Current.ScanSign, works = wanted && (_runs.Any(run => (run.Progress ?? Main?.QuietProgress) != null) || Main?.Scans == true);
            var left = _signedAt.AddSeconds(2) - DateTime.Now;
            _signOff?.Stop();
            if (works == _signed) return;
            if (!works && wanted && left > TimeSpan.Zero && left <= TimeSpan.FromSeconds(2))
            {
                if (_signOff == null)
                {
                    _signOff = new DispatcherTimer(DispatcherPriority.Background);
                    _signOff.Tick += (s, e) => ShowWorking();
                }
                _signOff.Interval = left + TimeSpan.FromMilliseconds(20);
                _signOff.Start();
                return;
            }
            _signed = works;
            if (works) _signedAt = DateTime.Now;
            ShowSign();
            Main?.Sign(works);
        }

        /// <summary>Nothing turns by the clock when the running tasks in the window stay still (Settings, Motion): then it is the dot too.</summary>
        internal static void ShowSign() => _tray?.Sign(_signed, Settings.Current.Animation != TaskAnimation.Still);

#if TESTS
        internal static bool SignedForTest => _signed;
        internal static (string Kind, int Shown) IconForTest => _tray?.Look ?? ("none", 0);
#endif

        /// <summary>The row in the footer that tells of the checks without the window, and the icon.</summary>
        static void ShowRuns()
        {
            var runs = _runs.Where(run => run.Progress != null && run.Stop != null).ToList();
            ShowWorking();
            TellPlan();
            if (runs.Count > 0 && _showing == null)
            {
                _showing = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
                _showing.Tick += (s, e) => ShowRuns();
            }
            if (_showing != null) _showing.IsEnabled = runs.Count > 0;
            if (Main is not { } window) return;
            if (runs.Count == 0) window.ShowBackgroundCheck(null, null);
            else if (window.IsVisible)
                // (one row for all of them, which says the one that has the most left to do)
                window.ShowBackgroundCheck(string.Join(", ", runs.Select(run => Words.Label(run.Info.Target))), runs.OrderBy(run => run.Progress.Fraction).First().Progress,
                    StopChecks, runs.All(run => run.Stop.IsCancellationRequested));
        }
    }
}
