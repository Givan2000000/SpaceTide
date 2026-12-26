using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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

        HashSet<long> _approved;
        bool NeedsApproval(CopyPlan.Part part, int i) =>
            (part.Flags[i] & CopyPlan.There) != 0 && _plan.ReviewTargets != null;

        const string SourceChanged = "The incoming file changed during review. The existing file was kept.";

        bool SourceMatches(int d, int i, IntPtr file, OpenInfo info) =>
            _plan.ReviewTargets.TryGetValue(CopyPlan.Key(_plan.PartOf[d], i), out var approved) && approved.Source.Matches(file, info);

        enum Selection { All, New, Reviewed }
        Selection _selection;

        // Only an actual name collision takes this path. All workers remain available
        // for unrelated files while the dialog is open. Never hold a file open for a decision.
        void CopyWithQuestions(CopyResult result, CancellationTokenSource stop)
        {
            var approved = new HashSet<long>();
            List<(CopyPlan.Part Part, int Index)> pairs = null;
            void Ask()
            {
                try
                {
                    long remaining = _plan.Replaced;
                    ConflictChoice answer = ConflictChoice.Cancel;
                    for (int d = 0; d < _plan.Folders; d++)
                    {
                        var part = _plan.Parts[_plan.PartOf[d]];
                        for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++)
                        {
                            if (_ct.IsCancellationRequested) return;
                            if ((part.Flags[i] & CopyPlan.There) == 0) continue;
                            long left = remaining--;
                            long key = CopyPlan.Key(_plan.PartOf[d], i);
                            if (!_plan.ReviewTargets.TryGetValue(key, out var planned)) continue;
                            string path = CopyPlan.Join(_plan.To[d], NameThere(part, i) ?? part.Name(i));
                            string source = _plan.PathOf(d, part, i);
                            if (!planned.Target.StillAt(path) || !planned.Source.StillAt(source)) continue;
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
                            if (answer == ConflictChoice.KeepBoth || answer == ConflictChoice.KeepBothAll)
                                (pairs ??= new List<(CopyPlan.Part, int)>()).Add((part, i));
                            else if (answer != ConflictChoice.Replace && answer != ConflictChoice.ReplaceAll) continue;
                            approved.Add(key);
                        }
                    }
                }
                catch { stop.Cancel(); throw; }
            }

            if (_plan.Files > _plan.Replaced)
            {
                _selection = Selection.New;
                var review = Task.Factory.StartNew(Ask, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                try { CopyAll(result); }
                catch { stop.Cancel(); throw; }
                finally { review.GetAwaiter().GetResult(); _selection = Selection.All; }
            }
            else Ask();
            if (_ct.IsCancellationRequested) return;
            if (_plan.Rules != IgnoredPaths.Current || AppData.IsHeld(_plan.Target))
                throw new IOException("The destination or exclusions changed. Review the files again.");

            // All readers of the first pass have joined. Preserve the original collision
            // flag for review and use the same no-overwrite naming as the desktop tool.
            if (pairs != null)
                foreach (var pair in pairs) pair.Part.Flags[pair.Index] |= CopyPlan.KeepPair;
            _approved = approved;
            _workers[0].Skipped += _plan.Replaced - approved.Count;
            if (approved.Count == 0) return;
            if (_large != null && _large.IsAddingCompleted)
            {
                _large.Dispose();
                _large = new BlockingCollection<LargeJob>();
            }
            _folder = _at = 0;
            _selection = Selection.Reviewed;
            try { CopyAll(result); }
            finally { _selection = Selection.All; }
        }

        bool Selected(int folder, int index)
        {
            int p = _plan.PartOf[folder];
            if (_selection == Selection.New) return (_plan.Parts[p].Flags[index] & CopyPlan.There) == 0;
            return _approved.Contains(CopyPlan.Key(p, index));
        }
    }
}
