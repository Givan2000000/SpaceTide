using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// Reads every drive's health the way Windows lets anyone read it - no administrator rights needed: the drive is
    /// opened only to ask questions (no read or write access), and each question is one Windows passes on to the
    /// drive for every user.  An NVMe SSD gives its health log; a SATA drive its SMART attributes (handed over with
    /// Windows' failure prediction), its IDENTIFY data and its device statistics.  All drives are read at once.
    /// Only a SATA drive behind another chip (a USB case, a DAS) takes an administrator: see <see cref="AtaBridge"/>.
    /// A hard disk that has spun down to rest is not woken unless asked (<c>wake</c>): reading it would spin it up.
    /// Each is read by a thread of its own, and one that does not answer keeps nobody from the others: it is listed as that,
    /// and its thread is left to end when Windows gives up on it.
    /// </summary>
    public static unsafe partial class DriveReader
    {
        static readonly HashSet<string> _silent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // those that did not answer last time

        /// <param name="early">Where one takes longer, the others are given to this meanwhile, and the ones that are waited for.</param>
        public static List<DriveHealth> ReadAll(bool wake = false, CancellationToken token = default, Action<List<DriveHealth>, List<DriveHealth>> early = null)
        {
            WorkPause.Point(token);
            var paths = DriveQuestion<List<string>>.Ask("disk interfaces", _ => N.DiskInterfaces()).InTime(Early, token);
            var result = paths?.Count > 0 ? ReadPaths(paths, wake, token, early) : Array.Empty<DriveHealth>();
            if (result.Length == 0)   // Windows could not list the devices: try the numbered paths
                result = ReadPaths(Enumerable.Range(0, 32).Select(Physical).ToList(), wake, token, early, numbered: true);
            WorkPause.Point(token);
            return WithVolumes(result, Array.Exists(result, d => d.Silent) ? Early : Limit, token);
        }

        static string Physical(int number) => @"\\.\PhysicalDrive" + number;
        static string Key(string path, bool wake) => (wake ? "wake " : "read ") + path;

        // Opening the device and asking for its number can stall just as long as asking for its health.
        // Both belong to that drive's own thread and deadline, including on a refresh.
        static DriveHealth[] ReadPaths(List<string> paths, bool wake, CancellationToken token,
            Action<List<DriveHealth>, List<DriveHealth>> early, bool numbered = false)
        {
            bool knownSilent;
            lock (_silent) knownSilent = paths.Exists(_silent.Contains);
            var seen = new HashSet<int>();
            var result = Each(Enumerable.Repeat(-1, paths.Count).ToArray(), (i, drive) =>
                Read(drive, paths[i], wake, numbered ? i : -1, seen),
                wake ? WakeLimit : knownSilent ? Again : Limit, token, early == null ? null : (some, slow) =>
                {
                    var ready = Present(some);
                    if (ready.Length > 0) early(WithVolumes(ready, Early, token), slow.ToList());
                }, i => Key(paths[i], wake));
            WorkPause.Point(token);
            lock (_silent)
                for (int i = 0; i < paths.Count; i++)
                    if (result[i].Silent) _silent.Add(paths[i]);
                    else _silent.Remove(paths[i]);
            return Present(result);
        }

        // Ignore paths that disappeared or alias another device. A drive still waiting for its number
        // can be listed, but cannot own any volumes or be chosen for a speed test.
        internal static DriveHealth[] Present(DriveHealth[] drives)
        {
            var seen = new HashSet<int>();
            return Array.FindAll(drives, d => d.Number < 0 ? d.Silent : seen.Add(d.Number));
        }

        static List<DriveHealth> WithVolumes(DriveHealth[] drives, int limit, CancellationToken token)
        {
            var byNumber = drives.Where(d => d.Number >= 0).ToDictionary(d => d.Number);
            // The lookup below depends on which drives answered and which must be left asleep.
            string scope = (limit == Early ? "early " : "full ") + string.Join(",", drives.Select(d =>
                d.Number + (d.Silent ? "?" : d.Asleep ? "-" : "+")));
            foreach (var (numbers, volume) in Volumes(VolumeInfo.LocalLetters(), DisksOf, (letter, numbers) =>
            {
                // (a volume on a drive that did not answer would not either)
                if (numbers.Any(n => byNumber.TryGetValue(n, out var disk) && disk.Silent)) return Unknown(letter);
                if (limit == Early && !numbers.All(byNumber.ContainsKey)) return null;
                var v = VolumeInfo.Query(letter + @":\");
                if (!v.IsReady) return null;
                var dv = DriveVolume.Capture(v);
                Optimization(dv);
                // Querying a spanned volume can touch any of its disks.
                if (v.IsNtfs && numbers.All(n => byNumber.TryGetValue(n, out var disk) && !disk.Asleep))
                    v.ReadChangeJournal();
                return dv;
            }, limit, token, scope))
                foreach (int n in numbers)
                    if (byNumber.TryGetValue(n, out var disk)) disk.Volumes.Add(volume);
            return drives.OrderBy(d => d.Volumes.Count > 0 ? d.Volumes[0].Info.Letter : 'Z').ThenBy(d => d.Number).ToList();
        }

        // Read in milliseconds where all is well. A disk in a USB case can take several seconds for its first answer,
        // and one that has to spin up longer.
        const int Limit = 12_000, Again = 4_000, WakeLimit = 60_000;
        internal const int Early = 1500;    // from here on the drives that answered are not held back by one that has not

        static DriveVolume Unknown(char letter) => new DriveVolume { Info = new VolumeInfo { Root = letter + @":\", Letter = letter, Kind = DriveKind.Fixed } };

        /// <summary>Reads all drives at the same time. One that has not answered when the time is up comes back as Silent, with
        /// what is known of it by then.</summary>
        internal static DriveHealth[] Each(int[] numbers, Action<int, DriveHealth> read, int limit, CancellationToken token,
            Action<DriveHealth[], DriveHealth[]> early = null, Func<int, string> key = null)
        {
            token.ThrowIfCancellationRequested();
            var reads = numbers.Select((n, i) => DriveQuestion<DriveHealth>.Ask(key?.Invoke(i), known =>
            {
                var drive = new DriveHealth { Number = n };
                known(drive);
                read(i, drive);
                return drive;
            })).ToArray();

            DriveHealth[] Results(int until)
            {
                // A refresh shares a pending read and its original deadline. Each list gets its own volumes.
                foreach (var question in reads) question.InTime(until, token);
                return reads.Select((q, i) =>
                {
                    var drive = q.InTime(out bool answered, 0, token);
                    return answered ? drive.Copy() : (drive ?? new DriveHealth { Number = numbers[i] }).Unanswered();
                }).ToArray();
            }
            if (early != null && limit > Early)
            {
                var first = Results(Early);
                var slow = Array.FindAll(first, d => d.Silent);
                if (slow.Length == 0) return first;
                if (slow.Length < first.Length) early(Array.FindAll(first, d => !d.Silent), slow);
            }
            return Results(limit);
        }

        sealed class VolumeRead
        {
            internal List<int> Numbers;
            internal DriveVolume Volume;
        }

        /// <summary>The volumes and the drives each lies on, read at the same time. A refresh can use a pending
        /// answer for the same list of drives, even before more than the disk numbers are known.</summary>
        internal static List<(List<int> Numbers, DriveVolume Volume)> Volumes(IList<char> letters, Func<char, List<int>> disksOf,
            Func<char, List<int>, DriveVolume> read, int limit, CancellationToken token, string scope = null)
        {
            token.ThrowIfCancellationRequested();
            var reads = letters.Select(letter => DriveQuestion<VolumeRead>.Ask(scope == null ? null : scope + letter, known =>
            {
                var result = new VolumeRead { Numbers = disksOf(letter) };
                if (result.Numbers.Count > 0)
                {
                    known(result);
                    result.Volume = read(letter, result.Numbers);
                }
                return result;
            })).ToArray();
            foreach (var question in reads) question.InTime(limit, token);
            var list = new List<(List<int>, DriveVolume)>();
            for (int i = 0; i < reads.Length; i++)
            {
                var result = reads[i].InTime(out bool answered, 0, token);
                if (result == null || result.Numbers.Count == 0) continue;
                var volume = answered ? result.Volume : Unknown(letters[i]);
                if (volume != null) list.Add((result.Numbers, volume));
            }
            return list;
        }

        /// <summary>One drive again (after "Wake and read"), with its volumes as they were.</summary>
        public static DriveHealth ReadOne(DriveHealth was, bool wake)
        {
            if (was.Number < 0) return was.Unanswered();
            string path = was.DevicePath ?? Physical(was.Number);
            var d = Each(new[] { was.Number }, (_, drive) => Read(drive, path, wake, was.Number, null),
                wake ? WakeLimit : Limit, default, key: _ => Key(path, wake))[0];
            if (d.Number != was.Number || !d.Silent && !string.IsNullOrEmpty(was.Serial) && was.Serial != d.Serial) return was.Unanswered();
            d.Volumes.AddRange(was.Volumes);
            if (was.Asleep && !d.Asleep && !d.Silent) AfterWake(d);
            return d;
        }

        // The drive may have answered and a volume still be stuck. Ask them together and keep late
        // answers separate from the readings already on screen.
        static void AfterWake(DriveHealth drive)
        {
            var requests = drive.Volumes.Where(v => v.Info.IsNtfs).Select(v =>
            {
                char letter = v.Info.Letter;
                string key = "journal " + drive.Number + letter + v.VolumeName;
                return (v.Info, Query: DriveQuestion<VolumeInfo>.Ask(key, _ =>
                {
                    var numbers = DisksOf(letter);
                    if (numbers.Count != 1 || numbers[0] != drive.Number ||
                        v.VolumeName != null && !string.Equals(v.VolumeName, VolumeInfo.VolumeName(letter), StringComparison.OrdinalIgnoreCase)) return null;
                    var info = new VolumeInfo { Letter = letter, Root = v.Info.Root };
                    info.ReadChangeJournal();
                    return info;
                }));
            }).ToArray();
            foreach (var (info, query) in requests)
                if (query.InTime() is VolumeInfo answer)
                    (info.JournalActive, info.JournalTargetBytes, info.JournalVolumeName) =
                        (answer.JournalActive, answer.JournalTargetBytes, answer.JournalVolumeName);
        }

        static int DeviceNumber(string path)
        {
            using (var h = Open(path)) return h.IsInvalid ? -1 : DeviceNumber(h);
        }

        static int DeviceNumber(SafeFileHandle h)
        {
            uint* sdn = stackalloc uint[3];
            return Native.DeviceIoControl(h, N.IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, sdn, 12, out uint ret, IntPtr.Zero) && ret >= 8 ? (int)sdn[1] : -1;
        }

        static SafeFileHandle Open(string path) =>
            Native.CreateFileW(path, 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);

        /// <summary>The drives a volume lies on (more than one for a volume spanned over several).</summary>
        static List<int> DisksOf(char letter)
        {
            var list = new List<int>();
            using (var h = Open(@"\\.\" + letter + ":"))
            {
                if (h.IsInvalid) return list;
                byte* buf = stackalloc byte[1024];
                if (!Native.DeviceIoControl(h, N.IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, null, 0, buf, 1024, out uint ret, IntPtr.Zero) || ret < 8) return list;
                uint count = *(uint*)buf;
                for (uint i = 0; i < count && 8 + (i + 1) * 24 <= ret; i++)
                {
                    int n = (int)*(uint*)(buf + 8 + i * 24);
                    if (!list.Contains(n)) list.Add(n);
                }
            }
            return list;
        }

        /// <summary>What "Optimize Drives" keeps of its last run on a volume (in the registry, readable by anyone).</summary>
        static void Optimization(DriveVolume dv)
        {
            string id = dv.VolumeName;
            if (id == null) return;
            int at = id.IndexOf("Volume{", StringComparison.OrdinalIgnoreCase);
            if (at < 0) return;
            try
            {
                using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = hk.OpenSubKey(@"SOFTWARE\Microsoft\Dfrg\Statistics\" + id.Substring(at)))
                {
                    if (key == null) return;
                    dv.Optimized = DriveParse.OptimizeTime(key.GetValue("LastRunTime") as byte[]);
                    if (dv.Optimized != null && key.GetValue("LastRunPercentFragmentation") is int frag && frag >= 0 && frag <= 100) dv.FragmentedPercent = frag;
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is System.IO.IOException) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyQuery { public int PropertyId, QueryType, Additional; }

        static bool Query(SafeFileHandle h, int property, byte* buf, uint size, out uint ret)
        {
            var q = new PropertyQuery { PropertyId = property };
            return Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, &q, (uint)sizeof(PropertyQuery), buf, size, out ret, IntPtr.Zero);
        }

        static string Ansi(byte* buf, uint ofs, uint len)
        {
            if (ofs == 0 || ofs >= len) return "";
            var sb = new StringBuilder();
            for (uint i = ofs; i < len && buf[i] != 0; i++) sb.Append((char)buf[i]);
            return sb.ToString().Trim().TrimEnd('.');
        }

        static void Read(DriveHealth d, string path, bool wake, int expected, HashSet<int> seen)
        {
            var sw = Stopwatch.StartNew();
            d.DevicePath = path;
            using (var h = Open(path))
            {
                int number = h.IsInvalid ? -1 : DeviceNumber(h);
                if (number < 0 || expected >= 0 && number != expected) { d.Number = -1; return; }
#if TESTS
                // One that is not to be asked again and again by every program a round of tests starts.
                if (Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DISK") == number.ToString()) { d.Number = -1; return; }
#endif
                if (seen != null)
                    lock (seen) if (!seen.Add(number)) return;
                d.Number = number;
                byte* buf = stackalloc byte[4096];
                int sector = 512;       // what it counts in: 4,096 bytes on a drive without 512-byte sectors
                if (Query(h, 0, buf, 4096, out uint ret) && ret >= 36)     // StorageDeviceProperty
                {
                    d.Removable = buf[10] != 0;
                    string vendor = Ansi(buf, *(uint*)(buf + 12), ret), product = Ansi(buf, *(uint*)(buf + 16), ret);
                    d.Model = vendor.Length > 0 && !product.StartsWith(vendor, StringComparison.OrdinalIgnoreCase) && vendor != "NVMe" && vendor != "ATA" ? vendor + " " + product : product;
                    d.Firmware = Ansi(buf, *(uint*)(buf + 20), ret);
                    d.Serial = Ansi(buf, *(uint*)(buf + 24), ret);
                    d.Bus = *(int*)(buf + 28) switch
                    {
                        1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC",
                        14 => "Virtual", 15 => "Virtual", 16 => "Storage Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS", _ => "",     // (15: a disk image that is mounted)
                    };
                }
                if (Query(h, 7, buf, 4096, out ret) && ret >= 9) d.Ssd = buf[8] == 0;     // seek penalty
                if (Query(h, 8, buf, 4096, out ret) && ret >= 9) d.Trim = buf[8] != 0;
                if (Native.DeviceIoControl(h, N.IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, buf, 4096, out ret, IntPtr.Zero) && ret >= 32)
                {
                    d.Bytes = *(long*)(buf + 24);
                    int bytes = *(int*)(buf + 20);
                    if (bytes >= 512 && bytes <= 1 << 16) sector = bytes;
                }
                if (Query(h, 4, buf, 4096, out ret) && ret >= 27)      // write cache
                {
                    int enabled = *(int*)(buf + 12);
                    if (enabled == 1 || enabled == 2) d.WriteCache = enabled == 2;
                    d.FlushOff = buf[25] != 0;
                }
                if (d.IsNvme && N.InstanceId(path) is string instanceId) N.PcieLink(instanceId, d);

                // what follows asks the drive itself: a hard disk at rest would spin up for it
                if (!wake && N.GetDevicePowerState(h, out bool on) && !on)
                {
                    d.Asleep = true;
                    d.ReadMs = sw.Elapsed.TotalMilliseconds;
                    d.Judge();
                    return;
                }
#if TESTS
                // A SATA disk of this PC read as if it was in a USB case: Windows takes the same commands for it.
                if (Environment.GetEnvironmentVariable("SPACETIDE_IN_A_CASE") == number.ToString())
                {
                    ThroughBridge(d, path, wake);
                    d.ReadMs = sw.Elapsed.TotalMilliseconds;
                    d.Judge();
                    return;
                }
#endif
                if (Query(h, 52, buf, 4096, out ret)) DriveParse.Temperature(Copy(buf, ret), (int)ret, d);
                if (d.IsNvme) DriveParse.NvmeHealth(Protocol(h, 3, 2, 2, 0), d);       // NVMe, log page, health information
                else
                {
                    DriveParse.AtaIdentify(Protocol(h, 2, 1, 0, 0), d);                  // ATA, IDENTIFY DEVICE
                    DriveParse.AtaDeviceStatistics(Protocol(h, 2, 2, 0x04, 1), d, sector);       // ATA, log 4 (device statistics), page 1
                    if (d.Ssd == true) DriveParse.AtaWear(Protocol(h, 2, 2, 0x04, 7), d);        // and page 7, about SSDs
                    if (Native.DeviceIoControl(h, N.IOCTL_STORAGE_PREDICT_FAILURE, null, 0, buf, 516, out ret, IntPtr.Zero) && ret >= 516)
                    {
                        d.FailurePredicted = *(uint*)buf != 0;
                        var smart = new byte[512];
                        Marshal.Copy((IntPtr)(buf + 4), smart, 0, 512);
                        DriveParse.AtaAttributes(smart, d, sector);
                        if (d.Bus == "SATA") Limits(d, path);
                    }
                    if (!d.HasHealth && !d.Removable && (d.IsUsb || d.Bus == "SAS" || d.Bus == "SCSI")) ThroughBridge(d, path, wake);
                }
            }
            d.ReadMs = sw.Elapsed.TotalMilliseconds;
            d.Judge();
        }

        static byte[] Copy(byte* buf, uint len)
        {
            var b = new byte[len];
            Marshal.Copy((IntPtr)buf, b, 0, (int)len);
            return b;
        }

        /// <summary>
        /// A question in the drive's own protocol, through Windows' storage property query
        /// (StorageDeviceProtocolSpecificProperty): NVMe (3) or ATA (2), what kind of data (identify 1, log page 2),
        /// which log, and which part of it.  512 bytes back, or null.
        /// </summary>
        static byte[] Protocol(SafeFileHandle h, int protocol, int dataType, int request, int subRequest)
        {
            const int Header = 8, Specific = 40, Data = 512;
            byte* io = stackalloc byte[Header + Specific + Data];
            for (int i = 0; i < Header + Specific + Data; i++) io[i] = 0;
            *(int*)io = 50;             // StorageDeviceProtocolSpecificProperty, PropertyStandardQuery
            int* p = (int*)(io + Header);
            p[0] = protocol;
            p[1] = dataType;
            p[2] = request;             // ProtocolDataRequestValue: the log or identify structure
            p[3] = subRequest;          // ProtocolDataRequestSubValue
            p[4] = Specific;            // where the data goes, from the start of STORAGE_PROTOCOL_SPECIFIC_DATA
            p[5] = Data;
            if (!Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, io, Header + Specific + Data, io, Header + Specific + Data, out uint ret, IntPtr.Zero))
                return null;
            int ofs = p[4], len = p[5];
            if (ofs < Specific || len < Data || (long)Header + ofs + Data > ret) return null;   // (long: an offset near 2 GB would wrap round)
            var b = new byte[Data];
            Marshal.Copy((IntPtr)(io + Header + ofs), b, 0, Data);
            return b;
        }

        [System.Security.SuppressUnmanagedCodeSecurity]
        static partial class N
        {
            public const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
            public const uint IOCTL_STORAGE_PREDICT_FAILURE = 0x002D1100;
            public const uint IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS = 0x00560000;
            public const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0;

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool GetDevicePowerState(SafeFileHandle device, out bool on);

            [StructLayout(LayoutKind.Sequential)]
            struct DEVPROPKEY { public Guid Fmtid; public uint Pid; }

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid cls, string device, uint flags);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string device, char[] buffer, uint length, uint flags);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Get_Device_Interface_PropertyW(string iface, ref DEVPROPKEY key, out uint type, byte[] buffer, ref uint size, uint flags);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Locate_DevNodeW(out uint devInst, string id, uint flags);

            [DllImport("cfgmgr32.dll")]
            static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);

            [DllImport("cfgmgr32.dll")]
            static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint type, byte* buffer, ref uint size, uint flags);

            static readonly Guid DiskClass = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");      // GUID_DEVINTERFACE_DISK
            static readonly Guid PciDevice = new Guid("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");      // DEVPKEY_PciDevice_*

            /// <summary>The disks Windows has now (CM_GET_DEVICE_INTERFACE_LIST_PRESENT).</summary>
            public static List<string> DiskInterfaces()
            {
                var list = new List<string>();
                try
                {
                    var g = DiskClass;
                    if (CM_Get_Device_Interface_List_SizeW(out uint len, ref g, null, 0) != 0 || len <= 1) return list;
                    var buf = new char[len];
                    if (CM_Get_Device_Interface_ListW(ref g, null, buf, len, 0) != 0) return list;
                    foreach (string s in new string(buf).Split('\0'))
                        if (s.Length > 0) list.Add(s);
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { }
                return list;
            }

            public static string InstanceId(string iface)
            {
                try
                {
                    var key = new DEVPROPKEY { Fmtid = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), Pid = 256 };   // DEVPKEY_Device_InstanceId
                    uint size = 1024;
                    var buf = new byte[size];
                    if (CM_Get_Device_Interface_PropertyW(iface, ref key, out uint type, buf, ref size, 0) != 0 || type != 0x12) return null;
                    return Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { return null; }
            }

            /// <summary>The PCIe link of the NVMe drive's controller: the generation and lanes it runs at, and the
            /// most it can do (DEVPKEY_PciDevice_CurrentLinkSpeed, -Width, MaxLinkSpeed, -Width).</summary>
            public static void PcieLink(string instanceId, DriveHealth d)
            {
                try
                {
                    if (CM_Locate_DevNodeW(out uint dev, instanceId, 0) != 0 || CM_Get_Parent(out uint parent, dev, 0) != 0) return;
                    uint Get(uint pid)
                    {
                        var key = new DEVPROPKEY { Fmtid = PciDevice, Pid = pid };
                        uint v = 0, size = 4;
                        return CM_Get_DevNode_PropertyW(parent, ref key, out uint type, (byte*)&v, ref size, 0) == 0 && type == 7 && size == 4 ? v : 0;   // DEVPROP_TYPE_UINT32
                    }
                    uint gen = Get(9), width = Get(10), maxGen = Get(11), maxWidth = Get(12);
                    if (gen < 1 || gen > 7) return;
                    d.LinkGen = (int)gen;
                    d.LinkWidth = width <= 32 ? (int)width : 0;
                    d.LinkMaxGen = maxGen >= 1 && maxGen <= 7 ? (int)maxGen : 0;
                    d.LinkMaxWidth = maxWidth <= 32 ? (int)maxWidth : 0;
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { }
            }
        }
    }
}
