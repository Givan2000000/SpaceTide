using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Drives
{
    /// <summary>One speed test of a drive: what each line of it (<see cref="SpeedRow.All"/>) reached, reading and writing.</summary>
    public sealed class SpeedResult
    {
        public DateTime When;
        public char Letter;
        public string DriveKey = "";
        public long FileBytes;
        public readonly SpeedPoint[] Read = new SpeedPoint[SpeedRow.All.Length], Write = new SpeedPoint[SpeedRow.All.Length];
        /// <summary>How often each line ran; the best of them counts.</summary>
        public int Runs = 1;
        /// <summary>MB/s at places spread evenly over the whole disk, from its start to its end; -1 where it could not be read, null: not measured.</summary>
        public double[] Curve;
        /// <summary>How long the test took; 0 in the tests saved before this was noted.</summary>
        public double Seconds;
        public string Error;

        // Large blocks (1 MB, 8 at a time, one after another - copying big files), then small ones (4 KB, anywhere in the file)
        // 32 at a time and one at a time (starting programs, opening many small files), in MB/s.
        public double SeqRead { get => Read[SpeedRow.Large8].Mbps; set => Read[SpeedRow.Large8].Mbps = value; }
        public double SeqWrite { get => Write[SpeedRow.Large8].Mbps; set => Write[SpeedRow.Large8].Mbps = value; }
        public double Rnd32Read { get => Read[SpeedRow.Small32].Mbps; set => Read[SpeedRow.Small32].Mbps = value; }
        public double Rnd32Write { get => Write[SpeedRow.Small32].Mbps; set => Write[SpeedRow.Small32].Mbps = value; }
        public double Rnd1Read { get => Read[SpeedRow.Small1].Mbps; set => Read[SpeedRow.Small1].Mbps = value; }
        public double Rnd1Write { get => Write[SpeedRow.Small1].Mbps; set => Write[SpeedRow.Small1].Mbps = value; }

        /// <summary>Single small blocks came back faster than flash or a wire can bring them (under about 8 millionths of a second): a cache
        /// in memory answered, such as the ones makers of SSDs offer.</summary>
        internal bool FromMemory => Read[SpeedRow.Small1].Mbps > 500;
        internal bool Has(int row) => Read[row].Mbps > 0 || Write[row].Mbps > 0;
        internal bool Shares(SpeedResult other) => Enumerable.Range(0, Read.Length).Any(row => Has(row) && other.Has(row)) || Curve != null && other.Curve != null;

        /// <summary>What is measured so far, for a page that shows it while the test goes on.</summary>
        internal SpeedResult Copy()
        {
            var copy = new SpeedResult { When = When, Letter = Letter, DriveKey = DriveKey, FileBytes = FileBytes, Runs = Runs, Curve = Curve, Seconds = Seconds, Error = Error };
            Array.Copy(Read, copy.Read, Read.Length);
            Array.Copy(Write, copy.Write, Write.Length);
            return copy;
        }
    }

    /// <summary>
    /// Times a drive the way the well-known disk speed tests do: a test file of its own on the drive, written once,
    /// then read and written in large and small blocks for a couple of seconds each - with Windows' cache left out
    /// (FILE_FLAG_NO_BUFFERING), so what is timed is the drive.  Requests are kept in flight with an I/O completion
    /// port on one thread, so "32 at a time" really is 32 waiting at the drive, as an NVMe SSD needs to show its speed;
    /// only the line that says so uses 16 threads.  The file is hidden, and Windows deletes it when the test ends however
    /// it ends (FILE_FLAG_DELETE_ON_CLOSE).
    /// </summary>
    public static unsafe class SpeedTest
    {
        public const long DefaultBytes = 1L << 30;
        const int Prepare = 8 << 20, MostWaiting = 512;

        /// <summary>Where the test file goes: the temporary folder where that is on the drive (always writable, and
        /// the system drive's root is not), else the drive's root.</summary>
        public static string FileFor(char letter)
        {
            string root = char.ToUpperInvariant(letter) + @":\";
            string temp = Path.GetTempPath();
            bool same = temp.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(VolumeInfo.GetVolumeRoot(temp), root, StringComparison.OrdinalIgnoreCase);
            return Path.Combine(same ? temp : root, "SpaceTide speed test.tmp");
        }

        /// <summary>The size of the test file: <paramref name="wanted"/>, less on a drive with little room (a tenth of
        /// its free space, down to 64 MB); 0 where even that does not fit.</summary>
        public static long SizeFor(long free, long wanted = DefaultBytes)
        {
            long size = Math.Min(wanted, free / 10) / (64L << 20) * (64L << 20);
            return size >= 64L << 20 ? size : 0;
        }

        /// <summary>The same for a drive, whose file system can have a limit of its own: no file of 4 GB fits on FAT32.</summary>
        internal static long SizeFor(VolumeInfo drive, long wanted = DefaultBytes) =>
            SizeFor(drive.FreeBytes, drive.FileSystem.StartsWith("FAT", StringComparison.OrdinalIgnoreCase) ? Math.Min(wanted, 1L << 30) : wanted);

        /// <summary>Rechecks a queued test on its worker. The letter may have changed hands, and the file
        /// may shrink with the space left but must never grow beyond what was agreed to.</summary>
        /// <param name="progress">which step, from 0, what it is called and how large the file is - on the test's own thread</param>
        /// <param name="say">translates each English step name and message (null: English)</param>
        /// <param name="measured">what is measured so far, after each pass - on the test's own thread</param>
        internal static SpeedResult RunConfirmed(DriveVolume volume, SpeedPlan plan, Action<int, string, long> progress,
            CancellationToken cancel, Func<string, string> say = null, Action<SpeedResult> measured = null)
        {
            cancel.ThrowIfCancellationRequested();
            var current = DriveVolume.Capture(VolumeInfo.Query(volume.Info.Root, null, device: false));
            string Say(string english) => say == null ? english : say(english);
            if (!volume.Matches(current)) return new SpeedResult { Error = Say("The drive was disconnected or replaced.") };
            long size = plan.Rows.Length == 0 ? 0 : SizeFor(current.Info, plan.Bytes);
            if (size == 0 && plan.Rows.Length > 0) return new SpeedResult { Error = Say("Too little free space for a test file") };
            return Run(FileFor(volume.Info.Letter), plan, size, (i, text) => progress?.Invoke(i, text, size), cancel, say, measured, volume.Info.Serial);
        }

        /// <summary>The same with the test file at <paramref name="path"/> (the tests put it in a folder of their own).</summary>
        internal static SpeedResult Run(string path, SpeedPlan plan, long fileBytes, Action<int, string> progress, CancellationToken cancel, Func<string, string> say = null,
            Action<SpeedResult> measured = null, uint? serial = null)
        {
            var clock = Stopwatch.StartNew();
            string Say(string english) => say == null ? english : say(english);
            var r = new SpeedResult { When = DateTime.Now, Letter = char.ToUpperInvariant(path[0]), FileBytes = fileBytes, Runs = plan.Runs };
            if (cancel.IsCancellationRequested) return Failed(r, null, cancel, say);
            // Recovery can start while a test is queued, and the command line has no confirmation dialog.
            if (AppData.IsHeld(path)) return Failed(r, Say("Recover is searching that drive. Choose a different destination or finish recovery first."), cancel, say);
            int step = 0;
            if (plan.Rows.Length > 0 && !Blocks(path, plan, fileBytes, r, ref step, progress, cancel, say, measured, serial)) return r;
            if (plan.Places > 0)
            {
                progress?.Invoke(step, Say("Reading across the whole disk"));
                r.Curve = DiskCurve.Read(plan.Disk, plan.Places, cancel, places =>
                {
                    r.Curve = places;
                    measured?.Invoke(r);
                });
                if (cancel.IsCancellationRequested) return Failed(r, null, cancel, say);
                if (r.Curve == null && plan.Rows.Length == 0) return Failed(r, Say(NoAnswer), cancel, say);
            }
            r.Seconds = clock.Elapsed.TotalSeconds;
            return r;
        }

        /// <summary>A test that a power loss or a pulled plug cut off left its hidden file, which Windows could not remove any more.
        /// (One that runs keeps its file to itself, so that one cannot be deleted.)</summary>
        static bool RemoveLeftover(string path)
        {
            try
            {
                var marks = File.GetAttributes(path);
                if ((marks & FileAttributes.Hidden) == 0 || (marks & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
                File.Delete(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        static bool Blocks(string path, SpeedPlan plan, long fileBytes, SpeedResult r, ref int step, Action<int, string> progress, CancellationToken cancel, Func<string, string> say,
            Action<SpeedResult> measured, uint? serial)
        {
            string Say(string english) => say == null ? english : say(english);
            bool Bad(string error)
            {
                Failed(r, error, cancel, say);
                return false;
            }
            // Delete-on-close must only apply to a file this test created.
            int e = 0;
            SafeFileHandle Create()
            {
                var made = Native.CreateFileW(path, Native.GENERIC_READ | Native.GENERIC_WRITE | N.DELETE, 0, IntPtr.Zero, Native.CREATE_NEW,
                    Native.FILE_ATTRIBUTE_HIDDEN | N.FILE_ATTRIBUTE_NOT_CONTENT_INDEXED | Native.FILE_FLAG_NO_BUFFERING | Native.FILE_FLAG_OVERLAPPED | Native.FILE_FLAG_DELETE_ON_CLOSE, IntPtr.Zero);
                e = made.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                return made;
            }
            var file = Create();
            if (e == 80 && RemoveLeftover(path))
            {
                file.Dispose();
                file = Create();
            }
            using (var h = file)
            {
                if (h.IsInvalid)
                {
                    r.Error = e == 5 ? Say("SpaceTide is not allowed to write to this drive. Start it as administrator and try again.")
                            : e == 19 ? Say("This drive is write-protected")
                            : string.Format(Say("The test file could not be created ({0})"), Message(e));
                    return false;
                }
                // A mount point or drive mapping may have changed between checking and opening.
                if (serial.HasValue && (!Duplicates.RawFiles.GetFileInformationByHandle(h, out var info) || info.VolumeSerialNumber != serial.Value))
                    return Bad(Say("The drive was disconnected or replaced."));
                IntPtr port = N.CreateIoCompletionPort(h, IntPtr.Zero, UIntPtr.Zero, 0);    // (as many threads at once as the PC runs)
                IntPtr mem = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)Prepare, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
                var ovs = (NativeOverlapped*)Marshal.AllocHGlobal(sizeof(NativeOverlapped) * MostWaiting);
                try
                {
                    if (port == IntPtr.Zero || mem == IntPtr.Zero) { r.Error = Say("Windows could not set the test up"); return false; }
                    // data that does not compress: some drives store zeros or repeats in less time than real data
                    ulong x = 0x9E3779B97F4A7C15UL ^ (ulong)DateTime.UtcNow.Ticks;
                    for (ulong* p = (ulong*)mem, end = p + Prepare / 8; p < end; p++) *p = x = Next(x);
                    if (!N.SetFilePointerEx(h, fileBytes, out _, 0) || !N.SetEndOfFile(h)) { r.Error = Say("There is not enough free space on this drive for the test"); return false; }

                    bool Pass(int block, int depth, int threads, int writes, bool random, double seconds, long maxBytes, out SpeedPoint read, out SpeedPoint write, out string error)
                    {
                        var load = new Load(h, port, (byte*)mem, ovs)
                        {
                            Block = block, Writes = writes, Random = random, FileBytes = fileBytes / block * block, MaxBytes = maxBytes, Cancel = cancel,
                        };
                        return load.Run(depth, threads, seconds, out read, out write, out error);
                    }

                    // the file written once from start to end, one request at a time: a write past what was written before
                    // makes Windows wait (it has to know the file holds data there), so this pass is not timed
                    progress?.Invoke(step++, Say("Writing the test file"));
                    if (!Pass(Prepare, 1, 1, 100, false, double.MaxValue, fileBytes, out _, out _, out string err)) return Bad(err);
                    foreach (int at in plan.Rows)
                    {
                        var row = SpeedRow.All[at];
                        for (int way = 0; way < SpeedPlan.Passes(at); way++)
                            for (int run = 0; run < plan.Runs; run++)
                            {
                                progress?.Invoke(step++, Say(way == 0 ? row.Reading : row.Writing));
                                // large blocks: up to four times through the file, so a fast SSD is not written more than it takes to time it
                                if (!Pass(row.Block, row.Depth, row.Threads, row.Mixed ? 30 : way * 100, row.Random, plan.Seconds, row.Random ? long.MaxValue : 4 * fileBytes,
                                    out var read, out var write, out err)) return Bad(err);
                                if (read.Mbps + write.Mbps > (row.Mixed ? r.Read[at].Mbps + r.Write[at].Mbps : way == 0 ? r.Read[at].Mbps : r.Write[at].Mbps))
                                {
                                    if (way == 0) r.Read[at] = read;
                                    if (way == 1 || row.Mixed) r.Write[at] = write;
                                }
                                measured?.Invoke(r);
                            }
                    }
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal((IntPtr)ovs);
                    if (mem != IntPtr.Zero) Native.VirtualFree(mem, UIntPtr.Zero, Native.MEM_RELEASE);
                    if (port != IntPtr.Zero) N.CloseHandle(port);
                }
            }
        }

        static SpeedResult Failed(SpeedResult r, string err, CancellationToken cancel, Func<string, string> say)
        {
            string Say(string english) => say == null ? english : say(english);
            r.Error = cancel.IsCancellationRequested ? Say("Stopped") : err == null || err == NoAnswer ? Say(NoAnswer) : err;
            return r;
        }

        const string NoAnswer = "The drive did not answer";

        static ulong Next(ulong x)
        {
            x ^= x << 13;
            x ^= x >> 7;
            x ^= x << 17;
            return x;
        }

        /// <summary>The answers of one kind that one thread took: how many, how long they took together, and how many took about how long.</summary>
        internal sealed class Tally
        {
            // 64 steps for every doubling: within 1.6 percent, from under a microsecond to minutes
            const int Steps = 6, Lowest = 1023 << Steps, Count = 28 << Steps;
            readonly int[] _times = new int[Count];
            long _answers, _ticks;
            internal long Bytes { get; private set; }

            internal void Add(long bytes, long ticks)
            {
                Bytes += bytes;
                _answers++;
                _ticks += ticks;
                int at = (int)(BitConverter.DoubleToInt64Bits(ticks * MicrosPerTick) >> 52 - Steps) - Lowest;
                _times[at < 0 ? 0 : at >= Count ? Count - 1 : at]++;
            }

            static readonly double MicrosPerTick = 1e6 / Stopwatch.Frequency;

            internal static SpeedPoint Sum(IEnumerable<Tally> threads, double seconds)
            {
                long bytes = 0, answers = 0, ticks = 0;
                var times = new long[Count];
                foreach (var one in threads)
                {
                    bytes += one.Bytes;
                    answers += one._answers;
                    ticks += one._ticks;
                    for (int i = 0; i < Count; i++) times[i] += one._times[i];
                }
                if (answers == 0) return default;
                long within = 0, wanted = (answers * 99 + 99) / 100;
                int at = 0;
                while (at < Count - 1 && (within += times[at]) < wanted) at++;
                return new SpeedPoint
                {
                    Mbps = bytes / seconds / 1e6, Micros = ticks * MicrosPerTick / answers,
                    Slowest = BitConverter.Int64BitsToDouble((long)(at + 1 + Lowest) << 52 - Steps),
                };
            }
        }

        /// <summary>
        /// One timed pass: so many requests of a block's size kept in flight - each one answered is sent again at the next
        /// place (in order, or anywhere at random) until the time is up or enough bytes are done.  The time runs from the
        /// first request to the last answer.  The requests are all answered before this returns, whatever happens, since
        /// they point into memory freed after.
        /// </summary>
        sealed class Load
        {
            internal int Block, Writes;     // Writes: of 100 requests
            internal bool Random;
            internal long FileBytes, MaxBytes;
            internal CancellationToken Cancel;

            readonly SafeFileHandle _h;
            readonly IntPtr _port;
            readonly byte* _mem;
            readonly NativeOverlapped* _ovs;
            readonly long[] _sent = new long[MostWaiting];
            readonly bool[] _writing = new bool[MostWaiting];
            long _next, _began, _ended, _limit;
            int _pending, _cancelled, _threads;
            volatile bool _stop;
            string _error;

            internal Load(SafeFileHandle h, IntPtr port, byte* mem, NativeOverlapped* ovs)
            {
                (_h, _port) = (h, port);
                _mem = mem;
                _ovs = ovs;
            }

            internal bool Run(int depth, int threads, double seconds, out SpeedPoint read, out SpeedPoint write, out string error)
            {
                (read, write, error) = (default, default, null);
                if (Cancel.IsCancellationRequested) return false;
                _threads = threads;
                _limit = seconds > 1e6 ? long.MaxValue : (long)(seconds * Stopwatch.Frequency);
                var reads = new Tally[threads];
                var writes = new Tally[threads];
                for (int t = 0; t < threads; t++) (reads[t], writes[t]) = (new Tally(), new Tally());
                var others = new List<Thread>();
                Exception failed = null;
                _pending = 1;       // (this thread's own, until its requests are on their way)
                _began = Stopwatch.GetTimestamp();
                for (int t = 1; t < threads; t++)
                {
                    int mine = t;
                    var thread = new Thread(() => Work(mine * depth, depth, reads[mine], writes[mine]), 256 << 10) { IsBackground = true, Name = "Speed test" };
                    Interlocked.Increment(ref _pending);
                    try { thread.Start(); }
                    catch (Exception ex) when (ex is OutOfMemoryException || ex is ThreadStartException)
                    {
                        Interlocked.Decrement(ref _pending);
                        (failed, _stop) = (ex, true);
                        break;
                    }
                    others.Add(thread);
                }
                Work(0, depth, reads[0], writes[0]);
                foreach (var thread in others) thread.Join();
                error = failed?.Message ?? _error;
                if (error != null || Cancel.IsCancellationRequested) return false;
                double took = Math.Max(1, _ended - _began) / (double)Stopwatch.Frequency;
                read = Tally.Sum(reads, took);
                write = Tally.Sum(writes, took);
                if (read.Mbps + write.Mbps > 0) return true;
                error = NoAnswer;
                return false;
            }

            void Work(int first, int count, Tally read, Tally write)
            {
                ulong x = 0x2545F4914F6CDD1DUL ^ (ulong)Stopwatch.GetTimestamp() ^ (ulong)first << 32;
                for (int slot = first; slot < first + count && !_stop; slot++)
                {
                    Interlocked.Increment(ref _pending);
                    if (Send(slot, ref x, Stopwatch.GetTimestamp())) continue;
                    Answered(Stopwatch.GetTimestamp());
                    break;
                }
                Answered(Stopwatch.GetTimestamp());     // (its own)
                while (Volatile.Read(ref _pending) > 0)
                {
                    bool ok = N.GetQueuedCompletionStatus(_port, out uint bytes, out _, out NativeOverlapped* ov, 500);
                    if (ov == null)
                    {
                        // Stop may arrive while waiting for the last requests after time ran out.
                        if (Cancel.IsCancellationRequested && Interlocked.Exchange(ref _cancelled, 1) == 0)
                        {
                            _stop = true;
                            N.CancelIoEx(_h, null);
                        }
                        continue;   // (nothing answered in half a second: a busy or slow drive; or all is done)
                    }
                    long now = Stopwatch.GetTimestamp();
                    int slot = (int)(ov - _ovs);
                    if (!ok || bytes != Block)
                    {
                        _error ??= ok ? NoAnswer : Message(Marshal.GetLastWin32Error());
                        _stop = true;
                        Answered(now);
                        continue;
                    }
                    (_writing[slot] ? write : read).Add(bytes, now - _sent[slot]);
                    if (!_stop && (now - _began >= _limit || read.Bytes + write.Bytes >= MaxBytes || Cancel.IsCancellationRequested)) _stop = true;
                    if (_stop || !Send(slot, ref x, now)) Answered(now);
                }
            }

            /// <summary>One request less is on its way; after the last one no thread waits any longer.</summary>
            void Answered(long now)
            {
                if (Interlocked.Decrement(ref _pending) != 0) return;
                _ended = now;
                for (int i = 1; i < _threads; i++) N.PostQueuedCompletionStatus(_port, 0, UIntPtr.Zero, null);
            }

            /// <summary>Sends request <paramref name="slot"/>, with a buffer of its own, at the next place in the file.</summary>
            bool Send(int slot, ref ulong x, long now)
            {
                long at;
                if (Random) { x = Next(x); at = (long)(x % (ulong)(FileBytes / Block)) * Block; }
                else { at = _next; _next += Block; if (_next >= FileBytes) _next = 0; }     // (in order: one thread only)
                bool write = Writes == 100 || Writes > 0 && (x >> 40) % 100 < (ulong)Writes;
                var ov = _ovs + slot;
                *ov = default;
                ov->OffsetLow = (int)(at & 0xFFFFFFFF);
                ov->OffsetHigh = (int)(at >> 32);
                (_sent[slot], _writing[slot]) = (now, write);
                byte* buf = _mem + (long)slot * Block;     // (what waits at once never passes the 8 MB set aside)
                if (write ? N.WriteFile(_h, buf, (uint)Block, null, ov) : N.ReadFile(_h, buf, (uint)Block, null, ov)) return true;
                int e = Marshal.GetLastWin32Error();
                if (e == 997) return true;      // ERROR_IO_PENDING: on its way
                _error ??= Message(e);
                _stop = true;
                return false;
            }
        }

        static string Message(int win32) => new System.ComponentModel.Win32Exception(win32).Message.TrimEnd('.');

        [System.Security.SuppressUnmanagedCodeSecurity]
        static class N
        {
            public const uint DELETE = 0x00010000, FILE_ATTRIBUTE_NOT_CONTENT_INDEXED = 0x2000;

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern IntPtr CreateIoCompletionPort(SafeFileHandle file, IntPtr existing, UIntPtr key, uint threads);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool GetQueuedCompletionStatus(IntPtr port, out uint bytes, out UIntPtr key, out NativeOverlapped* overlapped, uint ms);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool PostQueuedCompletionStatus(IntPtr port, uint bytes, UIntPtr key, NativeOverlapped* overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool ReadFile(SafeFileHandle file, byte* buffer, uint count, uint* read, NativeOverlapped* overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool WriteFile(SafeFileHandle file, byte* buffer, uint count, uint* written, NativeOverlapped* overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool CancelIoEx(SafeFileHandle file, NativeOverlapped* overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool SetFilePointerEx(SafeFileHandle file, long distance, out long position, uint method);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool SetEndOfFile(SafeFileHandle file);

            [DllImport("kernel32.dll", SetLastError = true)]
            public static extern bool CloseHandle(IntPtr handle);
        }
    }
}
