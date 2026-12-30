using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// How fast a disk reads from its start to its end: some megabytes at places spread evenly over the whole of it, whatever
    /// lies there.  A hard disk is fastest at its start, on its outer tracks; a place far below its neighbors is one it
    /// has trouble reading.  Nothing is written.  Windows lets only an administrator read a disk this way.
    /// </summary>
    internal static unsafe class DiskCurve
    {
        const int Settle = 1 << 20, Timed = 4 << 20;
        /// <summary>A place that takes longer is given up, so one bad spot cannot hold the test for minutes.</summary>
        const int MostMs = 4000;

        /// <summary>MB/s at each place, -1 where it could not be read; null where the disk cannot be read at all.</summary>
        /// <param name="sofar">the places read until now, the others not a number - on the test's own thread</param>
        internal static double[] Read(int disk, int places, CancellationToken cancel, Action<double[]> sofar = null)
        {
            using var h = Native.CreateFileW(@"\\.\PhysicalDrive" + disk, Native.GENERIC_READ, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_NO_BUFFERING | Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h.IsInvalid) return null;
            long length = LengthOf(h);
            if (length < (long)places * (Settle + Timed)) return null;
            return Read(places, length, (at, bytes) => new Reader(h).Read(at, bytes), cancel, sofar);
        }

        /// <param name="read">reads so many bytes from a place on; how many milliseconds it took, or -1</param>
        internal static double[] Read(int places, long length, Func<long, int, double> read, CancellationToken cancel, Action<double[]> sofar)
        {
            var speeds = new double[places];
            for (int i = 0; i < places; i++) speeds[i] = double.NaN;
            int got = 0;
            for (int i = 0; i < places && !cancel.IsCancellationRequested; i++)
            {
                long at = (long)((length - Settle - Timed) * (i / (double)Math.Max(1, places - 1))) / Settle * Settle;
                // (the first part brings the heads there; only what follows is timed)
                double ms = read(at, Settle) < 0 ? -1 : read(at + Settle, Timed);
                speeds[i] = ms > 0 ? Timed / 1e3 / ms : -1;
                if (ms > 0) got++;
                else if (got == 0 && i >= 2) return null;       // (it does not let itself be read this way)
                if (i % 4 == 3) sofar?.Invoke((double[])speeds.Clone());
            }
            return got > 0 ? speeds : null;
        }

        static long LengthOf(Microsoft.Win32.SafeHandles.SafeFileHandle h)
        {
            long length = 0;
            return Native.DeviceIoControl(h, 0x0007405C, null, 0, &length, 8, out _, IntPtr.Zero) ? length : 0;    // IOCTL_DISK_GET_LENGTH_INFO
        }

        sealed class Reader
        {
            readonly Microsoft.Win32.SafeHandles.SafeFileHandle _h;
            internal Reader(Microsoft.Win32.SafeHandles.SafeFileHandle h) => _h = h;

            internal double Read(long at, int bytes)
            {
                byte* mem = (byte*)Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)bytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                if (mem == null) return -1;
                using var done = new ManualResetEvent(false);
                var ov = (NativeOverlapped*)Marshal.AllocHGlobal(sizeof(NativeOverlapped));
                try
                {
                    *ov = default;
                    ov->OffsetLow = (int)(at & 0xFFFFFFFF);
                    ov->OffsetHigh = (int)(at >> 32);
                    ov->EventHandle = done.SafeWaitHandle.DangerousGetHandle();
                    long began = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (!Native.ReadFileAsync(_h, mem, (uint)bytes, IntPtr.Zero, ov) && Marshal.GetLastWin32Error() != 997) return -1;
                    bool late = !done.WaitOne(MostMs);
                    if (late) CancelIoEx(_h, ov);
                    // (it is answered before its memory is freed, also when it was given up)
                    bool ok = Native.GetOverlappedResult(_h, ov, out uint got, true) && got == bytes;
                    return ok && !late ? Math.Max(0.001, (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency) : -1;
                }
                finally
                {
                    Marshal.FreeHGlobal((IntPtr)ov);
                    Native.VirtualFree((IntPtr)mem, UIntPtr.Zero, Native.MEM_RELEASE);
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CancelIoEx(Microsoft.Win32.SafeHandles.SafeFileHandle file, NativeOverlapped* overlapped);
    }
}
