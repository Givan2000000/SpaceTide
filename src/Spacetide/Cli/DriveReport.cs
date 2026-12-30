using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.Core.Recover;

namespace Spacetide.Cli
{
    /// <summary>--drives and --speed-test: the Drive health page's readings and speed test, as a report.</summary>
    static class DriveReport
    {
        public static bool Health(StringBuilder sb, bool wake)
        {
            var sw = Stopwatch.StartNew();
            using var run = new ScanHistory("Read drive health", "Local drives");
            List<DriveHealth> drives;
            try { drives = DriveReader.ReadAll(wake); }
            catch (Exception ex) { run.Finish("Failed", ex.Message); throw; }
            run.Finish(drives.Count > 0 ? "Completed" : "Failed", $"{drives.Count:N0} drives");
            double ms = sw.Elapsed.TotalMilliseconds;
            var history = SpeedHistory.Load();
            bool? sends = TrimStatus.WindowsSendsTrim();
            foreach (var d in drives)
            {
                Describe(sb, d, sends);
                var tests = SpeedHistory.Of(d.Key, history);
                if (tests.Count > 0) sb.AppendLine("  Last speed test: " + Speeds(tests[0]) + $"  ({tests[0].When:g}, {tests[0].Letter}:)");
                var advice = DriveAdvice.For(d, tests.FirstOrDefault(), tests.Skip(1).FirstOrDefault(), sends);
                foreach (var a in advice) sb.AppendLine($"  {(a.Level == AdviceLevel.Urgent ? "!!" : a.Level == AdviceLevel.Watch ? "! " : "- ")} {a.Text}");
                sb.AppendLine();
            }
            sb.AppendLine($"{drives.Count} drive{(drives.Count == 1 ? "" : "s")} read in {ms:N0} ms (each: {string.Join(", ", drives.Select(d => $"{d.NumberText} {d.ReadMs:N0} ms"))})");
            return drives.Count > 0;
        }

        static void Describe(StringBuilder sb, DriveHealth d, bool? ntfsTrim)
        {
            string letters = string.Join(" ", d.Volumes.Select(v => v.Info.Letter + ":"));
            sb.AppendLine($"Drive {d.NumberText}: {d.Model}  -  {d.Kind}, {DriveHealth.MakerBytes(d.Bytes)}{(letters.Length > 0 ? ", " + letters : "")}");
            sb.AppendLine($"  Health: {d.VerdictText}" + (d.Reasons.Count > 0 ? " - " + d.ReasonText : ""));
            var parts = new List<string>();
            if (d.TempC is int t) parts.Add($"{t} °C (warning at {d.WarnAt} °C{(d.TempCritC is int c ? $", critical {c} °C" : "")})");
            if (d.LifeUsedPercent is int u) parts.Add($"life used {u}%");
            if (d.SparePercent is int s) parts.Add($"spare {s}% (limit {d.SpareThresholdPercent}%)");
            if (d.PowerOnHours is long h) parts.Add("on for " + DriveHealth.Hours(h));
            if (d.PowerCycles is long pc) parts.Add($"{pc:N0} starts");
            if (d.UnsafeShutdowns is long us) parts.Add($"{us:N0} power cuts");
            if (d.BytesWritten is long w) parts.Add(DriveHealth.MakerBytes(w) + " written");
            if (d.BytesRead is long r) parts.Add(DriveHealth.MakerBytes(r) + " read");
            if (parts.Count > 0) sb.AppendLine("  " + string.Join(", ", parts));
            parts.Clear();
            if (d.MediaErrors is long me) parts.Add($"media errors {me:N0}");
            if (d.ErrorLogEntries is long el) parts.Add($"error log entries {el:N0}");
            if (d.MinutesOverWarning is long mw) parts.Add($"minutes above warning temperature {mw:N0}");
            if (d.MinutesOverCritical is long mc) parts.Add($"above critical {mc:N0}");
            if (d.Reallocated is long ra) parts.Add($"reallocated sectors {ra:N0}");
            if (d.Pending is long pe) parts.Add($"pending {pe:N0}");
            if (d.Uncorrectable is long un) parts.Add($"uncorrectable {un:N0}");
            if (d.CrcErrors is long crc) parts.Add($"cable errors {crc:N0}");
            if (d.FailurePredicted is bool fp) parts.Add("drive predicts failure: " + (fp ? "YES" : "no"));
            if (parts.Count > 0) sb.AppendLine("  " + string.Join(", ", parts));
            parts.Clear();
            if (d.Link.Length > 0) parts.Add("link " + d.Link + (d.LinkSlower ? " (can do " + d.LinkMax + ")" : ""));
            if (d.WriteCache is bool wc) parts.Add("write cache " + (wc ? "on" : "OFF") + (d.FlushOff == true ? ", Windows' flushing off" : ""));
            if (d.Trim.HasValue || d.Ssd == true) parts.Add("Device TRIM: " + d.DeviceTrim);
            if (d.Ssd == true && d.Volumes.Any(v => v.Info.IsNtfs))
                parts.Add("Windows TRIM setting (NTFS): " + (ntfsTrim == true ? "On" : ntfsTrim == false ? "Off" : "Unknown"));
            if (d.Firmware.Length > 0) parts.Add("firmware " + d.Firmware);
            if (d.Standard.Length > 0) parts.Add("standard " + d.Standard);
            if (d.Features.Length > 0) parts.Add("features " + d.Features);
            if (d.HostReads is long hr && d.HostWrites is long hw) parts.Add($"{hr:N0} read and {hw:N0} write commands");
            if (d.BusyMinutes is long bm) parts.Add($"busy {bm:N0} min");
            if (d.SensorsC != null) parts.Add("sensors " + string.Join(", ", d.SensorsC.Select(c => c + " °C")));
            if (d.ThrottleCount > 0 || d.HeavyThrottleCount > 0)
                parts.Add($"slowed to cool off {d.ThrottleCount:N0} times ({d.ThrottleSeconds:N0} s), heavily {d.HeavyThrottleCount:N0} times ({d.HeavyThrottleSeconds:N0} s)");
            if (d.Asleep) parts.Add("resting: not woken to be read (--wake reads it)");
            if (!d.HasHealth && !d.Asleep && !d.Silent) parts.Add(d.NeedsAdministrator ? "its health may be readable as administrator" : "does not report its health to Windows");
            if (parts.Count > 0) sb.AppendLine("  " + string.Join(", ", parts));
            foreach (var v in d.Volumes)
            {
                var info = v.Info;
                parts.Clear();
                if (info.FileSystemName.Length > 0) parts.Add(info.FileSystemName);
                if (info.TotalBytes > 0) parts.Add($"{Format.Bytes(info.FreeBytes)} free of {Format.Bytes(info.TotalBytes)}");
                if (info.ClusterSize > 0) parts.Add($"{info.ClusterSize:N0}-byte allocation units");
                if (info.SectorSize > 0) parts.Add($"{info.SectorSize:N0}-byte logical sectors");
                if (info.IsNtfs) parts.Add("file change tracking: " + v.ChangeTracking);
                if (v.Optimized is DateTime o) parts.Add($"optimized {o:d}" + (v.FragmentedPercent is int f ? $" ({f}% fragmented at last run)" : ""));
                if (info.IsNtfs && !d.Asleep && !d.Silent && VolumeCheck.Read(info.Root, 1) is { Count: > 0 } checks) parts.Add($"last chkdsk {checks[0].When:d}: " + checks[0].Result switch
                {
                    CheckResult.Fine => "no problems", CheckResult.Repaired => "errors repaired", CheckResult.Problems => "problems found", CheckResult.NotRepaired => "could not be repaired", _ => "result unknown",
                });
                sb.AppendLine($"  {info.Letter}: {info.Label}  " + string.Join(", ", parts));
            }
        }

        internal static string Speeds(SpeedResult r) => string.Join(", ", Enumerable.Range(0, SpeedRow.All.Length).Where(r.Has)
            .Select(row => $"{SpeedRow.All[row].Name.ToLowerInvariant()} {Mbps(r.Read[row].Mbps)} / {Mbps(r.Write[row].Mbps)} MB/s")) + (r.Curve != null ? ", across the whole disk " + Across(r) : "") + " (read / write)";

        static string Mbps(double speed) => speed.ToString(speed >= 100 ? "N0" : "N1");

        static string Across(SpeedResult r)
        {
            var (all, start, end) = UI.Views.CurvePicture.Speeds(r.Curve);
            int lost = r.Curve.Count(speed => speed < 0);
            return $"{Mbps(start)} MB/s at the start, {Mbps(all)} on average, {Mbps(end)} at the end" + (lost > 0 ? $", {lost} of {r.Curve.Length} places could not be read" : "");
        }

        /// <param name="only">The one line to test, by its place (1 is the first); 0 for all of them.</param>
        public static bool Speed(StringBuilder sb, string drive, long megabytes, double seconds, int runs = 1, int only = 0)
        {
            char letter = drive.TrimEnd(':', '\\').ToUpperInvariant().FirstOrDefault();
            if (letter < 'A' || letter > 'Z') { sb.AppendLine("--speed-test needs a drive, such as D:"); return false; }
            if (only < 0 || only > SpeedRow.All.Length) { sb.AppendLine($"--only takes a number from 1 to {SpeedRow.All.Length}"); return false; }
            var v = VolumeInfo.Query(letter + @":\");
            if (!v.IsReady) { sb.AppendLine(letter + ": is not there."); return false; }
            var plan = new SpeedPlan { Runs = Math.Max(1, Math.Min(SpeedPlan.MostRuns, runs)), Seconds = seconds, Bytes = SpeedTest.SizeFor(v, megabytes << 20) };
            if (plan.Bytes == 0) { sb.AppendLine($"{letter}: has too little free space for the test ({Format.Bytes(v.FreeBytes)})."); return false; }
            var volume = DriveVolume.Capture(v);
            var drives = DriveReader.ReadAll();
            var d = drives.FirstOrDefault(x => x.Volumes.Any(dv => dv.Info.Letter == letter));
            plan.Rows = only > 0 ? new[] { only - 1 } : SpeedPlan.RowsFor(d);
            if (only == 0 && SpeedPlan.CanCurve(d)) (plan.Places, plan.Disk) = (SpeedPlan.CurvePlaces, d.Number);
            sb.AppendLine($"Speed test of {letter}: ({(d != null ? d.Model + ", " + d.Kind + (d.Link.Length > 0 ? ", " + d.Link : "") : v.DeviceDescription)}), " +
                          $"test file {Format.Bytes(plan.Bytes)} at {SpeedTest.FileFor(letter)}, {seconds:0.#} s a step" + (plan.Runs > 1 ? $", the best of {plan.Runs} runs" : ""));
            sb.AppendLine("  " + ThisPc.Text());
            var sw = Stopwatch.StartNew();
            using var run = new ScanHistory("Drive speed test", letter + @":\");
            SpeedResult r;
            try { r = SpeedTest.RunConfirmed(volume, plan, (i, what, bytes) => sb.AppendLine($"  {sw.Elapsed.TotalSeconds,5:0.0} s  {what}"), CancellationToken.None); }
            catch (Exception ex) { run.Finish("Failed", ex.Message); throw; }
            run.Finish(r.Error == null ? "Completed" : "Failed", r.Error ?? Speeds(r));
            if (r.Error != null) { sb.AppendLine("Not finished: " + r.Error); return false; }
            r.DriveKey = d?.Key ?? "";
            sb.AppendLine($"  {sw.Elapsed.TotalSeconds,5:0.0} s  done");
            foreach (int row in Enumerable.Range(0, SpeedRow.All.Length).Where(r.Has))
            {
                var x = SpeedRow.All[row];
                string Way(SpeedPoint point) => $"{Mbps(point.Mbps),7} MB/s {x.PerSecond(point.Mbps),11:N0}/s  {point.Micros,9:N1} \u00B5s on average, 99% within {point.Slowest,9:N1} \u00B5s";
                sb.AppendLine($"  {x.Name} ({x.Code})");
                sb.AppendLine("    read  " + Way(r.Read[row]));
                sb.AppendLine("    write " + Way(r.Write[row]));
            }
            if (r.Curve != null) sb.AppendLine("  Across the whole disk: " + Across(r));
            if (r.FromMemory) sb.AppendLine("  Small blocks this fast come from a cache in memory, such as Momentum Cache. The drive itself is slower.");
            if (d != null && d.LinkMBps > 0) sb.AppendLine($"  Its connection ({d.Link}) carries up to about {d.LinkMBps:N0} MB/s.");
            if (d != null)
            {
                var before = SpeedHistory.Of(d.Key).FirstOrDefault();
                if (before != null) sb.AppendLine("  Before (" + before.When.ToString("g") + "): " + Speeds(before));
                SpeedHistory.Add(r);
            }
            return true;
        }
    }
}
