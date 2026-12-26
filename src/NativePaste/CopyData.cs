using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy;

// Local, ordinary files only. Keep verification, removal, adaptive reads, streams and
// publication in their existing paths. Never restart after the first write.
internal sealed unsafe partial class CopyRun
{
#if TESTS
    internal static int NativeFiles, NativeStreams;
    internal static int NativeFlushed;
    int _firstAssigned;

    // Keep a bounded sample for --paste-times. Each native call borrows one
    // stack record until PasteEnd has joined the worker on every exit path.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Sample { internal long Calls, Total, Peak, Offset; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PipeTimes { internal Sample Read, Full, Write, Empty; }

    internal static (long Size, int Chunk, int First, int Slots, int Capacity, PipeTimes Times, string ReadMode)[] PipeLog;
    internal static void StartPipeLog() => PipeLog = new (long, int, int, int, int, PipeTimes, string)[8];
#endif
    bool _rollingHints, _trimDirectPair;

    // Windows notes what this program reads and writes through Windows' memory, and would read it all again before the next
    // copy starts: these leave no note.  (Not over a network, where a server is asked and no drive of this PC.)
    bool _quiet;
    int _missing;       // what was read last had to come from a drive (as Ahead in CopyData.cpp keeps it)

    [DllImport("PasteWindow", ExactSpelling = true)]
    internal static extern int QuietRead(IntPtr source, byte* data, int capacity, long at, long size, out Native.IO_STATUS_BLOCK io, ref int missing);
    [DllImport("PasteWindow", ExactSpelling = true)]
    internal static extern int QuietWrite(IntPtr target, byte* data, int length, long at, out Native.IO_STATUS_BLOCK io);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteBlock(IntPtr source, IntPtr target, byte* data, int block, int size, int aligned, int buffered, ref int missing);
    [DllImport("PasteWindow", ExactSpelling = true)]
#if TESTS
    static extern IntPtr PasteBegin(IntPtr source, IntPtr* buffers, int count, int block, long size, int prefetch, int first, PipeTimes* times);
#else
    static extern IntPtr PasteBegin(IntPtr source, IntPtr* buffers, int count, int block, long size, int prefetch);
#endif
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteNext(IntPtr pipe, IntPtr target, int size, int aligned);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteEnd(IntPtr pipe);

    // ---- one new file written by several threads at once (Spread in CopyData.cpp) ----
    internal const long SpreadFrom = 2 << 20;
    bool _spread, _spreadShort;    // for the large files, and for the others too as they are few
    bool _pairedSpread;
    int _spreadThreads;
    long _throughMemory, _throughShare;    // how much more this job may bring into Windows' memory, and its share at first

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern IntPtr SpreadBegin(IntPtr source, IntPtr* buffers, int count, int first, int block, long size, int through, int missing);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int SpreadReady(IntPtr spread, IntPtr target);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int SpreadNext(IntPtr spread, out long done);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void SpreadHold(IntPtr spread, int hold);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int SpreadEnd(IntPtr spread, int stop, out long fetched);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int SpreadWhole(IntPtr target, long size);
#if TESTS
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int SpreadWritten(IntPtr spread, out long at, out int length);
    internal static int SpreadFiles, SpreadThrough, SpreadUndone;    // begun, of them read through Windows' memory, and given up
    internal static bool OnlyTimed;     // the hook only takes the time, which the C++ part does itself without holding a thread

    // Reads two blocks of a source that does not answer, until the stop. Returns the error it ends with.
    internal static int StallForTests(IntPtr source, bool spread, CancellationToken stop, out bool noAnswer)
    {
        using var calls = new StuckCalls(stop);
        using var caller = calls.Enter();
        IntPtr* buffers = stackalloc IntPtr[2] { Alloc(Sector), Alloc(Sector) };
        int error;
        if (spread)
        {
            IntPtr threads = SpreadBegin(source, buffers, 2, Sector, Sector, 2 * Sector, 0, 0);
            error = SpreadEnd(threads, 0, out _);
        }
        else
        {
            IntPtr pipe = PasteBegin(source, buffers, 2, Sector, 2 * Sector, 0, Sector, null);
            error = PasteNext(pipe, IntPtr.Zero, Sector, Sector);
            PasteEnd(pipe);
        }
        for (int i = 0; i < 2; i++) Native.VirtualFree(buffers[i], UIntPtr.Zero, Native.MEM_RELEASE);
        noAnswer = calls.NoAnswer;
        return error;
    }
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
        // Two files on the same NVMe volume already overlap. Give the first write
        // a head start and keep two blocks per stream for mid-sized files.
        bool paired = _pairedSpread && size >= (64L << 20) && size <= (128L << 20);
        if (paired) threads = 2;
        int first = paired ? 512 << 10 : block;
#if TESTS
        if (_o.LargeChunk > 0) block = _o.LargeChunk;
        if (_o.LargeBuffers > 0) threads = _o.LargeBuffers;
        if (_o.FirstChunk > 0) first = Math.Min(block, _o.FirstChunk);
        if (_o.ForceColdSource) through = false;
        Interlocked.Increment(ref SpreadFiles);
        if (through) Interlocked.Increment(ref SpreadThrough);
#endif
        // The original handle goes on keeping writers out.
        int status = Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ, FILE_OPEN,
            FILE_NON_DIRECTORY_FILE | (through ? FILE_SEQUENTIAL_ONLY : FILE_NO_INTERMEDIATE_BUFFERING), 0, 0, out IntPtr reader);
        if (status != 0) return Message(status);
        IntPtr spread = IntPtr.Zero;
        try
        {
            block = AllocateLarge(w, block, threads);
            first = Math.Min(first, block);
            // The first blocks are read while the target is made.
            fixed (IntPtr* buffers = w.Pool) spread = SpreadBegin(reader, buffers, threads, first, block, size, through ? 1 : 0, _missing);
            if (spread == IntPtr.Zero) return CopyError(8);     // ERROR_NOT_ENOUGH_MEMORY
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
            if (spread != IntPtr.Zero) SpreadEnd(spread, 1, out _);
            Close(ref reader);
        }
    }

    /// <summary>This thread copies blocks too, and passes on Pause and Stop. Returns null, or why the copy does not count.</summary>
    string SpreadOut(Worker w, ref IntPtr spread, IntPtr target, long size, bool through)
    {
        const int NothingLeft = 38;   // ERROR_HANDLE_EOF
        long before = w.Bytes;
        string why = null;
        try
        {
            for (int error = 0; error == 0;)
            {
                // (the other threads wait at their next block as well)
                bool held = _o.Pause != null && _o.Pause.Paused || _o.Items != null && _o.Items.Any;
                if (held) SpreadHold(spread, 1);
                _o.Pause?.Wait(_ct);
                if (TakenOff(w) || _ct.IsCancellationRequested) { why = Stopped; break; }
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
                    SpreadHold(spread, 0);
                    if (error == NothingLeft && done < size) { Thread.Sleep(1); error = 0; }
                }
#endif
            }
        }
        catch (OperationCanceledException) { why = Stopped; }
        int end = SpreadEnd(spread, why != null ? 1 : 0, out long fetched);
        spread = IntPtr.Zero;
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
            if (status != 0) return "It could not be given its length: " + Message(status);
        }
        return (end = SpreadWhole(target, size)) == 0 ? null : CopyError(end);
    }

    static string CopyError(int error) => error == 1006 /* ERROR_FILE_INVALID */
        ? "It changed while it was copied." : new Win32Exception(error).Message;

    string NativeBlock(Worker w, IntPtr source, IntPtr target, int block, int size, bool direct)
    {
        int length = direct ? (size + Sector - 1) & -Sector : size;
        int error = PasteBlock(source, target, w.Data, block, size, length, direct ? 0 : 1, ref _missing);
        if (error != 0) return CopyError(error);
#if TESTS
        Interlocked.Increment(ref NativeFiles);
        AfterWriteForTests?.Invoke(target, 0, length);
#endif
        w.Bytes += size;
        if (length == size) return null;
        int status = SetLength(target, size);
        return status == 0 ? null : "It could not be given its length: " + Message(status);
    }

    string NativePipe(Worker w, IntPtr source, IntPtr target, long size, bool sourceCached, int chunk)
    {
        fixed (IntPtr* buffers = w.Pool)
        {
            bool prefetch = _rollingHints && sourceCached && size >= LargeFrom && size <= (2L << 30);
            int request = chunk;
#if TESTS
            if (_o.FirstChunk > chunk) return "The first request exceeds this pipeline's block size.";
            // Start both streams immediately. Only the first reader to arrive
            // shortens its first block, so the two streams request different ranges.
            if (_o.StaggerFirst && (_o.FirstChunk <= 0 || _o.FirstChunk == chunk))
                return "A staggered read needs a smaller first block.";
            if (_o.FirstChunk > 0 && (!_o.StaggerFirst || Interlocked.CompareExchange(ref _firstAssigned, 1, 0) == 0))
                request = _o.FirstChunk;
            PipeTimes times = default;
            var log = PipeLog;
            int first = request;
            IntPtr pipe = _o.NoNativeReader ? IntPtr.Zero : PasteBegin(source, buffers, w.Pool.Length, chunk, size, prefetch ? 1 : 0, first,
                log == null ? null : &times);
#else
            IntPtr pipe = PasteBegin(source, buffers, w.Pool.Length, chunk, size, prefetch ? 1 : 0);
#endif
            if (pipe == IntPtr.Zero) return Pipe(w, source, target, IntPtr.Zero, size, true, sourceCached);
#if TESTS
            int slot = Interlocked.Increment(ref NativeStreams) - 1;
#endif
            try
            {
                for (long at = 0; at < size;)
                {
                    _o.Pause?.Wait(_ct);
                    if (TakenOff(w) || _ct.IsCancellationRequested) return Stopped;
                    int n = (int)Math.Min(request, size - at);
                    int length = (n + Sector - 1) & -Sector;
                    int error = PasteNext(pipe, target, n, length);
                    if (error != 0) return CopyError(error);
#if TESTS
                    AfterWriteForTests?.Invoke(target, at, length);
#endif
                    at += n;
                    w.Bytes += n;
                    request = chunk;
                }
            }
            catch (OperationCanceledException) { return Stopped; }
            finally
            {
                PasteEnd(pipe);
#if TESTS
                if (log != null && (uint)slot < (uint)log.Length)
                    log[slot] = (size, chunk, first, w.Pool.Length, w.Capacity, times, w.ReadMode);
#endif
            }
        }
        if (_ct.IsCancellationRequested) return Stopped;
        if ((size & (Sector - 1)) == 0) return null;
        int status = SetLength(target, size);
        return status == 0 ? null : "It could not be given its length: " + Message(status);
    }
}
