using System;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    public sealed unsafe partial class FileTree
    {
        /// <summary>The scan this is a filtered view of (Explore's filters), or null for a scan itself. A view has the
        /// scan's entries under the same numbers, so a selection, a path or a folder means the same in both; whatever
        /// changes files goes to the scan.</summary>
        public FileTree FilteredFrom { get; private set; }

        /// <summary>The scan itself: this, or the scan this is a view of.</summary>
        public FileTree Source => FilteredFrom ?? this;

        // The cache and journal always use the complete index. Explore may apply its own
        // optional filters on top of the shared results without bringing ignored entries back.
        internal IgnoredPaths AppliedIgnores { get; private set; }
        FileTree _fullIndex;
        internal FileTree FullIndex => _fullIndex ?? this;

        internal FileTree WithoutIgnored(bool[] hide, IgnoredPaths rules)
        {
            var view = WithHidden(hide);
            view.FilteredFrom = null;
            view._fullIndex = this;
            view.AppliedIgnores = rules;
            view.LiveSession = LiveSession;
            view.ReadyParts = ReadyParts;
            view.SavedInOlderFormat = SavedInOlderFormat;
            view.Mft = Mft;
            view.JournalId = JournalId;
            view.JournalUsn = JournalUsn;
            view.RefreshNote = RefreshNote;
            view.RefreshFolders = RefreshFolders;
            view.LastRefreshElapsed = LastRefreshElapsed;
            view.RefreshDrives = RefreshDrives;
            view._drivesBehind = _drivesBehind;
            if (Version == RefreshDrivesVersion) view.RefreshDrivesVersion = view.Version;
            return view;
        }

        /// <summary>Files the filters hide in this view, and their size (0 for a scan itself).</summary>
        public int FilteredFiles { get; private set; }
        public long FilteredBytes { get; private set; }

        /// <summary>
        /// A view of this scan without the entries marked in <paramref name="hide"/> and everything inside them: folder
        /// totals, file counts, the recent figures and the order of children are worked out again by <see cref="BuildCompact"/>,
        /// on all cores, as for a scan. The names, their places and the file ids are this scan's own, shared, not copied.
        /// </summary>
        internal FileTree WithHidden(bool[] hide)
        {
            int n = Count;
            int files = 0;
            long bytes = 0;
            var reachable = AllReachable ? null : Reachable();
            ushort* flagsLo = Flags.Lo;
            int* dirOrder = DirectoryOrder.Ptr;
            int* parents = Parent.Ptr;
            const byte DirBit = (byte)NodeFlags.Directory;
            const byte ExistsBit = (byte)NodeFlags.Exists;

            using (var kept = new NativeScratch<byte>(n))
            {
                byte* keep = kept.Ptr;
                // Only folders can hide descendants. Record visible folders in parent order first.
                // A byte per entry then tells every column whether to drop, copy or rebuild it.
                int survivingDirs = 0, survivingKids = 0;
                for (int k = 0; k < _dirOrderCount; k++)
                {
                    int v = dirOrder[k];
                    if (reachable != null && !reachable[v]) continue;
                    int p = parents[v];
                    if (v != Root && (hide[v] || (uint)p >= (uint)n || keep[p] == 0)) continue;
                    keep[v] = DirBit;
                    survivingDirs++;
                    if (v != Root) survivingKids++;
                }

                var metric = MetricArray;
                const int Stride = 32768;
                void CountFiles(int part)
                {
                    int start = part * Stride, end = start + Math.Min(n - start, Stride);
                    int kids = 0, hidden = 0;
                    long hiddenBytes = 0;
                    for (int i = start; i < end; i++)
                    {
                        if ((flagsLo[i] & (DirBit | ExistsBit)) != ExistsBit || (reachable != null && !reachable[i])) continue;
                        int p = parents[i];
                        if (i != Root && (hide[i] || (uint)p >= (uint)n || keep[p] == 0))
                        {
                            hidden++;
                            hiddenBytes += metric[i];
                        }
                        else
                        {
                            keep[i] = ExistsBit;
                            if (i != Root) kids++;
                        }
                    }
                    Interlocked.Add(ref survivingKids, kids);
                    Interlocked.Add(ref files, hidden);
                    Interlocked.Add(ref bytes, hiddenBytes);
                }
                if (n <= Stride) CountFiles(0);
                else Parallel.For(0, (n - 1) / Stride + 1, CountFiles);

                int numChunks = (n + 63) >> 6;
                int juncWords = Flags.JunctionBuf != null ? ((n + 31) >> 5) : 0;
                int childCap = Math.Max(1, survivingKids);
                int dirOrderCap = Math.Max(1, survivingDirs);

                var layout = new NativeArenaLayout();
                long offFlags = layout.Reserve<ushort>(n);
                long offJunc = layout.Reserve<uint>(juncWords);
                long offDirChunks = layout.Reserve<DirIndex.Chunk>(numChunks);
                long offParent = layout.Reserve<int>(n);
                long offChildList = layout.Reserve<int>(childCap);
                long offDirChildStart = layout.Reserve<int>(survivingDirs);
                long offDirChildCount = layout.Reserve<int>(survivingDirs);
                long offDirFiles = layout.Reserve<int>(survivingDirs);
                long offDirDirs = layout.Reserve<int>(survivingDirs);
                long offDirOrder = layout.Reserve<int>(dirOrderCap);
                long offSize = layout.Reserve<uint>(n);
                long offAlloc = layout.Reserve<uint>(n);
                long offDirRecent = layout.Reserve<uint>(survivingDirs);
                long offMod = layout.Reserve<long>(n);

                var arena = layout.Allocate(preferFileBacked: true);
                var parent = arena.Slice<int>(offParent, n);
                var modified = arena.Slice<long>(offMod, n);
                CompactFlags flags = null;
                CompactLongs size = null, alloc = null;
                void CopyFlags() => flags = Flags.CopyForFilter(arena.Slice<ushort>(offFlags, n),
                    juncWords > 0 ? arena.Slice<uint>(offJunc, juncWords) : null, keep);
                void CopyTimes()
                {
                    long* src = Modified.Ptr, dst = modified.Ptr;
                    for (int i = 0; i < n; i++)
                        dst[i] = keep[i] == DirBit ? 0 : src[i];
                }
                void CopySize() => size = Size.CopyForFilter(arena.Slice<uint>(offSize, n), keep);
                void CopyAlloc() => alloc = Alloc.CopyForFilter(arena.Slice<uint>(offAlloc, n), keep);
                if (n >= 65536)
                    Parallel.Invoke(() => Parent.CopyTo(parent, n), CopyFlags, CopyTimes, CopySize, CopyAlloc);
                else
                {
                    Parent.CopyTo(parent, n);
                    CopyFlags();
                    CopyTimes();
                    CopySize();
                    CopyAlloc();
                }

                string info = LastBuildInfo;
                var view = BuildCompact(arena, n, parent, flags, size, alloc, modified,
                    NameStart, NameLen, Names, WideNames, FileId,
                    arena.Slice<DirIndex.Chunk>(offDirChunks, numChunks),
                    arena.Slice<int>(offDirFiles, survivingDirs),
                    arena.Slice<int>(offDirDirs, survivingDirs),
                    arena.Slice<int>(offDirChildCount, survivingDirs),
                    arena.Slice<int>(offDirChildStart, survivingDirs),
                    arena.Slice<uint>(offDirRecent, survivingDirs),
                    arena.Slice<int>(offDirOrder, dirOrderCap),
                    arena.Slice<int>(offChildList, childCap),
                    Root, RootPath, Metric, RecentDays);
                LastBuildInfo = info;   // the figures of the scan's own build, which the diagnostics report

                // A folder left empty keeps the time it last changed.
                int* order = view._dirOrder.Ptr;
                long* viewMod = view.Modified.Ptr;
                long* srcMod = Modified.Ptr;
                for (int k = 0; k < view._dirOrderCount; k++)
                {
                    int i = order[k];
                    if (view.ChildCount[i] == 0) viewMod[i] = srcMod[i];
                }

                view.FilteredFrom = this;
                view.FilteredFiles = files;
                view.FilteredBytes = bytes;
                view.RequestedPath = RequestedPath;
                view.VolumeRoot = VolumeRoot;
                view.FileSystem = FileSystem;
                view.ScanMethod = ScanMethod;
                view.Elapsed = Elapsed;
                view.ScannedAt = ScannedAt;
                view.FullScanAt = FullScanAt;
                view.RefreshCount = RefreshCount;
                view.VolumeTotalBytes = VolumeTotalBytes;
                view.VolumeFreeBytes = VolumeFreeBytes;
                view.ScanThreads = ScanThreads;
                view.FromCache = FromCache;
                view.FastScanFailed = FastScanFailed;
                view.WhyStandard = WhyStandard;
                view.OrphanCount = OrphanCount;
                view.Parts = Parts;
                view.MissingParts = MissingParts;
                view.StoppedParts = StoppedParts;
                view.Unanswered = Unanswered;
                view.PartUsedBytes = PartUsedBytes;
                view.DriveSpace = DriveSpace;
                view.DriveTimes = DriveTimes;
                view.FactsByDrive = FactsByDrive;
                view.Notes.AddRange(Notes);
                return view;
            }
        }

        /// <summary>
        /// Takes the contents of another view of the same scan, so that a page drawn from this one shows them without
        /// starting again: Explore keeps its open folders, and its charts the object they were given.
        /// </summary>
        internal void TakeView(FileTree other)
        {
            _arena = other._arena;
            Count = other.Count; Root = other.Root;
            _space = other._space; _detached = other._detached;
            Parent = other.Parent; Size = other.Size; Alloc = other.Alloc; Modified = other.Modified;
            NameStart = other.NameStart; NameLen = other.NameLen; Flags = other.Flags;
            ChildList = other.ChildList; ChildListLength = other.ChildListLength; _childExtent = other._childExtent;
            Names = other.Names; WideNames = other.WideNames; FileId = other.FileId;
            AttachDirMaps(other._dirIndex, other._dirFiles, other._dirDirs, other._dirChildStart, other._dirChildCount, other._dirRecent);
            _dirOrder = other._dirOrder; _dirOrderCount = other._dirOrderCount; _hasDeleted = other._hasDeleted;
            ReachableCount = other.ReachableCount; DeniedCount = other.DeniedCount; HardLinkCount = other.HardLinkCount;
            Metric = other.Metric; RecentDays = other.RecentDays; RecentCutoff = other.RecentCutoff;
            FilteredFrom = other.FilteredFrom; FilteredFiles = other.FilteredFiles; FilteredBytes = other.FilteredBytes;
            RootPath = other.RootPath; RequestedPath = other.RequestedPath; VolumeRoot = other.VolumeRoot;
            VolumeTotalBytes = other.VolumeTotalBytes; VolumeFreeBytes = other.VolumeFreeBytes;
            ScannedAt = other.ScannedAt; FullScanAt = other.FullScanAt; RefreshCount = other.RefreshCount;
            Parts = other.Parts; MissingParts = other.MissingParts; StoppedParts = other.StoppedParts; Unanswered = other.Unanswered; PartUsedBytes = other.PartUsedBytes;
            DriveSpace = other.DriveSpace; DriveTimes = other.DriveTimes;
            Version++;
        }
    }
}
