using System;
using System.ComponentModel;
using System.Threading;
using static Spacetide.Core.Copy.CopyNative;
#if NATIVE_PASTE
using SpreadJob = System.IntPtr;
#else
using SpreadJob = Spacetide.Core.Copy.SpreadCopy;
#endif

namespace Spacetide.Core.Copy
{
    // One new file written by several threads at once.  The threads are those of CopyData.cpp in the paste window, and of
    // SpreadCopy.cs in the app; what is asked of them, and what a copy must show before it counts, is the same here.
    internal sealed unsafe partial class CopyRun
    {
        internal const long SpreadFrom = 2 << 20;

        // When the adapter already splits a two MiB request, overlap another
        // read on each file using three 1 MiB blocks per file instead of two 2 MiB blocks.
        internal static bool SmallPair(CopyPlan plan, CopyOptions options, int cores, uint maxTransfer) =>
            maxTransfer >= (512 << 10) && maxTransfer <= (1 << 20) && cores >= 4 &&
            plan.Files == 2 && plan.Replaced == 0 && plan.NextLargest.Size >= (64L << 20) &&
            plan.Largest.Size <= (128L << 20) && options.FileLimit == 0 && options.Threads == 0;

        bool _spread, _spreadShort;    // for the large files, and for the others too as they are few
        int _pairThreads;
        int _spreadThreads;
        long _throughMemory, _throughShare;    // how much more this job may bring into Windows' memory, and its share at first
        int _missing;       // what was read last had to come from a drive (as Ahead keeps it)
#if TESTS
        internal static int SpreadFiles, SpreadThrough, SpreadUndone;    // begun, of them read through Windows' memory, and given up
#if NATIVE_PASTE
        internal static bool OnlyTimed;     // the hook only takes the time, which the C++ part does itself without holding a thread
#else
        const bool OnlyTimed = false;
#endif
#endif

        /// <summary>
        /// Whether a file is read through Windows' memory: what is there already needs no drive, and the rest is read as fast.
        /// Once a job has brought its share in, a small part of the free memory, the rest goes past it: what other programs keep
        /// there stays.  A file changed a short while ago is taken to be there still, up to half of the free memory.  (Nothing
        /// is read to find out, as one read through memory slows all that go past it.)
        /// </summary>
        bool ReadThrough(long size, long changed)
        {
            long left = Interlocked.Add(ref _throughMemory, -size);
            if (_cachedSource || left >= 0 || left >= -6 * _throughShare &&
                DateTime.UtcNow.ToFileTimeUtc() - changed < TimeSpan.TicksPerHour) return true;
            Interlocked.Add(ref _throughMemory, size);
            return false;
        }

        /// <summary>A file's data, written by several threads at once into a new file under <paramref name="unfinished"/>.
        /// Returns null, or why there is no copy.</summary>
        string Spread(Worker w, IntPtr source, bool through, IntPtr folder, string unfinished, uint attributes, long size, out IntPtr target)
        {
            target = IntPtr.Zero;
            // (NTFS joins the blocks: shorter ones do not leave the file in more pieces.  And with much more than 16 MiB on
            // their way, all files together, some drives stall.)
            int block = size < LargeFrom ? 1 << 20 : 2 << 20;
            int threads = (int)Math.Max(2, Math.Min(_spreadThreads, (size + block - 1) / block));
            // Give the first write a head start when two files share an NVMe volume.
            bool paired = _pairThreads != 0 && size >= (64L << 20) && size <= (128L << 20);
            if (paired)
            {
                threads = _pairThreads;
                if (threads == 3) block = 1 << 20;
            }
            int first = paired ? 512 << 10 : block;
#if TESTS
#if NATIVE_PASTE
            if (_o.LargeChunk > 0) block = _o.LargeChunk;
            if (_o.LargeBuffers > 0) threads = _o.LargeBuffers;
            if (_o.FirstChunk > 0) first = Math.Min(block, _o.FirstChunk);
#endif
            if (_o.ForceColdSource) through = false;
            Interlocked.Increment(ref SpreadFiles);
            if (through) Interlocked.Increment(ref SpreadThrough);
#endif
            // The original handle goes on keeping writers out.
            int status = Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ, FILE_OPEN,
                FILE_NON_DIRECTORY_FILE | (through ? FILE_SEQUENTIAL_ONLY : FILE_NO_INTERMEDIATE_BUFFERING), 0, 0, out IntPtr reader);
            if (status != 0) return Message(status);
            SpreadJob spread = default;
            try
            {
                block = AllocateLarge(w, block, threads);
                first = Math.Min(first, block);
                // The first blocks are read while the target is made.
                fixed (IntPtr* buffers = w.Pool) spread = SpreadBegin(reader, buffers, threads, first, block, size, through ? 1 : 0, _missing);
                if (spread == default(SpreadJob)) return CopyError(8);     // ERROR_NOT_ENOUGH_MEMORY
                // (every thread uses this one handle, and it goes on refusing other writers)
                status = Create(folder, unfinished, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE,
                    FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY | FILE_NO_INTERMEDIATE_BUFFERING, attributes, 0, out target);
#if TESTS
                if (_o.RefuseSpread && status == 0) status = STATUS_INVALID_PARAMETER;
#endif
                if (status != 0) return Message(status);
                int error = SpreadReady(spread, target);
                return error != 0 ? CopyError(error) : SpreadOut(w, ref spread, target, size, through);
            }
            finally
            {
                // No thread may still use the buffers or the handles.
                if (spread != default(SpreadJob)) SpreadEnd(spread, 1, out _);
                Close(ref reader);
            }
        }

        /// <summary>This thread copies blocks too, and passes on Pause and Stop. Returns null, or why the copy does not count.</summary>
        string SpreadOut(Worker w, ref SpreadJob spread, IntPtr target, long size, bool through)
        {
            const int NothingLeft = 38;   // ERROR_HANDLE_EOF
            long before = w.Bytes;
            string why = null;
#if TESTS
            bool reporting = false;
#endif
            try
            {
                for (int error = 0; error == 0;)
                {
                    // (the other threads wait at their next block as well)
                    bool held = _o.Pause != null && _o.Pause.Paused || ItemHeld(w);
                    // Never block the caller without holding the helpers too. A Pause arriving between
                    // the check and Wait otherwise leaves them copying until the caller is resumed.
                    if (held)
                    {
                        SpreadHold(spread, 1);
                        _o.Pause?.Wait(_ct);
                    }
                    if (TakenOff(w, held) || _ct.IsCancellationRequested) { why = Stopped; break; }
#if TESTS
                    // Release the helpers only once a Pause or Stop requested by the hook has been handled.
                    if (reporting) { held = true; reporting = false; }
#endif
                    if (held) SpreadHold(spread, 0);
                    error = SpreadNext(spread, out long done);
                    w.Bytes = before + done;
                    if (error != 0 && error != NothingLeft) why = CopyError(error);
#if TESTS
                    if (AfterWriteForTests != null && !OnlyTimed)
                    {
                        // The hook sees every block, those of the other threads too, on this one, while they wait.
                        SpreadHold(spread, 1);
                        while (SpreadWritten(spread, out long at, out int length) != 0) AfterWriteForTests?.Invoke(target, at, length);
                        if (error == NothingLeft && done < size) { Thread.Sleep(1); error = 0; }
                        if (error == 0) reporting = true;
                        else SpreadHold(spread, 0);
                    }
#endif
                }
            }
            catch (OperationCanceledException) { why = Stopped; }
            int end = SpreadEnd(spread, why != null ? 1 : 0, out long fetched);
            spread = default;
            if (through)
            {
                Interlocked.Add(ref _throughMemory, size - fetched);
                _missing = fetched > 0 ? 1 : 0;
            }
            if (why != null) return why;
            if (end != 0) return CopyError(end);
            w.Bytes = before + size;
            if (_ct.IsCancellationRequested) return Stopped;
            if ((size & (Sector - 1)) != 0)
            {
                int status = SetLength(target, size);
                if (status != 0) return "Space for the copy could not be allocated: " + Message(status);
            }
            return (end = SpreadWhole(target, size)) == 0 ? null : CopyError(end);
        }

        static string CopyError(int error) => error == 1006 /* ERROR_FILE_INVALID */
            ? "This file changed while it was being copied." : new Win32Exception(error).Message;
    }
}
