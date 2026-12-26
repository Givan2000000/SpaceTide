using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Scanning
{
    public sealed unsafe partial class NtfsMftScanner
    {
        const int QueuedReadBytes = 128 << 10;
        const int QueueDepth = 32;

        // With few gaps, large sequential reads have less overhead. A zero bitmap byte identifies
        // eight consecutive unused records. Count only complete bytes belonging to this index.
        bool HasReadGaps()
        {
            if (_bitmap == null) return false;
            int bytes = _records / 8;
            int empty = 0;
            for (int i = 0; i < bytes; i++)
                if (_bitmap[i] == 0) empty++;
            // A nearly empty index also finishes sooner on the ordinary plan. The exact transfer size is
            // known after planning. This upper bound avoids splitting a small read into smaller pieces.
            return empty >= (bytes + 15) / 16 && (long)(bytes - empty + 1) * 8 * _recSize >= (32L << 20);
        }

        // Return true only to resume record queries at the next unclaimed chunk.
        // Each slot owns its buffer until Windows finishes the read and the worker finishes parsing it.
        // Consume in submission order so consecutive records stay together in each worker's name pool.
        bool ReadQueued(Worker w, int depth, int stride, SafeFileHandle[] queries, ref int probeGap)
        {
            var chunks = new Chunk[depth];
            var events = new EventWaitHandle[depth];
            var pending = new bool[depth];
            NativeOverlapped* operations = stackalloc NativeOverlapped[depth];
            var calls = StuckCalls.Mine;
            using (var file = OpenData(overlapped: true))
            {
                try
                {
                    for (int i = 0; i < depth; i++)
                        events[i] = new EventWaitHandle(false, EventResetMode.ManualReset);

                    int head = 0, count = 0;
                    // Only the single hard-disk reader can have record handles here.
                    // Double the interval on misses, from 16 MiB to 1 GiB.
                    int retry = queries == null ? -1 : _nextChunk + 1 + probeGap;
                    bool end = false;
                    while (!_ct.IsCancellationRequested && _error == null)
                    {
                        // reads already asked for finish meanwhile; their buffers wait here with the worker
                        _p.WaitWhilePaused(_ct);
#if TESTS
                        long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                        while (!end && count < depth)
                        {
                            // A split extent needs the synchronous reader. Do not
                            // seek past it and back on the two-slot disk path.
                            if (depth == 2 && count != 0 && !pending[head]) break;
                            if (queries != null && _nextChunk + 1 == retry && retry < _chunks.Length)
                            {
                                if (count != 0) break; // drain the queue before handing off this chunk
                                probeGap = Math.Min(256, probeGap * 2);
                                if (RecordReady(queries[0], _chunks[retry])) return true;
                                retry += probeGap;
                            }
                            int ci = Interlocked.Increment(ref _nextChunk);
                            if (ci >= _chunks.Length) { end = true; break; }
                            int slot = (head + count) % depth;
                            var chunk = chunks[slot] = _chunks[ci];
                            count++;
                            if (!DiskOffset(chunk, out long offset)) continue;

                            operations[slot] = new NativeOverlapped
                            {
                                OffsetLow = (int)offset, OffsetHigh = (int)(offset >> 32),
                                EventHandle = events[slot].SafeWaitHandle.DangerousGetHandle()
                            };
                            events[slot].Reset();
                            byte* target = (byte*)w.Buffer + slot * stride;
                            if (!Native.ReadFileAsync(file, target, (uint)chunk.Bytes, IntPtr.Zero, operations + slot) &&
                                Marshal.GetLastWin32Error() != 997) // ERROR_IO_PENDING
                                throw new ScanException("Could not queue an MFT read.");
                            pending[slot] = true;
                        }
                        if (count == 0) break;

                        var c = chunks[head];
                        byte* buffer = (byte*)w.Buffer + head * stride;
                        bool read;
                        if (pending[head])
                        {
                            read = Finish(calls, file, operations + head, out uint bytes) && bytes == (uint)c.Bytes;
                            pending[head] = false;
                        }
                        else
                        {
                            // A chunk crossing an extent boundary, or including a sparse extent, needs the full run-list reader.
                            read = ReadStream(w.Handle, _mftExtents, c.StreamOffset, c.Bytes, buffer);
                        }
#if TESTS
                        w.TRead += System.Diagnostics.Stopwatch.GetTimestamp() - start;
#endif
                        if (read) ParseChunk(w, c, buffer);
                        else Interlocked.Increment(ref _readErrors);
                        head = (head + 1) % depth;
                        count--;
                    }
                }
                finally
                {
                    // Cancellation, a short read, or a parsing exception can leave other reads in flight.
                    // Join those reads before releasing their events or returning the worker's buffer.
                    for (int i = 0; i < depth; i++)
                    {
                        if (pending[i]) Finish(calls, file, operations + i, out _);
                        events[i]?.Dispose();
                    }
                }
            }
            return false;
        }

        static bool Finish(StuckCalls calls, SafeFileHandle file, NativeOverlapped* read, out uint bytes) =>
            calls == null ? Native.GetOverlappedResult(file, read, out bytes, true) : calls.Read(file.DangerousGetHandle(), read, out bytes);

        // A malformed run list can describe the same bytes twice. Only use the single-extent shortcut when
        // it agrees with ReadStream's coverage check for every chunk.
        bool OrderedExtents()
        {
            long end = 0;
            foreach (var run in _mftExtents)
            {
                if (run.Vcn < end || run.Clusters <= 0 || run.Vcn > long.MaxValue / _clusterSize - run.Clusters) return false;
                end = run.Vcn + run.Clusters;
            }
            return true;
        }

        bool DiskOffset(Chunk c, out long offset)
        {
            int index = _mftExtents.Count == 1 ? 0 : FirstRun(c.StreamOffset);
            if (index < _mftExtents.Count)
            {
                var run = _mftExtents[index];
                long start = run.Vcn * _clusterSize;
                if (c.StreamOffset >= start && run.Lcn >= 0 && c.StreamOffset + c.Bytes <= start + run.Clusters * _clusterSize)
                {
                    offset = _dataBase + run.Lcn * _clusterSize + (c.StreamOffset - start);
                    return true;
                }
            }
            offset = 0;
            return false;
        }
    }
}
