using System;
using System.Collections.Generic;

namespace Spacetide.Core.Drives
{
    /// <summary>What the readings of a drive add up to: nothing to do, keep an eye on it, or back it up now.</summary>
    public enum HealthVerdict { Unknown, Good, Watch, Bad }

    /// <summary>A volume on a drive, with what Windows' "Optimize Drives" last found there.</summary>
    public sealed class DriveVolume
    {
        public VolumeInfo Info;
        internal string VolumeName;

        internal static DriveVolume Capture(VolumeInfo info) =>
            new DriveVolume { Info = info, VolumeName = VolumeInfo.VolumeName(info.Letter) };

        internal bool Matches(DriveVolume now) =>
            now.Info.IsReady && Info.Letter == now.Info.Letter && Info.Kind == now.Info.Kind &&
            Info.Serial == now.Info.Serial && string.Equals(VolumeName, now.VolumeName, StringComparison.OrdinalIgnoreCase);

        /// <summary>When Windows last optimized it (defragmented a hard disk, trimmed an SSD); null: not known.</summary>
        public DateTime? Optimized;
        /// <summary>How fragmented its last optimization found it, in percent; null: not known.</summary>
        public int? FragmentedPercent;
        /// <summary>Windows' latest checks of it (chkdsk), the newest first; null: not read, or only an administrator can.</summary>
        internal System.Collections.Generic.List<VolumeCheck> Checks;

        internal string ChangeTracking => ChangeTrackingText(null);

        /// <summary>The same, with each English pattern passed through <paramref name="say"/> to translate it.</summary>
        internal string ChangeTrackingText(Func<string, string> say)
        {
            string Say(string english) => say == null ? english : say(english);
            return Info.JournalActive == true
                ? (Info.JournalTargetBytes > 0 ? string.Format(Say("On ({0} target)"), Format.Bytes(Info.JournalTargetBytes)) : Say("On"))
                : Info.JournalActive == false ? Say("Off") : Say("Unknown");
        }
    }

    /// <summary>One ATA SMART attribute as the drive reports it.</summary>
    public struct SmartAttribute
    {
        public byte Id, Current, Worst;
        public long Raw;
        /// <summary>The maker's limit: at or under it the drive says that it is failing.  0: it has none, or it is not known.</summary>
        public byte Limit;

        /// <summary>The number itself, without what drives pack above it: the lowest and highest temperature over the one now, the
        /// usual time over the last one.</summary>
        internal long Number => Id switch
        {
            190 or 194 => DriveParse.Celsius(Raw) ?? Raw,
            3 or 196 => Raw & 0xFFFF,
            5 or 9 or 12 or 174 or 187 or 197 or 198 or 199 or 240 => Raw & 0xFFFFFFFF,
            _ => Raw,
        };
    }

    /// <summary>
    /// One physical drive: what it is, how it is connected, and the health it reports about itself - an NVMe SSD's
    /// health log, a SATA drive's SMART attributes, the temperature Windows reads.  Every reading is null where the
    /// drive did not give it (a USB stick, a memory card, a drive behind a RAID controller).  Read by
    /// <see cref="DriveReader"/>, judged by <see cref="Judge"/>.
    /// </summary>
    public sealed class DriveHealth
    {
        internal string DevicePath;
        internal string NumberText => Number < 0 ? "?" : Number.ToString();
        public int Number;                      // \\.\PhysicalDriveN
        public string Model = "", Firmware = "", Serial = "";
        public string Bus = "";                 // NVMe, SATA, USB, ...
        public bool? Ssd;                       // false: a spinning disk
        public int Rpm;                         // a hard disk's speed; 0: not known or an SSD
        public long Bytes;
        public bool Removable;
        public List<DriveVolume> Volumes { get; private set; } = new List<DriveVolume>();
        /// <summary>The drive was resting (spun down) and was not woken to be read: only what Windows already knew is filled in.</summary>
        public bool Asleep;
        /// <summary>It says nothing of its health this way, and only an administrator can ask it through the chip it is behind.</summary>
        internal bool NeedsAdministrator;
        /// <summary>The drive did not answer in time: only what was known of it by then is filled in.</summary>
        public bool Silent;

        // ---- readings
        public int? TempC, TempWarnC, TempCritC;
        public int? LifeUsedPercent;            // NVMe "percentage used"; a SATA SSD's own, or 100 minus its wear attribute
        public int? SparePercent, SpareThresholdPercent;
        public long? PowerOnHours, PowerCycles, UnsafeShutdowns;
        public long? MediaErrors, ErrorLogEntries;      // NVMe
        public long? Reallocated, Pending, Uncorrectable, ReportedUncorrectable, CrcErrors;    // ATA
        public long? BytesRead, BytesWritten;
        public long? MinutesOverWarning, MinutesOverCritical;   // NVMe: time spent hot
        public int CriticalWarning = -1;        // NVMe critical warning bits; -1: not read
        public bool? FailurePredicted;          // ATA: the drive's own verdict
        public SmartAttribute[] Attributes;     // ATA: all of them, for the details
        public string Features = "";            // ATA: what it can do (S.M.A.R.T., 48-bit LBA, NCQ, TRIM, ...), for the details
        public string Standard = "";            // ATA: the newest ATA and SATA versions it follows
        public long? HostReads, HostWrites;     // NVMe: read and write commands done for the PC
        public long? BusyMinutes;               // NVMe: time spent busy with commands
        public int[] SensorsC;                  // NVMe: its temperature sensors besides the main one, °C (null where it has none)
        public long? ThrottleCount, ThrottleSeconds, HeavyThrottleCount, HeavyThrottleSeconds;   // NVMe: slowed down to cool off

        // ---- connection and settings
        public int LinkGen, LinkWidth, LinkMaxGen, LinkMaxWidth;   // PCIe 1..5 / lanes; SATA 1..3 (width 0)
        public bool? WriteCache;                // the drive's write cache is on
        public bool? FlushOff;                  // "Turn off Windows write-cache buffer flushing" is ticked
        public bool? Trim;                      // Windows' DeviceTrimDescriptor for this drive
        internal string DeviceTrim => Trim == true ? "Enabled (Windows can tell the drive which space is free to reuse)"
            : Trim == false ? "Disabled" : "Unknown";

        public HealthVerdict Verdict;
        /// <summary>Why the verdict is what it is: whole sentences, without the full stop.</summary>
        public readonly List<string> Reasons = new List<string>();
        public double ReadMs;                   // how long this drive took to read

        public bool IsNvme => Bus == "NVMe";
        public bool IsSata => Bus == "SATA" || Bus == "ATA";
        public bool IsUsb => Bus == "USB";
        public bool HasHealth => CriticalWarning >= 0 || FailurePredicted != null || Attributes != null;

        /// <summary>This drive as one that did not answer. (What is being read goes on filling the other one.)</summary>
        internal DriveHealth Unanswered()
        {
            var d = new DriveHealth { Number = Number, DevicePath = DevicePath, Model = Model, Firmware = Firmware, Serial = Serial, Bus = Bus, Ssd = Ssd, Bytes = Bytes, Removable = Removable, Silent = true };
            d.Judge();
            return d;
        }

        /// <summary>This drive as it was read, with a list of volumes of its own.</summary>
        internal DriveHealth Copy()
        {
            var d = (DriveHealth)MemberwiseClone();
            d.Volumes = new List<DriveVolume>();
            return d;
        }

        /// <summary>A key for this drive that stays the same between runs, for its speed tests (the serial number is
        /// kept only as a hash: nothing in the data folder names it).</summary>
        public string Key => Model + "#" + Hash(Serial).ToString("x8");

        static uint Hash(string s)
        {
            uint h = 2166136261;
            foreach (char c in s ?? "") h = (h ^ c) * 16777619;
            return h;
        }

        /// <summary>"NVMe SSD", "SATA SSD", "Hard disk, 7200 rpm", "USB drive" - what people call it.</summary>
        public string Kind => KindText(null);

        /// <summary>The same, with each English pattern passed through <paramref name="say"/> to translate it.</summary>
        public string KindText(Func<string, string> say)
        {
            string Say(string english) => say == null ? english : say(english);
            if (IsUsb) return Ssd == true ? Say("USB SSD") : Ssd == false ? Say("USB hard disk") : Say("USB drive");
            if (Ssd == false) return Rpm > 1 ? string.Format(Say("Hard disk, {0} rpm"), Rpm) : Say("Hard disk");
            if (IsNvme) return Say("NVMe SSD");
            if (Ssd == true) return Bus.Length > 0 ? string.Format(Say("{0} SSD"), Say(Bus)) : "SSD";
            return Bus.Length > 0 ? string.Format(Say("{0} drive"), Say(Bus)) : Say("Drive");
        }

        /// <summary>"PCIe 4.0 ×4", "SATA 6 Gb/s"; "" where not known.</summary>
        public static string LinkName(bool pcie, int gen, int width)
        {
            if (gen <= 0) return "";
            if (pcie) return $"PCIe {gen}.0" + (width > 0 ? $" ×{width}" : "");
            return gen == 1 ? "SATA 1.5 Gb/s" : gen == 2 ? "SATA 3 Gb/s" : gen == 3 ? "SATA 6 Gb/s" : "";
        }

        public string Link => LinkName(IsNvme, LinkGen, LinkWidth);
        public string LinkMax => LinkName(IsNvme, LinkMaxGen, LinkMaxWidth);

        /// <summary>Connected below what the drive can do (a slower slot or port).</summary>
        public bool LinkSlower => LinkGen > 0 && LinkMaxGen > 0 && (LinkGen < LinkMaxGen || (IsNvme && LinkWidth > 0 && LinkWidth < LinkMaxWidth));

        /// <summary>The most a connection can carry, in MB/s (after the link's own overhead); 0: not known.  PCIe
        /// 3.0 carries about 985 MB/s a lane and doubles with each generation; SATA 6 Gb/s about 600 MB/s.</summary>
        public static double Carries(bool pcie, int gen, int width)
        {
            if (gen <= 0) return 0;
            if (!pcie) return gen == 1 ? 150 : gen == 2 ? 300 : 600;
            double lane = gen == 1 ? 250 : gen == 2 ? 500 : 985 * Math.Pow(2, gen - 3);
            return lane * Math.Max(1, width);
        }

        public double LinkMBps => Carries(IsNvme, LinkGen, LinkWidth);
        public double LinkMaxMBps => Carries(IsNvme, LinkMaxGen, LinkMaxWidth > 0 ? LinkMaxWidth : LinkWidth);

        /// <summary>The warning temperature to judge by: the drive's own, or a usual one for its kind.</summary>
        public int WarnAt => TempWarnC is int w && w > 30 && w < 120 ? w : Ssd == false ? 55 : 70;

        /// <summary>Works out <see cref="Verdict"/> and <see cref="Reasons"/> from the readings.  Only what the
        /// drive itself counts as damage or wear decides it - heat, a slow link or a full drive are advice
        /// (<see cref="DriveAdvice"/>), not ill health.</summary>
        public void Judge()
        {
            Reasons.Clear();
            Verdict = Weigh(Reasons, null);
        }

        /// <summary>The verdict, with each reason added to <paramref name="reasons"/>; each English pattern is passed
        /// through <paramref name="say"/> (null: English) to translate it.</summary>
        HealthVerdict Weigh(List<string> reasons, Func<string, string> say)
        {
            string Say(string english) => say == null ? english : say(english);
            string N(long? n) => (n ?? 0).ToString("N0");
            var verdict = HasHealth ? HealthVerdict.Good : HealthVerdict.Unknown;
            void Bad(string why) { verdict = HealthVerdict.Bad; reasons.Add(why); }
            void Watch(string why) { if (verdict != HealthVerdict.Bad) verdict = HealthVerdict.Watch; reasons.Add(why); }

            if (Silent) Watch(Say("The drive did not respond when its health was checked"));
            if (CriticalWarning > 0)
            {
                if ((CriticalWarning & 0x01) != 0) Bad(Say("The drive's spare capacity for worn-out cells is nearly used up"));
                if ((CriticalWarning & 0x04) != 0) Bad(Say("The drive reports that it is no longer reliable"));
                if ((CriticalWarning & 0x08) != 0) Bad(Say("The drive switched to read-only to protect your data"));
                if ((CriticalWarning & 0x10) != 0) Bad(Say("The drive's power-loss protection has failed"));
                if ((CriticalWarning & 0x02) != 0) Watch(Say("The drive reports that it is too hot or too cold"));
            }
            if (SparePercent is int spare && SpareThresholdPercent is int thr && thr > 0 && spare < thr && (CriticalWarning & 0x01) == 0)
                Bad(string.Format(Say("The drive's spare capacity is down to {0}% (limit: {1}%)"), spare, thr));
            if (FailurePredicted == true) Bad(Say("The drive reports that it may fail soon"));
            if (LifeUsedPercent is int used)
            {
                if (used >= 100) Watch(string.Format(Say("The drive has exceeded its rated write life ({0}%)"), used));
                else if (used >= 90) Watch(string.Format(Say("The drive has used {0}% of its rated write life"), used));
            }
            if (MediaErrors > 0) Watch(MediaErrors == 1 ? Say("The drive reported 1 read or write error") : string.Format(Say("The drive reported {0} read or write errors"), N(MediaErrors)));
            if (Reallocated > 0) Watch(Reallocated == 1 ? Say("1 worn-out sector was replaced by a spare") : string.Format(Say("{0} worn-out sectors were replaced by spares"), N(Reallocated)));
            if (Pending > 0) Watch(Pending == 1 ? Say("1 sector is waiting to be replaced (hard to read)") : string.Format(Say("{0} sectors are waiting to be replaced (hard to read)"), N(Pending)));
            if (Uncorrectable > 0) Watch(Uncorrectable == 1 ? Say("1 sector could not be read at all") : string.Format(Say("{0} sectors could not be read at all"), N(Uncorrectable)));
            else if (ReportedUncorrectable > 0) Watch(ReportedUncorrectable == 1 ? Say("The drive reported 1 uncorrectable read error") : string.Format(Say("The drive reported {0} uncorrectable read errors"), N(ReportedUncorrectable)));
            return verdict;
        }

        /// <summary>The reasons as they are read out: "Its spare room is down to 4%. 8 worn-out sectors were replaced by spares."</summary>
        public string ReasonText => Reasons.Count == 0 ? "" : string.Join(". ", Reasons) + ".";

        /// <summary>The same, with each English pattern passed through <paramref name="say"/> to translate it.</summary>
        public string ReasonTextIn(Func<string, string> say)
        {
            var reasons = new List<string>();
            Weigh(reasons, say);
            return reasons.Count == 0 ? "" : string.Join(". ", reasons) + ".";
        }

        /// <summary>Hotter than it warns at, or once above what it calls critical.  That is no damage, so the verdict stays, but
        /// what the pages say of the drive is not "Good" while they advise to cool it (<see cref="DriveAdvice.Heat"/>).</summary>
        public bool Hot => TempC >= WarnAt || MinutesOverCritical > 0;

        /// <summary>The states in their order, from nothing known to about to fail; a good drive that is or was too hot comes before the rest of the good ones.</summary>
        public int Concern => 2 * (int)Verdict + (Verdict == HealthVerdict.Good && Hot ? 1 : 0);

        public string VerdictText => Verdict switch
        {
            HealthVerdict.Good => TempC >= WarnAt ? "Running hot" : Hot ? "Ran hot" : "Good",
            HealthVerdict.Watch => "Keep an eye on it",
            HealthVerdict.Bad => "Back it up now",
            _ => Asleep ? "Resting" : "Not reported",
        };

        public static string HeatDuration(long minutes) => HeatDuration(minutes, null);

        /// <summary>The same, with each English pattern passed through <paramref name="say"/> to translate it.</summary>
        public static string HeatDuration(long minutes, Func<string, string> say) =>
            minutes < 120 ? string.Format(say == null ? "{0} min" : say("{0} min"), minutes) : Hours(minutes / 60, say);

        /// <summary>"1 year 166 days", "45 days", "18 hours".</summary>
        public static string Hours(long hours) => Hours(hours, null);

        /// <summary>The same, with each English pattern passed through <paramref name="say"/> to translate it.</summary>
        public static string Hours(long hours, Func<string, string> say)
        {
            string Say(string english) => say == null ? english : say(english);
            if (hours < 48) return hours == 1 ? Say("1 hour") : string.Format(Say("{0} hours"), hours.ToString("N0"));
            long days = hours / 24, years = days / 365;
            days %= 365;
            if (years == 0) return string.Format(Say("{0} days"), days.ToString("N0"));
            if (years == 1) return days == 0 ? Say("1 year") : days == 1 ? Say("1 year 1 day") : string.Format(Say("1 year {0} days"), days);
            string y = years.ToString("N0");
            return days == 0 ? string.Format(Say("{0} years"), y) : days == 1 ? string.Format(Say("{0} years 1 day"), y) : string.Format(Say("{0} years {1} days"), y, days);
        }

        /// <summary>Bytes as drive makers count them (1 TB = 10^12 bytes): "77.5 TB" - the figure on the drive's box.</summary>
        public static string MakerBytes(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB", "PB", "EB" };
            double v = bytes;
            int i = 0;
            while (v >= 1000 && i < units.Length - 1) { v /= 1000; i++; }
            return v.ToString(v >= 100 || i == 0 ? "0" : v >= 10 ? "0.0" : "0.00", System.Globalization.CultureInfo.CurrentCulture) + " " + units[i];
        }
    }
}
