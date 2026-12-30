using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Duplicates
{
    public sealed class DupFile
    {
        public int Node;
        public string Path = "";
        public long Modified;
        internal long Size;
        internal int Bucket;
        internal bool ProgramFile;
        internal bool ReadOnly => Wsl.ReadOnly(Path);
        public bool Selected;     // marked for removal
        public string Error;
        /// <summary>Neither compressed, sparse, encrypted, a link nor in the cloud, by the scan: may be read straight from the drive.</summary>
        internal bool Plain;
        /// <summary>Found to be only in the cloud when it was to be read, and not read.</summary>
        internal bool InCloud;
        internal bool Spread;
        /// <summary>In a set because samples of it agree with the others (<see cref="DupOptions.Early"/>): not compared whole yet.</summary>
        internal bool Likely;
        /// <summary>In Google Drive: known by the checksum that has of it, and never read whole, since that would download it.</summary>
        internal bool Online;
        /// <summary>In Google Drive and on this PC as well, to stay: samples of it can be read.</summary>
        internal bool Stored;
        /// <summary>One of its size is in Google Drive: its contents are compared by the kind of checksum that has.</summary>
        internal bool BySum;
        /// <summary>The first half of its checksum, as Google Drive has it.</summary>
        internal ulong Sum;
        /// <summary>A sample of one of its set could not be read: only whole contents can tell.</summary>
        internal bool Unsure;
        /// <summary>The file's number in the drive's index, where the scan has it (-1: not): the order files are read in.</summary>
        internal long Record = -1;
        /// <summary>Where on a hard disk its first bytes lie, once it has been opened (-1: not known): the order it is read in after that.</summary>
        internal long Place = -1;
    }

    public sealed class DuplicateGroup
    {
        public long Size;
        public ulong Hash;
        /// <summary>How the marks on its copies came about.</summary>
        internal KeepRule Kept;
        public readonly List<DupFile> Files = new List<DupFile>();
        /// <summary>Entries of the scan that are one of these files once more, by another way to it; null for none.</summary>
        internal List<int> Again;
        /// <summary>Its files agree in every sample and were not compared whole: a search that was stopped, or that was asked for samples only.</summary>
        internal bool Likely => Files.Count > 0 && Files[0].Likely;
        /// <summary>One of its files is in Google Drive: they were compared by checksum.</summary>
        internal bool Online => Files.Exists(file => file.Online);
        public long Wasted => Size * Math.Max(0, Files.Count - 1);
    }

    public sealed class DupOptions
    {
        internal bool LocalSsd;
        /// <summary>A hard disk is among the drives: every read is a way for its head, so files are looked at in as few places as will do.</summary>
        internal bool Spinning;
        /// <summary>Samples of all files come first, and what agrees in them is told at once (<see cref="DupFile.Likely"/>).
        /// Whole contents are compared after that, which on a hard disk takes most of the time.</summary>
        internal bool Early;
        /// <summary>With <see cref="Early"/>: the search ends with the samples.  A copy is compared whole before it is removed either way.</summary>
        internal bool SamplesOnly;
#if TESTS
        internal bool SkipReuse;
#endif
        public long MinSize = 1L << 20;
        public bool SkipSystemFolders = true;
        public bool IncludeHidden = true;
        public int Threads = 4;
        /// <summary>Readers for the first pass, which mostly waits for files to open rather than for the disk.</summary>
        public int ProbeThreads = 4;
        /// <summary>The drives that have readers of their own, when the files are on several that do not all take as many
        /// (<see cref="Threads"/> and <see cref="ProbeThreads"/> are then all of them together); null: every reader reads
        /// from every drive.</summary>
        internal DriveReaders[] Drives;

        internal sealed class DriveReaders
        {
            internal string[] Roots;
            internal int Threads, ProbeThreads;
        }

        /// <summary>As an administrator, read plain files straight from the drive (RawFiles): no antivirus check per file.
        /// The app turns it on (Settings, Scanning; on unless switched off), and a search does it only where that is faster;
        /// off here, so that one does it only when asked to.  A file a running program changes in memory can still read differently; removal compares again,
        /// the normal way.</summary>
        public bool ReadFromDrive = false;
        // Delivered serially, once per extra copy, including copies found in a batch that is later cancelled.
        internal Action<DupFile, DupFile, bool> MatchFound;
        /// <summary>Tests: the direct reader to use (one that reads in place of the volume).</summary>
        internal RawFiles RawForTests = null;
        /// <summary>Tests: told of each file as it is about to be read (and whether whole).</summary>
        internal Action<DupFile, bool> ReadForTests = null;

        /// <summary>As many readers as the drives take.  On a spinning disk: one for whole files (more would make it go
        /// back and forth between them), sixteen for the first look at a file - short reads here and there, which a disk
        /// asked for several at once takes in the order that suits its platter (measured on files nothing had read:
        /// 5.6 ms a file one at a time, 2.8 four at once, 2.2 sixteen at once).  A few on a network share, more on
        /// an SSD.  Every spinning disk has its own and every server has, all at work at the same time: what is on the
        /// others does not wait for it.</summary>
        public static DupOptions For(IEnumerable<VolumeInfo> volumes, long minSize, bool skipSystemFolders) =>
            For(volumes, minSize, skipSystemFolders, Copy.PasteQueue.Lane);

        /// <param name="disk">Tells which disk a drive is on: two partitions of one share its readers.</param>
        internal static DupOptions For(IEnumerable<VolumeInfo> volumes, long minSize, bool skipSystemFolders, Func<string, string> disk)
        {
            var vols = volumes.ToList();
            // Google Drive shows a drive of its own. Little of it is read, from where this PC keeps it: the others decide what suits.
            var ordinary = vols.FindAll(v => v.IsNtfs || v.Kind != DriveKind.Fixed || !DuplicateFinder.GoogleDrive.Holds(v.Root));
            if (ordinary.Count == 0) ordinary = vols;
            static (int whole, int probe) Readers(IEnumerable<VolumeInfo> of) =>
                of.Any(v => v.SeekPenalty == true) ? (1, 16) : of.Any(v => v.Kind == DriveKind.Network) ? (4, 4)
                : (Math.Min(8, Math.Max(2, Environment.ProcessorCount / 2)), Math.Min(16, Math.Max(4, Environment.ProcessorCount)));
            var apart = vols.Count < 2 ? null : vols.GroupBy(v => v.SeekPenalty == true || v.Kind == DriveKind.Network ? disk(v.Root) : "")
                .Select(g => { var (whole, probe) = Readers(g); return new DriveReaders { Roots = g.Select(v => v.Root).ToArray(), Threads = whole, ProbeThreads = probe }; }).ToArray();
            if (apart?.Length == 1) apart = null;
            var all = Readers(vols);
            return new DupOptions
            {
                LocalSsd = ordinary.Count != 0 && ordinary.All(v => v.Kind == DriveKind.Fixed && v.IsNtfs && v.SeekPenalty == false),
                Spinning = ordinary.Any(v => v.SeekPenalty == true),
                MinSize = minSize,
                SkipSystemFolders = skipSystemFolders,
                Drives = apart,
                Threads = apart?.Sum(d => d.Threads) ?? all.whole,
                ProbeThreads = apart?.Sum(d => d.ProbeThreads) ?? all.probe,
            };
        }
    }

    public sealed class DupProgress
    {
        public volatile string Stage = "";
        public long Candidates, Done, BytesToHash, BytesHashed;
        internal long BytesSkipped, Sampled, Reused;
        internal int Unread;     // files that could not be read, so that nothing is known of them
        internal int NoSum;      // files in Google Drive it has no checksum of: left out, since reading them would download them
        internal int InCloud;    // files of OneDrive, Dropbox and the like that are not on this PC: left out for the same reason
        /// <summary>A search with <see cref="DupOptions.Early"/> has told of every set there can be, and compares the contents of the large ones now.</summary>
        internal volatile bool AllListed;
        /// <summary>A search with <see cref="DupOptions.Early"/> that was stopped once all samples were read: every set it
        /// knows of, those not compared whole among them.</summary>
        internal volatile List<DuplicateGroup> Known;
        internal volatile DupFile[] Reading;
        internal volatile string GroupingPath;
        internal DupFile CurrentFile
        {
            get
            {
                var active = Reading;
                if (active != null)
                    for (int i = 0; i < active.Length; i++)
                        if (Volatile.Read(ref active[i]) is DupFile file) return file;
                return null;
            }
        }
        public double Fraction
        {
            get
            {
                long total = Interlocked.Read(ref BytesToHash);
                return total > 0 ? (Interlocked.Read(ref BytesHashed) + Interlocked.Read(ref BytesSkipped)) / (double)total
                                 : Stage == "Done" ? 1 : 0;
            }
        }
        /// <summary>Where the time went, once the search is done (--bench-dupes prints it).</summary>
        public string Summary = "";
    }

    /// <summary>
    /// Finds identical files inside a folder of a scanned tree.  Sizes come from the scan for free; only files that
    /// share a size are read. Short samples at the same positions in each file rule out different
    /// contents. Remaining candidates are hashed in full. The first
    /// open of a file is what costs - Windows' antivirus checks it, and the disk reads it for the first time - so the
    /// first pass opens each file once, and with more readers than the second, which waits for the disk.  (Reading plain
    /// files straight from the drive instead, as an administrator, is in RawFiles - off, see DupOptions.ReadFromDrive.)
    /// Cloud-only files are never read (that would download them) and hard links
    /// are never reported as duplicates.  Before anything is removed, each copy is compared byte-for-byte with the copy
    /// that is kept, both opened the normal way.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static partial class DuplicateFinder
    {
        internal const int Probe = 16 * 1024;
        const int Page = 4096;

        public static string[] SystemFolders()
        {
            var list = new List<string>();
            foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string p = Environment.GetFolderPath(f);
                if (!string.IsNullOrEmpty(p)) list.Add(p);
            }
            string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (!string.IsNullOrEmpty(pd)) list.Add(pd);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                list.Add(System.IO.Path.Combine(local, "Microsoft"));
                list.Add(System.IO.Path.Combine(local, "Packages"));
            }
            return list.ToArray();
        }

        // Start with a short batch; later ones amortize sorting and keep the readers busy.
        const long FirstBatchBytes = 16L << 20, BatchBytes = 4L << 30;
        internal const long MiddleProbeSize = 64L << 20;
        const int MediumFile = 4 << 20;
        const int InteriorGroup = 8;
        /// <summary>From here on files that agree in their samples are told before they are compared whole. Smaller ones are read as fast as sampled.</summary>
        internal const int LikelySize = 1 << 20;
        // A normal SSD open is expensive for a small file. For a larger file, an extra short read is
        // worthwhile when many candidates share both ends. Keep existing reads on other media and raw scans.
        // On a hard disk one read rules out nearly as many files as both ends and takes half as long: the start
        // first, and the rest of the samples only of what is still alike and large enough to be worth it.
        readonly struct ProbeLimits
        {
            public readonly bool LocalSsd, Disk, SamplesOnly;
            public readonly int Whole;
            public readonly long Middle;
            // Small groups below 64 MiB never qualify for a separate interior pass.
            // Sample their middle on the first open. Keep both 16 KiB ends from 4 MiB up.
            public bool Spread(long size, int count) => LocalSsd && size >= (1L << 20) &&
                (size < Middle || size < MiddleProbeSize && count < InteriorGroup);

            /// <summary>The quarters as well as the middle: where they cost little, and where the samples are all there is to go by.</summary>
            public bool Interior => LocalSsd || SamplesOnly && !Disk;

            public int MiddleBytes(long size) => Interior ? InteriorBytes(size) : Disk ? DeepBytes(size) : Probe;

            public int First(long size, bool spread) => Disk && size > Whole ? Probe : FirstBytes(size, spread);

            public ProbeLimits(bool localSsd, bool disk, bool samplesOnly)
            {
                LocalSsd = localSsd;
                Disk = disk;
                SamplesOnly = samplesOnly;
                Whole = localSsd || disk ? 128 << 10 : 2 * Probe;
                Middle = localSsd ? MediumFile : disk || samplesOnly ? LikelySize : MiddleProbeSize;
            }
        }

        // Keep a single file's node in First. When a second arrives, First and
        // Last become offsets in Members. Adjacent files need no explicit link.
        struct SizeJob
        {
            internal long Size;
            internal int First, Count, Last, Collision;
            internal long Bytes => Size * Count;
        }

        sealed class SizeIndex
        {
            internal SizeJob[] Jobs = new SizeJob[32];
            internal int[] Members = Array.Empty<int>();
            internal int[] Next;
            internal int[] Heads = new int[32];
            readonly int _files;
            readonly CancellationToken _stop;
            int _shift = 59;     // high five bits for the initial 32 slots
            int _count;
            internal int Shared, Candidates;
            /// <summary>The different sizes.</summary>
            internal int Count => _count;

            internal SizeIndex(int files, CancellationToken stop) { _files = files; _stop = stop; }

            // Use the high bits of the product so even a run of sizes aligned to 4 KiB
            // spreads across the table. Equality always uses the complete size.
            int Hash(long size) => (int)(unchecked((ulong)size * 11400714819323198485UL) >> _shift);

            // Once there is a substantial sample, estimate the remaining capacity
            // from the observed fraction. Bound speculation when later folders differ.
            int Capacity(int count, int examined)
            {
                if (count == 0) return 32;
                if (count < 256 || count >= 1 << 22) return checked(count * 2);
                long estimate = (long)_files * count / Math.Max(examined, count);
                return (int)Math.Min(8 * count, Math.Max(count + count / 2, (estimate + 255) & ~255L));
            }

            void Grow(int examined)
            {
                Array.Resize(ref Jobs, Capacity(_count, examined));
                int n = Heads.Length;
                while (n < Jobs.Length) { n = checked(n * 2); _shift--; }
                if (n == Heads.Length) return;
                Heads = new int[n];
                for (int j = 0; j < _count; j++)
                {
                    if ((j & 4095) == 0) _stop.ThrowIfCancellationRequested();
                    int slot = Hash(Jobs[j].Size);
                    Jobs[j].Collision = Heads[slot];
                    Heads[slot] = j + 1;
                }
            }

            internal void Add(long size, int node, int examined)
            {
                int slot = Hash(size);
                // Zero denotes an empty slot. A collision points to a one-based
                // job index, preserving the order in which sizes first appeared.
                for (int id = Heads[slot]; id != 0; id = Jobs[id - 1].Collision)
                {
                    ref SizeJob job = ref Jobs[id - 1];
                    if (job.Size != size) continue;
                    int need = job.Count == 1 ? 2 : 1;
                    if (Members.Length - Candidates < need)
                    {
                        Array.Resize(ref Members, Capacity(Members.Length, examined));
                        if (Next != null) Array.Resize(ref Next, Members.Length);
                    }
                    if (job.Count == 1)
                    {
                        Shared++;
                        Members[Candidates] = job.First;
                        job.First = Candidates++;
                    }
                    else if (job.Last + 1 != Candidates)
                    {
                        // Allocate links only when groups are interleaved. Zero
                        // always means the next consecutive slot in Members.
                        (Next ??= new int[Members.Length])[job.Last] = Candidates;
                    }
                    job.Count++;
                    job.Last = Candidates;
                    Members[Candidates++] = node;
                    return;
                }
                if (_count == Jobs.Length) { Grow(examined); slot = Hash(size); }
                ref var add = ref Jobs[_count];
                add.Size = size;
                add.First = node;
                add.Count = 1;
                add.Collision = Heads[slot];
                Heads[slot] = ++_count;
            }
        }

        const int BatchFiles = 2000;

        /// <param name="found">Called with each batch's sets as soon as they are confirmed (on a worker thread).</param>
        public static List<DuplicateGroup> Find(FileTree t, int scope, DupOptions opt, DupProgress progress, CancellationToken ct,
            Action<List<DuplicateGroup>> found = null) => Find(t, new[] { scope }, opt, progress, ct, found);

        // Callers resolve canonical, disjoint locations in the same scan before grouping any files.
        internal static List<DuplicateGroup> Find(FileTree t, int[] scopes, DupOptions opt, DupProgress progress, CancellationToken ct,
            Action<List<DuplicateGroup>> found = null) => StuckCalls.Guard(ct, calls => Find(t, scopes, opt, progress, ct, found, calls));

        static List<DuplicateGroup> Find(FileTree t, int[] scopes, DupOptions opt, DupProgress progress, CancellationToken ct,
            Action<List<DuplicateGroup>> found, StuckCalls calls)
        {
            var algorithm = ContentHash.Preference;
            progress.Stage = "Grouping files by size";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var summary = new List<string>();
            var excluded = new HashSet<int>();
            if (opt.SkipSystemFolders)
                foreach (var p in SystemFolders())
                {
                    int n = t.FindByPath(p);
                    if (n >= 0 && Array.IndexOf(scopes, n) < 0) excluded.Add(n);
                }

            // 1. candidates by size, straight from the scan
            int filesInScope = 0, examined = 0;
            var stack = new Stack<int>();
            foreach (int scope in scopes)
            {
                filesInScope += t.Files[scope];
                stack.Push(scope);
            }
            var bySize = new SizeIndex(filesInScope, ct);
            HashSet<int> onlineScopes = null, online = null;
            foreach (int scope in scopes)
                if (GoogleDrive.Holds(t.GetPath(scope))) { (onlineScopes ??= new HashSet<int>()).Add(scope); online ??= new HashSet<int>(); }
            bool there = false;
            long minimum = Math.Max(1, opt.MinSize);
            var skip = NodeFlags.Offline | NodeFlags.LinkDuplicate | NodeFlags.Metadata | NodeFlags.Deleted;
            if (!opt.IncludeHidden) skip |= NodeFlags.Hidden | NodeFlags.System;
            int inCloud = 0;
            var children = t.ChildList;
            var flags = t.Flags;
            var sizes = t.Size;
            long nextPathUpdate = 0;
            while (stack.Count > 0)
            {
                WorkPause.Point(ct);
                ct.ThrowIfCancellationRequested();
                int v = stack.Pop();
                // (a location is gone through whole before the next one)
                if (online != null && Array.IndexOf(scopes, v) >= 0) there = onlineScopes.Contains(v);
                if (clock.ElapsedMilliseconds >= nextPathUpdate)
                {
                    progress.GroupingPath = t.GetPath(v);
                    nextPathUpdate = clock.ElapsedMilliseconds + 150;
                }
                int s = t.ChildStart[v], c = t.ChildCount[v];
                for (int k = 0; k < c;)
                {
                    ct.ThrowIfCancellationRequested();
                    int until = k + Math.Min(1024, c - k);
                    for (; k < until; k++)
                    {
                        int ch = children[s + k];
                        if (flags.Has(ch, NodeFlags.Directory))
                        {
                            if (!flags.Has(ch, NodeFlags.Junction | NodeFlags.Metadata | NodeFlags.Virtual) &&
                                !excluded.Contains(ch)) stack.Push(ch);
                            continue;
                        }
                        long size = sizes[ch];
                        if (size < minimum) continue;
                        if (flags.Has(ch, skip))
                        {
                            if (flags.Has(ch, NodeFlags.Offline) && !flags.Has(ch, skip & ~NodeFlags.Offline)) inCloud++;
                            continue;
                        }
                        if (there)
                        {
                            if (size < 1024 && GoogleDrive.IsLink(t.GetName(ch))) continue;
                            online.Add(ch);
                        }
                        bySize.Add(size, ch, examined + k);
                    }
                }
                examined += c;
            }
            // Estimate work for the whole size group. Two quick copies can finish before a common size with
            // thousands of candidates, or a pair of disk images that takes minutes to read.
            int candidates = bySize.Candidates;
            string byPath = opt.RawForTests != null ? null : NotStraight(t, bySize, online, opt, ct);
            var raw = opt.RawForTests ?? (byPath == null ? RawFiles.ForSearch() : null);
            var limits = new ProbeLimits(opt.LocalSsd && raw == null, opt.Spinning && raw == null, opt.SamplesOnly);
            // Sort just the shared sizes. Break equal costs by their original position,
            // so the order stays stable even when several cores sort a large scan.
            int groupCount = bySize.Shared;
            var withOnline = online?.Count > 0 ? TakeOnline(t, bySize, online, ref groupCount, ct) : null;
            var groups = bySize.Jobs;
            var members = bySize.Members;
            var next = bySize.Next;
            var order = new int[groupCount];
            long bytesToHash = 0;
            long largest = 0;
            if (withOnline != null)
            {
                bytesToHash = WithOnline.Bytes(withOnline, limits);
                foreach (var file in withOnline) largest = Math.Max(largest, file.Size);
            }
            int at = 0;
            for (int j = 0; at < groupCount; j++)
            {
                if ((j & 1023) == 0) ct.ThrowIfCancellationRequested();
                ref var job = ref groups[j];
                if (job.Count == 1) continue;
                order[at++] = j;
                long size = job.Size;
                largest = Math.Max(largest, size);
                bool spread = limits.Spread(size, job.Count);
                long planned = (size + (size > limits.Whole ? limits.First(size, spread) : 0)
                    + (size >= limits.Middle && !spread ? limits.MiddleBytes(size) : 0)) * job.Count;
                bytesToHash = checked(bytesToHash + planned);
            }
            // The size index is complete. Reuse its hash slots for the merge.
            if (groupCount > 1) ParallelSort.Sort(order, (a, b) =>
            {
                int c = groups[a].Bytes.CompareTo(groups[b].Bytes);
                return c != 0 ? c : a.CompareTo(b);
            }, Environment.ProcessorCount, bySize.Heads);
            ct.ThrowIfCancellationRequested();
            summary.Add($"sizes {clock.ElapsedMilliseconds:N0} ms ({candidates:N0} files share a size with another)");
            Interlocked.Exchange(ref progress.Candidates, candidates);
            Interlocked.Exchange(ref progress.Done, 0);
            Interlocked.Exchange(ref progress.Sampled, 0);
            Interlocked.Exchange(ref progress.Reused, 0);
            Interlocked.Exchange(ref progress.Unread, 0);
            Interlocked.Exchange(ref progress.NoSum, 0);
            Interlocked.Exchange(ref progress.InCloud, inCloud);
            // (an SSD read straight from the drive is through sooner than the file is opened to ask for its version)
            var cache = opt.Spinning || opt.LocalSsd && raw == null ? new DuplicateHashCache(opt.Spinning) : null;
#if TESTS
            if (opt.SkipReuse) cache = null;
#endif
            Interlocked.Exchange(ref progress.BytesHashed, 0);
            Interlocked.Exchange(ref progress.BytesSkipped, 0);
            Interlocked.Exchange(ref progress.BytesToHash, bytesToHash);
            var sums = new Stage("comparing the checksums of Google Drive");
            var ends = new Stage("comparing the start and end of files");
            var middle = new Stage("comparing the middle of large files");
            var whole = new Stage("comparing full contents");
            var result = new List<DuplicateGroup>();
            bool batches = false;
            var readers = new Reader[Math.Min(candidates, Math.Max(1, Math.Max(opt.ProbeThreads, opt.Threads)))];
            for (int i = 0; i < readers.Length; i++) readers[i] = new Reader { Hasher = new ContentHash(algorithm) };
            var places = scopes.Select(t.GetPath).ToArray();
            bool checkLinks = scopes.Length > 1 || t.IsSet || online != null;     // (one file can be in two folders there)
            PassIndex keys = null;
            // Do not retain an oversized table for every later batch.
            void Keys(int count)
            {
                if (keys == null || count > keys.Capacity || keys.Capacity > BatchFiles) keys = new PassIndex(count);
                else keys.Reset();
            }
            // What is still alike after the samples, batch by batch: compared whole once all samples are read. The files not
            // told of yet come first, so that every set is listed before the long part of the work.
            var alike = new List<(List<DupFile> Files, List<DuplicateGroup> Likely)>();
            var told = new List<(List<DupFile> Files, List<DuplicateGroup> Likely)>();
            long cap = FirstBatchBytes;
            try
            {
                var beside = withOnline?.Count > 0 ? new WithOnline(withOnline, limits, progress, places, calls, sums, ct) : null;
                if (beside?.Known.Count > 0)
                {
                    InReadingOrder(beside.Known);
                    var matches = new Matches(checkLinks, opt.MatchFound);
                    Keys(beside.Known.Count);
                    sums.Files -= beside.Known.Count;     // (counted with the records)
                    ReadPass(beside.Known, HashMode.Sum, sums, readers, opt, limits, largest, null, progress, ct, matches, keys, places, calls);
                    Add(matches.Finish());
                }
                for (int i = 0; i < groupCount; cap = Math.Min(Math.Min(cap, BatchBytes) * 2, BatchBytes))
                {
                    // Reserve the complete batch once. Even an oversized group stays together.
                    // (samples are short however large the files are, and more of them at a time save the head of a disk its ways)
                    if (opt.Early && i > 0) cap = long.MaxValue;
                    int end = i + 1, count = groups[order[i]].Count;
                    long bytes = groups[order[i]].Bytes;
                    while (end < groupCount)
                    {
                        ref var following = ref groups[order[end]];
                        if (following.Bytes > cap - bytes || count + following.Count > BatchFiles) break;
                        bytes += following.Bytes;
                        count += following.Count;
                        end++;
                    }
                    var work = new List<DupFile>(count);
                    bool sample = false;
                    while (i < end)
                    {
                        var g = groups[order[i++]];
                        ct.ThrowIfCancellationRequested();
                        bool spread = limits.Spread(g.Size, g.Count);
                        int link = g.First;
                        for (int k = 0; k < g.Count; k++)
                        {
                            int n = members[link];
                            link = next != null && next[link] != 0 ? next[link] : link + 1;
                            if ((work.Count & 1023) == 0) ct.ThrowIfCancellationRequested();
                            var file = NewFile(t, n, g.Size, members[g.First]);
                            file.Spread = spread;
                            work.Add(file);
                        }
                        if (g.Size > limits.Whole) sample = true;
                    }
                    // The final batch has consumed all node indices.
                    Look(work, sample, i == groupCount ? members : null);
                }
                for (int i = 0; i < beside?.Sampled.Count;)
                {
                    var work = beside.Sampled[i++];
                    bool sample = work[0].Size > limits.Whole;
                    for (; i < beside.Sampled.Count && work.Count + beside.Sampled[i].Count <= BatchFiles; i++)
                    {
                        sample |= beside.Sampled[i][0].Size > limits.Whole;
                        work.AddRange(beside.Sampled[i]);
                    }
                    Look(work, sample, null);
                }
                if (beside?.Whole.Count > 0)
                {
                    InReadingOrder(beside.Whole);
                    alike.Add((beside.Whole, new List<DuplicateGroup>()));
                }

                // One batch: the small files whole, of the others samples, and those that agree in them whole, now or once all have been looked at.
                void Look(List<DupFile> work, bool sample, int[] scratch)
                {
                    var matches = new Matches(checkLinks, opt.MatchFound);
                    InReadingOrder(work, scratch);
                    Keys(work.Count);
                    ReadPass(work, HashMode.Ends, ends, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls);
                    if (sample)
                    {
                        var full = new List<DupFile>();
                        var sampleMiddle = new List<DupFile>();
                        KeepMatches(work, HashMode.Ends, limits, progress, full, sampleMiddle, keys);
                        if (limits.Disk)
                        {
                            InReadingOrder(sampleMiddle, scratch);
                            InReadingOrder(full, scratch);
                        }
                        if (sampleMiddle.Count > 0)
                        {
                            int prior = full.Count;
                            ReadPass(sampleMiddle, HashMode.Middle, middle, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls);
                            KeepMatches(sampleMiddle, HashMode.Middle, limits, progress, full, null, keys);
                            if (prior > 0 && full.Count > prior) InReadingOrder(full, scratch);
                        }
                        if (!opt.Early)
                        {
                            keys.Reset();
                            ReadPass(full, HashMode.Full, whole, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls, cache);
                        }
                        else if (full.Count > 0)
                        {
                            var sets = Likely(full, new Matches(checkLinks, opt.MatchFound));
                            var rest = full.Where(file => !file.Likely).ToList();
                            if (rest.Count > 0) alike.Add((rest, new List<DuplicateGroup>()));
                            full.RemoveAll(file => !file.Likely);
                            if (full.Count > 0) told.Add((full, sets));
                        }
                    }
                    ct.ThrowIfCancellationRequested();
                    Add(matches.Finish());
                }
                int before = alike.Count;
                alike.AddRange(told);
                for (int i = 0; i < alike.Count; i++)
                {
                    var (files, likely) = alike[i];
                    if (i >= before) progress.AllListed = true;
                    if (opt.SamplesOnly && i >= before)
                    {
                        batches |= result.Count > 0;
                        result.AddRange(likely);
                        long left = 0;
                        foreach (var file in files) { left += file.Online ? 0 : file.Size; Interlocked.Increment(ref progress.Done); }
                        Interlocked.Add(ref progress.BytesSkipped, left);
                        continue;
                    }
                    // (a likely copy has been told of already)
                    var matches = new Matches(checkLinks, (first, copy, newSet) => { if (!copy.Likely) opt.MatchFound?.Invoke(first, copy, newSet); });
                    try
                    {
                        Keys(files.Count);
                        ReadPass(files, HashMode.Full, whole, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls, cache);
                        ct.ThrowIfCancellationRequested();
                    }
                    catch
                    {
                        // Stopped, or a drive is gone. Everything the samples found stays known, but for what comparing whole files has ruled out.
                        var known = new List<DuplicateGroup>(result);
                        known.AddRange(matches.Finish().Where(set => !set.Likely));
                        for (; i < alike.Count; i++) known.AddRange(alike[i].Likely);
                        progress.Known = known;
                        throw;
                    }
                    foreach (var file in files) file.Likely = false;
                    Add(matches.Finish());
                }

                void Add(List<DuplicateGroup> sets)
                {
                    if (sets.Count == 0) return;
                    batches |= result.Count > 0;
                    result.AddRange(sets);
                    found?.Invoke(sets);
                }
            }
            finally { progress.Reading = null; raw?.Close(); cache?.Save(); }
            if (batches) LargestFirst(result);
            if (sums.Files > 0) summary.Add(sums + $"; without one: {progress.NoSum:N0}");
            summary.Add(ends.ToString());
            if (middle.Files > 0) summary.Add(middle.ToString());
            summary.Add(whole.ToString());
            if (progress.Reused > 0) summary.Add($"Whole hashes reused: {progress.Reused:N0}");
            summary.Add(raw != null ? raw.Summary() : "straight from the drive: no (" + byPath + ")");
            summary.Add($"total {clock.Elapsed.TotalSeconds:0.00} s, {result.Count:N0} sets");
            progress.Summary = string.Join("\n", summary);
            progress.Stage = "Done";
            return result;
        }

        internal enum HashMode { Ends, Full, Middle, Interior, Spread, Head, Deep, Sum }

        static int FirstBytes(long size, bool spread) => spread && size >= MediumFile ? 2 * Probe + Page : (int)Math.Min(size, 2 * Probe);
        static int InteriorBytes(long size) => Probe + (size >= MiddleProbeSize ? 4 : 2) * Page;
        // On a hard disk, of files that start alike: the middle and the end, and of large ones the quarters too.
        // Each is a way for the head, which only a file that takes long to read whole is worth.
        static int DeepBytes(long size) => 2 * Probe + (size >= MiddleProbeSize ? 2 * Page : 0);

        /// <summary>
        /// The order a batch's files are read in.  Sizes put them in an order that is all over the drive, and on a
        /// spinning disk every file is then a long way from the one before.  By their numbers in the drive's index
        /// instead: files with numbers close together were mostly made one after another, and lie close together - as
        /// do their records, which opening a file reads.  Without those numbers, by path, which at least keeps a
        /// folder's files together.  Measured on a hard disk, the first look at files nothing had read: 16.4 ms a file
        /// in the order sizes give, 12.6 by path, 11.6 by number.  An SSD does not mind either way.
        /// </summary>
        internal static void InReadingOrder(List<DupFile> work, int[] scratch = null)
        {
            static int Compare(DupFile a, DupFile b) =>
                (a.Place >= 0 && b.Place >= 0 && a.Place != b.Place) ? a.Place.CompareTo(b.Place) :
                a.Record != b.Record ? a.Record.CompareTo(b.Record) : string.CompareOrdinal(a.Path, b.Path);

            Sort(work, scratch, Compare);
        }

        static void Sort<T>(List<T> work, int[] scratch, Comparison<T> compare)
        {
            if (work.Count < ParallelSort.Min) { work.Sort(compare); return; }
            // A batch can exceed the usual cap when many files have the same size.
            // Sort their indices in parallel, then rotate the references in place.
            var order = new int[work.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            ParallelSort.Sort(order, (a, b) => compare(work[a], work[b]), Environment.ProcessorCount, scratch);
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] == i) continue;
                var first = work[i];
                int j = i;
                while (order[j] != i)
                {
                    int next = order[j];
                    work[j] = work[next];
                    order[j] = j;
                    j = next;
                }
                work[j] = first;
                order[j] = j;
            }
        }

        /// <summary>A reader's buffer, reusable hasher, and, for direct reads, its volume handles (kept by RawFiles for the whole search).</summary>
        sealed class Reader
        {
            public byte[] Buf;
            public ContentHash Hasher;
            public RawFiles.Worker Raw;
        }

        /// <summary>What one pass has read over all batches, for the summary.</summary>
        sealed class Stage
        {
            readonly string _name;
            public long Files, Bytes;
            public readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();
            public Stage(string name) { _name = name; }
            public override string ToString()
            {
                double s = Math.Max(0.001, Clock.Elapsed.TotalSeconds);
                return $"{_name}: {Files:N0} files, {Format.Bytes(Bytes)} in {s:0.00} s ({Files / s:N0} files/s, {Bytes / s / (1 << 20):N0} MB/s)";
            }
        }

        /// <summary>Why the files are read by their paths; none, if reading straight from the drive is faster.  That goes past the
        /// antivirus and is slower in everything else, so some of the files are asked first what opening one takes.</summary>
        static string NotStraight(FileTree t, SizeIndex bySize, HashSet<int> online, DupOptions opt, CancellationToken ct)
        {
            if (!opt.ReadFromDrive) return "turned off";
            if (!Elevation.IsAdministrator) return "needs administrator rights";
            if (opt.Spinning) return "a hard disk is read faster by path";
            int plain = 0;
            for (int j = 0; j < bySize.Count; j++)
                if (bySize.Jobs[j].Count > 1 && bySize.Jobs[j].Size > 2L * Probe) plain += bySize.Jobs[j].Count;
            if (!RawFiles.Pays(plain, bySize.Candidates, opt.ProbeThreads)) return $"too few files for it: {plain:N0}";
            const int Asked = 16;
            var took = new List<double>();
            long seen = 0;
            for (int j = 0, k = 0; j < bySize.Count && k < Asked; j++)
            {
                ref var job = ref bySize.Jobs[j];
                if (job.Count < 2 || job.Size <= 2L * Probe || (seen += job.Count) * Asked < (long)plain * k) continue;
                ct.ThrowIfCancellationRequested();
                k++;
                int node = bySize.Members[job.First];
                if (online?.Contains(node) == true) continue;
                // Opened for its attributes first: the drive has found it then, and what is left is the antivirus.
                string path = t.GetPath(node);
                if (!TryOpenFastRead(path, out IntPtr file, Native.FILE_READ_ATTRIBUTES)) continue;
                Native.NtClose(file);
                long from = System.Diagnostics.Stopwatch.GetTimestamp();
                if (!TryOpenFastRead(path, out file)) continue;
                took.Add((System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                Native.NtClose(file);
            }
            if (took.Count == 0) return "no file could be opened";
            // (one that waited for something else says nothing of the others)
            took.Sort();
            double open = took.Take(Math.Max(1, took.Count - 2)).Average();
            return RawFiles.Pays(plain, bySize.Candidates, opt.ProbeThreads, open) ? null : $"opening a file takes {open:0.000} ms";
        }

        /// <summary>Straight from the drive when it can be (and, while the drive is on trial, the normal way as well -
        /// that result is the one that counts), else the normal way.</summary>
        static bool TryHash(DupFile df, long size, HashMode mode, Reader r, RawFiles raw, DuplicateHashCache cache, DupProgress progress, CancellationToken ct, out ulong hash)
        {
            long alreadyCounted = 0;
            // On a hard disk a whole file takes longer to read than to open: ask first whether it is known.
            if (raw != null && cache != null && mode == HashMode.Full && df.Plain && size >= cache.Minimum && TryOpenFastRead(df.Path, out IntPtr h))
                try
                {
                    if (cache.Snapshot(df.Path, h, size, out var before))
                    {
                        before.Algorithm = r.Hasher.Algorithm(size);
                        if (DuplicateHashCache.TryGet(before, out hash))
                        {
                            Interlocked.Increment(ref progress.Reused);
                            return true;
                        }
                        if (!TryHash(df, size, mode, r, raw, null, progress, ct, out hash)) return false;
                        if (cache.Snapshot(df.Path, h, size, out var after) && before.SameVersion(after)) DuplicateHashCache.Remember(before, hash);
                        return true;
                    }
                }
                finally { Native.NtClose(h); }
            if (raw != null && (mode == HashMode.Full || mode == HashMode.Ends) && df.Plain &&
                raw.TryHash(r.Raw, df.Path, size, mode == HashMode.Full, Probe, r.Buf, progress, ct, out hash, out bool check, out alreadyCounted, r.Hasher))
            {
                if (!check) return true;
                bool ok = TryHash(df.Path, size, mode, r.Buf, new DupProgress(), ct, out ulong normal, 0, r.Hasher, file: df);
                if (ok) raw.Checked(df.Path, normal == hash);
                hash = normal;
                return ok;
            }
            return TryHash(df.Path, size, mode, r.Buf, progress, ct, out hash, alreadyCounted, r.Hasher, df.Plain ? cache : null, df);
        }

        const int STATUS_END_OF_FILE = unchecked((int)0xC0000011);
        const uint FILE_SEQUENTIAL_ONLY = 0x00000004, FILE_NON_DIRECTORY_FILE = 0x00000040, FILE_RANDOM_ACCESS = 0x00000800;

        [DllImport("ntdll.dll")]
        static extern unsafe int NtReadFile(IntPtr fileHandle, IntPtr ev, IntPtr apcRoutine, IntPtr apcContext,
            out Native.IO_STATUS_BLOCK io, byte* buffer, uint length, long* byteOffset, IntPtr key);

        static unsafe bool TryOpenFastRead(string path, out IntPtr handle,
            uint access = Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES, uint share = Native.FILE_SHARE_ALL, uint flags = FILE_SEQUENTIAL_ONLY)
        {
            handle = IntPtr.Zero;
            int len = path.Length;
            if (len >= 3 && path[1] == ':' && path[2] == '\\' && len < 1020 &&
                path.IndexOf('/') < 0 && path.IndexOf("..", StringComparison.Ordinal) < 0)
            {
                int total = len + 4;
                char* buf = stackalloc char[total];
                buf[0] = '\\'; buf[1] = '?'; buf[2] = '?'; buf[3] = '\\';
                fixed (char* src = path)
                    Buffer.MemoryCopy(src, buf + 4, (long)len * 2, (long)len * 2);
                var us = new Native.UNICODE_STRING
                {
                    Length = (ushort)(total * 2),
                    MaximumLength = (ushort)(total * 2),
                    Buffer = (IntPtr)buf
                };
                var oa = new Native.OBJECT_ATTRIBUTES
                {
                    Length = sizeof(Native.OBJECT_ATTRIBUTES),
                    ObjectName = (IntPtr)(&us),
                    Attributes = Native.OBJ_CASE_INSENSITIVE
                };
                return Native.NtOpenFile(out handle, access | Native.SYNCHRONIZE, ref oa, out _, share,
                    Native.FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | flags) == 0;
            }
            return false;
        }

        /// <summary>Where on the drive an open file begins, or -1: Windows has just read its record, so this costs no more way.</summary>
        static unsafe long FirstCluster(IntPtr h)
        {
            long from = 0;
            long* where = stackalloc long[4];     // (how many pieces, the first one's start, its end, its place)
            int status = NtFsControlFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _, RawFiles.FSCTL_GET_RETRIEVAL_POINTERS, &from, 8, where, 32);
            const int STATUS_BUFFER_OVERFLOW = unchecked((int)0x80000005);     // (it is in more pieces than one)
            return (status == 0 || status == STATUS_BUFFER_OVERFLOW) && *(int*)where > 0 ? where[3] : -1;
        }

        [DllImport("ntdll.dll")]
        static extern unsafe int NtFsControlFile(IntPtr fileHandle, IntPtr ev, IntPtr apcRoutine, IntPtr apcContext,
            out Native.IO_STATUS_BLOCK io, uint code, void* input, uint inputLength, void* output, uint outputLength);

        static unsafe bool QueryFileSize(IntPtr h, out long length)
        {
            long* info = stackalloc long[3];
            if (Native.NtQueryInformationFile(h, out _, info, 24, 5 /* FileStandardInformation */) == 0)
            {
                length = info[1];
                return true;
            }
            length = 0;
            return false;
        }

        static unsafe int ReadExactAt(IntPtr h, byte* dst, int count, long offset)
        {
            int total = 0;
            while (total < count)
            {
                long pos = offset + total;
                int status = NtReadFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, dst + total, (uint)(count - total), &pos, IntPtr.Zero);
                if (status == STATUS_END_OF_FILE) break;
                if (status != 0) return -1;
                int got = (int)io.Information.ToInt64();
                if (got <= 0) break;
                total += got;
            }
            return total;
        }

        internal const string OnlyInCloud = "this file is now only available in the cloud", NoCloudLinks = "files in a cloud folder cannot be hard links";

        static bool OnlyInCloudNow(IntPtr open, DupFile file = null)
        {
            if (!CloudFiles.IsAway(open)) return false;
            if (file != null) file.InCloud = true;
            return true;
        }

        /// <summary>The normal way: the file opened and read.</summary>
        internal static unsafe bool TryHash(string path, long size, HashMode mode, byte[] buf, DupProgress progress, CancellationToken ct, out ulong hash, long alreadyCounted = 0, ContentHash hasher = null, DuplicateHashCache cache = null, DupFile file = null)
        {
            hasher ??= new ContentHash(ContentHash.Preference);
            hash = 0;
            try
            {
                // (of a sample Windows is not to read on: it would read ten times as much)
                if (TryOpenFastRead(path, out IntPtr h, flags: mode == HashMode.Full || size <= 2L * Probe ? FILE_SEQUENTIAL_ONLY : FILE_RANDOM_ACCESS))
                {
                    try
                    {
                        if (OnlyInCloudNow(h, file)) return false;
                        if (file != null && mode == HashMode.Head) file.Place = FirstCluster(h);
                        if (cache == null || mode != HashMode.Full || size < cache.Minimum ||
                            !cache.Snapshot(path, h, size, out var before))
                            return TryHashHandle(h, size, mode, buf, hasher, progress, ct, out hash, alreadyCounted);
                        before.Algorithm = hasher.Algorithm(size);
                        if (DuplicateHashCache.TryGet(before, out hash))
                        {
                            Interlocked.Increment(ref progress.Reused);
                            return true;
                        }
                        if (!TryHashHandle(h, size, mode, buf, hasher, progress, ct, out hash, alreadyCounted)) return false;
                        if (cache.Snapshot(path, h, size, out var after) && before.SameVersion(after))
                            DuplicateHashCache.Remember(before, hash);
                        return true;
                    }
                    finally { Native.NtClose(h); }
                }
                using (var safe = Native.CreateFileW(RawFiles.LongPath(path), Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES | Native.SYNCHRONIZE,
                    Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero))
                {
                    if (safe.IsInvalid || OnlyInCloudNow(safe.DangerousGetHandle(), file)) return false;
                    return TryHashHandle(safe.DangerousGetHandle(), size, mode, buf, hasher, progress, ct, out hash, alreadyCounted);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { return false; }
        }

        static unsafe bool TryHashHandle(IntPtr h, long size, HashMode mode, byte[] buf, ContentHash hasher, DupProgress progress, CancellationToken ct, out ulong hash, long alreadyCounted)
        {
            hash = 0;
            fixed (byte* bp = buf)
            {
                if (mode == HashMode.Full && size >= 0 && size < buf.Length)
                {
                    // Single-read fast path: ask for size + 1 bytes at offset 0 so hitting EOF right at size
                    // proves the length without separate FileStandardInformation or second EOF ReadFile calls.
                    int want = (int)size + 1;
                    long pos = 0;
                    int status = NtReadFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, bp, (uint)want, &pos, IntPtr.Zero);
                    int total;
                    if (status == STATUS_END_OF_FILE) total = 0;
                    else if (status != 0) return false;
                    else total = (int)io.Information.ToInt64();

                    if (total > size) return false; // file grew since the scan
                    if (total < size)
                    {
                        int extra = ReadExactAt(h, bp + total, want - total, total);
                        if (extra < 0) return false;
                        total += extra;
                    }
                    else if (size >= 65536 && (size & 4095) == 0)
                    {
                        // Guard against a network share capping one read at an exact page multiple.
                        if (!QueryFileSize(h, out long actual) || actual != size) return false;
                    }
                    if (total > alreadyCounted)
                    {
                        long end = Math.Min(total, size);
                        if (end > alreadyCounted) Interlocked.Add(ref progress.BytesHashed, end - alreadyCounted);
                    }
                    if (total != size) return false;
                    hash = hasher.Hash(bp, total);
                    return true;
                }

                if (!QueryFileSize(h, out long fileLen) || fileLen != size) return false; // changed since the scan

                if (mode == HashMode.Spread)
                {
                    int wanted = FirstBytes(size, true);
                    int edge = size >= MediumFile ? Probe : Probe / 2;
                    int middle = wanted - 2 * edge;
                    long offset = size >= MediumFile ? (size / 2) & -Page : size / 2;
                    if (size < wanted || buf.Length < wanted ||
                        ReadExactAt(h, bp, edge, 0) != edge ||
                        ReadExactAt(h, bp + edge, middle, offset) != middle ||
                        ReadExactAt(h, bp + edge + middle, edge, size - edge) != edge) return false;
                    Interlocked.Add(ref progress.BytesHashed, wanted);
                    hash = hasher.Hash(bp, wanted);
                    return true;
                }
                if (mode == HashMode.Head)
                {
                    if (size < Probe || ReadExactAt(h, bp, Probe, 0) != Probe) return false;
                    Interlocked.Add(ref progress.BytesHashed, Probe);
                    hash = hasher.Hash(bp, Probe);
                    return true;
                }
                if (mode == HashMode.Deep)
                {
                    int wanted = DeepBytes(size);
                    bool quarters = size >= MiddleProbeSize;
                    if (buf.Length < wanted || size < wanted) return false;
                    // in the order they lie in
                    byte* to = bp;
                    if (quarters)
                    {
                        if (ReadExactAt(h, to, Page, (size / 4) & -Page) != Page) return false;
                        to += Page;
                    }
                    if (ReadExactAt(h, to, Probe, (size / 2) & -Page) != Probe) return false;
                    to += Probe;
                    if (quarters)
                    {
                        if (ReadExactAt(h, to, Page, (size - size / 4) & -Page) != Page) return false;
                        to += Page;
                    }
                    if (ReadExactAt(h, to, Probe, size - Probe) != Probe) return false;
                    Interlocked.Add(ref progress.BytesHashed, wanted);
                    hash = hasher.Hash(bp, wanted);
                    return true;
                }
                if (mode == HashMode.Middle || mode == HashMode.Interior)
                {
                    bool spread = mode == HashMode.Interior;
                    int wanted = spread ? InteriorBytes(size) : Probe;
                    if (buf.Length < wanted) return false;
                    // Keep reads in offset order. For large SSD candidates, the remaining two
                    // pages of the sample buffer cover changes nearer the beginning and end.
                    long quarter = size / 4;
                    bool outer = spread && size >= MiddleProbeSize;
                    int edge = (wanted - Probe) / 2;
                    if (outer && ReadExactAt(h, bp, Page, (size / 8) & -Page) != Page) return false;
                    if (spread && ReadExactAt(h, bp + edge - Page, Page, quarter & -Page) != Page) return false;
                    if (ReadExactAt(h, bp + edge, Probe, size / 2) != Probe) return false;
                    if (spread && ReadExactAt(h, bp + edge + Probe, Page, (size - quarter) & -Page) != Page) return false;
                    if (outer && ReadExactAt(h, bp + wanted - Page, Page, (size - size / 8) & -Page) != Page) return false;
                    Interlocked.Add(ref progress.BytesHashed, wanted);
                    hash = hasher.Hash(bp, wanted);
                    return true;
                }
                if (mode == HashMode.Ends)
                {
                    // the first and the last 16 KB, or the whole file in one read when <= 32 KB
                    int read;
                    if (size <= 2L * Probe)
                    {
                        read = ReadExactAt(h, bp, (int)size, 0);
                        if (read < 0) return false;
                    }
                    else
                    {
                        read = ReadExactAt(h, bp, Probe, 0);
                        if (read < 0) return false;
                        if (read == Probe)
                        {
                            int tail = ReadExactAt(h, bp + Probe, Probe, size - Probe);
                            if (tail < 0) return false;
                            read += tail;
                        }
                    }
                    Interlocked.Add(ref progress.BytesHashed, read);
                    if (read != Math.Min(size, 2L * Probe)) return false;
                    hash = hasher.Hash(bp, read);
                    return true;
                }

                hasher.Reset(size);
                long position = 0;
                uint chunk = (uint)buf.Length;
                while (true)
                {
                    int status = NtReadFile(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, bp, chunk, &position, IntPtr.Zero);
                    if (status == STATUS_END_OF_FILE) break;
                    if (status != 0) return false;
                    int r = (int)io.Information.ToInt64();
                    if (r <= 0) break;
                    WorkPause.Point(ct);   // between blocks of a large file
                    ct.ThrowIfCancellationRequested();
                    if (r > size - position) return false;
                    hasher.Update(bp, r);
                    // A retry reads the same prefix again. A growing file can run past its scanned size.
                    position += r;
                    long end = Math.Min(position, size);
                    if (end > alreadyCounted)
                    {
                        Interlocked.Add(ref progress.BytesHashed, end - alreadyCounted);
                        alreadyCounted = end;
                    }
                }
                if (position != size) return false;
                hash = hasher.Digest();
                return true;
            }
        }

        /// <summary>Byte-for-byte comparison (the final safety check before a copy is removed).  A file that cannot be read is
        /// neither the same nor different: that is an <see cref="IOException"/>, as when it cannot be opened.</summary>
        public static bool FilesEqual(string a, string b, CancellationToken ct = default(CancellationToken)) => StuckCalls.Guard(ct, _ =>
        {
            using (var fa = new FileStream(RawFiles.LongPath(a), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
            using (var fb = new FileStream(RawFiles.LongPath(b), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
            {
                var verifier = new CopyVerifier();
                if (verifier.EqualContents(fa, fb, ct)) return true;
                if (verifier.ReadFailed) throw new IOException("This file could not be read.");
                return false;
            }
        });

        internal static bool VerifiedCopy(string keep, string copy, long expectedSize, out string reason) =>
            new CopyVerifier().Verify(keep, copy, expectedSize, out reason);

        internal enum CopyAction { Verify, Delete, HardLink, SymbolicLink }

        // One verifier per serial batch. Reuse buffers but open and compare every pair afresh.
        internal sealed class CopyVerifier
        {
            byte[] _left, _right;
            volatile bool _failed;

            /// <summary>The last two were not found the same because one of them could not be read.</summary>
            internal bool ReadFailed => _failed;

            internal bool Verify(string keep, string copy, long expectedSize, out string reason)
            {
                return Act(keep, copy, expectedSize, CopyAction.Verify, null, out reason);
            }

            // Hold the names through the action. An alternate stream has its own
            // share mode, so a read lock on the ordinary data alone is insufficient.
            readonly List<SafeFileHandle> _streams = new List<SafeFileHandle>();
            (uint, ulong) _keeper, _candidate;
            bool _remove;
            readonly Dictionary<uint, bool> _online = new Dictionary<uint, bool>();     // by volume

            bool Online(string path, uint volume)
            {
#if TESTS
                if (GoogleDrive.FolderForTests != null) return GoogleDrive.Holds(path);
#endif
                return _online.TryGetValue(volume, out bool there) ? there : _online[volume] = GoogleDrive.Holds(path);
            }

            /// <summary>Byte for byte; where one of the two is in Google Drive, by the checksum it has, since reading would download it.</summary>
            bool Same(string keep, SafeFileHandle a, in RawFiles.BY_HANDLE_FILE_INFORMATION ai, string copy, SafeFileHandle b, in RawFiles.BY_HANDLE_FILE_INFORMATION bi,
                long size, CancellationToken stop, out string reason)
            {
                bool first = Online(keep, ai.VolumeSerialNumber), second = Online(copy, bi.VolumeSerialNumber);
                if (first || second) return GoogleDrive.Same(keep, a, ai.LastWriteTime, first, copy, b, bi.LastWriteTime, second, size, stop, out reason);
                reason = null;
                return EqualHandles(a, b, size, ai.VolumeSerialNumber != bi.VolumeSerialNumber, stop);
            }

            internal bool Act(string keep, string copy, long expectedSize, CopyAction action, FileTree tree, out string reason,
                int keeperNode = -1, int copyNode = -1, CancellationToken stop = default)
            {
                string why = null;
                bool done = StuckCalls.Guard(stop, calls =>
                {
                    bool ok = Act(keep, copy, expectedSize, action, tree, out why, keeperNode, copyNode, stop, calls);
                    // (what the stop broke off says nothing of the two files)
                    if (!ok && calls.NoAnswer) stop.ThrowIfCancellationRequested();
                    return ok;
                });
                reason = why;
                return done;
            }

            bool Act(string keep, string copy, long expectedSize, CopyAction action, FileTree tree, out string reason,
                int keeperNode, int copyNode, CancellationToken stop, StuckCalls calls)
            {
                reason = null;
                _remove = action != CopyAction.Verify;
                using var a = Open(keep, false);
                using var b = a == null ? null : Open(copy, _remove);
                // (one is gone since, such as from a cloud drive that was tidied on another device)
                if (b == null) { reason = "the files changed since the search"; return false; }
                // Both files are protected before collecting any of their metadata.
                var ai = Info(a);
                var bi = Info(b);
                // The kept file can be anywhere, also in a folder of Windows' own: nothing happens to it. As a link it
                // would be one file with the copy, and changed through it.
                if (tree != null && (!Matches(tree, keeperNode, keep, a, ai, stays: action != CopyAction.HardLink) || !Matches(tree, copyNode, copy, b, bi)))
                { reason = "the files changed since the search"; return false; }
                var id = RawFiles.Identity(ai, out long aSize);
                var other = RawFiles.Identity(bi, out long bSize);
                if (id.HasValue && id == other) reason = "these are already the same file";
                else if (action == CopyAction.HardLink && (CloudFiles.Keeps(a) || CloudFiles.Keeps(b))) reason = NoCloudLinks;     // (the service could not keep it the same any more)
                else if (!id.HasValue || !other.HasValue) reason = "the drive cannot tell whether these are two files or one file under two names";
                else if (aSize < 0 || aSize != expectedSize || bSize != expectedSize ||
                         !Same(keep, a, ai, copy, b, bi, expectedSize, stop, out reason)) reason ??= "content changed since the search";
                else
                {
                    try
                    {
                        _keeper = id.Value;
                        _candidate = other.Value;
                        if (!CheckStreams(b, expectedSize, copy, keep, stop))
                        { reason = "the extra data stored with the files is different or could not be compared"; return false; }
                        stop.ThrowIfCancellationRequested();
                        if (action == CopyAction.Verify) return true;
                        var attributes = (FileAttributes)Info(b).Attributes;
                        // From here on it is carried through, whatever time it takes: half a removal is worse than a wait.
                        StuckCalls.Patient(true);
                        if (action == CopyAction.Delete) return ScannedDelete.Unlink(b, attributes, out reason);
                        return LinkVerified(keep, copy, b, attributes, action == CopyAction.SymbolicLink, out reason);
                    }
                    finally
                    {
                        StuckCalls.Patient(false);
                        foreach (var stream in _streams) stream.Dispose();
                        _streams.Clear();
                    }
                }
                return false;
            }

            /// <returns>None, if no file has this path any more.</returns>
            static SafeFileHandle Open(string path, bool remove)
            {
                uint access = Native.GENERIC_READ | (remove ? 0x10000u : 0);
                if (TryOpenFastRead(path, out var native, access, Native.FILE_SHARE_READ, FILE_SEQUENTIAL_ONLY | Native.FILE_OPEN_REPARSE_POINT))
                    return new SafeFileHandle(native, true);
                var handle = Native.CreateFileW(RawFiles.LongPath(path), access, Native.FILE_SHARE_READ, IntPtr.Zero, Native.OPEN_EXISTING,
                    Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
                if (!handle.IsInvalid) return handle;
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                if (error is 2 or 3) return null;     // (no such file, no such folder)
                throw new Win32Exception(error);
            }

            static RawFiles.BY_HANDLE_FILE_INFORMATION Info(SafeFileHandle file)
            {
                if (!RawFiles.GetFileInformationByHandle(file, out var info)) throw new Win32Exception();
                if ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 || (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && !CloudFiles.IsTagged(file))
                    throw new IOException("The selected copy is a folder or a link, not a file.");
                if ((info.Attributes & CloudFiles.OnlineOnly) != 0) throw new IOException(OnlyInCloud);     // (reading it would download it)
                return info;
            }

            static bool Matches(FileTree tree, int node, string path, SafeFileHandle file, in RawFiles.BY_HANDLE_FILE_INFORMATION info, bool stays = false)
            {
                if (stays ? node < 0 || node >= tree.Count || tree.IsDir(node) || !tree.IsAlive(node) : !Safety.CanDelete(tree, node, out _)) return false;
                ScannedDelete.CheckLocation(tree, node, path, file, stays: stays);
                long expected = tree.IdentityOf(node);
                return (expected == 0 || expected == (((long)info.IndexHigh << 32) | info.IndexLow)) &&
                    (tree.Modified[node] == 0 || tree.Modified[node] == info.LastWriteTime);
            }

            // Enumerate the candidate through its protected handle. Keep the
            // general stream walk for larger lists and other file systems.
            unsafe bool CheckStreams(SafeFileHandle file, long length, string copy, string keep, CancellationToken stop)
            {
                const int capacity = 1024;
                long* table = stackalloc long[capacity / sizeof(long)];
                int status = Native.NtQueryInformationFile(file.DangerousGetHandle(), out var io, table, capacity, 22 /* FileStreamInformation */);
                GC.KeepAlive(file);
                long bytes = io.Information.ToInt64();
                if (status != 0 || bytes == 0)
                    return Organize.OrganizeRun.SameContents(RawFiles.LongPath(copy), RawFiles.LongPath(keep),
                        stop, true, false, out _, this);
                if (bytes < 0 || bytes > capacity) return false;

                const string data = "::$DATA";
                for (int offset = 0; ; )
                {
                    int remaining = (int)bytes - offset;
                    if (remaining < 24) return false;
                    int* entry = (int*)((byte*)table + offset);
                    int next = entry[0], size = entry[1];
                    int end = next == 0 ? remaining : next;
                    if (end < 24 || end > remaining || (next & 7) != 0 || size <= 0 || size > end - 24 || (size & 1) != 0)
                        return false;
                    long streamSize = ((long*)entry)[1];
                    char* name = (char*)(entry + 6);
                    bool ordinary = size == data.Length * 2;
                    for (int i = 0; ordinary && i < data.Length; i++) ordinary = name[i] == data[i];
                    if (ordinary)
                    {
                        if (streamSize != length) return false;
                    }
                    else
                    {
                        string suffix = new string(name, 0, size / 2);
                        if (suffix[0] != ':' || suffix.IndexOf('\0') >= 0 || suffix.IndexOf('\\') >= 0 || suffix.IndexOf('/') >= 0 ||
                            !CompareStream(RawFiles.LongPath(copy) + suffix, RawFiles.LongPath(keep) + suffix, streamSize, stop)) return false;
                    }
                    if (next == 0) return true;
                    offset += next;
                }
            }

            internal bool CompareStream(string candidate, string keeper, long size, CancellationToken stop)
            {
                var a = Hold(keeper, false);
                var b = Hold(candidate, _remove);
                return !a.IsInvalid && !b.IsInvalid && size >= 0 &&
                    RawFiles.Identity(Info(a), out long left) == _keeper && left == size &&
                    RawFiles.Identity(Info(b), out long right) == _candidate && right == size &&
                    EqualHandles(a, b, size, _keeper.Item1 != _candidate.Item1, stop);
            }

            SafeFileHandle Hold(string path, bool deleting)
            {
                // A pending handle with DELETE access needs delete sharing on its streams.
                var handle = Native.CreateFileW(path, Native.GENERIC_READ,
                    Native.FILE_SHARE_READ | (deleting ? Native.FILE_SHARE_DELETE : 0), IntPtr.Zero,
                    Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
                _streams.Add(handle);
                return handle;
            }

            internal bool EqualContents(FileStream fa, FileStream fb, CancellationToken ct)
            {
                long length = fa.Length;
                return length == fb.Length && EqualHandles(fa.SafeFileHandle, fb.SafeFileHandle, length,
                    RawFiles.GetFileInformationByHandle(fa.SafeFileHandle, out var first) &&
                    RawFiles.GetFileInformationByHandle(fb.SafeFileHandle, out var second) &&
                    first.VolumeSerialNumber != second.VolumeSerialNumber, ct);
            }

            bool EqualHandles(SafeFileHandle a, SafeFileHandle b, long length, bool twoDrives, CancellationToken ct)
            {
#if TESTS
                twoDrives |= TwoDrivesForTests;
#endif
                try
                {
                    IntPtr left = a.DangerousGetHandle(), right = b.DangerousGetHandle();
                    return StuckCalls.Guard(ct, calls =>
                    {
                        bool same = Compare(left, right, length, twoDrives, ct, calls);
                        // (a read the stop broke off is no difference between the two)
                        if (!same && calls.NoAnswer) ct.ThrowIfCancellationRequested();
                        return same;
                    });
                }
                finally { GC.KeepAlive(a); GC.KeepAlive(b); }
            }

#if TESTS
            /// <summary>Tests: read both files at the same time, as when each is on a drive of its own.</summary>
            internal static bool TwoDrivesForTests;
#endif

            /// <summary>The same stretch of both files, whole: from two drives at the same time, so that it takes as long
            /// as the slower one alone. One drive reads them in turn.</summary>
            unsafe bool ReadBoth(IntPtr a, byte* left, IntPtr b, byte* right, int count, long offset, int expected, StuckCalls calls)
            {
                IntPtr other = (IntPtr)right;   // (what runs on another thread cannot refer to a pinned array itself)
                var reading = System.Threading.Tasks.Task.Run(() =>
                {
                    using var working = calls.Enter();
                    return Read(b, (byte*)other, count, offset, expected);
                });
                bool whole = Read(a, left, count, offset, expected);
                return reading.GetAwaiter().GetResult() && whole;
            }

            unsafe bool Read(IntPtr file, byte* to, int count, long offset, int expected)
            {
                int read = ReadExactAt(file, to, count, offset);
                if (read < 0) _failed = true;
                return read == expected;
            }

            unsafe bool Compare(IntPtr a, IntPtr b, long length, bool twoDrives, CancellationToken ct, StuckCalls calls)
            {
                _failed = false;
                int block = (int)Math.Min(1 << 20, Math.Max(4096L, length));
                if (_left == null || _left.Length < block)
                {
                    int capacity = 4096;
                    while (capacity < block) capacity *= 2;
                    var left = new byte[capacity];
                    _right = new byte[capacity];
                    _left = left;
                }
                fixed (byte* left = _left, right = _right)
                {
                    long offset = 0;
                    while (true)
                    {
                        WorkPause.Point(ct);
                        ct.ThrowIfCancellationRequested();
                        // Ask for one extra byte at the end. ReadExactAt retries
                        // short reads, so a capped read is never mistaken for EOF.
                        long remaining = length - offset;
                        int wanted = remaining < block ? (int)remaining + 1 : block;
                        int expected = remaining < block ? wanted - 1 : wanted;
                        if (twoDrives ? !ReadBoth(a, left, b, right, wanted, offset, expected, calls)
                                : !Read(a, left, wanted, offset, expected) || !Read(b, right, wanted, offset, expected)) return false;
                        if (!Copy.CopyNative.Same(left, right, expected)) return false;
                        if (expected < wanted) return true;
                        offset += expected;
                    }
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool CreateSymbolicLinkW(string lpSymlinkFileName, string lpTargetFileName, uint dwFlags);
        const uint AllowUnprivilegedCreate = 2;   // (with Windows' developer mode on; an administrator needs none)

        public static bool ReplaceWithHardLink(string keep, string duplicate, out string error)
        {
            try { return new CopyVerifier().Act(keep, duplicate, new FileInfo(RawFiles.LongPath(keep)).Length, CopyAction.HardLink, null, out error); }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        static bool LinkVerified(string keep, string duplicate, SafeFileHandle copy, FileAttributes attributes, bool symbolic, out string error)
        {
            error = null;
            string backup = Path.Combine(Path.GetDirectoryName(duplicate), ".sc-link-" + Guid.NewGuid().ToString("N"));
            if (!Rename.RenameRun.RenameHandle(copy, backup))
            { error = new Win32Exception().Message; return false; }
            // (what a symbolic link leads to is read by every program: the plain path, as one types it)
            if (!(symbolic ? CreateSymbolicLinkW(RawFiles.LongPath(duplicate), keep, AllowUnprivilegedCreate)
                    : CreateHardLinkW(RawFiles.LongPath(duplicate), RawFiles.LongPath(keep), IntPtr.Zero)))
            {
                error = new Win32Exception().Message;
                if (!Rename.RenameRun.RenameHandle(copy, duplicate)) error += ". The original copy is at " + backup;
                return false;
            }
            if (ScannedDelete.Unlink(copy, attributes, out error)) return true;
            error += ". The link was created and the original copy is at " + backup;
            return false;
        }
    }
}
