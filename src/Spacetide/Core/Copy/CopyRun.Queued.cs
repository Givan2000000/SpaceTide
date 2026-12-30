using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed unsafe partial class CopyRun
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern IntPtr CreateEventW(IntPtr security, bool manualReset, bool signaled, IntPtr name);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool ReadFile(IntPtr file, byte* data, int length, IntPtr done, NativeOverlapped* operation);

        bool _queueReads;
#if TESTS
        // Time each caller. Reads can be in flight throughout an ordered write.
        long _submitTicks, _waitTicks, _writeTicks;
        int _queueBlocks;
#endif

        // Only the reader is asynchronous. A buffer cannot be reused until its
        // read and ordered write finish.
        struct ReadSlot
        {
            internal NativeOverlapped Read;
            internal byte* Data;
            internal bool Pending;
        }

        // Return false only before writing anything, so an unsupported source can
        // still take the usual path. Keep the original handle excluding writers.
        bool TryQueueReads(Worker w, IntPtr source, IntPtr target, long size, out string why)
        {
            why = null;
            const int IoPending = 997, InvalidFunction = 1, NotSupported = 50, InvalidParameter = 87;
            // Large files already have a pool. An ordinary copy can use its
            // spare check buffer for the next read once the first write starts.
            int count = w.Pool?.Length ?? 2, block = w.Capacity;
            ReadSlot* slots = stackalloc ReadSlot[count];
            for (int i = 0; i < count; i++) slots[i] = default;
            if (Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ, FILE_OPEN,
                FILE_NON_DIRECTORY_FILE | FILE_NO_INTERMEDIATE_BUFFERING, 0, 0, out IntPtr reader) != 0) return false;
            try
            {
                if (w.Pool == null && w.Check == w.Data) w.Check = (byte*)Alloc(block);
                for (int i = 0; i < count; i++)
                {
                    slots[i].Data = w.Pool != null ? (byte*)w.Pool[i] : i == 0 ? w.Data : w.Check;
                    slots[i].Read.EventHandle = CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
                    if (slots[i].Read.EventHandle == IntPtr.Zero) return false;
                }
                long issued = 0, at = 0;
                int next = 0;
                while (at < size)
                {
                    _o.Pause?.Wait(_ct);
                    if (_ct.IsCancellationRequested || TakenOff(w)) { why = Stopped; return true; }
#if TESTS
                    long start = _o.TimeSteps ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
#endif
                    while (issued < size && issued - at < (long)count * block)
                    {
                        int i = (int)(issued / block % count);
                        ReadSlot* slot = &slots[i];
                        slot->Read.OffsetLow = (int)issued;
                        slot->Read.OffsetHigh = (int)(issued >> 32);
                        if (!ReadFile(reader, slot->Data, block, IntPtr.Zero, &slot->Read))
                        {
                            int error = Marshal.GetLastWin32Error();
                            if (error != IoPending)
                            {
                                if (at == 0 && (error == InvalidFunction || error == NotSupported || error == InvalidParameter))
                                    return false;
                                why = new Win32Exception(error).Message;
                                return true;
                            }
                        }
                        slot->Pending = true;
                        issued += block;
                    }
#if TESTS
                    long issuedAt = _o.TimeSteps ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
#endif
                    ReadSlot* current = &slots[next];
                    bool ok = _calls.Read(reader, &current->Read, out uint done);
                    current->Pending = false;
                    if (!ok) { why = new Win32Exception(Marshal.GetLastWin32Error()).Message; return true; }
#if TESTS
                    if (_o.TimeSteps)
                    {
                        long completed = System.Diagnostics.Stopwatch.GetTimestamp();
                        Interlocked.Add(ref _submitTicks, issuedAt - start);
                        Interlocked.Add(ref _waitTicks, completed - issuedAt);
                    }
#endif
                    int n = (int)Math.Min(size - at, block);
                    if (done != n || (at + n == size && (!Query(source, out var actual) || actual.Size != size)))
                    { why = "This file changed while it was being copied."; return true; }
                    if (_ct.IsCancellationRequested) { why = Stopped; return true; }
                    byte* data = current->Data;
                    int length = (n + Sector - 1) & -Sector;
                    for (int i = n; i < length; i++) data[i] = 0;
                    long offset = at;
#if TESTS
                    if (_o.TimeSteps) start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                    int status = NtWriteFile(target, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, data, (uint)length, &offset, IntPtr.Zero);
                    if (status != 0) { why = "The copy could not be written: " + Message(status); return true; }
                    if ((long)io.Information != length) { why = "The copy could not be written in full."; return true; }
#if TESTS
                    if (_o.TimeSteps)
                    {
                        Interlocked.Add(ref _writeTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
                        Interlocked.Increment(ref _queueBlocks);
                    }
                    Interlocked.Increment(ref _o.QueuedWrites);
                    AfterWriteForTests?.Invoke(target, at, length);
#endif
                    at += n;
                    w.Bytes += n;
                    next = (next + 1) % count;
                }
                if (_ct.IsCancellationRequested || TakenOff(w)) why = Stopped;
                else if ((size & (Sector - 1)) != 0)
                {
                    int status = SetLength(target, size);
                    if (status != 0) why = "Space for the copy could not be allocated: " + Message(status);
                }
                return true;
            }
            finally
            {
                // Never let a pending read outlive either the stack record or its buffer. Those still
                // waiting after a stop or an error are not needed.
                for (int i = 0; i < count; i++)
                    if (slots[i].Pending)
                    {
                        CancelIoEx(reader, null);
                        break;
                    }
                for (int i = 0; i < count; i++)
                {
                    if (slots[i].Pending) _calls.Read(reader, &slots[i].Read, out _);
                    if (slots[i].Read.EventHandle != IntPtr.Zero) Native.CloseHandle(slots[i].Read.EventHandle);
                }
                Close(ref reader);
            }
        }
    }
}
