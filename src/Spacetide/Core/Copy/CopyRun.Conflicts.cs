using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal enum ConflictChoice { Cancel, Skip, Replace, SkipAll, ReplaceAll, KeepBoth, KeepBothAll }

    internal sealed class CopyConflict
    {
        internal string Source, Destination;
        internal long SourceSize, SourceModified, DestinationSize, DestinationModified, Remaining;
    }

    internal sealed unsafe partial class CopyRun
    {
        // The choice covers a particular file, never an unrestricted right to overwrite this path.
        internal readonly struct Approval
        {
            readonly (ulong, ulong, ulong) _id;
            internal readonly long Size, Modified, Changed;

            internal Approval((ulong, ulong, ulong) id, OpenInfo info)
            {
                _id = id; Size = info.Size; Modified = info.Modified; Changed = info.Changed;
            }

            internal bool Matches(IntPtr file, OpenInfo info) =>
                _id != default && info.Size == Size && info.Modified == Modified && info.Changed == Changed && WindowsCopyId(file) == _id;

            internal bool StillAt(string path)
            {
                var now = Snapshot(path, Modified, Size);
                return _id != default && now._id == _id && now.Changed == Changed;
            }
        }

        internal static Approval Snapshot(string path, long modified, long size)
        {
            if (Create(IntPtr.Zero, NtPath(path), FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL,
                FILE_OPEN, FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT | FILE_NON_DIRECTORY_FILE,
                0, 0, out var file) != 0) return default;
            try
            {
                if (!Query(file, out var info) || (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                    info.Size != size || info.Modified != modified) return default;
                var id = WindowsCopyId(file);
                return id.HasValue ? new Approval(id.Value, info) : default;
            }
            finally { Close(ref file); }
        }

        // The review pass owns these decisions, one byte per conflict in
        // snapshot order. Only publish them after review and new copies finish.
        enum Decision : byte { Skip, Replace, KeepBoth }
        Decision[][] _decisions;

        bool NeedsApproval(CopyPlan.Part part, int i) =>
            (part.Flags[i] & CopyPlan.There) != 0 && _plan.Replaced != 0 && (_plan.Clash != CopyClash.KeepBoth || (part.Flags[i] & CopyPlan.Mine) != 0);

        const string SourceChanged = "The incoming file changed during review. The existing file was kept.";

        bool SourceMatches(int d, int i, IntPtr file, OpenInfo info) =>
            _plan.Parts[_plan.PartOf[d]].TryReview(i, out var approved) && approved.Source.Matches(file, info);

        enum Selection { All, New, Reviewed }
        Selection _selection;

        bool StillPresent(int folder, CopyPlan.Part part, int index, in CopyPlan.Part.Review planned,
            out string source, out string path)
        {
            string name = part.Name(index);
            source = CopyPlan.Join(_plan.From[folder], name);
            path = CopyPlan.Join(_plan.To[folder], NameThere(part, index) ?? name);
            return planned.Target.StillAt(path) && planned.Source.StillAt(source);
        }

        // After a choice for all remaining conflicts, independent file pairs
        // can be checked together. Each worker owns different decision slots.
        long ReviewRest(int folder, int first, Decision[][] decisions, Decision choice)
        {
            for (int p = 0; p < decisions.Length; p++)
                decisions[p] ??= new Decision[_plan.Parts[p].Reviews];

            long accepted = 0;
            int workers = Math.Min(4, _workers.Length), next = -1;
            Each(worker =>
            {
                // Every nth file in the remaining list, continuing across folder boundaries.
                int offset = Interlocked.Increment(ref next);
                long count = 0;
                for (int d = folder; d < _plan.Folders && !_ct.IsCancellationRequested; d++)
                {
                    int p = _plan.PartOf[d];
                    var part = _plan.Parts[p];
                    int i = (d == folder ? first : _plan.First[d]) + offset, end = _plan.First[d] + _plan.Count[d];
                    for (; i < end; i += workers)
                    {
                        if (_ct.IsCancellationRequested) break;
                        if ((part.Flags[i] & (CopyPlan.There | CopyPlan.Mine)) != CopyPlan.There) continue;
                        int at = part.ReviewIndex(i);
                        if (at < 0 || !StillPresent(d, part, i, part.ReviewAt(at), out _, out _)) continue;
                        decisions[p][at] = choice;
                        count++;
                    }
                    offset = i - end;
                }
                Interlocked.Add(ref accepted, count);
            }, workers);
            return accepted;
        }

        // Only an actual name collision takes this path. All workers remain available
        // for unrelated files while the dialog is open. Never hold a file open for a decision.
        void CopyWithQuestions(CopyResult result, CancellationTokenSource stop)
        {
            var decisions = new Decision[_plan.Parts.Length][];
            long approved = 0;
            bool keepPairs = false, workersFree = _plan.Files == _plan.Replaced;
            // (the copies an earlier run of this move made are its own)
            if (_plan.Again > 0) approved += Decide(decisions);
            // When many files are new, copying them already overlaps most of the review.
            bool shareReview = _localNvme && !_o.Move && _o.Threads == 0 && _o.FileLimit == 0 &&
                _workers.Length > 1 && _plan.Files - _plan.Replaced <= _plan.Files / 8;
            void Ask()
            {
                try
                {
                    long remaining = _plan.Replaced - _plan.Again;
                    ConflictChoice answer = ConflictChoice.Cancel;
                    for (int d = 0; d < _plan.Folders; d++)
                    {
                        int p = _plan.PartOf[d];
                        var part = _plan.Parts[p];
                        for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++)
                        {
                            if (_ct.IsCancellationRequested) return;
                            if ((part.Flags[i] & (CopyPlan.There | CopyPlan.Mine)) != CopyPlan.There) continue;
                            long left = remaining--;
                            int at = part.ReviewIndex(i);
                            if (at < 0) continue;
                            ref readonly var planned = ref part.ReviewAt(at);
                            if (!StillPresent(d, part, i, planned, out string source, out string path)) continue;
                            if (answer != ConflictChoice.ReplaceAll && answer != ConflictChoice.KeepBothAll)
                            {
                                answer = _o.Review(new CopyConflict
                                {
                                    Source = source, Destination = path,
                                    SourceSize = part.Size[i], SourceModified = part.Modified[i],
                                    DestinationSize = planned.Target.Size, DestinationModified = planned.Target.Modified,
                                    Remaining = left
                                }, _ct);
                                if (answer == ConflictChoice.SkipAll) return;
                                if (answer == ConflictChoice.Cancel) { stop.Cancel(); return; }
                            }
                            bool keep = answer == ConflictChoice.KeepBoth || answer == ConflictChoice.KeepBothAll;
                            if (!keep && answer != ConflictChoice.Replace && answer != ConflictChoice.ReplaceAll) continue;
                            var choices = decisions[p] ??= new Decision[part.Reviews];
                            choices[at] = keep ? Decision.KeepBoth : Decision.Replace;
                            keepPairs |= keep;
                            approved++;

                            // No further questions and no new-file workers competing for the drive.
                            if (shareReview && remaining >= 128 && Volatile.Read(ref workersFree) &&
                                (answer == ConflictChoice.ReplaceAll || answer == ConflictChoice.KeepBothAll))
                            {
                                approved += ReviewRest(d, i + 1, decisions, choices[at]);
                                return;
                            }
                        }
                    }
                }
                catch { stop.Cancel(); throw; }
            }

            if (!workersFree)
            {
                _selection = Selection.New;
                var review = Task.Factory.StartNew(Ask, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try
                {
                    CopyAll(result);
                    Volatile.Write(ref workersFree, true);
                }
                catch { stop.Cancel(); throw; }
                finally { review.GetAwaiter().GetResult(); _selection = Selection.All; }
            }
            else Ask();
            if (_ct.IsCancellationRequested) return;
            if (_plan.Rules != IgnoredPaths.Current || AppData.IsHeld(_plan.Target))
                throw new IOException("The ignore list changed, or Recover is searching the destination drive. Review the files again.");

            // All readers of the first pass have joined. Preserve the original collision
            // flag for review and use the same no-overwrite naming as the desktop tool.
            if (keepPairs)
                for (int p = 0; p < decisions.Length; p++)
                {
                    var choices = decisions[p];
                    if (choices == null) continue;
                    var part = _plan.Parts[p];
                    for (int at = 0; at < choices.Length; at++)
                        if (choices[at] == Decision.KeepBoth) part.Flags[part.ReviewAt(at).File] |= CopyPlan.KeepPair;
                }
            _workers[0].Skipped += _plan.Replaced - approved;
            // (what goes on after this run, with administrator rights, leaves them too)
            if (approved < _plan.Replaced) MarkSkipped(decisions);
            if (approved == 0) return;
            _decisions = decisions;
            if (_large != null && _large.IsAddingCompleted) _large = new CopyQueue<LargeJob>();
            _folder = _at = 0;
            _selection = Selection.Reviewed;
            try { CopyAll(result); }
            finally { _selection = Selection.All; _decisions = null; }
        }

        long Decide(Decision[][] decisions)
        {
            long count = 0;
            for (int p = 0; p < decisions.Length; p++)
            {
                var part = _plan.Parts[p];
                if (part == null) continue;
                for (int at = 0; at < part.Reviews; at++)
                {
                    if ((part.Flags[part.ReviewAt(at).File] & CopyPlan.Mine) == 0) continue;
                    (decisions[p] ??= new Decision[part.Reviews])[at] = Decision.Replace;
                    count++;
                }
            }
            return count;
        }

        // The files that stay as they are, by an answer or because one of the two changed meanwhile.
        void MarkSkipped(Decision[][] decisions)
        {
            for (int p = 0; p < decisions.Length; p++)
            {
                var part = _plan.Parts[p];
                if (part == null) continue;
                for (int at = 0; at < part.Reviews; at++)
                {
                    int i = part.ReviewAt(at).File;
                    if ((decisions[p] == null || decisions[p][at] == Decision.Skip) && part.Result[i] == CopyPlan.Pending) part.Result[i] = CopyPlan.Skipped;
                }
            }
        }

        bool Selected(int folder, int index)
        {
            int p = _plan.PartOf[folder];
            var part = _plan.Parts[p];
            bool there = (part.Flags[index] & CopyPlan.There) != 0;
            if (_selection == Selection.New) return !there;
            if (!there || _decisions[p] == null) return false;
            int at = part.ReviewIndex(index);
            return at >= 0 && _decisions[p][at] != Decision.Skip;
        }
    }
}
