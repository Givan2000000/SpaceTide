using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed class CopyOptions
    {
        /// <summary>Move originals after a successful copy. Wait for the destination by default.</summary>
        internal bool Move;
        internal bool RecordUndo;
        /// <summary>Read back and compare the data. An explicit verification request takes precedence.</summary>
        internal bool Verify;
        /// <summary>Only set after opting out in Settings. Moves otherwise verify by default.</summary>
        internal bool SkipMoveVerification;
        /// <summary>Separate opt-in for new, direct, unverified moves between fixed NTFS drives.</summary>
        internal bool SkipMoveFlush;
        /// <summary>Maximum simultaneous file jobs across both queues. Zero selects automatically.</summary>
        internal int FileLimit;
        /// <summary>Opt in to Windows finishing new, large NVMe writes after the copy returns.</summary>
        internal bool AllowWriteBehind;
        internal bool SourcePrepared;
        internal Func<CopyConflict, CancellationToken, ConflictChoice> Review;
        /// <summary>Opt in to publishing a new direct copy without waiting for a full drive flush.</summary>
        internal bool NameAtOnce;
        /// <summary>A copy says it is done once the drive has stored every file of it, whatever drive that is.</summary>
        internal bool WaitForDrive;
        /// <summary>A copy that is not checked keeps what its check needs, for one asked for once it is done
        /// (<see cref="CopyResult.CheckLater"/>).</summary>
        internal bool KeepForCheck;
#if NATIVE_PASTE || TESTS
        /// <summary>The destination's drive, asked ahead by the caller while it listed the items. Used when it was
        /// asked for the plan's own destination, and asked here otherwise.</summary>
        internal VolumeAhead TargetVolume;
#endif
#if NATIVE_PASTE
        internal VolumeAhead SourceVolume;
#endif
        internal WorkPause Pause;
        internal int ReadDepth { get; set; }   // 0: automatic. Benchmarks can force a fixed depth.
        /// <summary>The picked items, when each can be held back or taken off while the run goes on.</summary>
        internal CopyItems Items;
        // ---- what the tests and --bench-copy set, to compare ways; the page leaves them as they are
        /// <summary>How many files are copied at once (0: as the drives suggest), and how many large ones (-1: likewise).</summary>
        internal int Threads { get; set; }
        internal int LargeAtOnce { get; set; } = -1;
#if TESTS && NATIVE_PASTE
        /// <summary>Benchmarks only: the block of a large file's pipeline in bytes, and how many blocks it holds.</summary>
        internal int LargeChunk { get; set; }
        internal int LargeBuffers { get; set; }
        internal int FirstChunk { get; set; }
        internal bool StaggerFirst { get; set; }
        internal bool NoNativeReader { get; set; }
#endif
        /// <summary>Everything through Windows' file cache, as other copiers do it.</summary>
        internal bool Cached { get; set; }
        /// <summary>From what size a file that is not read back is written past the cache (0: as usual).</summary>
        internal long DirectFrom { get; set; }
#if TESTS
        internal bool NoDestinationStreams, FailFlush, ForceFileFlush, ShortMarker, TimeSteps;
        internal bool ForceColdSource, FailMarkerFlush;
        internal bool? MoveGroupRoom;
        /// <summary>A file is written by one thread, in order.</summary>
        internal bool NoSpread;
        /// <summary>Simulate a checker failing to start after a read has been submitted.</summary>
        internal Action BeforeLargeCheck { get; set; }
        /// <summary>The drive refuses to let several threads write a file.</summary>
        internal bool RefuseSpread;
        /// <summary>How much a copy may bring into Windows' memory; -1: as much as this PC has room for.</summary>
        internal long MemoryShare = -1;
        /// <summary>Up to how many files of a selection are each written by several threads (0: as the app does).</summary>
        internal int SpreadUpTo;
        /// <summary>The files are read as from a hard drive, whatever drive they are on.</summary>
        internal bool DiskSource;
        /// <summary>Exercise specific block boundaries independently of the scratch drive.</summary>
        internal bool? SeekPenalty { get; set; }
        /// <summary>With <see cref="DiskSource"/>: the drive is slow to say where a file lies, as one whose index
        /// is not in memory is.</summary>
        internal bool SlowIndex;
        /// <summary>The drives are treated as removable or on USB, whatever they are.</summary>
        internal bool Removable;
        /// <summary>The target is treated as one that can be unplugged, and otherwise as what it is.</summary>
        internal bool CanUnplug;
        /// <summary>With <see cref="Removable"/>: the target is a disk on USB (an SSD in an enclosure, a hard
        /// drive), not a stick.</summary>
        internal bool UsbDisk;
        internal uint MarkerBytes;
        internal int QueuedWrites;
        internal Action BeforeRemoval, BeforeVerifyAfter;
        internal Func<string> Confirming;     // the drive's answer whether the copies of a move are on it
        internal Action CheckingSafety;       // on the thread that makes the full check of what a move takes away
#endif
    }

    /// <summary>What a run is doing, for the window: read at any time from another thread.</summary>
    internal sealed class CopyProgress
    {
        /// <summary>0: listing, 1: copying, 2: finishing, 3: removing the originals, 4: checking finished copies.</summary>
        internal volatile int Phase;
        // A check started after the copy can have its own progress display.
        // It follows the workers without changing the transfer totals on it.
        internal volatile CopyRun Transfer, Current;
        internal long Bytes() => Transfer?.Sum(CopyRun.Counter.Bytes) ?? 0;
        internal long Files() => Transfer?.Sum(CopyRun.Counter.Reported) ?? 0;
        internal long Checked() => Current?.Sum(CopyRun.Counter.Checked) ?? 0;
        internal long Removed() => Transfer?.Sum(CopyRun.Counter.Removed) ?? 0;
        internal string Folder() => Transfer?.ActiveFolder();

        /// <summary>What the files of items taken off hold: not to be copied after all.</summary>
        internal long Dropped() => Transfer?.Sum(CopyRun.Counter.Dropped) ?? 0;
        /// <summary>Items being worked on right now and the bytes written so far. The caller can reuse its own table.</summary>
        internal Dictionary<int, long> InFlight(Dictionary<int, long> into = null)
        {
            if (into == null) into = new Dictionary<int, long>();
            else into.Clear();
            Transfer?.InFlight(into);
            return into;
        }
        /// <summary>The files being worked on right now, each by its folder and its place in the plan (<see cref="CopyPlan.Key"/>),
        /// written into the array given: how many.  A folder and a place read at the moment a worker moves on can belong to
        /// two files: check that the place is in the folder. The heading keeps its file while it is active.
        /// When the list is hidden only the heading's file is needed (no array).</summary>
        internal (int Count, long File) Working((int Folder, long Key)[] into, long previous)
        {
            var run = Current;
            return run == null ? (0, -1L) : run.Working(into, previous);
        }
        internal long VerifyFiles, VerifyBytes;
        long _filesChecked;
        internal long FilesChecked() => Interlocked.Read(ref _filesChecked);
        internal void CheckedFile() => Interlocked.Increment(ref _filesChecked);
        internal Func<TimeSpan> VerificationTime;
        /// <summary>What the check after copying found for one file, by its part of the plan and its place there: the
        /// same or not. Called at once by the threads that check; null when nothing asks.</summary>
        internal Action<int, int, bool> FileVerified;
        /// <summary>A check asked for once the run is done (<see cref="CopyResult.CheckLater"/>) counts from none.</summary>
        internal void CheckAgain() => Interlocked.Exchange(ref _filesChecked, 0);

        // A last click either belongs to this job or loses to the worker closing the option.
        int _verifyAfter;
        internal bool CanChooseVerification => Volatile.Read(ref _verifyAfter) >= 0;
        internal bool SetVerifyAfter(bool value)
        {
            int state;
            do
            {
                state = Volatile.Read(ref _verifyAfter);
                if (state < 0) return false;
            } while (Interlocked.CompareExchange(ref _verifyAfter, value ? 1 : 0, state) != state);
            return true;
        }
        internal bool CloseVerificationChoice() => Interlocked.Exchange(ref _verifyAfter, -1) == 1;
        /// <summary>
        /// Whether a copy that is to be checked checks each file as it is copied (<see cref="CopyOptions.Verify"/>): where it
        /// replaces files, so that an old one goes only once the new one is good. The others are checked once all of them are
        /// copied: they are there sooner, and the check can still be left out until then.
        /// </summary>
        internal bool ChecksEach(bool replaces) => replaces && ToBeChecked && CloseVerificationChoice();
        /// <summary>Its copies are to be checked, as chosen until now.</summary>
        internal bool ToBeChecked => Volatile.Read(ref _verifyAfter) == 1;
    }

    internal sealed class CopyResult
    {
        /// <summary>Files copied; files moved within their drive; originals removed after their copy; originals left
        /// although they were copied.</summary>
        internal long Files, Moved, Removed, Kept, VerificationFailures;
        // Indexed by plan folder. A merge can create or remove empty directories too.
        internal bool[] NewFolders, GoneFolders;
        internal int[] Made;   // (2 for one that is there)
        /// <summary>Of the originals left, those a stop left.</summary>
        internal long KeptByStop;
        /// <summary>Of the originals left, those Windows did not let go for lack of rights.</summary>
        internal long KeptLocked;
        internal long Bytes, Checked, Skipped, Failed, FoldersMade, FoldersMoved, FoldersRemoved, DatesLeft, StreamsLost,
            LinksCopied, LinksLeft;
        internal bool Stopped, Move, Verified, Buffered, SkippedMoveFlush;
        /// <summary>Stopped, and a drive or server it waited for did not answer.</summary>
        internal bool NoAnswer;
        /// <summary>Files written through Windows' memory (the copy finished early): <see cref="WriteCheck"/> sends them to
        /// the drive once the copy has said it is done.</summary>
        internal List<string> Unconfirmed;
        /// <summary>On a hard drive, or one outside the PC, how many of them it is sent at once; 0 for any other drive.</summary>
        internal int DiskSenders;
        /// <summary>Files left where they are because their item was taken off while the run went on.</summary>
        internal long TakenOff;
        long _takenAgain;   // of those, the ones another run after it takes on
        internal string UndoKey;
        /// <summary>A move that keeps an undo record where it can, and this one could not be written.</summary>
        internal bool UndoNotSaved;
        internal bool UndoDisabled;
        /// <summary>A copy done and not checked, run with <see cref="CopyOptions.KeepForCheck"/>: checks its copies now,
        /// as the check after copying does, and says what it found in this result (Verified, Failed, Errors). True once
        /// it has checked them all; then it is null, unless it found a copy not as it should be. Stopped, or after that, it
        /// can be asked again. It holds the run and its plan: let it go with the window or the row that offers it.</summary>
        internal Func<CancellationToken, CopyProgress, bool> CheckLater;
        internal TimeSpan Copying, Finishing;
        /// <summary>The first hundred of what went wrong, each a path, a line break and why; and how many there were.</summary>
        internal List<string> Errors = new List<string>();
        internal long ErrorCount;
        internal int Workers, LargeAtOnce;

        /// <summary>The same with what another run did of the rest: what that one left is all that is left.</summary>
        internal CopyResult And(CopyPlan.Report report)
        {
            var both = (CopyResult)MemberwiseClone();
            var more = report.Did;
            both.Files += more.Files - report.Again;
            both.Bytes += Math.Max(0, more.Bytes - report.AgainBytes);
            both.Moved += more.Moved;
            both.Removed += more.Removed;
            both.Checked += more.Checked;
            both.Skipped += more.Skipped;
            both.TakenOff += more.TakenOff - _takenAgain;
            both._takenAgain = report.Left.ByHand;
            both.FoldersMoved += more.FoldersMoved;
            both.DatesLeft += more.DatesLeft;
            both.StreamsLost += more.StreamsLost;
            both.LinksLeft = Math.Max(LinksLeft, more.LinksLeft);   // (it came by the same ones)
            both.Verified &= more.Verified;
            (both.Failed, both.Kept, both.KeptLocked, both.KeptByStop, both.VerificationFailures) = (more.Failed, more.Kept, more.KeptLocked, more.KeptByStop, more.VerificationFailures);
            (both.Errors, both.ErrorCount, both.Stopped, both.NoAnswer) = (more.Errors, more.ErrorCount, more.Stopped, more.NoAnswer);
            return both;
        }
#if TESTS
        internal string How;
        internal int LeadingBatches, GroupedFlushes;
        internal bool RotatedBatches;
        /// <summary>Files the drive had stored before the copy said it was done.</summary>
        internal int Waited;
        internal long RingBytes, DepthChanges, StreamBytes, TransferBufferBytes;
        internal string Spent;
#endif
    }

    /// <summary>
    /// Copies a plan.  Small files go many at once: each is opened by name inside its open folder, read in one
    /// piece, written in one piece past Windows' cache, read back from the drive through the same handle and compared
    /// (<c>CopyRun.Files.cs</c>).  Large files are read, written and read back at the same time, each on a thread of
    /// its own (<c>CopyRun.Large.cs</c>).  A file stored in a way of its own is handed to Windows' copy and compared
    /// after (<c>CopyRun.Special.cs</c>).  A move within one drive copies nothing, and a move to another drive removes
    /// an original only after the requested checks and the destination flush (<c>CopyRun.Move.cs</c>).
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed unsafe partial class CopyRun
    {
        /// <summary>From this size a file is read, written and checked at the same time, by threads of its own.</summary>
        internal const long LargeFrom = 32L << 20;
        const int Batch = 128;
        internal const int Sector = 4096;

        // A direct write can cost a whole cluster for a file that would fit in its
        // NTFS record. Allow direct writes after one full batch alongside
        // large streams, or four batches otherwise. Cap extra clusters at
        // 1/256 of the ordinary payload, excluding the large files.
        internal static bool DirectTinyFiles(CopyPlan plan, uint cluster, int threshold) =>
            plan.Files - plan.LargeFiles >= (plan.LargeFiles > 0 ? Batch : 4 * Batch) && plan.TinyFiles > 0 &&
            threshold > 0 && threshold <= CopyPlan.TinyLimit && cluster == Sector &&
            plan.TinyFiles <= (plan.Bytes - plan.LargeBytes) / (256L * Sector);

        // With a long stream to overlap, keep the short-file checks supplied. When
        // short files dominate, a deeper queue costs more seeks than it saves.
        internal static bool ParallelDiskMove(CopyPlan plan, bool verify) =>
            verify && plan.LargeBytes > plan.Bytes - plan.LargeBytes;

        internal static bool MixedDiskSource(VolumeInfo source, string targetRoot) =>
            source.Kind == DriveKind.Fixed && source.IsNtfs && source.SeekPenalty == true &&
            (source.BusType == "SATA" || source.BusType == "ATA" || source.BusType == "SAS") &&
            !string.Equals(source.Root, targetRoot, StringComparison.OrdinalIgnoreCase);

        const uint OwnWay = Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_ENCRYPTED | Native.FILE_ATTRIBUTE_COMPRESSED |
            Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_OFFLINE | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN |
            Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
        /// <summary>How the name of a copy that is not finished ends.</summary>
        internal const string PartEnding = ".spacetide-part";

        readonly CopyPlan _plan;
        readonly CopyOptions _o;
        CancellationToken _ct;   // a check asked for later has its own (CheckLater)
        StuckCalls _calls;       // ... and its own of these
        // Stopped, and a call that did not come back was cancelled: what failed with it is not a failure of the file, and
        // nothing more is asked of that drive.
        bool CutShort => _ct.IsCancellationRequested && _calls.NoAnswer;
        readonly bool _verify, _canVerifyAfter;
        bool _skipMoveFlush;
        readonly (ulong, ulong, ulong)?[] _targetFolderIds;
        (ulong, ulong, ulong)? _rootId;
        readonly int[] _made;            // per folder: 0 not yet, 1 being made, 2 there, 3 could not be made
        readonly bool[] _new, _dated, _ownWay;   // made by this run; given the dates of its original; its files are stored in a way of its own (compressed, encrypted)
        readonly List<string> _errors = new List<string>();
        long _errorCount;
        Worker[] _workers;
        CopyQueue<LargeJob> _large;

        // what the drive written to can do
        bool _networkTarget, _localUpload;
        bool _localNvme, _directAligned;
        bool _cachedSource;    // reuse resident pages on large transfers within the same NVMe volume
        // For ordinary files, stop probing the cache after the first miss.
        long _probeAbove = long.MaxValue;
        volatile bool _diskCold;
        bool _finishEarly;
        bool _waits;           // a copy that is done once the drive has stored it: WaitForDrive confirms its files at the end
        bool _sendsApart;      // ... and that drive can be sent a file's data and its entry apart
        bool _writeBehind;     // only new copies of 1 MiB or more, never a replacement, a move or a read-only file
        bool _direct;          // files are written past Windows' cache
        long _directFrom;      // ... from this size on
        int _tiny;             // a file smaller than this lives in the drive's index, if it is written through the cache
        uint _cluster = 4096;
        bool _streamsTo;       // data beside a file's own (named streams) can be kept
        volatile bool _flushEach;   // a move without a matching volume handle must flush each file separately
        string _flushVolume;
        System.Threading.Tasks.Task<string> _safetyTask;
        CancellationTokenSource _stop;   // the run's own stop: a question's answer, or the full check's refusal
        bool _fat32, _spinning, _holdReplacement;
        IntPtr _volume;        // a move: the drive written to, opened to send all it holds to the disk at the end
        int _block = 1 << 20;  // one read and one write for a file up to this size
        // Read in disk order, also within a hard drive when Windows buffers the writes.
        bool _fromDisk, _mixedDiskMove;
        // Most runs have no exceptions. Only a confirmed lack of named streams
        // can exempt a source. Populate once before starting the workers.
        bool[] _noStreams;
        bool CheckStreams(int folder) => _noStreams == null || !_noStreams[_plan.Root[folder]];

        sealed class Worker
        {
            internal byte* Data, Check;
            internal int Capacity;
            internal long Files, Moved, Bytes, Written, Checked, Skipped, Failed, Removed, Kept, KeptByStop, KeptLocked, DatesLeft, StreamsLost, LinksCopied;
            internal bool Buffered;
            internal long EarlyMoves;
            internal long Dropped, DroppedBytes;   // files of items taken off, and what they hold
            internal long Before = -1;             // what the worker had written when its large file began
            internal bool Off;                     // the large file being copied ended: its item was taken off
            internal volatile int Folder = -1;
            internal long Active; // atomic part/index pair plus one, zero while idle
            internal ulong[] Hashes;
            internal IntPtr[] Pool;        // a large-file thread's buffers
            internal long Pooled;         // and what they take
#if TESTS
            /// <summary>Where a small file's time went, in the stopwatch's ticks: opening it, making its copy, the
            /// data, what comes after, closing the copy, closing the file.</summary>
            internal long RingBytes, DepthChanges, StreamBytes, TransferBufferBytes;
            internal long[] Spent;
            internal long TimedFiles;
#if NATIVE_PASTE
            internal string ReadMode;
#endif
#endif
        }

        // Write checks follow the order in which the workers reserved places.
        // A large file reserves its place on completion, an ordinary file on creation.
        internal struct WriteOrder
        {
            List<string> _paths;
            int _next;

            internal int Reserve() => checked(Interlocked.Increment(ref _next) - 1);

            internal void Record(int index, string path)
            {
                if (path == null) return;
                var paths = Volatile.Read(ref _paths);
                if (paths == null)
                {
                    var first = new List<string>();
                    paths = Interlocked.CompareExchange(ref _paths, first, null) ?? first;
                }
                lock (paths)
                {
                    while (paths.Count < index) paths.Add(null);
                    if (index == paths.Count) paths.Add(path);
                    else paths[index] = path;
                }
            }

            // Called after all workers have returned. A failed write can leave a gap.
            internal List<string> Finish()
            {
                _paths?.RemoveAll(path => path == null);
                return _paths;
            }
        }
        WriteOrder _writeOrder;
        long _bufferedFrom;    // from what size a new file of a copy that finishes early goes through Windows' memory

        struct LargeJob
        {
            internal int Folder, Index;
            internal CopyPlan.Part Part;
        }

        CopyRun(CopyPlan plan, CopyOptions options, CancellationToken ct, CopyProgress progress)
        {
            _plan = plan;
            _o = options;
            _ct = ct;
            _verify = options.Verify || (options.Move && !options.SkipMoveVerification);
            _canVerifyAfter = progress != null && !options.Move && !_verify;
            _targetFolderIds = new (ulong, ulong, ulong)?[plan.Folders];
            _made = new int[plan.Folders];
            _new = new bool[plan.Folders];
            _dated = new bool[plan.Folders];
            _ownWay = new bool[plan.Folders];
        }

        /// <summary>Null, or why the drive a plan goes to cannot take it.</summary>
        internal static string NoRoom(CopyPlan plan)
        {
            if (plan.Room <= 0) return null;
            string there = plan.Target;
            while (there != null && !Directory.Exists(there)) there = Path.GetDirectoryName(there);
            if (there == null || !Native.GetDiskFreeSpaceExW(there, out ulong free, out _, out _)) return null;
            return (long)Math.Min(free, long.MaxValue) >= plan.Room ? null
                : "This needs " + Format.Bytes(plan.Room) + ", but only " + Format.Bytes((long)free) + " is free on the destination drive.";
        }

        /// <summary>Copies (or moves) everything in the plan.  Returns when it is done or stopped; what could not be
        /// copied is in the result, and never stops the rest.</summary>
        internal static CopyResult Run(CopyPlan plan, CopyOptions options, CancellationToken ct, CopyProgress progress = null)
        {
            if (options.Move != plan.Move) throw new ArgumentException("The plan was made for the other of copy and move.");
            ct.ThrowIfCancellationRequested();
            if (plan.Rules != IgnoredPaths.Current)
                throw new IOException("The ignore list changed. Review the items and try again.");
            bool review = plan.Clash == CopyClash.Review && plan.Replaced != 0;
            if (review && options.Review == null) throw new ArgumentException("A replacement decision is required.");
            using var stop = review || plan.DeferredSafety != null ? CancellationTokenSource.CreateLinkedTokenSource(ct) : null;
            if (stop != null) ct = stop.Token;
            return StuckCalls.Guard(ct, calls => Run(plan, options, stop, ct, progress, calls));
        }

        static CopyResult Run(CopyPlan plan, CopyOptions options, CancellationTokenSource stop, CancellationToken ct, CopyProgress progress,
            StuckCalls calls)
        {
            VolumeInfo target = null, firstSourceVolume = null;
            string firstRoot = null;
#if NATIVE_PASTE || TESTS
            // Resolve the first source while the destination probe is in flight.
            // Only the drive hints use this answer. All protection checks still run.
            if (!options.Move && options.TargetVolume != null && plan.Folders > 0)
                firstRoot = VolumeInfo.GetVolumeRoot(plan.From[0]);
            target = options.TargetVolume?.For(plan.Target, ct);
#endif
#if NATIVE_PASTE
            if (options.SourceVolume != null && plan.Folders > 0)
            {
                firstSourceVolume = options.SourceVolume.For(plan.From[0], ct);
                if (firstSourceVolume == null && (plan.FolderFlags[0] & CopyPlan.FolderLoose) != 0)
                    firstSourceVolume = options.SourceVolume.ReadyForRoot(Path.GetPathRoot(plan.From[0]));
            }
#endif
            // Recover can start while we list files or wait for an overwrite decision.
            if (target != null ? AppData.IsHeldRoot(target.Root) : AppData.IsHeld(plan.Target))
                throw new IOException("Recover is searching that drive. Choose a different destination or finish recovery first.");
            string[] sourceRoots = null;
            if (options.Move)
            {
                HashSet<string> checkedRoots = null;
                Dictionary<string, string> parentRoots = null;
                for (int d = 0; d < plan.Roots; d++)
                {
                    if ((plan.FolderFlags[d] & CopyPlan.FolderSame) != 0) continue;
                    string root = SourceFolderRoot(plan, d, ref parentRoots);
                    if (plan.Roots == 1) firstRoot = root;
                    else
                    {
                        (sourceRoots ??= new string[plan.Roots])[d] = root;
                        if (!(checkedRoots ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(root)) continue;
                    }
                    if (AppData.IsHeldRoot(root))
                        throw new IOException("Recover is searching a drive these items are on. Finish recovery before moving them.");
                }
            }
            bool review = plan.Clash == CopyClash.Review && plan.Replaced != 0;
            var run = new CopyRun(plan, options, ct, progress) { _stop = stop, _calls = calls };
            var result = new CopyResult { NewFolders = run._new, Made = run._made, GoneFolders = plan.Gone = options.Move ? new bool[plan.Folders] : null,
                Move = options.Move, Verified = run._verify, LinksLeft = plan.LinksLeft,
                UndoDisabled = options.Move && !options.RecordUndo };
            var watch = Stopwatch.StartNew();
            Directory.CreateDirectory(Organize.Organizer.Long(plan.Target));
            run._rootId = plan.TargetId;
            if (plan.Folders == 1 && (plan.FolderFlags[0] & CopyPlan.FolderLoose) != 0)
                run._rootId = plan.ListedTargetIds?[0];
            if (run._rootId == null)
            {
                // A destination absent during planning must not have turned into a junction.
                int status = OpenFolder(plan.Target, out var root, noFollow: true);
                if (status != 0) throw new IOException(Message(status) + "\n" + plan.Target);
                try
                {
                    if (!Query(root, out var info) || (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && Redirects(root))
                        throw new IOException(Message(FolderChanged) + "\n" + plan.Target);
                    run._rootId = WindowsCopyId(root);
                }
                finally { Close(ref root); }
            }
            Stage(33);
            run.Learn(result, target, firstRoot, sourceRoots, firstSourceVolume);
            using var treeSlot = run._treeSlot;
            Stage(34);
            if (progress != null)
            {
                progress.Current = progress.Transfer = run;
                progress.Phase = 1;
            }
            bool stored = false;
            try
            {
                if (options.Move) run.MoveWhole(result);
                if (review) run.CopyWithQuestions(result, stop);
                else run.CopyAll(result);
                if (options.Move && run.CutShort && (run._pendingCount != 0 || run.Sum(Counter.Copied) != 0)) run.AskAgain();
                if (run._pendingCount != 0 && (!run._flushedMoves || run._ct.IsCancellationRequested)) run.FlushMoves();
                Stage(35);
                result.Copying = watch.Elapsed;
                watch.Restart();
                if (progress != null) progress.Phase = 2;
                run.Finish(result, progress);
                stored = run._waits && run.WaitForDrive(result);
#if TESTS
                options.BeforeVerifyAfter?.Invoke();
#endif
                if (run._canVerifyAfter && progress.CloseVerificationChoice() && !ct.IsCancellationRequested)
                    run.VerifyAfter(result, progress);
                Stage(36);
            }
            finally
            {
                run._safetyTask?.GetAwaiter().GetResult();
                run._undoTask?.GetAwaiter().GetResult();
                foreach (var w in run._workers) run.Free(w);
                if (options.Move)
                {
                    run.ClosePending();
                    run.ReleaseMoves();
                }
                Close(ref run._volume);
                result.Finishing = watch.Elapsed;
                Stage(37);
            }
            if (!stored) result.Unconfirmed = run._writeOrder.Finish();
#if TESTS
            long measured = 0;
#endif
            foreach (var w in run._workers)
            {
                result.Buffered |= w.Buffered;
                result.Files += w.Files; result.Moved += w.Moved; result.Bytes += w.Written; result.Checked += w.Checked;
                result.Skipped += w.Skipped; result.Failed += w.Failed; result.Removed += w.Removed; result.Kept += w.Kept;
                result.KeptByStop += w.KeptByStop; result.KeptLocked += w.KeptLocked;
                result.TakenOff += w.Dropped;
                result.DatesLeft += w.DatesLeft; result.StreamsLost += w.StreamsLost; result.LinksCopied += w.LinksCopied;
#if TESTS
                result.RingBytes += w.RingBytes;
                result.DepthChanges += w.DepthChanges;
                result.StreamBytes += w.StreamBytes;
                result.TransferBufferBytes += w.TransferBufferBytes;
                if (options.TimeSteps) measured += w.TimedFiles;
#endif
            }
#if TESTS
#if NATIVE_PASTE
            if (options.TimeSteps && result.LargeAtOnce > 0)
                result.How += $", large files in {run._largeChunk >> 10} KiB blocks, {(run._trimDirectPair ? "2 direct or 3 cached" : run._largeBuffers.ToString())} held" +
                    (run._cachedSource ? ", source through the cache" : "");
#endif
            if (options.TimeSteps && run._queueBlocks > 0)
            {
                double ms = 1000.0 / Stopwatch.Frequency;
                result.How += FormattableString.Invariant($", {run._queueBlocks} queued blocks, submitting reads {run._submitTicks * ms:F3} ms, waiting for reads {run._waitTicks * ms:F3} ms, writing {run._writeTicks * ms:F3} ms");
            }
            if (options.TimeSteps && run._fromDisk) result.How += ", " + run.Placed + " files placed";
            result.GroupedFlushes = run._pendingCount;
            // Only the small-file path collects these six steps.
            if (measured > 0)
            {
                var spent = new long[6];
                foreach (var w in run._workers)
                    for (int k = 0; k < 6; k++) spent[k] += w.Spent[k];
                var names = new[] { "open", "make", "data", "after", "close copy", "close" };
                var text = new System.Text.StringBuilder();
                for (int k = 0; k < 6; k++)
                    text.Append(k == 0 ? "" : ", ").Append(names[k]).Append(' ')
                        // (invariant: the user's number format is not loaded for a figure only developers read)
                        .Append((spent[k] * 1e6 / Stopwatch.Frequency / measured).ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
                result.Spent = text.Append(" (microseconds per small file on its thread, samples ")
                    .Append(measured.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(')').ToString();
            }
#endif
            result.Failed += plan.UnreadCount;
            result.Errors.AddRange(plan.Unread);
            foreach (string error in run._errors)
                if (result.Errors.Count < 100) result.Errors.Add(error);
            result.ErrorCount = plan.UnreadCount + run._errorCount;
            // (a refusal of the full check stops the run too, but it is reported as what it is, not as a stop)
            result.Stopped = ct.IsCancellationRequested && run._safetyTask?.Result == null;
            result.NoAnswer = result.Stopped && calls.NoAnswer;
            if (run._undo != null && run._undoTask == null) run.SaveUndo(result);
            result.UndoNotSaved |= run._undoHeld && result.Moved + result.Removed + result.FoldersMoved > 0;
            // (a copy done that nothing checked keeps the run for a check asked for later)
            if (options.KeepForCheck && run._canVerifyAfter && progress.Phase != 4 && !result.Stopped && result.Files > 0)
                result.CheckLater = (stop, checking) => run.CheckLater(result, stop, checking);
            return result;
        }

        /// <summary>Where a traced developer run is, by number. Nothing in a release build.</summary>
        [Conditional("TESTS")]
        static void Stage(int id)
        {
#if TESTS
            StageForTests?.Invoke(id);
#endif
        }
#if TESTS
        internal static Action<int> StageForTests { get; set; }
        internal static Func<int, int?> FolderDatesForTests;   // the answer to opening a new folder to set its dates
#endif

        internal enum Counter { Bytes, Reported, Dropped, Checked, Removed, Copied, Early, Moved, Written, Failed, StreamsLost }

        internal string ActiveFolder()
        {
            foreach (var w in _workers) { int d = w.Folder; if (d >= 0) return _plan.From[d]; }
            return null;
        }

        internal long Sum(Counter counter)
        {
            long sum = 0;
            foreach (var w in _workers)
                sum += counter switch
                {
                    Counter.Bytes => w.Bytes,
                    Counter.Reported => w.Files + w.Moved + w.Skipped + w.Failed + w.Dropped,
                    Counter.Dropped => w.DroppedBytes,
                    Counter.Checked => w.Checked,
                    Counter.Removed => w.Removed + w.Kept,
                    Counter.Copied => w.Files,
                    Counter.Early => w.EarlyMoves,
                    Counter.Moved => w.Moved + w.Removed,
                    Counter.Written => w.Written,
                    Counter.Failed => w.Failed,
                    Counter.StreamsLost => w.StreamsLost,
                    _ => throw new ArgumentOutOfRangeException(nameof(counter))
                };
            return sum;
        }

        // ------------------------------------------------------------------ the drives

        Mutex _treeSlot;

        // These named handles are presence markers only. Never wait for a
        // transfer, and release the slot even if a paste process exits early.
        internal static int TreeWorkers(uint volume, int workers, out Mutex reservation)
        {
            reservation = null;
            try
            {
                string name = @"Local\SpaceTide.Copy.Tree." + volume.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
                for (int slot = 0; slot < 2; slot++)
                {
                    var marker = Elevation.SharedLock(false, name + (char)('A' + slot), out bool first);
                    if (first)
                    {
                        reservation = marker;
                        return slot == 0 ? workers : 3;
                    }
                    marker.Dispose();
                }
                return 1;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is WaitHandleCannotBeOpenedException)
            { return workers; }
        }

        // Deduplicate volume-root lookups across sibling root folders under one verified
        // non-reparse parent within a single transfer run. Never cached across runs.
        static string SourceFolderRoot(CopyPlan plan, int d, ref Dictionary<string, string> parentRoots)
        {
            string path = plan.From[d];
            if ((plan.FolderFlags[d] & CopyPlan.FolderLoose) != 0)
            {
                if (parentRoots != null && parentRoots.TryGetValue(path, out string looseKnown)) return looseKnown;
                string looseRoot = VolumeInfo.GetVolumeRoot(path);
                if (!looseRoot.EndsWith("\\", StringComparison.Ordinal)) looseRoot += "\\";
                if (VolumeInfo.OnLetterVolume(path))
                    (parentRoots ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[path] = looseRoot;
                return looseRoot;
            }
            if ((plan.FolderAttributes[d] & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0)
            {
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent))
                {
                    if (parent.Length > 3) parent = parent.TrimEnd('\\');
                    if (parentRoots != null && parentRoots.TryGetValue(parent, out string known)) return known;
                    if (VolumeInfo.OnLetterVolume(parent))
                    {
                        string root = parent.Substring(0, 3);
                        (parentRoots ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[parent] = root;
                        return root;
                    }
                }
            }
            string resolved = VolumeInfo.GetVolumeRoot(path);
            return resolved.EndsWith("\\", StringComparison.Ordinal) ? resolved : resolved + "\\";
        }

        /// <summary>Asks the drives what suits them: how many files at once, whether to write past the cache, how small
        /// a file lives in the index.</summary>
        void Learn(CopyResult result, VolumeInfo known, string firstRoot, string[] sourceRoots = null, VolumeInfo knownSource = null)
        {
            var target = known ?? VolumeInfo.ForPath(_plan.Target);
            bool local = target.Kind != DriveKind.Network;
            _networkTarget = !local;
            _holdReplacement = _plan.Replaced != 0 && local && target.IsNtfs && OsVersion.Build >= 17763;
            bool smb = _networkTarget && ModernShare(_plan.Target);
            _localUpload = smb && OsVersion.Build >= 22000;
            _spinning = target.SeekPenalty == true;
#if TESTS
            if (_o.Removable) _spinning = false;
            else if (_o.SeekPenalty.HasValue) _spinning = _o.SeekPenalty.Value;
#endif
            _fat32 = string.Equals(target.FileSystem, "FAT32", StringComparison.OrdinalIgnoreCase);
            bool journal = local && (target.IsNtfs || string.Equals(target.FileSystem, "ReFS", StringComparison.OrdinalIgnoreCase));
            bool targetStreams = HoldsStreams(target.Root);
            _streamsTo = targetStreams;
#if TESTS
            if (_o.NoDestinationStreams) _streamsTo = false;
#endif
            _direct = !_o.Cached && (local || smb && _verify && target.IsNtfs) && target.Kind != DriveKind.Optical;
            // A drive that can be unplugged the moment the copy says it is done must have stored all of it by then.
            bool unplugs = target.CanUnplug;
#if TESTS
            unplugs |= _o.CanUnplug || _o.Removable;
#endif
            _waits = !_o.Move && (unplugs || _o.WaitForDrive);
            _sendsApart = target.IsNtfs;
            _finishEarly = _o.NameAtOnce && !_verify && !_o.Move && target.Kind == DriveKind.Fixed && !_waits;
            // Finishing early, as File Explorer copies: any drive inside the PC (a network share's server decides for
            // itself when what it took is stored).
            // An NVMe SSD takes writes past Windows' memory as fast as into it, and they are then on the drive: a copy
            // that finishes early writes there directly and only skips waiting for each file (a 1.5 GB paste ended
            // at 0.43 s, against 0.71 s through Windows' memory and the write check after it).
            _writeBehind = !_o.Move && !_verify && _o.AllowWriteBehind && _direct && target.Kind == DriveKind.Fixed &&
                target.IsNtfs && !_waits &&
                !(_finishEarly && target.BusType == "NVMe" && target.SeekPenalty == false);
            // A hard drive writes a run of files fastest in one sweep: all of them wait in Windows' memory, and WriteCheck
            // sends them in order. Any other drive takes files of less than 1 MiB as they come. (On a very long list the
            // short ones are left to Windows, as nobody waits for them.)
            _bufferedFrom = !_spinning ? 1 << 20 : _plan.Files <= 16384 ? 1 : 64 << 10;
            // (Four long files at once keep it writing. More make its head move between them, but short ones are over at once.)
            // (a drive outside the PC often does not say whether it is one: what a hard drive needs is right for any)
            result.DiskSenders = !_spinning && !_waits ? 0 : _plan.Files > 0 && _plan.Bytes / _plan.Files < (64 << 10) ? 16 : 4;
            if (target.ClusterSize >= 512) _cluster = target.ClusterSize;
            // what fits beside a record's own fields and a name of ordinary length
            _tiny = local && target.IsNtfs && (_o.Move || _plan.Files > _plan.LargeFiles)
                ? Math.Max(0, RecordSize(_plan.Target) - 512) : 0;
            _skipMoveFlush = _o.Move && !_verify && _o.SkipMoveFlush && _direct && _plan.Files > 0 &&
                _plan.Replaced == 0 && target.Kind == DriveKind.Fixed && target.IsNtfs && !unplugs;
            if (_skipMoveFlush) _tiny = 0;
            if (_o.Move && journal) _flushVolume = FlushVolumeName(target.Root);
            if (_o.Move && journal && _tiny > 0 && _plan.Room > 0)
            {
                // A file that lives in the index is safely on the drive only once the drive is told to write out
                // all it holds - asking that for one such file takes a millisecond (measured: 900 files a second),
                // for the whole drive it is one call at the end, which Windows grants an administrator.  Where it
                // does not, a moved file is written past the cache however small, and takes a cluster.
                string device = _flushVolume == null ? null : NtPath(_flushVolume);
#if TESTS
                if (_o.ForceFileFlush) device = null;
#endif
                // (asked once now: a drive that will not do it is found out before a file depends on it)
                if (device == null || Create(IntPtr.Zero, device, FILE_WRITE_DATA | SYNCHRONIZE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                        FILE_OPEN, FILE_SYNCHRONOUS_IO_NONALERT, 0, 0, out _volume) != 0 || NtFlushBuffersFile(_volume, out _) != 0)
                {
                    Close(ref _volume);
                    _tiny = 0;
                }
            }
            _flushEach = _o.Move && _volume == IntPtr.Zero;
            // with no read-back to wait for, a small file is handed to Windows' cache, which writes it out behind us
            _directFrom = _verify || _o.Move ? Math.Max(1, _tiny) : _o.DirectFrom > 0 ? _o.DirectFrom : 64 << 10;

            _localNvme = _direct && target.Kind == DriveKind.Fixed && target.IsNtfs &&
                target.BusType == "NVMe" && target.SeekPenalty == false;
            _directMarker = _o.Move && _localNvme && target.ClusterSize == Sector &&
                (target.SectorSize == 512 || target.SectorSize == Sector);
            _cachedSource = _localNvme && !_writeBehind && (_verify || _o.SourcePrepared);
            // A separate NVMe destination can drain a batch of short files while one
            // large stream reads from disk. Keep the normal policy for other mixtures.
            bool diskToNvme = _localNvme && _plan.Replaced == 0 && _plan.LargeFiles > 0 &&
                _plan.Files - _plan.LargeFiles >= Batch &&
                (_o.Move ? ParallelDiskMove(_plan, _verify) : !_verify && _o.DirectFrom == 0);
            // A copy that waits for a hard drive has the time to send its short files straight to the NVMe
            // drive as well, whatever else is copied with them: nothing is left in the cache for later.
            bool diskCopy = _localNvme && _plan.Replaced == 0 && !_o.Move && !_verify && _o.DirectFrom == 0;
#if TESTS
            bool diskCopyAsked = diskCopy && _o.DiskSource;
#endif
            bool slowSource = false, sameDisk = false, sameVolumeMove = false, network = !local,
                removable = target.Kind == DriveKind.Removable || target.BusType == "USB";
            // A disk on USB that is written to and not read from: an SSD in an enclosure, or a hard drive. Its
            // bridge often does not say which, and either takes several short files at once.
            bool usbDisk = target.Kind == DriveKind.Fixed && target.BusType == "USB";
            // Reuse only a positive result for the same local NTFS volume. A
            // negative destination result never suppresses a source check.
            var asked = new Dictionary<string, VolumeInfo>(StringComparer.OrdinalIgnoreCase) { [target.Root] = target };
            if (knownSource != null && !asked.ContainsKey(knownSource.Root)) asked[knownSource.Root] = knownSource;
            Dictionary<string, string> parentRoots = null;
            for (int d = 0; d < _plan.Roots; d++)
            {
                string root = sourceRoots?[d] ?? (d == 0 && firstRoot != null ? firstRoot : SourceFolderRoot(_plan, d, ref parentRoots));
                if (!root.EndsWith("\\", StringComparison.Ordinal)) root += "\\";
                if (!asked.TryGetValue(root, out var source)) asked[root] = source = VolumeInfo.Query(root, _plan.From[d]);
                if (diskToNvme && !MixedDiskSource(source, target.Root)) diskToNvme = false;
                if (diskCopy && !MixedDiskSource(source, target.Root)) diskCopy = false;
                bool check = source == target && targetStreams && source.Kind == DriveKind.Fixed && source.IsNtfs;
                if (!check && !HoldsStreams(source.Root)) (_noStreams ??= new bool[_plan.Roots])[d] = true;
                if ((_plan.FolderFlags[d] & CopyPlan.FolderSame) != 0)
                {
                    sameVolumeMove = true;
                    continue; // Renamed in place, nothing to read.
                }
                _skipMoveFlush &= source.Kind == DriveKind.Fixed && source.IsNtfs;
                _localUpload &= source.Kind == DriveKind.Fixed;
                _localNvme &= source.Kind == DriveKind.Fixed && source.IsNtfs && source.BusType == "NVMe" && source.SeekPenalty == false;
                _cachedSource &= string.Equals(source.Root, target.Root, StringComparison.OrdinalIgnoreCase);
                slowSource |= source.SeekPenalty == true;
                network |= source.Kind == DriveKind.Network;
                removable |= source.Kind == DriveKind.Removable || source.BusType == "USB";
                usbDisk &= source.Kind != DriveKind.Removable && source.BusType != "USB";
                sameDisk |= source.SeekPenalty == true && string.Equals(source.Root, target.Root, StringComparison.OrdinalIgnoreCase);
            }

#if TESTS
            if (_o.SeekPenalty.HasValue)
            {
                sameDisk = slowSource = _o.SeekPenalty.Value;
                if (sameDisk) _localNvme = _cachedSource = diskToNvme = diskCopy = false;
            }
            if (_o.DiskSource) { slowSource = true; _localNvme = _cachedSource = false; diskCopy = diskCopyAsked; }
            if (_o.Removable)
            {
                // As Windows describes a USB stick: not NVMe, not fixed. (UsbDisk: a disk in an enclosure.)
                slowSource = sameDisk = false;
                removable = true;
                usbDisk = _o.UsbDisk;
                _localNvme = _cachedSource = _directMarker = _writeBehind = _finishEarly = diskToNvme = diskCopy = false;
            }
#endif
            if (_o.Move && _o.RecordUndo) PrepareUndo(asked, target);
            _skipMoveFlush &= !sameVolumeMove && !removable && !network;

            diskToNvme &= slowSource && !sameVolumeMove;
            diskCopy &= slowSource && !sameVolumeMove;
            // From a hard drive to an NVMe SSD the hard drive sets the pace, and the copy is tuned for it: the SSD takes
            // the last writes at once, so finishing early gains nothing there.
            if (diskToNvme || diskCopy) _writeBehind = false;
            // An NVMe destination can avoid a dirty cache entry per short file.
            // Pad and trim only the last sector. Preserve resident files when
            // separate disk clusters would noticeably increase space usage.
            // Mixed copies with read-back use the same allocation budget.
            // On a mixed job the short writes can reach the SSD while the large streams are running.
            if ((_localNvme && (!_finishEarly || _plan.LargeFiles > 0) || diskToNvme || diskCopy) && !_o.Move && !_writeBehind && _o.DirectFrom == 0 &&
                (!_verify || _plan.LargeFiles > 0))
            {
                if (DirectTinyFiles(_plan, target.ClusterSize, _tiny)) _tiny = 0;
                if (_plan.Files - _plan.LargeFiles > 1) _directFrom = Math.Max(1, _tiny);
                else if (!_verify) _directAligned = true;
            }

            // A local hard drive can accept a queue of short writes from an SSD. Keep long
            // transfers and jobs that also read a hard drive on their own schedules.
            bool shortToDisk = _spinning && !slowSource && !network && !removable && _direct && target.IsNtfs &&
                target.Kind == DriveKind.Fixed && !sameVolumeMove && _plan.LargeFiles == 0 && _plan.Files > 0 &&
                _plan.Bytes / _plan.Files < (1 << 20);
            // Keep both halves of a verified NVMe move open through removal. Each
            // extra pair saves reopening and comparing both files a second time.
            int groupLimit = _localNvme && _verify ? 1024 : 512;
            bool groupFlush = _o.Move && _flushEach && !_skipMoveFlush && (_localNvme || shortToDisk) && !sameVolumeMove &&
                _plan.Replaced == 0 && (_plan.Files <= groupLimit || CanHoldProject());

            // With memory to spare, keep both handles for a larger batch of short files.
            // Bound both the handle count and the data awaiting the final drive check.
            bool CanHoldProject()
            {
                if (!_localNvme || !_verify || _plan.Files > 4096 || _plan.Bytes > (256L << 20) || _plan.LargeFiles != 0 ||
                    _o.FileLimit != 0 || _o.Threads != 0) return false;
#if TESTS
                if (_o.MoveGroupRoom.HasValue) return _o.MoveGroupRoom.Value;
#endif
                return CopyReadAhead.HasHeadroom();
            }

            int cores = Environment.ProcessorCount, workers, large;
            // (threads for each large file)
            bool several = _localNvme && !_verify && !_o.Move && !_writeBehind && _o.ReadDepth == 0;
#if TESTS
            several &= !_o.NoSpread;
#endif
            _spread = several;
            _missing = slowSource ? 1 : 0;      // (a hard drive is not asked for a page of each file first)
#if NATIVE_PASTE
            _quiet = !network;
#endif
            // Within one hard drive a copy that finishes early writes into Windows' memory, so the drive only reads, as
            // from a hard drive to another drive below: eight files at once in the order they lie on it. One that waits
            // for the drive, or replaces files, takes one file at a time.
            bool sameDiskEarly = sameDisk && _writeBehind && _plan.Replaced == 0;
            if (sameDisk && !sameDiskEarly) { workers = 1; large = 0; _block = 64 << 20; }
            // (a copy that finishes early writes into Windows' memory, not to the disk: a large file from a faster drive
            // is read and written at once, as on an SSD)
            else if (_spinning && !sameDiskEarly)
            {
                workers = shortToDisk ? 8 : 2;
                // Into Windows' memory a fast source is read as fast as from one SSD to another. Keep long streams separate.
                if (_writeBehind && !slowSource && !network && !removable && _plan.LargeFiles == 0) workers = 8;
                // Overlap small writes with their read-backs, leaving the grouped flush for last.
                if (shortToDisk && groupFlush && _verify && _plan.Files > 16) workers = 16;
                large = _writeBehind && !slowSource ? 1 : 0;
                _block = 16 << 20;
            }
            else if (slowSource)
            {
                // A short mixed move keeps both handles through removal. Its small
                // files have no second read to overlap with the large-file reader.
                _mixedDiskMove = diskToNvme && _o.Move && _plan.Files <= 512;
                workers = diskToNvme && _o.Move && !_mixedDiskMove ? Math.Max(4, Math.Min(cores, 16)) : 4;
                large = 1;
                // A hard drive answers a full queue far faster than one request at a time, as long as its head is
                // not sent to and fro: eight files at once in the order they lie on it, each of up to 4 MiB in one
                // read, and a large file's next blocks asked for ahead (CopyRun.Disk.cs).
                if (!network && !removable && _direct)
                {
                    _fromDisk = true;
                    // Keep this queue on sequential reads. Competing cache samples
                    // send the head away from the large stream.
                    if (_mixedDiskMove) _diskCold = true;
                    workers = Math.Max(workers, 8);
                    _block = 4 << 20;
                }
            }
            // A stick does one thing at a time well. A disk on USB takes eight short files at once: an SSD in an
            // enclosure copies a thousand of them a sixth sooner than with two, a hard drive no slower. Large files
            // go one at a time on either, as fast as the cable lets them.
            else if (removable) { workers = usbDisk ? 8 : 2; large = 1; }
            else if (network)
            {
                // Small uploads spend most of their time waiting for the server to open,
                // flush and close files. Bound the number of outstanding requests on long lists.
                long ordinary = _plan.Files - _plan.LargeFiles;
                bool small = smb && _verify && ordinary >= 128 && (_plan.Bytes - _plan.LargeBytes) / ordinary <= (1 << 20);
                workers = small ? Math.Max(8, Math.Min(24, cores)) : 8;
                large = 2;
            }
            else
            {
                // Verified copies wait on a second read. Keep the NVMe queue busy on
                // many-core PCs without increasing concurrency on slower destinations.
                int limit = _verify && target.BusType == "NVMe" && target.SeekPenalty == false ? 24 : 16;
                // With a long queue of small local writes, excess workers spend more time
                // competing for directory updates. Deep trees also make the workers
                // contend on parent folders, even when each file is read back.
                long ordinary = _plan.Files - _plan.LargeFiles;
                // Only a short batch of ordinary files needs the wider queue. Leave
                // room for large streams and avoid directory contention on long lists.
                if (groupFlush && _plan.Files <= 512 && ordinary > 32 && _plan.LargeFiles == 0) limit = 32;
                if (_localNvme && (!_verify || (!_o.Move && _plan.Folders >= 64)) && !_writeBehind && !_finishEarly && ordinary >= 512 &&
                    (_plan.Bytes - _plan.LargeBytes) / ordinary <= (16 << 10))
                    limit = 8;
                // Even when a copy can finish early, too many short writes across
                // folders compete for directory updates. Explicit limits still apply below.
                if (_localNvme && _finishEarly && _plan.LargeFiles == 0 && ordinary >= 512 &&
                    _plan.Folders > 1 && _plan.Bytes <= ordinary * (32L << 10))
                    limit = 8;
                workers = Math.Max(4, Math.Min(cores, limit));
                // A burst of mixed directory trees on one SSD shares its metadata
                // queue. Keep large-file pipelines independent and respect manual limits.
                if (limit == 8 && !_verify && !_o.Move && _plan.Folders >= 64 && _plan.LargeFiles > 0 &&
                    _o.FileLimit == 0 && _o.Threads == 0 && target.Serial != 0)
                    workers = TreeWorkers(target.Serial, workers, out _treeSlot);
                // Two large streams keep the SSDs busy. Leave them enough bandwidth
                // when they account for most of an ordinary copy. (Written by several
                // threads each, they keep their share beside any number of workers.)
                if (!several && _localNvme && _finishEarly && _plan.Replaced == 0 && _plan.LargeFiles >= 2 &&
                    _plan.LargeBytes > _plan.Bytes - _plan.LargeBytes)
                    workers = Math.Min(workers, 8);
                large = 2;
            }
            // Reads that fit in one ordinary block already use the cache. For
            // larger files a cold source switches the rest of the run to direct reads.
            if (_fromDisk || _localNvme && !_o.Move && !_verify) _probeAbove = _block;
            else if (sameDisk && _direct && !network && !removable && !_o.Move) _probeAbove = LargeFrom - 1;
            if (_o.Threads > 0) workers = Math.Min(_o.Threads, 64);
            if (_o.LargeAtOnce >= 0) large = Math.Min(_o.LargeAtOnce, 8);
            large = (int)Math.Min(large, _plan.LargeFiles);
            if (_o.FileLimit > 0)
            {
                // A mixed queue needs a producer. With one slot the ordinary worker also copies
                // the large files. Keep the lower device limits for slow or remote storage.
                int limit = Math.Min(32, _o.FileLimit);
                bool producer = _plan.Files != _plan.LargeFiles || _plan.Kept != 0;
                large = Math.Min(large, producer ? limit - 1 : limit);
                workers = Math.Min(_localNvme ? limit : workers, limit - large);
            }
            long jobs = _plan.Files - (large > 0 ? _plan.LargeFiles : 0);
            // When every file runs on a large-file worker there is no producer or queue.
            bool largeOnly = large > 0 && jobs == 0 && _plan.Kept == 0;
            workers = largeOnly ? 0 : (int)Math.Max(1, Math.Min(workers, jobs));

            // Share short selections even when all their files are in one folder. Leave several
            // batches per worker so a slow file doesn't strand the rest of its batch on one thread.
            // Keep long runs together to amortize the cost of opening both folder handles.
            bool mixed = large > 0 && workers > 0 && _localNvme && !sameVolumeMove && _plan.Replaced == 0;
            // One ordinary worker can still feed multiple large-file workers.
            _batchSize = workers <= 1 && !mixed ? Batch : (int)Math.Min(Batch, 1 + (jobs - 1) / (4 * workers));

            // On a mixed SSD job the large workers would otherwise wait for the
            // small workers to reach their files. Keep normal order for renames,
            // conflicts and short queues that already fit in the first wave.
            if (mixed && jobs > (long)workers * _batchSize)
            {
                Lead(_plan.Largest);
                if (large > 1 && _plan.NextLargest.Size > 0) Lead(_plan.NextLargest);
            }

            // Flush short moves together after all writes finish so hardware flushes never
            // stall concurrent streams or contend with metadata updates. Bound extra handles.
            if (groupFlush && _plan.Files - _plan.LargeFiles > workers && workers + large > 1)
            {
                _pendingMoves = new PendingMove[(int)_plan.Files];
                if (!string.IsNullOrEmpty(_flushVolume)) _folderOnVolume = new byte[_plan.Folders];
            }
            // Any other NTFS move that flushes each file: a new copy on the flushed volume skips its own
            // wait for the drive's cache (FinishWrite), as a grouped one does.
            else if (_flushEach && target.IsNtfs && !string.IsNullOrEmpty(_flushVolume))
                _folderOnVolume = new byte[_plan.Folders];
            int slots = workers + large;
            if (_pendingMoves != null && _o.FileLimit == 0 && _o.Threads == 0)
                slots = Math.Max(slots, Math.Min(_pendingMoves.Length, Math.Min(16, cores)));
            _workers = new Worker[slots];
            for (int i = 0; i < _workers.Length; i++) _workers[i] = new Worker();
#if TESTS
            if (_o.TimeSteps)
                foreach (var w in _workers) w.Spent = new long[6];
#endif
            if (large > 0)
            {
                // On one NVMe volume two active pipelines already overlap their read-backs.
                // Each needs one buffer per stage (read, write, compare) and one for the reread.
                bool sharedDrive = _cachedSource && _verify && large > 1;
                // With two ordinary NVMe streams there is already a second reader and writer.
                // Three slots per file cover the read, write and one queued block.
                bool paired = _localNvme && !_verify && !_writeBehind && large == 2 && _o.ReadDepth == 0;
                _largeBuffers = sharedDrive || paired ? 3 : 4;
                _largeChecks = !_verify ? 0 : sharedDrive || !_direct || _spinning ? 1 : 2;
                // Sustained >= 256 MiB local NVMe transfers cut kernel/MDL/VDL transitions with 8 MiB (2+ files)
                // or 16 MiB (single file) chunks while keeping 4 MiB ramp-up for smaller large files and constrained RAM.
                long avgLarge = _plan.LargeBytes / Math.Max(1, _plan.LargeFiles);
                _largeChunk = _localNvme && !_writeBehind && _o.ReadDepth == 0 && avgLarge >= (256L << 20) && CopyReadAhead.HasHeadroom()
                    ? (_plan.LargeFiles == 1 ? (16 << 20) : (8 << 20))
                    : LargeChunk;
                if (_localNvme && _o.Move && _verify && (largeOnly || mixed) && large == 2 &&
                    _o.ReadDepth == 0 && avgLarge < (128L << 20))
                {
                    // One block each to read, write and compare. When smaller files share
                    // the drive, one more lets the reader run ahead during a short wait.
                    _largeChunk = 2 << 20;
                    _largeBuffers = mixed ? 4 : 3;
                }
                else if (_localNvme && _o.Move && _verify && !_cachedSource && largeOnly && _plan.Files == 1 &&
                    _o.ReadDepth == 0 && avgLarge >= (64L << 20) && avgLarge <= (128L << 20))
                {
                    // Start checking a single short stream sooner. Keep all four
                    // slots and both readers, using 18 MiB between them.
                    _largeChunk = 3 << 20;
                }
                else if (paired && mixed && ((!_o.Move && !_o.SourcePrepared) || _skipMoveFlush || _pendingMoves != null) && avgLarge < (128L << 20))
                {
                    // Keep 4 MiB per stream. Pending small-file flushes now wait until large
                    // writes complete, so both streams can use full 2 MiB direct blocks.
                    _largeChunk = 2 << 20;
                    _largeBuffers = 2;
                }
                else if (paired && _o.SourcePrepared && avgLarge < (128L << 20))
                {
                    _largeChunk = 1 << 20;
                    _largeBuffers = 2;
                }
                // For two short NVMe transfers, keep one reader and one writer
                // per file. The source probe chooses the read size for each file separately.
                else if (paired && !_o.Move && _plan.LargeFiles == 2 &&
                    avgLarge < (128L << 20))
                {
                    _largeBuffers = 2;
#if NATIVE_PASTE
                    // Each native reader can use a smaller slot for these short
                    // transfers. A cache hit can lower its request size further.
                    _largeChunk = 2 << 20;
#endif
                }
#if NATIVE_PASTE
                // A direct reader can keep up with the writer using two large
                // slots. A cached file in the same selection keeps all three.
                _trimDirectPair = paired && asked.Count == 1 && _plan.LargeFiles == 2 &&
                    !_o.SourcePrepared && _largeChunk == (8 << 20) && avgLarge >= (1L << 30);
                // On the same NVMe drive, let Windows stay a few reads ahead on
                // the protected source. Smaller blocks keep both writers supplied.
                _rollingHints = paired && _cachedSource && _plan.LargeFiles == 2 &&
                    _largeChunk == (8 << 20) && avgLarge <= (2L << 30);
                if (_rollingHints) _largeChunk = LargeChunk;
                if (sharedDrive && _localNvme && _o.SourcePrepared && !_o.Move && _o.ReadDepth == 0 &&
                    _plan.LargeFiles == 2 && avgLarge < (128L << 20))
                    _largeChunk = 2 << 20;
#endif
#if TESTS && NATIVE_PASTE
                if (_o.LargeChunk > 0 || _o.LargeBuffers > 0) _trimDirectPair = false;
                if (_o.LargeChunk > 0) _largeChunk = _o.LargeChunk;
                if (_o.LargeBuffers > 0) _largeBuffers = _o.LargeBuffers;
#endif
                // Only one file and one worker may change the buffer layout after probing
                // the source. A cached handle keeps four slots for the same 64 MiB budget.
                bool single = largeOnly && _plan.Files == 1 && asked.Count == 1 && !_verify && !_o.Move &&
                    _localNvme && !_writeBehind && !_o.SourcePrepared && _o.ReadDepth == 0;
                _canWiden = single && _largeChunk == (16 << 20) && avgLarge >= (1L << 30);
                _queueReads = single && _largeChunk == LargeChunk && _largeBuffers == 4 && avgLarge < (256L << 20);
#if TESTS && NATIVE_PASTE
                if (_o.LargeChunk > 0 || _o.LargeBuffers > 0) _canWiden = false;
#endif
                if (_fromDisk)
                {
                    _queueDepth = DiskQueue;
                    _largeChunk = 1 << 20;
                    _largeBuffers = DiskQueue + 2;   // (those on their way, one being written, one waiting for it)
                }
                if (!largeOnly) _large = new CopyQueue<LargeJob>();
            }
            // A handful of ordinary files cannot keep both drives busy by
            // themselves. Queue the next read only on the direct copy path.
            else if (_localNvme && !_verify && !_o.Move && !_writeBehind && _o.ReadDepth == 0 &&
                _plan.LargeFiles == 0 && _plan.Files <= 8 && _plan.Replaced == 0)
                _queueReads = true;
            // One or two shorter files too. (More of them keep both drives busy with a thread or two each.)
            _spreadShort = _plan.Files - _plan.LargeFiles <= 2;
            if (_spread && largeOnly && large == 2 && asked.Count == 1)
                _pairThreads = SmallPair(_plan, _o, cores, target.MaxTransfer) ? 3 : 2;
            _spreadThreads = Math.Max(2, Math.Min(_plan.LargeFiles > 1 || _plan.LargeFiles == 0 && _plan.Files > 1 ? 4 : 6, cores));
            if (large == 0)
            {
                // (for one of the few that has to be written by one thread after all)
                _largeChunk = LargeChunk;
                _largeBuffers = 4;
            }
            if (_spread) _throughMemory = Math.Max(256L << 20, _throughShare = CopyReadAhead.Budget());
#if TESTS
            if (_o.SpreadUpTo > 0) _spreadShort = _plan.Files - _plan.LargeFiles <= _o.SpreadUpTo;
            if (_o.MemoryShare >= 0) _throughMemory = _throughShare = _o.MemoryShare;
#endif
            result.Workers = workers;
            result.LargeAtOnce = large;
#if TESTS
            result.LeadingBatches = _leadCount;
#if NATIVE_PASTE
            if (!_o.TimeSteps) return;
#endif
            result.How = (_cachedSource && large > 0 ? "sequential large reads, " : "") +
                         (_writeBehind ? "direct reads with background writes allowed for new large files" :
                          _direct ? "past the cache from " + _directFrom + " bytes" : "through the cache") +
                         (_directAligned && jobs > 0 ? " and for whole 4 KiB writes" : "") +
                         (_spinning || slowSource ? ", spinning disk" : "") +
                         (_fromDisk ? ", read in the order its files lie on it" : "") + (_flushEach ? ", each file sent to the drive" : "") +
                         (_volume != IntPtr.Zero ? ", the whole drive sent to the disk at the end" : "");
#endif
        }

        // FILE_REMOTE_PROTOCOL_INFORMATION distinguishes SMB 3 shares from older
        // servers and other network providers, including when mapped to a letter.
        static bool ModernShare(string path)
        {
            if (OpenFolder(path, out IntPtr folder) != 0) return false;
            try
            {
                const uint Smb = 0x00020000;
                uint* info = stackalloc uint[29];
                return Native.NtQueryInformationFile(folder, out var io, info, 116, 55 /* FileRemoteProtocolInformation */) == 0 &&
                    (long)io.Information >= 20 && info[1] == Smb && (ushort)info[2] >= 3 && (info[4] & 2) == 0; // online
            }
            finally { Native.NtClose(folder); }
        }

        static bool HoldsStreams(string root)
        {
            const uint FILE_NAMED_STREAMS = 0x00040000;
            // If the capability check failed, require the actual stream operations to succeed.
            return !Native.GetVolumeInformationW(root, null, 0, out _, out _, out uint flags, null, 0) || (flags & FILE_NAMED_STREAMS) != 0;
        }

        /// <summary>The size of a record in an NTFS drive's index: a file small enough is kept inside its record, with
        /// no cluster of its own - if it is written through Windows' cache.  1,024 where it cannot be asked.</summary>
        static int RecordSize(string folder)
        {
            if (OpenFolder(folder, out IntPtr h) != 0) return 1024;
            try
            {
                byte* data = stackalloc byte[96];
                using var safe = new Microsoft.Win32.SafeHandles.SafeFileHandle(h, false);
                if (Native.DeviceIoControl(safe, Native.FSCTL_GET_NTFS_VOLUME_DATA, null, 0, data, 96, out uint got, IntPtr.Zero) && got >= 52)
                {
                    int size = *(int*)(data + 48);      // BytesPerFileRecordSegment
                    if (size >= 512 && size <= 65536) return size;
                }
                return 1024;
            }
            finally { Native.NtClose(h); }
        }

        // What the large files of all copies in this program take, in bytes. One copy alone gets blocks that keep an SSD
        // busy by itself. Where many run beside each other their number does that: those that come late take less, or
        // fifty of them would take gigabytes.
        static long _pooled;
        const long PoolRoom = 256L << 20;
#if TESTS
        internal static long PooledForTests { get => Interlocked.Read(ref _pooled); set => Interlocked.Exchange(ref _pooled, value); }
#endif

        /// <returns>The size of its blocks: as asked for, or less.</returns>
        int AllocateLarge(Worker w, int block, int slots)
        {
            // A worker can follow a cached source with a direct read. Grow only
            // between files, once its previous reader and writer have stopped.
            if (w.Pool != null && w.Capacity >= block && w.Pool.Length == slots + _largeChecks) return block;
            if (w.Pool != null || w.Data != null) Free(w);
            // Once the pipeline drains, named streams can reuse the data buffers.
            int count = slots + _largeChecks;
            long taken = Interlocked.Add(ref _pooled, w.Pooled = (long)block * count);
            if (taken > PoolRoom && block > (1 << 20))
            {
                int less = Math.Min(block, taken > 2 * PoolRoom ? 1 << 20 : LargeChunk);
                Interlocked.Add(ref _pooled, (long)less * count - w.Pooled);
                w.Pooled = (long)less * count;
                block = less;
            }
            w.Pool = new IntPtr[count];
            for (int i = 0; i < w.Pool.Length; i++) w.Pool[i] = Alloc(block);
            w.Capacity = block;
#if TESTS
            w.TransferBufferBytes = (long)block * w.Pool.Length;
#endif
            return block;
        }

        // On short queues a worker may handle just one tiny file. Keep the larger
        // initial buffer for sustained runs. A full buffer needs another read to
        // check EOF, so step up at the boundary. No I/O is pending during growth.
        int EnsureBuffer(Worker w, long size)
        {
            // (from a hard drive a file of up to 4 MiB comes in one read: room for it, in whole MiB)
            int need = _fromDisk ? (int)Math.Min(_block, ((size >> 20) + 1) << 20) : _block;
            // A queue of short writes to a hard drive only needs the long buffer if a larger file turns up.
            if (_spinning && _block == (16 << 20) && size < (4 << 20)) need = 4 << 20;
            // Keep mid-sized local files in one read without committing a full MiB per worker.
            if (_localNvme && size < (512 << 10))
            {
                if (size < (64 << 10)) need = _plan.Files < 64 && size < (8 << 10) ? 8 << 10 : 64 << 10;
                else need = size < (256 << 10) ? 256 << 10 : 512 << 10;
            }
            if (w.Capacity < need || w.Pool != null)
            {
                if (w.Data != null || w.Pool != null) Free(w);
                w.Data = (byte*)Alloc(need);
                // Stream enumeration follows the data write, so only verification needs two buffers.
                w.Check = _verify ? (byte*)Alloc(need) : w.Data;
                w.Capacity = need;
            }
            return w.Capacity;
        }

        static IntPtr Alloc(int bytes)
        {
            IntPtr p = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)(uint)bytes, Native.MEM_COMMIT | Native.MEM_RESERVE, Native.PAGE_READWRITE);
            if (p == IntPtr.Zero) throw new OutOfMemoryException();
            return p;
        }

        void Free(Worker w)
        {
            if (w.Pool != null)
                foreach (var p in w.Pool) Native.VirtualFree(p, UIntPtr.Zero, Native.MEM_RELEASE);
            else
            {
                if (w.Data != null) Native.VirtualFree((IntPtr)w.Data, UIntPtr.Zero, Native.MEM_RELEASE);
                if (w.Check != null && w.Check != w.Data) Native.VirtualFree((IntPtr)w.Check, UIntPtr.Zero, Native.MEM_RELEASE);
            }
            w.Data = w.Check = null;
            w.Capacity = 0;
            w.Pool = null;
            if (w.Pooled != 0) Interlocked.Add(ref _pooled, -w.Pooled);
            w.Pooled = 0;
        }

        // ------------------------------------------------------------------ the work, handed out

        readonly object _next = new object();
        int _folder, _at, _batchSize;
        (int Folder, int At)[] _turns;
        int _turn, _turnCount;
        (int Folder, int First)[] _lead;
        int _leadCount, _issued;

        // Advance complete batches, keeping the ordinary folder opens and per-file
        // checks. Adjacent large files can be in the very same batch.
        void Lead((long Size, int Folder, int Index) file)
        {
            int start = _plan.First[file.Folder];
            int first = file.Index - (file.Index - start) % _batchSize;
            if (_leadCount != 0 && _lead[0] == (file.Folder, first)) return;
            (_lead ??= new (int, int)[2])[_leadCount++] = (file.Folder, first);
        }

        // Two threads that give files of one folder new places in one other folder of the drive hold each other up inside
        // Windows, for 60 to 170 times as long as one thread alone takes. Such a folder is one worker's; other folders run beside it.
        int AtMost(int folder, int limit) => (_plan.FolderFlags[folder] & CopyPlan.FolderSame) != 0 ? int.MaxValue : limit;

        /// <summary>The next files to deal with: up to <see cref="Batch"/> of one folder, or all of one that stays on its drive.</summary>
        bool Next(int limit, out int folder, out int first, out int count, bool includeEmpty = false, bool byPlace = false)
        {
            lock (_next)
            {
                if (_passed != null && TakeBack(limit, out folder, out first, out count)) return true;
                if (includeEmpty && _turnCount != 0)
                {
                    // At most one active folder per worker. Reuse the front slot
                    // until the last folders finish and the queue starts to shrink.
                    var turn = _turns[_turn];
                    folder = turn.Folder;
                    first = _plan.First[folder] + turn.At;
                    int left = _plan.Count[folder] - turn.At;
                    count = Math.Min(left, limit);
                    int tail = (_turn + _turnCount) % _turns.Length;
                    if (count < left) _turns[tail] = (folder, turn.At + count);
                    else if (_folder < _plan.Folders) _turns[tail] = (_folder++, 0);
                    else _turnCount--;
                    if (++_turn == _turns.Length) _turn = 0;
                    return true;
                }
                if (_issued < _leadCount)
                {
                    (folder, first) = _lead[_issued++];
                    count = Math.Min(limit, _plan.First[folder] + _plan.Count[folder] - first);
                    return true;
                }
                if (byPlace && NextOnDisk(out folder, out first)) { count = 1; return true; }
                while (_folder < _plan.Folders)
                {
                    int left = _plan.Count[_folder] - _at;
                    if (left <= 0)
                    {
                        folder = _folder++;
                        _at = 0;
                        if (!includeEmpty || _plan.Count[folder] != 0) continue;
                        first = count = 0;
                        return true;
                    }
                    folder = _folder;
                    first = _plan.First[_folder] + _at;
                    count = Math.Min(left, AtMost(folder, limit));
                    if (_leadCount > 0 && (_lead[0] == (folder, first) ||
                        (_leadCount == 2 && _lead[1] == (folder, first))))
                    {
                        _at += count;
                        continue;
                    }
                    if (_selection != Selection.All)
                    {
                        if (!Selected(folder, first)) { _at++; continue; }
                        int n = 1;
                        while (n < count && Selected(folder, first + n)) n++;
                        count = n;
                    }
                    _at += count;
                    return true;
                }
                if (_passed != null && AwaitHeld(limit, out folder, out first, out count)) return true;
            }
            folder = first = count = 0;
            return false;
        }

        // On a dense tree, handing every worker a batch from the same folder
        // can make them wait for each other's directory updates. For very small
        // files, rotate only if two folders can each keep all workers busy.
        bool RotateBatches(int workers)
        {
            if (!_finishEarly || _plan.LargeFiles != 0 || _plan.Replaced != 0 || _plan.Kept != 0 ||
                _o.FileLimit != 0 || _o.Threads != 0 || _o.DirectFrom != 0 || _plan.Folders < 2 ||
                _plan.Files < 512 || _plan.Files <= (long)_batchSize * _plan.Folders ||
                _plan.Bytes < _plan.Files * Sector || _plan.Bytes > _plan.Files * (32L << 10)) return false;

            int minimum = _plan.Bytes < _plan.Files * (16L << 10) ? workers * _batchSize : _batchSize + 1;
            int dense = 0;
            for (int d = 0; d < _plan.Folders; d++)
                if (_plan.Count[d] >= minimum && (_plan.FolderFlags[d] & CopyPlan.FolderLoose) == 0 && ++dense == 2)
                    return true;
            return false;
        }

        void CopyAll(CopyResult result)
        {
            int small = result.Workers;
            bool largeOnly = small == 0;
            int largeStart = _workers.Length - result.LargeAtOnce;
            // Create empty directories alongside file batches instead of leaving a
            // serial tail. Finish still handles errors and stamps dates after all children.
            bool includeEmpty = _localNvme && small > 1 && !_o.Move && _selection == Selection.All;
            if (includeEmpty && RotateBatches(small))
            {
                _turnCount = Math.Min(small, _plan.Folders);
                _turns = new (int, int)[_turnCount];
                for (; _folder < _turnCount; _folder++) _turns[_folder].Folder = _folder;
#if TESTS
                result.RotatedBatches = true;
#endif
            }

            _windowAt = _windowCount = 0;
            _unplaced = false;
            Exception failure = null;
            void RunWorker(int i)
            {
                // Keep the large readers' counters outside the slots reused for pending flushes.
                var w = _workers[i < small ? i : largeStart + (i - small)];
                using var working = _calls.Enter();
                try
                {
                    if (i >= small) LargeLoop(w);
                    else
                        while (!_ct.IsCancellationRequested && Next(_batchSize, out int folder, out int first, out int count, includeEmpty, _fromDisk))
                        {
                            if (count != 0) CopyBatch(w, folder, first, count);
                            else
                            {
                                _o.Pause?.Wait(_ct);
                                if (!Dropped(folder)) EnsureFolder(folder);
                            }
                        }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                finally { Volatile.Write(ref w.Active, 0); w.Folder = -1; }
            }

            int active = small + result.LargeAtOnce;
            if (active == 1)
            {
                CheckSafetyAside();
                RunWorker(0);
            }
            else if (_localNvme && result.LargeAtOnce == 0 && _plan.Files < 512 && !_verify && _o.Threads == 0)
            {
                CheckSafetyAside();
                // Reuse the pool for short lists. Each slot owns its handles, buffers and counters.
                ForEach(small, small, RunWorker);
            }
            else
            {
                // A caller waiting only for one kind of worker can fill one of its slots.
                int first = largeOnly || (_localNvme && result.LargeAtOnce == 0) ? 1 : 0, started = first;
                var threads = new Thread[active];
                void Start(int i)
                {
                    var thread = new Thread(() => RunWorker(i))
                    { IsBackground = true, Name = i >= small ? "Copy (large)" : "Copy" };
                    thread.Start();
                    threads[i] = thread;
                    started++;
                }
                try
                {
                    // As soon as the leading batches have producers, let the large
                    // readers overlap the launch of the other folder workers.
                    int lead = _leadCount == 0 || _verify && _pendingMoves == null ? small : Math.Min(_leadCount, small);
                    for (int i = first; i < lead; i++) Start(i);
                    for (int i = Math.Max(first, small); i < active; i++) Start(i);
                    for (int i = lead; i < small; i++) Start(i);
                    // Start full SHGetKnownFolderPath verification once transfer workers are
                    // running so shell32.dll never contends on the loader lock during thread creation.
                    CheckSafetyAside();
                    if (first != 0) RunWorker(0);
                }
                finally
                {
                    // Even a failed thread start must drain all users of the native buffers.
                    for (int i = first; i < small; i++) threads[i]?.Join();
                    _large?.CompleteAdding();
                    // When all pending moves use FLUSH_FLAGS_NO_SYNC (no hardware NVMe flush),
                    // drain small-file metadata flushes while the large streams finish writing.
                    if (started == active && failure == null && _selection == Selection.All &&
                        _pendingCount != 0 && _folderOnVolume != null)
                    {
                        FlushMoves(result.LargeAtOnce);
                        _flushedMoves = true;
                    }
                    for (int i = Math.Max(first, small); i < active; i++) threads[i]?.Join();
                    // Otherwise flush pending moves only after large streams finish writing
                    // so hardware cache flushes never stall concurrent large writes.
                    if (started == active && failure == null && _selection == Selection.All &&
                        _pendingCount != 0 && !_flushedMoves)
                    {
                        FlushMoves();
                        _flushedMoves = true;
                    }
                }
            }
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        void CopyBatch(Worker w, int d, int first, int count)
        {
            var part = _plan.Parts[_plan.PartOf[d]];
            var items = _o.Items;
            if (items != null && items.Any && PassedBy(w, d, part, first, count)) return;
            w.Folder = d;
            bool same = (_plan.FolderFlags[d] & CopyPlan.FolderSame) != 0;
            IntPtr source = IntPtr.Zero, target = IntPtr.Zero;
            string why = EnsureFolder(d) ? null : "The destination folder could not be created: " + (_plan.Problem[d] ?? "a file with this name already exists");
            if (why == null)
            {
                int status = OpenCheckedFolder(_plan.From[d], _plan.SourceFolderIds?[d], out source);
                if (status == 0) status = OpenCheckedFolder(_plan.To[d], _targetFolderIds[d], out target);
                if (status != 0) why = "Its folder could not be opened: " + Message(status);
                else if (!same && _volume != IntPtr.Zero) CheckFlushVolume(target);
                else if (!same && _folderOnVolume != null && Volatile.Read(ref _folderOnVolume[d]) == 0)
                    Volatile.Write(ref _folderOnVolume[d], (byte)(OnFlushVolume(target, _flushVolume) ? 1 : 2));
            }
            try
            {
                int pass;
                fixed (char* names = part.Names)
                    for (int i = first; i < first + count; i++)
                    {
                        _o.Pause?.Wait(_ct);
                        if (_ct.IsCancellationRequested) return;
                        if ((part.Flags[i] & CopyPlan.Leave) != 0) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; }
                        else if (items != null && items.Any && (pass = Pass(w, d, part, i, first + count)) != 0) { if (pass == 2) return; }
                        else if (why != null) { w.Bytes += part.Size[i]; Fail(w, d, part, i, why); }
                        else
                        {
                            Volatile.Write(ref w.Active, CopyPlan.Key(_plan.PartOf[d], i) + 1);
                            if (same) MoveOne(w, d, part, i, names, source, target);
                            else CopyOne(w, d, part, i, names, source, target);
                            // A worker can wait for a held item before it gets another file.
                            Volatile.Write(ref w.Active, 0);
                        }
                    }
            }
            finally
            {
                Close(ref source);
                Close(ref target);
            }
        }

        // ------------------------------------------------------------------ folders

        /// <summary>Makes a folder at the destination, and the folders it is in, once - whichever thread needs it
        /// first.  False when it could not be made.</summary>
        bool EnsureFolder(int d)
        {
            for (;;)
            {
                int state = Volatile.Read(ref _made[d]);
                if (state == 2) return true;
                if (state == 3) return false;
                if (state == 0 && Interlocked.CompareExchange(ref _made[d], 1, 0) == 0) break;
                Thread.Yield();
            }
            bool ok = false;
            try
            {
                int parent = _plan.Parent[d];
                if (parent >= 0 && !EnsureFolder(parent)) { _plan.Problem[d] = _plan.Problem[parent]; return false; }
                bool loose = (_plan.FolderFlags[d] & CopyPlan.FolderLoose) != 0;
                var expected = loose && string.Equals(_plan.To[d], _plan.Target, StringComparison.OrdinalIgnoreCase) ? _rootId : _plan.ListedTargetIds?[d];
                bool made = false;
                IntPtr h = IntPtr.Zero;
                int status;
                if (loose || expected.HasValue)
                    status = OpenFolder(_plan.To[d], out h);
                else
                {
                    // Never create a child by walking a parent path that might have been replaced.
                    string into = parent >= 0 ? _plan.To[parent] : _plan.Target;
                    status = OpenCheckedFolder(into, parent >= 0 ? _targetFolderIds[parent] : _rootId, out var folder);
                    if (status == 0)
                    {
                        try
                        {
                            string leaf = _plan.To[d].Substring(into.Length).TrimStart('\\');
                            status = leaf.IndexOf('\\') >= 0 ? STATUS_INVALID_PARAMETER :
                                CreateFolder(folder, leaf, _plan.FolderAttributes[d] & Settable, out h, out made);
                        }
                        finally { Close(ref folder); }
                    }
                }
                if (status != 0) { _plan.Problem[d] = Message(status); return false; }
                try
                {
                    var actual = WindowsCopyId(h);
                    if (expected.HasValue && actual != expected || !Query(h, out OpenInfo info) ||
                        !loose && !expected.HasValue && (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && Redirects(h))
                    { _plan.Problem[d] = Message(FolderChanged); return false; }
                    _new[d] = made;
                    _targetFolderIds[d] = actual;
                    // a folder that compresses or encrypts what is put in it: Windows' own copy writes its files
                    _ownWay[d] = (info.Attributes & (Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_ENCRYPTED)) != 0;
                }
                finally { Close(ref h); }
                return ok = true;
            }
            finally { Volatile.Write(ref _made[d], ok ? 2 : 3); }
        }

        void Fail(Worker w, int d, CopyPlan.Part part, int i, string why)
        {
            if (CutShort) return;
            part.Result[i] = CopyPlan.Failed;
            w.Failed++;
            Problem(_plan.PathOf(d, part, i), why);
        }

        void Problem(string path, string why)
        {
            lock (_errors)
            {
                _errorCount++;
                if (_errors.Count < 100) _errors.Add(path + "\n" + why);
            }
        }

        /// <summary>The name a file gets where it goes when that is not its own: two picked items share one.</summary>
        string NameThere(CopyPlan.Part part, int i) =>
            (part.Flags[i] & CopyPlan.Renamed) != 0 ? _plan.NewNames[CopyPlan.Key(Array.IndexOf(_plan.Parts, part), i)] : null;

        // Only names counted in the replacement question may give way. Another program can create
        // a file while the question is on screen, or while a large copy is still being written.
        CopyClash ClashFor(CopyPlan.Part part, int i)
        {
            byte flags = part.Flags[i];
            if ((flags & CopyPlan.KeepPair) != 0) return CopyClash.KeepBoth;
            if ((flags & CopyPlan.Mine) != 0) return CopyClash.Replace;
            return (flags & CopyPlan.There) != 0 || _plan.Clash == CopyClash.KeepBoth ? _plan.Clash : CopyClash.Skip;
        }

        IEnumerable<string> Numbered(int d, string name)
        {
            Organize.Organizer.Split(name, out string stem, out string ext);
            var rules = _plan.Rules;
            bool check = rules.Below(_plan.To[d]);
            for (int n = 2; ; n++)
            {
                string next = CopyPlan.WithNumber(stem, n, ext);
                if (!check || !rules.Hides(CopyPlan.Join(_plan.To[d], next))) yield return next;
            }
        }

        // Used for both a same-drive move and a completed temporary copy. Recheck the date
        // at the last step, including when the destination was older at planning time.
        int Publish(int d, IntPtr file, IntPtr folder, string name, long modified, CopyClash clash, out bool skip, int item = -1)
        {
            skip = false;
            const int STATUS_INVALID_HANDLE = unchecked((int)0xC0000008);
            int Rename(string targetName, bool replace)
            {
                int st = MoveTo(file, folder, targetName, replace);
                // Some filesystem filter sandboxes reject relative RootDirectory on FileRenameInformation; retry with full NT path only then.
                if (st == STATUS_INVALID_HANDLE && folder != IntPtr.Zero)
                    st = MoveTo(file, IntPtr.Zero, NtPath(CopyPlan.Join(_plan.To[d], targetName)), replace);
                return st;
            }
            int status;
            if (clash == CopyClash.Replace || clash == CopyClash.ReplaceOlder || clash == CopyClash.Review)
            {
                // Publish only over the entry that was present at confirmation. A
                // second job may already have moved a different file into this name.
                if (item < 0 || !_plan.Parts[_plan.PartOf[d]].TryReview(item, out var expected))
                {
                    skip = true;
                    return STATUS_OBJECT_NAME_COLLISION;
                }
                IntPtr prior = IntPtr.Zero;
                List<IntPtr> streams = null;
                try
                {
                    status = OpenReplacement(folder, name, clash == CopyClash.ReplaceOlder ? modified : null,
                        expected.Target, out prior, ref streams);
                    if (status != 0)
                    {
                        skip = status == STATUS_OBJECT_NAME_COLLISION;
                        return status;
                    }
                    // Legacy rename requires the old file to be closed. On local NTFS with
                    // POSIX replacement, keep denying writers through publication.
                    if (!_holdReplacement) ReleaseGuard(ref prior, ref streams);
                    return Rename(name, true);
                }
                finally { ReleaseGuard(ref prior, ref streams); }
            }
            status = Rename(name, false);
            if (status != STATUS_OBJECT_NAME_COLLISION) return status;
            if (clash == CopyClash.KeepBoth)
            {
                foreach (string next in Numbered(d, name))
                {
                    status = Rename(next, false);
                    if (status == 0 && item >= 0) RememberNumber(d, item, next);
                    if (status != STATUS_OBJECT_NAME_COLLISION) break;
                }
            }
            else skip = true;
            return status;
        }

        // ------------------------------------------------------------------ the end

        /// <summary>The folders with no file in them, the folders' own dates, and for a move the originals.</summary>
        void Finish(CopyResult result, CopyProgress progress)
        {
            for (int d = 0; d < _plan.Folders && !_ct.IsCancellationRequested; d++)
                if (!Dropped(d) && !EnsureFolder(d) && _plan.Count[d] == 0 && (_plan.FolderFlags[d] & CopyPlan.FolderWhole) == 0 && !CutShort)
                {
                    result.Failed++;
                    Problem(_plan.From[d], "This folder could not be created: " + _plan.Problem[d]);
                }
            foreach (bool made in _new) if (made) result.FoldersMade++;
            // a folder made by this run gets the dates of the one it was copied from, once nothing more is put in it
            int next = -1;
            if (result.FoldersMade > 0) Each(w =>
            {
                for (int d; (d = Interlocked.Increment(ref next)) < _plan.Folders && !CutShort;)
                {
                    if (!_new[d] || _plan.FolderModified[d] == 0) continue;
                    int status = Create(IntPtr.Zero, NtPath(_plan.To[d]), FILE_WRITE_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                        FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT, 0, 0, out IntPtr h);
#if TESTS
                    status = FolderDatesForTests?.Invoke(d) ?? status;
#endif
                    // (its drive or server is gone: every other folder would ask it again)
                    if (Native.DeviceGone(status) || Native.ServerGone(status)) return;
                    if (status != 0) continue;
                    try
                    {
                        if (_targetFolderIds[d].HasValue && WindowsCopyId(h) == _targetFolderIds[d])
                            _dated[d] = SetBasic(h, _plan.FolderCreated[d], _plan.FolderModified[d], 0) == 0 && _plan.FolderCreated[d] > 0;
                    }
                    finally { Native.NtClose(h); }
                }
            }, _localNvme && _plan.Folders <= 4 ? 1 : Math.Min(_plan.Folders, 8));
            if (!_o.Move) return;
            if (progress != null) progress.Phase = 3;
#if TESTS
            _o.BeforeRemoval?.Invoke();
#endif
            RemoveOriginals(result);
        }

        /// <summary>Pool workers take the next index. Join every worker before the caller can close its handles.</summary>
        internal static void ForEach(int count, int limit, Action<int> each)
        {
            if (count == 0) return;
            var others = new Task[Math.Min(count, limit) - 1];
            int next = -1, started = 0;
            List<Exception> failures = null;
            void Work()
            {
                try
                {
                    for (int i; (i = Interlocked.Increment(ref next)) < count;) each(i);
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref next, count);
                    lock (others) (failures ??= new List<Exception>()).Add(ex);
                }
            }
            Action run = Work;
            try
            {
                for (; started < others.Length && Volatile.Read(ref next) < count - 1; started++)
                    others[started] = Task.Run(run);
                Work();
            }
            finally
            {
                for (int i = 0; i < started; i++) others[i].GetAwaiter().GetResult();
            }
            if (failures != null) throw new AggregateException(failures);
        }

        /// <summary>Runs the same work on several threads, each with a worker's counters, and waits for all.</summary>
        void Each(Action<Worker> work, int limit = 8)
        {
            int n = Math.Max(1, Math.Min(_workers.Length, limit));
            if (n == 1) { work(_workers[0]); return; }
            // Short metadata and local NVMe batch passes share pool threads instead of
            // spawning new OS threads per phase. Join all pool workers before releasing handles.
            if (_localNvme && _plan.Files <= MaxRetained &&
                (!_o.Move && !_verify || _skipMoveFlush || _pendingMoves != null && limit <= 16))
            {
                ForEach(n, n, i => { using var working = _calls.Enter(); work(_workers[i]); });
                return;
            }
            var threads = new Thread[n - 1];
            Exception failure = null;
            int started = 0;
            try
            {
                for (; started < threads.Length; started++)
                {
                    var w = _workers[started + 1];
                    (threads[started] = new Thread(() =>
                    {
                        using var working = _calls.Enter();
                        try { work(w); }
                        catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                    }) { IsBackground = true, Name = "Copy" }).Start();
                }
                work(_workers[0]);
            }
            finally { for (int i = 0; i < started; i++) threads[i].Join(); }
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
