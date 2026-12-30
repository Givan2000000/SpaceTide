#if !NATIVE_PASTE
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    // The app's side of CopyRun.Spread.  It does what the C++ part of the paste window does (Spread in src/NativePaste/CopyData.cpp,
    // which says why it is done this way), with threads that a stop can take back from a drive that does not answer (StuckCalls).
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed unsafe class SpreadCopy
    {
        const int Sector = CopyRun.Sector, Eof = 38, WriteFault = 29, Changed = 1006 /* ERROR_FILE_INVALID */, Pending = 997;
        const uint SetSparse = 0x900C4;

        readonly StuckCalls _calls;
        readonly IntPtr _source, _event;    // (the event is the caller's own; every other thread has one too)
        readonly IntPtr[] _buffers;
        readonly Thread[] _threads;
        readonly int _first, _block;        // the first block of every thread can be a short one: writing starts as soon as one is read
        readonly long _size;
        readonly object _turn = new object();
        IntPtr _section, _target;           // the target is set by Ready: the first blocks are read before it exists
        long _next, _done, _fetched;
        int _missing, _error;
        bool _closed, _held;
#if TESTS
        readonly Queue<(long At, int Length)> _written = new Queue<(long, int)>();    // for the hook that sees every block
        bool _reported;
#endif

        SpreadCopy(StuckCalls calls, IntPtr source, IntPtr signal, IntPtr[] buffers, int first, int block, long size, int missing)
        {
            (_calls, _source, _event, _buffers, _first, _block, _size, _missing) = (calls, source, signal, buffers, first, block, size, missing);
            _threads = new Thread[buffers.Length];
        }

        /// <param name="through">Read through Windows' memory.</param>
        /// <param name="missing">The file before this one was not there (<see cref="Ahead"/>).</param>
        internal static SpreadCopy Begin(StuckCalls calls, IntPtr source, IntPtr[] buffers, int first, int block, long size, bool through, int missing)
        {
            IntPtr signal = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            if (signal == IntPtr.Zero) return null;
            var job = new SpreadCopy(calls, source, signal, buffers, first, block, size, missing);
            if (through) job._section = Native.CreateFileMappingW(source, IntPtr.Zero, 2 /* PAGE_READONLY */, 0, 0, null);
            job.Start(1);
            return job;
        }

        // Each helper starts two more, so the caller only waits for the start of the first.
        void Start(int slot)
        {
            if (slot >= _threads.Length) return;
            var thread = new Thread(Help, 256 << 10) { IsBackground = true, Name = "Copy (one of several)" };
            try { thread.Start(slot); }
            catch (Exception ex) when (ex is OutOfMemoryException || ex is ThreadStateException) { return; }     // (fewer do it too)
            _threads[slot] = thread;
        }

        void Help(object slot)
        {
            int mine = (int)slot;
            Start(mine * 2);
            Start(mine * 2 + 1);
            IntPtr signal = IntPtr.Zero;
            try
            {
                using var working = _calls.Enter();
                signal = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
                if (signal != IntPtr.Zero)
                    while (Step(mine, signal) && Go()) { }
            }
            catch (Exception ex) { Fail(ex is OutOfMemoryException ? 8 : WriteFault); }     // (it would end the app)
            finally { if (signal != IntPtr.Zero) Native.CloseHandle(signal); }
        }

        // Both files are asynchronous, so the threads can share them: every request has its own place and event.
        int Result(IntPtr file, bool started, NativeOverlapped* io, int expected, int mismatch)
        {
            if (!started && Marshal.GetLastWin32Error() is var error && error != Pending) return Known(error);
            return !_calls.Read(file, io, out uint n) ? Known(Marshal.GetLastWin32Error()) : n == expected ? 0 : mismatch;
        }

        // (what failed never counts as done, whatever Windows says of it)
        static int Known(int error) => error != 0 ? error : WriteFault;

        static NativeOverlapped Place(long at, IntPtr signal) => new NativeOverlapped { OffsetLow = (int)at, OffsetHigh = (int)(at >> 32), EventHandle = signal };

        // Waits until the target can be written to, and while the copy is held.
        bool Go()
        {
            lock (_turn)
            {
                while (!_closed && _error == 0 && (_held || _target == IntPtr.Zero)) Monitor.Wait(_turn);
                return !_closed && _error == 0;
            }
        }

        void Fail(int why)
        {
            lock (_turn)
            {
                if (_error == 0) _error = why;
                Monitor.PulseAll(_turn);
            }
        }

        // Takes the next block, reads it and writes it to the same place. False once there is nothing left to do.
        bool Step(int slot, IntPtr signal)
        {
            if (Volatile.Read(ref _closed)) return false;
            int count = _threads.Length;
            long i = Interlocked.Increment(ref _next) - 1, at = i < count ? i * _first : count * (long)_first + (i - count) * _block;
            if (at >= _size) return false;
            int most = i < count ? _first : _block, n = (int)Math.Min(most, _size - at), aligned = (n + Sector - 1) & -Sector;
            byte* data = (byte*)_buffers[slot];
            bool there = _section != IntPtr.Zero && Ahead(at, n);
            var io = Place(at, signal);
            long start = there ? Stopwatch.GetTimestamp() : 0;
            int error = Result(_source, ReadFile(_source, data, most, IntPtr.Zero, &io), &io, n, Changed);
            // (what should have been in memory came from a drive after all)
            if (there && Since(start) > 2000 + n / 1024) Volatile.Write(ref _missing, 2);
            if (error == Eof) error = Changed;
            if (error == 0)
            {
                if (!Go()) return false;
                for (byte* p = data + n, end = data + aligned; p < end; p++) *p = 0;
                io = Place(at, signal);
                error = Result(_target, WriteFile(_target, data, aligned, IntPtr.Zero, &io), &io, aligned, WriteFault);
            }
            if (error != 0) { Fail(error); return false; }
#if TESTS
            lock (_turn)
            {
                _written.Enqueue((at, aligned));
                // On a busy PC a helper can finish the entire file before the caller gets its first
                // turn to deliver the hook. Give the hook that turn while all workers are still active.
                if (slot != 0 && CopyRun.AfterWriteForTests != null)
                    while (!_reported && !_closed && _error == 0) Monitor.Wait(_turn);
            }
#endif
            Interlocked.Add(ref _done, n);
            return true;
        }

        static long Since(long start) => (Stopwatch.GetTimestamp() - start) * 1_000_000 / Stopwatch.Frequency;

        // Brings a part of the source into Windows' memory with many requests at once, and waits for it.  False: it may not be there.
        // One page is asked for first: what is there already is read faster than it is asked for.  _missing is 1 if the part before
        // came from a drive (the whole is then asked for at once) and 2 if a page was missing beside one that was there (the whole, always).
        bool Ahead(long at, int n)
        {
            IntPtr view = Native.MapViewOfFile(_section, Native.FILE_MAP_READ, (uint)(at >> 32), (uint)at, (UIntPtr)(uint)n);
            if (view == IntPtr.Zero) return false;
            try
            {
                long took = Volatile.Read(ref _missing) != 0 ? long.MaxValue : Ask(view, n / 2, 1);
                if (took > 5 && took <= 25) took = Ask(view, n / 4, 1);
                if (took <= 5) return true;
                took = Ask(view, 0, n);
                bool slow = took > 5 + n / 4200;
                Interlocked.CompareExchange(ref _missing, slow ? 1 : 0, slow ? 0 : 1);
                // A fast SSD can beat the threshold for trying a page again. Count the block against
                // the job's share unless it came back at memory speed (about 16 GB/s).
                if (took > 5 + n / 16384) Interlocked.Add(ref _fetched, n);
                return took != long.MaxValue;
            }
            catch (EntryPointNotFoundException) { return false; }     // (Windows 7)
            finally { Native.UnmapViewOfFile(view); }
        }

        static long Ask(IntPtr view, int from, int bytes)
        {
            IntPtr* range = stackalloc IntPtr[2] { view + from, (IntPtr)bytes };
            long start = Stopwatch.GetTimestamp();
            return PrefetchVirtualMemory(new IntPtr(-1), (UIntPtr)1, range, 0) ? Since(start) : long.MaxValue;
        }

        int Control(IntPtr file, uint code, byte* input, int length)
        {
            var io = Place(0, _event);
            return Result(file, DeviceIoControl(file, code, input, length, null, 0, IntPtr.Zero, &io), &io, 0, 0);
        }

        /// <summary>The new, empty target: its full length first, then its last sector, which moves the end of its data there.
        /// In a sparse file the gap costs nothing.</summary>
        internal int Ready(IntPtr target)
        {
            int error = Control(target, SetSparse, null, 0);
            if (error != 0) return error;
            long end = (_size + Sector - 1) & -(long)Sector;
            if ((error = SetLength(target, end)) != 0) return ErrorOf(error);
            var io = Place(end - Sector, _event);
            error = Result(target, WriteFile(target, Zeros, Sector, IntPtr.Zero, &io), &io, Sector, WriteFault);
            if (error != 0) return error;
            lock (_turn)
            {
                _target = target;
                Monitor.PulseAll(_turn);
            }
            return 0;
        }

        static readonly byte* Zeros = (byte*)Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)Sector, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);

        /// <summary>One block on the caller's thread. ERROR_HANDLE_EOF: every block has been taken.</summary>
        internal int Next(out long done)
        {
            bool more = Step(0, _event);
            done = Interlocked.Read(ref _done);
            lock (_turn) return _error != 0 ? _error : more ? 0 : Eof;
        }

#if TESTS
        /// <summary>The next block that is written and was not told yet, in the order they were.</summary>
        internal bool Written(out long at, out int length)
        {
            lock (_turn)
            {
                bool more = _written.Count > 0;
                if (more) _reported = true;   // Hold(false) wakes the helpers after the hook
                (at, length) = more ? _written.Dequeue() : default;
                return more;
            }
        }
#endif

        internal void Hold(bool hold)
        {
            lock (_turn)
            {
                _held = hold;
                Monitor.PulseAll(_turn);
            }
        }

        /// <summary>Waits for every thread. Success only if all of the file was read, at its length, and written.</summary>
        /// <param name="fetched">How much of it was not in Windows' memory before.</param>
        internal int End(bool stop, out long fetched)
        {
            if (stop)
                lock (_turn)
                {
                    _closed = true;
                    Monitor.PulseAll(_turn);
                }
            // (a helper has started its own two before it ends, so in this order every thread is seen)
            foreach (var thread in _threads) thread?.Join();
            fetched = _fetched;
            int error = _error;
            if (error == 0 && (_done != _size || !Query(_source, out var now) || now.Size != _size)) error = Changed;
            if (_section != IntPtr.Zero) Native.CloseHandle(_section);
            Native.CloseHandle(_event);
            return error;
        }

        /// <summary>The whole file is written: no longer sparse. Refused while any of it is still missing.</summary>
        internal static int Whole(StuckCalls calls, IntPtr target, long size)
        {
            if (!Query(target, out var info) || info.Size != size || info.Allocated < size) return WriteFault;
            IntPtr signal = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            if (signal == IntPtr.Zero) return 8;
            byte no = 0;
            int error = new SpreadCopy(calls, IntPtr.Zero, signal, Array.Empty<IntPtr>(), 0, 0, 0, 0).Control(target, SetSparse, &no, 1);
            Native.CloseHandle(signal);
            return error;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern IntPtr CreateEventW(IntPtr security, bool manualReset, bool signaled, IntPtr name);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool ReadFile(IntPtr file, byte* data, int length, IntPtr done, NativeOverlapped* operation);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool WriteFile(IntPtr file, byte* data, int length, IntPtr done, NativeOverlapped* operation);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr file, uint code, byte* input, int inputLength, byte* output, int outputLength, IntPtr done, NativeOverlapped* operation);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool PrefetchVirtualMemory(IntPtr process, UIntPtr count, IntPtr* ranges, uint flags);
    }

    internal sealed unsafe partial class CopyRun
    {
        // (named as the paste window's: CopyRun.Spread calls either)
        SpreadCopy SpreadBegin(IntPtr source, IntPtr* buffers, int count, int first, int block, long size, int through, int missing)
        {
            var own = new IntPtr[count];
            for (int i = 0; i < count; i++) own[i] = buffers[i];
            return SpreadCopy.Begin(_calls, source, own, first, block, size, through != 0, missing);
        }

        static int SpreadReady(SpreadCopy spread, IntPtr target) => spread.Ready(target);
        static int SpreadNext(SpreadCopy spread, out long done) => spread.Next(out done);
        static void SpreadHold(SpreadCopy spread, int hold) => spread.Hold(hold != 0);
        static int SpreadEnd(SpreadCopy spread, int stop, out long fetched) => spread.End(stop != 0, out fetched);
        int SpreadWhole(IntPtr target, long size) => SpreadCopy.Whole(_calls, target, size);
#if TESTS
        static int SpreadWritten(SpreadCopy spread, out long at, out int length) => spread.Written(out at, out length) ? 1 : 0;

        // Reads two blocks of a source that does not answer, until the stop. Returns the error it ends with.
        internal static int StallForTests(IntPtr source, CancellationToken stop, out bool noAnswer)
        {
            using var calls = new StuckCalls(stop);
            using var caller = calls.Enter();
            var buffers = new[] { Alloc(Sector), Alloc(Sector) };
            int error = SpreadCopy.Begin(calls, source, buffers, Sector, Sector, 2 * Sector, false, 0).End(false, out _);
            foreach (var buffer in buffers) Native.VirtualFree(buffer, UIntPtr.Zero, Native.MEM_RELEASE);
            noAnswer = calls.NoAnswer;
            return error;
        }
#endif
    }
}
#endif
