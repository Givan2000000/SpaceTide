using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core
{
    /// <summary>
    /// The folders OneDrive, Dropbox, Box, iCloud and the like keep the same in the cloud, and the files in them.  A file there is
    /// either whole on this PC, and then read like any other, or only in the cloud: reading that one downloads it, so nothing
    /// that merely looks at files may do it.
    /// </summary>
    static class CloudFiles
    {
        /// <summary>Any of these: the content is only in the cloud, and reading it downloads it.</summary>
        internal const uint OnlineOnly = Native.FILE_ATTRIBUTE_OFFLINE | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;

        /// <summary>The mark these services leave on every file they keep, also on those that are whole on this PC.  It leads nowhere,
        /// so it makes no link of the file.  Windows hides it from most programs; the index of a drive has it.</summary>
        internal static bool IsTag(uint tag) => (tag & 0xFFFF0FFF) == 0x9000001A;

        /// <summary>The attributes of an open file as they are now, and what kind of link it is; none where the drive does not say.</summary>
        internal static unsafe uint AttributesOf(IntPtr file, out uint tag)
        {
            uint* info = stackalloc uint[2];
            bool known = Native.NtQueryInformationFile(file, out _, info, 8, 35 /* FileAttributeTagInformation */) == 0;
            tag = known ? info[1] : 0;
            return known ? info[0] : 0;
        }

        /// <summary>Asked of a file once it is open and before anything of it is read, whatever a scan said: it may have left this
        /// PC since.  An open file cannot leave, and opening it downloads nothing.
        /// It must have been opened with the right to read its attributes.</summary>
        internal static bool IsAway(IntPtr file) => (AttributesOf(file, out _) & OnlineOnly) != 0;

        internal static bool IsTagged(SafeFileHandle file)
        {
            AttributesOf(file.DangerousGetHandle(), out uint tag);
            GC.KeepAlive(file);
            return IsTag(tag);
        }

        /// <summary>Whether an open file lies in such a folder.</summary>
        internal static unsafe bool Keeps(SafeFileHandle file)
        {
            try
            {
                long* root = stackalloc long[2];
                int result = CfGetSyncRootInfoByHandle(file.DangerousGetHandle(), 0 /* the number of its folder */, root, 16, out _);
                GC.KeepAlive(file);
                return result >= 0;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { return false; }     // (Windows before 2017 has no such folders)
        }

#if TESTS
        internal static string[] FoldersForTests;
#endif

        /// <summary>The folders themselves, as the services told Windows of them.</summary>
        internal static List<string> Folders()
        {
            var folders = new List<string>();
#if TESTS
            if (FoldersForTests != null) return FoldersForTests.ToList();
#endif
            try
            {
                using var services = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager");
                foreach (string service in services?.GetSubKeyNames() ?? new string[0])
                {
                    using var users = services.OpenSubKey(service + @"\UserSyncRoots");
                    foreach (string user in users?.GetValueNames() ?? new string[0])
                        if (users.GetValue(user) is string folder && folder.Length > 3) folders.Add(folder.TrimEnd('\\'));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException) { }
            return folders;
        }

        [DllImport("cldapi.dll", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern unsafe int CfGetSyncRootInfoByHandle(IntPtr file, int kind, void* info, uint size, out uint used);
    }
}
