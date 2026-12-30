using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Drives;

namespace Spacetide.Cli
{
    /// <summary>
    /// Drive health without a drive: an NVMe health log, ATA SMART data, IDENTIFY data and device statistics written
    /// out here byte by byte as the specifications lay them out, read back, judged, and turned into advice; the speed
    /// history's file; and one short real speed test in the fixtures' own folder.  That real drives answer the way these
    /// bytes are written is seen with --drives on a PC (and was, on NVMe and SATA drives, when this was written).
    /// </summary>
    static class DriveFixtures
    {
        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- Drive health: readings made up byte by byte, verdicts, advice, the speed test --");
            Nvme(check);
            Ata(check);
            Bridges(check);
            Advice(check);
            Eject(check);
            History(dir, check);
            Checks(check);
            Usual(check);
            Speed(dir, check);
            Unanswering(check);
            Holding(check);
            ThisPc(sb, check);
        }

        static void Eject(Action<bool, string> check)
        {
            var external = new Dictionary<int, string> { [1] = "usb" };
            var windows = new List<int> { 0 };
            var disk = new List<int> { 1 };
            bool Offered(DriveKind kind, out string id) => DriveReader.Ejectable(kind, disk, windows, external, out id);
            check(Offered(DriveKind.Fixed, out string usb) && usb == "usb", "Windows can eject a USB disk that reports fixed media");
            disk[0] = 2;
            check(Offered(DriveKind.Removable, out string reader) && reader == null && !Offered(DriveKind.Fixed, out _),
                "a built-in reader ejects its card and an internal fixed disk has no Eject action");
            disk.Add(1);
            check(!Offered(DriveKind.Removable, out _), "a volume spanning devices cannot eject either disk");
            disk.RemoveAt(0);
            external[0] = "usb";
            check(!Offered(DriveKind.Fixed, out _) && !DriveReader.Ejectable(DriveKind.Removable, windows, windows, external, out _),
                "Windows and other volumes on its device cannot be ejected");
            external[0] = "USB";
            check(!Offered(DriveKind.Fixed, out _) && !Offered(DriveKind.Removable, out _),
                "the same device as Windows stays excluded when the case of its ID differs");
            var target = new DriveReader.EjectTarget("volume1", "usb1", 1);
            check(target.Matches(new DriveReader.EjectTarget("VOLUME1", "USB1", 1)) && !target.Matches(null) &&
                !target.Matches(new DriveReader.EjectTarget("volume2", "usb1", 1)) && !target.Matches(new DriveReader.EjectTarget("volume1", "usb2", 1)),
                "eject requires the same volume and device after confirmation, including when a letter is reused");
            var card = new DriveReader.EjectTarget("partition1", null, 2);
            check(card.SameDevice(new DriveReader.EjectTarget("partition2", null, 2)) &&
                !card.SameDevice(new DriveReader.EjectTarget("partition3", null, 3)),
                "eject groups the partitions of a memory card separately from a second reader");

            var system = new VolumeInfo { Letter = 'C', Kind = DriveKind.Fixed };
            var quick = new VolumeInfo { Letter = 'P', Kind = DriveKind.Removable };
            var late = new VolumeInfo { Letter = 'Q', Kind = DriveKind.Removable };
            var absent = new VolumeInfo { Letter = 'R', Kind = DriveKind.Removable };
            var unanswered = new TaskCompletionSource<string>();
            int asked = 0;
            Task<string> Name(char letter)
            {
                if (letter == 'R') return Task.FromException<string>(new IOException());
                if (letter != 'Q') return Task.FromResult("ready");
                asked++;
                return unanswered.Task;
            }
            var items = new List<VolumeInfo> { system, quick, late, absent };
            var devices = Task.FromResult(new Dictionary<int, string>());
            var pending = DriveReader.EjectTargets(items, 0, 'C', devices, letter => Task.FromResult(new List<int> { letter }), Name);
            check(pending != null && !pending.IsCompleted && quick.Eject?.VolumeName == "ready" && late.Eject == null && system.Eject == null,
                "a stalled volume name holds up neither Overview nor the ready device's eject target");
            unanswered.SetResult("late");
            check(pending != null && pending.Wait(2000) && late.Eject?.VolumeName == "late" && asked == 1 && absent.Eject == null,
                "a late volume name finishes once, and an unreadable identity never offers eject");
            var boot = new TaskCompletionSource<List<int>>();
            var unknown = new VolumeInfo { Letter = 'T', Kind = DriveKind.Removable };
            pending = DriveReader.EjectTargets(new List<VolumeInfo> { unknown }, 0, 'C', devices, _ => boot.Task, Name);
            check(pending != null && !pending.IsCompleted && unknown.Eject == null, "waiting for Windows' own disk also respects the Overview deadline");
            boot.SetResult(new List<int> { 7 });
            check(pending != null && pending.Wait(2000) && unknown.Eject == null, "a late system disk match is excluded from eject");
        }

        /// <summary>One drive that keeps its answer to itself: Windows' own is made to.</summary>
        static void Holding(Action<bool, string> check)
        {
            string held = Path.GetPathRoot(Environment.SystemDirectory);
            int asked = 0;
            using var answer = new ManualResetEvent(false);
            VolumeInfo.BeforeDevice = root =>
            {
                if (root != held) return;
                Interlocked.Increment(ref asked);
                answer.WaitOne();
            };
            try
            {
                var late = new List<string>();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var drives = VolumeInfo.GetAll(localOnly: true, late: late);
                var there = drives.Find(v => v.Root == held);
                check(clock.ElapsedMilliseconds < 5000 && late.Contains(held) && there != null && there.TotalBytes > 0 && there.BusType == "",
                    "a drive that does not answer is listed in time with what Windows knows of it");
                VolumeInfo.GetAll(localOnly: true, late: new List<string>());
                check(asked == 1, "a drive is not asked again while its answer is still to come");
                answer.Set();
                check(VolumeInfo.Ask(held).Result is { IsReady: true } answered && answered.Root == held, "its answer is taken when it comes");
            }
            finally
            {
                answer.Set();
                VolumeInfo.BeforeDevice = null;
            }
        }

        static void Put16(byte[] b, int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
        static void Put32(byte[] b, int at, uint v) => BitConverter.GetBytes(v).CopyTo(b, at);
        static void Put64(byte[] b, int at, long v) => BitConverter.GetBytes(v).CopyTo(b, at);

        static byte[] NvmeLog(int warning = 0, int kelvin = 330, int spare = 100, int threshold = 10, int used = 3, long media = 0)
        {
            var log = new byte[512];
            log[0] = (byte)warning;
            Put16(log, 1, kelvin);
            log[3] = (byte)spare;
            log[4] = (byte)threshold;
            log[5] = (byte)used;
            Put64(log, 32, 1_000_000);       // data units read: thousands of 512-byte sectors
            Put64(log, 48, 2_000_000);
            Put64(log, 112, 765);
            Put64(log, 128, 12_675);
            Put64(log, 144, 30);
            Put64(log, 160, media);
            Put64(log, 176, 2);
            Put32(log, 192, 1226);
            Put32(log, 196, 413);
            Put64(log, 64, 9_000_000);       // read and write commands, minutes busy
            Put64(log, 80, 7_000_000);
            Put64(log, 96, 640);
            Put16(log, 200, 330);            // sensor 1 at 57 °C, sensor 2 at 63 °C, the rest not there
            Put16(log, 202, 336);
            Put32(log, 216, 4);              // slowed down lightly 4 times for 95 s; never heavily
            Put32(log, 224, 95);
            return log;
        }

        static DriveHealth Nvme(byte[] log)
        {
            var d = new DriveHealth { Bus = "NVMe", Ssd = true, Serial = "x" };
            DriveParse.NvmeHealth(log, d);
            d.Judge();
            return d;
        }

        static void Nvme(Action<bool, string> check)
        {
            var d = Nvme(NvmeLog());
            check(d.CriticalWarning == 0 && d.TempC == 57 && d.SparePercent == 100 && d.SpareThresholdPercent == 10 && d.LifeUsedPercent == 3 &&
                  d.BytesRead == 512_000_000_000 && d.BytesWritten == 1_024_000_000_000 && d.PowerCycles == 765 && d.PowerOnHours == 12_675 &&
                  d.UnsafeShutdowns == 30 && d.MediaErrors == 0 && d.ErrorLogEntries == 2 && d.MinutesOverWarning == 1226 && d.MinutesOverCritical == 413,
                  $"an NVMe health log is read field by field ({d.TempC} °C, {d.LifeUsedPercent}% used, {DriveHealth.MakerBytes(d.BytesWritten ?? 0)} written, {d.PowerOnHours} hours)");
            check(d.HostReads == 9_000_000 && d.HostWrites == 7_000_000 && d.BusyMinutes == 640 && d.SensorsC != null && d.SensorsC.Length == 2 &&
                  d.SensorsC[0] == 57 && d.SensorsC[1] == 63 && d.ThrottleCount == 4 && d.ThrottleSeconds == 95 && d.HeavyThrottleCount == 0 && d.HeavyThrottleSeconds == 0,
                  "the NVMe log's commands, busy time, extra temperature sensors (those at 0 left out) and cooling slowdowns are read");
            check(d.Verdict == HealthVerdict.Good && d.Reasons.Count == 0 && d.Hot && d.VerdictText == "Ran hot", "a drive with nothing wrong in its log but hours above its critical temperature is well, and is said to have run hot");
            d.MinutesOverCritical = 0;
            int well = d.Concern;
            check(d.Verdict == HealthVerdict.Good && !d.Hot && d.VerdictText == "Good" && DriveAdvice.For(d).All(a => a.Level == AdviceLevel.Tip),
                "a drive with nothing wrong in its log is judged good, with no reasons, and nothing more than tips to give");
            (d.TempC, d.TempWarnC) = (84, 82);
            check(d.Hot && d.VerdictText == "Running hot" && d.Concern > well && d.Concern < 2 * (int)HealthVerdict.Watch && DriveAdvice.Heat(d, english => english).Contains("84 °C"),
                "a drive that is too hot now is said to be running hot, and comes between the good ones and those to keep an eye on");
            var spare = Nvme(NvmeLog(spare: 4));
            var unreliable = Nvme(NvmeLog(warning: 0x04));
            var readOnly = Nvme(NvmeLog(warning: 0x08));
            check(spare.Verdict == HealthVerdict.Bad && spare.ReasonText.Contains("4%") && unreliable.Verdict == HealthVerdict.Bad && readOnly.Verdict == HealthVerdict.Bad &&
                  readOnly.ReasonText.Contains("read-only"),
                  "spare room below its limit, \"no longer reliable\" and read-only are each told as \"back it up now\" (" + spare.ReasonText + ")");
            var worn = Nvme(NvmeLog(used: 95));
            var errors = Nvme(NvmeLog(media: 3));
            var hot = Nvme(NvmeLog(warning: 0x02));
            check(worn.Verdict == HealthVerdict.Watch && errors.Verdict == HealthVerdict.Watch && errors.ReasonText.Contains("3 read or write errors") && hot.Verdict == HealthVerdict.Watch,
                  "95% of its life used, data errors and its own heat warning are each told as \"keep an eye on it\"");
            var none = new DriveHealth { Bus = "USB" };
            none.Judge();
            check(none.Verdict == HealthVerdict.Unknown && none.VerdictText == "Not reported" && !none.HasHealth, "a drive that reports nothing is said not to - never called good");
            var cold = Nvme(NvmeLog(kelvin: 0));
            check(cold.TempC == null, "a temperature of 0 kelvin (not reported) is no temperature, not -273 °C");
            var mixed = Nvme(NvmeLog(spare: 4, used: 95));
            check(mixed.Verdict == HealthVerdict.Bad && mixed.Reasons.Count == 2, "the worst reason decides, and every reason is said");
        }

        static byte[] Smart(params (byte Id, byte Current, long Raw)[] attrs)
        {
            var b = new byte[512];
            Put16(b, 0, 0x10);
            for (int i = 0; i < attrs.Length; i++)
            {
                int at = 2 + i * 12;
                b[at] = attrs[i].Id;
                b[at + 3] = attrs[i].Current;
                b[at + 4] = attrs[i].Current;
                for (int k = 0; k < 6; k++) b[at + 5 + k] = (byte)(attrs[i].Raw >> (8 * k));
            }
            return b;
        }

        static byte[] Identify(int caps, int now, int rate, string firmware = "01.01H01", int sets = 0, int sets2 = 0, int trim = 0, int sata = 0, int major = 0, int transport = 0)
        {
            var id = new byte[512];
            for (int i = 0; i < 8; i++) id[23 * 2 + (i ^ 1)] = (byte)(i < firmware.Length ? firmware[i] : ' ');   // byte-swapped words
            Put16(id, 76 * 2, caps);
            Put16(id, 77 * 2, now);
            Put16(id, 78 * 2, sata);
            Put16(id, 80 * 2, major);
            Put16(id, 82 * 2, sets);
            Put16(id, 83 * 2, sets2);
            Put16(id, 169 * 2, trim);
            Put16(id, 217 * 2, rate);
            Put16(id, 222 * 2, transport);
            return id;
        }

        /// <summary>A disk in a USB case, and the chip in between: which commands it takes, and how it hands over what it is asked.</summary>
        sealed class Chip
        {
            internal byte[] Id, Values, Limits;
            internal int Takes = 16;                    // the length of the commands it knows; 0: none
            internal bool? Failing = false;             // null: it does not give the registers
            internal bool Rests, Fixed, Blank;          // spun down; sense data the older way; it says yes to all and gives nothing
            internal readonly List<string> Asked = new List<string>();

            internal bool Send(byte[] command, byte[] data, byte[] sense)
            {
                Asked.Add(BitConverter.ToString(command));
                if (Blank) return true;
                if (command.Length != Takes) return false;
                bool whole = Takes == 16;
                byte asked = command[whole ? 14 : 9], feature = command[whole ? 4 : 3];
                byte[] gives = asked == 0xEC ? Id : asked == 0xB0 && feature == 0xD0 ? Values : asked == 0xB0 && feature == 0xD1 ? Limits : null;
                if (data.Length > 0)
                {
                    gives?.CopyTo(data, 0);
                    if (asked != 0xEC) Rests = false;   // (it had to spin up)
                    return gives != null;
                }
                if (Failing == null) return true;
                byte count = (byte)(asked == 0xE5 && !Rests ? 0xFF : 0), middle = (byte)(asked == 0xE5 ? 0 : Failing == true ? 0xF4 : 0x4F), high = (byte)(asked == 0xE5 ? 0 : Failing == true ? 0x2C : 0xC2);
                if (Fixed) (sense[0], sense[2], sense[4], sense[6], sense[10], sense[11], sense[13]) = (0x70, 1, 0x50, count, middle, high, 0x1D);
                else (sense[0], sense[1], sense[8], sense[9], sense[13], sense[17], sense[19], sense[21]) = (0x72, 1, 9, 12, count, middle, high, 0x50);
                return true;
            }

            internal DriveHealth Read(bool wake = false)
            {
                var d = new DriveHealth { Model = "A case", Bus = "USB" };
                AtaBridge.Read(d, Send, wake);
                d.Judge();
                return d;
            }
        }

        static byte[] Summed(byte[] b)
        {
            b[511] = 0;
            b[511] = (byte)-b.Sum(x => x);
            return b;
        }

        static void Bridges(Action<bool, string> check)
        {
            byte[] Id(int sectorWords = 0)
            {
                var id = Identify(0x970E, 0x0076, 7200, sets: 1);
                for (int i = 0; i < 40; i++) id[54 + (i ^ 1)] = (byte)(i < 9 ? "WDC WD241"[i] : ' ');
                if (sectorWords > 0) { Put16(id, 106 * 2, 0x5000); Put32(id, 117 * 2, (uint)sectorWords); }
                id[510] = 0xA5;
                return Summed(id);
            }
            byte[] Values(byte current = 100)
            {
                var b = Smart((5, current, 0), (9, 90, 7_000), (194, 60, 36), (197, 100, 2), (241, 100, 1_000));
                b[3] = 1;       // (attribute 5 warns of failure)
                return Summed(b);
            }
            var limits = new byte[512];
            limits[2] = 5; limits[3] = 10;
            Summed(limits);

            var chip = new Chip { Id = Id(), Values = Values() };
            var d = chip.Read();
            check(d.Attributes?.Length == 5 && d.TempC == 36 && d.PowerOnHours == 7_000 && d.Pending == 2 && d.FailurePredicted == false && d.Verdict == HealthVerdict.Watch && d.Ssd == false && d.Rpm == 7200 &&
                  d.Link == "" && d.BytesWritten == 512_000 && d.Model == "A case" && d.Kind == "USB hard disk",
                  $"a hard disk in a USB case or DAS is read through the chip in between: {d.VerdictText}, {d.TempC} °C, {d.PowerOnHours:N0} hours");
            check(chip.Asked.SequenceEqual(new[] { "85-08-0E-00-00-00-01-00-00-00-00-00-00-00-EC-00", "85-06-2C-00-00-00-00-00-00-00-00-00-00-00-E5-00",
                    "85-08-0E-00-D0-00-01-00-00-00-4F-00-C2-00-B0-00", "85-08-0E-00-D1-00-01-00-01-00-4F-00-C2-00-B0-00", "85-06-2C-00-DA-00-00-00-00-00-4F-00-C2-00-B0-00" }), "with the questions of the standard and no other: " + string.Join(", ", chip.Asked));

            chip = new Chip { Id = Id(), Values = Values(), Takes = 12, Fixed = true };
            d = chip.Read();
            check(d.TempC == 36 && d.FailurePredicted == false && chip.Asked[1] == "A1-08-0E-00-01-00-00-00-00-EC-00-00" && chip.Asked.Count == 6 && chip.Asked.Skip(1).All(asked => asked.StartsWith("A1-")), "a chip that only takes the short commands is asked with those");

            check(new Chip { Id = Id(), Values = Values(), Failing = true }.Read().Verdict == HealthVerdict.Bad && new Chip { Id = Id(), Values = Values(), Failing = true, Fixed = true }.Read().FailurePredicted == true,
                  "a disk that expects to fail says so through the chip too");
            var worn = new Chip { Id = Id(), Values = Values(10), Limits = limits, Failing = null }.Read();
            var sound = new Chip { Id = Id(), Values = Values(11), Limits = limits, Failing = null }.Read();
            var unsaid = new Chip { Id = Id(), Values = Values(), Failing = null }.Read();
            check(worn.Attributes[0].Limit == 10 && worn.Attributes.Skip(1).All(a => a.Limit == 0) && unsaid.Attributes.All(a => a.Limit == 0) && unsaid.Attributes.Length == 5,
                  "each value has the limit its maker set for it, and none where there is none or the chip does not tell");
            check(worn.FailurePredicted == true && sound.FailurePredicted == false && unsaid.FailurePredicted == null && unsaid.TempC == 36, "where the chip keeps that verdict to itself, the values and their limits tell");

            chip = new Chip { Id = Id(), Values = Values(), Rests = true };
            d = chip.Read();
            check(d.Asleep && !d.HasHealth && chip.Rests && d.VerdictText == "Resting", "a disk that rests in its case is not woken");
            check(chip.Read(wake: true).TempC == 36, "and is read once that is asked for");

            var spoiled = Values();
            spoiled[20]++;
            var empty = new Chip { Blank = true }.Read();
            var none = new Chip { Takes = 0 }.Read();
            check(!empty.HasHealth && !none.HasHealth && !new Chip { Id = Id(), Values = spoiled }.Read().HasHealth && !new Chip { Id = Id(), Values = new byte[512] }.Read().HasHealth && empty.Verdict == HealthVerdict.Unknown,
                  "a chip that passes nothing on, or nothing that is right, leaves the drive as not reported - never as good");
            check(new Chip { Id = Id(2048), Values = Values() }.Read().BytesWritten == 4_096_000, "what was written is counted in the drive's own sectors");
        }

        static void Ata(Action<bool, string> check)
        {
            // a hard disk: as a real 7200 rpm SATA disk answered, with a few numbers changed to see them read
            var hdd = new DriveHealth { Bus = "SATA", Serial = "y" };
            DriveParse.AtaIdentify(Identify(0x970E, 0x0076, 7200), hdd);
            var stats = new byte[512];
            long Valid(long v) => v | 3L << 62;
            Put64(stats, 8, Valid(765));
            Put64(stats, 16, Valid(12_751));
            Put64(stats, 24, Valid(30_508_000_479));
            Put64(stats, 40, 1L << 63 | 99);      // supported, but not valid now: left alone
            DriveParse.AtaDeviceStatistics(stats, hdd);
            DriveParse.AtaAttributes(Smart((1, 100, 0), (5, 100, 8), (9, 100, 99_999), (12, 100, 999), (194, 63, 0x0033_0025_0021), (197, 100, 0), (198, 100, 0), (199, 100, 3)), hdd);
            hdd.FailurePredicted = false;
            hdd.Judge();
            check(hdd.Ssd == false && hdd.Rpm == 7200 && hdd.Firmware == "01.01H01" && hdd.LinkGen == 3 && hdd.LinkMaxGen == 3 && !hdd.LinkSlower && hdd.Link == "SATA 6 Gb/s" &&
                  hdd.Kind == "Hard disk, 7200 rpm",
                  $"ATA IDENTIFY gives the firmware, the SATA link ({hdd.Link}) and the rotation rate ({hdd.Kind})");
            check(hdd.PowerOnHours == 12_751 && hdd.PowerCycles == 765 && hdd.BytesWritten == 30_508_000_479L * 512 && hdd.BytesRead == null,
                  "device statistics give hours, starts and data written; an entry not marked valid is left out; they win over the SMART attributes' own counts");
            check(hdd.TempC == 33 && hdd.Reallocated == 8 && hdd.Pending == 0 && hdd.Uncorrectable == 0 && hdd.CrcErrors == 3 && hdd.Attributes.Length == 8,
                  $"SMART attributes: the temperature from its lowest byte ({hdd.TempC} °C, not the lowest and highest kept above it), replaced sectors, cable errors");
            check(hdd.Verdict == HealthVerdict.Watch && hdd.ReasonText == "8 worn-out sectors were replaced by spares.", "replaced sectors are \"keep an eye on it\": " + hdd.ReasonText);
            var failing = new DriveHealth { Bus = "SATA" };
            DriveParse.AtaAttributes(Smart((5, 100, 0)), failing);
            failing.FailurePredicted = true;
            failing.Judge();
            check(failing.Verdict == HealthVerdict.Bad, "a drive that predicts its own failure is \"back it up now\"");

            // a SATA SSD on a slower port: its life from the attribute that counts down, the best known one first
            var ssd = new DriveHealth { Bus = "SATA" };
            DriveParse.AtaIdentify(Identify(0x000E, 0x0004, 1), ssd);
            DriveParse.AtaAttributes(Smart((177, 90, 12), (231, 87, 0), (9, 100, 400)), ssd);
            ssd.Judge();
            check(ssd.Ssd == true && ssd.LifeUsedPercent == 13 && ssd.PowerOnHours == 400 && ssd.LinkGen == 2 && ssd.LinkMaxGen == 3 && ssd.LinkSlower && ssd.Kind == "SATA SSD",
                  $"a SATA SSD: rotation rate 1, life used from attribute 231 before 177 ({ssd.LifeUsedPercent}%), and a 3 Gb/s link below the 6 it can do");
            // 233 is what is left of its life on an Intel; on the others it counts what was written and stays at 100
            DriveHealth Worn(string model, params (byte, byte, long)[] attrs)
            {
                var d = new DriveHealth { Bus = "SATA", Ssd = true, Model = model };
                DriveParse.AtaAttributes(Smart(attrs), d);
                return d;
            }
            var intel = Worn("INTEL SSDSC2BB480G4", (233, 62, 0), (231, 100, 0));
            var phison = Worn("KINGSTON SA400S37240G", (233, 100, 7_000), (231, 38, 0));
            var written = Worn("WDC WDS500G2B0A", (233, 100, 7_000));
            check(intel.LifeUsedPercent == 38 && phison.LifeUsedPercent == 62 && written.LifeUsedPercent == null,
                  $"attribute 233 is an Intel SSD's life left ({intel.LifeUsedPercent}% used); on other makers' it is not taken for that ({phison.LifeUsedPercent}% from 231)");
            // the drive's own word on it, the same on every make, goes before its attributes
            var page7 = new byte[512];
            page7[2] = 7;
            Put64(page7, 8, Valid(17));
            var own = new DriveHealth { Bus = "SATA", Ssd = true };
            DriveParse.AtaWear(page7, own);
            DriveParse.AtaAttributes(Smart((231, 100, 0)), own);
            var none7 = new DriveHealth { Bus = "SATA", Ssd = true };
            page7[2] = 1;
            DriveParse.AtaWear(page7, none7);       // another page: a drive without this one
            page7[2] = 7;
            Put64(page7, 8, 1L << 63 | 17);         // supported, but not valid now
            DriveParse.AtaWear(page7, none7);
            check(own.LifeUsedPercent == 17 && none7.LifeUsedPercent == null, $"an SSD's own \"percentage used\" is taken before its attributes ({own.LifeUsedPercent}%), and only from its page and when valid");
            // a disk without 512-byte sectors counts in its own
            var big = new DriveHealth { Bus = "SATA", Model = "ST18000NM000J" };
            DriveParse.AtaIdentify(Identify(0x970E, 0x0076, 7200), big);
            DriveParse.AtaAttributes(Smart((241, 100, 4_000), (242, 100, 9_000)), big, 4096);
            var bigStats = new DriveHealth { Bus = "SATA" };
            DriveParse.AtaDeviceStatistics(stats, bigStats, 4096);
            check(big.BytesWritten == 4_000L * 4096 && big.BytesRead == 9_000L * 4096 && bigStats.BytesWritten == 30_508_000_479L * 4096,
                  "a disk with 4,096-byte sectors counts what was written and read in those");
            DriveHealth Totals(string model, int rate)
            {
                var d = new DriveHealth { Bus = "SATA", Model = model };
                DriveParse.AtaIdentify(Identify(0x000E, 0x0004, rate), d);
                DriveParse.AtaAttributes(Smart((241, 100, 4_000), (242, 100, 9_000)), d);
                return d;
            }
            // what it can do and which standards it follows, as IDENTIFY DEVICE says (word 83 counts only with its top bits 01)
            var full = new DriveHealth { Bus = "SATA" };
            DriveParse.AtaIdentify(Identify(0x010E, 0x0006, 1, sets: 0x0001, sets2: 0x4608, trim: 1, sata: 0x0100, major: 0x07F0, transport: 0x10FF), full);
            var unsure = new DriveHealth { Bus = "SATA" };
            DriveParse.AtaIdentify(Identify(0x000E, 0x0006, 1, sets: 0x0001, sets2: 0x0608, major: 0xFFFF, transport: 0x00FF), unsure);
            check(full.Features == "S.M.A.R.T., 48-bit LBA, NCQ, TRIM, APM, AAM, DevSleep" && full.Standard == "ACS-3, SATA 3.2" &&
                  unsure.Features == "S.M.A.R.T." && unsure.Standard == "",
                  $"IDENTIFY gives the features ({full.Features}) and standards ({full.Standard}); words that are not valid give nothing");
            var cut = new DriveHealth { Bus = "SATA", Ssd = true };
            DriveParse.AtaAttributes(Smart((174, 100, 41), (12, 100, 900)), cut);
            var disk174 = new DriveHealth { Bus = "SATA", Ssd = false };
            DriveParse.AtaAttributes(Smart((174, 100, 41)), disk174);
            check(cut.UnsafeShutdowns == 41 && disk174.UnsafeShutdowns == null, "an SSD's attribute 174 counts power lost without warning; a hard disk's is left alone");
            var kingston = Totals("KINGSTON SA400S37240G", 1);
            var samsung = Totals("Samsung SSD 870 EVO 1TB", 1);
            var disk = Totals("ST4000DM004-2CV104", 5400);
            check(kingston.BytesWritten == null && kingston.BytesRead == null && samsung.BytesWritten == 4_000L * 512 && samsung.BytesRead == 9_000L * 512 &&
                  disk.BytesWritten == 4_000L * 512 && disk.BytesRead == 9_000L * 512,
                  "attributes 241 and 242 count sectors on hard disks and Samsung SSDs; on other SSDs, whose units vary by maker, they give no total");

            var t = new byte[40];
            Put32(t, 0, 1);
            Put32(t, 4, 40);
            Put16(t, 8, 89);
            Put16(t, 10, 87);
            Put16(t, 12, 1);
            Put16(t, 24 + 2, 60);
            var withTemp = new DriveHealth();
            DriveParse.Temperature(t, 40, withTemp);
            var noCritical = new DriveHealth();
            Put16(t, 8, -32768);
            DriveParse.Temperature(t, 40, noCritical);
            check(withTemp.TempC == 60 && withTemp.TempWarnC == 87 && withTemp.TempCritC == 89 && withTemp.WarnAt == 87 && noCritical.TempCritC == null,
                  "Windows' temperature property: the sensor's reading and the warning and critical temperatures, -32768 being none");
            check(new DriveHealth { Ssd = false }.WarnAt == 55 && new DriveHealth { Ssd = true }.WarnAt == 70, "without its own warning temperature a drive is judged by a usual one for its kind");

            var st = new byte[16];
            Put16(st, 0, 2026); Put16(st, 2, 12); Put16(st, 6, 1); Put16(st, 8, 13); Put16(st, 10, 5);
            var bad = (byte[])st.Clone();
            Put16(bad, 2, 13);
            check(DriveParse.OptimizeTime(st) == new DateTime(2026, 12, 1, 13, 5, 0) && DriveParse.OptimizeTime(bad) == null && DriveParse.OptimizeTime(null) == null,
                  "the time Optimize Drives keeps of its last run is read, and a date that cannot be is none");
            check(DriveHealth.Hours(12_751) == "1 year 166 days" && DriveHealth.Hours(30) == "30 hours" && DriveHealth.Hours(24 * 365) == "1 year" &&
                  DriveHealth.MakerBytes(77_470_000_000_000) == 77.5.ToString("0.0") + " TB",
                  "hours read as years and days, and bytes as drive makers count them");
        }

        static DriveVolume Vol(char l, long totalGb, long freeGb, int? frag = 0, int daysAgo = 1) => new DriveVolume
        {
            Info = new VolumeInfo { Root = l + @":\", Letter = l, FileSystem = "NTFS", TotalBytes = totalGb << 30, FreeBytes = freeGb << 30, Kind = DriveKind.Fixed, IsReady = true },
            Optimized = DateTime.Now.AddDays(-daysAgo),
            FragmentedPercent = frag,
        };

        static void Advice(Action<bool, string> check)
        {
            var fine = Nvme(NvmeLog());
            fine.MinutesOverWarning = 0;
            fine.MinutesOverCritical = 0;
            fine.LinkGen = fine.LinkMaxGen = 4; fine.LinkWidth = fine.LinkMaxWidth = 4;
            fine.Trim = true;
            fine.WriteCache = true;
            fine.Volumes.Add(Vol('C', 1000, 400));
            check(DriveAdvice.For(fine, null, null, true).Count == 0, "a healthy, cool, roomy drive in the right slot has no advice");

            var volume = fine.Volumes[0];
            var info = volume.Info;
            check(volume.ChangeTracking == "Unknown" && !UI.TrackingSetup.Offered(info, false), "unknown journal status offers no setup");
            info.JournalActive = true;
            info.JournalTargetBytes = 96L << 20;
            check(volume.ChangeTracking.Contains(Format.Bytes(96L << 20)) && UI.TrackingSetup.Offered(info, false) && !UI.TrackingSetup.Offered(info, true),
                  "an existing journal shows its own target and only offers setup when faster rescans are off in SpaceTide");
            info.JournalActive = false;
            check(volume.ChangeTracking == "Off" && UI.TrackingSetup.Offered(info, true), "a local NTFS drive can enable its missing journal");
            info.FileSystem = "exFAT";
            check(!UI.TrackingSetup.Offered(info, false) && !DriveAdvice.For(fine, windowsSendsTrim: false).Any(x => x.Text.Contains("TRIM")),
                  "exFAT volumes offer neither NTFS setup nor advice about the NTFS TRIM setting");

            var hot = Nvme(NvmeLog());     // 1226 minutes above its warning temperature, 413 above critical
            hot.TempC = 84;
            hot.TempWarnC = 82;
            var a = DriveAdvice.For(hot);
            string now = DriveAdvice.Heat(hot, english => english);
            hot.TempC = 58;
            string before = DriveAdvice.Heat(hot, english => english);
            check(a.Count == 1 && a[0].Level == AdviceLevel.Watch && a[0].Text.Contains("air") && now.Contains("84 °C") && before.Contains("20 hours") && before.Contains("6 hours"),
                  "heat: what helps is advised once; the drive itself says that it is hot right now, or the hours it spent above its warning and critical temperatures (" + now + " / " + before + ")");
            hot.MinutesOverCritical = 0;
            check(DriveAdvice.For(hot) is var tip && tip.Count == 1 && tip[0].Level == AdviceLevel.Tip && tip[0].Text.Contains("20 hours"), "heat above the warning only is a tip, with its hours");

            var slot = Nvme(NvmeLog());
            slot.MinutesOverWarning = slot.MinutesOverCritical = 0;
            slot.LinkGen = 3; slot.LinkWidth = 4; slot.LinkMaxGen = 4; slot.LinkMaxWidth = 4;
            var s = DriveAdvice.For(slot, new SpeedResult { SeqRead = 1000, When = DateTime.Now }, new SpeedResult { SeqRead = 3400, When = DateTime.Now.AddDays(-9) });
            check(slot.LinkMBps == 3940 && s.Any(x => x.Text.Contains("PCIe 3.0 ×4") && x.Text.Contains("2 times as fast")) &&
                  s.Any(x => x.Text.Contains(1000.ToString("N0") + " MB/s") && x.Text.Contains(3940.ToString("N0"))) && s.Any(x => x.Text.Contains("slower than when tested")),
                  "an NVMe SSD in a slower slot; a speed test far below its connection; and slower than its last test - each said");

            var full = Nvme(NvmeLog());
            full.MinutesOverWarning = full.MinutesOverCritical = 0;
            full.Trim = true;
            full.Volumes.Add(Vol('C', 1000, 40));
            var trimOff = DriveAdvice.For(full, null, null, false);
            check(trimOff.Any(x => x.Action == AdviceAction.Cleanup && x.Letter == 'C' && x.Level == AdviceLevel.Watch) && trimOff.Any(x => x.Text.Contains("fsutil behavior set DisableDeleteNotify 0")),
                  "a nearly full SSD is told to make room (Cleanup), and TRIM switched off in Windows is said with how to turn it on");

            // a full drive is a slower one: said of a hard disk nearly full, and of any drive from 80 % on if its last test was slow
            bool SaysFull(bool? ssd, long free, SpeedResult test, SpeedResult earlier = null)
            {
                var drive = new DriveHealth { Bus = "SATA", Ssd = ssd, FailurePredicted = false, Attributes = new SmartAttribute[0] };
                drive.Volumes.Add(Vol('E', 1000, free));
                drive.Volumes.Add(Vol('G', 1000, 900));
                var said = DriveAdvice.For(drive, test, earlier).Where(x => x.Text.Contains("slows down as it fills up")).ToList();
                return said.Count == 1 && said[0].Letter == 'E' && said[0].Level == AdviceLevel.Tip && said[0].Action == (ssd == true ? AdviceAction.Cleanup : AdviceAction.LargestFiles);
            }
            SpeedResult Tested(char letter, double read, double write) => new SpeedResult { Letter = letter, SeqRead = read, SeqWrite = write, When = DateTime.Now };
            check(SaysFull(false, 50, null) && SaysFull(false, 150, Tested('E', 90, 120)) && SaysFull(true, 150, Tested('E', 540, 90)) && SaysFull(null, 150, Tested('E', 60, 60), Tested('E', 120, 60)),
                  "a hard disk nearly full slows down; so does any drive 80% full that was slow in its test, reading or writing, or slower than before");
            check(!SaysFull(false, 150, null) && !SaysFull(false, 150, Tested('E', 180, 180)) && !SaysFull(false, 150, Tested('G', 90, 120)) && !SaysFull(false, 500, Tested('E', 90, 120)) && !SaysFull(true, 50, Tested('E', 540, 90)),
                  "... but not one as fast as usual, one with room, or for the test of another volume; and an SSD nearly full is told once");

            var disk = new DriveHealth { Bus = "SATA", Ssd = false, PowerOnHours = 50_000, WriteCache = false, CrcErrors = 5, FailurePredicted = false, Attributes = new SmartAttribute[0] };
            disk.Volumes.Add(Vol('D', 2000, 1000, frag: 14));
            disk.Volumes.Add(Vol('G', 2000, 1000, frag: 0, daysAgo: 90));
            disk.Judge();
            var d = DriveAdvice.For(disk);
            check(d.Any(x => x.Action == AdviceAction.Optimize && x.Letter == 'D' && x.Text.Contains("14%")) && d.Any(x => x.Action == AdviceAction.Optimize && x.Letter == 'G' && x.Text.Contains("90 days")) &&
                  d.Any(x => x.Action == AdviceAction.DeviceManager) && d.Any(x => x.Text.Contains("cable")) && d.Any(x => x.Text.Contains("five years")),
                  "a hard disk: fragmented, not optimized for 90 days, write caching off, cable errors, and its age - each with what to open");

            var dying = Nvme(NvmeLog(warning: 0x04));
            dying.TempC = 90;
            var first = DriveAdvice.For(dying).FirstOrDefault();
            check(first != null && first.Level == AdviceLevel.Urgent && first.Action == AdviceAction.Backup, "a failing drive's first advice is to back it up now");

            var usb = new DriveHealth { Bus = "USB", Ssd = false, WriteCache = false };
            var u = DriveAdvice.For(usb, new SpeedResult { SeqRead = 35, When = DateTime.Now });
            check(u.Count == 1 && u[0].Text.Contains("USB 3"), "a USB drive is not told to turn write caching on (that is how Windows keeps it safe to pull out), and USB 2.0 speed is said");
        }

        static void History(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "speed-tests.txt");
            var r = new SpeedResult { When = new DateTime(2026, 12, 1, 13, 50, 17), Letter = 'F', DriveKey = "Samsung SSD 990 PRO#1a2b3c4d", FileBytes = 1L << 30,
                                      SeqRead = 6991.2, SeqWrite = 6819.4, Rnd32Read = 726.1, Rnd32Write = 499.0, Rnd1Read = 71.1, Rnd1Write = 194.7, Seconds = 24.3 };
            var back = SpeedHistory.Parse(SpeedHistory.Line(r));
            check(back != null && back.When == r.When && back.Letter == 'F' && back.DriveKey == r.DriveKey && back.FileBytes == r.FileBytes && back.SeqRead == 6991.2 && back.Rnd1Write == 194.7 && back.Seconds == 24.3,
                  "a speed test is written as a line and read back the same");
            string line = SpeedHistory.Line(r);
            var old = SpeedHistory.Parse(string.Join("\t", line.Split('\t').Take(10)));
            check(old != null && old.Rnd1Write == 194.7 && old.Seconds == 0 && old.Runs == 1 && old.Curve == null && !old.Has(SpeedRow.Large1), "a test saved before its duration was noted is still read");
            old = SpeedHistory.Parse(string.Join("\t", line.Split('\t').Take(11)));
            check(old != null && old.SeqRead == 6991.2 && old.Seconds == 24.3 && old.Read[SpeedRow.Small32].Micros == 0, "a test saved by a version with three lines is still read, with its duration");
            var rich = SpeedHistory.Parse(line);
            for (int row = 0; row < SpeedRow.All.Length; row++)
                (rich.Read[row], rich.Write[row]) = (new SpeedPoint { Mbps = Math.Round(0.655 + row, 3), Micros = 6250.125, Slowest = 14_336 }, new SpeedPoint { Mbps = 7000.5, Micros = 0.5, Slowest = 1 });
            (rich.Runs, rich.Curve) = (5, new[] { 262.4, -1, 128.1 });
            back = SpeedHistory.Parse(SpeedHistory.Line(rich));
            check(back.Runs == 5 && back.Curve.SequenceEqual(rich.Curve) && back.Read.SequenceEqual(rich.Read) && back.Write.SequenceEqual(rich.Write),
                "every line of a test, its response times, its runs and the speed over the whole disk are written and read back the same");
            var cut = SpeedHistory.Parse(SpeedHistory.Line(rich).Replace("14336", "x"));
            check(cut != null && cut.SeqRead == 0.7 && cut.Curve != null && !cut.Has(SpeedRow.Large1), "a line of a test that cannot be read leaves out only itself");
            for (int i = 0; i < 15; i++)
            {
                var x = SpeedHistory.Parse(SpeedHistory.Line(r));
                x.When = r.When.AddDays(i);
                SpeedHistory.Add(x, file);
            }
            var other = SpeedHistory.Parse(SpeedHistory.Line(r));
            other.DriveKey = "another#00000000";
            SpeedHistory.Add(other, file);
            File.AppendAllText(file, "not a test\r\n2026-12-01T13:50:17\tbroken\r\n");
            var all = SpeedHistory.Load(file);
            var mine = SpeedHistory.Of(r.DriveKey, all);
            check(all.Count == 16 && mine.Count == 15 && mine[0].When == r.When.AddDays(14) && mine[14].When == r.When && SpeedHistory.Of("another#00000000", all).Count == 1,
                  $"every test of each drive is kept, the latest first, and lines that are not tests are passed over ({all.Count} read)");
            check(SpeedTest.SizeFor(100L << 30) == 1L << 30 && SpeedTest.SizeFor(2L << 30) == 192L << 20 && SpeedTest.SizeFor(500L << 20) == 0,
                  "the test file is 1 GB, a tenth of the free space where that is less (in steps of 64 MB), and no test where not even 64 MB fits");
            VolumeInfo On(string system) => new VolumeInfo { FreeBytes = 500L << 30, FileSystem = system };
            check(SpeedTest.SizeFor(On("FAT32"), 32L << 30) == 1L << 30 && SpeedTest.SizeFor(On("FAT32"), 256L << 20) == 256L << 20 && SpeedTest.SizeFor(On("exFAT"), 32L << 30) == 32L << 30 && SpeedTest.SizeFor(On("NTFS"), 32L << 30) == 32L << 30,
                "no test file of 4 GB or more is offered on FAT32, where none fits");
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                SpeedHistory.Add(other, file);
            check(SpeedHistory.Load(file).Count == 16, "earlier tests that cannot be read at the moment are not written over");
            var picked = Vol('K', 100, 2);
            var current = Vol('K', 100, 50);
            picked.VolumeName = current.VolumeName = "volume one";
            check(picked.Matches(current) && SpeedTest.SizeFor(current.Info.FreeBytes, SpeedTest.SizeFor(picked.Info.FreeBytes)) == 192L << 20,
                "more free space after confirmation cannot make a queued test write more than agreed");
            current.VolumeName = "volume two";
            bool changed = !picked.Matches(current);
            current.VolumeName = picked.VolumeName;
            current.Info.Serial++;
            check(changed && !picked.Matches(current), "a queued speed test notices a replaced volume or a new file system on the same letter");
        }

        /// <summary>What drives counted earlier, and what has grown since.</summary>
        static void Health(string dir, Action<bool, string> check)
        {
            string file = Path.Combine(dir, "drive-health.txt");
            var day = new DateTime(2026, 11, 3, 9, 0, 0);
            DriveHealth Disk(long replaced, long waiting, string model = "Disk") => new DriveHealth { Model = model, Serial = "1", Reallocated = replaced, Pending = waiting };
            HealthRecord.Note(new[] { Disk(5, 0), Disk(0, 0, "Other") }, day, file);
            HealthRecord.Note(new[] { Disk(5, 0) }, day.AddDays(20), file);
            check(HealthRecord.Load(file).Count == 2, "a drive that counts nothing new gets no new line");
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                check(HealthRecord.Note(new[] { Disk(7, 0) }, day.AddDays(30), file).Count == 0, "a record that cannot be read at the moment says nothing");
            check(HealthRecord.Load(file).Count == 2, "... and is not written over");
            var before = HealthRecord.Note(new[] { Disk(8, 0) }, day.AddDays(40), file);
            check(before.Count == 2 && HealthRecord.Load(file).Count == 3, "a drive that counts more does, and the record from before is given");
            before = HealthRecord.Load(file);
            check(HealthRecord.Grown(before, Disk(8, 0), HealthRecord.Replaced, day.AddDays(55)) is (3, var since) && since == day.Date && HealthRecord.Grown(before, Disk(8, 0), HealthRecord.Waiting, day.AddDays(55)) == null &&
                HealthRecord.Grown(before, Disk(0, 0, "Other"), HealthRecord.Replaced, day.AddDays(55)) == null && HealthRecord.Grown(before, Disk(8, 0, "New"), HealthRecord.Replaced, day) == null,
                "three more replaced sectors than at the first reading, and nothing said of what did not grow");
            check(HealthRecord.Grown(before, Disk(8, 0), HealthRecord.Replaced, day.AddDays(500)) == null, "sectors replaced more than a year ago are no longer told");
            HealthRecord.Note(new[] { Disk(9, 0) }, day.AddDays(40).AddHours(2), file);
            check(HealthRecord.Load(file) is { Count: 3 } same && same[2].Counts[HealthRecord.Replaced] == 9, "a day has one line a drive, with its last counts");
            HealthRecord.Note(new[] { new DriveHealth { Model = "Disk", Serial = "1" } }, day.AddDays(60), file);
            File.AppendAllText(file, "2026-13-01\tDisk\treplaced=1\r\nbroken\r\n2026-12-01\tDisk\treplaced=x\r\n");
            check(HealthRecord.Load(file).Count == 3, "a drive that answered nothing leaves its record alone, and lines that are none are passed over");
        }

        /// <summary>Windows' reports about checking a volume: how they end, whatever the language and the letters they are written in.</summary>
        static void Checks(Action<bool, string> check)
        {
            var known = VolumeCheck.Endings.Value;
            check(new[] { CheckResult.Fine, CheckResult.Repaired, CheckResult.Problems, CheckResult.NotRepaired }.All(result => known.Any(end => end.Result == result)), "Windows says in its own language how a check can end");
            string Report(string said) => "\r\nChecking file system on X:\r\nThe type of the file system is NTFS.\r\n\r\nStage 1: Examining basic file system structure ...\r\n  1024 file records processed.      \r\n" +
                "File verification completed.\r\n\r\n\r\n\r\n" + said + "\r\n\r\n  976159743 KB total disk space.\r\n";
            foreach (var (result, said) in known) check(VolumeCheck.ResultOf(Report(said), known) == result, "a report that says so ended as " + result + ": " + said);
            string fine = known.First(end => end.Result == CheckResult.Fine).Said, problems = known.First(end => end.Result == CheckResult.Problems).Said, repaired = known.First(end => end.Result == CheckResult.Repaired).Said;
            check(VolumeCheck.ResultOf(Report(problems) + Report(repaired), known) == CheckResult.Repaired && VolumeCheck.ResultOf(Report(repaired) + Report(fine), known) == CheckResult.Fine, "the last ending counts");
            check(VolumeCheck.ResultOf(Report(string.Join("\r\n", fine.Split(' '))), known) == CheckResult.Fine, "a sentence broken into lines is still found");
            check(VolumeCheck.ResultOf(Report("The check was stopped."), known) == CheckResult.Unknown && VolumeCheck.ResultOf("", known) == CheckResult.Unknown, "a report without an ending says nothing of one");
            byte[] wide = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Report(fine))).ToArray(), bare = Encoding.Unicode.GetBytes(Report(fine)), narrow = Encoding.Default.GetBytes(Report("ok"));
            check(VolumeCheck.Decode(wide, wide.Length) == Report(fine) && VolumeCheck.Decode(bare, bare.Length) == Report(fine) && VolumeCheck.Decode(narrow, narrow.Length) == Report("ok"), "reports are read in the letters they were written in");
            string tidy = VolumeCheck.Tidy(Report(fine));
            check(!tidy.Contains("\r") && !tidy.Contains(" \n") && !tidy.Contains("\n\n\n") && tidy.StartsWith("Checking") && tidy.EndsWith("space."), "a report is shown without its empty ends of lines");
            check(VolumeCheck.Read(@"X:\there is no such volume\").Count == 0, "no reports where there are none");
            string pc = Core.ThisPc.Text();
            check(pc.Contains("Windows") && pc.IndexOf("build", StringComparison.Ordinal) == pc.LastIndexOf("build", StringComparison.Ordinal), "this PC in one line has the Windows build once: " + pc);
        }

        /// <summary>The speeds a result is held against: the right ones for each kind of drive, in order, and none where nobody can say.</summary>
        static void Usual(Action<bool, string> check)
        {
            var disk = UsualSpeed.Of(new DriveHealth { Ssd = false, Bus = "SATA" });
            var sata = UsualSpeed.Of(new DriveHealth { Ssd = true, Bus = "SATA" });
            var nvme = UsualSpeed.Of(new DriveHealth { Ssd = true, Bus = "NVMe" });
            check(disk?.Words == "usual for a hard disk" && sata?.Words == "usual for a SATA SSD" && nvme?.Words == "usual for an NVMe SSD", "each kind of drive has its own usual speeds");
            check(UsualSpeed.Of(new DriveHealth { Bus = "USB" }) == null && UsualSpeed.Of(new DriveHealth { Ssd = true, Bus = "USB" }) == null, "a USB stick has no usual speed to tell");
            foreach (var (usual, name) in new[] { (disk, "a hard disk"), (sata, "a SATA SSD"), (nvme, "an NVMe SSD") })
            {
                var rows = Enumerable.Range(0, SpeedRow.All.Length).Where(row => usual.For(row) != null).ToArray();
                check(rows.Contains(SpeedRow.Large8) && rows.Contains(SpeedRow.Small32) && rows.Contains(SpeedRow.Small1) && !rows.Contains(SpeedRow.SmallMixed) && !rows.Contains(SpeedRow.SmallThreads),
                    $"{name}: a usual speed only for the tests that others publish");
                check(rows.All(row => usual.For(row).Value is var p && 0 < p.ReadFrom && p.ReadFrom < p.ReadTo && p.ReadTo <= p.Full && 0 < p.WriteFrom && p.WriteFrom < p.WriteTo && p.WriteTo <= p.Full && p.Full == usual.Full(row)),
                    $"{name}: every band lies on its scale");
            }
            check(disk.For(SpeedRow.Large8).Value.ReadTo < sata.For(SpeedRow.Large8).Value.ReadFrom && sata.For(SpeedRow.Large8).Value.ReadTo < nvme.For(SpeedRow.Large8).Value.ReadTo, "a faster kind of drive has faster usual speeds");
            check(nvme.Full(SpeedRow.SmallThreads) >= nvme.Full(SpeedRow.Small32), "the scale of many threads is not shorter than that of one");
            bool Marked(UsualSpeed usual, int row, bool writes, double mbps) => UsualSpeed.Slower(usual, row, writes, new SpeedPoint { Mbps = mbps });
            var large = sata.For(SpeedRow.Large8).Value;
            check(Marked(sata, SpeedRow.Large8, false, large.ReadFrom - 1) && !Marked(sata, SpeedRow.Large8, false, large.ReadFrom) && Marked(sata, SpeedRow.Large8, true, large.WriteFrom - 1) && !Marked(sata, SpeedRow.Large8, true, large.WriteFrom),
                "a speed is marked when it is under what is usual, reading and writing each by its own");
            check(!Marked(sata, SpeedRow.Large8, false, 0) && !Marked(sata, SpeedRow.SmallMixed, false, 1) && !Marked(null, SpeedRow.Large8, false, 1), "nothing is marked that was not measured or has no usual speed");
            check(UI.Views.DrivesView.Change(0.034).StartsWith("+3") && UI.Views.DrivesView.Change(-0.98).StartsWith("\u221298") && UI.Views.DrivesView.Change(0.004).StartsWith("0") && UI.Views.DrivesView.Change(-0.004).StartsWith("0"),
                "the change since the test before has its sign, and none where there is no change");
        }

        static void Speed(string dir, Action<bool, string> check)
        {
            var cached = new SpeedResult();
            check(!cached.FromMemory, "nothing measured says nothing of a cache");
            cached.Read[SpeedRow.Small1].Mbps = 430;      // (the fastest drives there are)
            check(!cached.FromMemory, "the fastest drives are not taken for a cache in memory");
            cached.Read[SpeedRow.Small1].Mbps = 805;
            check(cached.FromMemory, "what no drive reaches is");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "speed test.tmp");
            var names = new List<string>();
            SpeedPlan Short(double seconds = 0.1) => new SpeedPlan { Seconds = seconds, Rows = Enumerable.Range(0, SpeedRow.All.Length).ToArray() };
            const long size = 64L << 20;
            SpeedResult live = null;
            var r = SpeedTest.Run(file, Short(0.15), size, (i, what) => names.Add(what), CancellationToken.None, measured: now => live = now.Copy());
            check(r.Error == null && names.Count == 12 && names.Count == Short().Steps && names.Distinct().Count() == 12 && Enumerable.Range(0, SpeedRow.All.Length).All(row => r.Read[row].Mbps > 0 && r.Write[row].Mbps > 0) && !File.Exists(file),
                  r.Error == null ? $"a short speed test runs all twelve steps and removes its file ({r.SeqRead:N0} / {r.SeqWrite:N0} MB/s large, {r.Rnd1Read:N1} / {r.Rnd1Write:N1} MB/s small one at a time)"
                                  : "a short speed test: " + r.Error);
            check(live != null && live.Read.SequenceEqual(r.Read) && live.Write.SequenceEqual(r.Write), "a page that follows a speed test has all of its results at the end");
            // so many requests always wait that the time each takes follows from the speed
            check(r.Error != null || Enumerable.Range(0, SpeedRow.All.Length).Where(row => !SpeedRow.All[row].Mixed).All(row => Fits(SpeedRow.All[row], r.Read[row]) && Fits(SpeedRow.All[row], r.Write[row])),
                "the response times of a speed test belong to its speeds: " + string.Join(", ", SpeedRow.All.Select((row, i) => $"{row.Code} {r.Read[i].Micros:N0} for {row.MicrosAt(r.Read[i].Mbps):N0}, writing {r.Write[i].Micros:N0} for {row.MicrosAt(r.Write[i].Mbps):N0} \u00B5s")));
            bool Fits(SpeedRow row, SpeedPoint point) => point.Slowest >= 0.98 * point.Micros && point.Micros > 0.5 * row.MicrosAt(point.Mbps) && point.Micros < 1.5 * row.MicrosAt(point.Mbps);
            double mixed = r.Read[SpeedRow.SmallMixed].Mbps / Math.Max(0.001, r.Read[SpeedRow.SmallMixed].Mbps + r.Write[SpeedRow.SmallMixed].Mbps);
            check(r.Error != null || mixed > 0.6 && mixed < 0.8, $"of a mixed load about 70 of 100 blocks are read ({mixed:P0})");
            names.Clear();
            var several = new SpeedPlan { Seconds = 0.05, Runs = 3, Rows = new[] { SpeedRow.Small1 } };
            var one = SpeedTest.Run(file, several, size, (i, what) => names.Add(what), CancellationToken.None);
            check(one.Error == null && one.Runs == 3 && names.Count == 7 && several.Steps == 7 && one.Has(SpeedRow.Small1) && !one.Has(SpeedRow.Large8) &&
                several.At(0).Row == -1 && several.At(3) == (SpeedRow.Small1, false) && several.At(4) == (SpeedRow.Small1, true) && several.At(6) == (SpeedRow.Small1, true),
                "one line of the test alone, three times: the file, three times reading, three times writing");
            var tally = new SpeedTest.Tally();
            long tick = System.Diagnostics.Stopwatch.Frequency / 1000;
            for (int i = 1; i <= 1000; i++) tally.Add(4096, (i <= 985 ? 1 : 20) * tick);
            var sum = SpeedTest.Tally.Sum(new[] { tally, new SpeedTest.Tally() }, 2);
            check(Math.Abs(sum.Mbps - 2.048) < 0.001 && Math.Abs(sum.Micros - 1285) < 2 && sum.Slowest >= 20_000 && sum.Slowest < 20_700, $"the average and the slowest one in a hundred of 1,000 answers ({sum.Micros:N0} and {sum.Slowest:N0} \u00B5s)");
            // the speed over the whole disk, of a disk that is made up
            var asked = new List<long>();
            var hill = DiskCurve.Read(11, 1L << 40, (at, bytes) => { asked.Add(at); return bytes <= 1 << 20 ? 1 : at > 1L << 39 ? -1 : 20; }, CancellationToken.None, null);
            check(hill.Length == 11 && Math.Abs(hill[0] - 209.7) < 0.1 && hill[10] == -1 && asked.Min() == 0 && asked.Max() == (1L << 40) - (4 << 20) && asked.All(at => at % (1 << 20) == 0),
                "the places read over a disk go from its start to its end, and one that cannot be read is marked");
            check(DiskCurve.Read(11, 1L << 40, (at, bytes) => -1, CancellationToken.None, null) == null, "a disk that lets nothing be read has no speeds");
            Health(dir, check);
            using (var cts = new CancellationTokenSource())
            {
                var stopped = SpeedTest.Run(file, Short(5), size, (i, what) => { if (i == 2) cts.Cancel(); }, cts.Token);
                check(stopped.Error == "Stopped" && !File.Exists(file), "a speed test stopped halfway says so, and its file is gone");
            }
            using (var cts = new CancellationTokenSource())
            {
                // in the middle of the line with 16 threads: all of them let go
                var time = System.Diagnostics.Stopwatch.StartNew();
                var stopped = SpeedTest.Run(file, new SpeedPlan { Seconds = 20, Rows = new[] { SpeedRow.SmallThreads } }, size, (i, what) => { if (i == 1) cts.CancelAfter(100); }, cts.Token);
                check(stopped.Error == "Stopped" && !File.Exists(file) && time.ElapsedMilliseconds < 10_000, $"a speed test with 16 threads stops at once ({time.ElapsedMilliseconds:N0} ms)");
            }
            var none = SpeedTest.Run(Path.Combine(dir, "no such folder", "x.tmp"), Short(), size, null, CancellationToken.None);
            check(none.Error != null && none.Error.StartsWith("The test file could not be created"), "where the test file cannot be made, that is said: " + none.Error);
            int started = 0;
            SpeedResult TryStart(CancellationToken token) => SpeedTest.Run(file, Short(), size, (i, what) => started++, token);
            uint serial = VolumeInfo.ForPath(dir).Serial;
            var wrong = SpeedTest.Run(file, Short(), size, (i, what) => started++, CancellationToken.None, serial: serial == 1 ? 2u : 1u);
            check(wrong.Error == "The drive was disconnected or replaced." && started == 0 && !File.Exists(file),
                "the speed test checks the opened file belongs to the chosen volume before writing");
            check(TryStart(new CancellationToken(true)).Error == "Stopped" && started == 0 && !File.Exists(file),
                "a cancelled speed test never starts writing");
            using (AppData.HoldWrites(new[] { dir }))
                check(TryStart(CancellationToken.None).Error == "Recover is searching that drive. Choose a different destination or finish recovery first." && started == 0 && !File.Exists(file),
                    "a recovery hold also prevents a queued or command-line speed test");
            File.WriteAllText(file, "keep this file");
            check(TryStart(CancellationToken.None).Error != null && started == 0 && File.Exists(file) && File.ReadAllText(file) == "keep this file",
                "a speed test cannot replace or delete an existing file with its test name");
            File.SetAttributes(file, FileAttributes.Hidden);
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                check(TryStart(CancellationToken.None).Error != null && started == 0 && File.Exists(file), "... nor the file of a test that runs");
            var again = TryStart(CancellationToken.None);
            check(again.Error == null && started > 0 && !File.Exists(file), "a hidden file that a power loss left behind does not keep the next test from starting (" + (again.Error ?? "it ran") + ")");
        }

        // One drive that does not answer: the others are listed all the same, and Stop does not wait for it.
        static void Unanswering(Action<bool, string> check)
        {
            // A drive can disappear after giving its model or disk number, or before either is known.
            var health = DriveReader.Each(new[] { 4, 5, 6 }, (i, d) =>
            {
                d.Model = "Disk " + i;
                if (i == 1) throw new IOException();
            }, 1000, default);
            check(!health[0].Silent && health[1].Silent && health[1].Model == "Disk 1" && !health[2].Silent,
                "a drive read that fails keeps its partial identity without losing the other drives");
            var partial = DriveReader.Volumes(new[] { 'P', 'Q', 'R', 'S' },
                letter => letter == 'R' ? throw new IOException() : new List<int> { 4 + letter - 'P' },
                (letter, _) => letter == 'Q' ? throw new IOException() : new DriveVolume { Info = new VolumeInfo { Letter = letter, Label = "read" } },
                1000, default);
            check(partial.Count == 3 && partial[0].Volume.Info.Letter == 'P' && partial[1].Numbers.Single() == 5 &&
                partial[1].Volume.Info.Letter == 'Q' && partial[1].Volume.Info.Label != "read" && partial[2].Volume.Info.Letter == 'S',
                "a missing volume keeps only its known disk number and does not lose healthy volumes");


            using var answer = new ManualResetEventSlim();
            void Read(int i, DriveHealth d)
            {
                (d.Model, d.Serial, d.Bus) = ("Disk " + i, "serial " + i, "SATA");
                if (i == 1) answer.Wait();
                d.FailurePredicted = false;
                d.Judge();
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var drives = DriveReader.Each(new[] { 4, 5, 6 }, Read, 400, CancellationToken.None);
            var silent = drives[1];
            check(clock.ElapsedMilliseconds is >= 380 and < 2000 && drives.Select(d => d.Number).SequenceEqual(new[] { 4, 5, 6 }) &&
                drives[0].Verdict == HealthVerdict.Good && drives[2].Verdict == HealthVerdict.Good && !drives[0].Silent &&
                silent.Silent && silent.Verdict == HealthVerdict.Watch && silent.Key == new DriveHealth { Model = "Disk 1", Serial = "serial 1" }.Key &&
                silent.ReasonText == "The drive did not respond when its health was checked." && DriveAdvice.For(silent).Count == 0,
                $"a drive that does not answer is listed as that, beside the others ({clock.ElapsedMilliseconds} ms)");
            // the page has the others long before that one is given up
            clock.Restart();
            long shown = 0;
            string first = null;
            DriveReader.Each(new[] { 4, 5, 6 }, Read, DriveReader.Early + 600, CancellationToken.None, (some, slow) =>
            {
                shown = clock.ElapsedMilliseconds;
                first = string.Join(" ", some.Select(d => d.Number + " " + d.Verdict));
                check(slow.Length == 1 && slow[0].Number == 5 && slow[0].Silent, "the early list names only the drive still being waited for");
            });
            check(first == "4 Good 6 Good" && shown < DriveReader.Early + 400 && clock.ElapsedMilliseconds >= DriveReader.Early + 580 && clock.ElapsedMilliseconds < DriveReader.Early + 2000,
                $"the drives that answered are there after {shown} ms, while one is still waited for");
            using (var stop = new CancellationTokenSource(300))
            {
                bool stopped = false;
                clock.Restart();
                try { DriveReader.Each(new[] { 4, 5 }, Read, 20_000, stop.Token); }
                catch (OperationCanceledException) { stopped = true; }
                check(stopped && clock.ElapsedMilliseconds < 2000, $"Stop does not wait for a drive that does not answer ({clock.ElapsedMilliseconds} ms)");
            }
            var pending = new DriveHealth { Number = -1, DevicePath = "test device" }.Unanswered();
            var gone = new DriveHealth { Number = -1 };
            var other = gone.Unanswered();
            var alias = new DriveHealth { Number = drives[0].Number };
            check(DriveReader.Present(new[] { pending, gone, drives[0], alias, drives[1], other })
                .SequenceEqual(new[] { pending, drives[0], drives[1], other }) && pending.NumberText == "?",
                "a device with no answer yet is listed separately from other pending drives, but a vanished or duplicate path is not");
            int blocked = 0, fast = 0;
            DriveHealth[] Refresh()
            {
                return DriveReader.Each(new[] { 4, 5 }, (i, d) =>
                {
                    if (i == 1) Interlocked.Increment(ref blocked);
                    else Interlocked.Increment(ref fast);
                    Read(i, d);
                }, 250, CancellationToken.None, (some, slow) => { }, i => "test drive " + i);
            }
            clock.Restart();
            var one = Refresh();
            var two = Refresh();
            check(blocked == 1 && fast == 2 && one[1].Silent && two[1].Silent && two[1].Model == "Disk 1" &&
                !one[0].Silent && !two[0].Silent && clock.ElapsedMilliseconds < 1200,
                $"refresh reads the responsive drives again without a second request to a stalled drive ({clock.ElapsedMilliseconds} ms)");

            // and so with the volumes: one whose drive is known by then is named, and none is asked a second time
            int asked = 0, waiting = 0, responsive = 0;
            List<int> On(char letter)
            {
                if (letter == 'Q') { Interlocked.Increment(ref asked); answer.Wait(); }
                return new List<int> { letter == 'P' ? 4 : 5 };
            }
            DriveVolume Volume(char letter, List<int> on)
            {
                if (letter == 'R') { Interlocked.Increment(ref waiting); answer.Wait(); }
                if (letter == 'P') Interlocked.Increment(ref responsive);
                return letter == 'S' ? null : new DriveVolume { Info = new VolumeInfo { Letter = letter, Label = "read" } };
            }
            clock.Restart();
            var volumes = DriveReader.Volumes(new[] { 'P', 'Q', 'R', 'S' }, On, Volume, 400, CancellationToken.None, "test");
            check(clock.ElapsedMilliseconds is >= 380 and < 2000 && asked == 1 && volumes.Count == 2 && volumes[0].Volume.Info.Label == "read" &&
                volumes[1].Volume.Info.Letter == 'R' && volumes[1].Volume.Info.Label != "read" && volumes[1].Numbers.Single() == 5,
                $"a volume that does not answer holds up no other either ({clock.ElapsedMilliseconds} ms)");
            var again = DriveReader.Volumes(new[] { 'R', 'Q', 'P' }, On, Volume, 400, CancellationToken.None, "test");
            check(asked == 1 && waiting == 1 && responsive == 2 && again.Count == 2 && again[0].Volume.Info.Letter == 'R' &&
                again[0].Volume.Info.Label != "read" && again[1].Volume.Info.Label == "read",
                "a refresh in another order reuses pending volume and disk lookups, but reads responsive volumes again");
            answer.Set();
            clock.Restart();
            check(DriveReader.Each(new[] { 4, 5 }, Read, 20_000, CancellationToken.None).All(d => !d.Silent) && clock.ElapsedMilliseconds < 2000, "and nothing waits longer than the drives take");
        }

        static void ThisPc(StringBuilder sb, Action<bool, string> check)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var drives = DriveReader.ReadAll();
            sw.Stop();
            char system = char.ToUpperInvariant(Environment.GetFolderPath(Environment.SpecialFolder.Windows)[0]);
            bool found = drives.Any(d => d.Volumes.Any(v => v.Info.Letter == system));
            check(drives.Count > 0 && found, $"this PC's drives are read without administrator rights: {drives.Count} in {sw.ElapsedMilliseconds:N0} ms, " +
                                             $"{drives.Count(d => d.HasHealth)} reporting their health, the system drive {system}: on one of them");
            var demo = DemoDrives.Make(DateTime.Now);
            check(demo.Select(d => d.Verdict).SequenceEqual(new[] { HealthVerdict.Good, HealthVerdict.Watch, HealthVerdict.Unknown }),
                  "the screenshots' made-up drives are judged as the pictures mean them: good, keep an eye on it, not reported");
        }
    }
}
