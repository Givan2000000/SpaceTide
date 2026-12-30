using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Duplicates
{
    public static partial class DuplicateFinder
    {
        static void ReadPass(List<DupFile> work, HashMode mode, Stage stats, Reader[] pool, DupOptions opt, ProbeLimits limits, long largest, RawFiles raw,
            DupProgress progress, CancellationToken ct, Matches matches, PassIndex keys, string[] places, StuckCalls calls, DuplicateHashCache cache = null)
        {
            ct.ThrowIfCancellationRequested();
            if (work.Count == 0) return;
            stats.Clock.Start();
            bool wholeFiles = mode == HashMode.Full || mode == HashMode.Sum;
            var lanes = Lanes(work, wholeFiles, opt);
            int readers = lanes.Length;
            var active = new DupFile[readers];
            progress.Reading = active;
            progress.Stage = mode == HashMode.Sum ? Checksums : wholeFiles ? "Comparing full contents"
                : mode == HashMode.Middle ? "Checking the middle of large files" : "Checking file starts and ends";
            long before = Interlocked.Read(ref progress.BytesHashed);
            long planned = 0;
            // Use the largest candidate across batches so each new file size
            // cannot force every reader to grow its buffer again.
            int probeCapacity = limits.Disk ? 2 * Probe + 4 * Page : (int)Math.Min(largest, 2 * Probe) + Page;
            int fullCapacity = (int)Math.Min(largest, wholeFiles ? 1 << 20 : limits.Whole) + 4096;
            string gone = null;
            Parallel.For(0, readers, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = readers }, slot =>
            {
                using var working = calls.Enter();
                var lane = lanes[slot];
                var reader = pool[slot];
                reader.Raw ??= raw?.Rent();
                long expected = 0;
                int failed = 0;
                try
                {
                    int index;
                    while (Volatile.Read(ref gone) == null && (index = lane.Next()) >= 0)
                    {
                        WorkPause.Point(ct);   // between files
                        ct.ThrowIfCancellationRequested();
                        var file = work[index];
                        bool away = file.InCloud;
                        Volatile.Write(ref active[slot], file);
                        var hashMode = mode == HashMode.Ends && file.Size > 2L * Probe && file.Size <= limits.Whole ? HashMode.Full : mode;
                        if (mode == HashMode.Ends && file.Spread) hashMode = HashMode.Spread;
                        if (mode == HashMode.Middle && limits.Interior) hashMode = HashMode.Interior;
                        if (limits.Disk) hashMode = mode == HashMode.Middle ? HashMode.Deep : hashMode == HashMode.Ends && file.Size > limits.Whole ? HashMode.Head : hashMode;
                        bool complete = wholeFiles || hashMode == HashMode.Full || file.Size <= 2L * Probe, sum = complete && file.BySum;
                        bool all = wholeFiles || hashMode == HashMode.Full || sum;
                        int capacity = all ? fullCapacity : probeCapacity;
                        if (reader.Buf == null || reader.Buf.Length < capacity) reader.Buf = new byte[capacity];
                        bool noted = sum && file.Online;     // (its record has been read, and there is no more to it)
                        if (!noted) opt.ReadForTests?.Invoke(file, all);
                        expected += noted ? 0 : all ? file.Size : mode == HashMode.Middle ? limits.MiddleBytes(file.Size) : limits.First(file.Size, file.Spread);
                        if (sum ? GoogleDrive.TryHash(file, reader.Buf, cache, progress, ct, out ulong hash)
                                : TryHash(file, file.Size, hashMode, reader, file.Online ? null : raw, cache, progress, ct, out hash))
                        {
                            if (complete)
                            {
                                int first = keys.First(index, file.Bucket, hash);
                                if (first >= 0) matches.Add(work[first], file, hash);
                            }
                            else keys.Sample(index, hash);
                            if (mode == HashMode.Ends) Interlocked.Increment(ref progress.Sampled);
                        }
                        else
                        {
                            ct.ThrowIfCancellationRequested();   // (a read the stop broke off says nothing of the file)
                            file.Error = "unreadable";
                            // (a sample that fails is made up for: the file is read whole)
                            if (file.InCloud) { if (!away) Interlocked.Increment(ref progress.InCloud); }
                            else if (file.Online) { }     // (its checksum is known)
                            else if (complete || mode == HashMode.Ends && !file.Spread) Interlocked.Increment(ref progress.Unread);
                            // Its drive may be gone, and then no other file of it can be read. Asked at the first, second, fourth...
                            if ((++failed & (failed - 1)) == 0 && Gone(file.Path, places) is string place)
                            {
                                ct.ThrowIfCancellationRequested();
                                Volatile.Write(ref gone, place);
                            }
                        }
                        if (complete) Interlocked.Increment(ref progress.Done);
                    }
                }
                finally
                {
                    Volatile.Write(ref active[slot], null);
                    Interlocked.Add(ref planned, expected);
                }
            });
            ct.ThrowIfCancellationRequested();
            if (gone != null) throw Scanning.ScanUnavailableException.ForPath(gone);
            long read = Interlocked.Read(ref progress.BytesHashed) - before;
            // A changed or unreadable file may have finished short. Its unread bytes are no longer pending.
            Interlocked.Add(ref progress.BytesSkipped, planned - read);
            stats.Bytes += read;
            stats.Clock.Stop();
            stats.Files += work.Count;
        }

        /// <summary>The searched place a file is in, if it is not there any more.</summary>
        static string Gone(string path, string[] places)
        {
            foreach (string place in places)
                if (path.StartsWith(place, StringComparison.OrdinalIgnoreCase) && !System.IO.Directory.Exists(RawFiles.LongPath(place))) return place;
            return null;
        }

        /// <summary>The files of a pass that the same readers take, in their order.</summary>
        sealed class Lane
        {
            readonly int[] _files;       // null: all of the pass
            readonly int _count;
            int _next = -1;

            internal Lane(int count) { _count = count; }
            internal Lane(List<int> files) : this(files.Count) { _files = files.ToArray(); }

            internal int Next()
            {
                int at = Interlocked.Increment(ref _next);
                return at >= _count ? -1 : _files == null ? at : _files[at];
            }
        }

        /// <summary>For each reader of a pass, the files it takes with others: those of its drive, or all.  Every drive's
        /// first reader comes before any drive's second, so that each is at work also when fewer threads start.</summary>
        static Lane[] Lanes(List<DupFile> work, bool whole, DupOptions opt)
        {
            var drives = opt.Drives;
            if (drives == null)
            {
                var one = new Lane[Math.Min(work.Count, Math.Max(1, whole ? opt.Threads : opt.ProbeThreads))];
                var all = new Lane(work.Count);
                for (int i = 0; i < one.Length; i++) one[i] = all;
                return one;
            }
            var files = new List<int>[drives.Length];
            for (int i = 0; i < files.Length; i++) files[i] = new List<int>();
            for (int i = 0; i < work.Count; i++) files[DriveOf(work[i].Path, drives)].Add(i);
            var lanes = files.Select(list => new Lane(list)).ToArray();
            var readers = new List<Lane>();
            for (int nth = 0; ; nth++)
            {
                int before = readers.Count;
                for (int d = 0; d < drives.Length; d++)
                    if (nth < Math.Min(files[d].Count, whole ? drives[d].Threads : drives[d].ProbeThreads)) readers.Add(lanes[d]);
                if (readers.Count == before) return readers.ToArray();
            }
        }

        static int DriveOf(string path, DupOptions.DriveReaders[] drives)
        {
            int found = 0, length = 0;
            for (int d = 0; d < drives.Length; d++)
                foreach (string root in drives[d].Roots)
                    if (root.Length > length && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { found = d; length = root.Length; }
            return found;
        }

        static void KeepMatches(List<DupFile> work, HashMode mode, ProbeLimits limits, DupProgress progress, List<DupFile> full, List<DupFile> middle, PassIndex keys)
        {
            // If an optional interior read failed for any file, compare its entire original bucket in full.
            // Its unknown sample could match any of the other files.
            HashSet<int> retry = null;
            foreach (var file in work)
                if (file.Error != null && (mode == HashMode.Middle || file.Spread || file.Online))
                    (retry ??= new HashSet<int>()).Add(file.Bucket);
            // Only the first seven peers matter. Count by position in this batch, so we
            // don't need another hash table indexed by potentially sparse node numbers.
            const byte MiddlePeers = InteriorGroup - 1;
            byte[] peers = null;
            keys.Reset();
            for (int i = 0; i < work.Count; i++)
            {
                var file = work[i];
                if (file.Size <= limits.Whole) continue;
                int parent = file.Bucket;
                file.Bucket = -1;
                if (mode == HashMode.Ends && file.Error != null && !file.Spread && !file.Online) continue;
                file.Unsure = retry?.Contains(parent) == true;
                ulong hash = file.Unsure ? 0UL : keys.Sample(i);
                int match = keys.First(i, parent, hash, singleWriter: true);
                if (match >= 0)
                {
                    var first = work[match];
                    file.Bucket = first.Bucket = match;
                    if (mode == HashMode.Ends && !file.Spread && file.Size >= limits.Middle && file.Size < MiddleProbeSize && !limits.Disk && !limits.SamplesOnly)
                    {
                        peers ??= new byte[work.Count];
                        if (peers[match] < MiddlePeers) peers[match]++;
                    }
                }
            }
            // Filtering in read order keeps the next pass in physical order without another sort.
            int done = 0;
            long skipped = 0;
            foreach (var file in work)
            {
                if (file.Size <= limits.Whole) continue;
                bool needsMiddle = mode == HashMode.Ends && !file.Spread && file.Size >= limits.Middle;
                if (file.Bucket < 0)
                {
                    done++;
                    skipped += (file.Online ? 0 : file.Size) + (needsMiddle ? limits.MiddleBytes(file.Size) : 0);
                }
                else
                {
                    file.Error = null;
                    if (peers != null && needsMiddle && file.Size < MiddleProbeSize && peers[file.Bucket] < MiddlePeers)
                    {
                        needsMiddle = false;
                        skipped += limits.MiddleBytes(file.Size);
                    }
                    // Later passes can combine files from different lists. Restore the
                    // original node key before a file leaves this batch.
                    file.Bucket = work[file.Bucket].Node;
                    (needsMiddle ? middle : full).Add(file);
                }
            }
            Interlocked.Add(ref progress.Done, done);
            Interlocked.Add(ref progress.BytesSkipped, skipped);
        }

        /// <summary>The sets the samples make of the files that are large enough to be told of now.</summary>
        static List<DuplicateGroup> Likely(List<DupFile> files, Matches matches)
        {
            var firsts = new Dictionary<int, DupFile>();
            var buckets = new int[files.Count];
            for (int i = 0; i < buckets.Length; i++) buckets[i] = files[i].Bucket;
            foreach (var file in files) file.Likely = file.Size >= LikelySize && !file.Unsure;
            for (int i = 0; i < buckets.Length; i++)
            {
                var file = files[i];
                if (!file.Likely) continue;
                if (firsts.TryGetValue(buckets[i], out var first)) matches.Add(first, file, 0);
                else firsts.Add(buckets[i], file);
            }
            var sets = matches.Finish();
            for (int i = 0; i < buckets.Length; i++) files[i].Bucket = buckets[i];
            return sets;
        }

        // The work list is fixed during a pass. Each reader owns one entry at a
        // time. Publish it only after the key and the link to the old head are
        // complete. Once published it stays immutable until all readers finish.
        internal sealed class PassIndex
        {
            struct Entry
            {
                internal ulong Hash;
                internal int Parent, Next;
            }

            readonly Entry[] _entries;
            readonly int[] _heads;

            internal PassIndex(int count)
            {
                _entries = new Entry[count];
                int capacity = 1;
                while (capacity < count) capacity = checked(capacity * 2);
                _heads = new int[capacity];
            }

            internal int Capacity => _entries.Length;
            internal void Reset() => Array.Clear(_heads, 0, _heads.Length);
            internal void Sample(int index, ulong hash) => _entries[index].Hash = hash;
            internal ulong Sample(int index) => _entries[index].Hash;

            internal int First(int index, int parent, ulong hash, bool singleWriter = false)
            {
                int slot = unchecked((int)(hash ^ (hash >> 32)) + parent * -1640531527) & (_heads.Length - 1);
                ref int head = ref _heads[slot];
                ref var entry = ref _entries[index];
                entry.Hash = hash;
                entry.Parent = parent;
                int previous = 0;
                while (true)
                {
                    int start = Volatile.Read(ref head);
                    // If another reader published first, only the new links need checking.
                    for (int j = start; j != previous; j = _entries[j - 1].Next)
                    {
                        ref var item = ref _entries[j - 1];
                        if (item.Parent == parent && item.Hash == hash) return j - 1;
                    }
                    entry.Next = start;
                    // KeepMatches runs only after the parallel readers have joined.
                    if (singleWriter) { head = index + 1; return -1; }
                    if (Interlocked.CompareExchange(ref head, index + 1, start) == start) return -1;
                    previous = start;
                }
            }
        }

        /// <summary>The sets that free the most first, and equal ones by path: the readers finish in another order each time,
        /// and the sets must not change places in a second search.</summary>
        static void LargestFirst(List<DuplicateGroup> sets) => Sort(sets, null, (a, b) =>
            b.Wasted.CompareTo(a.Wasted) is int c && c != 0 ? c : string.CompareOrdinal(a.Files[0].Path, b.Files[0].Path));

        sealed class Matches
        {
            readonly List<DuplicateGroup> _sets = new List<DuplicateGroup>();
            readonly Dictionary<DupFile, HashSet<(uint, ulong)>> _identities;
            readonly Dictionary<DupFile, List<int>> _again = new Dictionary<DupFile, List<int>>();
            readonly Action<DupFile, DupFile, bool> _found;

            public Matches(bool checkLinks, Action<DupFile, DupFile, bool> found)
            {
                if (checkLinks) _identities = new Dictionary<DupFile, HashSet<(uint, ulong)>>();
                _found = found;
            }

            public void Add(DupFile first, DupFile file, ulong hash)
            {
                bool needFirst;
                lock (_sets)
                {
                    if (_identities == null) { Append(first, file, hash); return; }
                    needFirst = !_identities.ContainsKey(first);
                }
                // Separate scan roots can contain two names for one file. Open the paths outside the
                // result lock, so readers can check different files concurrently.
                var firstId = needFirst ? RawFiles.Identity(first.Path) : null;
                var fileId = RawFiles.Identity(file.Path);
                lock (_sets)
                {
                    if (!_identities.TryGetValue(first, out var ids))
                    {
                        _identities[first] = ids = new HashSet<(uint, ulong)>();
                        if (firstId.HasValue) ids.Add(firstId.Value);
                    }
                    if (fileId.HasValue && !ids.Add(fileId.Value))
                    {
                        if (!_again.TryGetValue(first, out var again)) _again[first] = again = new List<int>();
                        again.Add(file.Node);
                        if (first.Bucket < 0) _sets[~first.Bucket].Again = again;
                        return;
                    }
                    Append(first, file, hash);
                }
            }

            void Append(DupFile first, DupFile file, ulong hash)
            {
                // Once a whole hash has been published the index holds its
                // original bucket. The first file can point straight at its set.
                DuplicateGroup group;
                if (first.Bucket < 0) group = _sets[~first.Bucket];
                else
                {
                    first.Bucket = ~_sets.Count;
                    group = new DuplicateGroup { Size = file.Size, Hash = file.Size <= 2L * Probe ? 0 : hash };
                    group.Files.Add(first);
                    if (_again.TryGetValue(first, out var again)) group.Again = again;
                    _sets.Add(group);
                }
                group.Files.Add(file);
                _found?.Invoke(first, file, group.Files.Count == 2);
            }

            // Sorting a large set compares the same directory prefix over and
            // over. Only remove identical UTF-16 units ending at a separator.
            static void SortPaths(List<DupFile> files)
            {
                string first = files[0].Path;
                int common = first.Length;
                for (int i = 1; i < files.Count && common > 0; i++)
                {
                    string path = files[i].Path;
                    common = Math.Min(common, path.Length);
                    int j = 0;
                    while (j < common && path[j] == first[j]) j++;
                    common = j;
                }
                while (common > 0 && first[common - 1] != '\\') common--;
                files.Sort((a, b) => string.Compare(a.Path, common, b.Path, common, int.MaxValue, StringComparison.OrdinalIgnoreCase));
            }

            public List<DuplicateGroup> Finish()
            {
                foreach (var group in _sets)
                {
                    var files = group.Files;
                    if (files.Count == 2)
                    {
                        if (StringComparer.OrdinalIgnoreCase.Compare(files[0].Path, files[1].Path) > 0) files.Reverse();
                    }
                    else if (files.Count >= 64) SortPaths(files);
                    else files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path));
                }
                LargestFirst(_sets);
                return _sets;
            }
        }
    }
}
