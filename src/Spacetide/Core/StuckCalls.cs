using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// Stop, for threads that wait inside a call to a drive or server that no longer answers.  A thread sees a stop
    /// only between two calls, and Windows can take minutes to give one up.  Once the task is stopped, a thread of it
    /// that has not run at all for two seconds has its call cancelled, and so on until it has left.  One that still runs
    /// between its calls is on a drive that answers, and is left to finish what follows a stop, such as removing an
    /// unfinished copy.  Before the stop nothing of this runs.  (A disk's driver may ignore the request, or hold up who asks.)
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed unsafe class StuckCalls : IDisposable
    {
        // The first call gets its two seconds. A drive that let one pass without an answer gets less for the next.
        internal const int First = 2000;
        const int Again = 500, Every = 100;
        internal const int Last = 5000;     // what has to be finished (Patient) gets this long after the stop
        int _first = First;                 // halved each time the task asks again

        /// <summary>A thread at work, from <see cref="Enter"/> to Dispose, which comes on that thread.</summary>
        internal sealed class Entry : IDisposable
        {
            internal StuckCalls Of;
            internal uint Id;
            internal IntPtr Thread;
            internal ulong Cycles;
            internal Entry Before;
            internal int Since;
            internal int Asking, Asked;     // how many cancel a call of it right now, and since when the last one does
            internal bool Seen, Due, Cut, Went;     // (it went on since then)

            public void Dispose()
            {
                // (never cancelled once it is out of the list: what the thread does next is another task's)
                lock (Of._threads)
                {
                    Of._threads.Remove(this);
                    Settle();
                }
                if (Thread != IntPtr.Zero) Native.CloseHandle(Thread);
                Thread = IntPtr.Zero;
                _mine = Before;
            }

            // (short, for the thread itself: what it waited for is over)
            internal void Settle() { while (Asking != 0) Monitor.Wait(Of._threads); }

            internal void Ask()
            {
                lock (Of._threads)
                {
                    Asking++;
                    Asked = Environment.TickCount;
                    Went = false;
                }
            }

            internal void Answered(bool cut)
            {
                lock (Of._threads)
                {
                    Asking--;
                    if (cut) Cut = Of._cut = true;
                    // (nothing to cancel: it waits for another thread, and is asked again before long)
                    if (cut || !Went) Since = Environment.TickCount - (Cut ? 0 : Of._first - Again);
                    Monitor.PulseAll(Of._threads);
                }
            }
        }

        readonly List<Entry> _threads = new List<Entry>();   // also what everything here is locked with
        readonly CancellationToken _token;
        readonly StuckCalls _outer;     // the task this one is a step of: it watches the thread they share too
        readonly CancellationTokenRegistration _stop;
        bool _ended;
        volatile bool _overdue, _cut;
        /// <summary>The work leaves behind by itself what does not answer, and then ends: <see cref="Apart"/> waits for it.</summary>
        internal volatile bool GoesOn;

        // Threads whose call has to be finished after a stop too, whichever task it is that waits for them.
        static readonly List<uint> _patient = new List<uint>();

        [ThreadStatic] static Entry _mine;     // what this thread works for

        internal StuckCalls(CancellationToken stop)
        {
            _token = stop;
            _outer = Mine;
            _stop = stop.Register(Stopped);
        }

        /// <summary>Does a task's work on this thread. What fails with a call that was cancelled after the stop is no
        /// failure but the stop.</summary>
        internal static T Guard<T>(CancellationToken stop, Func<StuckCalls, T> work)
        {
            // (a step of a task that is watched already: were both to watch, one would not know what the other cancelled)
            using var own = Mine?._token == stop ? null : new StuckCalls(stop);
            var calls = own ?? Mine;
            using var caller = calls.Enter();
            try { return work(calls); }
            catch (Exception ex) when (stop.IsCancellationRequested && calls.NoAnswer &&
                (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException))
            {
                throw new OperationCanceledException(ex.Message, ex, stop);
            }
        }

        /// <summary>The same on a thread of its own, for work that shares nothing with who waits for it but the progress it
        /// shows. A disk whose driver ignores that a call was cancelled is left behind with that thread, which gives back
        /// what it holds when the call ends after all.</summary>
        internal static T Apart<T>(CancellationToken stop, Func<T> work)
        {
            if (!stop.CanBeCanceled) return work();
            StuckCalls of = null;
            var job = Task.Factory.StartNew(() => Guard(stop, calls =>
            {
                Volatile.Write(ref of, calls);
                return work();
            }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            try { Task.WaitAny(new Task[] { job }, stop); }
            catch (OperationCanceledException)
            {
                int stopped = Environment.TickCount;
                while (Task.WaitAny(new Task[] { job }, Every) < 0)
                {
                    var calls = Volatile.Read(ref of);
                    if (Environment.TickCount - stopped < First + 2 * Again || calls == null || calls.GoesOn || !calls.NoAnswer) continue;
                    job.ContinueWith(late => late.Exception, TaskContinuationOptions.OnlyOnFaulted);   // (nobody asks for it)
                    throw;
                }
            }
            return job.GetAwaiter().GetResult();
        }

        /// <summary>What this thread works for, or null.</summary>
        internal static StuckCalls Mine => _mine?.Of;

        // This thread as one that works for this task, or null.
        Entry Here()
        {
            var entry = _mine;
            while (entry != null && entry.Of != this) entry = entry.Before;
            return entry;
        }

        /// <summary>Work for another thread of the task this thread works for.</summary>
        internal static ThreadStart Shared(ThreadStart work)
        {
            var calls = Mine;
            return calls == null ? work : () => { using (calls.Enter()) work(); };
        }

        /// <summary>From here to the next call with false, what this thread waits for is given <see cref="Last"/>.</summary>
        internal static void Patient(bool on)
        {
            lock (_patient)
                if (on) _patient.Add(GetCurrentThreadId()); else _patient.Remove(GetCurrentThreadId());
        }

        /// <summary>A drive or server did not answer after the stop, so that a call to it was cancelled.</summary>
        internal bool NoAnswer
        {
            get
            {
                if (_outer?.NoAnswer == true) return true;
                lock (_threads)
                {
                    Here()?.Settle();   // (its call can end before Cut has noted that it was cancelled)
#if NATIVE_PASTE
                    if (_overdue && PasteOverdue(1) != 0) _cut = true;
#endif
                    return _cut;
                }
            }
        }

        /// <summary>One call that was cancelled does not mean that the drive is gone, or every drive of the task: a slow one
        /// can take longer than that for a single write.  What has to follow a stop asks once more, with half the time.
        /// False: that was done often enough.</summary>
        internal bool AskAgain()
        {
            if (_first <= Again) return false;
            _outer?.AskAgain();
            lock (_threads)
            {
                // (what is still noted now belongs to the calls before)
                Here()?.Settle();
#if NATIVE_PASTE
                if (_overdue) PasteOverdue(1);
#endif
                _cut = false;
                _first /= 2;
                foreach (var one in _threads) one.Cut = false;
            }
            return true;
        }

        /// <summary>How much the threads at work have run, together: it hardly grows while they all wait for a drive.</summary>
        internal ulong Work()
        {
            const uint QueryLimited = 0x801;
            ulong sum = 0;
            lock (_threads)
                foreach (var one in _threads)
                {
                    if (one.Thread == IntPtr.Zero) one.Thread = OpenThread(QueryLimited, false, one.Id);
                    if (QueryThreadCycleTime(one.Thread, out ulong cycles)) sum += cycles;
                }
            return sum;
        }

        /// <summary>The thread that calls this works for the task until it disposes the answer (null: it does already).</summary>
        internal Entry Enter()
        {
            uint id = GetCurrentThreadId();
            lock (_threads)
            {
                foreach (var one in _threads) if (one.Id == id) return null;
                var entry = new Entry { Of = this, Id = id, Before = _mine };
                _threads.Add(entry);
                _mine = entry;
                return entry;
            }
        }

        void Stopped() => new Thread(Watch) { IsBackground = true, Name = "Stop" }.Start();

        void Watch()
        {
            const uint Terminate = 0x1, QueryLimited = 0x800;   // (the first is what cancelling a call asks for)
            int stopped = Environment.TickCount;
            lock (_threads)
                while (!_ended)
                {
                    int now = Environment.TickCount;
                    bool due = false;
                    if (now - stopped >= First)
                    {
                        _overdue = true;
#if NATIVE_PASTE
                        // (each time: another task that ends meanwhile turns it off)
                        if (PasteOverdue(1) != 0) _cut = true;
#endif
                    }
                    foreach (var one in _threads)
                    {
                        if (one.Asking != 0 && now - one.Asked >= Again) _cut = true;
                        bool patient;
                        lock (_patient) patient = now - stopped < Last && _patient.Contains(one.Id);
                        if (one.Thread == IntPtr.Zero) one.Thread = OpenThread(Terminate | QueryLimited, false, one.Id);
                        if (!QueryThreadCycleTime(one.Thread, out ulong cycles)) continue;
                        if (!one.Seen || cycles != one.Cycles)
                        {
                            one.Seen = one.Went = true;
                            one.Due = false;
                            one.Cycles = cycles;
                            one.Since = now;
                        }
                        else if (!patient && now - one.Since >= (one.Cut || one.Asking != 0 ? Again : _first) && (one.Asking == 0 || one.Went)) due = one.Due = true;
                    }
                    if (due) new Thread(Cut) { IsBackground = true, Name = "Stop" }.Start();
                    Monitor.Wait(_threads, Every);
                }
        }

        // Cancels the calls that are due. Outside the lock, and what is still due the next time Watch looks is another
        // thread's: a driver can hold up even this, and so does Windows when the thread is at its next call by then, until
        // that one ends.
        void Cut()
        {
            while (true)
            {
                Entry one;
                lock (_threads)
                {
                    one = _threads.Find(t => t.Due);
                    if (one == null) return;
                    one.Due = false;
                    if (!QueryThreadCycleTime(one.Thread, out ulong cycles) || cycles != one.Cycles) continue;   // it goes on by now
                    one.Ask();
                }
#if TESTS
                CutForTests?.Invoke(one.Id);
#endif
                one.Answered(CancelSynchronousIo(one.Thread));
            }
        }
#if TESTS
        internal static Action<uint> CutForTests;     // before a call of this thread is cancelled
#endif

        /// <summary>Waits for a queued read, or takes it back when the task was stopped and it does not come.</summary>
        internal bool Read(IntPtr file, NativeOverlapped* read, out uint bytes)
        {
            const int Pending = 0x103;
            const uint Timeout = 258;
            while (Volatile.Read(ref read->InternalLow) == (IntPtr)Pending)
            {
                if (_overdue)
                {
                    var here = Here();
                    here?.Ask();
                    bool cut = CancelIoEx(file, read);
                    if (cut) _cut = true;
                    here?.Answered(cut);
                }
                if (WaitForSingleObject(read->EventHandle, 2 * Every) != Timeout) break;
            }
            return GetOverlappedResult(file, read, out bytes, true);
        }

        public void Dispose()
        {
            _stop.Dispose();
            lock (_threads)
            {
                _ended = true;
                Monitor.PulseAll(_threads);
            }
#if NATIVE_PASTE
            if (_overdue) PasteOverdue(0);
#endif
        }

#if NATIVE_PASTE
        // The same for the threads and requests of CopyData.cpp. Returns whether one was cancelled since it was last asked.
        [DllImport("PasteWindow", ExactSpelling = true)]
        static extern int PasteOverdue(int on);
#endif
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern IntPtr OpenThread(uint access, bool inherit, uint thread);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool CancelSynchronousIo(IntPtr thread);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool CancelIoEx(IntPtr file, NativeOverlapped* operation);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool GetOverlappedResult(IntPtr file, NativeOverlapped* operation, out uint done, bool wait);
    }
}
