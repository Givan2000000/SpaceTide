using System.Collections.Generic;
using System.Threading;

namespace Spacetide.Core.Copy
{
    // Holding back and taking off one picked item while the run goes on (CopyItems).  Nothing here runs until an item
    // is held or taken off: the hand-out and the workers test one number first.
    internal sealed unsafe partial class CopyRun
    {
        // Files of held items that were passed by: a folder, its first file and how many.  Under _next.
        List<(int Folder, int First, int Count)> _passed;

        /// <summary>A file left where it is because its item was taken off.</summary>
        void Drop(Worker w, CopyPlan.Part part, int i)
        {
            if ((part.Flags[i] & CopyPlan.Leave) != 0) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; return; }
            part.Result[i] = CopyPlan.Skipped;
            w.Dropped++;
            w.DroppedBytes += part.Size[i];
        }

        void PassBy(int d, int first, int count)
        {
            lock (_next) (_passed ??= new List<(int, int, int)>()).Add((d, first, count));
        }

        /// <summary>A batch of one item's folder whose item is held or was taken off, before its folder is made: put
        /// back, or left.  False for a batch that goes on, and for the files picked one by one, each of which is
        /// asked by itself.</summary>
        bool PassedBy(Worker w, int d, CopyPlan.Part part, int first, int count)
        {
            var items = _o.Items;
            if (!items.Whole(d)) return false;
            byte state = items.FolderState(d);
            if (state == CopyItems.Going) return false;
            if (state == CopyItems.Held) PassBy(d, first, count);
            else for (int i = first; i < first + count; i++) Drop(w, part, i);
            return true;
        }

        /// <summary>For each file of a batch whose item may be held or taken off.  0: copy it.  1: go to the next file:
        /// this one was left, or put back by itself.  2: end the batch: this file and the rest of it were put back.</summary>
        int Pass(Worker w, int d, CopyPlan.Part part, int i, int end)
        {
            byte state = _o.Items.StateOf(d, _plan.PartOf[d], i);
            if (state == CopyItems.Going) return 0;
            if (state == CopyItems.Off) { Drop(w, part, i); return 1; }
            if (!_o.Items.Whole(d)) { PassBy(d, i, 1); return 1; }
            PassBy(d, i, end - i);
            return 2;
        }

        /// <summary>Under _next: files put back whose item goes on again, or was taken off (to be counted).</summary>
        bool TakeBack(int limit, out int folder, out int first, out int count)
        {
            var items = _o.Items;
            for (int k = 0; k < _passed.Count; k++)
            {
                var (d, at, n) = _passed[k];
                if (items.StateOf(d, _plan.PartOf[d], at) == CopyItems.Held) continue;
                folder = d;
                first = at;
                count = System.Math.Min(n, AtMost(d, limit));
                if (count == n) _passed.RemoveAt(k);
                else _passed[k] = (d, at + count, n - count);
                return true;
            }
            folder = first = count = 0;
            return false;
        }

        /// <summary>Under _next, once all of the plan was handed out: waits while what is left belongs to held items.
        /// (Waiting gives _next up: the other workers wait here too, or put back what they were given.)</summary>
        bool AwaitHeld(int limit, out int folder, out int first, out int count)
        {
            while (_passed.Count > 0 && !_ct.IsCancellationRequested)
            {
                if (TakeBack(limit, out folder, out first, out count)) return true;
                Monitor.Wait(_next, 50);
            }
            folder = first = count = 0;
            return false;
        }

        /// <summary>Between the pieces of a large file: waits while its item is held.  True when the item was taken
        /// off: the file ends there, and its unfinished copy is removed.  With <paramref name="wait"/> false it does not
        /// wait, for a file that other threads copy too: those have to be told first.</summary>
        bool TakenOff(Worker w, bool wait = true)
        {
            var items = _o.Items;
            if (items == null || !items.Any) return false;
            long active = Volatile.Read(ref w.Active) - 1;
            int d = w.Folder;
            if (active < 0 || d < 0) return false;
            if (items.Skipped((int)(active >> 32), (int)active)) { w.Off = true; return true; }
            int item = items.Of(d, (int)(active >> 32), (int)active);
            if (item < 0) return false;
            if (wait) items.WaitWhileHeld(item, _ct);
            if (items.State(item) != CopyItems.Off) return false;
            w.Off = true;
            return true;
        }

        /// <summary>Whether the file this thread copies waits, held in the list.</summary>
        bool ItemHeld(Worker w)
        {
            var items = _o.Items;
            if (items == null || !items.Any) return false;
            long active = Volatile.Read(ref w.Active) - 1;
            int d = w.Folder;
            return active >= 0 && d >= 0 && items.StateOf(d, (int)(active >> 32), (int)active) == CopyItems.Held;
        }

        /// <summary>The large files handed over by the folder workers, when items can be held: one whose item is held
        /// waits on this thread's own list, while this thread takes the next.</summary>
        void LargeJobs(Worker w, System.Action<int, CopyPlan.Part, int> process)
        {
            var items = _o.Items;
            List<LargeJob> held = null;
            bool Ready(LargeJob job)
            {
                byte state = items.StateOf(job.Folder, _plan.PartOf[job.Folder], job.Index);
                if (state == CopyItems.Off) Drop(w, job.Part, job.Index);
                else if (state == CopyItems.Held) (held ??= new List<LargeJob>()).Add(job);
                return state == CopyItems.Going;
            }
            void Resume(bool wait)
            {
                while (held != null && held.Count > 0 && !_ct.IsCancellationRequested)
                {
                    int k = held.FindIndex(job => items.StateOf(job.Folder, _plan.PartOf[job.Folder], job.Index) != CopyItems.Held);
                    if (k < 0)
                    {
                        if (!wait) return;
                        _ct.WaitHandle.WaitOne(50);
                        continue;
                    }
                    var job = held[k];
                    held.RemoveAt(k);
                    if (Ready(job)) process(job.Folder, job.Part, job.Index);
                }
            }
            // (not waiting on the folder workers for long: a held file whose item goes on is taken up within 50 ms)
            while (!_large.IsCompleted)
            {
                if (!_large.TryTake(out var job, 50)) { Resume(wait: false); continue; }
                if (_ct.IsCancellationRequested) continue;
                if (items.Any && !Ready(job)) continue;
                process(job.Folder, job.Part, job.Index);
                Resume(wait: false);
            }
            Resume(wait: true);
        }

        /// <summary>See <see cref="CopyProgress.InFlight"/>: read from the workers' counters, without waiting.</summary>
        internal void InFlight(Dictionary<int, long> now)
        {
            var items = _o.Items;
            if (items == null) return;
            foreach (var w in _workers)
            {
                long active = Volatile.Read(ref w.Active) - 1;
                int d = w.Folder;
                if (active < 0 || d < 0 || items.Of(d, (int)(active >> 32), (int)active) is not (>= 0 and var item)) continue;
                long before = w.Before;
                now.TryGetValue(item, out long bytes);
                now[item] = bytes + (before >= 0 ? System.Math.Max(0, w.Bytes - before) : 0);
            }
        }

#if TESTS
        // Feed a real progress sample to both transfer windows without racing a copy on disk.
        internal static void WorkingForTests(CopyPlan plan, CopyProgress progress, params (int Folder, long Key)[] active)
        {
            var run = new CopyRun(plan, new CopyOptions(), default, progress) { _workers = new Worker[active.Length] };
            for (int i = 0; i < active.Length; i++)
                run._workers[i] = new Worker { Folder = active[i].Folder, Active = active[i].Key + 1 };
            progress.Current = run;
        }
#endif

        /// <summary>See <see cref="CopyProgress.Working"/>: each worker's file, read from its counters without waiting.</summary>
        internal (int Count, long File) Working((int Folder, long Key)[] into, long previous)
        {
            long file = -1;
            int n = 0;
            // Prefer the long-running streams at the end. With no list, stop at the previous file.
            for (int i = _workers.Length - 1; i >= 0; i--)
            {
                var w = _workers[i];
                long active = Volatile.Read(ref w.Active) - 1;
                if (active < 0) continue;
                if (into != null)
                {
                    int d = w.Folder;
                    if (d < 0 || n == into.Length) continue;
                    into[n++] = (d, active);
                }
                if (active == previous)
                {
                    file = active;
                    if (into == null) break;
                }
                else if (file < 0) file = active;
            }
            return (n, file);
        }

        /// <summary>A folder whose item was taken off is not made at the end, as empty folders otherwise are.</summary>
        bool Dropped(int d) => _o.Items != null && _o.Items.Any && _o.Items.FolderState(d) == CopyItems.Off;
    }
}
