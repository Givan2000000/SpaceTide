using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Scanning;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// What SpaceTide keeps for itself, damaged: settings with letters of another encoding or numbers that are none, a
    /// settings file nothing may be written to, records of the history cut off or held by another program, times no clock
    /// has, and saved scans with wrong bytes in them.  What is good in them is kept, and nothing ends the program.
    /// </summary>
    static class DamagedRecordFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            string previous = Environment.GetEnvironmentVariable("SPACETIDE_DATA"), data = Path.Combine(dir, "data");
            bool disabled = Settings.Disabled;
            Directory.CreateDirectory(data);
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
            try
            {
                Settings.Disabled = false;
                SettingsFile(Path.Combine(data, "settings.ini"), check);
                Settings.Disabled = disabled;
                History(Path.Combine(data, "ScanHistory"), check);
                Times(check);
                NothingRecorded(check);
                SavedScan(Path.Combine(dir, "files"), check);
            }
            finally
            {
                Settings.Disabled = disabled;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous);
                Settings.Current.Apply();
            }
            Schedule(check);
        }

        static void SettingsFile(string file, Action<bool, string> check)
        {
            byte[] ansi = Encoding.ASCII.GetBytes("RecentDays=17\r\nLastScan=D:\\M?ller\r\nShowMemory=False\r\nZoom=1.2\r\n");
            ansi[Array.IndexOf(ansi, (byte)'?')] = 0xFC;
            File.WriteAllBytes(file, ansi);
            var settings = Settings.ReadProfile(file, null);
            bool read = settings.RecentDays == 17;
            settings.RecentDays = 21;
            bool saved = settings.TrySave();
            string after = File.ReadAllText(file);
            check(read && saved && after.Contains("RecentDays=21") && after.Contains("ShowMemory=False") && after.Contains("Zoom=1.2") &&
                File.Exists(file + ".unreadable") && File.ReadAllBytes(file + ".unreadable").SequenceEqual(ansi),
                "settings with a letter of another encoding in them can still be changed, and the file as it was is kept beside them");

            File.WriteAllText(file, "Zoom=NaN\r\nWinLeft=Infinity\r\nWinTop=1e999\r\nWinWidth=900\r\nWinHeight=NaN\r\nUiScale=77\r\nScanWith=9\r\nUpdateAtStart=5\r\nStartupRefreshChosen=True\r\nThemeChosen=True\r\nTheme=99\r\n");
            settings = Settings.ReadProfile(file, null);
            check(settings.Zoom >= 0.7 && settings.Zoom <= 1.6 && !double.IsInfinity(settings.WinLeft) && !double.IsInfinity(settings.WinTop) &&
                Enum.IsDefined(typeof(UiScaleMode), settings.UiScale) && Enum.IsDefined(typeof(ScanMethod), settings.ScanWith) &&
                Enum.IsDefined(typeof(StartUpdate), settings.UpdateAtStart) && Enum.IsDefined(typeof(ThemeMode), settings.Theme),
                $"numbers and choices that are none give the usual ones (zoom {settings.Zoom}, window at {settings.WinLeft}, {settings.UiScale}, {settings.ScanWith}, {settings.UpdateAtStart}, {settings.Theme})");

            File.SetAttributes(file, FileAttributes.ReadOnly);
            try
            {
                byte[] before = File.ReadAllBytes(file);
                var clock = Stopwatch.StartNew();
                bool wrote = settings.TrySave();
                check(!wrote && clock.ElapsedMilliseconds < 500 && File.ReadAllBytes(file).SequenceEqual(before) && Directory.GetFiles(Path.GetDirectoryName(file), "*.tmp").Length == 0,
                    $"a settings file that is read-only is left as it is, and the window does not wait for it ({clock.ElapsedMilliseconds} ms)");
            }
            finally { File.SetAttributes(file, FileAttributes.Normal); }

            // told until someone was there to be told, then not again before a save has worked
            var now = Settings.Current;
            var told = new List<string>();
            void Tell(string reason) => told.Add(reason);
            int Told(bool seen)
            {
                told.Clear();
                now.Save();
                now.WaitForSave();
                if (seen && told.Count > 0) now.FailureTold = true;
                return told.Count;
            }
            Settings.SaveFailed += Tell;
            try
            {
                File.SetAttributes(file, FileAttributes.ReadOnly);
                int[] failing = { Told(false), Told(false), Told(true), Told(true), Told(true) };
                File.SetAttributes(file, FileAttributes.Normal);
                int works = Told(true);
                File.SetAttributes(file, FileAttributes.ReadOnly);
                int again = Told(true);
                check(failing.SequenceEqual(new[] { 1, 1, 1, 0, 0 }) && works == 0 && again == 1 && !string.IsNullOrWhiteSpace(told[0]),
                    $"settings that cannot be saved are told until someone saw it, once, and anew after a save that worked ({string.Join(", ", failing)}, {works}, {again})");
            }
            finally
            {
                Settings.SaveFailed -= Tell;
                File.SetAttributes(file, FileAttributes.Normal);
                now.FailureTold = false;
                now.ForgetFile();
            }
            File.Delete(file);
        }

        static void History(string folder, Action<bool, string> check)
        {
            for (int i = 0; i < 4; i++)
                using (var run = new ScanHistory("Drive or folder scan", @"C:\Folder " + i)) run.Finish("Completed", "Fine");
            var files = Directory.GetFiles(folder, "*.run").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            File.WriteAllBytes(files[0], new byte[0]);                                    // power was lost while it was written
            File.WriteAllBytes(files[1], Enumerable.Repeat((byte)0xFF, 60).ToArray());
            List<ScanHistory.Entry> runs = null;
            string failed = "";
            using (new FileStream(files[2], FileMode.Open, FileAccess.ReadWrite, FileShare.None))   // a backup holds it
                try { runs = ScanHistory.Read(0, 10); }
                catch (Exception ex) { failed = ex.GetType().Name; }
            check(runs?.Count == 4 && runs[0].Status == "Completed" && runs[1].Status == "Unreadable" && runs[2].Status == "Unreadable" && runs[3].Status == "Interrupted" &&
                runs.All(run => Math.Abs((run.Start - DateTime.Now).TotalHours) < 1),
                $"a record of the scan history that is damaged, empty or held by another program leaves the others to be read, and has its time still ({(runs == null ? failed : string.Join(", ", runs.Select(r => r.Status + " " + r.Start.Year)))})");
        }

        static void Times(Action<bool, string> check)
        {
            Directory.CreateDirectory(AppData.Sub("file-history"));
            Directory.CreateDirectory(AppData.Sub("organize"));
            string name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + "-" + Guid.NewGuid().ToString("N") + ".log";
            File.WriteAllText(AppData.Sub(@"file-history\" + name), "Delete\r\n" + FileHistory.Deleted + "\tC:\\a.txt\t5\r\nTook\t9223372036854775807\r\n");
            File.WriteAllText(AppData.Sub(@"organize\" + name), "# Renamed 1 file\r\n" + UndoLog.Renames + "\r\nmove\tC:\\a.txt\tC:\\b.txt\t5\t1\r\n" + UndoLog.Took + "9223372036854775807\r\n");
            string failed = "";
            var actions = ActionLog.All();
            foreach (var action in actions)
                try { ActionLog.Read(action, null, CancellationToken.None); }
                catch (Exception ex) { failed += ex.GetType().Name + " "; }
            check(failed == "" && actions.Count == 2 && actions.Any(a => a.Removal?.Deleted == 1) && actions.Any(a => a.Run?.Files == 1),
                "a time no clock has in the action log leaves the log to be read " + failed);
        }

        static void NothingRecorded(Action<bool, string> check)
        {
            string folder = AppData.Sub("file-history");
            Directory.CreateDirectory(folder);
            foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
            void Log(int minute, byte[] says) => File.WriteAllBytes(Path.Combine(folder, "20260301-10" + minute.ToString("00") + "00-0000000-" + Guid.NewGuid().ToString("N") + ".log"), says);
            Log(1, new byte[0]);                                          // the disk was full
            Log(2, new byte[4096]);                                       // power was lost
            Log(3, Encoding.UTF8.GetBytes("Delete\r\nRecyc"));            // cut off
            Log(4, Encoding.UTF8.GetBytes("Cleanup\r\n" + FileHistory.Emptied + "\tRecycle Bin\t-1\t\r\n"));
            var rows = new ActionSource().List().Where(row => ((ActionSource.Entry)row).Action.Log != null).OrderBy(row => row.When).ToList();
            foreach (var row in rows) new ActionSource().Read(row, null, CancellationToken.None);
            string emptied = Words.Get("Emptied Recycle Bin");
            check(rows.Count == 4 && rows.Take(3).All(row => row.Title != emptied && row.Note.Length > 0 && row.Kinds == 0 && row.Undo == null && !row.Facts().Any(fact => fact.Text.IndexOf('\0') >= 0)) &&
                rows[3].Title == emptied && rows[3].Kinds != 0,
                "a run whose record says nothing is not called an emptied Recycle Bin (" + string.Join(", ", rows.Select(row => row.Title)) + ")");
        }

        static void SavedScan(string folder, Action<bool, string> check)
        {
            var random = new Random(5);
            for (int d = 0; d < 20; d++)
            {
                string sub = Path.Combine(folder, "folder " + d, d % 3 == 0 ? "\u4e2d\u6587" : "sub " + d);
                Directory.CreateDirectory(sub);
                for (int f = 0; f < 10; f++) File.WriteAllBytes(Path.Combine(sub, (f % 7 == 0 ? "\u0444\u0430\u0439\u043b " : "file ") + f + "_" + random.Next(100000)), new byte[random.Next(3000)]);
            }
            var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            ScanCache.Save(tree);
            string file = ScanCache.FileFor(tree.Target);
            byte[] good = File.ReadAllBytes(file);
            int refused = 0, opened = 0;
            string failed = "";
            for (int round = 0; round < 600; round++)
            {
                var bytes = (byte[])good.Clone();
                int at = random.Next(bytes.Length);
                if (round % 4 == 0) Array.Resize(ref bytes, at);
                else if (round % 4 == 1) for (int i = at; i < Math.Min(at + 40, bytes.Length); i++) bytes[i] = (byte)random.Next(256);
                else bytes[at] ^= (byte)(1 << random.Next(8));
                File.WriteAllBytes(file, bytes);
                try
                {
                    ScanCache.List(removeObsolete: false);
                    var saved = ScanCache.Load(file, 30);
                    for (int i = 0; i < saved.Count; i++) saved.GetPath(i);
                    saved.FindByPath(Path.Combine(folder, "folder 3"));
                    opened++;
                }
                catch (Exception ex) when (ScanCache.UnreadableCache(ex) && !(ex is ArgumentOutOfRangeException)) { refused++; }
                catch (Exception ex) { failed = $"round {round}: {ex.GetType().Name}"; }
            }
            check(failed == "" && refused > 100 && opened > 10, $"a saved scan with wrong bytes in it is refused, or opens with names and folders that are there ({refused} refused, {opened} opened) {failed}");
            File.WriteAllBytes(file, good);
            check(ScanCache.Load(file, 30).Count == tree.Count, "the same scan undamaged opens as before");
            File.Delete(file);

            var answers = new List<string>();
            foreach (int count in new[] { 1000, 200000 })
                using (var room = NativeArena.Create(count * 9L))
                {
                    var parents = new NativeArray<int>(room, 0, count);
                    for (int i = 0; i < count; i++) parents[i] = i == count - 5 ? count : -1;
                    try { ScanCache.CheckEntries(parents, new NativeArray<int>(room, count * 4L, count), new NativeArray<byte>(room, count * 8L, count), null, 0, 0); answers.Add("taken"); }
                    catch (Exception ex) { answers.Add(ex.GetType().Name); }
                }
            check(answers.All(answer => answer == nameof(InvalidDataException)), "a folder that is none is the same fault in a small scan and in a large one, read on all cores (" + string.Join(", ", answers) + ")");
        }

        static void Schedule(Action<bool, string> check)
        {
            var settings = Settings.Current;
            var (schedule, since) = (settings.Schedule, settings.ScheduleSince);
            try
            {
                var now = new DateTime(2026, 11, 23, 12, 0, 0);
                // how often the timer, asking each minute for two days, would have a scan made that is said to be from the future
                int Checks(ScanSchedule rule, DateTime scanned, DateTime set)
                {
                    (settings.Schedule, settings.ScheduleSince) = (rule, set);
                    var info = new ScanCache.Info { RequestedPath = @"C:\clock", RootPath = @"C:\clock", File = "clock.scan", ScannedAt = scanned };
                    int made = 0;
                    for (var at = now; at < now.AddDays(2); at = at.AddMinutes(1))
                        if (BackgroundTasks.NextCheck(info, at) <= at) { made++; info.ScannedAt = at; }
                    return made;
                }
                var daily = new ScanSchedule { Kind = ScheduleKind.Daily, Minute = 150 };
                var sixHours = new ScanSchedule { Kind = ScheduleKind.Every, Hours = 6 };
                var old = now.AddDays(-30);
                int usual = Checks(daily, now, old), wrong = Checks(daily, now.AddYears(3), old), both = Checks(daily, now.AddYears(3), now.AddYears(3)), rule = Checks(daily, now, now.AddYears(3));
                check(usual == 2 && wrong == 3 && both == 3 && rule == 2,
                    $"a clock that was put back does not end the daily scans: one is made now, then each day ({usual} in two days as a rule, {wrong}, {both} and {rule} after the clock was years ahead)");
                int hours = Checks(sixHours, now.AddYears(3), old), summer = Checks(sixHours, now.AddMinutes(50), old);
                check(hours == 8 && summer == 7, $"the same for a scan every six hours, and the hour the clocks go back is no reason for one more ({hours}, {summer})");

                // the ten days around each change of the clocks, minute by minute as they pass
                string wrongDays = "";
                foreach (var (zone, spring, autumn) in new[] { ("Eastern Standard Time", new DateTime(2026, 3, 8), new DateTime(2026, 11, 1)), ("W. Europe Standard Time", new DateTime(2026, 3, 29), new DateTime(2026, 10, 25)) })
                    foreach (var change in new[] { spring, autumn })
                        foreach (int minute in new[] { 30, 90, 120, 150, 180, 1439 })
                        {
                            (settings.Schedule, settings.ScheduleSince) = (new ScanSchedule { Kind = ScheduleKind.Daily, Minute = minute }, old.AddYears(-1));
                            var local = TimeZoneInfo.FindSystemTimeZoneById(zone);
                            var from = DateTime.SpecifyKind(change.AddDays(-5).AddHours(12), DateTimeKind.Utc);
                            var info = new ScanCache.Info { RequestedPath = @"C:\clock", RootPath = @"C:\clock", File = "clock.scan", ScannedAt = TimeZoneInfo.ConvertTimeFromUtc(from, local) };
                            int made = 0;
                            for (var utc = from; utc < from.AddDays(10); utc = utc.AddMinutes(1))
                            {
                                var at = TimeZoneInfo.ConvertTimeFromUtc(utc, local);
                                if (BackgroundTasks.NextCheck(info, at) <= at) { made++; info.ScannedAt = at; }
                            }
                            if (made != 10) wrongDays += $"{zone} {change:MMM d} at {minute / 60}:{minute % 60:00}: {made}; ";
                        }
                check(wrongDays == "", "a daily scan is made once a day over both changes of the clocks, also at a time that is skipped or comes twice " + wrongDays);
            }
            finally { (settings.Schedule, settings.ScheduleSince) = (schedule, since); }
        }
    }
}
