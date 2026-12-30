using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Spacetide.Core.Duplicates;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    /// <summary>
    /// Reading a hard drive that feeds a faster one.  A disk asked for one thing at a time waits for each next
    /// request with its head where the last one ended; asked for many at once it serves them in the order that suits
    /// it.  So its queue is kept full - with requests that lie near each other, or the head spends the time going
    /// to and fro: ordinary files are handed out in the order they lie on the disk (<see cref="NextOnDisk"/>), and
    /// a large file has its next blocks asked for while the one in hand is still coming (<see cref="ReadQueued"/>).
    /// </summary>
    internal sealed unsafe partial class CopyRun
    {
        /// <summary>How many of the plan's files are put in the disk's order at a time.</summary>
        const int DiskWindow = 4096;
        /// <summary>How many blocks of a large file are on their way at once.</summary>
        const int DiskQueue = 16;

        /// <summary>A window that closes on the clock with fewer files than this was not answered from memory.</summary>
        const int DiskSlowWindow = 256;

        long[] _windowPlace, _windowFile;
        int _windowAt, _windowCount;
        // The drive's index had to be read to say where files lie: the rest go out in the plan's order.
        bool _unplaced;
        // A large file from a hard drive: how many of its blocks are asked for at once (0: one at a time).
        int _queueDepth;
#if TESTS
        /// <summary>Tests: how many files said where they lie.</summary>
        internal int Placed;
#endif

        [DllImport("ntdll.dll")]
        static extern int NtFsControlFile(IntPtr file, IntPtr ev, IntPtr apc, IntPtr context, out Native.IO_STATUS_BLOCK io,
            uint code, void* input, uint inputLength, void* output, uint outputLength);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool CancelIoEx(IntPtr file, NativeOverlapped* operation);

        /// <summary>The next file of a run that reads a hard drive (called under <see cref="_next"/>).  The plan's
        /// files are taken in its own order, some thousands at a time, and handed out by where their data begins on
        /// the disk: with several of them open at once the head crosses them in one sweep.</summary>
        bool NextOnDisk(out int folder, out int index)
        {
            if (_windowAt == _windowCount && !_unplaced) FillWindow();
            if (_windowAt == _windowCount) { folder = index = 0; return false; }
            long file = _windowFile[_windowAt++];
            folder = (int)(file >> 32);
            index = (int)file;
            return true;
        }

        void FillWindow()
        {
            _windowAt = _windowCount = 0;
            _windowPlace ??= new long[DiskWindow];
            _windowFile ??= new long[DiskWindow];
            byte* reply = stackalloc byte[32];
            // Asking takes microseconds a file while the drive's index is in memory.  Where it is not, each answer
            // is a read of the disk, one at a time, while the other threads wait here: the window closes on the
            // clock, and the files after it go out in the plan's order, opened by all threads at once.
            long late = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 20;
            int n = 0, every = 15;
            bool full = false;
#if TESTS
            if (_o.SlowIndex) { late = 0; every = 0; }
#endif
            while (!full && _folder < _plan.Folders && n < DiskWindow)
            {
                int d = _folder, left = _plan.Count[d] - _at;
                if (left <= 0) { _folder++; _at = 0; continue; }
                int first = _plan.First[d] + _at, end = first + Math.Min(left, DiskWindow - n), i = first;
                var part = _plan.Parts[_plan.PartOf[d]];
                // (files that only change folders are not read at all)
                IntPtr from = IntPtr.Zero;
                bool ask = (_plan.FolderFlags[d] & CopyPlan.FolderSame) == 0 &&
                    OpenCheckedFolder(_plan.From[d], _plan.SourceFolderIds?[d], out from) == 0;
                fixed (char* names = part.Names)
                    while (i < end && !full)
                    {
                        int at = i++;
                        if (_selection != Selection.All && !Selected(d, at)) continue;
                        long place = -1;
                        if (ask && part.Size[at] >= CopyPlan.TinyLimit && (part.Flags[at] & (CopyPlan.Special | CopyPlan.Leave)) == 0)
                            place = FirstCluster(from, names + part.NameAt[at], part.NameLength[at], reply);
#if TESTS
                        if (place >= 0) Placed++;
#endif
                        // A large file goes first, to the thread that reads large files: its long run of blocks is
                        // on its way while the other files are crossed.  One that has no place of its own keeps the
                        // plan's order, ahead of those that have.
                        _windowPlace[n] = place < 0 ? (long.MinValue >> 1) + n :
                            _large != null && part.Size[at] >= LargeFrom ? long.MinValue + place : place;
                        _windowFile[n++] = ((long)d << 32) | (uint)at;
                        full = (n & every) == 0 && Stopwatch.GetTimestamp() > late;
                    }
                Close(ref from);
                _at += i - first;
            }
            if (full && n < DiskSlowWindow) _unplaced = true;
#if NATIVE_PASTE
            if (n > 1) _windowPlace.AsSpan(0, n).Sort(_windowFile.AsSpan(0, n));
#else
            if (n > 1) Array.Sort(_windowPlace, _windowFile, 0, n);
#endif
            _windowCount = n;
        }

        /// <summary>The cluster a file's data begins at; -1 for a file with none of its own (it lives in the drive's
        /// index) and where the drive does not say.  Only its place is asked for: nothing of the file is read.</summary>
        static long FirstCluster(IntPtr folder, char* name, int chars, byte* reply)
        {
            const uint FSCTL_GET_RETRIEVAL_POINTERS = 0x00090073;
            if (Create(folder, name, chars, FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT, 0, 0, out IntPtr file) != 0) return -1;
            long from = 0;
            // (room for the first run of clusters alone: that there are more is no failure)
            int status = NtFsControlFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, FSCTL_GET_RETRIEVAL_POINTERS, &from, 8, reply, 32);
            Native.NtClose(file);
            return (status == 0 || status == STATUS_BUFFER_OVERFLOW) && *(int*)reply > 0 ? *(long*)(reply + 24) : -1;
        }

        /// <summary>
        /// The reader of <see cref="Pipe"/> for a hard drive: up to <see cref="_queueDepth"/> blocks of the file are
        /// on their way at once, so the disk never waits for us between two of them.  The pieces are handed on in the
        /// file's order, checked as the one-at-a-time reader checks them.  The file stays held against writers by
        /// <paramref name="source"/>; the reads go through a second way to the same file that does not wait for each.
        /// False only before anything was read (a source that takes no such reads): the caller then reads as before.
        /// </summary>
        bool ReadQueued(IntPtr source, bool retained, long size, int chunk, int pieces, ulong[] sums,
            CopyQueue<IntPtr> free, CopyQueue<Piece> filled, ref int stop, ref string readError)
        {
            const int IoPending = 997, EndOfFile = 38, InvalidFunction = 1, NotSupported = 50, InvalidParameter = 87;
            int depth = _queueDepth;
            // (a source kept for a move is open for removal: this way to it has to allow that)
            if (Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ | (retained ? Native.FILE_SHARE_DELETE : 0),
                FILE_OPEN, FILE_NON_DIRECTORY_FILE | FILE_NO_INTERMEDIATE_BUFFERING, 0, 0, out IntPtr reader) != 0) return false;
            NativeOverlapped* reads = stackalloc NativeOverlapped[depth];
            IntPtr* buffers = stackalloc IntPtr[depth];
            int* failed = stackalloc int[depth];
            for (int i = 0; i < depth; i++) { reads[i] = default; buffers[i] = IntPtr.Zero; failed[i] = 0; }
            int head = 0, pending = 0;
            try
            {
                for (int i = 0; i < depth; i++)
                    if ((reads[i].EventHandle = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero)) == IntPtr.Zero) return false;
                long issued = 0, at = 0;
                for (int k = 0; Volatile.Read(ref stop) == 0; k++)
                {
                    while (issued < size && pending < depth)
                    {
                        IntPtr buffer;
                        // (with nothing on its way, wait for the writer to give a buffer back)
                        if (pending == 0) buffer = free.Take();
                        else if (!free.TryTake(out buffer)) break;
                        int slot = (head + pending) % depth;
                        reads[slot].OffsetLow = (int)issued;
                        reads[slot].OffsetHigh = (int)(issued >> 32);
                        reads[slot].InternalLow = reads[slot].InternalHigh = IntPtr.Zero;
                        if (!ReadFile(reader, (byte*)buffer, chunk, IntPtr.Zero, &reads[slot]))
                        {
                            int error = Marshal.GetLastWin32Error();
                            if (error != IoPending)
                            {
                                if (issued == 0 && (error == InvalidFunction || error == NotSupported || error == InvalidParameter))
                                {
                                    free.Add(buffer);
                                    return false;
                                }
                                failed[slot] = error;
                            }
                        }
                        buffers[slot] = buffer;
                        pending++;
                        issued += chunk;
                    }
                    if (pending == 0) break;
                    uint done = 0;
                    int why = failed[head];
                    if (why == 0 && !_calls.Read(reader, &reads[head], out done)) why = Marshal.GetLastWin32Error();
                    IntPtr data = buffers[head];
                    buffers[head] = IntPtr.Zero;
                    failed[head] = 0;
                    head = (head + 1) % depth;
                    pending--;
                    if (why != 0 && why != EndOfFile) readError = "This file could not be read: " + new Win32Exception(why).Message;
                    int n = why == 0 ? (int)done : 0;
                    if (n > 0 && (k >= pieces || at + n > size)) { n = 0; readError = "This file changed while it was being copied."; }
                    if (n == 0) { free.Add(data); break; }
                    if (sums != null) sums[k] = ContentHash.Hash((byte*)data, n, _hashChoice);
                    filled.Add(new Piece { Buffer = data, Bytes = n, Index = k });
                    at += n;
                    if (n < chunk) break;
                }
                // (asked for up to its size only: a file that grew meanwhile is found here, as the one-at-a-time
                // reader's last read finds it)
                if (readError == null && Volatile.Read(ref stop) == 0 && at == size &&
                    (!Query(source, out var actual) || actual.Size != size)) readError = "This file changed while it was being copied.";
                return true;
            }
            finally
            {
                // Never let a read outlive its record here or its buffer.
                if (pending != 0) CancelIoEx(reader, null);
                for (int i = 0; i < depth; i++)
                {
                    if (buffers[i] != IntPtr.Zero)
                    {
                        if (failed[i] == 0) _calls.Read(reader, &reads[i], out _);
                        free.Add(buffers[i]);
                    }
                    if (reads[i].EventHandle != IntPtr.Zero) Native.CloseHandle(reads[i].EventHandle);
                }
                Close(ref reader);
            }
        }
    }
}
