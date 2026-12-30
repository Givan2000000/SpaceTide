using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Drives;

namespace Spacetide.Cli
{
    /// <summary>The made-up drives of the Drive health page's pictures - the same three as Overview's made-up PC
    /// (--fake-drives) - with one thing each that the page has advice for: heat and a slower slot, a few worn-out
    /// sectors and a fragmented disk, a USB drive that reports nothing.</summary>
    static class DemoDrives
    {
        public static List<DriveHealth> Make(DateTime now)
        {
            DriveVolume Vol(char l, string label, string fs, long totalGb, long freeGb, DriveKind kind, int? frag, int daysAgo) => new DriveVolume
            {
                Info = new VolumeInfo { Root = l + @":\", Letter = l, Label = label, FileSystem = fs, TotalBytes = totalGb << 30, FreeBytes = freeGb << 30,
                    ClusterSize = fs == "NTFS" ? 4096u : 131072u, SectorSize = 512, Kind = kind, IsReady = true },
                Optimized = daysAgo >= 0 ? now.AddDays(-daysAgo) : (DateTime?)null,
                FragmentedPercent = frag,
            };
            var ssd = new DriveHealth
            {
                Number = 0, Model = "Samsung SSD 980 PRO 1TB", Firmware = "5B2QGXA7", Serial = "demo-1", Bus = "NVMe", Ssd = true, Bytes = 1_000_204_886_016,
                TempC = 51, TempWarnC = 82, TempCritC = 85, LifeUsedPercent = 7, SparePercent = 100, SpareThresholdPercent = 10,
                PowerOnHours = 9_860, PowerCycles = 1_412, UnsafeShutdowns = 21, MediaErrors = 0, ErrorLogEntries = 0,
                BytesWritten = 41_230_000_000_000, BytesRead = 63_870_000_000_000, MinutesOverWarning = 95, MinutesOverCritical = 0, CriticalWarning = 0,
                LinkGen = 3, LinkWidth = 4, LinkMaxGen = 4, LinkMaxWidth = 4, WriteCache = true, FlushOff = false, Trim = true,
                HostReads = 1_032_118_640, HostWrites = 1_874_402_118, BusyMinutes = 3_412, SensorsC = new[] { 51, 58 },
                ThrottleCount = 3, ThrottleSeconds = 214, HeavyThrottleCount = 0, HeavyThrottleSeconds = 0,
            };
            ssd.Volumes.Add(Vol('C', "Windows", "NTFS", 931, 464, DriveKind.Fixed, 0, 2));   // (as DemoTree's scan of it says)
            ssd.Volumes[0].Info.JournalActive = true;
            ssd.Volumes[0].Info.JournalTargetBytes = 32L << 20;
            var hdd = new DriveHealth
            {
                Number = 1, Model = "WDC WD20EZAZ-00GGJB0", Firmware = "80.00A80", Serial = "demo-2", Bus = "SATA", Ssd = false, Rpm = 5400, Bytes = 2_000_398_934_016,
                TempC = 38, TempWarnC = 60, PowerOnHours = 31_450, PowerCycles = 2_208, BytesWritten = 48_100_000_000_000, BytesRead = 112_400_000_000_000,
                Reallocated = 8, Pending = 0, Uncorrectable = 0, ReportedUncorrectable = 0, CrcErrors = 3, FailurePredicted = false,
                LinkGen = 3, LinkMaxGen = 3, WriteCache = true, FlushOff = false, Trim = false,
                Standard = "ACS-3, SATA 3.1", Features = "S.M.A.R.T., 48-bit LBA, NCQ, APM",
                Attributes = new[]
                {
                    new SmartAttribute { Id = 1, Current = 200, Worst = 200, Raw = 0, Limit = 51 }, new SmartAttribute { Id = 3, Current = 176, Worst = 171, Raw = 4_183, Limit = 21 },
                    new SmartAttribute { Id = 4, Current = 98, Worst = 98, Raw = 2_213 }, new SmartAttribute { Id = 5, Current = 200, Worst = 200, Raw = 8, Limit = 140 },
                    new SmartAttribute { Id = 7, Current = 200, Worst = 200, Raw = 0 }, new SmartAttribute { Id = 9, Current = 57, Worst = 57, Raw = 31_450 },
                    new SmartAttribute { Id = 10, Current = 100, Worst = 100, Raw = 0 }, new SmartAttribute { Id = 12, Current = 98, Worst = 98, Raw = 2_208 },
                    new SmartAttribute { Id = 192, Current = 200, Worst = 200, Raw = 141 }, new SmartAttribute { Id = 193, Current = 184, Worst = 184, Raw = 49_871 },
                    new SmartAttribute { Id = 194, Current = 112, Worst = 98, Raw = 38 }, new SmartAttribute { Id = 196, Current = 199, Worst = 199, Raw = 2 },
                    new SmartAttribute { Id = 197, Current = 200, Worst = 200, Raw = 0 }, new SmartAttribute { Id = 198, Current = 200, Worst = 200, Raw = 0 },
                    new SmartAttribute { Id = 199, Current = 200, Worst = 200, Raw = 3 }, new SmartAttribute { Id = 200, Current = 200, Worst = 200, Raw = 0 },
                },
            };
            hdd.Volumes.Add(Vol('D', "Data", "NTFS", 1863, 642, DriveKind.Fixed, 14, 9));
            hdd.Volumes[0].Info.JournalActive = false;
            VolumeCheck Checked(int daysAgo, CheckResult result, string ending) => new VolumeCheck
            {
                When = now.AddDays(-daysAgo), Result = result,
                Text = "Checking file system on D:\nThe type of the file system is NTFS.\nVolume label is Data.\n\nStage 1: Examining basic file system structure ...\n  412672 file records processed.\nFile verification completed.\n\n" +
                    "Stage 2: Examining file name linkage ...\n  468210 index entries processed.\nIndex verification completed.\n\nStage 3: Examining security descriptors ...\nSecurity descriptor verification completed.\n\n" + ending,
            };
            hdd.Volumes[0].Checks = new List<VolumeCheck>
            {
                Checked(3, CheckResult.Fine, "Windows has scanned the file system and found no problems.\nNo further action is required."),
                Checked(24, CheckResult.Repaired, "Correcting errors in the Volume Bitmap.\nWindows has made corrections to the file system.\nNo further action is required."),
            };
            var usb = new DriveHealth { Number = 2, Model = "Seagate Expansion HDD", Serial = "demo-3", Bus = "USB", Ssd = false, Bytes = 1_000_204_886_016, Removable = false, WriteCache = false };
            usb.Volumes.Add(Vol('E', "Backup", "exFAT", 931, 212, DriveKind.Removable, null, -1));
            var list = new List<DriveHealth> { ssd, hdd, usb };
            foreach (var d in list) d.Judge();
            return list;
        }

        /// <summary>What the made-up drives counted earlier: the hard disk replaced five sectors then, and has replaced three more since.</summary>
        internal static List<HealthRecord.Entry> Record(DateTime now, List<DriveHealth> drives)
        {
            var then = HealthRecord.CountsOf(drives[1]);
            then[HealthRecord.Replaced] = 5;
            return new List<HealthRecord.Entry> { new HealthRecord.Entry { Day = now.Date.AddDays(-32), Drive = drives[1].Key, Counts = then } };
        }

        /// <summary>Speed tests of the made-up drives: the SSD over a year, the hard disk twice.</summary>
        public static List<SpeedResult> Tests(DateTime now, List<DriveHealth> drives)
        {
            var tests = new List<SpeedResult>();
            SpeedResult Add(DriveHealth d, char letter, DateTime when, double seconds, params double[] speeds)
            {
                var r = new SpeedResult { When = when, Letter = letter, DriveKey = d.Key, FileBytes = 1L << 30, Seconds = seconds };
                int at = 0;
                foreach (int row in SpeedPlan.RowsFor(d))
                {
                    SpeedPoint Point()
                    {
                        double mbps = speeds[at++], micros = SpeedRow.All[row].MicrosAt(mbps);
                        return new SpeedPoint { Mbps = mbps, Micros = micros, Slowest = micros * (SpeedRow.All[row].Random ? 2.4 : 1.3) };
                    }
                    (r.Read[row], r.Write[row]) = (Point(), Point());
                }
                tests.Add(r);
                return r;
            }
            double[] ssd = { 3_512, 2_987, 2_204, 2_655, 618, 431, 2_871, 1_946, 69.4, 181.2, 402, 172 };
            double[] drift = { 1.004, 0.998, 1.001, 0.992, 1, 0.995, 0.989, 0.997, 0.994, 0.982, 0.991 };
            for (int i = 0; i < drift.Length; i++)
                Add(drives[0], 'C', i == drift.Length - 1 ? now.AddMinutes(-6) : now.AddDays(-34 * (drift.Length - 1 - i)).AddHours(-3), 26.4, ssd.Select((speed, k) => Math.Round(speed * (1 + (drift[i] - 1) * (1 + k % 3 * 0.4)), 1)).ToArray());
            foreach (var (when, share) in new[] { (now.AddDays(-187), 1.015), (now.AddDays(-2), 1.0) })
            {
                var r = Add(drives[1], 'D', when, 29.1, 182 * share, 176 * share, 180 * share, 171 * share, 1.9, 2.4, 0.6, 1.1, 1.2, 0.5);
                // outer tracks first: steps where the number of sectors on a track changes
                r.Curve = Enumerable.Range(0, SpeedPlan.CurvePlaces).Select(i => Math.Round(share * (252 - Math.Floor(i / 6.0) * 6.0 - i * i * 0.0028 + 3 * Math.Sin(i * 12.9898 + when.Day) * Math.Sin(i * 4.1)), 1)).ToArray();
            }
            return tests;
        }
    }
}
