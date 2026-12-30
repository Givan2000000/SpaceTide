using System;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// What a drive's answers mean, byte by byte - kept apart from asking (<see cref="DriveReader"/>) so the tests can
    /// hand them made-up answers.  The layouts are the NVMe specification's health log (log page 2), and ATA's SMART
    /// data, IDENTIFY DEVICE and device statistics (log 4, page 1).
    /// </summary>
    public static class DriveParse
    {
        static long U64(byte[] b, int at) => BitConverter.ToInt64(b, at);

        /// <summary>A 128-bit NVMe counter, kept to what a long holds (no drive comes near that).</summary>
        static long U128(byte[] b, int at)
        {
            ulong lo = BitConverter.ToUInt64(b, at), hi = BitConverter.ToUInt64(b, at + 8);
            return hi != 0 || lo > long.MaxValue ? long.MaxValue : (long)lo;
        }

        /// <summary>A temperature in kelvin as NVMe gives it; null where 0 (not reported) or not believable.</summary>
        static int? Kelvin(int k) => k > 200 && k < 400 ? k - 273 : (int?)null;

        /// <summary>The NVMe SMART / health information log (512 bytes).</summary>
        public static void NvmeHealth(byte[] log, DriveHealth d)
        {
            if (log == null || log.Length < 512) return;
            d.CriticalWarning = log[0];
            d.TempC = Kelvin(log[1] | log[2] << 8) ?? d.TempC;
            d.SparePercent = log[3];
            d.SpareThresholdPercent = log[4];
            d.LifeUsedPercent = log[5];
            // data units are thousands of 512-byte sectors
            long read = U128(log, 32), written = U128(log, 48);
            d.BytesRead = read > long.MaxValue / 512000 ? long.MaxValue : read * 512000;
            d.BytesWritten = written > long.MaxValue / 512000 ? long.MaxValue : written * 512000;
            d.PowerCycles = U128(log, 112);
            d.PowerOnHours = U128(log, 128);
            d.UnsafeShutdowns = U128(log, 144);
            d.MediaErrors = U128(log, 160);
            d.ErrorLogEntries = U128(log, 176);
            d.MinutesOverWarning = BitConverter.ToUInt32(log, 192);
            d.MinutesOverCritical = BitConverter.ToUInt32(log, 196);
            d.HostReads = U128(log, 64);
            d.HostWrites = U128(log, 80);
            d.BusyMinutes = U128(log, 96);
            // up to eight sensors besides the one above, 0 where there is none
            var sensors = new System.Collections.Generic.List<int>();
            for (int at = 200; at < 216; at += 2)
                if (Kelvin(log[at] | log[at + 1] << 8) is int c) sensors.Add(c);
            d.SensorsC = sensors.Count > 0 ? sensors.ToArray() : null;
            // how often, and how long, it slowed itself down to cool off: lightly, then heavily
            d.ThrottleCount = BitConverter.ToUInt32(log, 216);
            d.HeavyThrottleCount = BitConverter.ToUInt32(log, 220);
            d.ThrottleSeconds = BitConverter.ToUInt32(log, 224);
            d.HeavyThrottleSeconds = BitConverter.ToUInt32(log, 228);
        }

        /// <summary>
        /// The SMART data an ATA drive hands Windows with its failure prediction: a 2-byte revision, then 30 attributes
        /// of 12 bytes (number, flags, current and worst value, 6 bytes raw).  Only the attributes that mean the
        /// same on every drive are read; the rest are kept for the details.
        /// </summary>
        public static void AtaAttributes(byte[] data, DriveHealth d, int sectorBytes = 512)
        {
            if (data == null || data.Length < 2 + 30 * 12) return;
            var list = new System.Collections.Generic.List<SmartAttribute>();
            for (int i = 0; i < 30; i++)
            {
                int at = 2 + i * 12;
                byte id = data[at];
                if (id == 0) continue;
                long raw = 0;
                for (int k = 5; k >= 0; k--) raw = raw << 8 | data[at + 5 + k];
                list.Add(new SmartAttribute { Id = id, Current = data[at + 3], Worst = data[at + 4], Raw = raw });
            }
            d.Attributes = list.ToArray();
            int? lifeLeft = null;
            int lifeRank = int.MaxValue;
            foreach (var a in list)
            {
                switch (a.Id)
                {
                    case 5: d.Reallocated = a.Raw & 0xFFFFFFFF; break;
                    case 9: d.PowerOnHours ??= a.Raw & 0xFFFFFFFF; break;     // (device statistics, read first, give it in hours on every drive)
                    case 12: d.PowerCycles ??= a.Raw & 0xFFFFFFFF; break;
                    case 187: d.ReportedUncorrectable = a.Raw & 0xFFFFFFFF; break;
                    case 194: if (Celsius(a.Raw) is int t194) d.TempC = t194; break;
                    case 190: if (d.TempC == null && Celsius(a.Raw) is int t190) d.TempC = t190; break;
                    case 197: d.Pending = a.Raw & 0xFFFFFFFF; break;
                    case 198: d.Uncorrectable = a.Raw & 0xFFFFFFFF; break;
                    case 199: d.CrcErrors = a.Raw & 0xFFFFFFFF; break;
                    // power lost without warning: an SSD's own count (on a hard disk 174 means other things)
                    case 174: if (d.Ssd == true) d.UnsafeShutdowns ??= a.Raw & 0xFFFFFFFF; break;
                    // (only where they count sectors: SSD makers also count in GB or 32 MB units, and a figure that far off
                    // is worse than none - the device statistics, read first, give these on most drives)
                    case 241: if (d.BytesWritten == null && CountsSectors(d)) d.BytesWritten = (a.Raw & 0xFFFFFFFFFFFF) * sectorBytes; break;
                    case 242: if (d.BytesRead == null && CountsSectors(d)) d.BytesRead = (a.Raw & 0xFFFFFFFFFFFF) * sectorBytes; break;
                    // an SSD's life left, as the value that counts down from 100: Intel (233), many makers (231),
                    // Samsung (177), Crucial and Micron (202) - in that order where a drive has several. (On the others
                    // 233 counts what was written to the flash and stays at 100: a worn SSD was said to be as new.)
                    case 233: case 231: case 177: case 202:
                        if (a.Id == 233 && !IsIntel(d)) break;
                        if (a.Current > 0 && a.Current <= 100 && Rank(a.Id) < lifeRank) { lifeLeft = a.Current; lifeRank = Rank(a.Id); }
                        break;
                }
            }
            if (lifeLeft is int left && d.Ssd != false) d.LifeUsedPercent ??= 100 - left;     // (device statistics, read first, say it the same way on every drive)
        }

        static int Rank(byte id) => id == 233 ? 0 : id == 231 ? 1 : id == 177 ? 2 : 3;

        static bool IsIntel(DriveHealth d) =>
            d.Model.IndexOf("INTEL", StringComparison.OrdinalIgnoreCase) >= 0 || d.Model.IndexOf("SSDSC", StringComparison.OrdinalIgnoreCase) >= 0 ||
            d.Model.IndexOf("Solidigm", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Whether attributes 241 and 242 count sectors on this drive: on hard disks, and on Samsung's
        /// SSDs.  Intel counts in 32 MB units and SandForce, Phison and SanDisk controllers in GB.</summary>
        static bool CountsSectors(DriveHealth d) =>
            d.Ssd == false || d.Model.StartsWith("Samsung", StringComparison.OrdinalIgnoreCase);

        /// <summary>A temperature attribute's raw value: degrees in its lowest byte (the bytes above are the lowest
        /// and highest seen, on drives that keep them).</summary>
        internal static int? Celsius(long raw)
        {
            int t = (int)(raw & 0xFF);
            return t > 0 && t < 100 ? t : (int?)null;
        }

        static string Swapped(byte[] id, int word, int words)
        {
            var c = new char[words * 2];
            for (int i = 0; i < words; i++)
            {
                c[2 * i] = (char)id[(word + i) * 2 + 1];
                c[2 * i + 1] = (char)id[(word + i) * 2];
            }
            return new string(c).Trim(' ', '\0');
        }

        /// <summary>ATA IDENTIFY DEVICE (512 bytes): the firmware, the SATA link (the fastest it can do, word 76,
        /// and what it runs at, word 77), and the rotation rate (word 217: 1 = no rotation, an SSD).</summary>
        public static void AtaIdentify(byte[] id, DriveHealth d)
        {
            if (id == null || id.Length < 512) return;
            ushort W(int i) => BitConverter.ToUInt16(id, i * 2);
            string fw = Swapped(id, 23, 4);
            if (fw.Length > 0 && d.Firmware.Length == 0) d.Firmware = fw;
            ushort caps = W(76);
            if (caps != 0 && caps != 0xFFFF)
            {
                d.LinkMaxGen = (caps & 0x8) != 0 ? 3 : (caps & 0x4) != 0 ? 2 : (caps & 0x2) != 0 ? 1 : 0;
                int now = (W(77) >> 1) & 7;
                if (now >= 1 && now <= 3) d.LinkGen = now;
            }
            ushort rate = W(217);
            if (rate == 1) d.Ssd = true;
            else if (rate >= 0x401 && rate < 0xFFFF) { d.Ssd = false; d.Rpm = rate; }

            // what it can do, as tools such as CrystalDiskInfo list it (words 82 and 83 hold the command sets,
            // 83 being valid only with its top bits 01)
            bool Valid(ushort w) => w != 0 && w != 0xFFFF;
            ushort sets = W(82), sets2 = W(83);
            bool sets2Valid = (sets2 & 0xC000) == 0x4000;
            var features = new System.Collections.Generic.List<string>();
            if (Valid(sets) && (sets & 1) != 0) features.Add("S.M.A.R.T.");
            if (sets2Valid && (sets2 & 0x400) != 0) features.Add("48-bit LBA");
            if (Valid(caps) && (caps & 0x100) != 0) features.Add("NCQ");
            if (Valid(W(169)) && (W(169) & 1) != 0) features.Add("TRIM");
            if (sets2Valid && (sets2 & 0x8) != 0) features.Add("APM");
            if (sets2Valid && (sets2 & 0x200) != 0) features.Add("AAM");
            if (Valid(caps) && Valid(W(78)) && (W(78) & 0x100) != 0) features.Add("DevSleep");
            d.Features = string.Join(", ", features);

            // the newest ATA command set it follows (word 80), and its SATA version (word 222, when its top bits say serial)
            string ata = "";
            ushort major = W(80);
            if (Valid(major))
                for (int bit = AtaVersions.Length - 1; bit >= 0 && ata.Length == 0; bit--)
                    if ((major & 1 << bit) != 0) ata = AtaVersions[bit];
            string sata = "";
            ushort transport = W(222);
            if (Valid(transport) && transport >> 12 == 1)
                for (int bit = SataVersions.Length - 1; bit >= 0 && sata.Length == 0; bit--)
                    if ((transport & 1 << bit) != 0) sata = SataVersions[bit];
            d.Standard = ata.Length > 0 && sata.Length > 0 ? ata + ", " + sata : ata + sata;
        }

        static readonly string[] AtaVersions = { "", "", "", "", "ATA/ATAPI-4", "ATA/ATAPI-5", "ATA/ATAPI-6", "ATA/ATAPI-7", "ATA8-ACS", "ACS-2", "ACS-3", "ACS-4" };
        static readonly string[] SataVersions = { "", "SATA 1.0a", "SATA II", "SATA 2.5", "SATA 2.6", "SATA 3.0", "SATA 3.1", "SATA 3.2", "SATA 3.3", "SATA 3.4", "SATA 3.5" };

        /// <summary>ATA device statistics, the general page (log 4, page 1): eight-byte entries whose top bits say
        /// whether they are there and valid.  Power-on hours, and sectors read and written - which the SMART
        /// attributes give only on some drives, and in units of their maker's choosing.</summary>
        public static void AtaDeviceStatistics(byte[] page, DriveHealth d, int sectorBytes = 512)
        {
            if (page == null || page.Length < 64) return;
            long? Entry(int at)
            {
                long q = U64(page, at);
                return (q & (3L << 62)) == (3L << 62) ? q & 0xFFFFFFFFFFFF : (long?)null;    // supported and valid
            }
            if (Entry(8) is long cycles) d.PowerCycles = cycles;
            if (Entry(16) is long hours) d.PowerOnHours = hours;
            if (Entry(24) is long written) d.BytesWritten = written * sectorBytes;
            if (Entry(40) is long read) d.BytesRead = read * sectorBytes;
        }

        /// <summary>ATA device statistics, the page about SSDs (log 4, page 7): how much of the life its maker gives it is
        /// used.  Its header names the page: a drive that does not have it may answer with another.</summary>
        public static void AtaWear(byte[] page, DriveHealth d)
        {
            if (page == null || page.Length < 16 || page[2] != 7) return;
            long q = U64(page, 8);
            if ((q & (3L << 62)) == (3L << 62)) d.LifeUsedPercent = (int)(q & 0xFF);
        }

        /// <summary>STORAGE_TEMPERATURE_DATA_DESCRIPTOR: the warning and critical temperatures, and the current one
        /// (from the first sensor that gives one).</summary>
        public static void Temperature(byte[] b, int length, DriveHealth d)
        {
            if (b == null || length < 24) return;
            short crit = BitConverter.ToInt16(b, 8), warn = BitConverter.ToInt16(b, 10);
            int count = BitConverter.ToUInt16(b, 12);
            if (warn > 0 && warn < 150) d.TempWarnC = warn;
            if (crit > 0 && crit < 150) d.TempCritC = crit;
            for (int i = 0; i < count && 24 + i * 16 + 16 <= length; i++)
            {
                short t = BitConverter.ToInt16(b, 24 + i * 16 + 2);
                if (t > 0 && t < 150) { d.TempC = d.TempC ?? t; break; }
            }
        }

        /// <summary>The SYSTEMTIME "Optimize Drives" keeps of its last run on a volume.</summary>
        public static DateTime? OptimizeTime(byte[] st)
        {
            if (st == null || st.Length < 16) return null;
            int y = BitConverter.ToUInt16(st, 0), mo = BitConverter.ToUInt16(st, 2), day = BitConverter.ToUInt16(st, 6);
            int h = BitConverter.ToUInt16(st, 8), mi = BitConverter.ToUInt16(st, 10), s = BitConverter.ToUInt16(st, 12);
            if (y < 2000 || y > 2200 || mo < 1 || mo > 12 || day < 1 || day > DateTime.DaysInMonth(y, mo) || h > 23 || mi > 59 || s > 59) return null;
            return new DateTime(y, mo, day, h, mi, s);
        }
    }
}
