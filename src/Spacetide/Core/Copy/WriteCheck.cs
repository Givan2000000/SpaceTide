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
                foreach (string reason in OnDisk(files, diskSenders))
                    if (reason != null) failed.Add(reason);
                return failed;
            }
            // Let the disk take a run of writes before asking it to confirm each file.
            // Keep the same handles for both passes, bounded even for a very large folder.
            int batch = Math.Min(files.Count, 128);
            var handles = new IntPtr[batch];
            var why = new string[batch];
            var options = new ParallelOptions { MaxDegreeOfParallelism = AtOnce };
            for (int first = 0; first < files.Count;)
            {
                int count = Math.Min(batch, files.Count - first);
                bool sendAhead = count >= 8;
                try
                {
                    void Check(int i)
                    {
                        string path = files[first + i];
                        why[i] = Open(path, out handles[i]);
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
                    else Parallel.For(0, count, options, Check);
                    if (sendAhead)
                        Parallel.For(0, count, options, i =>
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

        /// <summary>
        /// The files of a copy to a hard drive.  A file's data and its entry in the drive's index lie far apart, and sent
        /// file by file the head goes to and fro between them.  So the data goes first, a few files at a time in the order
        /// they were made, as they lie on the disk; then the entries, which lie side by side; and then the drive is asked
        /// once to store what it still holds in its own memory, which is all that came before.  Where it refuses, or
        /// Windows cannot send a file without that last step, each file asks for itself, to say which are not safe.
        /// </summary>
        static string[] OnDisk(IReadOnlyList<string> files, int senders)
        {
            var why = new string[files.Count];
            // One open file of each drive written to: a folder can be the place another drive is mounted.
            var drives = new Dictionary<ulong, IntPtr>();
            bool each = false;
            int Sent(int status)
            {
                if (!Unsupported(status)) return status;
                Volatile.Write(ref each, true);
                return 0;
            }
            try
            {
                InOrder(files.Count, senders, i => why[i] = Ask(files[i], (ref IntPtr file) => Sent(CopyRun.FlushEx(file, dataOnly: true))));
                InOrder(files.Count, AtOnce, i => why[i] ??= Ask(files[i], (ref IntPtr file) =>
                {
#if TESTS
                    if (FailForTests != null && FailForTests(file)) return IoDeviceError;
#endif
                    int status = Sent(CopyRun.FlushEx(file, dataOnly: false));
                    if (status != 0) return status;
                    var id = CopyRun.WindowsCopyId(file);
                    if (id == null) Volatile.Write(ref each, true);
                    else
                        lock (drives)
                            if (!drives.ContainsKey(id.Value.Item1))
                            {
                                drives.Add(id.Value.Item1, file);
                                file = IntPtr.Zero;      // kept open for the last step
                            }
                    return 0;
                }));
                foreach (IntPtr file in drives.Values) each |= Store(file) != 0;
            }
            finally
            {
                foreach (IntPtr file in drives.Values) Native.NtClose(file);
            }
            if (each) InOrder(files.Count, AtOnce, i => why[i] ??= Ask(files[i], (ref IntPtr file) => Flush(file)));
            return why;
        }

        delegate int Question(ref IntPtr file);

        /// <summary>Null, or a file's path and why it failed what was asked of it.</summary>
        static string Ask(string path, Question ask)
        {
            string why = Open(path, out IntPtr file);
            if (file == IntPtr.Zero) return why;
            try
            {
                int status = ask(ref file);
                return status == 0 ? null : Shown(path) + "\n" + Message(status);
            }
            finally { Close(ref file); }
        }

        /// <summary>A few threads take the next file each. (Parallel.For starts each at a place of its own.)</summary>
        static void InOrder(int count, int threads, Action<int> each)
        {
            int next = 0;
            void Work() { for (int i; (i = Interlocked.Increment(ref next) - 1) < count;) each(i); }
            var others = new Task[Math.Min(threads, count) - 1];
            for (int i = 0; i < others.Length; i++) others[i] = Task.Run(Work);
            Work();
            Task.WaitAll(others);
        }

        static string Open(string file, out IntPtr handle)
        {
            const int ERROR_FILE_NOT_FOUND = 2, ERROR_PATH_NOT_FOUND = 3, ERROR_ACCESS_DENIED = 5, ERROR_SHARING_VIOLATION = 32,
                ERROR_LOCK_VIOLATION = 33;
            handle = Native.CreateFileRaw(file, FILE_WRITE_DATA | SYNCHRONIZE, Native.FILE_SHARE_ALL, IntPtr.Zero,
                Native.OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1))
            {
                int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                handle = IntPtr.Zero;
                return error != ERROR_FILE_NOT_FOUND && error != ERROR_PATH_NOT_FOUND && error != ERROR_ACCESS_DENIED &&
                    error != ERROR_SHARING_VIOLATION && error != ERROR_LOCK_VIOLATION
                    ? Shown(file) + "\n" + new System.ComponentModel.Win32Exception(error).Message : null;
            }
            return null;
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
