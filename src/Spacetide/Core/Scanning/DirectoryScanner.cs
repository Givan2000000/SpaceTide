using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core.Scanning
{
    /// <summary>
    /// Parallel directory scanner for any file system, used without administrator rights or for non-NTFS volumes.
    /// It calls NtQueryDirectoryFile directly with large buffers (hundreds of entries per system call), runs one worker
    /// per hardware thread (fewer on spinning disks, more on network shares) over a shared LIFO work stack, and writes
    /// results straight into the struct-of-arrays <see cref="TreeBuilder"/>.  Junctions, symbolic links and mount
    /// points are never followed, so nothing is counted twice; hard links on NTFS are detected by file id and counted once.
    /// </summary>
    public sealed unsafe partial class DirectoryScanner
    {
        struct Entry
        {
            public int NameOfs;     // in the worker's names, one byte a letter; the complement of where in its wide names
            public ushort NameLen;
            public uint Attr;
            public uint Tag;
            public long Size, Alloc, Mtime, FileId;
        }

        struct Work
        {
            public int Id;
            public IntPtr Handle;   // already opened, or zero to resolve the name when dequeued
        }

        sealed class Worker
        {
            public IntPtr Buffer;
            public Entry[] Entries = new Entry[128];
            public byte[] NameBuf = new byte[8192];
            public char[] WideBuf;  // names with a letter beyond U+00FF (made when the first is listed)
            public int Count, NameLen, WideLen;
            public int Dirs;
            public int ListedStart, ListedCount;
            public long ListedBytes;
            public long SelfMtime;  // the listed folder's own last-write time, from its "." entry (0 = none)
#if TESTS
            public long TOpen, TQuery, TClose, TWait, TPathOpen, PathOpens;   // Stopwatch ticks this thread spent in each call, and waiting for work
#endif
        }

#if TESTS
        /// <summary>The developer copy's benchmark: where the threads of the last scan spent their time, all added up
        /// (Stopwatch ticks) - opening folders, listing them, closing them, and waiting for a folder to list.</summary>
        long _tOpen, _tQuery, _tClose, _tWait, _tPathOpen, _pathOpens;
#endif

        readonly TreeBuilder _b;
        readonly ScanProgress _p;
        readonly CancellationToken _ct;
        readonly int _bufferSize;
        bool _shareWideParent;
        // Up to 16 wide folders hold their name-resolution handles until all workers finish so their children
        // open relative to them instead of falling back to full-path walks when the eager handle budget is full.
        sealed class WideParent
        {
            public readonly int Id;
            public readonly IntPtr Handle;
            public WideParent(int id, IntPtr handle) { Id = id; Handle = handle; }
        }
        const int MaxWideParents = 16;
        readonly WideParent[] _wides = new WideParent[MaxWideParents];
        int _wideCount;

        IntPtr FindWideParent(int parentId)
        {
            int n = Math.Min(Volatile.Read(ref _wideCount), MaxWideParents);
            for (int i = 0; i < n; i++)
            {
                var wp = Volatile.Read(ref _wides[i]);
                if (wp != null && wp.Id == parentId) return wp.Handle;
            }
            return IntPtr.Zero;
        }

        bool TryShareWideParent(int id, IntPtr h)
        {
            if (Volatile.Read(ref _wideCount) >= MaxWideParents) return false;
            int slot = Interlocked.Increment(ref _wideCount) - 1;
            if (slot >= MaxWideParents) return false;
            Volatile.Write(ref _wides[slot], new WideParent(id, h));
            return true;
        }
        int _infoClass = Native.FileIdFullDirectoryInformation;
        readonly object _q = new object();
        readonly Stack<Work> _stack = new Stack<Work>();
        int _active, _waiting;
        bool _done;
        bool _sourceLost;
        bool _requireCompleteListing;
        int _missingPaths;
        string _firstError;
        int _root;
        string _rootPath;
        int _openHandles;      // sub folders opened ahead of time (bounded so huge folders can't exhaust kernel memory)
        const int MaxOpenHandles = 4096;

        /// <summary>Benchmark hook: open every folder by full path (the previous behaviour).</summary>
        public static bool NoRelativeOpens;
        /// <summary>Diagnostics: how the last hard-link pass went.</summary>
        public static string LastDedupeInfo = "";

        DirectoryScanner(TreeBuilder b, ScanProgress p, CancellationToken ct, int bufferSize)
        {
            _b = b;
            _p = p;
            _ct = ct;
            _bufferSize = bufferSize;
        }

        internal static bool IsVolumeRoot(string rootPath, VolumeInfo vol) =>
            vol != null && !string.IsNullOrEmpty(vol.Root) &&
            string.Equals(rootPath.TrimEnd(Path.DirectorySeparatorChar), vol.Root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        /// <summary>The drive's used space at this moment.</summary>
        internal static bool UsedBytesNow(VolumeInfo vol, out long used)
        {
            used = 0;
            if (vol == null || string.IsNullOrEmpty(vol.Root)) return false;
            if (!Native.GetDiskFreeSpaceExW(vol.Root, out _, out ulong total, out ulong free) || total == 0) return false;
            used = (long)total - (long)free;
            return true;
        }

        static string NtPath(string path)
        {
            if (path.StartsWith(@"\\?\")) return @"\??\" + path.Substring(4);
            if (path.StartsWith(@"\\")) return @"\??\UNC\" + path.Substring(2);
            return @"\??\" + path;
        }

        bool StopIfDeviceLost(int status)
        {
            if (!Native.DeviceGone(status))
            {
                // Removing a drive mapping can produce an ordinary missing-path error. A missing
                // child is routine, so check the scan root on the first such error and occasionally after.
                // (A folder can lead to a server of its own that is gone, and the rest is there.)
                if ((uint)status is not (0xC0000034 or 0xC000003A) && !Native.ServerGone(status) ||
                    (Interlocked.Increment(ref _missingPaths) & 63) != 1 || Directory.Exists(_rootPath)) return false;
            }
            lock (_q)
            {
                _sourceLost = _done = true;
                Monitor.PulseAll(_q);
            }
            return true;
        }

        public static FileTree Scan(string rootPath, VolumeInfo vol, int threads, ScanProgress progress,
            CancellationToken ct, SizeMetric metric, int recentDays, bool requireCompleteListing = false, bool look = false)
        {
            var sw = Stopwatch.StartNew();
            progress.Method = "Directory enumeration";
            progress.Phase = "Scanning folders";
            if (Elevation.IsAdministrator) Elevation.TryEnablePrivilege("SeBackupPrivilege");

            bool ntfs = vol.IsNtfs;
            // Where the change journal stands before anything is listed: whatever changes from here on (also during
            // this scan) is picked up by the next refresh.
            // Reading what the journal still holds also tells which files are being written right now: Windows will
            // record nothing more about those until they are closed, so a refresh has to look at their folders itself.
            // That reading (tens of megabytes on a busy drive) runs alongside the listing, as it does for Fast scan.
            // A private Delete review and a folder that is only looked at are never refreshed from the change journal.
            var journalAt = !requireCompleteListing && !look && ntfs && vol.IsLocal ? UsnJournal.Query(vol.Root) : default(UsnJournal.Position);
            var history = journalAt.IsValid ? System.Threading.Tasks.Task.Run(() => UsnJournal.OpenFilesForScan(vol, journalAt)) : null;
            var b = new TreeBuilder(1 << 16, 1 << 21, trackFileIds: ntfs);
            try
            {
                int root = b.AddNode(-1, rootPath, NodeFlags.Directory);
                try { b.Modified[root] = Directory.GetLastWriteTimeUtc(rootPath).ToFileTimeUtc(); } catch { }

                var s = new DirectoryScanner(b, progress, ct, vol.Kind == DriveKind.Network ? 64 * 1024 : 256 * 1024)
                {
                    _root = root,
                    _rootPath = rootPath,
                    _requireCompleteListing = requireCompleteListing,
                    _shareWideParent = threads > 1 && ntfs && vol.Kind == DriveKind.Fixed && vol.BusType == "NVMe" && vol.SeekPenalty == false,
                };
                int open = OpenByPathStatus(rootPath, out IntPtr rootHandle);
                if (Native.DeviceGone(open)) throw ScanUnavailableException.ForPath(rootPath);
                if (open != 0) throw new ScanException(string.Format(ScanException.NotOpened, rootPath));
                if (b.FileId != null) b.FileId[root] = Native.FileIdOf(rootHandle);
                s._stack.Push(new Work { Id = root, Handle = rootHandle });
                var live = progress.Live?.TrackFolders == true ? progress.Live.For(rootPath) : null;
                if (live != null)
                {
                    s._listed = new List<LiveFolder>();
                    progress.Records = new LiveRecords(b, root, rootPath, directoryRanges: s.PublishedRanges);
                    live.Listing = s;
                }
                RunWorkers(s, threads, progress, live, ct);
                ct.ThrowIfCancellationRequested();
                if (s._sourceLost) throw ScanUnavailableException.ForPath(rootPath);
                if (requireCompleteListing && Volatile.Read(ref progress.Errors) != 0)
                    throw new ScanException("The folder could not be read in full. Try a folder inside it that can be opened.");

                progress.Phase = "Building tree";
                long listMs = sw.ElapsedMilliseconds;
                long dupBytes = 0;
                int links = ntfs ? DedupeHardLinks(b, root, rootPath, out dupBytes) : 0;
                ct.ThrowIfCancellationRequested();
                long dedupeMs = sw.ElapsedMilliseconds - listMs;
                var tree = FileTree.Build(b, root, rootPath, metric, recentDays);
                b = null;
                tree.HardLinkDuplicateBytes = dupBytes;
                sw.Stop();
                tree.Notes.Add($"Phases: list {listMs:N0} ms, hard links {dedupeMs:N0} ms ({LastDedupeInfo}), build {sw.ElapsedMilliseconds - listMs - dedupeMs:N0} ms ({FileTree.LastBuildInfo})");
#if TESTS
                double Seconds(long ticks) => ticks / (double)Stopwatch.Frequency;
                tree.Notes.Add($"The {threads} threads' time while listing, added up: {Seconds(s._tOpen):N1} s opening folders relative to their parent, " +
                               $"{Seconds(s._tPathOpen):N1} s opening {s._pathOpens:N0} by their whole path, {Seconds(s._tQuery):N1} s listing them, " +
                               $"{Seconds(s._tClose):N1} s closing them, {Seconds(s._tWait):N1} s waiting for a folder to list (of {threads * listMs / 1000.0:N1} s)");
#endif
                tree.Elapsed = sw.Elapsed;
                tree.ScanMethod = "Directory enumeration";
                tree.ScanThreads = threads;
                tree.FileSystem = vol.FileSystem;
                tree.VolumeRoot = vol.Root;
                tree.VolumeTotalBytes = vol.TotalBytes;
                tree.VolumeFreeBytes = vol.FreeBytes;
                if (history != null) tree.ReadJournalLater(journalAt, history);
                // used space is read now, at the end, so that what was written during the scan is on both sides
                if (IsVolumeRoot(rootPath, vol) && UsedBytesNow(vol, out long usedNow))
                    tree.GapAtFullScan = usedNow - tree.Alloc[tree.Root];
                if (s._firstError != null) tree.Notes.Add("First error: " + s._firstError);
                if (links > 0) tree.Notes.Add($"{links:N0} hard-linked files counted once.");
                progress.Phase = "Done";
                return tree;
            }
            finally
            {
                b?.Dispose();
            }
        }

        static void RunWorkers(DirectoryScanner s, int threads, ScanProgress progress, LiveScan.Part live, CancellationToken ct)
        {
            threads = Math.Max(1, Math.Min(threads, 64));
            try
            {
                using (ct.Register(() => { lock (s._q) { s._done = true; Monitor.PulseAll(s._q); } }))
                {
                    var list = new Thread[threads];
                    int started = 0;
                    try
                    {
                        for (; started < list.Length; started++)
                        {
                            list[started] = new Thread(StuckCalls.Shared(s.WorkerLoop)) { IsBackground = true, Name = "scan-" + started, Priority = progress.WorkerPriority };
                            list[started].Start();
                        }
                    }
                    finally
                    {
                        // The shared directory handle must outlive every worker, even if starting a later one failed.
                        for (int i = 0; i < started; i++) list[i].Join();
                    }
                }
            }
            finally
            {
                if (live != null)
                {
                    lock (s._q) s._listed = null; // stop copying entries before hard-link resolution changes them
                    progress.Records.Close();
                    progress.Records = null;
                    live.Listing = null;
                    while (s._priority.Count > 0) s._stack.Push(s._priority.Pop());
                }
                int wideN = Math.Min(s._wideCount, MaxWideParents);
                for (int i = 0; i < wideN; i++)
                    if (s._wides[i] != null) Native.NtClose(s._wides[i].Handle);
                // after a cancel, close folders that were opened ahead of time but never listed
                while (s._stack.Count > 0)
                {
                    var w = s._stack.Pop();
                    if (w.Handle != IntPtr.Zero) Native.NtClose(w.Handle);
                }
            }
        }

        void WorkerLoop()
        {
            // Return the listing pages to Windows when the worker exits, before building the tree.
            using var buffer = new NativeScratch<byte>(_bufferSize);
            var w = new Worker { Buffer = (IntPtr)buffer.Ptr };
            var local = new List<Work>(128);
            try
            {
                while (true)
                {
                    // between folders, holding nothing: a paused worker is not counted as listing one, so the scan
                    // does not end while folders are waiting for it
                    _p.WaitWhilePaused(_ct);
                    Work item;
                    lock (_q)
                    {
                        while (_stack.Count == 0 && _priority.Count == 0 && !_done)
                        {
                            if (_active == 0) { _done = true; Monitor.PulseAll(_q); break; }
                            _waiting++;
#if TESTS
                            long waitFrom = Stopwatch.GetTimestamp();
#endif
                            Monitor.Wait(_q);
#if TESTS
                            w.TWait += Stopwatch.GetTimestamp() - waitFrom;
#endif
                            _waiting--;
                        }
                        if (_done) return;
                        if (_listed != null) UpdatePreference(_p.Live.PreferredPath);
                        item = _priority.Count > 0 ? _priority.Pop() : _stack.Pop();
                        _active++;
                    }

                    local.Clear();
                    try
                    {
                        ProcessDirectory(w, item, local);
                    }
                    catch (OperationCanceledException) when (_ct.IsCancellationRequested) { }
                    catch (Exception ex)
                    {
                        RecordListingError();
                        if (_firstError == null) _firstError = _b.PathOf(item.Id, _root, _rootPath) + ": " + ex.Message;
                    }

                    lock (_q)
                    {
                        if (_listed != null && !_sourceLost && !_ct.IsCancellationRequested) PublishFolder(item.Id, w, local.Count);
                        var queue = InPreferredFolder(item.Id) ? _priority : _stack;
                        for (int i = 0; i < local.Count; i++)
                        {
                            var child = local[i];
                            (child.Id == _preferred ? _priority : queue).Push(child);
                        }
                        _active--;
                        if (local.Count > 0)
                        {
                            int wake = Math.Min(local.Count, _waiting);
                            for (int i = 0; i < wake; i++) Monitor.Pulse(_q);
                        }
                        else if (_active == 0 && _stack.Count == 0 && _priority.Count == 0)
                        {
                            _done = true;
                            Monitor.PulseAll(_q);
                        }
                    }
#if TESTS
                    _p.Live?.ListedForTest?.Invoke(_rootPath, item.Id);
#endif
                }
            }
            finally
            {
#if TESTS
                Interlocked.Add(ref _tOpen, w.TOpen);
                Interlocked.Add(ref _tQuery, w.TQuery);
                Interlocked.Add(ref _tClose, w.TClose);
                Interlocked.Add(ref _tWait, w.TWait);
                Interlocked.Add(ref _tPathOpen, w.TPathOpen);
                Interlocked.Add(ref _pathOpens, w.PathOpens);
#endif
            }
        }

        void ProcessDirectory(Worker w, Work item, List<Work> subdirs, IntPtr match = default)
        {
            w.ListedCount = 0;
            w.ListedBytes = 0;
            IntPtr h = item.Handle;
            if (h != IntPtr.Zero) Interlocked.Decrement(ref _openHandles);
            else
            {
                int parentId;
                _b.BeginWrite();
                try { parentId = _b.Parent[item.Id]; }
                finally { _b.EndWrite(); }
                IntPtr wideHandle = FindWideParent(parentId);
                if (wideHandle != IntPtr.Zero)
                {
#if TESTS
                    long openFrom = Stopwatch.GetTimestamp();
#endif
                    int status = OpenByBuilderName(wideHandle, _b, item.Id, out h);
#if TESTS
                    w.TOpen += Stopwatch.GetTimestamp() - openFrom;
#endif
                    if (status == Native.STATUS_ACCESS_DENIED)
                    {
                        MarkDenied(item.Id);
                        return;
                    }
                    if (status != 0) h = IntPtr.Zero; // retry by full path, as for an eager open
                    if (status != 0 && StopIfDeviceLost(status)) return;
                }
                if (h == IntPtr.Zero)
                {
#if TESTS
                    long pathFrom = Stopwatch.GetTimestamp();
                    w.PathOpens++;
#endif
                    int status = OpenByPathStatus(_b.PathOf(item.Id, _root, _rootPath), out h);
                    if (status != 0)
                    {
                        if (StopIfDeviceLost(status)) return;
                        h = IntPtr.Zero;
                    }
#if TESTS
                    w.TPathOpen += Stopwatch.GetTimestamp() - pathFrom;
#endif
                }
                if (h == IntPtr.Zero)
                {
                    MarkDenied(item.Id);
                    return;
                }
            }
            bool shared = false;
            try
            {
                if ((++w.Dirs & 127) == 0) _p.CurrentPath = _b.PathOf(item.Id, _root, _rootPath);
                shared = ListAndRecord(w, item, h, subdirs, match);
            }
            finally
            {
#if TESTS
                long closeFrom = Stopwatch.GetTimestamp();
#endif
                if (!shared) Native.NtClose(h);
#if TESTS
                w.TClose += Stopwatch.GetTimestamp() - closeFrom;
#endif
            }
        }

        bool ListAndRecord(Worker w, Work item, IntPtr h, List<Work> subdirs, IntPtr match = default)
        {
            w.Count = 0;
            w.NameLen = 0;
            w.WideLen = 0;
            w.SelfMtime = 0;
            byte restart = 1;
            while (true)
            {
                // One large directory can require thousands of reads before the next
                // work item. Honor Pause and Stop between batches, outside the queue lock.
                if (restart == 0) _p.WaitWhilePaused(_ct);
                _ct.ThrowIfCancellationRequested();
                int cls = Volatile.Read(ref _infoClass);
#if TESTS
                long queryFrom = Stopwatch.GetTimestamp();
#endif
                int status = Native.NtQueryDirectoryFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _,
                    (void*)w.Buffer, (uint)_bufferSize, cls, 0, match, restart);
#if TESTS
                if (_p.Live?.DirectoryStatusForTest is { } simulate) status = simulate(item.Id, status);
                w.TQuery += Stopwatch.GetTimestamp() - queryFrom;
#endif
                restart = 0;
                if (status == Native.STATUS_NO_MORE_FILES || status == Native.STATUS_NO_SUCH_FILE) break;
                if (status != Native.STATUS_SUCCESS)
                {
                    if (StopIfDeviceLost(status)) return false;
                    if ((status == Native.STATUS_INVALID_INFO_CLASS || status == Native.STATUS_NOT_SUPPORTED ||
                         status == Native.STATUS_INVALID_PARAMETER) && cls != Native.FileDirectoryInformation)
                    {
                        int next = cls == Native.FileIdFullDirectoryInformation ? Native.FileFullDirectoryInformation : Native.FileDirectoryInformation;
                        Interlocked.CompareExchange(ref _infoClass, next, cls);
                        w.Count = 0;
                        w.NameLen = 0;
                        w.WideLen = 0;
                        restart = 1;
                        continue;
                    }
                    // Unreadable - also when it failed part-way: what was listed is kept, and the folder is marked as
                    // not read in full ("size may be incomplete") instead of passing for complete.  One error, counted
                    // once (MarkDenied counts it).
                    MarkDenied(item.Id);
                    if (_requireCompleteListing) return false;
                    break;
                }
                // Keep asking until Windows says "no more": an answer that leaves the buffer half empty does not mean
                // the folder is finished (stopping there missed 126,533 of 132,234 folders under C:\Windows).
                Parse(w, (byte*)w.Buffer, cls);
            }
            // The folder's own time comes from its "." entry.  The copy in the parent's listing can lag behind (Windows
            // updates it lazily), which would make two scans of an unchanged folder disagree.
            bool updateMtime = w.SelfMtime != 0 && _b.FileId != null; // NTFS only: other file systems are left as they were
            if (w.Count == 0)
            {
                if (updateMtime)
                {
                    _b.BeginWrite();
                    try { _b.Modified[item.Id] = w.SelfMtime; }
                    finally { _b.EndWrite(); }
                }
                return false;
            }

            int k = w.Count;
            int baseId = _b.ReserveNodes(k);
            int nameBase = _b.ReserveNames(w.NameLen);
            int wideBase = _b.ReserveWide(w.WideLen);
            long files = 0, dirs = 0, bytes = 0;
            _b.BeginWrite();
            try
            {
                int* parent = _b.Parent.Ptr;
                int* nameStart = _b.NameStart.Ptr;
                ushort* nameLen = _b.NameLen.Ptr;
                long* size = _b.Size.Ptr;
                long* alloc = _b.Alloc.Ptr;
                long* mod = _b.Modified.Ptr;
                NodeFlags* flags = _b.Flags.Ptr;
                long* fileIds = _b.FileId != null ? _b.FileId.Ptr : null;
                if (updateMtime) mod[item.Id] = w.SelfMtime;
                _b.CopyNamesFrom(w.NameBuf, 0, nameBase, w.NameLen);
                if (w.WideLen > 0) _b.CopyWideFrom(w.WideBuf, 0, wideBase, w.WideLen);
                for (int i = 0; i < k; i++)
                {
                    ref Entry e = ref w.Entries[i];
                    int id = baseId + i;
                    parent[id] = item.Id;
                    nameStart[id] = e.NameOfs >= 0 ? nameBase + e.NameOfs : e.NameOfs - wideBase;
                    nameLen[id] = e.NameLen;
                    mod[id] = e.Mtime;
                    NodeFlags f = NodeFlags.Exists | MapAttributes(e.Attr, e.Tag);
                    if ((e.Attr & Native.FILE_ATTRIBUTE_DIRECTORY) != 0)
                    {
                        f |= NodeFlags.Directory;
                        if ((e.Attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && IsLinkTag(e.Tag)) f |= NodeFlags.Junction;
                        size[id] = 0;
                        alloc[id] = 0;
                        dirs++;
                    }
                    else
                    {
                        size[id] = e.Size;
                        alloc[id] = e.Alloc;
                        files++;
                        bytes += e.Alloc;
                    }
                    if (fileIds != null) fileIds[id] = e.FileId;
                    flags[id] = f;
                }
            }
            finally
            {
                _b.EndWrite();
            }

            // Open sub folders now, relative to this (still open) folder: Windows resolves one name instead of
            // re-walking the full path from the drive root.  Beyond a handle budget they are opened by path later.
            w.ListedStart = baseId;
            w.ListedCount = k;
            w.ListedBytes = bytes;
            if (subdirs == null) return false; // only the opened folder is needed while a sequential drive index is being read
            bool share = false;
            // Thousands of eager opens would block publication and leave the other workers waiting.
            // Keep parent handles for wide folders so workers open children by their original name.
            if (_shareWideParent && !NoRelativeOpens && dirs >= 256)
                share = TryShareWideParent(item.Id, h);
            for (int i = 0; i < k; i++)
            {
                ref Entry e = ref w.Entries[i];
                if ((e.Attr & Native.FILE_ATTRIBUTE_DIRECTORY) == 0) continue;
                if ((e.Attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && IsLinkTag(e.Tag)) continue;
                IntPtr ch = IntPtr.Zero;
                if (!share && !NoRelativeOpens && Volatile.Read(ref _openHandles) < MaxOpenHandles)
                {
                    // Always by name.  Opening by file id is cheaper in a micro-benchmark, but it bypasses folder
                    // virtualisation (packaged apps, containers): the same folder then lists different contents.
                    int st;
#if TESTS
                    long openFrom = Stopwatch.GetTimestamp();
#endif
                    st = OpenByName(h, w.NameBuf, w.WideBuf, e.NameOfs, e.NameLen, out ch);
#if TESTS
                    w.TOpen += Stopwatch.GetTimestamp() - openFrom;
#endif
                    if (st == 0) Interlocked.Increment(ref _openHandles);
                    else
                    {
                        ch = IntPtr.Zero;
                        if (StopIfDeviceLost(st)) return share;
                        if (st == Native.STATUS_ACCESS_DENIED)
                        {
                            MarkDenied(baseId + i);
                            if (_requireCompleteListing) return share;
                            continue;
                        }
                    }
                }
                subdirs.Add(new Work { Id = baseId + i, Handle = ch });
            }
            Interlocked.Add(ref _p.Files, files);
            Interlocked.Add(ref _p.Dirs, dirs);
            Interlocked.Add(ref _p.Bytes, bytes);
            return share;
        }

        /// <summary>Junctions, symlinks, mount points and other "name surrogate" reparse points are not followed.
        /// With no tag information available (FileDirectoryInformation fallback) every reparse directory is treated as a link.</summary>
        static bool IsLinkTag(uint tag) => tag == 0 || (tag & Native.IO_REPARSE_TAG_NAME_SURROGATE_BIT) != 0;

        void MarkDenied(int id)
        {
            _b.BeginWrite();
            try { _b.Flags[id] |= NodeFlags.Denied; }
            finally { _b.EndWrite(); }
            RecordListingError();
        }

        void RecordListingError()
        {
            Interlocked.Increment(ref _p.Errors);
            if (!_requireCompleteListing) return;
            lock (_q)
            {
                _done = true;
                Monitor.PulseAll(_q);
            }
        }

        static void Parse(Worker w, byte* p, int cls)
        {
            while (true)
            {
                byte[] nameBuf = w.NameBuf;
                fixed (byte* nameDst = nameBuf)
                {
                    while (true)
                    {
                        uint next = *(uint*)p;
                        uint attr = *(uint*)(p + 56);
                        uint nameBytes = *(uint*)(p + 60);
                        char* name;
                        uint tag = 0;
                        long fileId = 0;
                        if (cls == Native.FileIdFullDirectoryInformation)
                        {
                            tag = *(uint*)(p + 64);
                            fileId = *(long*)(p + 72);
                            name = (char*)(p + 80);
                        }
                        else if (cls == Native.FileFullDirectoryInformation)
                        {
                            tag = *(uint*)(p + 64);
                            name = (char*)(p + 68);
                        }
                        else
                        {
                            name = (char*)(p + 64);
                        }
                        int nlen = (int)(nameBytes / 2);
                        bool dots = (nlen == 1 && name[0] == '.') || (nlen == 2 && name[0] == '.' && name[1] == '.');
                        if (dots && nlen == 1) w.SelfMtime = *(long*)(p + 24);
                        if (nlen > 0 && nlen <= ushort.MaxValue && !dots)
                        {
                            if (w.NameLen + nlen > nameBuf.Length)
                            {
                                // Exit the fixed block to grow w.NameBuf, then re-pin and resume at the same entry.
                                Array.Resize(ref w.NameBuf, Math.Max(nameBuf.Length * 2, w.NameLen + nlen));
                                break;
                            }
                            if (w.Count == w.Entries.Length) Array.Resize(ref w.Entries, w.Count * 2);
                            bool narrow = Letters.TryNarrow(name, nameDst + w.NameLen, nlen);
                            ref Entry e = ref w.Entries[w.Count++];
                            if (narrow)
                            {
                                e.NameOfs = w.NameLen;
                                w.NameLen += nlen;
                            }
                            else
                            {
                                if (w.WideBuf == null) w.WideBuf = new char[Math.Max(256, nlen)];
                                else if (w.WideLen + nlen > w.WideBuf.Length) Array.Resize(ref w.WideBuf, Math.Max(w.WideBuf.Length * 2, w.WideLen + nlen));
                                fixed (char* dst = w.WideBuf) Buffer.MemoryCopy(name, dst + w.WideLen, nameBytes, nameBytes);
                                e.NameOfs = ~w.WideLen;
                                w.WideLen += nlen;
                            }
                            e.NameLen = (ushort)nlen;
                            e.Attr = attr;
                            e.Tag = (attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ? tag : 0;
                            e.Mtime = *(long*)(p + 24);
                            e.Size = *(long*)(p + 40);
                            e.Alloc = *(long*)(p + 48);
                            e.FileId = fileId;
                        }
                        if (next == 0) return;
                        p += next;
                    }
                }
            }
        }

        /// <summary>Opens a folder by its name from <paramref name="b"/>, copying the name under a shared read lock before the kernel call.</summary>
        static int OpenByBuilderName(IntPtr parent, TreeBuilder b, int id, out IntPtr handle)
        {
            int start, len;
            char* stackBuf = stackalloc char[1024];
            string longName = null;
            b.BeginWrite();
            try
            {
                start = b.NameStart[id];
                len = b.NameLen[id];
                if (len > 1024)
                {
                    longName = Letters.Text(b.Names.Ptr, b.WideNames.Ptr, start, len);
                }
                else if (start < 0)
                {
                    Buffer.MemoryCopy(b.WideNames.Ptr + ~start, stackBuf, 2L * len, 2L * len);
                }
                else
                {
                    Letters.Widen(b.Names.Ptr + start, stackBuf, len);
                }
            }
            finally { b.EndWrite(); }
            if (longName != null)
                fixed (char* name = longName) return Native.OpenDirectory(parent, name, len, out handle);
            return Native.OpenDirectory(parent, stackBuf, len, out handle);
        }

        /// <summary>Opens a folder by its name, in either pool of names (<see cref="FileTree.Names"/>).</summary>
        static int OpenByName(IntPtr parent, byte[] names, char[] wide, int start, int len, out IntPtr handle)
        {
            if (start < 0)
                fixed (char* name = &wide[~start]) return Native.OpenDirectory(parent, name, len, out handle);
            if (len > 1024)
            {
                string text = Letters.Text(names, start, len);
                fixed (char* name = text) return Native.OpenDirectory(parent, name, len, out handle);
            }
            char* letters = stackalloc char[len];
            fixed (byte* from = &names[start]) Letters.Widen(from, letters, len);
            return Native.OpenDirectory(parent, letters, len, out handle);
        }

        const uint InterestingAttributes = Native.FILE_ATTRIBUTE_HIDDEN | Native.FILE_ATTRIBUTE_SYSTEM | Native.FILE_ATTRIBUTE_READONLY |
            Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_ENCRYPTED |
            Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
            Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        /// <summary>The attributes a file has by what the scan keeps of them.  A link is one, a file that Windows packed is none.</summary>
        internal static uint AttributesOf(NodeFlags f)
        {
            uint a = 0;
            if ((f & NodeFlags.Directory) != 0) a |= Native.FILE_ATTRIBUTE_DIRECTORY;
            if ((f & NodeFlags.Hidden) != 0) a |= Native.FILE_ATTRIBUTE_HIDDEN;
            if ((f & NodeFlags.System) != 0) a |= Native.FILE_ATTRIBUTE_SYSTEM;
            if ((f & NodeFlags.ReadOnly) != 0) a |= Native.FILE_ATTRIBUTE_READONLY;
            if ((f & NodeFlags.Compressed) != 0) a |= Native.FILE_ATTRIBUTE_COMPRESSED;
            if ((f & NodeFlags.Sparse) != 0) a |= Native.FILE_ATTRIBUTE_SPARSE_FILE;
            if ((f & NodeFlags.Encrypted) != 0) a |= Native.FILE_ATTRIBUTE_ENCRYPTED;
            if ((f & NodeFlags.Offline) != 0) a |= Native.FILE_ATTRIBUTE_OFFLINE;
            if ((f & NodeFlags.Junction) != 0 || (f & (NodeFlags.Reparse | NodeFlags.Compressed | NodeFlags.Offline)) == NodeFlags.Reparse) a |= Native.FILE_ATTRIBUTE_REPARSE_POINT;
            return a;
        }

        internal static NodeFlags MapAttributes(uint a, uint tag)
        {
            if ((a & InterestingAttributes) == 0) return 0;
            NodeFlags f = 0;
            if ((a & Native.FILE_ATTRIBUTE_HIDDEN) != 0) f |= NodeFlags.Hidden;
            if ((a & Native.FILE_ATTRIBUTE_SYSTEM) != 0) f |= NodeFlags.System;
            if ((a & Native.FILE_ATTRIBUTE_READONLY) != 0) f |= NodeFlags.ReadOnly;
            if ((a & Native.FILE_ATTRIBUTE_COMPRESSED) != 0) f |= NodeFlags.Compressed;
            if ((a & Native.FILE_ATTRIBUTE_SPARSE_FILE) != 0) f |= NodeFlags.Sparse;
            if ((a & Native.FILE_ATTRIBUTE_ENCRYPTED) != 0) f |= NodeFlags.Encrypted;
            if ((a & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && !CloudFiles.IsTag(tag))
            {
                f |= NodeFlags.Reparse;
                if (tag == Native.IO_REPARSE_TAG_WOF) f |= NodeFlags.Compressed;
            }
            if ((a & (Native.FILE_ATTRIBUTE_OFFLINE | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN)) != 0)
                f |= NodeFlags.Offline;
            return f;
        }

        // ------------------------------------------------------------------ hard links

        /// <summary>
        /// Files with the same NTFS file id are one file with several names.  Count it once: at a location outside
        /// Windows\WinSxS when there is one (so WinSxS shows only what component cleanup can actually reclaim),
        /// otherwise at the alphabetically first path.
        /// <paramref name="restore"/> (used when an existing tree is refreshed) first undoes an earlier pass: names that
        /// were zeroed as duplicates get the size of their group back before the group is judged again.
        /// </summary>
        internal static int DedupeHardLinks(TreeBuilder b, int root, string rootPath, out long duplicateBytes, bool restore = false)
        {
            duplicateBytes = 0;
            int n = b.Count;
            var ids = b.FileId;
            var flags = b.Flags;
            const NodeFlags FileMask = NodeFlags.Exists | NodeFlags.Directory;
            var dsw = Stopwatch.StartNew();
            LastDedupeInfo = "";

            // A repeated bit is only a hint. Bound the filter by the number of nodes,
            // even for a tiny folder on a large volume or a sparse set of inode numbers.
            const int SmallWords = 128;
            int mask = SmallWords * 64 - 1;

            // A sample affects capacity only. Sparse IDs benefit from a wider
            // filter, but a single high record must not set the allocation size.
            long sample = 0;
            for (int i = 0; i < Math.Min(128, n); i++) sample |= ids[i];
            long limit = Math.Min(n * 16L, (1 << 25) - 1);
            long target = Math.Max(n, Math.Min(limit, sample & 0xFFFFFFFFFFFFL));
            while (mask < target && mask < 0x3fffffff) mask = (mask << 1) | 1;
            int words = (mask >> 6) + 1;
            long maxRec = -1;
            int candidates = 0, hits = 0, prior = 0, groupCount = 0;
            bool confirmed = false;
            const NodeFlags WasLinked = NodeFlags.HardLink | NodeFlags.LinkDuplicate;
            LinkGroup[] all;
            List<int>[] more = null;
            using (var maps = new NativeScratch<ulong>(words == SmallWords ? 0 : 2 * words))
            {
                ulong* seen = maps.Ptr;
                if (words == SmallWords)
                {
                    ulong* small = stackalloc ulong[2 * SmallWords];
                    seen = small;
                    for (int j = 0; j < 2 * SmallWords; j++) seen[j] = 0;
                }
                ulong* multi = seen + words;
                for (int i = 0; i < n; i++)
                {
                    var f = flags[i];
                    if ((f & FileMask) != NodeFlags.Exists) continue;
                    long id = ids[i];
                    if (id == 0 || id == -1) continue;
                    long rec = id & 0xFFFFFFFFFFFFL;
                    if (rec > maxRec) maxRec = rec;
                    candidates++;
                    if (restore && (f & WasLinked) != 0) prior++;
                    // Fold the two halves of the record number for widely spaced IDs.
                    int key = (int)(id ^ (id >> 24)) & mask;
                    int w = key >> 6;
                    ulong bit = 1UL << (key & 63);
                    if ((seen[w] & bit) != 0) { multi[w] |= bit; hits++; }
                    else seen[w] |= bit;
                }
                if (hits == 0 && prior == 0) return 0;

                // A pair normally takes one slot. More aliases or collisions
                // only affect capacity. Compare the full ID before grouping.
                int capacity = Math.Max(hits, prior);
                int bits = 4;
                while (bits < 30 && (1 << bits) < capacity) bits++;
                var heads = new int[1 << bits];
                all = new LinkGroup[capacity];
                for (int i = 0; i < n; i++)
                {
                    // Most IDs are unique. Only revisit the flags for possible
                    // matches and for names that may need their size restored.
                    long id = ids[i];
                    int key = (int)(id ^ (id >> 24)) & mask;
                    if ((multi[key >> 6] & (1UL << (key & 63))) == 0 &&
                        (!restore || (flags[i] & WasLinked) == 0)) continue;
                    if (id == 0 || id == -1 || (flags[i] & FileMask) != NodeFlags.Exists) continue;

                    // Compare every bit, including the sequence number. One-based
                    // chain indices allow node zero and all valid 64-bit identities.
                    int slot = (int)(unchecked((ulong)id * 11400714819323198485UL) >> (64 - bits));
                    int entry = heads[slot];
                    while (entry != 0 && ids[all[entry - 1].First] != id) entry = all[entry - 1].Collision;
                    if (entry == 0)
                    {
                        if (groupCount == all.Length)
                        {
                            Array.Resize(ref all, groupCount + Math.Min(n - groupCount, groupCount));
                            if (more != null) Array.Resize(ref more, all.Length);
                        }
                        all[groupCount] = new LinkGroup { First = i, Second = -1, Collision = heads[slot] };
                        heads[slot] = ++groupCount;
                    }
                    else
                    {
                        ref var group = ref all[entry - 1];
                        if (group.Second < 0) { group.Second = i; confirmed = true; }
                        else
                        {
                            more ??= new List<int>[all.Length];
                            (more[entry - 1] ??= new List<int>()).Add(i);
                        }
                    }
                }
            }
            if (!confirmed && prior == 0) return 0;
            long groupMs = dsw.ElapsedMilliseconds;
            int ties = 0;

            using (var sxsMemo = new NativeScratch<byte>(n)) // per folder: 0 unknown, 1 not under WinSxS, 2 under WinSxS
            {
                IntPtr memoInt = (IntPtr)sxsMemo.Ptr;
                int linked = 0;
                long dupTotal = 0;
                // Groups are independent of each other (each touches only its own entries), so they are resolved on all
                // cores: the work is dominated by memory look-ups along each name's folder chain.
                void Resolve(int start, int end)
                {
                    byte* memo = (byte*)memoInt;
                    char[] bufA = Array.Empty<char>(), bufB = Array.Empty<char>();
                    long dup = 0;
                    int localLinked = 0, localTies = 0;
                    for (int gi = start; gi < end; gi++)
                    {
                        if (all[gi].Second < 0 && (!restore || (flags[all[gi].First] & WasLinked) == 0)) continue;
                        if (ResolveGroup(b, all[gi], more?[gi], root, rootPath, restore, memo,
                            ref bufA, ref bufB, ref dup, ref localTies)) localLinked++;
                    }
                    Interlocked.Add(ref dupTotal, dup);
                    Interlocked.Add(ref linked, localLinked);
                    Interlocked.Add(ref ties, localTies);
                }
                if (groupCount <= 512) Resolve(0, groupCount);
                else System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, groupCount, 512),
                    range => Resolve(range.Item1, range.Item2));
                duplicateBytes = dupTotal;
                LastDedupeInfo = $"{candidates:N0} files, highest record {maxRec:N0}, {linked:N0} groups ({ties:N0} tie-breaks), grouping {groupMs} ms, resolving {dsw.ElapsedMilliseconds - groupMs} ms";
                return linked;
            }
        }

        struct LinkGroup
        {
            public int First, Second, Collision;
            public int At(int i, List<int> more) => i == 0 ? First : i == 1 ? Second : more[i - 2];
        }

        /// <summary>Decides which name of one multi-name file carries its size. True when the file really has several names.</summary>
        static bool ResolveGroup(TreeBuilder b, LinkGroup g, List<int> more, int root, string rootPath, bool restore, byte* sxsMemo,
            ref char[] bufA, ref char[] bufB, ref long duplicateBytes, ref int ties)
        {
            var flags = b.Flags;
            int count = g.Second < 0 ? 1 : 2 + (more?.Count ?? 0);
            if (restore)
            {
                // Undo the earlier pass.  A duplicate name was zeroed; give it the size its file had (kept at the
                // earlier primary name), or failing that the largest size any freshly listed name reports.
                long size = 0, alloc = 0;
                bool fromPrimary = false, anySource = false;
                for (int j = 0; j < count; j++)
                    if ((flags[g.At(j, more)] & NodeFlags.LinkDuplicate) == 0) { anySource = true; break; }
                // every remaining name was a zeroed duplicate (the name that carried the size is gone): ask the file
                if (!anySource) Native.QueryFileSize(b.PathOf(g.First, root, rootPath), out size, out alloc);
                for (int j = 0; j < count; j++)
                {
                    int id = g.At(j, more);
                    if ((flags[id] & NodeFlags.LinkDuplicate) != 0) continue;
                    bool primary = (flags[id] & NodeFlags.HardLink) != 0;
                    if (primary && !fromPrimary) { size = b.Size[id]; alloc = b.Alloc[id]; fromPrimary = true; }
                    else if (!fromPrimary && b.Alloc[id] >= alloc) { size = b.Size[id]; alloc = b.Alloc[id]; }
                }
                for (int j = 0; j < count; j++)
                {
                    int id = g.At(j, more);
                    if ((flags[id] & NodeFlags.LinkDuplicate) != 0) { b.Size[id] = size; b.Alloc[id] = alloc; }
                    flags[id] &= ~(NodeFlags.HardLink | NodeFlags.LinkDuplicate);
                }
            }
            if (count < 2) return false;
            // Windows keeps a size and a date with each name and only brings up to date the one a program wrote through:
            // where the names disagree, the file is asked.
            for (int j = 1; j < count; j++)
            {
                int other = g.At(j, more);
                if (b.Size[other] == b.Size[g.First] && b.Alloc[other] == b.Alloc[g.First] && b.Modified[other] == b.Modified[g.First]) continue;
                if (Native.QueryFile(b.PathOf(g.First, root, rootPath), out long size, out long alloc, out long modified))
                    for (int k = 0; k < count; k++)
                    {
                        int id = g.At(k, more);
                        b.Size[id] = size;
                        b.Alloc[id] = alloc;
                        b.Modified[id] = modified;
                    }
                break;
            }

            int best = -1;
            bool bestSxs = true;
            bool tie = false;
            for (int j = 0; j < count; j++)
            {
                int id = g.At(j, more);
                bool sxs = UnderWinSxS(b, id, root, sxsMemo);
                if (best < 0 || (bestSxs && !sxs)) { best = id; bestSxs = sxs; tie = false; }
                else if (sxs == bestSxs) tie = true;
            }
            if (tie)
            {
                ties++;
                best = -1;
                int bestLen = 0;
                for (int j = 0; j < count; j++)
                {
                    int id = g.At(j, more);
                    if (UnderWinSxS(b, id, root, sxsMemo) != bestSxs) continue;
                    int len = RelativePath(b, id, root, ref bufB);
                    if (best < 0 || ComparePaths(bufB, len, bufA, bestLen) < 0)
                    {
                        best = id;
                        bestLen = len;
                        var tmp = bufA; bufA = bufB; bufB = tmp;
                    }
                }
            }
            for (int j = 0; j < count; j++)
            {
                int id = g.At(j, more);
                if (id == best) flags[id] |= NodeFlags.HardLink;
                else
                {
                    flags[id] |= NodeFlags.LinkDuplicate;
                    duplicateBytes += b.Size[id];
                    b.Size[id] = 0;
                    b.Alloc[id] = 0;
                }
            }
            return true;
        }

        /// <summary>Writes the path of <paramref name="id"/> below the scan root into <paramref name="buf"/> (no allocation once warm).</summary>
        static int RelativePath(TreeBuilder b, int id, int root, ref char[] buf)
        {
            int len = 0, guard = 0;
            for (int v = id; v != root && v >= 0 && guard < 4096; v = b.Parent[v], guard++) len += b.NameLen[v] + 1;
            if (buf.Length < len) buf = new char[Math.Max(len, buf.Length == 0 ? 512 : buf.Length * 2)];
            int pos = len;
            guard = 0;
            for (int v = id; v != root && v >= 0 && guard < 4096; v = b.Parent[v], guard++)
            {
                int nl = b.NameLen[v];
                pos -= nl;
                Letters.CopyTo(b.Names.Ptr, b.WideNames.Ptr, b.NameStart[v], nl, buf, pos);
                buf[--pos] = '\\';
            }
            return len;
        }

        /// <summary>Same order as string.Compare(a, b, OrdinalIgnoreCase).</summary>
        static int ComparePaths(char[] a, int la, char[] b, int lb)
        {
            int m = Math.Min(la, lb);
            for (int i = 0; i < m; i++)
            {
                char x = a[i], y = b[i];
                if (x == y) continue;
                x = char.ToUpperInvariant(x);
                y = char.ToUpperInvariant(y);
                if (x != y) return x < y ? -1 : 1;
            }
            return la.CompareTo(lb);
        }

        static bool UnderWinSxS(TreeBuilder b, int id, int root, byte* memo)
        {
            int dir = b.Parent[id];
            if (dir < 0 || dir == root) return false;
            if (memo[dir] != 0) return memo[dir] == 2;
            // walk up until a folder with a known answer (or the root), then fill in the folders passed on the way
            byte result = 1;
            int stop = -1, guard = 0;
            for (int v = dir; v >= 0 && v != root && guard < 512; v = b.Parent[v], guard++)
            {
                if (memo[v] != 0) { result = memo[v]; stop = v; break; }
                int p = b.Parent[v];
                if (p >= 0 && b.NameIsUnlocked(v, "WinSxS") && b.NameIsUnlocked(p, "Windows")) { result = 2; stop = p; break; }
            }
            guard = 0;
            for (int v = dir; v >= 0 && v != root && v != stop && guard < 512; v = b.Parent[v], guard++) memo[v] = result;
            return result == 2;
        }
    }
}
