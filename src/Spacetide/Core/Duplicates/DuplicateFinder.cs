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
        public bool Selected;     // marked for removal
        public string Error;
        /// <summary>Neither compressed, sparse, encrypted, a link nor in the cloud, by the scan: may be read straight from the drive.</summary>
        internal bool Plain;
        internal bool Spread;
        /// <summary>The file's number in the drive's index, where the scan has it (-1: not): the order files are read in.</summary>
        internal long Record = -1;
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
        public long Wasted => Size * Math.Max(0, Files.Count - 1);
    }

    public sealed class DupOptions
    {
        internal bool LocalSsd;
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
        /// The app turns it on (Settings, Scanning; on unless switched off); off here, so that a search only does it when
        /// asked to.  A file a running program changes in memory can still read differently; removal compares again,
        /// the normal way.</summary>
        public bool ReadFromDrive = false;
        // Delivered serially, once per extra copy, including copies found in a batch that is later cancelled.
        internal Action<DupFile, DupFile, bool> MatchFound;
        /// <summary>Tests: the direct reader to use (one that reads in place of the volume).</summary>
        internal RawFiles RawForTests = null;
        /// <summary>Tests: told of each file as it is about to be read (and whether whole).</summary>
        internal Action<DupFile, bool> ReadForTests = null;

        /// <summary>As many readers as the drives take.  On a spinning disk: one for whole files (more would make it go
        /// back and forth between them), four for the first look at a file - short reads here and there, which a disk
        /// asked for several at once takes in the order that suits its platter (measured on files nothing had read:
        /// 11.6 ms a file one at a time, 8.7 four at once).  A few on a network share, more on
        /// an SSD.  Every spinning disk has its own and every server has, all at work at the same time: what is on the
        /// others does not wait for it.</summary>
        public static DupOptions For(IEnumerable<VolumeInfo> volumes, long minSize, bool skipSystemFolders) =>
            For(volumes, minSize, skipSystemFolders, Copy.PasteQueue.Lane);

        /// <param name="disk">Tells which disk a drive is on: two partitions of one share its readers.</param>
        internal static DupOptions For(IEnumerable<VolumeInfo> volumes, long minSize, bool skipSystemFolders, Func<string, string> disk)
        {
            var vols = volumes.ToList();
            static (int whole, int probe) Readers(IEnumerable<VolumeInfo> of) =>
                of.Any(v => v.SeekPenalty == true) ? (1, 4) : of.Any(v => v.Kind == DriveKind.Network) ? (4, 4)
                : (Math.Min(8, Math.Max(2, Environment.ProcessorCount / 2)), Math.Min(16, Math.Max(4, Environment.ProcessorCount)));
            var apart = vols.Count < 2 ? null : vols.GroupBy(v => v.SeekPenalty == true || v.Kind == DriveKind.Network ? disk(v.Root) : "")
                .Select(g => { var (whole, probe) = Readers(g); return new DriveReaders { Roots = g.Select(v => v.Root).ToArray(), Threads = whole, ProbeThreads = probe }; }).ToArray();
            if (apart?.Length == 1) apart = null;
            var all = Readers(vols);
            return new DupOptions
            {
                LocalSsd = vols.Count != 0 && vols.All(v => v.Kind == DriveKind.Fixed && v.IsNtfs && v.SeekPenalty == false),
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
        // A normal SSD open is expensive for a small file. For a larger file, an extra short read is
        // worthwhile when many candidates share both ends. Keep existing reads on other media and raw scans.
        readonly struct ProbeLimits
        {
            public readonly bool LocalSsd;
            public readonly int Whole;
            public readonly long Middle;
            // Small groups below 64 MiB never qualify for a separate interior pass.
            // Sample their middle on the first open. Keep both 16 KiB ends from 4 MiB up.
            public bool Spread(long size, int count) => LocalSsd && size >= (1L << 20) &&
                (size < Middle || size < MiddleProbeSize && count < InteriorGroup);

            public int MiddleBytes(long size) => LocalSsd ? InteriorBytes(size) : Probe;

            public ProbeLimits(bool localSsd)
            {
                LocalSsd = localSsd;
                Whole = localSsd ? 128 << 10 : 2 * Probe;
                Middle = localSsd ? MediumFile : MiddleProbeSize;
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
            long minimum = Math.Max(1, opt.MinSize);
            var skip = NodeFlags.Offline | NodeFlags.LinkDuplicate | NodeFlags.Metadata | NodeFlags.Deleted;
            if (!opt.IncludeHidden) skip |= NodeFlags.Hidden | NodeFlags.System;
            var children = t.ChildList;
            var flags = t.Flags;
            var sizes = t.Size;
            long nextPathUpdate = 0;
            while (stack.Count > 0)
            {
                WorkPause.Point(ct);
                ct.ThrowIfCancellationRequested();
                int v = stack.Pop();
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
                        if (size < minimum || flags.Has(ch, skip)) continue;
                        bySize.Add(size, ch, examined + k);
                    }
                }
                examined += c;
            }
            // Estimate work for the whole size group. Two quick copies can finish before a common size with
            // thousands of candidates, or a pair of disk images that takes minutes to read.
            int candidates = bySize.Candidates;
            bool small = candidates < RawFiles.MinFiles;
            var raw = opt.RawForTests ?? (opt.ReadFromDrive && !small ? RawFiles.ForSearch() : null);
            var limits = new ProbeLimits(opt.LocalSsd && raw == null);
            // Sort just the shared sizes. Break equal costs by their original position,
            // so the order stays stable even when several cores sort a large scan.
            int groupCount = bySize.Shared;
            var groups = bySize.Jobs;
            var members = bySize.Members;
            var next = bySize.Next;
            var order = new int[groupCount];
            long bytesToHash = 0;
            long largest = 0;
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
                long planned = (size + (size > limits.Whole ? FirstBytes(size, spread) : 0)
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
            var cache = opt.LocalSsd && raw == null ? new DuplicateHashCache() : null;
#if TESTS
            if (opt.SkipReuse) cache = null;
#endif
            Interlocked.Exchange(ref progress.BytesHashed, 0);
            Interlocked.Exchange(ref progress.BytesSkipped, 0);
            Interlocked.Exchange(ref progress.BytesToHash, bytesToHash);
            var ends = new Stage("comparing the start and end of files");
            var middle = new Stage("comparing the middle of large files");
            var whole = new Stage("comparing full contents");
            var result = new List<DuplicateGroup>();
            bool batches = false;
            var readers = new Reader[Math.Min(candidates, Math.Max(1, Math.Max(opt.ProbeThreads, opt.Threads)))];
            for (int i = 0; i < readers.Length; i++) readers[i] = new Reader { Hasher = new ContentHash(algorithm) };
            var places = scopes.Select(t.GetPath).ToArray();
            PassIndex keys = null;
            long cap = FirstBatchBytes;
            try
            {
                for (int i = 0; i < groupCount; cap = Math.Min(cap * 2, BatchBytes))
                {
                    // Reserve the complete batch once. Even an oversized group stays together.
                    int end = i + 1, count = groups[order[i]].Count;
                    long bytes = groups[order[i]].Bytes;
                    while (end < groupCount)
                    {
                        ref var following = ref groups[order[end]];
                        if (bytes + following.Bytes > cap || count + following.Count > BatchFiles) break;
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
                            work.Add(new DupFile
                            {
                                Node = n, Size = g.Size, Bucket = members[g.First], Path = t.GetPath(n), Modified = t.Modified[n], Spread = spread,
                                Plain = (t.Flags[n] & (NodeFlags.Compressed | NodeFlags.Sparse | NodeFlags.Encrypted | NodeFlags.Reparse | NodeFlags.Offline)) == 0,
                                Record = t.FileId != null ? t.FileId[n] & 0xFFFFFFFFFFFFL : -1,
                            });
                        }
                        if (g.Size > limits.Whole) sample = true;
                    }

                    var matches = new Matches(scopes.Length > 1 || t.IsSet, opt.MatchFound);
                    // The final batch has consumed all node indices.
                    var scratch = i == groupCount ? members : null;
                    InReadingOrder(work, scratch);
                    // Do not retain an oversized table for every later batch.
                    if (keys == null || work.Count > keys.Capacity || keys.Capacity > BatchFiles)
                        keys = new PassIndex(work.Count);
                    else keys.Reset();
                    ReadPass(work, HashMode.Ends, ends, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls);
                    if (sample)
                    {
                        var full = new List<DupFile>();
                        var sampleMiddle = new List<DupFile>();
                        KeepMatches(work, HashMode.Ends, limits, progress, full, sampleMiddle, keys);
                        if (sampleMiddle.Count > 0)
                        {
                            int prior = full.Count;
                            ReadPass(sampleMiddle, HashMode.Middle, middle, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls);
                            KeepMatches(sampleMiddle, HashMode.Middle, limits, progress, full, null, keys);
                            if (prior > 0 && full.Count > prior) InReadingOrder(full, scratch);
                        }
                        keys.Reset();
                        ReadPass(full, HashMode.Full, whole, readers, opt, limits, largest, raw, progress, ct, matches, keys, places, calls, cache);
                    }
                    ct.ThrowIfCancellationRequested();
                    var sets = matches.Finish();
                    if (sets.Count == 0) continue;
                    batches |= result.Count > 0;
                    result.AddRange(sets);
                    found?.Invoke(sets);
                }
            }
            finally { progress.Reading = null; raw?.Close(); }
            if (batches) LargestFirst(result);
            summary.Add(ends.ToString());
            if (middle.Files > 0) summary.Add(middle.ToString());
            summary.Add(whole.ToString());
            if (progress.Reused > 0) summary.Add($"Whole hashes reused: {progress.Reused:N0}");
            summary.Add(raw != null ? raw.Summary() : "straight from the drive: no" +
                (!opt.ReadFromDrive ? " (turned off)" : !Elevation.IsAdministrator ? " (needs administrator rights)" : $" (a small search: fewer than {RawFiles.MinFiles:N0} files to read)"));
            summary.Add($"total {clock.Elapsed.TotalSeconds:0.00} s, {result.Count:N0} sets");
            progress.Summary = string.Join("\n", summary);
            progress.Stage = "Done";
            return result;
        }

        internal enum HashMode { Ends, Full, Middle, Interior, Spread }

        static int FirstBytes(long size, bool spread) => spread && size >= MediumFile ? 2 * Probe + Page : (int)Math.Min(size, 2 * Probe);
        static int InteriorBytes(long size) => Probe + (size >= MiddleProbeSize ? 4 : 2) * Page;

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

        /// <summary>Straight from the drive when it can be (and, while the drive is on trial, the normal way as well -
        /// that result is the one that counts), else the normal way.</summary>
        static bool TryHash(DupFile df, long size, HashMode mode, Reader r, RawFiles raw, DuplicateHashCache cache, DupProgress progress, CancellationToken ct, out ulong hash)
        {
            long alreadyCounted = 0;
            if (raw != null && (mode == HashMode.Full || mode == HashMode.Ends) && df.Plain &&
                raw.TryHash(r.Raw, df.Path, size, mode == HashMode.Full, Probe, r.Buf, progress, ct, out hash, out bool check, out alreadyCounted, r.Hasher))
            {
                if (!check) return true;
                bool ok = TryHash(df.Path, size, mode, r.Buf, new DupProgress(), ct, out ulong normal, 0, r.Hasher);
                if (ok) raw.Checked(df.Path, normal == hash);
                hash = normal;
                return ok;
            }
            return TryHash(df.Path, size, mode, r.Buf, progress, ct, out hash, alreadyCounted, r.Hasher, df.Plain ? cache : null);
        }

        const int STATUS_END_OF_FILE = unchecked((int)0xC0000011);
        const uint FILE_SEQUENTIAL_ONLY = 0x00000004, FILE_NON_DIRECTORY_FILE = 0x00000040;

        [DllImport("ntdll.dll")]
        static extern unsafe int NtReadFile(IntPtr fileHandle, IntPtr ev, IntPtr apcRoutine, IntPtr apcContext,
            out Native.IO_STATUS_BLOCK io, byte* buffer, uint length, long* byteOffset, IntPtr key);

        static unsafe bool TryOpenFastRead(string path, out IntPtr handle,
            uint access = Native.FILE_READ_DATA | Native.FILE_READ_ATTRIBUTES, uint share = Native.FILE_SHARE_ALL, uint flags = 0)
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
                    Native.FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY | flags) == 0;
            }
            return false;
        }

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

        /// <summary>The normal way: the file opened and read.</summary>
        internal static unsafe bool TryHash(string path, long size, HashMode mode, byte[] buf, DupProgress progress, CancellationToken ct, out ulong hash, long alreadyCounted = 0, ContentHash hasher = null, DuplicateHashCache cache = null)
        {
            hasher ??= new ContentHash(ContentHash.Preference);
            hash = 0;
            try
            {
                if (TryOpenFastRead(path, out IntPtr h))
                {
                    try
                    {
                        if (cache == null || mode != HashMode.Full || size < DuplicateHashCache.Minimum ||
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
                    if (safe.IsInvalid) return false;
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

        /// <summary>Byte-for-byte comparison (the final safety check before a copy is removed).</summary>
        public static bool FilesEqual(string a, string b, CancellationToken ct = default(CancellationToken)) => StuckCalls.Guard(ct, _ =>
        {
            using (var fa = new FileStream(RawFiles.LongPath(a), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
            using (var fb = new FileStream(RawFiles.LongPath(b), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan))
            {
                return new CopyVerifier().EqualContents(fa, fb, ct);
            }
        });

        internal static bool VerifiedCopy(string keep, string copy, long expectedSize, out string reason) =>
            new CopyVerifier().Verify(keep, copy, expectedSize, out reason);

        internal enum CopyAction { Verify, Delete, HardLink, SymbolicLink }

        // One verifier per serial batch. Reuse buffers but open and compare every pair afresh.
        internal sealed class CopyVerifier
        {
            byte[] _left, _right;

            internal bool Verify(string keep, string copy, long expectedSize, out string reason)
            {
                return Act(keep, copy, expectedSize, CopyAction.Verify, null, out reason);
            }

            // Hold the names through the action. An alternate stream has its own
            // share mode, so a read lock on the ordinary data alone is insufficient.
            readonly List<SafeFileHandle> _streams = new List<SafeFileHandle>();
            (uint, ulong) _keeper, _candidate;
            bool _remove;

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
                using var b = Open(copy, _remove);
                // Both files are protected before collecting any of their metadata.
                var ai = Info(a);
                var bi = Info(b);
                // The kept file can be anywhere, also in a folder of Windows' own: nothing happens to it. As a link it
                // would be one file with the copy, and changed through it.
                if (tree != null && (!Matches(tree, keeperNode, keep, a, ai, stays: action != CopyAction.HardLink) || !Matches(tree, copyNode, copy, b, bi)))
                { reason = "the files changed since the search"; return false; }
                var id = RawFiles.Identity(ai, out long aSize);
                var other = RawFiles.Identity(bi, out long bSize);
                if (id.HasValue && id == other) reason = "already the same file";
                else if (!id.HasValue || !other.HasValue) reason = "the drive cannot tell whether these are two files or one file under two names";
                else if (aSize < 0 || aSize != expectedSize || bSize != expectedSize ||
                         !EqualHandles(a, b, expectedSize, id.Value.Item1 != other.Value.Item1, stop)) reason = "content changed since the search";
                else
                {
                    try
                    {
                        _keeper = id.Value;
                        _candidate = other.Value;
                        if (!CheckStreams(b, expectedSize, copy, keep, stop))
                        { reason = "the named data streams differ or could not be verified"; return false; }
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

            static SafeFileHandle Open(string path, bool remove)
            {
                uint access = Native.GENERIC_READ | (remove ? 0x10000u : 0);
                if (TryOpenFastRead(path, out var native, access, Native.FILE_SHARE_READ, Native.FILE_OPEN_REPARSE_POINT))
                    return new SafeFileHandle(native, true);
                var handle = Native.CreateFileW(RawFiles.LongPath(path), access, Native.FILE_SHARE_READ, IntPtr.Zero, Native.OPEN_EXISTING,
                    Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_SEQUENTIAL_SCAN, IntPtr.Zero);
                if (!handle.IsInvalid) return handle;
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(error);
            }

            static RawFiles.BY_HANDLE_FILE_INFORMATION Info(SafeFileHandle file)
            {
                if (!RawFiles.GetFileInformationByHandle(file, out var info)) throw new Win32Exception();
                if ((info.Attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) != 0)
                    throw new IOException("The selected copy is a folder or a reparse point.");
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
            static unsafe bool ReadBoth(IntPtr a, byte* left, IntPtr b, byte* right, int count, long offset, int expected, StuckCalls calls)
            {
                IntPtr other = (IntPtr)right;   // (what runs on another thread cannot refer to a pinned array itself)
                var reading = System.Threading.Tasks.Task.Run(() =>
                {
                    using var working = calls.Enter();
                    return ReadExactAt(b, (byte*)other, count, offset);
                });
                bool whole = ReadExactAt(a, left, count, offset) == expected;
                return reading.GetAwaiter().GetResult() == expected && whole;
            }

            unsafe bool Compare(IntPtr a, IntPtr b, long length, bool twoDrives, CancellationToken ct, StuckCalls calls)
            {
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
                                : ReadExactAt(a, left, wanted, offset) != expected || ReadExactAt(b, right, wanted, offset) != expected) return false;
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
