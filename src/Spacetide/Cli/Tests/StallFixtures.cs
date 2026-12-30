using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide.Cli
{
    /// <summary>
    /// Drives that do not answer, and Stop meanwhile.  No drive is touched for it: a read from a pipe nobody writes to waits
    /// as a read from such a drive does, and a file this program holds with an oplock lets nobody open it until it is let
    /// go.  Both wait inside Windows, where only cancelling the call ends the wait.
    /// </summary>
    static unsafe class StallFixtures
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle file, byte* data, int length, out int read, NativeOverlapped* operation);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle file, uint code, void* input, int inputLength, void* output, int outputLength,
            out int returned, NativeOverlapped* operation);

        [DllImport("kernel32.dll")]
        static extern uint GetCurrentThreadId();

        const uint GenericRead = 0x80000000, Overlapped = 0x40000000;
        const int IoPending = 997, Cancelled = 995;

        /// <summary>A drive as slow as the test wants it: a read of <see cref="Reader"/> comes back with what is given.</summary>
        sealed class Slow : IDisposable
        {
            readonly NamedPipeServerStream _server;
            internal readonly SafeFileHandle Reader;

            internal Slow(bool queued = false)
            {
                string name = "SpaceTide-test-" + Guid.NewGuid().ToString("N");
                _server = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.None);
                Reader = Native.CreateFileW(@"\\.\pipe\" + name, GenericRead, 0, IntPtr.Zero, Native.OPEN_EXISTING, queued ? Overlapped : 0, IntPtr.Zero);
                if (Reader.IsInvalid) throw new IOException("The test's pipe could not be opened.");
                _server.WaitForConnection();
            }

            internal void Give(byte data) => _server.WriteByte(data);
            public void Dispose() { Reader.Dispose(); _server.Dispose(); }
        }

        /// <summary>Waits as for a drive that does not answer. Returns how Windows ended it.</summary>
        internal static int Silent()
        {
            using var slow = new Slow();
            byte data;
            return ReadFile(slow.Reader, &data, 1, out _, null) ? 0 : Marshal.GetLastWin32Error();
        }

        /// <summary>Waits as for a disk whose driver ignores that the call was cancelled, until the test lets it go.</summary>
        internal static void Deaf(ManualResetEventSlim let)
        {
            using var slow = new Slow();
            byte data;
            while (!let.IsSet) ReadFile(slow.Reader, &data, 1, out _, null);
        }

        /// <summary>A file that lets nobody open it until this is disposed: who tries waits.</summary>
        internal sealed class Unanswering : IDisposable
        {
            readonly SafeFileHandle _file;
            readonly ManualResetEvent _broken = new ManualResetEvent(false);
            readonly NativeOverlapped* _request;
            internal readonly bool Held;

            internal Unanswering(string path)
            {
                const uint FSCTL_REQUEST_BATCH_OPLOCK = 0x00090008;
                _file = Native.CreateFileW(path, GenericRead, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Overlapped, IntPtr.Zero);
                _request = (NativeOverlapped*)Marshal.AllocHGlobal(sizeof(NativeOverlapped));
                *_request = default;
                _request->EventHandle = _broken.SafeWaitHandle.DangerousGetHandle();
                Held = !_file.IsInvalid && !DeviceIoControl(_file, FSCTL_REQUEST_BATCH_OPLOCK, null, 0, null, 0, out _, _request) &&
                    Marshal.GetLastWin32Error() == IoPending;
            }

            /// <summary>Whether somebody waits for it.</summary>
            internal bool Asked(int milliseconds) => _broken.WaitOne(milliseconds);

            public void Dispose()
            {
                if (_file.IsClosed) return;
                _file.Dispose();
                if (Held) _broken.WaitOne();
                Marshal.FreeHGlobal((IntPtr)_request);
                _broken.Dispose();
            }
        }

        internal static void Run(string root, Action<bool, string> check)
        {
            Directory.CreateDirectory(root);
            Calls(check);
            Ahead(check);
            var drive = VolumeInfo.ForPath(root);
            if (drive.Kind != DriveKind.Fixed || !drive.IsNtfs) return;
            try
            {
                Copies(Path.Combine(root, "copy"), check);
                Plans(Path.Combine(root, "plan"), check);
                Moves(Path.Combine(root, "move"), check);
                Anytime(Path.Combine(root, "anytime"), check);
                Paused(Path.Combine(root, "pause"), check);
                Folders(Path.Combine(root, "folders"), check);
                Undo(Path.Combine(root, "undo"), check);
            }
            finally
            {
                CopyPlan.OtherDriveForTests = false;
                CopyRun.AfterWriteForTests = null;
                CopyRun.FolderDatesForTests = null;
                CopyRun.GraceForTests = StuckCalls.First;
            }
        }

        // The longest a stop may take: two seconds for the call that does not come back, half a second for each after it.
        internal const int Soon = 4500;

        static void Calls(Action<bool, string> check)
        {
            using (var stop = new CancellationTokenSource())
            {
                int read = -1;
                bool before = false;
                var clock = new Stopwatch();
                var work = Task.Factory.StartNew(() =>
                {
                    using var calls = new StuckCalls(stop.Token);
                    using (calls.Enter())
                    {
                        before = calls.Enter() == null && !calls.NoAnswer;
                        read = Silent();
                    }
                    return calls.NoAnswer;
                }, TaskCreationOptions.LongRunning);
                bool waited = !work.Wait(700);
                clock.Start();
                stop.Cancel();
                bool ended = work.Wait(Soon);
                check(waited && before && ended && read == Cancelled && work.Result && clock.ElapsedMilliseconds >= StuckCalls.First - 200,
                    $"Stop: a call that does not come back is cancelled once it had two seconds ({clock.ElapsedMilliseconds} ms), and nothing is before the stop");
            }

            // one that asks the drive again at once (Windows then holds up who cancelled the call before, until this one ends)
            using (var stop = new CancellationTokenSource())
            {
                using var slow = new Slow();
                int cancelled = 0;
                var work = Task.Factory.StartNew(() =>
                {
                    using var calls = new StuckCalls(stop.Token);
                    using (calls.Enter())
                    {
                        byte data;
                        for (int i = 0; i < 4; i++)
                            if (!ReadFile(slow.Reader, &data, 1, out _, null) && Marshal.GetLastWin32Error() == Cancelled) cancelled++;
                        return calls.NoAnswer;
                    }
                }, TaskCreationOptions.LongRunning);
                bool waited = !work.Wait(200);
                var clock = Stopwatch.StartNew();
                stop.Cancel();
                check(waited && work.Wait(Soon) && work.Result && cancelled == 4, $"Stop: four calls in a row that do not come back are cancelled each ({clock.ElapsedMilliseconds} ms)");
            }

            // a driver that holds up even who cancels the call: the other threads end all the same, and Apart leaves this one
            using (var stop = new CancellationTokenSource())
            using (var other = new CancellationTokenSource())
            {
                using var let = new ManualResetEventSlim();
                var held = new System.Collections.Concurrent.ConcurrentDictionary<uint, bool>();
                StuckCalls.CutForTests = id => { if (held.ContainsKey(id)) let.Wait(); };
                int Held() { held[GetCurrentThreadId()] = true; return Silent(); }
                Task<T> Start<T>(Func<T> work) => Task.Factory.StartNew(work, TaskCreationOptions.LongRunning);

                using var calls = new StuckCalls(stop.Token);
                int alone = 0;
                var first = Start(() => { using (calls.Enter()) return Held(); });
                SpinWait.SpinUntil(() => held.Count == 1, 5000);    // (so it is the first to be cancelled)
                var second = Start(() => { using (calls.Enter()) return Silent(); });
                var apart = Start(() => { try { return StuckCalls.Apart(other.Token, () => alone = Held()); } catch (OperationCanceledException) { return -1; } });
                bool waited = !second.Wait(400) && held.Count == 2;
                var clock = Stopwatch.StartNew();
                stop.Cancel();
                other.Cancel();
                bool ended = second.Wait(Soon) && second.Result == Cancelled && !first.IsCompleted;
                bool left = apart.Wait(Soon) && apart.Result == -1 && alone == 0;
                long ms = clock.ElapsedMilliseconds;
                let.Set();
                check(waited && ended && first.Wait(Soon) && first.Result == Cancelled && calls.NoAnswer,
                    "Stop: a drive that holds up even who cancels a call holds up that one alone");
                check(left && ms < Soon && SpinWait.SpinUntil(() => alone == Cancelled, Soon), $"Stop: work on such a drive is left behind ({ms} ms), and ends once it lets go");
                StuckCalls.CutForTests = null;
            }

            // a thread that goes on calling, and one that is given its time
            using (var stop = new CancellationTokenSource())
            {
                using var slow = new Slow();
                int failed = 0, reads = 0;
                bool cut = false;
                var working = Task.Factory.StartNew(() =>
                {
                    using var calls = new StuckCalls(stop.Token);
                    using var entry = calls.Enter();
                    byte data;
                    while (ReadFile(slow.Reader, &data, 1, out int n, null) ? n == 1 && data != 9 : ++failed == 0) reads++;
                    cut = calls.NoAnswer;
                }, TaskCreationOptions.LongRunning);
                stop.Cancel();
                for (int i = 0; i < 16; i++) { Thread.Sleep(200); slow.Give(1); }
                slow.Give(9);
                working.Wait();
                check(failed == 0 && reads == 16 && !cut, "Stop: a thread whose calls come back is not disturbed, however long it goes on after the stop");
            }
            using (var stop = new CancellationTokenSource())
            {
                using var slow = new Slow();
                bool came = false;
                var patient = Task.Factory.StartNew(() =>
                {
                    using var calls = new StuckCalls(stop.Token);
                    using var entry = calls.Enter();
                    StuckCalls.Patient(true);
                    byte data;
                    came = ReadFile(slow.Reader, &data, 1, out int n, null) && n == 1;
                    StuckCalls.Patient(false);
                    return calls.NoAnswer;
                }, TaskCreationOptions.LongRunning);
                stop.Cancel();
                bool waits = !patient.Wait(StuckCalls.First + 900);
                slow.Give(1);
                check(waits && !patient.Result && came, "Stop: what has to be finished after a stop is given its time");
            }

            // a task in a task, whose stop is the other's too: it knows of a call the other one cancelled
            {
                int knew = 0;
                for (int i = 0; i < 4; i++)
                {
                    using var stop = new CancellationTokenSource();
                    var work = Task.Factory.StartNew(() => StuckCalls.Guard(stop.Token, _ =>
                    {
                        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                        return StuckCalls.Guard(linked.Token, calls => Silent() == Cancelled && calls.NoAnswer);
                    }), TaskCreationOptions.LongRunning);
                    work.Wait(100);
                    stop.Cancel();
                    if (work.Wait(Soon) && work.Result) knew++;
                }
                check(knew == 4, $"Stop: a call cancelled for the task around this one is known here too ({knew} of 4)");
            }

            // a read that was queued
            using (var stop = new CancellationTokenSource())
            {
                using var slow = new Slow(queued: true);
                bool ok = true, noAnswer = false;
                int error = 0;
                var queued = Task.Factory.StartNew(() =>
                {
                    using var calls = new StuckCalls(stop.Token);
                    using var done = new ManualResetEvent(false);
                    byte data;
                    NativeOverlapped read = default;
                    read.EventHandle = done.SafeWaitHandle.DangerousGetHandle();
                    if (ReadFile(slow.Reader, &data, 1, out _, &read) || Marshal.GetLastWin32Error() != IoPending) return;
                    ok = calls.Read(slow.Reader.DangerousGetHandle(), &read, out _);
                    error = Marshal.GetLastWin32Error();
                    noAnswer = calls.NoAnswer;
                }, TaskCreationOptions.LongRunning);
                bool waited = !queued.Wait(300);
                stop.Cancel();
                check(waited && queued.Wait(Soon) && !ok && error == Cancelled && noAnswer, "Stop: a queued read that does not come is taken back");
            }
        }

        // The threads that read ahead of the one that writes, or write a file together.
        static void Ahead(Action<bool, string> check)
        {
#if NATIVE_PASTE
            foreach (bool queued in new[] { false, true })
#else
            const bool queued = true;     // (here the first kind is a thread as any other)
#endif
            {
                using var slow = new Slow(queued);
                using var stop = new CancellationTokenSource();
                bool noAnswer = false;
                int error = 0;
#if NATIVE_PASTE
                var work = Task.Factory.StartNew(() => error = CopyRun.StallForTests(slow.Reader.DangerousGetHandle(), queued, stop.Token, out noAnswer),
#else
                var work = Task.Factory.StartNew(() => error = CopyRun.StallForTests(slow.Reader.DangerousGetHandle(), stop.Token, out noAnswer),
#endif
                    TaskCreationOptions.LongRunning);
                bool waited = !work.Wait(400);
                var clock = Stopwatch.StartNew();
                stop.Cancel();
                check(waited && work.Wait(Soon) && error == Cancelled && noAnswer,
                    $"Stop: the {(queued ? "threads that write one file" : "thread that reads ahead")} ends when the drive does not answer ({clock.ElapsedMilliseconds} ms)");
            }
        }

        static byte[] Data(int seed, int size)
        {
            var data = new byte[size];
            new Random(seed).NextBytes(data);
            return data;
        }

        static string[] Files(string folder, int count, Func<int, int> size)
        {
            Directory.CreateDirectory(folder);
            var files = Enumerable.Range(0, count).Select(i => Path.Combine(folder, "file " + i.ToString("000"))).ToArray();
            for (int i = 0; i < count; i++) File.WriteAllBytes(files[i], Data(i, size(i)));
            return files;
        }

        static bool Whole(string path, int seed, int size) => File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(Data(seed, size));

        /// <summary>Where a stopped move left its files: moved, where they were, whole in both places, or anything else.</summary>
        static (int Moved, int Stayed, int Both, int Lost) Where(string[] files, string into, Func<int, int> size)
        {
            int moved = 0, stayed = 0, both = 0, lost = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string at = Path.Combine(into, Path.GetFileName(files[i]));
                bool here = Whole(files[i], i, size(i)), there = Whole(at, i, size(i));
                if (here && there) both++; else if (there) moved++; else if (here) stayed++; else lost++;
                // (part of a copy under the file's name is none of these)
                if (here && !there && File.Exists(at) && File.ReadAllText(at) != "older") lost++;
            }
            return (moved, stayed, both, lost);
        }

        /// <summary>Stops a transfer once it waits, and says how long it took to end; -1: it did not.</summary>
        static long Stopped(Func<CancellationToken, CopyResult> transfer, Func<int, bool> waits, out CopyResult result, Action release)
        {
            using var stop = new CancellationTokenSource();
            var work = Task.Factory.StartNew(() => transfer(stop.Token), TaskCreationOptions.LongRunning);
            bool asked = waits(10_000);
            Thread.Sleep(100);
            var clock = Stopwatch.StartNew();
            stop.Cancel();
            bool ended = false;
            try { ended = work.Wait(20_000); } catch (AggregateException) { }
            long took = clock.ElapsedMilliseconds;
            release();
            try { result = work.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { result = null; }
            return asked && ended ? took : -1;
        }

        static void Copies(string root, Action<bool, string> check)
        {
            const int count = 60;
            int Size(int i) => 1000 + 97 * i;
            var files = Files(Path.Combine(root, "in"), count, Size);

            // one of many files does not open
            string target = Path.Combine(root, "out");
            using (var held = new Unanswering(files[20]))
            {
                if (!held.Held) { check(false, "the test's own file could not be held"); return; }
                var plan = CopyPlan.Make(files, target, CopyClash.Skip, 4, default);
                long took = Stopped(token => CopyRun.Run(plan, new CopyOptions(), token), held.Asked, out var result, held.Dispose);
                int whole = Enumerable.Range(0, count).Count(i => Whole(Path.Combine(target, Path.GetFileName(files[i])), i, Size(i)));
                check(took >= 0 && took < Soon && result?.Stopped == true && result.NoAnswer && result.Failed == 0 && result.ErrorCount == 0 &&
                    whole == result.Files && Directory.GetFiles(target).Length == whole && !File.Exists(Path.Combine(target, Path.GetFileName(files[20]))) &&
                    UI.CopyStatus.Notes(result).Contains("The drive or server did not answer."),
                    $"Stop: a copy whose drive does not answer ends ({took} ms), and says of nothing that it was copied or failed that was not ({result?.Files} copied)");
            }

            // a long file, stopped while its data is written: by one thread, and as the paste helper does it
            foreach (int size in new[] { 8192, 9 << 20, (int)CopyRun.LargeFrom + 4096 })
            {
                string folder = Path.Combine(root, "long " + size), into = Path.Combine(folder, "out");
                var one = Files(Path.Combine(folder, "in"), 1, _ => size);
                using var waiting = new ManualResetEventSlim();
                int first = 0;
                CopyRun.AfterWriteForTests = (_, at, length) =>
                {
                    if (Interlocked.Exchange(ref first, 1) != 0) return;
                    waiting.Set();
                    Silent();
                };
                foreach (bool verify in new[] { false, true })
                {
                    first = 0;
                    waiting.Reset();
                    var plan = CopyPlan.Make(one, into, CopyClash.Skip, 4, default);
                    long took = Stopped(token => CopyRun.Run(plan, new CopyOptions { Verify = verify }, token), waiting.Wait, out var result, () => { });
                    check(took >= 0 && took < Soon && result?.Stopped == true && result.NoAnswer && result.Files == 0 && result.Failed == 0 &&
                        Directory.GetFiles(into).Length == 0 && Whole(one[0], 0, size),
                        $"Stop: a stalled write leaves the intact original and no copy ({size:N0} bytes, checked: {verify}, {took} ms)");
                }
                CopyRun.AfterWriteForTests = null;
            }
        }

        static void Plans(string root, Action<bool, string> check)
        {
            for (int i = 0; i < 20; i++) Files(Path.Combine(root, "in", "folder " + i), 2, _ => 10);
            using (var stop = new CancellationTokenSource())
            using (var waiting = new ManualResetEventSlim())
            {
                var work = Task.Factory.StartNew(() => CopyPlan.Make(new[] { Path.Combine(root, "in") }, Path.Combine(root, "out"), CopyClash.Skip, 4, stop.Token,
                    (_, _) => { if (!waiting.IsSet) { waiting.Set(); Silent(); } }), TaskCreationOptions.LongRunning);
                bool asked = waiting.Wait(10_000);
                var clock = Stopwatch.StartNew();
                stop.Cancel();
                bool ended = false, cancelled = false;
                try { ended = work.Wait(20_000); }
                catch (AggregateException ex) { ended = true; cancelled = ex.InnerException is OperationCanceledException; }
                check(asked && ended && cancelled && clock.ElapsedMilliseconds < Soon, $"Stop: listing on a drive that does not answer ends ({clock.ElapsedMilliseconds} ms)");
            }
            bool failed = false;
            using (var stop = new CancellationTokenSource())
            {
                stop.CancelAfter(100);
                try { StuckCalls.Guard<int>(stop.Token, _ => throw new IOException("in the way")); }
                catch (IOException) { failed = true; }
            }
            check(failed, "a failure that comes from no cancelled call stays what it is");
        }

        static void Moves(string root, Action<bool, string> check)
        {
            CopyPlan.OtherDriveForTests = true;
            const int count = 90;
            int Size(int i) => i % 9 == 0 ? 0 : 3000 + 531 * i;

            // Stopped as the first original would go, at three moments of it: with time for all of them, with none, and with some.
            foreach (int grace in new[] { StuckCalls.First, 0, 1 })
            {
                string folder = Path.Combine(root, "grace " + grace), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), count, Size);
                File.SetAttributes(files[5], FileAttributes.ReadOnly);
                CopyFixtures.SetStream(files[6], "note", "beside it");
                Directory.CreateDirectory(into);
                // (one replaces an older file, which is gone then: its copy is never taken away again)
                string replaced = Path.Combine(into, Path.GetFileName(files[7]));
                File.WriteAllText(replaced, "older");
                CopyRun.GraceForTests = grace;
                using var stop = new CancellationTokenSource();
                var plan = CopyPlan.Make(files, into, CopyClash.Replace, 4, default, move: true);
                var progress = new CopyProgress();
                var result = CopyRun.Run(plan, new CopyOptions { Move = true, BeforeRemoval = stop.Cancel }, stop.Token, progress);
                int moved = 0, stayed = 0, both = 0, lost = 0;
                for (int i = 0; i < count; i++)
                {
                    string at = Path.Combine(into, Path.GetFileName(files[i]));
                    bool here = Whole(files[i], i, Size(i)), there = Whole(at, i, Size(i));
                    if (here && there) both++; else if (there) moved++; else if (here) stayed++; else lost++;
                    if (here && !there && File.Exists(at)) lost++;
                }
                bool kept = both == 0 || both == 1 && Whole(replaced, 7, Size(7)) && result.Errors.Any(error => error.Contains("before it could be compared again"));
                var notes = UI.CopyStatus.Notes(result);
                check(result.Stopped && lost == 0 && kept && moved == result.Removed && both == result.Kept && both == result.KeptByStop &&
                    result.Files == moved + both && result.Failed == 0 && progress.Files() == moved + both && progress.Removed() == moved + both &&
                    (grace != StuckCalls.First || moved == count) && (grace != 0 || moved == 0 && stayed == count - 1) && !result.NoAnswer &&
                    !notes.Any(note => note.Contains("a program has")),
                    $"Stop while the originals of a move are compared: each file is whole in one place ({moved} moved, {stayed} back where they were, {both} replaced a file and kept, {lost} lost, {grace} ms)");
                File.SetAttributes(File.Exists(files[5]) ? files[5] : Path.Combine(into, Path.GetFileName(files[5])), FileAttributes.Normal);
                if (grace == 0)
                    check(CopyFixtures.ReadStream(files[6], "note") == "beside it", "what is stored beside a file is there when its move is taken back");
            }
            CopyRun.GraceForTests = StuckCalls.First;

            // An original that changed since is no reason to remove its copy.
            {
                string folder = Path.Combine(root, "changed"), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), 4, _ => 5000);
                string copy = Path.Combine(into, Path.GetFileName(files[0])), swapped = Path.Combine(into, Path.GetFileName(files[1]));
                CopyRun.GraceForTests = 0;
                using var stop = new CancellationTokenSource();
                var plan = CopyPlan.Make(files, into, CopyClash.Skip, 4, default, move: true);
                var result = CopyRun.Run(plan, new CopyOptions { Move = true, BeforeRemoval = () =>
                {
                    File.WriteAllText(files[0], "written meanwhile");
                    var time = File.GetLastWriteTimeUtc(swapped);
                    File.Delete(swapped);
                    File.WriteAllBytes(swapped, new byte[5000]);
                    File.SetLastWriteTimeUtc(swapped, time);
                    stop.Cancel();
                } }, stop.Token);
                check(result.Stopped && result.KeptByStop == 2 && Whole(copy, 0, 5000) && File.ReadAllText(files[0]) == "written meanwhile" &&
                    File.ReadAllBytes(swapped).All(b => b == 0) && Whole(files[1], 1, 5000) && Whole(files[2], 2, 5000) && !File.Exists(Path.Combine(into, Path.GetFileName(files[2]))),
                    "Stop: a copy whose original changed, or that is another file by now, is never taken away");
                CopyRun.GraceForTests = StuckCalls.First;
            }

            // One write takes longer than a stop waits, and the drives answer again: what was copied before it still ends in one place.
            // On a stick, the long files stay open from their copy on, and are moved. The rest of them would have to be read again.
            foreach (var (replace, verify, stick) in new[] { (false, false, false), (false, true, false), (true, false, false), (true, true, false), (false, true, true) })
            {
                string folder = Path.Combine(root, "slow " + replace + verify + stick), into = Path.Combine(folder, "out");
                int Long(int i) => stick && i % 5 == 0 ? (1 << 20) + 4096 : Size(i);
                var files = Files(Path.Combine(folder, "in"), 60, Long);
                string replaced = Path.Combine(into, Path.GetFileName(files[59]));
                if (replace)
                {
                    // (with a file to replace, none of the pairs waits for a flush of its own)
                    Directory.CreateDirectory(into);
                    File.WriteAllText(replaced, "older");
                }
                using var waiting = new ManualResetEventSlim();
                int written = 0;
                CopyRun.AfterWriteForTests = (_, _, _) => { if (Interlocked.Increment(ref written) == 45) { waiting.Set(); Silent(); } };
                var plan = CopyPlan.Make(files, into, replace ? CopyClash.Replace : CopyClash.Skip, 4, default, move: true);
                long took = Stopped(token => CopyRun.Run(plan, new CopyOptions { Move = true, Verify = verify, Removable = stick }, token), waiting.Wait, out var result, () => { });
                CopyRun.AfterWriteForTests = null;
                var (moved, stayed, both, lost) = Where(files, into, Long);
                check(took >= 0 && took < Soon && result?.Stopped == true && lost == 0 && (both == 0 || replace && both == 1 && Whole(replaced, 59, Long(59))) &&
                    moved == result.Removed && both == result.KeptByStop && both == result.Kept && result.Files == moved + both && result.Failed == 0 &&
                    (!stick || moved > 0) && !result.NoAnswer,
                    $"Stop: a move with one write that took too long leaves each file in one place ({took} ms, {moved} moved, {stayed} where they were, {both} replaced a file and kept, {lost} lost)");
            }

            // The full check of what may be moved never ends: no original goes, and that is no refusal.
            {
                string folder = Path.Combine(root, "unchecked"), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), 40, Size);
                using var waiting = new ManualResetEventSlim();
                var plan = CopyPlan.Make(files, into, CopyClash.Skip, 4, default, move: true);
                plan.DeferredSafety = new List<(string, bool)> { (files[0], false) };
                long took = Stopped(token => CopyRun.Run(plan, new CopyOptions { Move = true, CheckingSafety = () => { waiting.Set(); Silent(); } }, token),
                    waiting.Wait, out var result, () => { });
                var (moved, stayed, both, lost) = Where(files, into, Size);
                check(took >= 0 && took < Soon && result?.Stopped == true && stayed == files.Length && result.Files == 0 && result.Failed == 0 && result.Kept == 0 && result.ErrorCount == 0,
                    $"Stop: no original goes when the check of what may be moved did not end ({took} ms, {moved} moved, {both} in both, {lost} lost)");
            }

            // The drive never says that the copies are safely on it: they go again, and no original does.
            {
                string folder = Path.Combine(root, "unconfirmed"), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), 40, Size);
                using var waiting = new ManualResetEventSlim();
                var plan = CopyPlan.Make(files, into, CopyClash.Skip, 4, default, move: true);
                long took = Stopped(token => CopyRun.Run(plan, new CopyOptions { Move = true, Confirming = () => { waiting.Set(); return Silent() == 0 ? null : "cancelled"; } }, token),
                    waiting.Wait, out var result, () => { });
                var (moved, stayed, both, lost) = Where(files, into, Size);
                check(took >= StuckCalls.Last - 200 && took < StuckCalls.Last + 1500 && result?.Stopped == true && stayed == files.Length && result.Files == 0 && result.Removed == 0 &&
                    result.Kept == 0 && result.Failed == 0 && result.ErrorCount == 0 && !Directory.EnumerateFileSystemEntries(into).Any(),
                    $"Stop: a drive that never confirms the copies of a move holds it up {took} ms, and every file is where it was ({moved} moved, {both} in both, {lost} lost)");
            }

            // An original that does not answer any more, and a dozen of them.
            foreach (var (silent, serial) in new[] { (1, false), (12, false), (12, true) })
            {
                string folder = Path.Combine(root, "silent " + silent + (serial ? " serial" : "")), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), 40, _ => 5000);
                // (with a file to replace, none of them stays open from its copy on)
                Directory.CreateDirectory(into);
                File.WriteAllText(Path.Combine(into, Path.GetFileName(files[39])), "older");
                Unanswering[] held = null;
                using var ready = new ManualResetEventSlim();
                var plan = CopyPlan.Make(files, into, CopyClash.Replace, 4, default, move: true);
                long took = Stopped(token => CopyRun.Run(plan, new CopyOptions { Move = true, Threads = serial ? 1 : 0, BeforeRemoval = () =>
                {
                    held = Enumerable.Range(0, silent).Select(i => new Unanswering(files[(serial ? 0 : 11) + 2 * i])).ToArray();
                    ready.Set();
                } }, token), ms => ready.Wait(ms) && held[0].Asked(ms), out var result, () => { foreach (var one in held) one.Dispose(); });
                var (moved, stayed, both, lost) = Where(files, into, _ => 5000);
                check(held.All(one => one.Held) && took >= 0 && took < Soon && result?.Stopped == true && result.NoAnswer && lost == 0 && moved == result.Removed &&
                    both == result.Kept && both == result.KeptByStop && (both == silent || both == silent + 1 && Whole(Path.Combine(into, Path.GetFileName(files[39])), 39, 5000)) &&
                    result.Failed == 0 && moved + stayed + both == files.Length,
                    $"Stop: a move whose drive does not answer as the originals go ends ({took} ms, serial: {serial}), and says what it left in both places ({moved} moved, {stayed} where they were, {both} in both)");
            }

            // stopped at a question about a file that is there: what was copied by then is moved
            {
                string folder = Path.Combine(root, "asked"), into = Path.Combine(folder, "out");
                var files = Files(Path.Combine(folder, "in"), 12, _ => 5000);
                Directory.CreateDirectory(into);
                File.WriteAllText(Path.Combine(into, Path.GetFileName(files[3])), "there");
                var plan = CopyPlan.Make(files, into, CopyClash.Review, 4, default, move: true);
                var result = CopyRun.Run(plan, new CopyOptions { Move = true, Review = (_, _) => { Thread.Sleep(300); return ConflictChoice.Cancel; } }, default);
                int moved = 0, stayed = 0, other = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    bool here = Whole(files[i], i, 5000), there = Whole(Path.Combine(into, Path.GetFileName(files[i])), i, 5000);
                    if (here == there) other++; else if (there) moved++; else stayed++;
                }
                check(result.Stopped && other == 0 && moved == result.Removed && moved > 0 && result.Kept == 0 &&
                    File.ReadAllText(Path.Combine(into, Path.GetFileName(files[3]))) == "there",
                    $"a move stopped at a question leaves each file in one place ({moved} moved, {stayed} where they were)");
            }
            CopyPlan.OtherDriveForTests = false;
        }

        // Stop at any moment of a move of folders to another drive, some of them with a call that hangs then.
        static void Anytime(string root, Action<bool, string> check)
        {
            CopyPlan.OtherDriveForTests = true;
            const int folders = 6, each = 14, rounds = 12;
            int Size(int i) => i % 17 == 0 ? 0 : i % 13 == 0 ? (1 << 20) + 700 * i : 900 + 811 * i;
            var random = new Random(3);
            int all = 0, some = 0, none = 0;
            long longest = 0;
            string wrong = "";
            for (int round = 0; round < rounds; round++)
            {
                string folder = Path.Combine(root, "round " + round), from = Path.Combine(folder, "in"), into = Path.Combine(folder, "out");
                var files = new string[folders * each];
                for (int i = 0; i < files.Length; i++)
                {
                    files[i] = Path.Combine(from, "folder " + i / each, i % 3 == 0 ? "below" : "", "file " + i.ToString("000"));
                    Directory.CreateDirectory(Path.GetDirectoryName(files[i]));
                    File.WriteAllBytes(files[i], Data(i, Size(i)));
                }
                bool verify = random.Next(2) == 0, stick = random.Next(3) == 0, hang = random.Next(4) == 0, late = random.Next(3) == 0;
                int at = random.Next(1, files.Length), wait = random.Next(0, 12), blocks = 0;
                using var stop = new CancellationTokenSource();
                var clock = new Stopwatch();
                void Now() { clock.Start(); stop.Cancel(); }
                CopyRun.AfterWriteForTests = (_, _, _) =>
                {
                    if (late || Interlocked.Increment(ref blocks) != at) return;
                    Now();
                    if (hang) Silent();
                };
                var plan = CopyPlan.Make(new[] { from }, into, CopyClash.Skip, 4, default, move: true);
                CopyResult result = null;
                string error = null;
                try
                {
                    result = CopyRun.Run(plan, new CopyOptions { Move = true, Verify = verify, Removable = stick,
                        BeforeRemoval = () => { if (late) Task.Run(() => { Thread.Sleep(wait); Now(); }); } }, stop.Token);
                }
                catch (OperationCanceledException) { error = "cancelled"; }
                clock.Stop();
                CopyRun.AfterWriteForTests = null;
                longest = Math.Max(longest, clock.ElapsedMilliseconds);
                int moved = 0, stayed = 0, other = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    string there = into + "\\in" + files[i].Substring(from.Length);
                    bool isHere = Whole(files[i], i, Size(i)), isThere = Whole(there, i, Size(i));
                    if (isHere == isThere || isHere && File.Exists(there)) other++; else if (isThere) moved++; else stayed++;
                }
                int extra = Directory.Exists(into) ? Directory.GetFiles(into, "*", SearchOption.AllDirectories).Length - moved : 0;
                if (other != 0 || extra != 0 || error != null || result.Removed != moved || result.Files != moved || result.Failed + result.Kept + result.ErrorCount != 0 ||
                    clock.ElapsedMilliseconds >= Soon)
                    wrong += $" round {round} (checked {verify}, stick {stick}, hangs {hang}, {(late ? "after " + wait + " ms of the end" : "at block " + at)}): {moved} moved, {stayed} not, {other} neither or both, {extra} more files, " +
                        $"said {result?.Removed}/{result?.Files}/{result?.Failed}/{result?.Kept}/{result?.ErrorCount}, {clock.ElapsedMilliseconds} ms{error};";
                if (stayed == 0) all++; else if (moved == 0) none++; else some++;
            }
            CopyPlan.OtherDriveForTests = false;
            check(wrong == "", $"Stop at any moment of a move leaves each file whole in one place ({rounds} times: {all} moved all, {some} some, {none} none; at most {longest} ms){wrong}");
        }

        static void Paused(string root, Action<bool, string> check)
        {
            CopyPlan.OtherDriveForTests = true;
            string into = Path.Combine(root, "out");
            var files = Files(Path.Combine(root, "in"), 40, _ => 5000);
            var pause = new WorkPause();
            var progress = new CopyProgress();
            using var paused = new ManualResetEventSlim();
            var plan = CopyPlan.Make(files, into, CopyClash.Skip, 4, default, move: true);
            var work = Task.Factory.StartNew(() => CopyRun.Run(plan, new CopyOptions { Move = true, Pause = pause,
                BeforeRemoval = () => { pause.Set(true); paused.Set(); } }, default, progress), TaskCreationOptions.LongRunning);
            bool held = paused.Wait(10_000) && !work.Wait(400) && files.All(File.Exists);
            pause.Set(false);
            check(work.Wait(10_000) && held && work.Result.Removed == files.Length && !files.Any(File.Exists),
                "Pause holds a move while its originals are compared and removed too");
            CopyPlan.OtherDriveForTests = false;
        }

        static void Folders(string root, Action<bool, string> check)
        {
            const int count = 40;
            var then = new DateTime(2020, 5, 17, 12, 0, 0, DateTimeKind.Utc);
            string from = Path.Combine(root, "in");
            for (int i = 0; i < count; i++)
            {
                string folder = Directory.CreateDirectory(Path.Combine(from, "folder " + i.ToString("00"))).FullName;
                File.WriteAllText(Path.Combine(folder, "file"), "data");
                Directory.SetLastWriteTimeUtc(folder, then);
            }
            const int Denied = unchecked((int)0xC0000022), Gone = unchecked((int)0xC000009D), NoServer = unchecked((int)0xC00000BE);
            foreach (int status in new[] { Denied, Gone, NoServer })
            {
                int asked = 0;
                CopyRun.FolderDatesForTests = _ => Interlocked.Increment(ref asked) == 3 || status != Denied && Volatile.Read(ref asked) >= 3 ? status : (int?)null;
                string into = Path.Combine(root, "out " + (uint)status);
                var result = CopyRun.Run(CopyPlan.Make(new[] { from }, into, CopyClash.Skip, 4, default), new CopyOptions(), default);
                CopyRun.FolderDatesForTests = null;
                int dated = Directory.GetDirectories(Path.Combine(into, "in")).Count(folder => Directory.GetLastWriteTimeUtc(folder) == then);
                check(result.FoldersMade == count + 1 && (status == Denied ? asked == count + 1 && dated >= count - 1 : asked <= 2 + 8 && dated < count),
                    $"the folders' dates: one that refuses costs no other its date, and a drive or server that is gone is not asked for each ({asked} asked, {dated} dated)");
            }
        }

        static void Undo(string root, Action<bool, string> check)
        {
            const string Said = "This move cannot be undone: its undo record could not be saved.";
            string previous = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            try
            {
                CopyResult Move(string name, bool record = true)
                {
                    string into = Path.Combine(root, "out " + name);
                    var file = Files(Path.Combine(root, "in " + name), 1, _ => 100);
                    return CopyRun.Run(CopyPlan.Make(file, into, CopyClash.Skip, 4, default, move: true), new CopyOptions { Move = true, RecordUndo = record }, default);
                }
                Directory.CreateDirectory(root);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(root, "data"));
                var good = Move("good");
                // (a file where the records' folder would be)
                string blocked = Path.Combine(root, "blocked");
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", blocked);
                Directory.CreateDirectory(Path.GetDirectoryName(Core.Organize.OrganizeRun.LogFolder));
                File.WriteAllText(Core.Organize.OrganizeRun.LogFolder, "");
                var failed = Move("failed");
                var unasked = Move("unasked", record: false);
                check(good.UndoKey != null && !good.UndoNotSaved && failed.Moved == 1 && failed.Failed == 0 && failed.UndoKey == null && failed.UndoNotSaved &&
                    !unasked.UndoNotSaved && UI.CopyStatus.Notes(failed).Contains(Said) && !UI.CopyStatus.Notes(good).Contains(Said) && UI.CopyStatus.Clean(failed),
                    "a move whose undo record could not be written says so, and is a finished move all the same");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous); }
        }
    }
}
