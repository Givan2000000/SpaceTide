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
    /// SpaceTide between uses: an icon in the notification area (unless the user wants none), checks that bring the
    /// last scan up to date every few hours and add it to the growth history, a word when a drive gets full or grew a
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

        /// <summary>The app is really ending (Exit in the menu, a restart as administrator, Windows signing out).</summary>
        public static bool Exiting { get; set; }

        /// <summary>Closing the window leaves the app running in the notification area.</summary>
        public static bool KeepsRunning => !Settings.Disabled && App.OneMore == null && (Settings.Current.TrayMode || _once);

        /// <summary>The icon is there whenever SpaceTide runs, with its window open too; without a window it always is.</summary>
        static bool ShowsIcon => KeepsRunning || !Settings.Disabled && App.OneMore == null && Settings.Current.ShowTrayIcon;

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
            if (app == null || Settings.Disabled || Exiting || App.OneMore != null) return;
            if (KeepsRunning)
            {
                ShowIcon();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }
            else
            {
                if (!ShowsIcon) Stop();
                else if (_tray == null) app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowIcon));   // (at the start the window comes first)
                app.ShutdownMode = app.MainWindow != null && app.MainWindow.IsVisible ? ShutdownMode.OnMainWindowClose : ShutdownMode.OnLastWindowClose;
            }
            _nextCheck = default;
            NtfsMftScanner.SaveEveryIndex = !Settings.Current.Schedule.IsOff;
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
            WatchSpace();
            SetStartWithWindows(Settings.Current.TrayMode && Settings.Current.StartInTray, startupChanged);
        }

        static bool _look;

        /// <summary>A tick right at the time, or in a minute when that is sooner: in steps of a minute it would come up to a minute late.</summary>
        static void TickAt(DateTime next, DateTime now) =>
            _timer.Interval = TimeSpan.FromSeconds(Math.Max(1, Math.Min(60, Math.Ceiling((next - now).TotalSeconds))));

        static void ShowIcon()
        {
            var app = Application.Current;
            if (_tray != null || app == null || Exiting || !ShowsIcon) return;
            _tray = new TrayIcon();
            _tray.Clicked += () => ShowMain();
            _tray.NotificationClicked += () => ShowMain();
            _tray.MenuRequested += ShowMenu;
            _tray.Hovered += Hovered;
            UpdateTip();
            ShowSign();
            app.Exit += (s, e) => Stop();
        }

        static void Stop()
        {
            _tray?.Dispose();
            _tray = null;
        }

        // ------------------------------------------------------------------ window

        /// <summary>
        /// Shows the window (making it if the app started in the notification area), optionally on a page, and
        /// optionally with a saved scan other than the last one (the one an alert was about).
        /// </summary>
        /// <param name="scanTarget">scanned anew</param>
        /// <param name="drive">what fills it: its scan, or one is made</param>
        public static async void ShowMain(string view = null, string scan = null, string scanTarget = null, string settingsCategory = null, string explorerItem = null, bool reviewBin = false, string drive = null, string settingsCard = null)
        {
            var app = Application.Current;
            // a check started while the window was closed lowered the whole process, the window with it: it goes on at
            // the usual priority now (ending it twice, here and after the check, does no harm)
            SetBackgroundMode(false);
            // the Recycle Bin has a small window of its own, unless the open window works on something: then it waits its turn there
            if (reviewBin && !(app.MainWindow is MainWindow { IsClosed: false, Works: true }))
            {
                await BinWindow.Run(app.MainWindow is MainWindow { IsClosed: false } open ? open : null);
                return;
            }
            if (!(app.MainWindow is MainWindow w) || w.IsClosed)
            {
                Core.Region.FollowWindows();   // no window was there to hear of a change
                w = explorerItem != null ? new MainWindow(null, null, explorerItem) : new MainWindow(scanTarget == null ? Array.Empty<string>() : new[] { "--scan", scanTarget });
                app.MainWindow = w;
                w.Show();
                if (drive != null)
                {
                    await w.WhenSettled();
                    if (!w.IsClosed) await w.OpenLocations("explore", drive);
                }
            }
            else
            {
                var opening = w.ShowFromTray();
                if (reviewBin)
                {
                    await opening;
                    if (!w.IsClosed && w.IsEnabled) await w.GetView<Views.CleanupView>("clean").ReviewBin();
                }
                else if (explorerItem != null)
                {
                    await opening;
                    if (!w.IsClosed) await w.OpenExplorerItem(explorerItem);
                }
                else if (scanTarget != null)
                {
                    await opening;
                    if (!w.IsClosed) await w.OpenExplorerFolder(scanTarget);
                }
                else if (drive != null)
                {
                    await opening;
                    if (!w.IsClosed) await w.OpenLocations("explore", drive);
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
            if (settingsCard != null) w.GetView<Views.SettingsView>("settings").ShowCard(settingsCategory, settingsCard);
            else if (settingsCategory != null) w.GetView<Views.SettingsView>("settings").ShowCategory(settingsCategory);
        }

        /// <summary>Ends the app for real.</summary>
        public static async void Exit()
        {
            if (Exiting) return;
            Exiting = true;
            if (Application.Current.MainWindow is MainWindow main && !main.IsClosed) await main.AskLinuxOnExit();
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

        internal static bool SameTarget(string a, string b) => string.Equals((a ?? "").TrimEnd('\\'), (b ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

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
                var chosen = settings.ScheduleVolumes.Keys.ToArray().OrderBy(c => c).Where(settings.WatchesDrive).Select(letter => letter + @":\")
                    .Concat(settings.SchedulePlaces.Where(place => !Wsl.Touches(place.Target) && place.Connected()).Select(place => place.Target)).ToList();
                // (what another one has in it is not read twice)
                bool Within(string target, string other) => !SameTarget(target, other) &&
                    ScanSet.Parts(target).All(part => ScanSet.Parts(other).Any(outer => ScanSet.Contains(outer, part)));
                foreach (string target in chosen.Where(target => !chosen.Any(other => Within(target, other)))) result.Add(SavedOr(target));
                return result;
            }
            void AddDrive(string root)
            {
                // (also not one that is scanned with a set, as This PC does: it would be read twice)
                if (result.Any(i => ScanSet.Parts(i.Target).Any(part => SameTarget(part, root)))) return;
                result.Add(SavedOr(root));
            }
            ScanCache.Info SavedOr(string target) => all.FirstOrDefault(i => SameTarget(i.Target, target)) ?? NeverScanned(target);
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

        static ScanCache.Info NeverScanned(string target) => ScanSet.IsSet(target)
            ? new ScanCache.Info { RootPath = ScanSet.Parts(target)[0], RequestedPath = target }
            : new ScanCache.Info { RootPath = target, VolumeRoot = System.IO.Path.GetPathRoot(target) };

        static List<VolumeInfo> _drives;
        static DateTime _drivesAt;
        static uint _driveLetters;

        /// <summary>Checking the letters once a minute does not wake sleeping disks. Ask the drives themselves
        /// every quarter of an hour, or sooner when one arrived, disappeared or was still waking up.</summary>
        internal static IReadOnlyList<VolumeInfo> Drives()
        {
            uint letters = Core.Native.GetLogicalDrives();
            if (_drives == null || letters != _driveLetters || _drives.Exists(drive => drive.Waits) || (DateTime.Now - _drivesAt).Duration().TotalMinutes >= 15)
            {
                _drives = DriveWatch.List();
                _driveLetters = letters;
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
            var last = Ahead(i.CheckedAt) ? DateTime.MinValue : i.CheckedAt;
            if (CheckedAt.TryGetValue(i.Target, out var c) && c > last && !Ahead(c)) last = c;
            if ((schedule.Kind != ScheduleKind.Every || string.IsNullOrEmpty(i.File)) && since > last && !Ahead(since)) last = since;
            return schedule.NextDue(last, now);
        }

        public sealed class CheckResult
        {
            public string Root = "", How = "", Target = "";
            public long UsedBefore, UsedNow, Total;
            public TimeSpan Since;
            public bool IsSet;   // drives and folders scanned together: the figures are what was scanned, not a drive's used space
            public bool Incomplete;   // a set with a drive missing before or now: no alert from its totals
            internal List<(string Drive, long Before, long Now, long Total)> Drives;   // the drives of a set: each can fill up
        }

        /// <summary>The drives of a set that were scanned now, with their used space before (0: not known) and now.</summary>
        internal static List<(string Drive, long Before, long Now, long Total)> DrivesIn(FileTree set, Func<string, long> before)
        {
            var t = set.FullIndex;
            if (!t.IsSet) return null;
            return t.Parts.Where(part => ScanSet.IsDriveRoot(part) && !t.MissingParts.Any(missing => SameTarget(missing, part)))
                .Select(part => (part, t.Capacity(t.FindByPath(part)))).Where(drive => drive.Item2.Total > 0)
                .Select(drive => (drive.part, before(drive.part), drive.Item2.Total - drive.Item2.Free, drive.Item2.Total)).ToList();
        }

        static long UsedOf(FileTree set, string part) => set.FullIndex.PartUsedBytes != null && set.FullIndex.PartUsedBytes.TryGetValue(part, out long used) ? used : 0;

        /// <summary>What a check compares: the drive's used space, or for a set what was scanned.</summary>
        static long Measure(FileTree t) => t.IsSet ? t.FullIndex.Alloc[t.Root] : t.VolumeTotalBytes - t.VolumeFreeBytes;

#if TESTS   // the developer copy only: tests and checks use it
        /// <summary>How long the steps of a check took (--test-background).</summary>
        internal static readonly List<string> Steps = new List<string>();

        /// <summary>The last scan, checked without the window (the tests, and the tray test).</summary>
        public static CheckResult CheckWithoutWindow() => CheckWithoutWindow(LastSaved(), CancellationToken.None, lowPriority: true);
#endif

        [Conditional("TESTS")]
        static void Step(Stopwatch clock, string what)
        {
#if TESTS
            Steps.Add($"{what} {clock.ElapsedMilliseconds:N0} ms");
            clock.Restart();
#endif
        }

        /// <summary>
        /// A saved scan, brought up to date and saved again, and recorded in the growth history - all without the
        /// window, and with <paramref name="lowPriority"/> at background priority (the check yields its processor time
        /// and disk reads to whatever the user is doing; it applies to the whole process, so only while the window is
        /// closed).  Nothing of it stays in memory afterwards.  Null when there is nothing to check or it was stopped.
        /// </summary>
        public static CheckResult CheckWithoutWindow(ScanCache.Info info, CancellationToken ct, bool lowPriority, ScanProgress progress = null, bool scheduled = false, bool mayWait = false)
        {
            if (info == null) return null;
            progress ??= new ScanProgress();
            using var history = new ScanHistory(scheduled ? ScanHistory.Scheduled : "Background drive check", info.Target);
            if (lowPriority) InBackground(1);
            var clock = Stopwatch.StartNew();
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
                FileTree fresh, before = null;
                string note = null;
                // (what was found since the saved scan was written has been told: the next word is about what comes after)
                var recorded = info.CheckedAt > info.ScannedAt && !info.IsSet ? Snapshots.List(info.Target).FirstOrDefault() : null;
                opts.UseSavedDriveIndex = opts.KeepRefreshState && Settings.Current.ReopenLastScan;
                if (info.IsSet)
                {
                    opts.KeepRefreshState = opts.UseSavedDriveIndex;
                    // The previous total comes from the last snapshot with every folder present.
                    var last = Snapshots.Enabled ? Snapshots.List(info.Target).OrderBy(s => s.Taken).LastOrDefault() : null;
                    var used = !Snapshots.Enabled ? new Dictionary<string, long>()
                        : ScanSet.Parts(info.Target).ToDictionary(part => part, part => Snapshots.List(part).FirstOrDefault()?.UsedBytes ?? 0, StringComparer.OrdinalIgnoreCase);
                    fresh = ScanEngine.Scan(opts, progress, ct);
                    r.Drives = DrivesIn(fresh, part => used.TryGetValue(part, out long bytes) ? bytes : 0);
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
                else if (info.JournalId == 0 && !string.IsNullOrEmpty(info.Method) && !ScanCache.ListsFromStart(info))
                {
                    // Without a journal the saved tree cannot be refreshed (the scan opens the index of a hard disk itself). Its fixed header
                    // already has the old usage. Never inflate a second tree just for that figure.
                    r.UsedBefore = info.UsedBytes;
                    r.How = "scanned again";
                    fresh = ScanEngine.Scan(opts, progress, ct);
                    before = opts.Opened;
                    if (before != null) r.How = ReferenceEquals(before, fresh) ? "nothing had changed" : fresh.RefreshNote != null ? "updated" : r.How;
                    opts.Opened = null;
                    r.Since = fresh.ScannedAt - info.ScannedAt;
                }
                else
                {
                    FileTree t = null;
                    try { t = before = ScanCache.Load(info.File, Settings.Current.RecentDays); }
                    catch (Exception ex) when (ScanCache.UnreadableCache(ex)) { }   // damaged, by a power cut say: scanned again whole
                    Step(clock, "opened");
                    r.UsedBefore = t == null ? info.UsedBytes : Measure(t);
                    fresh = null;
                    string why = null;
                    if (t != null && !ScanEngine.FastScanDue(t, opts.Method) && ((opts.KeepRefreshState && t.Mft != null) || t.ChecksByListing))
                        fresh = ScanEngine.Refresh(t, opts, progress, ct, out why);
                    if (fresh == null) Step(clock, "in full, for " + (why ?? "it cannot be checked"));
                    r.How = fresh == null ? "scanned again" : ReferenceEquals(fresh, t) ? "nothing had changed" : "updated";
                    if (fresh != null) note = ScanHistory.Found(fresh, ReferenceEquals(fresh, t));
                    if (fresh == null) fresh = ScanEngine.Scan(opts, progress, ct);
                    // nothing had changed: the scan is still right, as of now - so it is saved with this time and the growth
                    // history gets a point for it (a few bytes) instead of a gap
                    if (ReferenceEquals(fresh, t)) t.ScannedAt = DateTime.Now;
                    r.Since = fresh.ScannedAt - info.ScannedAt;
                }
                fresh.FromCache = false;
                if (recorded?.UsedBytes > 0) (r.UsedBefore, r.Since) = (recorded.UsedBytes, fresh.ScannedAt - recorded.Taken);
                Step(clock, r.How);
                Snapshots.TrySave(fresh, before);   // (first: it may compare with the scan that is still saved)
                before = null;
                Step(clock, "recorded");
                // (not inside Step, which the released program does not have)
                bool later = mayWait && ScanCache.SaveOrWait(fresh);
                if (!mayWait) ScanCache.TrySave(fresh);
                Step(clock, later ? "saved later" : "saved");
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
                if (lowPriority) InBackground(-1);
                Snapshots.TrimStateCache();
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
            }
        }

        static int _low;

        /// <summary>Several checks can run side by side: the usual priority comes back with the last of them.</summary>
        static void InBackground(int more)
        {
            lock (PriorityGate)
            {
                _low += more;
                if (more > 0 ? _low == 1 : _low == 0) SetBackgroundMode(more > 0);
            }
        }

        /// <summary>A notification from the icon (nothing when there is no icon).</summary>
        public static void Notify(string text) => _tray?.Notify("SpaceTide", text);

        // ------------------------------------------------------------------ priority

        const uint IdlePriorityClass = 0x40;
        const int ProcessIoPriority = 33, ProcessPagePriority = 39;
        static readonly object PriorityGate = new object();
        static (uint Class, int Io, int Page) _usualPriority;   // what the process had before; no class: it still has it

        /// <summary>Lowers (or restores) the whole process's processor, disk and memory priority.  Each on its own:
        /// Windows' background mode for a whole process also holds it to 32 MB of memory, and a scan of a full drive
        /// then takes ten times as long and keeps all processors busy fetching its own memory back.</summary>
        internal static bool SetBackgroundMode(bool on)
        {
            lock (PriorityGate)
            {
                if (on == (_usualPriority.Class != 0)) return false;
                var process = GetCurrentProcess();
                if (!on)
                {
                    var (usual, io, page) = _usualPriority;
                    _usualPriority = default;
                    NtSetInformationProcess(process, ProcessIoPriority, ref io, sizeof(int));
                    NtSetInformationProcess(process, ProcessPagePriority, ref page, sizeof(int));
                    return SetPriorityClass(process, usual);
                }
                uint before = GetPriorityClass(process);
                int usualIo = 2, usualPage = 5, lowest = 0, low = 1;   // (Windows' normal ones, should it not tell)
                if (before == 0 || !SetPriorityClass(process, IdlePriorityClass)) return false;
                if (NtQueryInformationProcess(process, ProcessIoPriority, out int was, sizeof(int), IntPtr.Zero) == 0) usualIo = was;
                if (NtQueryInformationProcess(process, ProcessPagePriority, out was, sizeof(int), IntPtr.Zero) == 0) usualPage = was;
                NtSetInformationProcess(process, ProcessIoPriority, ref lowest, sizeof(int));
                NtSetInformationProcess(process, ProcessPagePriority, ref low, sizeof(int));
                _usualPriority = (before, usualIo, usualPage);
                return true;
            }
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern uint GetPriorityClass(IntPtr process);
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr process, uint priority);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr process, int kind, out int value, int size, IntPtr read);
        [DllImport("ntdll.dll")] static extern int NtSetInformationProcess(IntPtr process, int kind, ref int value, int size);

#if TESTS
        /// <summary>The process's priorities as Windows has them: processor, disk, memory.</summary>
        internal static (uint Class, int Io, int Page) PriorityForTest()
        {
            var process = GetCurrentProcess();
            NtQueryInformationProcess(process, ProcessIoPriority, out int io, sizeof(int), IntPtr.Zero);
            NtQueryInformationProcess(process, ProcessPagePriority, out int page, sizeof(int), IntPtr.Zero);
            return (GetPriorityClass(process), io, page);
        }
#endif
    }
}
