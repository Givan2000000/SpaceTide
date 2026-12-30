using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    public static partial class NameSearch
    {
        // Smaller keys sort first. In best-match order the rank takes precedence over the size.
        const int NodeMask = (1 << RankShift) - 1;
        static long SortKey(FileTree tree, CompactLongs sizes, Order order, bool descending, int node)
        {
            if (order == Order.Size) return descending ? long.MaxValue - Math.Max(0, sizes[node]) : sizes[node];
            if (order == Order.Changed) return descending ? long.MaxValue - Math.Max(0, tree.Modified[node]) : tree.Modified[node];

            const int sizeBits = 56;
            const long maxSize = (1L << sizeBits) - 1;
            long size = Math.Min(maxSize, Math.Max(0, sizes[node & NodeMask]));
            return ((long)(node >> RankShift) << sizeBits) | (maxSize - size);
        }

        internal static List<int> OrderMatches(FileTree tree, int[] ids, CompactLongs sizes, Order order, bool descending,
                                      int limit, CancellationToken ct, bool keepRanks = false)
        {
            if (limit == 0) return new List<int>();
            if (limit >= ids.Length && ids.Length >= ParallelSort.Min)
            {
                using var sorted = InOrder(tree, ids, sizes, order, descending, ct);
                var all = new List<int>(sorted);
                if (order == Order.Best && !keepRanks)
                    for (int i = 0; i < all.Count; i++) all[i] &= NodeMask;
                return all;
            }
            if (order == Order.Name) return FirstByName(tree, ids, limit, descending, ct);
            if (order == Order.Folder) return FirstByFolder(tree, ids, limit, descending, ct);

            List<int> Result(int[] sorted, int count)
            {
                var result = new List<int>(new ArraySegment<int>(sorted, 0, Math.Min(sorted.Length, count)));
                if (order == Order.Best && !keepRanks)
                    for (int i = 0; i < result.Count; i++) result[i] &= NodeMask;
                return result;
            }
            if (ids.Length <= (long)limit * 4)
            {
                var keys = new long[ids.Length];
                for (int i = 0; i < ids.Length; i++) keys[i] = SortKey(tree, sizes, order, descending, ids[i]);
                Array.Sort(keys, ids);
                NameTies(tree, keys, ids);
                return Result(ids, limit);
            }
            // A common query may match millions of names. A bounded max-heap keeps the worst retained key
            // at the root, so one comparison can discard a match that would fall outside the limit.
            var heapIds = new int[limit];
            var heapKeys = new long[limit];
            SelectBest(tree, sizes, order, descending, ids, 0, ids.Length, heapIds, heapKeys);
            Array.Sort(heapKeys, heapIds);
            NameTies(tree, heapKeys, heapIds);
            return Result(heapIds, limit);
        }

        /// <summary>Entries alike in the order that was asked for stand by name.</summary>
        static void NameTies(FileTree tree, long[] keys, int[] ids)
        {
            Comparer<int> byName = null;
            for (int i = 1, first = 0; i <= ids.Length; i++)
            {
                if (i < ids.Length && keys[i] == keys[first]) continue;
                if (i - first > 1) Array.Sort(ids, first, i - first, byName ??= Comparer<int>.Create((a, b) => CompareNames(tree, a & NodeMask, b & NodeMask)));
                first = i;
            }
        }

        // The heap can occupy the front of the input. Only slots already visited are overwritten,
        // so the next batch can be appended after the retained IDs without rebuilding their keys.
        static void SelectBest(FileTree tree, CompactLongs sizes, Order order, bool descending, int[] ids,
            int start, int end, int[] heapIds, long[] heapKeys)
        {
            int limit = heapKeys.Length, heapCount = start;
            for (int matchIndex = start; matchIndex < end; matchIndex++)
            {
                int node = ids[matchIndex];
                long key = SortKey(tree, sizes, order, descending, node);
                int slot;
                if (heapCount < limit)
                {
                    // Insert at the end and sift up.
                    for (slot = heapCount++; slot > 0; slot = (slot - 1) / 2)
                    {
                        int parent = (slot - 1) / 2;
                        if (heapKeys[parent] >= key) break;
                        heapKeys[slot] = heapKeys[parent];
                        heapIds[slot] = heapIds[parent];
                    }
                }
                else if (key < heapKeys[0])
                {
                    // Replace the root and sift down.
                    for (slot = 0; ; )
                    {
                        int child = 2 * slot + 1;
                        if (child >= limit) break;
                        if (child + 1 < limit && heapKeys[child + 1] > heapKeys[child]) child++;
                        if (heapKeys[child] <= key) break;
                        heapKeys[slot] = heapKeys[child];
                        heapIds[slot] = heapIds[child];
                        slot = child;
                    }
                }
                else continue;
                heapKeys[slot] = key;
                heapIds[slot] = node;
            }
        }

        /// <summary>Keeps the first matches by name with single-byte first-character rejection against the current cutoff.</summary>
        static List<int> FirstByName(FileTree t, int[] ids, int limit, bool descending, CancellationToken ct, SearchWorker worker = null)
        {
            Comparison<int> by = descending
                ? (Comparison<int>)((a, b) => CompareNames(t, b, a))
                : (a, b) => CompareNames(t, a, b);
            if (ids != null && ids.Length <= (long)limit * 4)
            {
                Array.Sort(ids, by);
                return ids.Take(limit).ToList();
            }
            var chunks = worker == null ? new[] { new ArraySegment<int>(ids) } : worker.Blocks();
#if !NATIVE_PASTE
            if ((ids?.Length ?? worker.Total) >= ParallelSort.Min && NativeNames.First(t, chunks, limit, descending, ct) is { } first)
            {
                if (worker == null) first.Sort(by);
                return first;
            }
#endif
            var best = new List<int>(limit * 4);
            var starts = t.NameStart;
            var lens = t.NameLen;
            var bytes = t.Names;
            int worst = -1;
            int worstFirst = -1; // folded ASCII first char of worst; -1 for empty or non-ASCII
            bool worstDigit = false;
            void UpdateWorst(int w)
            {
                worst = w;
                worstFirst = -1;
                worstDigit = false;
                int s = starts[w];
                if (s >= 0 && lens[w] > 0)
                {
                    byte b = bytes[s];
                    if (b < 128)
                    {
                        worstFirst = (uint)(b - 'a') <= 25 ? b - 32 : b;
                        worstDigit = b >= '0' && b <= '9';
                    }
                }
            }
            foreach (var chunk in chunks)
            for (int i = 0; i < chunk.Count; i++)
            {
                int id = chunk.Array[i];
                if (worst >= 0)
                {
                    if (worstFirst >= 0)
                    {
                        int s = starts[id];
                        if (s >= 0 && lens[id] > 0)
                        {
                            byte b = bytes[s];
                            if (b < 128 && !(worstDigit && b >= '0' && b <= '9'))
                            {
                                int f = (uint)(b - 'a') <= 25 ? b - 32 : b;
                                if (descending ? f < worstFirst : f > worstFirst) continue;
                            }
                        }
                    }
                    int cmp = descending ? CompareNames(t, worst, id) : CompareNames(t, id, worst);
                    if (cmp >= 0) continue;
                }
                best.Add(id);
                if (best.Count < limit * 4) continue;
                ct.ThrowIfCancellationRequested();
                ParallelSort.KeepFirst(best, limit, by);
                UpdateWorst(best[limit - 1]);
            }
            if (best.Count > limit) ParallelSort.KeepFirst(best, limit, by);
            if (worker == null) best.Sort(by);
            return best;
        }

        const int BySize = int.MaxValue - 1, ById = int.MaxValue;   // the last levels of a sort: the largest first, then as the scan has them
        const int Name = 1, PlaceShift = 10;                        // those of a name before them: how far it has been compared

        /// <summary>All of a long list in an order.  Entries alike in it come largest first.</summary>
        internal static NodeList InOrder(FileTree tree, IList<int> ids, CompactLongs sizes, Order order, bool descending, CancellationToken ct)
        {
            ulong Last(int node, int level) => level == ById ? (ulong)(uint)node : (ulong)SortKey(tree, sizes, Order.Size, true, node);
            int AfterLast(int level) => level == BySize ? ById : -1;
            ulong turn = descending ? ulong.MaxValue : 0;
            if (order == Order.Name)
                return KeySort.Sort(ids, (node, level) => level >= BySize ? Last(node, level) : turn ^ NameKey(tree, node, Math.Max(Name, level), 8, out _),
                    (node, level) => level >= BySize ? AfterLast(level) : AfterName(tree, node, Math.Max(Name, level), 8), ct);
            if (order == Order.Folder)
            {
                // the place of its folder, and as much of its name as there is room for beside it
                var folders = new FolderPlaces(tree, ct);
                int letters = 7;
                while (letters > 1 && (long)folders.Count >> (8 * (8 - letters)) != 0) letters--;
                return KeySort.Sort(ids, (node, level) => level >= BySize ? Last(node, level)
                        : turn ^ (level == 0 ? (ulong)(uint)folders.Of(tree.Parent[node]) << (8 * letters) | NameKey(tree, node, Name, letters, out _)
                                             : NameKey(tree, node, level, 8, out _)),
                    (node, level) => level >= BySize ? AfterLast(level) : AfterName(tree, node, Math.Max(Name, level), level == 0 ? letters : 8), ct);
            }
            int after = order == Order.Changed ? BySize : ById;
            // KeySort compares unsigned values. Flip the sign bit to keep the same order as the first results.
            return KeySort.Sort(ids, (node, level) => level >= BySize ? Last(node, level) : (ulong)SortKey(tree, sizes, order, descending, node) ^ (1UL << 63),
                (node, level) => level >= BySize ? AfterLast(level) : after, ct);
        }

        /// <summary>By a number each entry has, and those with the same one largest first.</summary>
        internal static NodeList InGroups(FileTree tree, IList<int> ids, CompactLongs sizes, Func<int, ulong> group, CancellationToken ct) =>
            KeySort.Sort(ids, (node, level) => level == 0 ? group(node) : level == ById ? (ulong)(uint)node : (ulong)SortKey(tree, sizes, Order.Size, true, node),
                (node, level) => level == 0 ? BySize : level == BySize ? ById : -1, ct);

        static int AfterName(FileTree tree, int node, int level, int room)
        {
            NameKey(tree, node, level, room, out int next);
            return next;
        }

        /// <summary>The next bytes of a name, written so that they compare as <see cref="CompareNames(FileTree, int, int)"/> does:
        /// letters in upper case, a number by how many digits it has and then by them.</summary>
        /// <param name="level">How much of the name was compared before; entries alike so far have come equally far.</param>
        internal static unsafe ulong NameKey(FileTree t, int node, int level, int room, out int next)
        {
            int start = t.NameStart[node], length = t.NameLen[node], done = level - Name;
            if (start < 0) return NameKey(new CharLetters(t.WideNames), ~start, length, done, 0, room, out next);
            ulong key = 0;
            int at = start + (done >> PlaceShift), take = Math.Min(room, start + length - at);
            if ((done & ((1 << PlaceShift) - 1)) == 0 && at + 8 <= t.Names.Length)
            {
                // Eight letters at a time, up to the first that has rules of its own: a digit, the sign between folders, or one beyond ASCII.
                const ulong each = 0x0101010101010101, high = 0x80 * each;
                ulong eight = *(ulong*)(t.Names.Ptr + at);
                ulong special = (eight | (eight + 0x50 * each) & ~(eight + 0x46 * each) | ~((eight ^ '\\' * each) + 0x7F * each)) & high;
                int plain = special == 0 ? take : Math.Min(take, (int)((((special & (0 - special)) - 1 & each) * each) >> 56) - 1);
                if (plain > 0)
                {
                    eight -= ((eight + 0x1F * each) & ~(eight + 0x05 * each) & high) >> 2;   // in upper case
                    eight = eight >> 32 | eight << 32;
                    eight = (eight & 0xFFFF0000FFFF0000) >> 16 | (eight & 0x0000FFFF0000FFFF) << 16;
                    eight = (eight & 0xFF00FF00FF00FF00) >> 8 | (eight & 0x00FF00FF00FF00FF) << 8;
                    key = eight >> (64 - 8 * plain);
                    done += plain << PlaceShift;
                    room -= plain;
                    if (room == 0) { next = Name + done; return key; }
                }
            }
            return NameKey(new ByteLetters(t.Names), start, length, done, key, room, out next);
        }

        static ulong NameKey<T>(T name, int start, int length, int done, ulong key, int room, out int next) where T : struct, ILetters
        {
            int at = start + (done >> PlaceShift), end = start + length, skip = done & ((1 << PlaceShift) - 1);
            while (at < end)
            {
                int from = at, written = room + skip;
                char c = name[at];
                if ((uint)(c - '0') > 9)
                {
                    at++;
                    c = Rename.NameComparer.Fold(c);
                    if (c < 0xFF)
                    {
                        if (c == '\\') c = '\u0001';   // (between folders: a folder comes before those whose names go on)
                        key = key << 8 | c;
                        if (--room == 0) { next = Name + ((at - start) << PlaceShift); return key; }
                        continue;
                    }
                    Put(0xFF); Put(c >> 8); Put(c);
                }
                else
                {
                    while (at < end && name[at] == '0') at++;
                    int digits = at, zeros = at - from;
                    while (at < end && (uint)(name[at] - '0') <= 9) at++;
                    int many = at - digits;
                    Put('0');
                    if (many < 254) Put(many + 1);
                    else { Put(0xFF); Put(many >> 8); Put(many); }
                    for (int i = digits; i < at; i++) Put(name[i]);
                    // the same number: with more zeros before it first
                    if (zeros < 254) Put(255 - zeros);
                    else { Put(1); Put((65535 - zeros) >> 8); Put(65535 - zeros); }
                }
                if (room > 0) continue;
                // (a sign or a number that goes on: from there the next time, without what is written)
                next = Name + (skip < 0 ? ((from - start) << PlaceShift) + written : (at - start) << PlaceShift);
                return key;
            }
            next = BySize;
            return key << (8 * room);

            void Put(int value)
            {
                if (skip > 0) skip--;
                else if (room > 0) { key = key << 8 | (byte)value; room--; }
                else skip = -1;
            }
        }

        /// <summary>Which folder comes before which when they are listed by their paths, as a number for each.</summary>
        sealed class FolderPlaces
        {
            readonly uint[] _folders;    // a bit for each entry that is a folder
            readonly int[] _before;      // the folders before each 32 entries
            readonly int[] _place;
            internal int Count { get; }

            internal FolderPlaces(FileTree tree, CancellationToken ct)
            {
                int entries = tree.Count;
                _folders = new uint[(entries + 31) >> 5];
                _before = new int[_folders.Length];
                var options = new ParallelOptions { CancellationToken = ct };
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, _folders.Length, 4096), options, range =>
                {
                    for (int i = range.Item1; i < range.Item2; i++)
                        for (int node = i << 5, end = Math.Min(entries, node + 32); node < end; node++)
                            if (tree.IsDir(node)) _folders[i] |= 1u << (node & 31);
                });
                int count = 0;
                for (int i = 0; i < _folders.Length; i++)
                {
                    _before[i] = count;
                    count += Bits(_folders[i]);
                }
                Count = count;
                _place = new int[count];
                var nodes = new int[count];
                for (int i = 0, k = 0; i < _folders.Length; i++)
                    for (uint bits = _folders[i], node = (uint)i << 5; bits != 0; bits >>= 1, node++)
                        if ((bits & 1) != 0) nodes[k++] = (int)node;
                // the folders of each folder together and by name, then through them from the top
                var parents = tree.Parent;
                int Above(int node) => node == tree.Root || parents[node] < 0 ? -1 : At(parents[node]);
                using var byParent = KeySort.Sort(nodes,
                    (node, level) => level == 0 ? (ulong)(uint)(Above(node) + 1) : level == ById ? (ulong)(uint)node : NameKey(tree, node, level, 8, out _),
                    (node, level) => level == 0 ? Name : level == ById ? -1 : AfterName(tree, node, level, 8) is var next && next == BySize ? ById : next, ct);
                var first = new int[count + 2];
                foreach (int node in nodes) first[Above(node) + 2]++;
                for (int i = 1; i < first.Length; i++) first[i] += first[i - 1];
                var open = new Stack<(int Next, int End)>();
                open.Push((0, first[1]));
                int place = 0;
                while (open.Count > 0)
                {
                    var (next, end) = open.Pop();
                    if (next == end) continue;
                    open.Push((next + 1, end));
                    int folder = At(byParent[next]);
                    _place[folder] = place++;
                    open.Push((first[folder + 1], first[folder + 2]));
                }
            }

            static int Bits(uint x)
            {
                x -= (x >> 1) & 0x55555555;
                x = (x & 0x33333333) + ((x >> 2) & 0x33333333);
                return (int)(((x + (x >> 4)) & 0x0F0F0F0F) * 0x01010101 >> 24);
            }

            int At(int node) => _before[node >> 5] + Bits(_folders[node >> 5] & ((1u << (node & 31)) - 1));

            internal int Of(int folder) => folder < 0 ? 0 : _place[At(folder)];
        }

        /// <summary>A path as it compares with others: what lies in a folder comes right after it, before "Folder 2".</summary>
        readonly struct PathLetters<T> : ILetters where T : struct, ILetters
        {
            readonly T _path;
            internal PathLetters(T path) => _path = path;
            public char this[int i] => _path[i] is var c && c == '\\' ? '\u0001' : c;
            public string Text(int start, int len) => _path.Text(start, len);
        }

        /// <summary>Keeps the first matches by folder, then name, with one cached path per compared folder.</summary>
        static List<int> FirstByFolder(FileTree t, int[] ids, int limit, bool descending, CancellationToken ct,
            SearchWorker[] workers = null, int count = 0)
        {
            var parents = t.Parent;
            var paths = new Dictionary<int, string>();
            int folder1 = int.MinValue, folder2 = int.MinValue;
            string path1 = null, path2 = null;
            string PathOf(int folder)
            {
                if (folder == folder1) return path1;
                if (folder == folder2) return path2;
                if (!paths.TryGetValue(folder, out string p)) paths[folder] = p = folder >= 0 ? t.GetPath(folder) : "";
                folder2 = folder1;
                path2 = path1;
                folder1 = folder;
                path1 = p;
                return p;
            }
            // Most folders miss the cutoff on their first comparison. Use the path scratch buffer
            // for that comparison and keep a string only for folders that can still contribute.
            int CompareFolder(int folder, string cutoff)
            {
                var last = new PathLetters<StringLetters>(new StringLetters(cutoff));
                if (paths.TryGetValue(folder, out var path))
                    return CompareNames(new PathLetters<StringLetters>(new StringLetters(path)), 0, path.Length, last, 0, cutoff.Length);
                if (folder < 0) return -cutoff.Length;
                t.CopyPathToScratch(folder, out var buffer, out int start, out int length);
                return CompareNames(new PathLetters<ManagedCharLetters>(new ManagedCharLetters(buffer)), start, length, last, 0, cutoff.Length);
            }
            int Compare(int a, int b)
            {
                int pa = parents[a], pb = parents[b];
                int c = pa == pb ? 0 : CompareFolder(pa, PathOf(pb));
                if (c == 0) c = pa.CompareTo(pb);   // (folders told apart only by the case of a letter)
                return c != 0 ? c : CompareNames(t, a, b);
            }
            Comparison<int> by = descending ? (Comparison<int>)((a, b) => Compare(b, a)) : Compare;
            if (ids != null && ids.Length <= (long)limit * 4)
            {
                Array.Sort(ids, by);
                return ids.Take(limit).ToList();
            }
            var best = new List<int>(limit * 4);
            // Once a folder sorts past the cutoff, every later hit in that folder is discarded without
            // formatting or comparing its path again.
            var bits = (ids?.Length ?? count) >= (parents.Length + 7L) / 8
                ? new uint[(parents.Length + 31) >> 5] : null;
            var excluded = bits == null ? new HashSet<int>() : null;
            int worst = -1, worstParent = -1;
            string worstPath = null;
            int lastExcluded = int.MinValue;
            var chunks = workers == null ? new[] { new ArraySegment<int>(ids) } : workers.SelectMany(worker => worker.Blocks());
            foreach (var chunk in chunks)
            for (int i = 0; i < chunk.Count; i++)
            {
                int id = chunk.Array[i];
                if (worst >= 0)
                {
                    int parent = parents[id];
                    if (parent == lastExcluded) continue;
                    int folderOrder = 0;
                    if (parent != worstParent)
                    {
                        if (parent >= 0 && (bits != null ? (bits[parent >> 5] & (1u << (parent & 31))) != 0 : excluded.Contains(parent)))
                        {
                            lastExcluded = parent;
                            continue;
                        }
                        folderOrder = CompareFolder(parent, worstPath);
                        if (folderOrder == 0) folderOrder = parent.CompareTo(worstParent);
                        if (descending) folderOrder = -folderOrder;
                        if (folderOrder > 0)
                        {
                            if (parent >= 0)
                            {
                                if (bits != null) bits[parent >> 5] |= 1u << (parent & 31);
                                else excluded.Add(parent);
                                lastExcluded = parent;
                            }
                            continue;
                        }
                    }
                    if (folderOrder == 0)
                    {
                        int nc = descending ? CompareNames(t, worst, id) : CompareNames(t, id, worst);
                        if (nc >= 0) continue;
                    }
                }
                best.Add(id);
                if (best.Count < limit * 4) continue;
                ct.ThrowIfCancellationRequested();
                ParallelSort.KeepFirst(best, limit, by);
                worst = best[limit - 1];
                worstParent = parents[worst];
                worstPath = PathOf(worstParent);
            }
            if (best.Count > limit) ParallelSort.KeepFirst(best, limit, by);
            best.Sort(by);
            return best;
        }

        /// <summary>
        /// Two names in the order people expect: in any case of the letters, and a run of digits by its value (IMG2
        /// before IMG10).  On the names where they lie: no string is made.
        /// </summary>
        internal static int CompareNames(char[] a, int startA, int lenA, char[] b, int startB, int lenB)
            => CompareNames(new ManagedCharLetters(a), startA, lenA, new ManagedCharLetters(b), startB, lenB);

        /// <summary>Two entries of a scan by name, wherever their letters are kept.</summary>
        internal static int CompareNames(FileTree t, int a, int b)
        {
            int sa = t.NameStart[a], sb = t.NameStart[b], la = t.NameLen[a], lb = t.NameLen[b];
            var bytes = new ByteLetters(t.Names);
            if ((sa | sb) >= 0) return CompareNames(bytes, sa, la, bytes, sb, lb);
            var wide = new CharLetters(t.WideNames);
            if (sa >= 0) return CompareNames(bytes, sa, la, wide, ~sb, lb);
            if (sb >= 0) return CompareNames(wide, ~sa, la, bytes, sb, lb);
            return CompareNames(wide, ~sa, la, wide, ~sb, lb);
        }

        static int CompareNames<A, B>(A a, int startA, int lenA, B b, int startB, int lenB)
            where A : struct, ILetters where B : struct, ILetters
        {
            int i = 0, j = 0;
            while (i < lenA && j < lenB)
            {
                char x = a[startA + i], y = b[startB + j];
                if (x >= '0' && x <= '9' && y >= '0' && y <= '9')
                {
                    // two numbers: without their leading zeros, the longer is the larger; equally long, digit by digit
                    int i0 = i, j0 = j;
                    while (i < lenA && a[startA + i] == '0') i++;
                    while (j < lenB && b[startB + j] == '0') j++;
                    int di = i, dj = j;
                    while (i < lenA && a[startA + i] >= '0' && a[startA + i] <= '9') i++;
                    while (j < lenB && b[startB + j] >= '0' && b[startB + j] <= '9') j++;
                    if (i - di != j - dj) return (i - di).CompareTo(j - dj);
                    for (int k = 0; k < i - di; k++)
                        if (a[startA + di + k] != b[startB + dj + k]) return a[startA + di + k].CompareTo(b[startB + dj + k]);
                    if (di - i0 != dj - j0) return (dj - j0).CompareTo(di - i0);   // the same value: more zeros first (007 before 7)
                    continue;
                }
                if (x != y)
                {
                    char ux = Rename.NameComparer.Fold(x), uy = Rename.NameComparer.Fold(y);
                    if (ux != uy) return ux.CompareTo(uy);
                }
                i++;
                j++;
            }
            return (lenA - i).CompareTo(lenB - j);
        }

        /// <summary>The bounded first search can choose a different order for ties. Its rows stay first, in their order,
        /// when the full order arrives, so that nothing on screen moves.</summary>
        internal static void KeepFirst(List<int> first, List<int> all)
        {
            int same = 0;
            while (same < first.Count && same < all.Count && first[same] == all[same]) same++;
            if (same == first.Count) return;
            var shown = new HashSet<int>(first);
            // A large tie can scatter them across millions of matches. Rule out
            // most IDs by their low bits before consulting the full set.
            var bits = new uint[1024];
            foreach (int node in first) bits[(node >> 5) & (bits.Length - 1)] |= 1u << node;
            int kept = 0, left = first.Count;
            for (int i = 0; i < all.Count; i++)
            {
                int node = all[i];
                if ((bits[(node >> 5) & (bits.Length - 1)] & (1u << node)) != 0 && shown.Contains(node))
                {
                    // Each node occurs once. After the last one, the suffix is
                    // already in place. Shift just the other rows in this prefix.
                    if (--left != 0) continue;
                    for (int j = kept - 1; j >= 0; j--) all[first.Count + j] = all[j];
                    for (int j = 0; j < first.Count; j++) all[j] = first[j];
                    return;
                }
                all[kept++] = node;
            }
            // A bounded file-picker search can omit some of the previous ties.
            all.RemoveRange(kept, all.Count - kept);
            all.InsertRange(0, first);
        }
    }
}
