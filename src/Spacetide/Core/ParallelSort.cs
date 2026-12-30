using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// Sorts large lists on all cores: pieces sorted side by side, then merged two by two, each merge itself split
    /// between threads.  For orders whose every comparison is a call into Windows - File Explorer's order of names
    /// (StrCmpLogicalW, about 0.15 microseconds a comparison) and the user's language - where one thread takes a
    /// second and more for half a million names.  Small lists are sorted as before, on the calling thread.
    /// </summary>
    /// <remarks>The merges are stable, so with a comparison that never calls two different items equal (ties broken by
    /// position, as the callers do) the result is exactly what one <see cref="Array.Sort{T}(T[], Comparison{T})"/> gives.</remarks>
    internal static class ParallelSort
    {
        /// <summary>Below this many items a list is sorted on the calling thread: starting threads would cost more.</summary>
        internal const int Min = 16384;
        /// <summary>The least a thread is given to sort on its own.</summary>
        const int PerPiece = 2048;

        // Windows compares each adjacent pair. Even when a single folder holds most
        // of the selection its order can be checked in parallel, including the seams.
        internal static bool Ordered(int start, int length, Func<int, bool> follows, CancellationToken ct)
        {
            void Check()
            {
                WorkPause.Point(ct);
                ct.ThrowIfCancellationRequested();
            }
            Check();
            int end = start + length;
            int first = length < Min ? end : start + 64;
            for (int i = start + 1; i < first; i++)
            {
                if ((i & 4095) == 0) Check();
                if (!follows(i)) return false;
            }
            if (first == end) return true;
            return Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(first, end, PerPiece),
                new ParallelOptions { CancellationToken = ct }, (range, loop) =>
                {
                    Check();
                    for (int i = range.Item1; i < range.Item2; i++)
                        if (!follows(i)) { loop.Stop(); return; }
                }).IsCompleted;
        }

        // Only the last retained entry has to be in its final position to reject later hits.
        // Partition equal keys together and bound the work even on unfortunate input orders.
        internal static void KeepFirst(List<int> hits, int limit, Comparison<int> by)
        {
            if (limit >= hits.Count) return;
            if (limit == 0) { hits.Clear(); return; }
            int lo = 0, hi = hits.Count - 1, target = limit - 1;
            long budget = 4L * hits.Count;
            while (lo < hi)
            {
                budget -= hi - lo + 1;
                if (budget < 0)
                {
                    hits.Sort(by);
                    break;
                }
                int pivot = hits[lo + ((hi - lo) >> 1)];
                int left = lo, right = hi, at = lo;
                while (at <= right)
                {
                    int id = hits[at], cmp = by(id, pivot);
                    if (cmp < 0)
                    {
                        hits[at++] = hits[left];
                        hits[left++] = id;
                    }
                    else if (cmp > 0)
                    {
                        hits[at] = hits[right];
                        hits[right--] = id;
                    }
                    else at++;
                }
                if (target < left) hi = left - 1;
                else if (target > right) lo = right + 1;
                else break;
            }
            hits.RemoveRange(limit, hits.Count - limit);
        }

        // A size cutoff also has a scan position. Partition in both directions,
        // skipping hits already on the correct side instead of moving every ID.
        internal static void KeepLargest(List<int> ids, int limit, CompactLongs sizes, Comparison<int> compare)
        {
            if (ids.Count <= limit) return;
            if (limit == 0) { ids.Clear(); return; }
            int lo = 0, hi = ids.Count - 1, target = limit - 1;
            long budget = 4L * ids.Count;
            while (lo < hi)
            {
                budget -= hi - lo + 1;
                if (budget < 0)
                {
                    KeepFirst(ids, limit, compare);
                    return;
                }
                int left = lo, right = hi;
                int pivot = ids[lo + ((hi - lo) >> 1)];
                long size = sizes[pivot];
                while (left <= right)
                {
                    int a = ids[left], b = ids[right];
                    while (left < right)
                    {
                        long x = sizes[a];
                        if (x < size || (x == size && a >= pivot)) break;
                        a = ids[++left];
                    }
                    while (right > left)
                    {
                        long x = sizes[b];
                        if (x > size || (x == size && b <= pivot)) break;
                        b = ids[--right];
                    }
                    if (left == right)
                    {
                        if (a == pivot) { left++; right--; }
                        else if (compare(a, pivot) < 0) left++;
                        else right--;
                        break;
                    }
                    ids[left++] = b;
                    ids[right--] = a;
                }
                if (target <= right) hi = right;
                else if (target >= left) lo = left;
                else break;
            }
            ids.RemoveRange(limit, ids.Count - limit);
        }

        // IDs arrive in scan order. Scatter equal digits in that order, including
        // across worker boundaries, so equal sizes need no second comparison.
        internal static unsafe NodeList LargestFirst(NodeList ids, CompactLongs sizes, ulong differing, CancellationToken ct)
        {
            if (differing == 0 || ids.Count < 2) return ids;
            int n = ids.Count;
            int lanes = Math.Min(Environment.ProcessorCount, Math.Max(1, n / 4096));
            var buckets = new int[lanes * 256];
            using var digits = new NativeScratch<byte>(n);
            byte* digit = digits.Ptr;
            var spare = new NodeList(n);
            var options = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = lanes };
            for (int shift = 0; differing != 0; shift += 8, differing >>= 8)
            {
                while ((differing & 1) == 0) { differing >>= 1; shift++; }
                int* from = ids.Ptr, to = spare.Ptr;
                Array.Clear(buckets, 0, buckets.Length);
                Parallel.For(0, lanes, options, lane =>
                {
                    int start = (int)((long)n * lane / lanes), end = (int)((long)n * (lane + 1) / lanes);
                    for (int i = start; i < end; i++)
                    {
                        // Save the bucket actually counted. A live update cannot
                        // change which output slot this worker owns.
                        byte key = (byte)((sizes[from[i]] ^ long.MinValue) >> shift);
                        digit[i] = key;
                        buckets[lane * 256 + key]++;
                    }
                });
                int at = 0;
                for (int d = 255; d >= 0; d--)
                    for (int slot = d; slot < buckets.Length; slot += 256)
                    {
                        int count = buckets[slot];
                        buckets[slot] = at;
                        at += count;
                    }
                Parallel.For(0, lanes, options, lane =>
                {
                    int start = (int)((long)n * lane / lanes), end = (int)((long)n * (lane + 1) / lanes);
                    for (int i = start; i < end; i++)
                        to[buckets[lane * 256 + digit[i]]++] = from[i];
                });
                (ids, spare) = (spare, ids);
            }
            spare.Dispose();
            return ids;
        }

        /// <summary>Sorts <paramref name="items"/> by <paramref name="compare"/>, on all cores when it is long.</summary>
        public static void Sort(int[] items, Comparison<int> compare)
        {
            if (items.Length >= Min)
            {
                int direction = Direction(items.Length, (a, b) => compare(items[a], items[b]), default);
                if (direction < 0) Array.Reverse(items);
                if (direction != 0) return;
            }
            Sort(items, compare, Environment.ProcessorCount);
        }

        // A series of photos or a list of equal sizes often arrives in order.
        // Require strict order in either direction. Any ties without a tie breaker
        // must be left to the usual sort, particularly when reversing.
        static int Direction(int count, Comparison<int> by, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (count < 2) return 1;
            // A sort without a stop token may be inside a lock. Do not pause there.
            if (!token.CanBeCanceled && WorkPause.Current != null) return 0;
            bool reverse = by(0, 1) > 0;
            bool Follows(int i) => reverse ? by(i - 1, i) > 0 : by(i - 1, i) < 0;
            if (count >= Min && (!Follows(count - 1) || !Follows(count / 2))) return 0;
            return Ordered(0, count, Follows, token) ? (reverse ? -1 : 1) : 0;
        }

        /// <summary>Positions in the requested order, or null if no rearrangement is needed.</summary>
        /// <param name="least">From how many items on it is worth several threads: fewer where each comparison is a call into Windows.</param>
        internal static int[] Order(int count, Comparison<int> compare, CancellationToken token = default, int least = Min)
        {
            int direction = Direction(count, compare, token);
            if (direction > 0) return null;
            var order = Positions(count, direction < 0);
            if (direction == 0) Sort(order, compare, Environment.ProcessorCount, least: least);
            return order;
        }

        /// <summary>A writable index over a list. Allocate once, including for very long lists.</summary>
        internal static int[] Positions(int count, bool reverse = false)
        {
            var order = new int[count];
            if (reverse)
                for (int i = 0; i < count; i++) order[i] = count - 1 - i;
            else
                for (int i = 0; i < count; i++) order[i] = i;
            return order;
        }

        /// <summary>As <see cref="Sort(int[], Comparison{int})"/> with at most <paramref name="threads"/> threads (the
        /// fixtures try several).</summary>
        internal static void Sort(int[] items, Comparison<int> compare, int threads, int[] scratch = null, int least = Min)
        {
            int n = items.Length;
            int pieces = 1;
            if (n >= least)
                while (pieces * 2 <= threads && n / (pieces * 2) >= Math.Min(PerPiece, least / 4)) pieces *= 2;
            if (pieces < 2)
            {
                Array.Sort(items, compare);
                return;
            }
            var bounds = new int[pieces + 1];
            for (int i = 0; i <= pieces; i++) bounds[i] = (int)((long)n * i / pieces);
            var comparer = Comparer<int>.Create(compare);
            Parallel.For(0, pieces, i =>
            {
                int lo = bounds[i], hi = bounds[i + 1];
                // One misplaced item need not cost a full sort of every other piece.
                for (int at = lo + 1; at < hi; at++)
                    if (compare(items[at - 1], items[at]) >= 0)
                    {
                        Array.Sort(items, lo, hi - lo, comparer);
                        break;
                    }
            });

            // merge neighbouring pieces two by two until one is left; each merge is split into as many parts as it has
            // pieces, so every round keeps all the threads busy
            // A caller can lend us a finished index. Only its first n positions
            // are used. The first merge overwrites every one before reading it.
            int[] from = items, to = scratch != null && scratch.Length >= n && scratch != items ? scratch : new int[n];
            for (int width = 1; width < pieces; width *= 2)
            {
                int parts = 2 * width;   // per merge
                var src = from;
                var dst = to;
                Parallel.For(0, pieces, k =>
                {
                    int m = k / parts, part = k % parts;   // merge m, the part of it this task does
                    int lo = bounds[m * parts], mid = bounds[m * parts + width], hi = bounds[(m + 1) * parts];
                    int d0 = (int)((long)(hi - lo) * part / parts), d1 = (int)((long)(hi - lo) * (part + 1) / parts);
                    if (compare(src[mid - 1], src[mid]) <= 0)
                    {
                        Array.Copy(src, lo + d0, dst, lo + d0, d1 - d0);
                        return;
                    }
                    int a0 = TakenFromFirst(src, lo, mid, hi, d0, compare), a1 = TakenFromFirst(src, lo, mid, hi, d1, compare);
                    Merge(src, lo + a0, lo + a1, mid + d0 - a0, mid + d1 - a1, dst, lo + d0, compare);
                });
                from = dst;
                to = src;
            }
            if (!ReferenceEquals(from, items)) Array.Copy(from, items, n);
        }

        /// <summary>Stable positions by key, leaving ties in the original order in both directions.</summary>
        internal static int[] ByKey<T>(T[] keys, IComparer<T> by, bool descending = false, CancellationToken stop = default) =>
            Order(keys.Length, (a, b) =>
            {
                int c = descending ? by.Compare(keys[b], keys[a]) : by.Compare(keys[a], keys[b]);
                return c != 0 ? c : a.CompareTo(b);
            }, stop);

        /// <summary>Item numbers in key order. Reuse the index as the result when the keys are no longer needed.</summary>
        internal static int[] SortBy<T>(int[] items, T[] keys, IComparer<T> by, bool descending, CancellationToken stop = default)
        {
            var order = ByKey(keys, by, descending, stop);
            if (order == null) return items;
            for (int i = 0; i < order.Length; i++) order[i] = items[order[i]];
            return order;
        }

        /// <summary>Sorts <paramref name="keys"/> and <paramref name="items"/> together by the keys, as
        /// <see cref="Array.Sort{TKey, TValue}(TKey[], TValue[], IComparer{TKey})"/> does; keys that compare equal keep
        /// the order they were in (as with LINQ's OrderBy), whatever the length.</summary>
        public static void Sort<T>(T[] keys, int[] items, IComparer<T> comparer)
        {
            int n = keys.Length;
            var order = ByKey(keys, comparer);
            if (order == null) return;
            var k2 = new T[n];
            var i2 = new int[n];
            for (int i = 0; i < n; i++)
            {
                k2[i] = keys[order[i]];
                i2[i] = items[order[i]];
            }
            Array.Copy(k2, keys, n);
            Array.Copy(i2, items, n);
        }

        /// <summary>How many of the first <paramref name="k"/> items of the merge of s[lo..mid) and s[mid..hi) come from
        /// the first run (on a tie the first run's item goes first).</summary>
        static int TakenFromFirst(int[] s, int lo, int mid, int hi, int k, Comparison<int> compare)
        {
            int first = mid - lo, second = hi - mid;
            int low = Math.Max(0, k - second), high = Math.Min(k, first);
            while (low < high)
            {
                int i = (low + high) >> 1, j = k - i;   // i < first and j >= 1 here
                if (compare(s[mid + j - 1], s[lo + i]) < 0) high = i;
                else low = i + 1;
            }
            return low;
        }

        static void Merge(int[] s, int a, int aEnd, int b, int bEnd, int[] d, int at, Comparison<int> compare)
        {
            while (a < aEnd && b < bEnd) d[at++] = compare(s[b], s[a]) < 0 ? s[b++] : s[a++];
            while (a < aEnd) d[at++] = s[a++];
            while (b < bEnd) d[at++] = s[b++];
        }
    }
}
