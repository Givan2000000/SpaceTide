using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.UI
{
    /// <summary>
    /// SpaceTide between uses: an icon in the notification area (when the user wants one), checks that bring the
    /// last scan up to date every few hours and add it to the growth history, a notification when a drive grew a
    /// lot, and the start with Windows.  While the window is closed the app holds no scan in memory: a check loads the
    /// saved scan, updates it, saves it and lets go of it again, at background priority.
    /// </summary>
    public static partial class BackgroundTasks
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunValue = "Spacetide";

        static TrayIcon _tray;
        static DispatcherTimer _timer;
        static DateTime _nextCheck;
        static bool _checking;
        static string _lastAlertPage;   // where a click on the last notification leads (null: the window as it was)

        /// <summary>The app is really ending (Exit in the menu, a restart as administrator, Windows signing out).</summary>
        public static bool Exiting { get; set; }

        /// <summary>Closing the window leaves the app running in the notification area.</summary>
        public static bool KeepsRunning => !Settings.Disabled && (Settings.Current.TrayMode || _once);

        static bool _once;

        /// <summary>For the tasks that run now, whatever is chosen in Settings; until the window comes back.</summary>
        internal static void StayOnce(bool stay = true)
        {
            if (_once == stay) return;
            _once = stay;
            Apply();
        }

        /// <summary>When the last background check ran and what it said (the tooltip and the tests read it).</summary>
        public static string LastCheck { get; private set; } = "";

        /// <summary>Puts everything in place for the current settings; called at start and whenever they change.</summary>
        public static void Apply(bool startupChanged = false)
        {
            var app = Application.Current;
            if (app == null || Settings.Disabled || Exiting) return;
            if (KeepsRunning)
            {
                if (_tray == null)
                {
                    _tray = new TrayIcon();
                    _tray.Clicked += () => ShowMain();
                    _tray.NotificationClicked += () => ShowMain(_lastAlertPage, _lastAlertScan);
                    _tray.MenuRequested += ShowMenu;
                    _tray.Hovered += Hovered;
                    UpdateTip();
                    app.Exit += (s, e) => Stop();
                }
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }
            else
            {
                Stop();
                app.ShutdownMode = app.MainWindow != null && app.MainWindow.IsVisible ? ShutdownMode.OnMainWindowClose : ShutdownMode.OnLastWindowClose;
            }
            _nextCheck = default;
            if (!Settings.Current.Schedule.IsOff)
            {
                if (_timer == null)
                {
                    // a minute is fine-grained enough, and checking the clock (not counting ticks) survives sleep
                    _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
                    _timer.Tick += (s, e) =>
                    {
                        // Between checks a tick only reads the clock. Revisit the list periodically for
                        // newly attached drives, and immediately on a clock rollback or settings change.
                        var now = DateTime.Now;
                        bool look = _look;
                        _look = false;
                        if (look || now >= _nextCheck || _nextCheck > now.AddMinutes(15))
                        {
                            _timer.Interval = TimeSpan.FromMinutes(1);
                            _ = Check(dueOnly: true, look);
                        }
                        else TickAt(_nextCheck, now);
                    };
                }
                // a look at what comes next soon after the start or a change; what is already due waits for the minute after it
                _look = true;
                _timer.Interval = TimeSpan.FromSeconds(5);
                _timer.Start();
            }
            else _timer?.Stop();
            SetStartWithWindows(Settings.Current.TrayMode && Settings.Current.StartInTray, startupChanged);
        }

        static bool _look;

        /// <summary>A tick right at the time, or in a minute when that is sooner: in steps of a minute it would come up to a minute late.</summary>
        static void TickAt(DateTime next, DateTime now) =>
            _timer.Interval = TimeSpan.FromSeconds(Math.Max(1, Math.Min(60, Math.Ceiling((next - now).TotalSeconds))));

        static void Stop()
        {
            _tray?.Dispose();
            _tray = null;
        }

        // ------------------------------------------------------------------ window

        /// <summary>
        /// Shows the window (making it if the app started in the notification area), optionally on a page, and
        /// optionally with a saved scan other than the last one (the one a notification was about).
        /// </summary>
        public static async void ShowMain(string view = null, string scan = null, string scanTarget = null, string settingsCategory = null, string explorerItem = null)
        {
            var app = Application.Current;
            // a check started while the window was closed lowered the whole process, the window with it: it goes on at
            // the usual priority now (ending the background mode twice, here and after the check, does no harm)
            SetBackgroundMode(false);
            if (!(app.MainWindow is MainWindow w) || w.IsClosed)
            {
                Core.Region.FollowWindows();   // no window was there to hear of a change
                w = explorerItem != null ? new MainWindow(null, null, explorerItem) : new MainWindow(scanTarget == null ? Array.Empty<string>() : new[] { "--scan", scanTarget });
                app.MainWindow = w;
                w.Show();
            }
            else
            {
                var opening = w.ShowFromTray();
                if (explorerItem != null)
                {
                    await opening;
                    if (!w.IsClosed) await w.OpenExplorerItem(explorerItem);
                }
                else if (scanTarget != null)
                {
                    await opening;
                    if (!w.IsClosed) await w.OpenExplorerFolder(scanTarget);
                }
            }
            if (scan != null)
            {
                // the window opens its last scan first; the one asked for, once that is done
                await w.WhenSettled();
                var shown = AppState.I.Tree;
                if (shown == null || !SameTarget(shown.Target, scan))
                {
                    var info = ScanCache.Find(scan);
                    if (info != null) await w.OpenSavedScan(info);
                }
            }
            if (view != null) w.OpenAt(view);
            if (settingsCategory != null) w.GetView<Views.SettingsView>("settings").ShowCategory(settingsCategory);
        }

        /// <summary>Ends the app for real.</summary>
        public static void Exit()
        {
            Exiting = true;
            Stop();
            Application.Current.Shutdown();
        }

        /// <summary>Exit in the icon's menu: asks about the tasks that still run.</summary>
        static void Quit()
        {
            if (Application.Current.MainWindow is MainWindow main && !main.IsClosed && main.StaysForTasks()) return;
            Exit();
        }

        // ------------------------------------------------------------------ start with Windows

        static string ExePath => Process.GetCurrentProcess().MainModule?.FileName ?? "";

        /// <summary>The command Windows runs at sign-in: the app, in the notification area, without asking for rights.</summary>
        public static string StartCommand => "\"" + ExePath + "\" --tray";

#if TESTS
        // Reopen and tray diagnostics load saved settings, but Windows startup belongs to the installed app.
        internal static bool SkipStartupRegistration;
#endif

        // The setting is shared by installed and portable copies. A refresh may restore a missing
        // entry, but only an explicit choice in Settings may change which copy starts at sign-in.
        internal static void WriteTrayStart(RegistryKey key, bool on, bool startupChanged = false)
        {
            var current = key.GetValue(RunValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (current == null)
            {
                if (on) key.SetValue(RunValue, StartCommand);
                return;
            }
            if (!(current is string command)) return;
            string ours = StartCommand;
            if (!string.Equals(command, ours, StringComparison.OrdinalIgnoreCase))
            {
                const string suffix = "\" --tray";
                if (!startupChanged || key.GetValueKind(RunValue) != RegistryValueKind.String ||
                    !command.StartsWith("\"", StringComparison.Ordinal) ||
                    !command.EndsWith("\\SpaceTide.exe" + suffix, StringComparison.OrdinalIgnoreCase) ||
                    !ShellIntegration.AbsolutePath(command.Substring(1, command.Length - suffix.Length - 1))) return;
                if (on) key.SetValue(RunValue, ours);
            }
            if (!on) key.DeleteValue(RunValue, false);
        }

        public static void SetStartWithWindows(bool on, bool startupChanged = false)
        {
#if TESTS
            if (SkipStartupRegistration) return;
#endif
            try
            {
                using var key = on ? Registry.CurrentUser.CreateSubKey(RunKey) : Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                if (key != null) WriteTrayStart(key, on, startupChanged);
            }
            catch { }
        }

        // ------------------------------------------------------------------ checks

        static bool SameTarget(string a, string b) => string.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The saved scans the checks keep up to date: the last scan, whatever it is of, and every set of drives and
        /// folders on Overview that has a saved scan - those were chosen to be kept an eye on together.
        /// </summary>
        internal static List<ScanCache.Info> Watched()
        {
            var all = ScanCache.List();   // the newest first
            var result = new List<ScanCache.Info>();
            var settings = Settings.Current;
            if (settings.ScheduleSelected && !settings.Schedule.IsOff)
            {
                // Never fall back to the last location, even if all selected drives are offline.
                foreach (var letter in settings.ScheduleVolumes.Keys.ToArray().OrderBy(c => c))
                    if (settings.WatchesDrive(letter)) AddDrive(letter + @":\");
                return result;
            }
            void AddDrive(string root)
            {
                if (result.Any(i => !i.IsSet && SameTarget(i.Target, root))) return;
                result.Add(all.FirstOrDefault(i => !i.IsSet && SameTarget(i.Target, root)) ??
                    new ScanCache.Info { RootPath = root, VolumeRoot = root });
            }
            var last = LastSaved(all);
            // Never a scan that reaches into a Linux distro: scanning it starts the distro, and that happens only
            // when the user asks for it - not on a timer, with nobody at the PC.
            if (last != null && !Wsl.Touches(last.Target)) result.Add(last);
            var sets = Settings.Current.ScanSets;
            foreach (var i in all)
                if (!ReferenceEquals(i, last) && i.IsSet && !Wsl.Touches(i.Target) && sets.Any(s => SameTarget(s, i.Target))) result.Add(i);
            // with a schedule of all drives: every drive of this PC as well - its saved scan, or, never scanned, the
            // drive as such (no file: its first scan is made when its time comes)
            if (Settings.Current.ScheduleAllDrives && !Settings.Current.Schedule.IsOff)
                foreach (var d in Drives()) AddDrive(d.Root);
            return result;
        }

        static List<VolumeInfo> _drives;
        static DateTime _drivesAt;

        /// <summary>This PC's drives, asked for at most every quarter of an hour: the schedule looks at its list every
        /// minute, and asking every drive about itself that often would keep sleeping disks awake.</summary>
        static List<VolumeInfo> Drives()
        {
            if (_drives == null || (DateTime.Now - _drivesAt).Duration().TotalMinutes >= 15)
            {
                _drives = ScanSet.LocalDrives();
                _drivesAt = DateTime.Now;
            }
            return _drives;
        }

        /// <summary>
        /// The saved scan of what was on screen last, else the newest saved scan.  (The newest alone would do only
        /// until a check of another scan saves that one.)
        /// </summary>
        internal static ScanCache.Info LastSaved(List<ScanCache.Info> all = null)
        {
            string last = Settings.Current.LastScan;
            // (its own file tells: the others need not be opened for it)
            if (all == null && !string.IsNullOrEmpty(last) && ScanCache.Find(last) is ScanCache.Info found) return found;
            all = all ?? ScanCache.List();
            return (string.IsNullOrEmpty(last) ? null : all.FirstOrDefault(i => SameTarget(i.Target, last))) ?? all.FirstOrDefault();
        }

        /// <summary>When each scan was last checked, for scans a check did not save again (it failed, or yielded).</summary>
        static readonly ConcurrentDictionary<string, DateTime> CheckedAt = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The watched scans whose time has come by the schedule, each on its own clock.</summary>
        internal static List<ScanCache.Info> DueNow(DateTime now)
        {
            var schedule = Settings.Current.Schedule;
            if (schedule.IsOff) return new List<ScanCache.Info>();
            return Watched().Where(i => NextCheck(i, now) <= now).ToList();
        }

        // The preview and the timer must use exactly the same clock, including a missed check.
        internal static DateTime? NextCheck(ScanCache.Info i, DateTime now)
        {
            var schedule = Settings.Current.Schedule;
            var since = Settings.Current.ScheduleSince;
            // A time from the future was written before the clock was put back, and counts for nothing: it would stay
            // ahead, and no check would come until the clock is there again. (The hour of autumn is waited for.)
            bool Ahead(DateTime time) => time > now.AddHours(2);
            var last = Ahead(i.ScannedAt) ? DateTime.MinValue : i.ScannedAt;
            if (CheckedAt.TryGetValue(i.Target, out var c) && c > last && !Ahead(c)) last = c;
            if ((schedule.Kind != ScheduleKind.Every || string.IsNullOrEmpty(i.File)) && since > last && !Ahead(since)) last = since;
            return schedule.NextDue(last, now);
        }

        static CancellationTokenSource _checkCts;

        static ScanProgress _windowless;       // of the check made without the window
        static string _checkedTarget;
        static bool _stopped;

        /// <summary>How far the check is that runs now, with the window or without it.</summary>
        static ScanProgress Progress => _windowless ?? Main?.QuietProgress;

        /// <summary>Stop, in the footer or the icon's menu: what is left of this round waits for its next time.</summary>
        internal static void StopChecks()
        {
            _stopped = true;
            _checkCts?.Cancel();
            Main?.StopQuietUpdate();
        }

        /// <summary>The user started something (a scan, F5): a check running without the window stops and is done later.</summary>
        public static void YieldToUser() => _checkCts?.Cancel();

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
        internal static bool Holding => _windowless?.Pause.Paused == true;
        internal static void ForgetChecksForTest() => CheckedAt.Clear();
#endif

        static int _lastCheckCount;

        /// <summary>
        /// Brings the watched scans up to date, one after the other: the one on screen behind the page, every other one
        /// without the window (loaded, updated, saved, let go of) at background priority.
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
                var selected = settings.ScheduleSelected && !settings.Schedule.IsOff;
                _nextCheck = default;
                // (it reads every saved scan's head and asks the drives: a sleeping disk must not hold the window up every quarter of an hour)
                var targets = await Task.Run(Watched);
                if (settings != Settings.Current || since != settings.ScheduleSince || dueOnly && settings.Schedule.IsOff) return;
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
                        _nextCheck = next;
                        if (_timer != null) TickAt(next, now);
                    }
                    if (look || targets.Count == 0) return;
                }
                int done = 0;
                foreach (var info in targets)
                {
                    // A previous scan may have taken hours. Recheck the schedule and drive before each turn.
                    if (settings != Settings.Current || since != settings.ScheduleSince) break;
                    if (selected && !settings.WatchesDrive(info.RootPath[0])) continue;
                    var w = Application.Current.MainWindow as MainWindow;
                    bool visible = w != null && w.IsVisible && !w.IsClosed;
                    var shown = AppState.I.Tree;
                    if (w != null && !w.IsClosed && w.Works) break;
                    // a check saves the scan and a snapshot: none while SpaceTide's data drive is searched for deleted files
                    if (Core.AppData.WritesHeld) break;
                    _checkedTarget = info.Target;
                    if (w != null && !w.IsClosed && shown != null && SameTarget(shown.Target, info.Target))   // (closed, too, while it keeps the results of its work)
                    {
                        long usedBefore = Measure(shown);
                        if (!await w.CheckQuietly(dueOnly) || _stopped) break;
                        var after = AppState.I.Tree;
                        // a set with a drive missing on either side: its total says nothing about growth
                        if (after != null && SameTarget(after.Target, shown.Target) && shown.MissingParts.Length == 0 && after.MissingParts.Length == 0)
                            Report(after.RootPath, after.Target, after.IsSet, usedBefore, Measure(after), after.VolumeTotalBytes, after.ScannedAt - shown.ScannedAt);
                    }
                    else
                    {
                        using var cts = _checkCts = new CancellationTokenSource();
                        using var turn = w == null || w.IsClosed ? null :
                            w.ScheduleWork("home", string.Format(Words.Get("Check {0}"), Words.Label(info.Target)), cts.Token, "background-check");
                        if (turn != null && !await turn.Ready)
                        {
                            _stopped |= !cts.IsCancellationRequested;   // (taken off the footer's list by hand)
                            _checkCts = null;
                            break;
                        }
                        if (settings != Settings.Current || since != settings.ScheduleSince ||
                            selected && !settings.WatchesDrive(info.RootPath[0])) { _checkCts = null; continue; }
                        var progress = _windowless = new ScanProgress { Pause = new WorkPause() };
#if TESTS
                        progress.Pause.Set(HoldChecksForTest);
#endif
                        // background priority is for the whole process: only while there is no window to slow down
                        bool lowPriority = !visible;
                        CheckResult r = null;
                        // one scan that cannot be made - its drive was unplugged, say - must not hold up the others,
                        // nor be tried again every minute: it waits for its next time
                        void ReportProgress()
                        {
                            if (Application.Current.MainWindow is MainWindow window && window.IsVisible && !window.IsClosed)
                                window.ShowBackgroundCheck(info.Target, progress, StopChecks, cts.IsCancellationRequested);
                        }
                        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
                        timer.Tick += (s, e) => ReportProgress();
                        ReportProgress();
                        timer.Start();
                        try { r = await Task.Run(() => CheckWithoutWindow(info, cts.Token, lowPriority, progress, scheduled: dueOnly)); }
                        catch (Exception ex) { App.WriteCrash("background check of " + info.Target, ex); }
                        finally
                        {
                            timer.Stop();
                            if (Application.Current.MainWindow is MainWindow window && !window.IsClosed) window.ShowBackgroundCheck(null, null);
                            _checkCts = null;
                            _windowless = null;
                        }
                        if (cts.IsCancellationRequested) break;   // yielded to the user: done later
                        if (r != null && !r.Incomplete) Report(r.Root, r.Target, r.IsSet, r.UsedBefore, r.UsedNow, r.Total, r.Since);
                        // a copy of it from earlier in this session is out of date now: Overview opens the saved one
                        if (r != null) AppState.I.Forget(info.Target);
                    }
                    CheckedAt[info.Target] = DateTime.Now;
                    done++;
                }
                if (_stopped)
                    foreach (var info in targets) CheckedAt[info.Target] = DateTime.Now;
                _lastCheckCount = done;
                if (done > 0)
                {
                    UpdateTip();
                    if (Application.Current.MainWindow is MainWindow mw && mw.IsVisible) mw.RefreshOverview();
                    else MainWindow.TrimWorkingSet();
                }
            }
            catch (Exception ex) { App.WriteCrash("background check", ex); }
            finally { _checking = false; }
        }

        public sealed class CheckResult
        {
            public string Root = "", How = "", Target = "";
            public long UsedBefore, UsedNow, Total;
            public TimeSpan Since;
            public bool IsSet;   // drives and folders scanned together: the figures are what was scanned, not a drive's used space
            public bool Incomplete;   // a set with a drive missing before or now: no alert from its totals
        }

        /// <summary>What a check compares: the drive's used space, or for a set what was scanned.</summary>
        static long Measure(FileTree t) => t.IsSet ? t.FullIndex.Alloc[t.Root] : t.VolumeTotalBytes - t.VolumeFreeBytes;

#if TESTS   // the developer copy only: tests and checks use it
        /// <summary>The last scan, checked without the window (the tests, and the tray test).</summary>
        public static CheckResult CheckWithoutWindow() => CheckWithoutWindow(LastSaved(), CancellationToken.None, lowPriority: true);
#endif

        /// <summary>
        /// A saved scan, brought up to date and saved again, and recorded in the growth history - all without the
        /// window, and with <paramref name="lowPriority"/> at background priority (the check yields its processor time
        /// and disk reads to whatever the user is doing; it applies to the whole process, so only while the window is
        /// closed).  Nothing of it stays in memory afterwards.  Null when there is nothing to check or it was stopped.
        /// </summary>
        public static CheckResult CheckWithoutWindow(ScanCache.Info info, CancellationToken ct, bool lowPriority, ScanProgress progress = null, bool scheduled = false)
        {
            if (info == null) return null;
            progress ??= new ScanProgress();
            using var history = new ScanHistory(scheduled ? ScanHistory.Scheduled : "Background drive check", info.Target);
            bool background = lowPriority && SetBackgroundMode(true);
            try
            {
#if TESTS
                while (HoldChecksForTest && progress.Pause?.Paused == true && !ct.IsCancellationRequested) Thread.Sleep(20);   // (a small folder is read before it could be paused)
                ct.ThrowIfCancellationRequested();
#endif
                var r = new CheckResult { Root = info.RootPath, Target = info.Target, IsSet = info.IsSet };
                // Older drive indexes remember which folder was originally selected.
                // A scheduled drive check still covers the drive the user scheduled.
                var opts = Settings.Current.ScanOptionsFor(!scheduled && !string.IsNullOrEmpty(info.RequestedPath)
                    ? info.RequestedPath : info.Target);
                opts.HistoryName = null;   // one record includes opening the saved scan, the check and any full-scan fallback
                opts.Background = true;   // nobody waits for a check: the window comes first
                FileTree fresh;
                string note = null;
                if (info.IsSet)
                {
                    opts.UseSavedDriveIndex = opts.KeepRefreshState && Settings.Current.ReopenLastScan;
                    opts.KeepRefreshState = opts.UseSavedDriveIndex;
                    // The previous total comes from the last snapshot with every folder present.
                    var last = Snapshots.Enabled ? Snapshots.List(info.Target).OrderBy(s => s.Taken).LastOrDefault() : null;
                    fresh = ScanEngine.Scan(opts, progress, ct);
                    r.How = "scanned again";
                    r.UsedBefore = last?.TotalAlloc ?? 0;
                    r.Incomplete = last == null || fresh.MissingParts.Length > 0;
                    r.Since = fresh.ScannedAt - (last?.Taken ?? info.ScannedAt);
                }
                else if (string.IsNullOrEmpty(info.File))
                {
                    // a drive of the schedule that was never scanned: its first scan, with nothing to compare it with
                    fresh = ScanEngine.Scan(opts, progress, ct);
                    r.How = "scanned for the first time";
                    r.Incomplete = true;
                }
                else if (info.JournalId == 0 && !string.IsNullOrEmpty(info.Method))
                {
                    // Without a journal the saved tree cannot be refreshed. Its fixed header
                    // already has the old usage. Never inflate a second tree just for that figure.
                    r.UsedBefore = info.UsedBytes;
                    r.How = "scanned again";
                    fresh = ScanEngine.Scan(opts, progress, ct);
                    r.Since = fresh.ScannedAt - info.ScannedAt;
                }
                else
                {
                    FileTree t = null;
                    try { t = ScanCache.Load(info.File, Settings.Current.RecentDays); }
                    catch (Exception ex) when (ScanCache.UnreadableCache(ex)) { }   // damaged, by a power cut say: scanned again whole
                    r.UsedBefore = t == null ? info.UsedBytes : Measure(t);
                    fresh = null;
                    if (t != null && ((opts.KeepRefreshState && t.Mft != null) || (t.FileId != null && t.JournalId != 0)))
                        fresh = ScanEngine.Refresh(t, opts, progress, ct, out _);
                    r.How = fresh == null ? "scanned again" : ReferenceEquals(fresh, t) ? "nothing had changed" : "updated";
                    if (fresh != null) note = (ReferenceEquals(fresh, t) ? "No changes found." : fresh.RefreshNote) + Environment.NewLine;
                    if (fresh == null) fresh = ScanEngine.Scan(opts, progress, ct);
                    // nothing had changed: the scan is still right, as of now - so it is saved with this time and the growth
                    // history gets a point for it (a few bytes) instead of a gap
                    if (ReferenceEquals(fresh, t)) t.ScannedAt = DateTime.Now;
                    r.Since = fresh.ScannedAt - info.ScannedAt;
                }
                fresh.FromCache = false;
                ScanCache.TrySave(fresh);
                Snapshots.TrySave(fresh);
                r.UsedNow = Measure(fresh);
                r.Total = fresh.VolumeTotalBytes;
                history.Finish(fresh.MissingParts.Length > 0 ? "Partial" : "Completed", note + ScanHistory.Summary(fresh));
                LastCheck = $"{DateTime.Now:HH:mm}: {r.Root} {r.How}";
                return r;
            }
            catch (OperationCanceledException) { history.Finish("Stopped", progress.Phase); return null; }
            catch (ScanUnavailableException ex)
            {
                history.Finish("Unavailable", ex.Message);
                LastCheck = $"{DateTime.Now:HH:mm}: {ScanSet.Label(info.Target)} unavailable";
                return null;
            }
            catch (Exception ex) { history.Finish("Failed", ex.Message); throw; }
            finally
            {
                if (background) SetBackgroundMode(false);
                Snapshots.TrimStateCache();
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
            }
        }

        static string _lastAlertScan;   // what the last notification was about (a click opens its growth)

        static void Report(string root, string target, bool set, long usedBefore, long usedNow, long total, TimeSpan since)
        {
            long alert = Settings.Current.AlertGB > 0 ? (long)Settings.Current.AlertGB << 30 : 0;
            string text = set ? BackgroundSchedule.AlertScanned(root, usedBefore, usedNow, alert, since, Words.Get)
                              : BackgroundSchedule.Alert(root, usedBefore, usedNow, total, alert, since, Settings.Current.LowSpacePercent, Words.Get);
            if (text == null || _tray == null) return;
            (_lastAlertPage, _lastAlertScan) = ("changes", target);
            _tray.Notify("SpaceTide", text + " " + Words.Get("Click to see which folders grew."));
        }

        /// <summary>A notification from the icon (nothing when there is no icon).</summary>
        public static void Notify(string text)
        {
            (_lastAlertPage, _lastAlertScan) = (null, null);
            _tray?.Notify("SpaceTide", text);
        }

        // ------------------------------------------------------------------ priority

        const uint PROCESS_MODE_BACKGROUND_BEGIN = 0x00100000, PROCESS_MODE_BACKGROUND_END = 0x00200000;

        /// <summary>Lowers (or restores) the whole process's processor, disk and memory priority.</summary>
        static bool SetBackgroundMode(bool on)
        {
            try { return SetPriorityClass(GetCurrentProcess(), on ? PROCESS_MODE_BACKGROUND_BEGIN : PROCESS_MODE_BACKGROUND_END); }
            catch { return false; }
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr process, uint priority);
    }
}
