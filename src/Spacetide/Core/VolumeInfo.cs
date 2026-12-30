using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Spacetide.Core
{
    public enum DriveKind { Unknown, Removable, Fixed, Network, Optical, RamDisk }

    /// <summary>Static information about a volume (file system, capacity, device type).</summary>
    public sealed class VolumeInfo
    {
        public string Root = "";          // "C:\" or "\\server\share\"
        public char Letter;               // 'C' or '\0'
        public string Label = "";
        public string FileSystem = "";
        public long TotalBytes, FreeBytes;
        public uint ClusterSize, SectorSize;
        internal uint Serial;
        internal uint MaxTransfer;         // storage adapter limit in bytes, zero if unknown
        public DriveKind Kind;
        public bool? SeekPenalty;         // true = rotational disk
        public bool? Trim;                // true = the drive erases clusters Windows reports as freed (an SSD)
        public string BusType = "";       // NVMe / SATA / USB / ...
        public string Model = "";
        bool _hotplug;                    // Windows expects that it is unplugged
        public bool IsReady;
        /// <summary>Still to answer: its letter is all that is known of it.</summary>
        internal bool Waits;
        int _answered;                    // when
        /// <summary>A program shows it, such as Google Drive: there is no disk behind it, whatever file system it names.</summary>
        internal bool FromProgram;
        internal Drives.DriveReader.EjectTarget Eject;
        /// <summary>It can be unplugged while Windows runs: a stick, a card, or a drive outside the PC, on USB, Thunderbolt,
        /// eSATA or FireWire.</summary>
        internal bool CanUnplug => Kind == DriveKind.Removable || BusType == "USB" || BusType == "1394" || _hotplug;
        internal bool? JournalActive;
        internal long JournalTargetBytes;
        internal string JournalVolumeName;  // remembers which volume the drive card offered to configure

        internal void ReadChangeJournal()
        {
            Scanning.UsnJournal.Query(Root, out JournalActive, out JournalTargetBytes);
            JournalVolumeName = JournalActive == false ? VolumeName(Letter) : null;
        }

        internal static string VolumeName(char letter)
        {
            if (letter < 'A' || letter > 'Z') return null;
            var name = new StringBuilder(64);
            return Native.GetVolumeNameForVolumeMountPointW(letter + @":\", name, 64) ? name.ToString().TrimEnd('\\') : null;
        }

        /// <summary>Less than a tenth of it is free.</summary>
        internal bool AlmostFull => TotalBytes > 0 && IsFull(UsedBytes / (double)TotalBytes);
        internal static bool IsFull(double used) => used > 0.9;
        public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
        public bool IsNtfs => string.Equals(FileSystem, "NTFS", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The file system as people know it, for the window.  Windows says "FAT" for FAT12 and FAT16 alike; which of
        /// the two it is follows from how many clusters the volume has (fewer than 4,085: FAT12 - a floppy, a tiny card).
        /// </summary>
        public string FileSystemName =>
            !string.Equals(FileSystem, "FAT", StringComparison.OrdinalIgnoreCase) || ClusterSize == 0 || TotalBytes <= 0 ? FileSystem
            : TotalBytes / ClusterSize < 4085 ? "FAT12" : "FAT16";
        public bool IsLocal => Kind == DriveKind.Fixed || Kind == DriveKind.Removable || Kind == DriveKind.RamDisk;

        /// <summary>The drive's label, or what kind of drive it is in the reader's language: <paramref name="say"/> is
        /// the UI's word list (none: English).</summary>
        public string DisplayLabelIn(Func<string, string> say)
        {
            if (!string.IsNullOrWhiteSpace(Label)) return Label;
            string kind = Kind == DriveKind.Removable ? "Removable drive" : Kind == DriveKind.Network ? "Network drive" : "Local disk";
            return say == null ? kind : say(kind);
        }

        public string DisplayName => DisplayNameIn(null);

        /// <summary><see cref="DisplayName"/> in the reader's language (see <see cref="DisplayLabelIn"/>).</summary>
        public string DisplayNameIn(Func<string, string> say) => Waits ? Root : Letter != '\0' ? $"{DisplayLabelIn(say)} ({Letter}:)" : $"{DisplayLabelIn(say)} ({Root})";

        public string DeviceDescription
        {
            get
            {
                string media = SeekPenalty == true ? "HDD" : SeekPenalty == false ? "SSD" : "";
                if (Kind == DriveKind.Network) return "Network";
                if (Kind == DriveKind.Removable && media == "") media = "Removable";
                if (BusType == "NVMe" && media == "SSD") return "NVMe SSD";
                return (BusType + " " + media).Trim();
            }
        }

        /// <summary>Recommended directory-enumeration parallelism for this device.</summary>
        public int RecommendedThreads
        {
            get
            {
                int cpu = Environment.ProcessorCount;
                if (Kind == DriveKind.Network) return 24;
                if (SeekPenalty == true) return 4;
                // Concurrent folder opens contend inside Windows on local NTFS NVMe drives.
                int limit = Kind == DriveKind.Fixed && IsNtfs && SeekPenalty == false && BusType == "NVMe" ? 8 : 32;
                return Math.Max(4, Math.Min(cpu * 2, limit));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern unsafe uint QueryDosDeviceW(string name, char* target, int length);

        /// <summary>The device behind a drive letter, or "".</summary>
        internal static string DeviceName(char letter) => DeviceName(letter + ":");

        internal static unsafe string DeviceName(string name)
        {
            char* device = stackalloc char[1024];
            return QueryDosDeviceW(name, device, 1024) == 0 ? "" : new string(device);
        }

        /// <summary>What a program shows as a drive.  (a disk's drives are \Device\HarddiskVolumeN)</summary>
        internal static bool OfProgram(char letter) => DeviceName(letter).StartsWith(@"\Device\Volume{", StringComparison.OrdinalIgnoreCase);

        // On a deep path GetVolumePathName opens each ancestor several times. A successful
        // no-reparse open on a real local volume proves that no mounted folder intervened.
        // Never cache this answer: a drive mapping or junction can change between operations.
        internal static unsafe bool OnLetterVolume(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length <= 3 || path.Length > Native.MaxNameChars - 4 ||
                path[1] != ':' || path[2] != '\\' || path[0] > 127 || !char.IsLetter(path[0]) || OsVersion.Build < 17763)
                return false;
            for (int i = 3; i < path.Length; i++)
            {
                char ch = path[i];
                if (ch == ':' || ch == '/' || ch == '\0' ||
                    ((ch == '.' || ch == ' ') && (i + 1 == path.Length || path[i + 1] == '\\'))) return false;
            }

            // Exclude substituted letters, redirectors and device aliases.
            const string prefix = @"\Device\HarddiskVolume";
            char* device = stackalloc char[128];
            if (QueryDosDeviceW(path.Substring(0, 2), device, 128) == 0) return false;
            int at = 0;
            while (at < prefix.Length && device[at] == prefix[at]) at++;
            if (at < prefix.Length || device[at] == '\0') return false;
            for (; device[at] != '\0'; at++)
                if (device[at] < '0' || device[at] > '9') return false;

            const uint OBJ_DONT_REPARSE = 0x1000;
            string nt = @"\??\" + path;
            fixed (char* p = nt)
            {
                ushort bytes = (ushort)(nt.Length * sizeof(char));
                var name = new Native.UNICODE_STRING { Length = bytes, MaximumLength = bytes, Buffer = (IntPtr)p };
                var oa = new Native.OBJECT_ATTRIBUTES { Length = sizeof(Native.OBJECT_ATTRIBUTES),
                    ObjectName = (IntPtr)(&name), Attributes = Native.OBJ_CASE_INSENSITIVE | OBJ_DONT_REPARSE };
                if (Native.NtOpenFile(out IntPtr h, Native.FILE_READ_ATTRIBUTES, ref oa, out _, Native.FILE_SHARE_ALL, 0) != 0)
                    return false;
                Native.NtClose(h);
                return true;
            }
        }

        public static unsafe string GetVolumeRoot(string path)
        {
            if (OnLetterVolume(path)) return path.Substring(0, 3);
            char* root = stackalloc char[1024];
            if (Native.GetVolumePathText(path, root, 1024)) return new string(root);
            return Path.GetPathRoot(path) ?? path;
        }

        /// <summary>
        /// True when <paramref name="folder"/> is on a network drive that is a share of the drive
        /// <paramref name="sourceRoot"/> of this PC (\\localhost\c$, or a letter mapped to one): the same volume under
        /// another name, known by its serial number.  Asked of network paths only: two local drives can share a serial
        /// number (one cloned from the other) and still be two drives.
        /// </summary>
        public static bool IsShareOf(string folder, string sourceRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(sourceRoot)) return false;
                string root = GetVolumeRoot(Path.GetFullPath(folder));
                if (!root.EndsWith("\\", StringComparison.Ordinal)) root += "\\";
                if (!root.StartsWith(@"\\", StringComparison.Ordinal) && Native.GetDriveTypeW(root) != 4) return false;
                string source = sourceRoot.EndsWith("\\", StringComparison.Ordinal) ? sourceRoot : sourceRoot + "\\";
                return Native.GetVolumeInformationW(root, null, 0, out uint there, out _, out _, null, 0) &&
                       Native.GetVolumeInformationW(source, null, 0, out uint here, out _, out _, null, 0) && there == here;
            }
            catch { return false; }
        }

        public static VolumeInfo ForPath(string path)
        {
            string root = GetVolumeRoot(path);
            if (!root.EndsWith("\\", StringComparison.Ordinal)) root += "\\";
            return Query(root, path);
        }

        /// <summary>The letters in use, one bit for each.</summary>
        internal static uint Letters()
        {
            uint mask = Native.GetLogicalDrives();
#if TESTS
            // (a drive that is not to be asked again and again by every program a round of tests starts)
            foreach (char left in Environment.GetEnvironmentVariable("SPACETIDE_LEAVE_DRIVES") ?? "") mask &= ~(1u << left - 'A');
#endif
            return mask;
        }

        /// <summary>Every drive with a letter that is ready.  <paramref name="localOnly"/>: only fixed, removable and RAM
        /// drives are asked about themselves - a network drive whose server is off answers only when Windows gives up
        /// on it, and a disc drive spins up its disc.  A drive that does not answer in time is there with what Windows knows of it.</summary>
        /// <param name="journal">also whether its changes are recorded</param>
        /// <param name="late">for a list on screen: gets the roots whose answer is still to come (<see cref="Ask"/>)</param>
        public static List<VolumeInfo> GetAll(bool localOnly = false, bool journal = false, List<string> late = null)
        {
            var asked = new List<(string Root, Drives.DriveQuestion<VolumeInfo> Question)>();
            uint mask = Letters();
            for (int i = 0; i < 26; i++)
            {
                string root = (char)('A' + i) + ":\\";
                if ((mask & (1u << i)) != 0 && (!localOnly || Local(root))) asked.Add((root, Question(root, journal)));
            }
            var list = new List<VolumeInfo>();
            foreach (var (root, question) in asked)
            {
                var v = question.InTime(out bool answered, late == null ? Drives.DriveQuestion<VolumeInfo>.Patience : Drives.DriveQuestion<VolumeInfo>.OnScreen);
                if (v != null && v.IsReady) list.Add(v);
                if (!answered && !question.Answer.IsFaulted) late?.Add(root);
            }
            return list;
        }

        static Drives.DriveQuestion<VolumeInfo> Question(string root, bool journal) =>
            Drives.DriveQuestion<VolumeInfo>.Ask(journal ? root + "journal" : root, known =>
            {
#if TESTS
                BeforeAnswer?.Invoke(root);
#endif
                var v = Query(root, null, known);
                if (journal && v.IsReady && v.IsLocal && v.IsNtfs) v.ReadChangeJournal();
                v._answered = Environment.TickCount;
                Volatile.Write(ref Answers[root[0] - 'A'], v);
                return v;
            });

        static readonly VolumeInfo[] Answers = new VolumeInfo[26];

        /// <summary>What a drive with a letter answered last, ready or not, and how many milliseconds ago; null while it never did.</summary>
        internal static VolumeInfo LastAnswer(string root, out int ago)
        {
            var last = Volatile.Read(ref Answers[root[0] - 'A']);
            ago = last == null ? int.MaxValue : Environment.TickCount - last._answered;
            return last;
        }

        /// <summary>A drive came or went: another one can have the letter now.</summary>
        internal static void ForgetGone()
        {
            uint mask = Letters();
            for (int i = 0; i < 26; i++)
                if ((mask & (1u << i)) == 0) Volatile.Write(ref Answers[i], null);
        }

        /// <summary>One that is still to answer, for its place in a list.</summary>
        internal static VolumeInfo Waiting(string root) =>
            new VolumeInfo { Root = root, Letter = root[0], Kind = Native.GetDriveTypeW(root) == 2 ? DriveKind.Removable : DriveKind.Fixed, Waits = true };

        /// <summary>One drive with a letter, in its own time.</summary>
        internal static System.Threading.Tasks.Task<VolumeInfo> Ask(string root, bool journal = true) => Question(root, journal).Answer;

        /// <summary>The letters <see cref="GetAll"/> leaves out with localOnly: shares of other PCs and disc drives.  Each is then
        /// asked by itself (<see cref="Query(string)"/>), so that one that does not answer keeps none of the others waiting.</summary>
        internal static List<string> OtherRoots()
        {
            var roots = new List<string>();
            uint mask = Letters();
            for (int i = 0; i < 26; i++)
            {
                string root = (char)('A' + i) + ":\\";
                if ((mask & (1u << i)) != 0 && !Local(root)) roots.Add(root);
            }
            return roots;
        }

        static bool Local(string root) => Native.GetDriveTypeW(root) is 2 or 3 or 6;    // (removable, fixed, RAM: as IsLocal)

        /// <summary>The letters of the drives in this PC, without asking any of them.</summary>
        internal static List<char> LocalLetters()
        {
            var letters = new List<char>();
            uint mask = Letters();
            for (char letter = 'A'; letter <= 'Z'; letter++)
                if ((mask & (1u << (letter - 'A'))) != 0 && Local(letter + @":\")) letters.Add(letter);
            return letters;
        }

        /// <summary>
        /// True for the root of a drive with a letter ("C:\" or "C:"), the only roots that \\.\C: opens.  A drive
        /// mounted in a folder ("C:\Mount\Data\") has no letter of its own: \\.\C: is the drive it is mounted on, so its
        /// index, change journal and clusters are never read through that name.
        /// </summary>
        public static bool IsLetterRoot(string root) =>
            !string.IsNullOrEmpty(root) && root.Length <= 3 && root.Length >= 2 && root[1] == ':' && char.IsLetter(root[0]) &&
            (root.Length == 2 || root[2] == '\\');

        public static VolumeInfo Query(string root) => Query(root, null);

        internal static unsafe VolumeInfo Query(string root, string path, Action<VolumeInfo> known = null, bool device = true)
        {
            var v = new VolumeInfo { Root = root };
            if (IsLetterRoot(root)) v.Letter = char.ToUpperInvariant(root[0]);
            switch (Native.GetDriveTypeW(root))
            {
                case 2: v.Kind = DriveKind.Removable; break;
                case 3: v.Kind = DriveKind.Fixed; break;
                case 4: v.Kind = DriveKind.Network; break;
                case 5: v.Kind = DriveKind.Optical; break;
                case 6: v.Kind = DriveKind.RamDisk; break;
                default: v.Kind = DriveKind.Unknown; break;
            }
            if (root.StartsWith(@"\\", StringComparison.Ordinal)) v.Kind = DriveKind.Network;

            char* label = stackalloc char[261], fs = stackalloc char[261];
            StringBuilder named = null;
            if (Native.GetVolumeText(root, label, 261, out v.Serial, out _, out _, fs, 261))
            {
                v.Label = new string(label);
                v.FileSystem = new string(fs);
                v.IsReady = true;
            }
            else if (v.Kind == DriveKind.Fixed && v.Letter != '\0' && !string.IsNullOrEmpty(path) &&
                TryFileSystem(path, root, named = new StringBuilder(261)))
            {
                v.FileSystem = named.ToString();
                v.IsReady = true;
            }
            if (Native.GetDiskFreeSpaceExW(root, out _, out ulong total, out ulong free))
            {
                v.TotalBytes = (long)total;
                v.FreeBytes = (long)free;
                v.IsReady = true;
            }
            if (Native.GetDiskFreeSpaceW(root, out uint spc, out uint bps, out _, out _))
            {
                v.ClusterSize = spc * bps;
                v.SectorSize = bps;
            }
            if (device && v.Letter != '\0' && v.Kind != DriveKind.Network && v.IsReady)
            {
                known?.Invoke((VolumeInfo)v.MemberwiseClone());
#if TESTS
                BeforeDevice?.Invoke(root);
#endif
                v.FromProgram = OfProgram(v.Letter);
                QueryDevice(v);
            }
            return v;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetVolumeInformationByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
            IntPtr label, uint length, IntPtr serial, IntPtr component, IntPtr flags, StringBuilder fileSystem, uint capacity);

        // Windows may grant access to the selected directory but deny a query at the drive
        // root. Only use the answer for the same resolved volume. Never follow a final link.
        internal static bool TryFileSystem(string path, string root, StringBuilder fs)
        {
            using var file = Native.CreateFileW(path, Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero,
                Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (file.IsInvalid) return false;
            string resolved = Native.FinalPath(file);
            if (resolved == null || !resolved.StartsWith(@"\\?\" + root, StringComparison.OrdinalIgnoreCase))
                return false;
            return GetVolumeInformationByHandleW(file, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, fs, (uint)fs.Capacity);
        }

        // ---- storage device properties (works without administrator rights) ----

        [StructLayout(LayoutKind.Sequential)]
        struct STORAGE_PROPERTY_QUERY { public int PropertyId; public int QueryType; public int Additional; }

#if TESTS
        internal static Action<string> BeforeDevice, BeforeAnswer;   // (a drive that keeps its answer to itself: in part, or all of it)
        internal static void ForgetForTest(string root) => Answers[root[0] - 'A'] = null;
#endif

        static unsafe void QueryDevice(VolumeInfo v)
        {
            using (var h = Native.CreateFileW(@"\\.\" + v.Letter + ":", 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return;
                byte* buf = stackalloc byte[1024];
                var q = new STORAGE_PROPERTY_QUERY { PropertyId = 7 /* StorageDeviceSeekPenaltyProperty */, QueryType = 0 };
                if (Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, &q, (uint)sizeof(STORAGE_PROPERTY_QUERY), buf, 1024, out uint ret, IntPtr.Zero) && ret >= 9)
                    v.SeekPenalty = buf[8] != 0;

                q.PropertyId = 8; // StorageDeviceTrimProperty
                if (Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, &q, (uint)sizeof(STORAGE_PROPERTY_QUERY), buf, 1024, out ret, IntPtr.Zero) && ret >= 9)
                    v.Trim = buf[8] != 0;

                // Of the drives outside the PC only those on USB say so by how they are connected. (The drive Windows runs
                // from stays, whatever its connector could do.)
                if (v.Kind == DriveKind.Fixed && v.Letter != char.ToUpperInvariant(Environment.SystemDirectory[0]) &&
                    Native.DeviceIoControl(h, Native.IOCTL_STORAGE_GET_HOTPLUG_INFO, null, 0, buf, 8, out ret, IntPtr.Zero) && ret >= 7)
                    v._hotplug = buf[6] != 0;     // STORAGE_HOTPLUG_INFO.DeviceHotplug

                q.PropertyId = 0; // StorageDeviceProperty
                if (Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, &q, (uint)sizeof(STORAGE_PROPERTY_QUERY), buf, 1024, out ret, IntPtr.Zero) && ret >= 36)
                {
                    uint productOfs = *(uint*)(buf + 16);
                    uint vendorOfs = *(uint*)(buf + 12);
                    int bus = *(int*)(buf + 28);
                    v.BusType = bus switch
                    {
                        1 => "SCSI", 2 => "ATAPI", 3 => "ATA", 4 => "1394", 6 => "Fibre", 7 => "USB", 8 => "RAID",
                        9 => "iSCSI", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC", 14 => "Virtual",
                        15 => "Virtual", 16 => "Storage Spaces", 17 => "NVMe", _ => "",     // (15: a disk image that is mounted)
                    };
                    string vendor = ReadAnsi(buf, vendorOfs, ret);
                    string product = ReadAnsi(buf, productOfs, ret);
                    v.Model = (vendor + " " + product).Trim();

                    // Ask once on the open volume. A missing limit keeps the usual copy settings.
                    if (bus == 17 && v.Kind == DriveKind.Fixed)
                    {
                        q.PropertyId = 1; // StorageAdapterProperty
                        if (Native.DeviceIoControl(h, Native.IOCTL_STORAGE_QUERY_PROPERTY, &q, (uint)sizeof(STORAGE_PROPERTY_QUERY),
                            buf, 1024, out ret, IntPtr.Zero) && ret >= 12 && *(uint*)(buf + 4) >= 12)
                            v.MaxTransfer = *(uint*)(buf + 8);
                    }
                }
            }
        }

        static unsafe string ReadAnsi(byte* buf, uint ofs, uint len)
        {
            if (ofs == 0 || ofs >= len) return "";
            var sb = new StringBuilder();
            for (uint i = ofs; i < len && buf[i] != 0; i++) sb.Append((char)buf[i]);
            return sb.ToString().Trim();
        }
    }

    /// <summary>
    /// A drive queried in the background before the answer is needed. Which drive a folder
    /// is on, of what kind and how it stores take most of a millisecond to learn: a copy that starts with the click
    /// asks while the picked items are still being read, and takes the answer when it plans.
    /// </summary>
    internal sealed class VolumeAhead
    {
        readonly string _path;
        readonly object _gate = new object();
        volatile VolumeInfo _info;
        bool _finished;

        internal VolumeAhead(string path)
        {
            _path = path;
            if (!System.Threading.ThreadPool.QueueUserWorkItem(_ => Probe())) Probe();
        }

        void Probe()
        {
            try { _info = VolumeInfo.ForPath(_path); }
            catch { _info = null; }       // (asked again by whoever needs it, who then says why)
            finally
            {
                lock (_gate)
                {
                    _finished = true;
                    System.Threading.Monitor.PulseAll(_gate);
                }
            }
        }

        // A prefetch hint may use completed device information. Never wait for
        // the probe here or infer permission to write from a previous answer.
        internal VolumeInfo ReadyForRoot(string root)
        {
            var info = _info;
            return info != null && !string.IsNullOrEmpty(root) &&
                string.Equals(info.Root, root, StringComparison.OrdinalIgnoreCase) ? info : null;
        }

        /// <summary>The answer when it was asked for this very <paramref name="path"/>; null for another path, or
        /// when the drive did not answer.</summary>
        internal VolumeInfo For(string path, System.Threading.CancellationToken stop = default)
        {
            if (!string.Equals(path, _path, StringComparison.Ordinal)) return null;
            // Use a finished query immediately, even if the worker is still exiting.
            var info = _info;
            if (info != null) return info;
            lock (_gate)
                while (!_finished)
                    if (!System.Threading.Monitor.Wait(_gate, 100)) stop.ThrowIfCancellationRequested();
            return _info;
        }
    }
}
