using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core.Rename
{
    /// <summary>One entry of a folder, as Windows lists it.</summary>
    public struct FolderEntry
    {
        public string Name;
        public long Size, Modified, Created, Changed, FileId;   // the times: FILETIME, UTC; the id: 0 where it does not last
        public uint Attributes;
        public bool IsFolder => (Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
        public bool IsLink => (Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        public bool IsHiddenSystem => (Attributes & (Native.FILE_ATTRIBUTE_HIDDEN | Native.FILE_ATTRIBUTE_SYSTEM)) == (Native.FILE_ATTRIBUTE_HIDDEN | Native.FILE_ATTRIBUTE_SYSTEM);
        /// <summary>Only in the cloud (OneDrive and the like: offline, or fetched when it is opened or read): reading it would download it.</summary>
        public bool IsCloudOnly => (Attributes & (0x1000u | 0x40000u | 0x400000u)) != 0;
    }

    /// <summary>
    /// Everything in a folder, in one go: the names, sizes and dates come back hundreds at a time from the folder
    /// itself (NtQueryDirectoryFile), where asking about each file by its path is a call - and a walk down from the
    /// drive - per file.  The Rename page lists each folder once, and from then on knows which names are taken and
    /// how large every file is without touching the disk again.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static unsafe class FolderListing
    {
        const int BufferBytes = 64 * 1024;

        /// <summary>A path as the kernel takes it: "\??\C:\Photos", "\??\UNC\server\share\Photos".</summary>
        internal static string NtPath(string path)
        {
            if (path.StartsWith(@"\\?\")) return @"\??\" + path.Substring(4);
            if (path.StartsWith(@"\\")) return @"\??\UNC\" + path.Substring(2);
            return @"\??\" + path;
        }

        /// <summary>Opens a folder to list it and to open the files in it by their names alone; zero when it cannot be.</summary>
        internal static IntPtr Open(string folder)
        {
            if (!Scanning.WslSessions.CanRead(folder)) return IntPtr.Zero;
            string nt = NtPath(folder);
            if (nt.Length >= short.MaxValue) return IntPtr.Zero;
            fixed (char* p = nt)
                return Native.OpenDirectory(IntPtr.Zero, p, nt.Length, out IntPtr h) == 0 ? h : IntPtr.Zero;
        }

#if TESTS
        /// <summary>How many folders were listed from the disk: a check counts that none is read twice.</summary>
        internal static int Listed;
        /// <summary>For the tests: as on a FAT or exFAT drive.</summary>
        internal static bool PassingIdsForTests;
        /// <summary>How often Windows was asked whether files keep their ids: once for a walk.</summary>
        internal static int AskedIdsForTests;
        /// <summary>For the tests: called before a folder is read (a drive that has to be waited for).</summary>
        internal static Action ReadingForTests;
#endif

        [DllImport("ntdll.dll")]
        static extern int NtQueryVolumeInformationFile(IntPtr file, out Native.IO_STATUS_BLOCK io, void* information, int bytes, int informationClass);

        /// <summary>
        /// Whether a file keeps its id for good.  FAT and exFAT take the id from where the file's entry stands in its
        /// folder: a longer name can give it another one, another folder always does.  There it does not say which file
        /// this is, so a listing leaves it out, and the size and the dates tell.
        /// </summary>
        static bool KeepsIds(IntPtr folder)
        {
#if TESTS
            System.Threading.Interlocked.Increment(ref AskedIdsForTests);
            if (PassingIdsForTests) return false;
#endif
            const int Device = 4, FileSystem = 5, Remote = 0x10;
            int* about = stackalloc int[16];
            // (a share is not asked for its file system: that is a trip over the network for every folder)
            if (NtQueryVolumeInformationFile(folder, out _, about, 8, Device) == 0 && (about[1] & Remote) != 0) return true;
            // its attributes, the longest name it takes, how many bytes the file system's name has, and that name
            if (NtQueryVolumeInformationFile(folder, out _, about, 64, FileSystem) != 0) return true;
            char* name = (char*)(about + 3);
            for (int i = 0, last = Math.Min(about[2] / 2, 26) - 3; i <= last; i++)
                if (name[i] == 'F' && name[i + 1] == 'A' && name[i + 2] == 'T') return false;   // FAT, FAT32, exFAT
            return true;
        }

        /// <summary>The entries of a folder (files and folders, not "." and ".."); null when it is not there or may not be read.</summary>
        public static List<FolderEntry> List(string folder) => List(folder, IntPtr.Zero);

        internal static IntPtr AllocateBuffer() => Marshal.AllocHGlobal(BufferBytes);

        internal static List<FolderEntry> List(string folder, IntPtr buffer, CancellationToken? ct = null)
        {
            bool? keepsIds = null;
            return List(folder, buffer, ct, ref keepsIds);
        }

        /// <summary>The same with no ids (0), for a caller that does not look at them: the drive is not asked about them.</summary>
        internal static List<FolderEntry> ListWithoutIds(string folder, CancellationToken? ct = null)
        {
            bool? keepsIds = false;
            return List(folder, IntPtr.Zero, ct, ref keepsIds);
        }

        /// <summary>The same for a walk through many folders: whether files keep their ids is asked in the first one only,
        /// while <paramref name="keepsIds"/> is null.  (A folder that is no link is on the drive of the folder it is in.)</summary>
        internal static List<FolderEntry> List(string folder, IntPtr buffer, CancellationToken? ct, ref bool? keepsIds, int limit = int.MaxValue)
        {
            var list = new List<FolderEntry>();
            return Read(folder, buffer, ct, ref keepsIds, limit, list, null) ? list : null;
        }

        /// <summary>Only the fields displayed in a folder. File operations keep the full record.</summary>
        internal struct Item
        {
            internal string Name;
            internal long Size, Modified;
            internal uint Attributes;
        }

        internal static List<Item> Contents(string folder, CancellationToken ct)
        {
            bool? ids = false;
            var items = new List<Item>();
            return Read(folder, IntPtr.Zero, ct, ref ids, int.MaxValue, null, items) ? items : null;
        }

        static bool Read(string folder, IntPtr buffer, CancellationToken? ct, ref bool? keepsIds, int limit,
            List<FolderEntry> list, List<Item> items)
        {
#if TESTS
            System.Threading.Interlocked.Increment(ref Listed);
            ReadingForTests?.Invoke();
#endif
            IntPtr h = Open(folder);
            if (h == IntPtr.Zero) return false;
            try { return Read(h, buffer, ct, keepsIds ??= KeepsIds(h), limit, list, items); }
            finally { Native.NtClose(h); }
        }

        internal static List<FolderEntry> List(IntPtr h, IntPtr scratch = default, CancellationToken? ct = null, bool ids = true, int limit = int.MaxValue,
            int capacity = 0)
        {
            var list = new List<FolderEntry>(capacity);
            return Read(h, scratch, ct, ids, limit, list, null) ? list : null;
        }

        /// <summary>A large folder in bounded batches. The reader reuses the list as soon as the caller returns.</summary>
        internal static bool Batches(IntPtr folder, CancellationToken stop, Action<List<FolderEntry>> visit, List<FolderEntry> entries)
        {
            if (entries == null) entries = new List<FolderEntry>();
            else entries.Clear();
            if (!Read(folder, IntPtr.Zero, stop, true, int.MaxValue, entries, null, visit)) return false;
            if (entries.Count != 0) visit(entries);
            return true;
        }

        static readonly int[] WithIds = { Native.FileIdFullDirectoryInformation, Native.FileFullDirectoryInformation, Native.FileDirectoryInformation };
        static readonly int[] WithoutIds = { Native.FileFullDirectoryInformation, Native.FileDirectoryInformation, Native.FileIdFullDirectoryInformation };

        static bool Read(IntPtr h, IntPtr scratch, CancellationToken? ct, bool ids, int limit, List<FolderEntry> list, List<Item> items,
            Action<List<FolderEntry>> batch = null)
        {
            IntPtr buffer = scratch == IntPtr.Zero ? AllocateBuffer() : scratch;
            try
            {
                var formats = ids ? WithIds : WithoutIds;
                int format = 0, cls = formats[0];
                byte restart = 1;
                while (true)
                {
                    if (restart == 0 && ct.HasValue)
                    {
                        WorkPause.Point(ct.Value);
                        ct.Value.ThrowIfCancellationRequested();
                    }
                    int status = Native.NtQueryDirectoryFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, (void*)buffer, BufferBytes, cls, 0, IntPtr.Zero, restart);
                    restart = 0;
                    if (status == Native.STATUS_NO_MORE_FILES || status == Native.STATUS_NO_SUCH_FILE) break;
                    if (status != Native.STATUS_SUCCESS)
                    {
                        // A batch may already have been processed. Never restart it or drop its identities.
                        if (batch != null) return false;
                        // Keep the other record formats as fallbacks even on a volume with no persistent ids.
                        if (format + 1 < formats.Length && (status == Native.STATUS_INVALID_INFO_CLASS || status == Native.STATUS_NOT_SUPPORTED || status == Native.STATUS_INVALID_PARAMETER))
                        {
                            cls = formats[++format];
                            list?.Clear();
                            items?.Clear();
                            restart = 1;
                            continue;
                        }
                        return false;
                    }
                    // A picker checking a small selection can switch to individual
                    // attributes instead of listing millions of unrelated names.
                    if (list != null && list.Count >= limit) return false;
                    // keep asking until Windows says "no more": a buffer left half empty does not mean the folder is finished
                    byte* p = (byte*)buffer;
                    while (true)
                    {
                        uint next = *(uint*)p;
                        int chars = (int)(*(uint*)(p + 60) / 2);
                        char* name = (char*)(p + (cls == Native.FileIdFullDirectoryInformation ? 80 : cls == Native.FileFullDirectoryInformation ? 68 : 64));
                        bool dots = (chars == 1 && name[0] == '.') || (chars == 2 && name[0] == '.' && name[1] == '.');
                        if (chars > 0 && !dots)
                        {
                            string text = new string(name, 0, chars);
                            long size = *(long*)(p + 40), modified = *(long*)(p + 24);
                            uint attributes = *(uint*)(p + 56);
                            // (for a link, what kind it is stands where the size of its extended attributes would)
                            if ((attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && cls != Native.FileDirectoryInformation && CloudFiles.IsTag(*(uint*)(p + 64)))
                                attributes &= ~Native.FILE_ATTRIBUTE_REPARSE_POINT;
                            if (items != null)
                                items.Add(new Item { Name = text, Size = size, Modified = modified, Attributes = attributes });
                            else
                                list.Add(new FolderEntry { Name = text, Size = size, Modified = modified, Attributes = attributes,
                                    FileId = ids && cls == Native.FileIdFullDirectoryInformation ? *(long*)(p + 72) : 0,
                                    Created = *(long*)(p + 8), Changed = *(long*)(p + 32) });
                        }
                        if (next == 0) break;
                        p += next;
                    }
                    if (batch != null && list.Count >= 2048)
                    {
                        batch(list);
                        list.Clear();
                    }
                }
            }
            finally
            {
                if (scratch == IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            }
            return true;
        }
    }
}
