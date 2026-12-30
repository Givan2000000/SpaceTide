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
        return status == 0 ? null : "Space for the copy could not be allocated: " + Message(status);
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
        return status == 0 ? null : "Space for the copy could not be allocated: " + Message(status);
    }
}
