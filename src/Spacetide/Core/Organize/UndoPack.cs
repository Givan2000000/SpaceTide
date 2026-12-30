using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Organize
{
    /// <summary>
    /// Finished undo records are text, and a large one takes a tenth of its space or less in the compression Windows has for
    /// files. To every reader, older versions included, the record stays the file it was. The packed one takes the place of
    /// the plain one only after it was read back and found the same, and in one step: there is a whole record at every moment.
    /// </summary>
    internal static unsafe class UndoPack
    {
        const int Least = 64 * 1024, Block = 256 * 1024;
        const string Unfinished = ".packing";

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wofutil.dll", ExactSpelling = true)]
        static extern int WofSetFileDataLocation(SafeFileHandle h, uint provider, uint* info, uint length);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, void* data, uint length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string path, out uint high);

        /// <summary>What a record takes on its drive; nothing once it is gone.</summary>
        internal static long OnDisk(string file)
        {
            uint low = GetCompressedFileSizeW(Organizer.Long(file), out uint high);
            return low == uint.MaxValue && Marshal.GetLastWin32Error() != 0 ? 0 : (long)high << 32 | low;
        }

        /// <summary>Packs the records nobody has written to for a while. Returns how many.</summary>
        internal static int All(TimeSpan rested, Func<bool> stop)
        {
            int packed = 0;
            if (OsVersion.Build < 10240 || !Directory.Exists(OrganizeRun.LogFolder)) return 0;
            foreach (string left in Directory.GetFiles(OrganizeRun.LogFolder, "*" + Unfinished))   // (of a run that was cut off)
                if (OrganizeRun.IsManagedHistoryName(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(left)))) Remove(left);
            foreach (string file in OrganizeRun.HistoryFiles())
            {
                if (stop() || AppData.WritesHeld) break;
                try
                {
                    var info = new FileInfo(file);
                    if (info.Length < Least || DateTime.UtcNow - info.LastWriteTimeUtc < rested || OnDisk(file) < info.Length / 4 * 3 ||
                        !OrganizeRun.IsManagedHistoryName(Path.GetFileNameWithoutExtension(file))) continue;
                    if (One(file)) packed++;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (in use, or gone: it stays as it is)
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException) { break; }
            }
            return packed;
        }

        internal static bool One(string file)
        {
            string temp = file + Unfinished;
            bool placed = false;
            // While this is open nobody writes to the record: an Undo that wants to begin finds it in use for a moment.
            using var plain = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
            if (!Copy.CopyNative.Query(plain.SafeFileHandle.DangerousGetHandle(), out var was)) return false;
            try
            {
                byte[] a = new byte[Block], b = new byte[Block];
                using (var copy = new FileStream(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1))
                {
                    for (int n; (n = plain.Read(a, 0, Block)) > 0;) copy.Write(a, 0, n);
                    copy.Flush(true);
                    uint* lzx = stackalloc uint[2];
                    (lzx[0], lzx[1]) = (1, 0);
                    if (WofSetFileDataLocation(copy.SafeFileHandle, 2, lzx, 8) < 0) return false;
                }
                // (opened to be written to, it would be unpacked again)
                const uint Delete = 0x10000, WriteAttributes = 0x100;
                using var packed = Native.CreateFileW(Organizer.Long(temp), Native.GENERIC_READ | Delete | WriteAttributes, Native.FILE_SHARE_READ, IntPtr.Zero,
                    Native.OPEN_EXISTING, Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
                if (packed.IsInvalid) return false;
                plain.Position = 0;
                fixed (byte* x = a, y = b)
                    for (;;)
                    {
                        int n = 0;
                        for (int got; n < Block && (got = plain.Read(a, n, Block - n)) > 0;) n += got;
                        if (!Native.ReadFile(packed, y, Block, out uint m, null) || m != n) return false;
                        for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
                        if (n < Block) break;
                    }
                Copy.CopyNative.SetBasic(packed.DangerousGetHandle(), was.Created, was.Modified, was.Attributes & 0x3127);   // (its last change says how long the run took)
                return placed = Replace(packed, file);
            }
            finally { if (!placed) Remove(temp); }
        }

        // The new file takes the name in one step, also while the old one is still open here (Windows 10 and later).
        static bool Replace(SafeFileHandle h, string file)
        {
            string target = Organizer.Long(file);
            int nameAt = IntPtr.Size == 8 ? 20 : 12;
            var buffer = new byte[nameAt + target.Length * 2 + 2];
            fixed (byte* rename = buffer)
            fixed (char* name = target)
            {
                *(uint*)rename = 3;   // replace if there, as POSIX does
                *(int*)(rename + nameAt - 4) = target.Length * 2;
                Buffer.MemoryCopy(name, rename + nameAt, target.Length * 2, target.Length * 2);
                return SetFileInformationByHandle(h, 22 /* FileRenameInfoEx */, rename, (uint)buffer.Length);
            }
        }

        static void Remove(string file)
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
