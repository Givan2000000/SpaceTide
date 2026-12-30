using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Spacetide.Core.Duplicates;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    /// <summary>
    /// Moving.  Within one drive nothing is copied: a file or a whole folder changes places by one new entry in the
    /// drive's index, however much it holds.  Between drives read-back is on by default. An
    /// original is removed only after the pair is checked again. Waiting for a flush is the default.
    /// </summary>
    internal sealed unsafe partial class CopyRun
    {
        // Deny a second delete/rename handle until this move finishes. If both
        // jobs acquired a handle, each could rename the same object in turn.
        const uint MoveShare = Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE;
        const uint MoveOptions = FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT | FILE_OPEN_FOR_BACKUP_INTENT;

        /// <summary>The folders that go whole: nothing of their name is where they go, on the same drive.</summary>
        void MoveWhole(CopyResult result)
        {
            for (int d = 0; d < _plan.Folders; d++)
            {
                if ((_plan.FolderFlags[d] & CopyPlan.FolderWhole) == 0 || Dropped(d)) continue;
                _o.Pause?.Wait(_ct);
                if (_ct.IsCancellationRequested) { _made[d] = 3; continue; }
                int parent = _plan.Parent[d];
                string into = parent >= 0 ? _plan.To[parent] : _plan.Target, why = null;
                if (parent >= 0 && !EnsureFolder(parent)) why = _plan.Problem[parent];
                IntPtr folder = IntPtr.Zero, there = IntPtr.Zero;
                int status = 0;
                if (why == null && (status = OpenCheckedFolder(into, parent >= 0 ? _targetFolderIds[parent] : _rootId, out there)) == 0 &&
                    (status = Create(IntPtr.Zero, NtPath(_plan.From[d]), DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE, MoveShare, FILE_OPEN,
                        FILE_DIRECTORY_FILE | MoveOptions, 0, 0, out folder)) == 0)
                {
                    var expected = _plan.SourceFolderIds?[d];
                    if (!expected.HasValue || WindowsCopyId(folder) != expected)
                        why = "The selected folder changed or could not be identified.";
                    else
                    {
                        // One cutoff before the first whole-folder rename. A later
                        // change can share the rename's NTFS timestamp.
                        if (_undo != null && _wholeUndo == null)
                            _beforeFolders = Scanning.UsnJournal.Query(_targetRoot);
                        status = MoveTo(folder, there, Path.GetFileName(_plan.To[d]), replace: false);
                        // (Windows denies it too while something in the folder is open, where no right would help)
                        if (status == Native.STATUS_ACCESS_DENIED && OpenFolder(into, out var probe, FILE_ADD_SUBDIRECTORY) == 0)
                        {
                            Close(ref probe);
                            why = "another program has it open";
                        }
                        if (status == 0 && _undo != null && Query(folder, out var stamp))
                            (_wholeUndo ??= new MoveStamp[_plan.Folders])[d] = new MoveStamp(folder, stamp);
                    }
                }
                Close(ref folder);
                Close(ref there);
                if (why == null && status != 0)
                    why = status == STATUS_OBJECT_NAME_COLLISION ? "A folder or file with this name already exists" : Message(status);
                if (why == null) { _made[d] = 2; result.GoneFolders[d] = true; result.FoldersMoved++; }
                else if (CutShort) _made[d] = 3;
                else
                {
                    _made[d] = 3;
                    _plan.Problem[d] = why;
                    result.Failed++;
                    Problem(_plan.From[d], "This folder could not be moved: " + why);
                }
            }
        }

        /// <summary>One file to another folder of its drive: its data stays where it is.</summary>
        void MoveOne(Worker w, int d, CopyPlan.Part part, int i, char* names, IntPtr sourceFolder, IntPtr targetFolder)
        {
            char* name = names + part.NameAt[i];
            int chars = part.NameLength[i];
            long size = part.Size[i];
            w.Bytes += size;
            bool reviewed = NeedsApproval(part, i);
            uint access = DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE;
            if (reviewed) access |= FILE_READ_DATA;
            int status = Create(sourceFolder, name, chars, access, reviewed ? Native.FILE_SHARE_READ : MoveShare, FILE_OPEN,
                MoveOptions, 0, 0, out IntPtr file);
            if (status != 0) { Fail(w, d, part, i, "This file could not be opened: " + Message(status)); return; }
            try
            {
                string final = NameThere(part, i) ?? new string(name, 0, chars);
                var clash = ClashFor(part, i);
                long modified = part.Modified[i];
                if (reviewed && (!Query(file, out var actual) || !SourceMatches(d, i, file, actual)))
                {
                    Fail(w, d, part, i, SourceChanged);
                    return;
                }
                if (clash == CopyClash.ReplaceOlder)
                {
                    if (!Query(file, out var current)) { Fail(w, d, part, i, "This file's date could not be read."); return; }
                    modified = current.Modified;
                }
                status = Publish(d, file, targetFolder, final, modified, clash, out bool skip, i);
                if (skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; return; }
                if (status != 0) { Fail(w, d, part, i, "This file could not be moved: " + Message(status) + ". It is still in its original folder."); return; }
                if (_undo != null && Query(file, out var stamp)) _undo[_plan.PartOf[d]][i] = new MoveStamp(file, stamp);
                part.Result[i] = CopyPlan.Moved;
                w.Moved++;
                w.Written += size;
            }
            finally { Close(ref file); }
        }

        // ------------------------------------------------------------------ to another drive: the originals

        // Hold both protected handles until all short data is written. A flush
        // still completes on every file before it can be counted as a success.
        struct PendingMove
        {
            internal IntPtr Source, Target;
            internal int Folder, Index;
            internal OpenInfo Info;
            internal bool Retain, DateLeft, OnTargetVolume;
        }

        PendingMove[] _pendingMoves;
        byte[] _folderOnVolume;   // 0: unchecked, 1: confirmed on _flushVolume, 2: other volume
        int _pendingCount;

        bool _flushedMoves;

        void FlushMoves(int reserved = 0)
        {
            int next = -1;
            Each(w =>
            {
                // (what is left when the drive does not answer any more after a stop is asked for again, or said to be there)
                for (int j; !CutShort && (j = Interlocked.Increment(ref next)) < _pendingCount;)
                {
                    ref var item = ref _pendingMoves[j];
                    if (item.Target == IntPtr.Zero) continue;
                    int d = item.Folder, i = item.Index;
                    var part = _plan.Parts[_plan.PartOf[d]];
                    // Stopped, with no time left to finish the move: its original is still held, so the copy goes again.
                    bool back = Overtime();
                    // Flush OS data and NTFS metadata to the confirmed destination volume.
                    // Barrier() issues the full hardware cache sync before any original is removed.
                    string why = back ? null : Flush(item.Target, dataOnly: false, noSync: item.OnTargetVolume);
                    bool gone = (back || why != null) && Unlink(item.Target, 0) == 0;
                    if (!gone && CutShort) return;
                    if (why != null) Fail(w, d, part, i, why);
                    else if (gone) w.Bytes -= part.Size[i];
                    else if (back) KeepPending(w, item);
                    else
                    {
                        if (item.DateLeft) w.DatesLeft++;
                        CompleteFile(w, d, part, i, ref item.Source, ref item.Target, item.Info, item.Retain);
                    }
                    Close(ref item.Target);
                    Close(ref item.Source);
                }
            }, Math.Min(_pendingCount, Math.Min(16, _workers.Length - reserved)));
        }

        // An exception starting a worker must not strand handles or remove originals.
        void ClosePending()
        {
            for (int i = 0; i < _pendingCount; i++)
            {
                Close(ref _pendingMoves[i].Target);
                Close(ref _pendingMoves[i].Source);
            }
        }

        /// <summary>The full check of what a move takes away (CopyPlan.DeferredSafety), beside the copy. A refusal stops
        /// the copy at once, and RemoveOriginals waits for the answer before it removes anything.</summary>
        void CheckSafetyAside()
        {
            if (_plan.DeferredSafety == null || _safetyTask != null) return;
            _safetyTask = System.Threading.Tasks.Task.Run(() =>
            {
                using var working = _calls.Enter();
                string blocked = CheckSafety();
                if (blocked != null) _stop.Cancel();
                return blocked;
            });
        }

        // An answer that came while calls were cancelled after a stop is none: no original is removed then.
        string CheckSafety()
        {
#if TESTS
            _o.CheckingSafety?.Invoke();
#endif
            string blocked = CopyPlan.CheckDeferredSafety(_plan.DeferredSafety);
            if (!CutShort) return blocked;
            _unsure = true;
            return null;
        }

        volatile bool _unsure;   // stopped before it was certain that originals may go: the copies go again instead
        bool _late;              // stopped, and a call had to be cancelled: the time to compare more pairs is up

        /// <summary>After a stop a drive let a call pass without an answer. What was copied by then still has to end in one
        /// place: another drive, or a slow one, does answer the next call.</summary>
        bool AskAgain() => _calls.AskAgain() && (_late = true);

        /// <summary>
        /// Removes originals after the required write checks, and
        /// then the folders they were in, where nothing is left in them.  A file that was left out, could not be
        /// copied or has changed since stays, and so does its folder.  Also after Stop: what was copied by then is
        /// moved, the rest is where it was.
        /// </summary>
        void RemoveOriginals(CopyResult result)
        {
            long copied = Sum(Counter.Copied);
            // Full SHGetKnownFolderPath verification must finish clean before any original is removed.
            if (_plan.DeferredSafety != null)
            {
                string blocked = _safetyTask != null
                    ? _safetyTask.GetAwaiter().GetResult()
                    : CheckSafety();
                if (blocked != null)
                {
                    result.Failed++;
                    _workers[0].Kept += copied;
                    Problem(_plan.Target, blocked);
                    return;
                }
            }
            // Never skip the final drive check for empty trees, buffered fallbacks or special files.
            long early = _skipMoveFlush ? Sum(Counter.Early) : 0;
            long left = copied + Pending();
            if (left > 0 && CutShort) AskAgain();
            result.SkippedMoveFlush = early > 0;
            // (with no time left, only what is held can still be moved, and nothing else needs the drive's word)
            if (CutShort || _late && _heldMoves == null) _unsure = true;
            if (!_unsure && (copied > early || copied == 0 && result.FoldersMade > 0))
            {
                // (a drive with much to write takes its time for this, and answers in the end. A server has every
                // file's own flush behind it, and only the marker is left.)
                string why;
                StuckCalls.Patient(!_networkTarget && !_late);
                try { why = Barrier(); }
                finally { StuckCalls.Patient(false); }
                if (why != null && CutShort)
                {
                    _unsure = true;
                    AskAgain();
                }
                else if (why != null)
                {
                    if (copied == 0) result.Failed++;
                    _workers[0].Kept += copied;
                    string kept = copied == 0 ? "The original folders were kept." : "All " + copied.ToString("N0") + " originals were kept.";
                    Problem(_plan.Target, "The drive did not confirm that the copies were saved (" + why +
                                          "). " + kept);
                    return;
                }
            }
            if (left > 0)
            {
                // When every pair is still locked the main data needs no second pass.
                // A project with enough work for eight full batches can check a
                // directory once for up to 128 names. Keep short moves spread out.
                if (_pendingMoves != null && copied == _retained)
                    _batchSize = _retained > 8 * Batch && _plan.Folders >= 8 ? Batch :
                        Math.Max(_batchSize, Math.Min(16, 1 + (_retained - 1) / 8));
                while (true)
                {
                    if (Pending() > 0) FlushMoves();
                    int blocked = _stuck.Count;
                    VisitCopies();
                    // The drive let a call after the stop pass without an answer: the rest is asked for again as long as
                    // that gets on, the files that were waited for last. What is left then is in both places.
                    if (CutShort)
                    {
                        long before = left;
                        left = Unsettled();
                        // The very first file might have stalled. Passing over a newly blocked
                        // name is also progress when there are still other pairs to settle.
                        _passStuck = left > 0 && (left < before || _stuck.Count > blocked && left > _stuck.Count) && AskAgain();
                        if (_passStuck)
                        {
                            // A hard drive copies in one stream. During cleanup a second stuck name must
                            // not strand unrelated pairs behind it. Keep the same limits and identity checks.
                            int count = (int)Math.Min(left, 8);
                            if (_workers.Length < count)
                            {
                                var workers = new Worker[count];
                                _workers.CopyTo(workers, 0);
                                for (int i = _workers.Length; i < count; i++)
                                {
                                    workers[i] = new Worker();
#if TESTS
                                    if (_o.TimeSteps) workers[i].Spent = new long[6];
#endif
                                }
                                _workers = workers;
                            }
                            _batchSize = 1;
                            continue;
                        }
                        if (left > 0) Unsettled(keep: true);
                        break;
                    }
                    if (!_passStuck) break;
                    _passStuck = false;
                }
            }
            if (_undo != null && !AppData.WritesHeld)
            {
                long moved = result.FoldersMoved + Sum(Counter.Moved);
                if (moved > 0) _undoTask = System.Threading.Tasks.Task.Run(() => SaveUndo(result, moved));
            }
            ReleaseMoves();  // close delete-pending files before removing their folders
            if (!_unsure) RemoveFolders(result);
        }

        // Copies that wait for their flush, with the original held.
        long Pending()
        {
            long left = 0;
            for (int j = 0; j < _pendingCount; j++) if (_pendingMoves[j].Target != IntPtr.Zero) left++;
            return left;
        }

        // The files that were copied and neither moved nor taken back yet. The ones that stay in both places are said.
        long Unsettled(bool keep = false)
        {
            long left = 0;
            for (int j = 0; j < _pendingCount; j++)
            {
                if (_pendingMoves[j].Target == IntPtr.Zero) continue;
                left++;
                if (keep) KeepPending(_workers[0], _pendingMoves[j]);
            }
            for (int d = 0; d < _plan.Folders; d++)
            {
                var part = _plan.Parts[_plan.PartOf[d]];
                for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++)
                {
                    if (part.Result[i] != CopyPlan.Copied || Settled(d, i)) continue;
                    left++;
                    if (keep) Keep(_workers[0], d, part, i, StoppedBefore);
                }
            }
            return left;
        }

        // Of a stopped move: the files that stay in both places, and the ones (a folder: -1 - d) a call was cancelled for.
        readonly HashSet<long> _kept = new HashSet<long>(), _stuck = new HashSet<long>();
        bool _passStuck;    // (those are left out for now)

        bool Settled(int d, int i, bool stuck = false)
        {
            long key = CopyPlan.Key(_plan.PartOf[d], i);
            lock (_kept) return _kept.Contains(key) || stuck && _stuck.Contains(key);
        }

        static string _denied;
        static string Denied => _denied ??= Message(Native.STATUS_ACCESS_DENIED);

        void Keep(Worker w, int d, CopyPlan.Part part, int i, string why)
        {
            w.Kept++;
            if (why == StoppedBefore) w.KeptByStop++;
            else if (why.StartsWith(Denied, StringComparison.Ordinal)) w.KeptLocked++;
            if (_ct.IsCancellationRequested) lock (_kept) _kept.Add(CopyPlan.Key(_plan.PartOf[d], i));
            Problem(_plan.PathOf(d, part, i), "This file was copied, but the original was kept: " + why);
        }

        void KeepPending(Worker w, in PendingMove item)
        {
            var part = _plan.Parts[_plan.PartOf[item.Folder]];
            part.Result[item.Index] = CopyPlan.Copied;
            w.Files++;
            w.Written += item.Info.Size;
            Keep(w, item.Folder, part, item.Index, StoppedBefore);
        }

        // Remove emptied source folders strictly bottom-up by depth, parallelizing
        // independent sibling folders at the same level.
        void RemoveFolders(CopyResult result)
        {
            if (_plan.Folders == 0 || CutShort) return;
            var depth = new int[_plan.Folders];
            int maxDepth = 0, removable = 0;
            for (int d = 0; d < _plan.Folders; d++)
            {
                int parent = _plan.Parent[d];
                int level = parent < 0 ? 0 : depth[parent] + 1;
                depth[d] = level;
                byte flags = _plan.FolderFlags[d];
                if ((flags & (CopyPlan.FolderLoose | CopyPlan.FolderWhole)) == 0 && Volatile.Read(ref _made[d]) == 2)
                {
                    if (level > maxDepth) maxDepth = level;
                    removable++;
                }
            }
            if (removable == 0) return;
            if (removable == 1)
            {
                for (int d = _plan.Folders - 1; d >= 0; d--)
                {
                    byte flags = _plan.FolderFlags[d];
                    if ((flags & (CopyPlan.FolderLoose | CopyPlan.FolderWhole)) != 0 || Volatile.Read(ref _made[d]) != 2) continue;
                    string why = RemoveFolder(d, out result.GoneFolders[d]);
                    if (result.GoneFolders[d]) result.FoldersRemoved++;
                    if (why != null && !CutShort) { result.Failed++; Stays(d, why); }
                    return;
                }
            }
            var buckets = new List<int>[maxDepth + 1];
            for (int d = _plan.Folders - 1; d >= 0; d--)
            {
                byte flags = _plan.FolderFlags[d];
                if ((flags & (CopyPlan.FolderLoose | CopyPlan.FolderWhole)) != 0 || Volatile.Read(ref _made[d]) != 2) continue;
                (buckets[depth[d]] ??= new List<int>()).Add(d);
            }
            long removedTotal = 0, failedTotal = 0;
            for (int level = maxDepth; level >= 0; level--)
            {
                var list = buckets[level];
                if (list == null) continue;
                if (CutShort) break;
                if (list.Count == 1)
                {
                    int d = list[0];
                    string why = RemoveFolder(d, out result.GoneFolders[d]);
                    if (result.GoneFolders[d]) removedTotal++;
                    if (why != null && !CutShort) { failedTotal++; Stays(d, why); }
                }
                else
                {
                    ForEach(list.Count, 8, idx =>
                    {
                        if (CutShort) return;
                        using var working = _calls.Enter();
                        int d = list[idx];
                        string why = RemoveFolder(d, out result.GoneFolders[d]);
                        if (result.GoneFolders[d]) Interlocked.Increment(ref removedTotal);
                        if (why != null && !CutShort)
                        {
                            Interlocked.Increment(ref failedTotal);
                            Stays(d, why);
                        }
                    });
                }
            }
            result.FoldersRemoved += removedTotal;
            result.Failed += failedTotal;

            void Stays(int d, string why)
            {
                _plan.FolderFlags[d] |= CopyPlan.FolderShort;
                Problem(_plan.From[d], "This folder was kept. " + why);
            }
        }

        // A folder can be replaced while files are moving. Check the two original
        // identities and hold both folders against rename until Windows accepts the removal.
        string RemoveFolder(int d, out bool removed)
        {
            removed = false;
            var original = _plan.SourceFolderIds?[d];
            var destination = _targetFolderIds[d];
            const string changed = "The original folder or its copy changed or could not be checked.";
            if (!original.HasValue || !destination.HasValue) return changed;
            const uint access = FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE;
            const uint share = Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE;
            const uint options = FILE_DIRECTORY_FILE | MoveOptions;
            IntPtr folder = IntPtr.Zero, copy = IntPtr.Zero;
            try
            {
                if (Create(IntPtr.Zero, NtPath(_plan.To[d]), access, share, FILE_OPEN, options, 0, 0, out copy) != 0 ||
                    WindowsCopyId(copy) != destination ||
                    Create(IntPtr.Zero, NtPath(_plan.From[d]), access | DELETE, share, FILE_OPEN, options, 0, 0, out folder) != 0 ||
                    WindowsCopyId(folder) != original) return changed;

                // An empty directory can still own named streams. They were not copied.
                if (CheckStreams(d))
                {
                    long* data = stackalloc long[8];
                    int query = Native.NtQueryInformationFile(folder, out var io, data, 8 * sizeof(long), FileStreamInformation);
                    if (query != 0 && query != STATUS_BUFFER_OVERFLOW) return "The extra data stored with this folder could not be checked.";
                    if (query == STATUS_BUFFER_OVERFLOW || io.Information != IntPtr.Zero)
                        return "The extra data stored with this folder was not copied.";
                }
                int status = Unlink(folder, _plan.FolderAttributes[d]);
                if (status == 0) removed = true;
                return status == 0 || status == STATUS_DIRECTORY_NOT_EMPTY ? null : Message(status);
            }
            finally { Close(ref folder); Close(ref copy); }
        }

        // Retain a bounded number of pairs. The data stays protected until
        // cleanup. For the others record identities and compare again under new handles.
        // A short selection from a hard drive can stay locked through removal just like
        // a grouped flush. On longer lists reserve the handles for the larger files.
        bool KeepShortPairs => !_verify || _pendingMoves != null || _fromDisk && _plan.Files <= 512;
        int MaxRetained => _pendingMoves?.Length ?? (int)Math.Min(_plan.Files, KeepShortPairs ? 512 : 128);
        int _retained;
        Dictionary<long, int> _heldMoves;
        (IntPtr File, IntPtr Copy, long FileId, long CopyId)[] _pairs;
        (long File, long Copy)[][] _identities;

        void RememberMove(int d, int i, ref IntPtr file, ref IntPtr copy, bool retain)
        {
            long original = Native.FileIdOf(file), written = Native.FileIdOf(copy);
            if (retain && original != 0 && written != 0)
            {
                lock (_next)
                {
                    if (_retained < MaxRetained)
                    {
                        _pairs ??= new (IntPtr, IntPtr, long, long)[MaxRetained];
                        (_heldMoves ??= new Dictionary<long, int>(_pendingMoves?.Length ?? 0)).Add(CopyPlan.Key(_plan.PartOf[d], i), _retained);
                        _pairs[_retained] = (file, copy, original, written);
                        file = copy = IntPtr.Zero;
                        _retained++;
                        return;
                    }
                }
            }
            RememberIds(d, i, original, written);
        }

        void RememberIds(int d, int i, long original, long written)
        {
            int p = _plan.PartOf[d];
            var ids = _identities?[p];
            if (ids == null)
            {
                lock (_next)
                {
                    _identities ??= new (long, long)[_plan.Parts.Length][];
                    ids = _identities[p] ??= new (long, long)[_plan.Parts[p].Count];
                }
            }
            ids[i] = (original, written);
        }

        void ReleaseMoves()
        {
            if (_heldMoves == null) return;
            // A failed barrier, a skipped batch or an exception can leave pairs unclaimed.
            for (int i = 0; i < _retained; i++)
            {
                Close(ref _pairs[i].File);
                Close(ref _pairs[i].Copy);
            }
            _heldMoves = null;
        }

        // Keep Both can pick a number at creation or publication, after the listing. Only
        // those exceptional files need a separate name for verification or removal.
        void RememberNumber(int d, int i, string name)
        {
            if (!_o.Move && !_canVerifyAfter) return;
            lock (_next) (_plan.Numbered ??= new Dictionary<long, string>())[CopyPlan.Key(_plan.PartOf[d], i)] = name;
        }

        void VerifyAfter(CopyResult result, CopyProgress progress)
        {
            progress.VerifyFiles = Sum(Counter.Copied);
            if (progress.VerifyFiles == 0) return;
            progress.VerifyBytes = Sum(Counter.Written);
            long failedBefore = Sum(Counter.Failed);
            // A large-only copy can have several workers but no ordinary file batches.
            // Split even one folder across those workers for the second pass.
            _batchSize = (int)Math.Min(_batchSize, 1 + (progress.VerifyFiles - 1) / (4 * _workers.Length));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var held = _o.Pause?.Held ?? TimeSpan.Zero;
            progress.VerificationTime = () => _o.Pause?.Without(clock.Elapsed, held) ?? clock.Elapsed;
            progress.Phase = 4;
            VisitCopies(progress);
            clock.Stop();
            result.VerificationFailures = Sum(Counter.Failed) - failedBefore;
            if (_ct.IsCancellationRequested) return;
            if (progress.FilesChecked() != progress.VerifyFiles)
            {
                result.Failed++;
                result.VerificationFailures++;
                Problem(_plan.Target, "Verification did not reach every copy.");
            }
            else result.Verified = result.VerificationFailures == 0 && Sum(Counter.StreamsLost) == 0;
        }

        readonly object _later = new object();
        // What the last check asked for later added to the copy's result: taken back before it is asked again.
        long _laterFailed, _laterErrors;
        int _laterListed;

        // A check asked for once the run is done (CopyResult.CheckLater): the check after copying, by the run's workers,
        // whose buffers are made again as they go and freed after, with a stop of its own. What it finds goes into the
        // copy's own result. Stopped, or having found a copy not as it should be, it can be asked again (as TeraCopy lets
        // one verify again): what it found is taken back first, so nothing counts twice.
        bool CheckLater(CopyResult result, CancellationToken ct, CopyProgress progress)
        {
            lock (_later)
            {
                if (result.CheckLater == null) return true;
                result.Failed -= _laterFailed;
                result.ErrorCount -= _laterErrors;
                result.Errors.RemoveRange(result.Errors.Count - _laterListed, _laterListed);
                result.VerificationFailures = 0;
                _ct = ct;
                lock (_errors) { _errors.Clear(); _errorCount = 0; }
                foreach (var w in _workers) w.Checked = 0;
                progress.CheckAgain();
                progress.Current = this;
                long failed = Sum(Counter.Failed), before = result.Failed;
                using var calls = new StuckCalls(ct);
                using var caller = calls.Enter();
                _calls = calls;
                try { VerifyAfter(result, progress); }
                finally { foreach (var w in _workers) Free(w); }
                result.Checked = Sum(Counter.Checked);
                result.Failed += Sum(Counter.Failed) - failed;
                _laterFailed = result.Failed - before;
                lock (_errors)
                {
                    _laterListed = Math.Max(0, Math.Min(_errors.Count, 100 - result.Errors.Count));
                    result.Errors.AddRange(_errors.GetRange(0, _laterListed));
                    result.ErrorCount += _laterErrors = _errorCount;
                }
                if (ct.IsCancellationRequested) return false;
                if (result.VerificationFailures == 0) result.CheckLater = null;
                return true;
            }
        }

        // Both passes revisit the final published names, including priority batches
        // and Keep both. A copy never requests delete access or removes originals.
        void VisitCopies(CopyProgress verifying = null)
        {
            if (_o.Move != (verifying == null)) throw new InvalidOperationException();
            lock (_next) { _folder = _at = _leadCount = _issued = 0; }
            int limit = verifying == null && _pendingMoves != null && _localNvme ? Math.Min(16, Math.Max(8, _plan.Folders)) : 8;
            Each(w =>
            {
                Dictionary<string, long> from = null, to = null;
                try
                {
                    while ((verifying == null ? !CutShort : !_ct.IsCancellationRequested) && Next(_batchSize, out int folder, out int first, out int count))
                        VisitBatch(w, folder, first, count, verifying, ref from, ref to);
                }
                catch (OperationCanceledException) when (verifying != null && _ct.IsCancellationRequested) { }
                finally { Volatile.Write(ref w.Active, 0); w.Folder = -1; }
            }, limit);
        }

        // Reuse the space, never the identities: read the directory afresh for each batch.
        // Large or ambiguous listings fall back to checking each name under an open handle.
        static Dictionary<string, long> ListDirectoryIds(IntPtr folder, int expected, ref Dictionary<string, long> map)
        {
            const int cap = 8192, maxEntries = 512;
            if (expected > maxEntries) return null;
            if (map == null) map = new Dictionary<string, long>(Math.Max(16, expected), StringComparer.OrdinalIgnoreCase);
            else map.Clear();
            byte* buf = stackalloc byte[cap];
            int total = 0;
            byte restart = 1;
            for (;;)
            {
                int status = Native.NtQueryDirectoryFile(folder, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io,
                    buf, cap, Native.FileIdFullDirectoryInformation, 0, IntPtr.Zero, restart);
                restart = 0;
                if (status == Native.STATUS_NO_MORE_FILES || status == Native.STATUS_NO_SUCH_FILE) return map;
                if (status != 0 || (long)io.Information == 0) return null;
                for (byte* e = buf; ; )
                {
                    if (++total > maxEntries) return null;
                    uint next = *(uint*)e;
                    uint attr = *(uint*)(e + 56);
                    int chars = *(int*)(e + 60) / 2;
                    long fid = *(long*)(e + 72);
                    if ((attr & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) == 0 && fid != 0 && chars > 0)
                    {
                        string name = new string((char*)(e + 80), 0, chars);
                        int before = map.Count;
                        map[name] = fid;
                        if (map.Count == before) return null; // case-sensitive collision
                    }
                    if (next == 0) break;
                    e += next;
                }
            }
        }

        void VisitBatch(Worker w, int d, int first, int count, CopyProgress verifying,
            ref Dictionary<string, long> from, ref Dictionary<string, long> to)
        {
            var part = _plan.Parts[_plan.PartOf[d]];
            int copiedInBatch = 0;
            for (int i = first; i < first + count; i++)
                if (part.Result[i] == CopyPlan.Copied && ++copiedInBatch == 2) break;
            if (copiedInBatch == 0) return;
            if (_passStuck) lock (_kept) if (_stuck.Contains(-1 - d)) return;
            w.Folder = d;
            int opened = OpenCheckedFolder(_plan.From[d], _plan.SourceFolderIds?[d], out IntPtr source);
            IntPtr target = IntPtr.Zero;
            try
            {
                if (opened == 0) opened = OpenCheckedFolder(_plan.To[d], _targetFolderIds[d], out target);
                Dictionary<string, long> sourceIds = null, targetIds = null;
                if (verifying == null && opened == 0 && _heldMoves != null && copiedInBatch >= 2)
                {
                    sourceIds = ListDirectoryIds(source, _plan.Count[d], ref from);
                    if (sourceIds != null) targetIds = ListDirectoryIds(target, _plan.Count[d], ref to);
                }
                fixed (char* names = part.Names)
                    for (int i = first; i < first + count; i++)
                    {
                        if (part.Result[i] != CopyPlan.Copied) continue;
                        if (verifying != null)
                        {
                            _o.Pause?.Wait(_ct);
                            if (_ct.IsCancellationRequested) return;
                            Volatile.Write(ref w.Active, CopyPlan.Key(_plan.PartOf[d], i) + 1);
                        }
                        else
                        {
                            if (_late && Settled(d, i, _passStuck)) continue;
                            _o.Pause?.Wait(_ct);
                        }
                        string why = opened != 0 ? Message(opened) :
                            verifying == null && (_unsure || Overtime() && !Held(d, i)) ? StoppedBefore :
                            CheckPair(w, d, part, i, source, target, names + part.NameAt[i], sourceIds, targetIds);
                        if (verifying == null && why != null)
                        {
                            // Moved or not, never both: the copy goes again. (One it cannot do that with is said below.)
                            bool gone = false;
                            if (why == StoppedBefore && !CutShort && TakeBack(w, d, part, i, source, target, names + part.NameAt[i], out gone)) continue;
                            if (gone) why = null;
                            // (a call was cancelled: this is no reason, and RemoveOriginals comes back to it)
                            if (CutShort)
                            {
                                lock (_kept) _stuck.Add(opened != 0 ? -1 - d : CopyPlan.Key(_plan.PartOf[d], i));
                                return;
                            }
                        }
                        if (verifying != null)
                        {
                            Volatile.Write(ref w.Active, 0);
                            if (_ct.IsCancellationRequested) return;
                            verifying.CheckedFile();
                            _plan.Judged(_plan.PartOf[d], i, why == null);
                            verifying.FileVerified?.Invoke(_plan.PartOf[d], i, why == null);
                            if (why == null) continue;
                            w.Failed++;
                            Problem(CopyPlan.Join(_plan.To[d], _plan.NameThere(_plan.PartOf[d], i) ?? part.Name(i)), "Verification failed: " + why);
                            continue;
                        }
                        if (why == null) { part.Result[i] = CopyPlan.Moved; w.Removed++; continue; }
                        Keep(w, d, part, i, why);
                    }
            }
            finally { Close(ref target); Close(ref source); }
        }

        const string StoppedBefore = "the move was stopped before it could be compared again.";
        int _stopSeen;
#if TESTS
        internal static int GraceForTests = StuckCalls.First;
#else
        const int GraceForTests = StuckCalls.First;
#endif

        /// <summary>Stopped two seconds ago: no more pairs are read to finish their move.  Counted from the first look at the
        /// stop here, so that what was copied by then is still moved where that is soon done.</summary>
        bool Overtime()
        {
            if (!_ct.IsCancellationRequested) return false;
            int now = Environment.TickCount | 1, seen = Interlocked.CompareExchange(ref _stopSeen, now, 0);
            return _late || CutShort || now - (seen == 0 ? now : seen) >= GraceForTests;
        }

        /// <summary>A pair held since it was copied: it can still be moved without reading any of it.</summary>
        bool Held(int d, int i) => _heldMoves != null && _heldMoves.TryGetValue(CopyPlan.Key(_plan.PartOf[d], i), out int pair) &&
            _pairs[pair].File != IntPtr.Zero;

        /// <summary>Removes the copy of a file whose move a stop ended before the original could go: the file is then where
        /// it was, and nowhere else.  Only a copy made under a free name, still as this run left it, with the original held
        /// and as it was read.</summary>
        bool TakeBack(Worker w, int d, CopyPlan.Part part, int i, IntPtr source, IntPtr target, char* name, out bool gone)
        {
            gone = false;   // (the original: removing it can succeed in a call that was cancelled)
            const uint read = FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE;
            const uint options = FILE_NON_DIRECTORY_FILE | MoveOptions;
            if ((part.Flags[i] & CopyPlan.There) != 0 && ClashFor(part, i) != CopyClash.KeepBoth) return false;
            int chars = part.NameLength[i];
            string final = _plan.NameThere(_plan.PartOf[d], i);
            var ids = _identities?[_plan.PartOf[d]] is { } known ? known[i] : default;
            if (_heldMoves != null && _heldMoves.TryGetValue(CopyPlan.Key(_plan.PartOf[d], i), out int pair))
            {
                ids = (_pairs[pair].FileId, _pairs[pair].CopyId);
                Close(ref _pairs[pair].File);
                Close(ref _pairs[pair].Copy);
            }
            IntPtr file = IntPtr.Zero, copy = IntPtr.Zero;
            try
            {
                int status = Create(source, name, chars, read, Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out file);
                gone = status == STATUS_OBJECT_NAME_NOT_FOUND;
                if (status != 0 || !Query(file, out var info) || info.Size != part.Size[i] || info.Modified != part.Modified[i] ||
                    ids.File != 0 && Native.FileIdOf(file) != ids.File) return false;
                const uint remove = DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE;
                if ((final == null
                        ? Create(target, name, chars, remove, Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out copy)
                        : Create(target, final, remove, Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out copy)) != 0 ||
                    !Query(copy, out var there) || there.Size != info.Size ||
                    // (FAT keeps the time in steps of two seconds)
                    Math.Abs(there.Modified - info.Modified) > 2 * TimeSpan.TicksPerSecond ||
                    ids.Copy != 0 && Native.FileIdOf(copy) != ids.Copy ||
                    Unlink(copy, there.Attributes) != 0) return false;
            }
            finally { Close(ref copy); Close(ref file); }
            part.Result[i] = CopyPlan.Pending;
            w.Files--;
            w.Written -= part.Size[i];
            w.Bytes -= part.Size[i];
            return true;
        }

        // A move can finish copying long before it removes anything. Either name can
        // now refer to another file, even with the same length and last-write time.
        string CheckPair(Worker w, int d, CopyPlan.Part part, int i, IntPtr source, IntPtr target, char* name,
            Dictionary<string, long> sourceIds, Dictionary<string, long> targetIds)
        {
            const uint read = FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE;
            const uint options = FILE_NON_DIRECTORY_FILE | MoveOptions;
            int chars = part.NameLength[i];
            int p = _plan.PartOf[d];
            long key = CopyPlan.Key(p, i);
            string final = _plan.NameThere(_plan.PartOf[d], i);
            IntPtr file = IntPtr.Zero, copy = IntPtr.Zero;
            List<IntPtr> streams = null;
            bool held = false;
            long copyId = 0;
            try
            {
                int status;
                if (_heldMoves != null && _heldMoves.TryGetValue(key, out var pair))
                {
                    held = true;
                    // Each index belongs to exactly one removal worker. Keep the
                    // lookup immutable and transfer both handles to this scope.
                    long fileId;
                    (file, copy, fileId, copyId) = _pairs[pair];
                    _pairs[pair] = (IntPtr.Zero, IntPtr.Zero, fileId, copyId);
                    string leaf = sourceIds != null || targetIds != null ? new string(name, 0, chars) : null;
                    bool srcOk = sourceIds != null && sourceIds.TryGetValue(leaf, out long sId) && sId == fileId;
                    bool dstOk = targetIds != null && targetIds.TryGetValue(final ?? leaf, out long tId) && tId == copyId;
                    if ((!srcOk && !SameName(source, name, chars, null, file, fileId)) ||
                        (!dstOk && !SameName(target, name, chars, final, copy, copyId)))
                        return "the original or copy is no longer in its folder.";
                }
                else
                {
                    // Read through a storage provider, but only if the object behind it
                    // is the leaf itself. Never remove the target of a redirected name.
                    bool stored = (part.Attributes[i] & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                    bool link = (part.Flags[i] & CopyPlan.FileLink) != 0;
                    if (link && _o.Move) return "a link cannot be moved between drives.";
                    status = Create(source, name, chars, _o.Move ? read | DELETE : read, Native.FILE_SHARE_READ, FILE_OPEN,
                        stored ? options & ~FILE_OPEN_REPARSE_POINT : options, 0, 0, out file);
                    if (status != 0) return Message(status) + ".";
                    if (stored && !MatchesName(source, new string(name, 0, chars), WindowsCopyId(file), link))
                        return "the original was replaced.";
                    status = final == null
                        ? Create(target, name, chars, read, Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out copy)
                        : Create(target, final, read, Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out copy);
                    if (status != 0) return "the copy could not be protected from changes: " + Message(status) + ".";
                    if (_identities?[p] is { } ids &&
                        (ids[i].File != 0 && ids[i].File != Native.FileIdOf(file) ||
                         ids[i].Copy != 0 && (copyId = Native.FileIdOf(copy)) != ids[i].Copy))
                        return "the original or copy was replaced.";
                }
                if (!Query(file, out OpenInfo info) || !Query(copy, out OpenInfo there) ||
                    (there.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                    (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 &&
                        ((part.Attributes[i] & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0 || Redirects(file)) ||
                    info.Size != part.Size[i] || info.Modified != part.Modified[i] || there.Size != info.Size)
                    return "the original or its copy changed.";
                if (CheckStreams(d) && (status = HoldStreams(file, ref streams, marksOnly: !_streamsTo)) != 0 ||
                    _streamsTo && (status = HoldStreams(copy, ref streams)) != 0) return Message(status) + ".";
                if (!held && !SameData(w, file, copy, info.Size))
                    return _o.Move && Overtime() ? StoppedBefore : "the copy no longer matches the original.";
                if (streams != null && _streamsTo)
                {
                    string from = Organize.Organizer.Long(_plan.PathOf(d, part, i));
                    string to = Organize.Organizer.Long(CopyPlan.Join(_plan.To[d], final ?? part.Name(i)));
                    if (!Organize.OrganizeRun.SameContents(from, to, _o.Move ? CancellationToken.None : _ct, streamsOnly: true))
                        return "the extra data stored with the file no longer matches.";
                }
                if (!_o.Move) return null;
                if (_undo != null) _undo[p][i] = copyId != 0 ? new MoveStamp(copyId, there) : new MoveStamp(copy, there);
                status = Unlink(file, info.Attributes);
                return status == 0 ? null : Message(status) + ".";
            }
            catch (Exception ex) when (ex is IOException || ex is System.ComponentModel.Win32Exception || ex is UnauthorizedAccessException)
            { return ex.Message; }
            finally
            {
                Close(ref file);
                ReleaseGuard(ref copy, ref streams);
            }
        }

        static bool SameName(IntPtr folder, char* name, int chars, string alternate, IntPtr file, long expectedId = 0)
        {
            const uint access = FILE_READ_ATTRIBUTES | SYNCHRONIZE, options = FILE_NON_DIRECTORY_FILE | MoveOptions;
            int status = alternate == null
                ? Create(folder, name, chars, access, Native.FILE_SHARE_ALL, FILE_OPEN, options, 0, 0, out IntPtr current)
                : Create(folder, alternate, access, Native.FILE_SHARE_ALL, FILE_OPEN, options, 0, 0, out current);
            if (status != 0) return false;
            try
            {
                long id = expectedId != 0 ? expectedId : Native.FileIdOf(file);
                return id != 0 && Native.FileIdOf(current) == id;
            }
            finally { Close(ref current); }
        }

        bool SameData(Worker w, IntPtr file, IntPtr copy, long size)
        {
            if (size == 0) return true;
            int block = w.Pool != null ? w.Capacity : EnsureBuffer(w, size);
            // Unverified transfers normally reuse the same buffer. Never compare
            // a reopened source and destination through aliases of one buffer.
            if (w.Pool == null && w.Check == w.Data) w.Check = (byte*)Alloc(block);
            byte* a = w.Pool != null ? (byte*)w.Pool[0] : w.Data;
            byte* b = w.Pool != null ? (byte*)w.Pool[1] : w.Check;
            for (long offset = 0; offset < size; )
            {
                _o.Pause?.Wait(_ct);
                if (_ct.IsCancellationRequested && (!_o.Move || Overtime())) return false;
                int count = (int)Math.Min(size - offset, block);
                long at = offset;
                if (NtReadFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var read, a, (uint)count, &at, IntPtr.Zero) != 0 ||
                    (long)read.Information != count) return false;
                at = offset;
                if (NtReadFile(copy, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out read, b, (uint)count, &at, IntPtr.Zero) != 0 ||
                    (long)read.Information != count) return false;
                if (!Same(a, b, count)) return false;
                if (!_o.Move) w.Checked += count;
                offset += count;
            }
            return true;
        }

        // A mount point under a drive letter can be on a different volume. Open the
        // volume by its own stable name, never by stripping the folder from its path.
        internal static string FlushVolumeName(string root) =>
            VolumeInfo.IsLetterRoot(root) ? VolumeInfo.VolumeName(char.ToUpperInvariant(root[0])) : null;

        // A child folder can redirect to another volume even when the root is ordinary.
        // Check the handle used for relative creates. Fall back for this and subsequent
        // batches if a single volume flush cannot be relied on to cover their writes.
        void CheckFlushVolume(IntPtr folder)
        {
            if (!_flushEach && !OnFlushVolume(folder, _flushVolume)) _flushEach = true;
        }

        internal static bool OnFlushVolume(IntPtr folder, string volume)
        {
            if (string.IsNullOrEmpty(volume)) return false;
            const uint VolumeNameGuid = 1, FileNameOpened = 8;
            using var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle(folder, false);
            string path = Native.FinalPath(handle, VolumeNameGuid | FileNameOpened);
            return path != null && path.Length > volume.Length && path[volume.Length] == '\\' &&
                path.StartsWith(volume, StringComparison.OrdinalIgnoreCase);
        }

        bool _directMarker;
        volatile bool _usedNoSync;

        // Flush the entire volume when permitted. Otherwise every file has had its own flush: a full one,
        // or one that did not wait for the drive's cache (_usedNoSync) on this volume, which the marker's
        // full flush below covers. The marker checks that the destination still accepts writes.
        string Barrier()
        {
#if TESTS
            if (_o.FailFlush) return "The drive could not finish writing the copies.";
            if (_o.Confirming?.Invoke() is string said) return said;
#endif
            if (_volume != IntPtr.Zero)
            {
                // the whole drive: every file's data, also of the small ones that live in its index
                int all = NtFlushBuffersFile(_volume, out _);
                return all == 0 ? null : Message(all);
            }
            // A one-byte check can live in the NTFS file record. A full block
            // lets an eligible local drive confirm the write directly, followed
            // immediately by NtFlushBuffersFile for full NTFS + hardware sync.
            const uint normal = FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE;
            string path = NtPath(CopyPlan.Join(_plan.Target, TempName()));
            bool direct = _directMarker;
            int Open(uint options, out IntPtr handle) => Create(IntPtr.Zero, path, FILE_WRITE_DATA | DELETE | SYNCHRONIZE,
                0, FILE_CREATE, options, Native.FILE_ATTRIBUTE_HIDDEN, 0, out handle);
            int status = Open(direct ? normal | FILE_NO_INTERMEDIATE_BUFFERING : normal, out IntPtr file);
            if (direct && CannotWriteDirect(status))
            {
                direct = false;
                status = Open(normal, out file);
            }
            if (status != 0) return Message(status);
            IntPtr block = IntPtr.Zero;
            try
            {
                if (_usedNoSync && !OnFlushVolume(file, _flushVolume))
                    return "The destination drive was changed before everything was written to it.";
                byte mark = 1;
                long at = 0;
                uint size = 1;
                if (direct)
                {
                    block = Alloc(Sector); // A fresh zeroed page, never a buffer containing file data.
                    *(byte*)block = mark;
                    size = Sector;
                }
                status = NtWriteFile(file, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io,
                    direct ? (byte*)block : &mark, size, &at, IntPtr.Zero);
#if TESTS
                _o.MarkerBytes = size;
                if (_o.ShortMarker) io.Information = (IntPtr)(size - 1);
#endif
                if (status == 0 && (long)io.Information != size) return "The drive did not finish writing the check file.";
                IntPtr flush = file;
#if TESTS
                if (_o.FailMarkerFlush) flush = IntPtr.Zero;
#endif
                if (status == 0) status = NtFlushBuffersFile(flush, out _);
                return status == 0 ? null : Message(status);
            }
            finally
            {
                if (block != IntPtr.Zero) Native.VirtualFree(block, UIntPtr.Zero, Native.MEM_RELEASE);
                Unlink(file, 0);
                Native.NtClose(file);
            }
        }
    }
}
