using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>
    /// Puts millions of entries in order by numbers instead of by comparing two of them at a time.  What an entry is sorted by
    /// is turned into a row of 64-bit numbers, looked at one after the other: most lists are settled by the first, so an entry's
    /// name is read once or twice and not at each of 25 comparisons.  The entries go straight into the list that is returned.
    /// </summary>
    internal sealed unsafe class KeySort
    {
        const int Alone = 1 << 16;      // so many are sorted by one thread
        const int Splits = 127;         // the parts: those between two of these numbers, and those equal to one
        const int Sampled = 32;         // looked at for each part, to make them about the same size
        const int Few = 24;             // sorted by moving each to its place

        /// <summary>The number of an entry at a level; the smaller comes first.</summary>
        readonly Func<int, int, ulong> _key;
        /// <summary>The level that decides between entries alike at this one, given one of them; -1 when none does.</summary>
        readonly Func<int, int, int> _next;
        readonly CancellationToken _stop;

        KeySort(Func<int, int, ulong> key, Func<int, int, int> next, CancellationToken stop) => (_key, _next, _stop) = (key, next, stop);

        internal static NodeList Sort(IList<int> ids, Func<int, int, ulong> key, Func<int, int, int> next, CancellationToken stop)
        {
            var sort = new KeySort(key, next, stop);
            int count = ids.Count;
            var to = new NodeList(count);
            try
            {
                if (count < Alone)
                {
                    using var room = new Room(count);
                    for (int i = 0; i < count; i++) room.Ids[i] = ids[i];
                    if (count > 1) sort.Within(room, 0, count, 0);
                    NativeArray<int>.CopyMemory(room.Ids, to.Ptr, (long)count * sizeof(int));
                }
                else if (ids is NodeList from) sort.Spread(from.Ptr, count, to.Ptr, 0, 0);
                else
                    fixed (int* given = ids as int[] ?? System.Linq.Enumerable.ToArray(ids)) sort.Spread(given, count, to.Ptr, 0, 0);
                GC.KeepAlive(ids);
                return to;
            }
            catch
            {
                to.Dispose();
                throw;
            }
        }

        /// <summary>Hands the entries out to parts that follow one another, and sorts each part by itself.</summary>
        void Spread(int* from, int n, int* to, int at, int level)
        {
            var sample = new ulong[(Splits + 1) * Sampled];
            for (int i = 0; i < sample.Length; i++) sample[i] = _key(from[(int)((long)n * i / sample.Length)], level);
            Array.Sort(sample);
            var splits = new ulong[Splits];
            for (int i = 0; i < Splits; i++) splits[i] = sample[(i + 1) * Sampled];

            const int parts = 2 * Splits + 1;
            int lanes = Environment.ProcessorCount;
            using var parted = new NativeScratch<byte>(n);
            byte* part = parted.Ptr;
            var place = new int[lanes * parts];
            var options = new ParallelOptions { CancellationToken = _stop };
            int Start(int lane) => (int)((long)n * lane / lanes);
            Parallel.For(0, lanes, options, lane =>
            {
                for (int i = Start(lane), end = Start(lane + 1); i < end; i++)
                {
                    ulong key = _key(from[i], level);
                    int low = 0, high = Splits;
                    while (low < high)
                    {
                        int middle = (low + high) >> 1;
                        if (splits[middle] < key) low = middle + 1; else high = middle;
                    }
                    int p = low < Splits && splits[low] == key ? 2 * low + 1 : 2 * low;
                    part[i] = (byte)p;
                    place[lane * parts + p]++;
                }
            });
            var starts = new int[parts + 1];
            starts[0] = at;
            for (int p = 0, next = at; p < parts; p++)
            {
                for (int lane = 0; lane < lanes; lane++)
                {
                    int count = place[lane * parts + p];
                    place[lane * parts + p] = next;
                    next += count;
                }
                starts[p + 1] = next;
            }
            Parallel.For(0, lanes, options, lane =>
            {
                for (int i = Start(lane), end = Start(lane + 1); i < end; i++) to[place[lane * parts + part[i]]++] = from[i];
            });
            parted.Dispose();
            int most = 0;
            for (int p = 0; p < parts; p++)
                if (starts[p + 1] - starts[p] is var count && ((p & 1) == 0 || count < Alone)) most = Math.Max(most, count);
            Parallel.For(0, parts, options, () => new Room(most), (p, state, room) =>
            {
                int start = starts[p], count = starts[p + 1] - start, here = level;
                if (count < 2 || (p & 1) == 1 && (here = _next(to[start], level)) < 0) return room;
                // (many alike, such as thousands of files of one name: what decides between them is again for all the cores)
                if ((p & 1) == 1 && count >= Alone)
                {
                    using var alike = new NativeScratch<int>(count);
                    NativeArray<int>.CopyMemory(to + start, alike.Ptr, (long)count * sizeof(int));
                    Spread(alike.Ptr, count, to, start, here);
                    return room;
                }
                NativeArray<int>.CopyMemory(to + start, room.Ids, (long)count * sizeof(int));
                Within(room, 0, count, here);
                NativeArray<int>.CopyMemory(room.Ids, to + start, (long)count * sizeof(int));
                return room;
            }, room => room.Dispose());
        }

        void Within(Room room, int start, int count, int level)
        {
            _stop.ThrowIfCancellationRequested();
            int* ids = room.Ids + start;
            ulong* keys = room.Keys + start;
            ulong differing;
            while (true)
            {
                differing = 0;
                for (int i = 0; i < count; i++) differing |= (keys[i] = _key(ids[i], level)) ^ keys[0];
                if (differing != 0) break;
                level = _next(ids[0], level);   // (names that all begin alike)
                if (level < 0) return;
            }
            Order(keys, ids, room.SpareKeys + start, room.SpareIds + start, count, differing);
            for (int i = 0; i < count;)
            {
                int alike = i + 1;
                while (alike < count && keys[alike] == keys[i]) alike++;
                int next = alike - i < 2 ? -1 : _next(ids[i], level);
                if (next >= 0) Within(room, start + i, alike - i, next);
                i = alike;
            }
        }

        /// <summary>Hands the entries out by the highest bits their numbers differ in, then those with the same bits by the next.</summary>
        static void Order(ulong* keys, int* ids, ulong* spareKeys, int* spareIds, int count, ulong differing)
        {
            if (count <= Few)
            {
                for (int i = 1; i < count; i++)
                {
                    ulong key = keys[i];
                    int id = ids[i], at = i;
                    for (; at > 0 && keys[at - 1] > key; at--) (keys[at], ids[at]) = (keys[at - 1], ids[at - 1]);
                    (keys[at], ids[at]) = (key, id);
                }
                return;
            }
            int bits = count < 512 ? 5 : 8, shift = Math.Max(0, Highest(differing) + 1 - bits), places = 1 << bits;
            uint low = (uint)places - 1;
            int* place = stackalloc int[places + 1];
            for (int i = 0; i <= places; i++) place[i] = 0;
            for (int i = 0; i < count; i++) place[((uint)(keys[i] >> shift) & low) + 1]++;
            for (int i = 1; i <= places; i++) place[i] += place[i - 1];
            for (int i = 0; i < count; i++)
            {
                int at = place[(uint)(keys[i] >> shift) & low]++;
                (spareKeys[at], spareIds[at]) = (keys[i], ids[i]);
            }
            Buffer.MemoryCopy(spareKeys, keys, (long)count * sizeof(ulong), (long)count * sizeof(ulong));
            Buffer.MemoryCopy(spareIds, ids, (long)count * sizeof(int), (long)count * sizeof(int));
            for (int p = 0, start = 0; p < places; start = place[p++])
            {
                int alike = place[p] - start;
                if (alike < 2) continue;
                ulong still = 0;
                for (int i = start + 1; i < start + alike; i++) still |= keys[i] ^ keys[start];
                if (still != 0) Order(keys + start, ids + start, spareKeys + start, spareIds + start, alike, still);
            }
        }

        static int Highest(ulong bits)
        {
            int at = 0;
            for (int half = 32; half > 0; half >>= 1)
                if (bits >> half != 0) { bits >>= half; at += half; }
            return at;
        }

        /// <summary>What one thread sorts in.</summary>
        sealed class Room : IDisposable
        {
            NativeScratch<ulong> _room;
            internal ulong* Keys => _room.Ptr;
            internal readonly ulong* SpareKeys;
            internal readonly int* Ids, SpareIds;

            internal Room(int count)
            {
                _room = new NativeScratch<ulong>(checked(3 * count));
                SpareKeys = Keys + count;
                Ids = (int*)(SpareKeys + count);
                SpareIds = Ids + count;
            }

            public void Dispose() => _room.Dispose();
        }
    }
}
