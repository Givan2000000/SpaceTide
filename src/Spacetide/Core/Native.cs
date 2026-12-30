using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core
{
    /// <summary>Win32 / NT native API declarations used by the scanners and shell helpers.</summary>
    /// <remarks>Without <see cref="System.Security.SuppressUnmanagedCodeSecurityAttribute"/>, .NET Framework checks the
    /// calling code's permission to call native code on every call - a walk up the call stack, millions of times in a
    /// scan.  This program runs with full trust, so the check can never fail; it only costs time.</remarks>
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal static unsafe class Native
    {
        // ---- access / share / creation ----
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_READ_DATA = 0x0001;
        public const uint FILE_LIST_DIRECTORY = 0x0001;
        public const uint FILE_READ_ATTRIBUTES = 0x0080;
        public const uint SYNCHRONIZE = 0x00100000;
        public const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, FILE_SHARE_DELETE = 4;
        public const uint FILE_SHARE_ALL = FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE;
        public const uint CREATE_NEW = 1;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_ATTRIBUTE_TEMPORARY = 0x00000100;
        public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        public const uint FILE_FLAG_DELETE_ON_CLOSE = 0x04000000;
        public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
        public const uint FILE_FLAG_NO_BUFFERING = 0x20000000;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const uint FILE_FLAG_SEQUENTIAL_SCAN = 0x08000000;

        // ---- file attributes ----
        public const uint FILE_ATTRIBUTE_READONLY = 0x1;
        public const uint FILE_ATTRIBUTE_HIDDEN = 0x2;
        public const uint FILE_ATTRIBUTE_SYSTEM = 0x4;
        public const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        public const uint FILE_ATTRIBUTE_ARCHIVE = 0x20;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        public const uint FILE_ATTRIBUTE_SPARSE_FILE = 0x200;
        public const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
        public const uint FILE_ATTRIBUTE_COMPRESSED = 0x800;
        public const uint FILE_ATTRIBUTE_OFFLINE = 0x1000;
        public const uint FILE_ATTRIBUTE_ENCRYPTED = 0x4000;
        public const uint FILE_ATTRIBUTE_RECALL_ON_OPEN = 0x40000;
        public const uint FILE_ATTRIBUTE_PINNED = 0x80000;
        public const uint FILE_ATTRIBUTE_UNPINNED = 0x100000;
        public const uint FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS = 0x400000;

        // ---- reparse tags ----
        public const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003;
        public const uint IO_REPARSE_TAG_SYMLINK = 0xA000000C;
        public const uint IO_REPARSE_TAG_WOF = 0x80000017;
        public const uint IO_REPARSE_TAG_DEDUP = 0x80000013;
        public const uint IO_REPARSE_TAG_NAME_SURROGATE_BIT = 0x20000000;

        // ---- IOCTL / FSCTL ----
        public const uint FSCTL_GET_NTFS_VOLUME_DATA = 0x00090064;
        public const uint FSCTL_GET_NTFS_FILE_RECORD = 0x00090068;
        public const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
        public const uint IOCTL_STORAGE_GET_HOTPLUG_INFO = 0x002D0C14;

        // ---- NTSTATUS ----
        public const int STATUS_SUCCESS = 0;
        public const int STATUS_NO_MORE_FILES = unchecked((int)0x80000006);
        public const int STATUS_BUFFER_OVERFLOW = unchecked((int)0x80000005);
        public const int STATUS_INVALID_INFO_CLASS = unchecked((int)0xC0000003);
        public const int STATUS_INVALID_PARAMETER = unchecked((int)0xC000000D);
        public const int STATUS_NAME_TOO_LONG = unchecked((int)0xC0000106);
        public const int STATUS_NO_SUCH_FILE = unchecked((int)0xC000000F);
        public const int STATUS_NOT_SUPPORTED = unchecked((int)0xC00000BB);
        public const int STATUS_ACCESS_DENIED = unchecked((int)0xC0000022);

        /// <summary>The answer of a drive that is gone: every other call to it gets the same.</summary>
        internal static bool DeviceGone(int status) => (uint)status is
            0x8000001C or 0xC0000012 or 0xC0000013 or // media changed, wrong volume, no media
            0xC000000E or 0xC00000C0 or               // device missing or no longer present
            0xC000009D or 0xC00000A3 or               // device disconnected or not ready
            0xC000026E or 0xC00002B6;                 // volume dismounted or device removed

        /// <summary>The same for a server, or the way to it.</summary>
        internal static bool ServerGone(int status) => (uint)status is
            0xC00000BE or 0xC00000CC or 0xC00000C9 or // no such path or name in the network, name deleted
            0xC000020C or 0xC000020D or 0xC0000241 or // disconnected, reset, aborted
            0xC0000236 or 0xC000023C or 0xC000023D or // refused, network or host unreachable
            0xC00000C4 or 0xC00000B5;                 // unexpected network error, timed out

        // ---- directory information classes ----
        public const int FileDirectoryInformation = 1;
        public const int FileFullDirectoryInformation = 2;
        public const int FileIdFullDirectoryInformation = 38;

        [StructLayout(LayoutKind.Sequential)]
        public struct IO_STATUS_BLOCK
        {
            public IntPtr Status;
            public IntPtr Information;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileRaw(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileMappingW(IntPtr hFile, IntPtr lpFileMappingAttributes, uint flProtect,
            uint dwMaximumSizeHigh, uint dwMaximumSizeLow, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess,
            uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint oldProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool VirtualUnlock(IntPtr lpAddress, UIntPtr dwSize);

        public const uint PAGE_NOACCESS = 0x01;
        public const uint FILE_MAP_WRITE = 0x0002, FILE_MAP_READ = 0x0004;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, void* lpInBuffer,
            uint nInBufferSize, void* lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle hFile, byte* lpBuffer, uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead, NativeOverlapped* lpOverlapped);

        [DllImport("kernel32.dll", EntryPoint = "ReadFile", SetLastError = true)]
        public static extern bool ReadFileAsync(SafeFileHandle file, byte* buffer, uint bytes, IntPtr unused, NativeOverlapped* operation);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(SafeFileHandle file, NativeOverlapped* operation, out uint bytes, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        public const uint MEM_COMMIT = 0x1000, MEM_RESERVE = 0x2000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 0x04;

        [DllImport("ntdll.dll")]
        public static extern int NtQueryDirectoryFile(IntPtr FileHandle, IntPtr Event, IntPtr ApcRoutine,
            IntPtr ApcContext, out IO_STATUS_BLOCK IoStatusBlock, void* FileInformation, uint Length,
            int FileInformationClass, byte ReturnSingleEntry, IntPtr FileName, byte RestartScan);

        // The byte count must fit in a USHORT. Reserve one UTF-16 unit for a terminator.
        internal const int MaxNameChars = ushort.MaxValue / sizeof(char) - 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct UNICODE_STRING
        {
            public ushort Length;        // bytes, without terminator
            public ushort MaximumLength;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OBJECT_ATTRIBUTES
        {
            public int Length;
            public IntPtr RootDirectory;
            public IntPtr ObjectName;    // UNICODE_STRING*
            public uint Attributes;
            public IntPtr SecurityDescriptor;
            public IntPtr SecurityQualityOfService;
        }

        public const uint OBJ_CASE_INSENSITIVE = 0x40;
        public const uint FILE_DIRECTORY_FILE = 0x1, FILE_SYNCHRONOUS_IO_NONALERT = 0x20, FILE_OPEN_FOR_BACKUP_INTENT = 0x4000;

        [DllImport("ntdll.dll")]
        public static extern int NtOpenFile(out IntPtr FileHandle, uint DesiredAccess, ref OBJECT_ATTRIBUTES ObjectAttributes,
            out IO_STATUS_BLOCK IoStatusBlock, uint ShareAccess, uint OpenOptions);

        [DllImport("ntdll.dll")]
        public static extern int NtClose(IntPtr handle);

        /// <summary>Opens a directory for listing.  With <paramref name="parent"/> the name is resolved relative to that
        /// open folder, so Windows does not walk the full path from the drive root again.</summary>
        public static int OpenDirectory(IntPtr parent, char* name, int nameChars, out IntPtr handle)
        {
            if ((uint)nameChars > MaxNameChars) { handle = IntPtr.Zero; return STATUS_NAME_TOO_LONG; }
            var us = new UNICODE_STRING { Length = (ushort)(nameChars * 2), MaximumLength = (ushort)(nameChars * 2), Buffer = (IntPtr)name };
            var oa = new OBJECT_ATTRIBUTES
            {
                Length = sizeof(OBJECT_ATTRIBUTES),
                RootDirectory = parent,
                ObjectName = (IntPtr)(&us),
                Attributes = OBJ_CASE_INSENSITIVE,
            };
            return NtOpenFile(out handle, FILE_LIST_DIRECTORY | SYNCHRONIZE, ref oa, out _, FILE_SHARE_ALL,
                FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT);
        }

        public const uint FILE_OPEN_BY_FILE_ID = 0x2000, FILE_OPEN_REPARSE_POINT = 0x00200000, FILE_TRAVERSE = 0x0020;
        public const int FileBasicInformation = 4, FileInternalInformation = 6;

        [DllImport("ntdll.dll")]
        public static extern int NtQueryInformationFile(IntPtr FileHandle, out IO_STATUS_BLOCK IoStatusBlock, void* FileInformation,
            uint Length, int FileInformationClass);

        /// <summary>Opens a directory by its NTFS file id (file reference number), relative to any handle on the same
        /// volume.  No path is involved, so it still finds a folder whose parents were renamed, and a stale id (the
        /// folder was deleted) fails instead of opening something else.</summary>
        public static int OpenDirectoryById(IntPtr volumeHint, long fileId, out IntPtr handle, uint extraOptions = 0)
        {
            var us = new UNICODE_STRING { Length = 8, MaximumLength = 8, Buffer = (IntPtr)(&fileId) };
            var oa = new OBJECT_ATTRIBUTES
            {
                Length = sizeof(OBJECT_ATTRIBUTES),
                RootDirectory = volumeHint,
                ObjectName = (IntPtr)(&us),
                Attributes = OBJ_CASE_INSENSITIVE,
            };
            return NtOpenFile(out handle, FILE_LIST_DIRECTORY | SYNCHRONIZE, ref oa, out _, FILE_SHARE_ALL,
                FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT | FILE_OPEN_BY_FILE_ID | extraOptions);
        }

        /// <summary>The file id (NTFS file reference number) of an open file or folder, or 0.</summary>
        public static long FileIdOf(IntPtr handle)
        {
            long id = 0;
            return NtQueryInformationFile(handle, out _, &id, 8, FileInternalInformation) == 0 ? id : 0;
        }

        // Read a V2 change record for this exact open file or directory.
        // Zero means the volume could not establish its change sequence.
        internal static long FileUsn(SafeFileHandle file, ulong id)
        {
            const uint ReadFileUsnData = 0x900eb;
            byte* record = stackalloc byte[1024];
            if (id == 0 || !DeviceIoControl(file, ReadFileUsnData, null, 0, record, 1024, out uint got, IntPtr.Zero) ||
                got < 60 || *(ushort*)(record + 4) != 2 || *(ulong*)(record + 8) != id) return 0;
            long usn = *(long*)(record + 24);
            return usn > 0 ? usn : 0;
        }

        /// <summary>Size and size on disk of a file, asked from the file itself (links are not followed, cloud files are not downloaded).</summary>
        public static bool QueryFileSize(string path, out long size, out long alloc) => QueryFile(path, out size, out alloc, out _);

        /// <summary>The same, and when it was last changed.</summary>
        public static bool QueryFile(string path, out long size, out long alloc, out long modified) =>
            QueryFile(path, out size, out alloc, out modified, out _);

        internal static bool QueryFile(string path, out long size, out long alloc, out long modified, out uint links)
        {
            links = 0;
            size = alloc = modified = 0;
            string nt = path.StartsWith(@"\\?\") ? @"\??\" + path.Substring(4) : path.StartsWith(@"\\") ? @"\??\UNC\" + path.Substring(2) : @"\??\" + path;
            if (nt.Length > MaxNameChars) return false;
            fixed (char* p = nt)
            {
                var us = new UNICODE_STRING { Length = (ushort)(nt.Length * 2), MaximumLength = (ushort)(nt.Length * 2), Buffer = (IntPtr)p };
                var oa = new OBJECT_ATTRIBUTES { Length = sizeof(OBJECT_ATTRIBUTES), ObjectName = (IntPtr)(&us), Attributes = OBJ_CASE_INSENSITIVE };
                if (NtOpenFile(out IntPtr h, FILE_READ_ATTRIBUTES | SYNCHRONIZE, ref oa, out _, FILE_SHARE_ALL,
                        FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT | FILE_OPEN_REPARSE_POINT) != 0) return false;
                try
                {
                    long* info = stackalloc long[3], times = stackalloc long[5];
                    if (NtQueryInformationFile(h, out _, info, 24, 5 /* FileStandardInformation */) != 0 ||
                        NtQueryInformationFile(h, out _, times, 40, 4 /* FileBasicInformation */) != 0) return false;
                    alloc = info[0];
                    size = info[1];
                    modified = times[2];
                    links = (uint)info[2];
                    return true;
                }
                finally { NtClose(h); }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool GetVolumeNameForVolumeMountPointW(string mountPoint, StringBuilder name, uint chars);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetVolumeInformationW(string lpRootPathName, StringBuilder lpVolumeNameBuffer,
            int nVolumeNameSize, out uint lpVolumeSerialNumber, out uint lpMaximumComponentLength,
            out uint lpFileSystemFlags, StringBuilder lpFileSystemNameBuffer, int nFileSystemNameSize);

        // The same into the caller's own buffers. A StringBuilder is handed over in COM's memory, which loads COM.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetVolumeInformationW", ExactSpelling = true)]
        internal static extern bool GetVolumeText(string root, char* label, int labelChars, out uint serial,
            out uint longestName, out uint flags, char* fileSystem, int fileSystemChars);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetDiskFreeSpaceExW(string lpDirectoryName, out ulong lpFreeBytesAvailable,
            out ulong lpTotalNumberOfBytes, out ulong lpTotalNumberOfFreeBytes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetDiskFreeSpaceW(string lpRootPathName, out uint lpSectorsPerCluster,
            out uint lpBytesPerSector, out uint lpNumberOfFreeClusters, out uint lpTotalNumberOfClusters);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern uint GetDriveTypeW(string lpRootPathName);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, char* path, uint capacity, uint flags);

        // A short link can resolve to a very long path. On a short buffer Windows returns
        // the required size including the terminator. Never use a partial or changing name.
        internal static string FinalPath(SafeFileHandle file, uint flags = 0)
        {
            const int local = 512;
            char* path = stackalloc char[local];
            uint length = GetFinalPathNameByHandleW(file, path, local, flags);
            if (length == 0 || length > 32768) return null;
            if (length < local) return new string(path, 0, (int)length);
            uint capacity = length;
            fixed (char* full = new char[capacity])
            {
                length = GetFinalPathNameByHandleW(file, full, capacity, flags);
                return length == 0 || length >= capacity ? null : new string(full, 0, (int)length);
            }
        }

        [DllImport("kernel32.dll")]
        public static extern uint GetLogicalDrives();

        [DllImport("kernel32.dll")]
        public static extern uint SetErrorMode(uint uMode);
        [DllImport("kernel32.dll")]
        public static extern uint GetErrorMode();
        public const uint SEM_FAILCRITICALERRORS = 0x0001;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetVolumePathNameW(string lpszFileName, StringBuilder lpszVolumePathName, int cchBufferLength);

        // (into the caller's own buffer, as GetVolumeText)
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetVolumePathNameW", ExactSpelling = true)]
        internal static extern bool GetVolumePathText(string file, char* root, int chars);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AttachConsole(int dwProcessId);

        // ---- OS version ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct RTL_OSVERSIONINFOEX
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll")]
        public static extern int RtlGetVersion(ref RTL_OSVERSIONINFOEX versionInfo);

        // ---- registry change notification (the installed-apps list) ----
        public const uint REG_NOTIFY_CHANGE_NAME = 0x1, REG_NOTIFY_CHANGE_LAST_SET = 0x4;

        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(SafeRegistryHandle hKey, bool bWatchSubtree, uint dwNotifyFilter,
            SafeWaitHandle hEvent, bool fAsynchronous);

        // ---- privileges ----
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct TOKEN_PRIVILEGES
        {
            public int PrivilegeCount;
            public long Luid;
            public int Attributes;
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool LookupPrivilegeValueW(string lpSystemName, string lpName, out long lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        public static extern bool AdjustTokenPrivileges(IntPtr tokenHandle, bool disableAllPrivileges,
            ref TOKEN_PRIVILEGES newState, int bufferLength, IntPtr previousState, IntPtr returnLength);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetUserDefaultLocaleName([Out] char[] name, int length);

#if NATIVE_PASTE
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetLocaleInfoEx(string name, uint type, [Out] char[] text, int length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetCalendarInfoEx(string name, int calendar, string reserved, uint type, [Out] char[] text, int length, IntPtr value);
#endif

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);

        public const uint TOKEN_ADJUST_PRIVILEGES = 0x20, TOKEN_QUERY = 0x8;
        public const int SE_PRIVILEGE_ENABLED = 2;
    }
}
