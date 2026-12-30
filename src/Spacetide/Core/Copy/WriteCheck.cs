using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    /// <summary>
    /// A copy that finished early went through Windows' memory, as File Explorer copies, and said it was done once Windows
    /// held it.  Here, after that, each of its files is opened again and Windows is asked to write what it still holds of
    /// it to the drive: what the drive refuses is said, instead of a damaged copy found later.  A file moved, renamed or
    /// deleted since is left alone: whoever did that has moved on with it.  So is one another program holds open or
    /// that may no longer be written: Windows still writes it, and that it cannot be opened says nothing of the drive.
    /// </summary>
    internal static class WriteCheck
    {
        const int AtOnce = 16;

        /// <summary>The files that could not be written to the drive: each its path, a line break and why.
        /// <paramref name="diskSenders"/>: how many a hard drive is sent at once, 0 for any other drive.</summary>
        internal static Task<List<string>> Start(IReadOnlyList<string> files, int diskSenders) => Task.Run(() => Run(files, diskSenders));

        internal static List<string> Run(IReadOnlyList<string> files, int diskSenders = 0)
        {
            var failed = new List<string>();
            if (files == null || files.Count == 0) return failed;
            if (diskSenders > 0)
            {
                var refused = OnDisk(files, diskSenders);
                for (int i = 0; i < refused.Length; i++)
                    if (refused[i] != null) failed.Add(Shown(files[i]) + "\n" + refused[i]);
                return failed;
            }
            // Let the disk take a run of writes before asking it to confirm each file.
            // Keep the same handles for both passes, bounded even for a very large folder.
            int batch = Math.Min(files.Count, 128);
            var handles = new IntPtr[batch];
            var why = new string[batch];
            for (int first = 0; first < files.Count;)
            {
                int count = Math.Min(batch, files.Count - first);
                bool sendAhead = count >= 8;
                try
                {
                    void Check(int i)
                    {
                        string path = files[first + i];
                        why[i] = Open(path, false, out handles[i]);
                        if (why[i] != null) why[i] = Shown(path) + "\n" + why[i];
                        if (handles[i] == IntPtr.Zero) return;
                        int status = sendAhead ? Send(handles[i]) : Flush(handles[i]);
                        if (status != 0) why[i] = Shown(path) + "\n" + Message(status);
                    }
                    // For one or two files, avoid setting up a parallel loop. Both
                    // checks must finish before any handle is closed, even on error.
                    if (count == 1) Check(0);
                    else if (count == 2)
                    {
                        var other = Task.Run(() => Check(1));
                        try { Check(0); }
                        finally { other.GetAwaiter().GetResult(); }
                    }
                    else CopyRun.ForEach(count, AtOnce, Check);
                    if (sendAhead)
                        CopyRun.ForEach(count, AtOnce, i =>
                        {
                            if (handles[i] == IntPtr.Zero) return;
                            int status = Flush(handles[i]);
                            if (status != 0) why[i] = Shown(files[first + i]) + "\n" + Message(status);
                        });
                }
                finally
                {
                    for (int i = 0; i < count; i++) Close(ref handles[i]);
                }
                for (int i = 0; i < count; i++)
                    if (why[i] != null) failed.Add(why[i]);
                first += count;
            }
            return failed;
        }

        /// <summary>The same before a copy says it is done, for one that waits for its drive.  Its files are still its own
        /// here: one that is not there any more was lost with the drive, and one marked read-only is sent too.
        /// <paramref name="ntfs"/>: the drive can be sent a file's data and its entry apart.</summary>
        internal static List<(string Path, string Why)> Wait(IReadOnlyList<string> files, int senders, bool ntfs, CancellationToken ct)
        {
            var refused = OnDisk(files, senders, own: true, apart: ntfs, ct);
            var failed = new List<(string, string)>();
            for (int i = 0; i < refused.Length; i++)
                if (refused[i] != null) failed.Add((Shown(files[i]), refused[i]));
            return failed;
        }

        /// <summary>
        /// The files of a copy to a hard drive.  A file's data and its entry in the drive's index lie far apart, and sent
        /// file by file the head goes to and fro between them.  So the data goes first, a few files at a time in the order
        /// they were made, as they lie on the disk; then the entries, which lie side by side; and then the drive is asked
        /// once to store what it still holds in its own memory, which is all that came before.  Where it refuses, or
        /// Windows cannot send a file without that last step, each file asks for itself, to say which are not safe.
        /// Returns why each file was refused, or null.
        /// </summary>
        static string[] OnDisk(IReadOnlyList<string> files, int senders, bool own = false, bool apart = true, CancellationToken ct = default)
        {
            var why = new string[files.Count];
            // One open file of each drive written to: a folder can be the place another drive is mounted.
            var drives = new HashSet<long>();
            var held = new List<IntPtr>();
            bool each = !apart;
            var calls = StuckCalls.Mine;    // (a stop takes these threads back from a drive that does not answer)
            int Sent(int status)
            {
                if (!Unsupported(status)) return status;
                Volatile.Write(ref each, true);
                return 0;
            }
            int Entry(ref IntPtr file)
            {
#if TESTS
                if (FailForTests != null && FailForTests(file)) return IoDeviceError;
#endif
                int status = Sent(CopyRun.FlushEx(file, dataOnly: false));
                if (status != 0) return status;
                var id = CopyRun.WindowsCopyId(file);
                if (id == null) { Volatile.Write(ref each, true); return 0; }
                lock (held)
                {
                    if (drives.Add(unchecked((long)id.Value.Item1)))
                    {
                        held.Add(file);
                        file = IntPtr.Zero; // kept open for the last step
                    }
                }
                return 0;
            }
            void Ask(int i, DiskPass pass)
            {
                if (why[i] != null || ct.IsCancellationRequested) return;
                using var working = calls?.Enter();
                why[i] = Open(files[i], own, out IntPtr file);
                if (file == IntPtr.Zero) return;
                try
                {
                    int status = pass switch
                    {
                        DiskPass.Data => Sent(CopyRun.FlushEx(file, dataOnly: true)),
                        DiskPass.Entry => Entry(ref file),
                        _ => Flush(file)
                    };
                    if (status != 0) why[i] = Message(status);
                }
                finally { Close(ref file); }
            }

            try
            {
                if (apart)
                {
                    CopyRun.ForEach(files.Count, senders, i => Ask(i, DiskPass.Data));
                    CopyRun.ForEach(files.Count, AtOnce, i => Ask(i, DiskPass.Entry));
                }
                foreach (IntPtr file in held) each |= Store(file) != 0;
            }
            finally
            {
                foreach (IntPtr file in held) Native.NtClose(file);
            }
            if (each) CopyRun.ForEach(files.Count, AtOnce, i => Ask(i, DiskPass.Flush));
            return why;
        }

        enum DiskPass { Data, Entry, Flush }

        // Why a file cannot be opened, or null: open, or left alone (no handle).
        static string Open(string file, bool own, out IntPtr handle)
        {
            const int ERROR_FILE_NOT_FOUND = 2, ERROR_PATH_NOT_FOUND = 3, ERROR_ACCESS_DENIED = 5, ERROR_SHARING_VIOLATION = 32,
                ERROR_LOCK_VIOLATION = 33;
            handle = ToSend(file, out int error);
            if (own && error == ERROR_ACCESS_DENIED) handle = ReadOnly(file);
            if (handle != IntPtr.Zero || error == ERROR_ACCESS_DENIED || error == ERROR_SHARING_VIOLATION || error == ERROR_LOCK_VIOLATION ||
                !own && (error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND)) return null;
            return new System.ComponentModel.Win32Exception(error).Message;
        }

        static IntPtr ToSend(string file, out int error)
        {
            IntPtr handle = Native.CreateFileRaw(file, FILE_WRITE_DATA | SYNCHRONIZE, Native.FILE_SHARE_ALL, IntPtr.Zero,
                Native.OPEN_EXISTING, 0, IntPtr.Zero);
            error = handle == new IntPtr(-1) ? System.Runtime.InteropServices.Marshal.GetLastWin32Error() : 0;
            return error == 0 ? handle : IntPtr.Zero;
        }

        // A copy marked read-only can only be opened to be sent while the mark is off, so it is off for that moment.
        static IntPtr ReadOnly(string file)
        {
            IntPtr mark = Native.CreateFileRaw(file, Native.FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL,
                IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (mark == new IntPtr(-1)) return IntPtr.Zero;
            try
            {
                if (!Query(mark, out var info) || (info.Attributes & Native.FILE_ATTRIBUTE_READONLY) == 0) return IntPtr.Zero;
                uint rest = info.Attributes & Settable & ~Native.FILE_ATTRIBUTE_READONLY;
                if (SetBasic(mark, 0, 0, rest != 0 ? rest : Native.FILE_ATTRIBUTE_NORMAL) != 0) return IntPtr.Zero;
                try { return ToSend(file, out _); }
                finally { SetBasic(mark, 0, 0, info.Attributes & Settable); }
            }
            finally { Native.NtClose(mark); }
        }

        // Send data and metadata without waiting for the hardware cache. Every open file
        // still gets its full flush, including on systems without this optional request.
        static int Send(IntPtr file)
        {
            int status = CopyRun.FlushEx(file, dataOnly: false);
            return Unsupported(status) ? 0 : status;
        }

        static bool Unsupported(int status)
        {
            const int NotSupported = unchecked((int)0xC00000BB), InvalidDeviceRequest = unchecked((int)0xC0000010);
            return status == STATUS_INVALID_PARAMETER || status == NotSupported || status == InvalidDeviceRequest;
        }

        static int Flush(IntPtr file)
        {
#if TESTS
            if (FailForTests != null && FailForTests(file)) return IoDeviceError;
#endif
            return NtFlushBuffersFile(file, out _);
        }

        /// <summary>The drive of an open file stores what it took and still holds in its own memory.</summary>
        static int Store(IntPtr file)
        {
#if TESTS
            if (FailDriveForTests != null && FailDriveForTests()) return IoDeviceError;
#endif
            return NtFlushBuffersFile(file, out _);
        }

        // (Windows' name for it begins with \\?\)
        static string Shown(string path) => path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\" + path.Substring(7)
            : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Substring(4) : path;

#if TESTS
        /// <summary>Tests: a file whose writing to the drive is to fail, as a failing drive's would.</summary>
        internal static Func<IntPtr, bool> FailForTests;
        /// <summary>Tests: a hard drive that is to refuse the one request that covers all files.</summary>
        internal static Func<bool> FailDriveForTests;
        const int IoDeviceError = unchecked((int)0xC0000185);
#endif
    }
}
