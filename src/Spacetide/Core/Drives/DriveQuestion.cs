using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// A question to a drive.  Most answer in less than a millisecond, but a disk in a USB case can take minutes: each is asked on
    /// a thread of its own, so that it keeps none of the others waiting, and not again while its answer is still to come.
    /// </summary>
    internal sealed class DriveQuestion<T> where T : class
    {
        /// <summary>How long work waits for a drive, from the moment it was asked, and how long a list on screen does: what comes
        /// later is added to it.</summary>
        internal const int Patience = 1500, OnScreen = 250;

        static readonly Dictionary<string, DriveQuestion<T>> Asked = new Dictionary<string, DriveQuestion<T>>(StringComparer.OrdinalIgnoreCase);
        readonly Stopwatch _since = Stopwatch.StartNew();
        T _known;

        internal Task<T> Answer { get; private set; }

        /// <param name="key">what is asked, and of whom; null for an independent read</param>
        /// <param name="ask">is given what to call with the part of the answer it has before the drive itself is asked</param>
        internal static DriveQuestion<T> Ask(string key, Func<Action<T>, T> ask)
        {
            lock (Asked)
            {
                if (key != null && Asked.TryGetValue(key, out var asked) && !asked.Answer.IsCompleted) return asked;
                var question = new DriveQuestion<T>();
                if (key != null) Asked[key] = question;
                question.Answer = Task.Factory.StartNew(() => ask(part => Volatile.Write(ref question._known, part)),
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                question.Answer.ContinueWith(done =>
                {
                    _ = done.Exception;   // a late failure may have no one waiting for it
                    if (key != null)
                        lock (Asked)
                            if (Asked.TryGetValue(key, out var current) && current == question) Asked.Remove(key);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                return question;
            }
        }

        /// <summary>The answer; where it has not come in time, what is known without it (null: nothing).</summary>
        internal T InTime(int patience = Patience, CancellationToken stop = default) => InTime(out _, patience, stop);

        // Take the answer and its status together. A faulted task is finished too,
        // and a reply arriving after the cutoff must still get its turn on screen.
        internal T InTime(out bool answered, int patience, CancellationToken stop = default)
        {
            int left = patience - (int)Math.Min(patience, _since.ElapsedMilliseconds);
            stop.ThrowIfCancellationRequested();
            if (left > 0 && !Answer.IsCompleted) Task.WaitAny(new Task[] { Answer }, left, stop);
            answered = Answer.Status == TaskStatus.RanToCompletion;
            return answered ? Answer.Result : Volatile.Read(ref _known);
        }
    }
}
