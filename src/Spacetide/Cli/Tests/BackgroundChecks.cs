using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>
    /// The background checks without clicking anything: the scheduling and alert rules (part of --fixtures),
    /// a real check of a saved scan with nothing on screen (--test-background), and the notification-area icon
    /// being added and removed again (--test-tray).
    /// </summary>
    static class BackgroundChecks
    {
        /// <summary>The rules: when a check is due, and what is worth an alert.</summary>
        public static void Rules(StringBuilder sb, Action<bool, string> check)
        {
            sb.AppendLine("-- background checks: schedule and alerts --");
            var now = new DateTime(2026, 11, 23, 12, 0, 0);
            ScanSchedule Every(int hours) => new ScanSchedule { Kind = hours > 0 ? ScheduleKind.Every : ScheduleKind.Off, Hours = hours };
            check(Every(0).NextDue(now.AddHours(-1), now) == null, "checks off: never due");
            check(Every(6).NextDue(now.AddHours(-2), now) == now.AddHours(4), "6-hourly, last scan 2 h ago: due in 4 h");
            check(Every(6).NextDue(now.AddHours(-30), now) == now, "6-hourly, PC was off for a day: due now, not 4 checks in a row");
            check(Every(1).NextDue(now.AddHours(5), now) == now.AddHours(1), "a last scan in the future (clock put back) counts as now");
            check(Every(1).NextDue(now.AddMinutes(-59), now) == now.AddMinutes(1), "hourly: due one hour after the last scan, to the minute");

            // a time of day, days of the week, a day of the month ("now" is a Monday, at noon)
            DateTime On(int month, int day, int hour, int minute = 0, int year = 2026) => new DateTime(year, month, day, hour, minute, 0);
            var daily = new ScanSchedule { Kind = ScheduleKind.Daily, Minute = 2 * 60 + 30 };
            check(daily.NextDue(now.AddHours(-1), now) == On(11, 24, 2, 30) && daily.NextDue(On(11, 23, 2, 30).AddSeconds(40), now) == On(11, 24, 2, 30),
                "daily at 02:30: after a scan this morning - at 11:00, or the scheduled one itself - due tomorrow at 02:30");
            check(new ScanSchedule { Kind = ScheduleKind.Daily, Minute = 18 * 60 }.NextDue(now.AddHours(-1), now) == On(11, 23, 18), "daily at 18:00, at noon: due today at 18:00");
            check(daily.NextDue(On(11, 20, 9), now) == now, "daily, the PC off for three days: due now, once - not three times");
            var weekly = new ScanSchedule { Kind = ScheduleKind.Weekly, Days = 1 << 2 | 1 << 6, Minute = 60 };
            check(weekly.NextDue(now, now) == On(11, 25, 1) && weekly.NextDue(On(11, 25, 1).AddSeconds(5), On(11, 25, 9)) == On(11, 29, 1),
                "weekly on Wednesdays and Sundays at 01:00: on a Monday due on Wednesday, and after that one on Sunday");
            check(new ScanSchedule { Kind = ScheduleKind.Weekly, Days = 1, Minute = 9 * 60 }.NextDue(now, now) == On(11, 30, 9), "weekly on Mondays at 09:00, on a Monday at noon: next Monday");
            check(new ScanSchedule { Kind = ScheduleKind.Weekly, Days = 0 }.NextDue(now, now) == null, "a week with no day ticked: never due");
            var monthly = new ScanSchedule { Kind = ScheduleKind.Monthly, Day = 31, Minute = 3 * 60 };
            check(monthly.NextDue(now, now) == On(11, 30, 3) && monthly.NextDue(On(11, 30, 3).AddSeconds(1), On(12, 1, 0)) == On(12, 31, 3),
                "monthly on the 31st at 03:00: in November its last day, the 30th; then the 31st of December");
            check(new ScanSchedule { Kind = ScheduleKind.Monthly, Day = 29, Minute = 0 }.NextDue(On(2, 1, 0, 0, 2027), On(2, 1, 0, 0, 2027)) == On(2, 28, 0, 0, 2027),
                "monthly on the 29th, in a February of 28 days: the 28th");
            // as the settings file keeps it, as it is typed, and in words
            string[] kept = { "off", "every 6", "daily 02:30", "weekly 68 01:00", "monthly 31 03:00" };
            check(kept.All(k => ScanSchedule.Parse(k).ToString() == k) && weekly.ToString() == kept[3] && ScanSchedule.Parse("nonsense").IsOff && ScanSchedule.Parse("every 0").IsOff &&
                  ScanSchedule.Parse("daily 99:99").ToString() == "daily 02:00" && ScanSchedule.Parse(null).IsOff,
                "a schedule is read back from the settings file as it was written (" + string.Join(" / ", kept) + "); a damaged line is off, or the usual time");
            check(ScanSchedule.ParseTime("2:30") == 150 && ScanSchedule.ParseTime("02.30") == 150 && ScanSchedule.ParseTime("0230") == 150 && ScanSchedule.ParseTime("730") == 450 &&
                  ScanSchedule.ParseTime("14") == 840 && ScanSchedule.ParseTime("24:00") < 0 && ScanSchedule.ParseTime("12:60") < 0 && ScanSchedule.ParseTime("soon") < 0 && ScanSchedule.ParseTime("") < 0,
                "a time is taken as typed - 2:30, 02.30, 0230, 730, 14 - and what is not a time is refused");
            check(ScanSchedule.ParseTime("\u0661\u0662\u0663\u0660") < 0 && ScanSchedule.ParseTime("12a") < 0, "a time typed in the digits of another script is refused, not an error");
            check(Every(6).Describe() == "every 6 hours" && RegionFixtures.In("de-DE", () => daily.Describe()) == "every day at 02:30" &&
                  RegionFixtures.In("de-DE", () => weekly.Describe()) == "on Wed, Sun at 01:00" && RegionFixtures.In("en-US", () => weekly.Describe()) == "on Sun, Wed at 1:00 AM" && monthly.Describe().StartsWith("on day 31 of each month"),
                "a schedule says itself in words, with the region's clock and week: " + weekly.Describe() + "; " + monthly.Describe());
            long gb = 1L << 30, total = 500 * gb;
            var day = TimeSpan.FromHours(24);
            check(BackgroundSchedule.Grew("C:", 400 * gb, 406 * gb, 5 * gb, day) != null, "grew 6 GB with a 5 GB limit: told");
            check(BackgroundSchedule.Grew("C:", 400 * gb, 404 * gb, 5 * gb, day) == null, "grew 4 GB with a 5 GB limit: quiet");
            check(BackgroundSchedule.Grew("C:", 400 * gb, 300 * gb, 5 * gb, day) == null, "shrank: never an alert");
            check(BackgroundSchedule.Grew("C:", 300 * gb, 360 * gb, 0, day) == null, "growth off: quiet even after 60 GB");
            check(BackgroundSchedule.Grew("C:", 0, 455 * gb, 5 * gb, day) == null, "no earlier figure (a folder scan): quiet");
            string text = BackgroundSchedule.Grew("D:", 100 * gb, 112 * gb, 5 * gb, TimeSpan.FromHours(6)) ?? "";
            check(text == "D: grew by 12.0 GB in 6 hours.", "the alert says the drive, the growth and the time: " + text);

            // free space, as it is looked at again and again
            var alerts = new Settings();
            string Looks(params double[] free) => string.Concat(free.Select(left => alerts.TellsOf("drive", (long)(left * gb), total) ? "!" : "."));
            check(Looks(200, 51, 50, 49.9, 49, 48, 30) == "...!...", "crossing into the last tenth: told once, at once, never at equality and not again at every look");
            check(Looks(55, 49, 59, 40) == "...." && Looks(60, 49) == ".!", "a drive right at the limit is not told of again and again: only after it had a fifth more room than that");
            check(Looks(13, 12.4, 12, 5, 0) == ".!...", "once more when less than a quarter of the limit is left");
            check(Looks(14, 12, 16, 12) == "...!", "... and again only after it had room for that");
            check(Looks(400, 3, 2) == ".!.", "from much room to nearly nothing: one alert, not two");
            check(alerts.TellsOf("another", 49 * gb, total) && !alerts.TellsOf("another", 48 * gb, total), "each drive has its own");
            alerts = new Settings { LowSpacePercent = 20 };
            check(Looks(100, 99, 98) == ".!.", "a custom free space threshold warns once on crossing, never at equality or while already low");
            alerts = new Settings { LowSpacePercent = 5 };
            check(Looks(99, 26, 25, 24.9) == "...!", "... a smaller one later");
            alerts = new Settings { LowSpaceGB = 10 };
            check(Looks(49, 10, 9.9) == "..!" && alerts.LowSpaceOf(8000 * gb) == 10 * gb && alerts.LowSpaceOf(20 * gb) == 4 * gb, "a size in place of a share, which is a fifth of a small drive at the most");
            check(SpaceWatch.Limit(long.MaxValue, 20, 0) > long.MaxValue / 6 && SpaceWatch.Limit(1000, 15, 0) == 150 && SpaceWatch.Limit(0, 10, 0) == 0, "the limit of a drive of any size");
            Look(check);
            check(TimerGoesOnUnderTip(), "a tooltip left open does not stop the program's timers");
            LowersWithoutLosingMemory(check);

            string name = @"Local\Spacetide.Fixture." + Guid.NewGuid();
            using (var first = SingleInstance.TryClaim(name))
            using (var second = SingleInstance.TryClaim(name))
                check(first != null && second == null, "only the first window or tray start gets the instance");
            using (var next = SingleInstance.TryClaim(name))
                check(next != null, "after the instance exits, the next start can open a window");
            Mutex Elsewhere()
            {
                Mutex claimed = null;
                var thread = new Thread(() => claimed = SingleInstance.TryClaim(name));
                thread.Start();
                thread.Join();
                return claimed;
            }
            using (var held = Elsewhere())
            using (var next = SingleInstance.TryClaim(name))
            using (var third = Elsewhere())
                check(held != null && next != null && third == null, "an instance that ended while Windows still holds it keeps no start waiting, and one start takes its place");
            using (var older = new Mutex(false, name))
            using (var next = SingleInstance.TryClaim(name))
                check(next == null, "an older version that runs is left its place");

            // the drives a scan of "all drives" takes: only local ones are asked about themselves (a network drive
            // whose server is off would hold the window until Windows gives up on it)
            var local = ScanSet.LocalDrives();
            string system = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
            check(local.All(v => v.IsLocal && v.IsReady) && local.Any(v => string.Equals(v.Root, system, StringComparison.OrdinalIgnoreCase)),
                "the local drives are local, and the system drive is among them: " + string.Join(", ", local.Select(v => v.Letter + ":")));
        }

        /// <summary>A timer is late, as in any busy moment, when a tooltip opens and starts the timer that closes it.</summary>
        static void LowersWithoutLosingMemory(Action<bool, string> check)
        {
            var before = BackgroundTasks.PriorityForTest();
            var memory = new byte[256 << 20];
            long held;
            bool lowered = BackgroundTasks.SetBackgroundMode(true), again = BackgroundTasks.SetBackgroundMode(true);
            var during = BackgroundTasks.PriorityForTest();
            try
            {
                for (int i = 0; i < memory.Length; i += 4096) memory[i] = 1;
                using var process = Process.GetCurrentProcess();
                held = process.WorkingSet64;
            }
            finally { BackgroundTasks.SetBackgroundMode(false); }
            BackgroundTasks.SetBackgroundMode(false);
            GC.KeepAlive(memory);
            check(lowered && !again && during == (0x40u, 0, 1), $"a check with the window closed gives way: processor, disk and memory priority {during}");
            check(held >= memory.Length, $"it keeps the memory it works with ({held >> 20} MB held of {memory.Length >> 20} MB in use)");
            check(BackgroundTasks.PriorityForTest() == before, $"afterwards the priorities are as before, {before}");
        }

        /// <summary>A look at the free space of this PC's drives.</summary>
        static void Look(Action<bool, string> check)
        {
            string system = Path.GetPathRoot(Environment.SystemDirectory);
            var asked = new List<string>();
            var all = SpaceWatch.Look((id, disk) => { asked.Add(id); return true; });
            var its = all.Find(drive => drive.Root == system);
            var windows = new DriveInfo(system);
            check(its != null && its.Disk && its.Total == windows.TotalSize && Math.Abs(its.Free - windows.TotalFreeSpace) < 5L << 30 && all.All(drive => drive.Id.StartsWith(@"\\?\Volume{") && drive.Free <= drive.Total) &&
                  asked.SequenceEqual(all.Select(drive => drive.Id)) && all.Select(drive => drive.Letter).SequenceEqual(VolumeInfo.LocalLetters().Where(letter => VolumeInfo.VolumeName(letter) != null)),
                "the free space of each drive as Windows has it: " + string.Join(", ", all.Select(drive => drive.Root + " " + Format.Bytes(drive.Free) + " of " + Format.Bytes(drive.Total))));
            var none = SpaceWatch.Look((id, disk) => false);
            check(none.Count == all.Count && none.All(drive => drive.Total == 0), "a drive that is not watched is not asked");
        }

        static bool TimerGoesOnUnderTip()
        {
            bool went = false;
            var thread = new Thread(() =>
            {
                var late = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1) };
                late.Tick += (s, e) => went = true;
                var tip = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ToolTipService.GetShowDuration(new Button())) };
                late.Start();
                Thread.Sleep(50);
                tip.Start();
                var end = System.Diagnostics.Stopwatch.StartNew();
                while (!went && end.ElapsedMilliseconds < 1000)
                {
                    Thread.Sleep(10);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.SystemIdle);   // (lets the messages of timers in)
                }
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return went;
        }

        /// <summary>
        /// A saved scan of <paramref name="folder"/> is made in the scratch data folder, then brought up to date twice
        /// the way the app does it with its window closed.  Reports time and memory, and checks the history and the
        /// saved scan moved on.  With <paramref name="standard"/> the saved scan is a standard one, as one made without
        /// administrator rights is: with them, the check of a whole drive goes over to Fast scan and stays there.
        /// </summary>
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetProcessIoCounters(IntPtr process, [System.Runtime.InteropServices.Out] long[] counters);

        /// <summary>What this process has read and written so far.</summary>
        static (long Read, long Written) Moved(Process process)
        {
            var counters = new long[6];   // reads, writes and others, then the bytes of each
            GetProcessIoCounters(process.Handle, counters);
            return (counters[3], counters[4]);
        }

        public static bool Check(StringBuilder sb, string folder, bool standard = false, int rounds = 2, bool often = false)
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA")))
            {
                sb.AppendLine("Set SPACETIDE_DATA to a scratch folder first: this writes a saved scan and history there.");
                return false;
            }
            bool ok = true;
            void Check(bool c, string what)
            {
                sb.AppendLine((c ? "PASS  " : "FAIL  ") + what);
                ok &= c;
            }
            Settings.Disabled = false;
            Snapshots.Enabled = true;
            var first = ScanReport.Scan(folder, standard ? ScanMethod.Enumerate : ScanMethod.Auto);
            ScanCache.TrySave(first);
            Snapshots.TrySave(first);
            // (as with a schedule of several times a day)
            Core.Scanning.NtfsMftScanner.SaveEveryIndex = often;
            string root = first.RootPath, made = Path.Combine(ScanSet.IsDriveRoot(folder) ? Path.GetTempPath() : folder, "spacetide-check-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp");
            bool goesOver = ScanEngine.FastScanDue(first, Settings.Current.ScanWith);
            if (standard) sb.AppendLine($"saved as {Format.ScanName(first.ScanMethod)}; administrator: {Elevation.IsAdministrator}; Fast scan is due: {goesOver}");
            first = null;
            GC.Collect();
            var proc = Process.GetCurrentProcess();
            var usual = BackgroundTasks.PriorityForTest();
            for (int round = 1; round <= rounds; round++)
            {
                Thread.Sleep(1100);   // a different second: the history keeps one scan per second
                // (what the program holds while it waits by the clock for the next check)
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                proc.Refresh();
                sb.AppendLine($"    waiting: {GC.GetTotalMemory(true) / 1048576.0:N1} MB managed, {proc.PrivateMemorySize64 / 1048576.0:N0} MB private, {proc.WorkingSet64 / 1048576.0:N0} MB working set, {proc.HandleCount} handles, {proc.Threads.Count} threads");
                if (round == 2) File.WriteAllBytes(made, new byte[3 << 20]);
                var before = ScanCache.List().First(i => string.Equals(i.RootPath, root, StringComparison.OrdinalIgnoreCase));
                int snapsBefore = Snapshots.List(root).Count;
                proc.Refresh();
                var used = proc.TotalProcessorTime;
                var moved = Moved(proc);
                BackgroundTasks.Steps.Clear();
                var sw = Stopwatch.StartNew();
                var r = often ? BackgroundTasks.CheckWithoutWindow(BackgroundTasks.LastSaved(), CancellationToken.None, lowPriority: true, scheduled: true, mayWait: true)
                    : BackgroundTasks.CheckWithoutWindow();
                sw.Stop();
                var movedAfter = Moved(proc);
                proc.Refresh();
                var after = ScanCache.List().First(i => string.Equals(i.RootPath, root, StringComparison.OrdinalIgnoreCase));
                int snapsAfter = Snapshots.List(root).Count;
                sb.AppendLine($"round {round}: {r?.How ?? "no result"} in {sw.ElapsedMilliseconds:N0} ms, {(proc.TotalProcessorTime - used).TotalSeconds:N1} s of processor time; managed memory after {GC.GetTotalMemory(false) / 1048576.0:N1} MB, " +
                              $"working set {proc.WorkingSet64 / 1048576.0:N0} MB; history {snapsBefore} -> {snapsAfter} scans");
                sb.AppendLine($"    read {(movedAfter.Read - moved.Read) / 1048576.0:N1} MB, wrote {(movedAfter.Written - moved.Written) / 1048576.0:N2} MB; {string.Join(", ", BackgroundTasks.Steps)}");
                Check(r != null && string.Equals(r.Root, root, StringComparison.OrdinalIgnoreCase), $"round {round}: the saved scan of {root} was checked");
                Check(after.CheckedAt > before.CheckedAt, $"round {round}: the saved scan is newer afterwards (the next check is due later)");
                Check(snapsAfter == snapsBefore + 1, $"round {round}: one more scan in the growth history");
                Check(BackgroundTasks.PriorityForTest() == usual, $"round {round}: the usual priority is back");
                if (standard) Check(Format.ScanName(after.Method) == (goesOver ? "Fast scan" : "Standard scan"),
                    $"round {round}: saved as {Format.ScanName(after.Method)} ({r?.How})");
            }
            File.Delete(made);
            return ok;
        }

        /// <summary>Adds the icon, gives it a tooltip and removes it again after a moment (no notification is shown).</summary>
        public static bool Tray(StringBuilder sb)
        {
            try
            {
                using (var t = new TrayIcon())
                {
                    t.SetTip("SpaceTide - test icon, removed in a moment");
                    var until = DateTime.Now.AddMilliseconds(800);
                    while (DateTime.Now < until)
                    {
                        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                        Thread.Sleep(50);
                    }
                    sb.AppendLine((t.Added ? "PASS  " : "FAIL  ") + "the notification-area icon was added (and is removed again now)");
                    return t.Added;
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("FAIL  the notification-area icon could not be made: " + ex.Message);
                return false;
            }
        }
    }
}
