using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    // What a folder holds of some chosen files and folders: a map draws most folders as one box, colored by this, and during a
    // search every chart draws folders as large as this.
    public sealed unsafe partial class FileTree
    {
        /// <summary>For every folder the bytes and the files of what is chosen in it, the largest file chosen in it (or -1) and when the newest was changed.</summary>
        internal sealed class LitFolders
        {
            readonly FileTree _tree;
            readonly BitArray _lit;
            readonly SizeMetric _metric;
            readonly int _version;
            long[] _bytes, _newest;
            int[] _largest, _files;
            // Where most folders have something in them, each has a place in these four.  Else only those that do: which ones is
            // a bit for each, and how many did in the words before.  A list of a few files is kept for each page and chart.
            ulong[] _some;
            int[] _before;

            internal LitFolders(FileTree tree, BitArray lit, CancellationToken stop = default)
            {
                stop.ThrowIfCancellationRequested();
                (_tree, _lit, _metric, _version) = (tree, lit, tree.Metric, tree.Version);
                if (lit.Length == 0) return;   // (nothing is)
                var room = Room.Take(tree);
                (_bytes, _largest, _files, _newest) = (room.Bytes, room.Largest, room.Files, room.Newest);
                var words = new int[(lit.Length + 31) >> 5];
                lit.CopyTo(words, 0);
                AddFiles(words, stop);
                stop.ThrowIfCancellationRequested();
                var some = new ulong[(tree.DirCount + 63) >> 6];
                AddFolders(words, some, stop);
                if (tree.DirCount > Few && Pack(some)) room.GiveBack();   // (one that is given up on the way leaves it to the collector)
            }

            /// <summary>Room to add up all folders in.  What is kept of them is most often far less, so the next one takes the same again,
            /// unless the memory was needed meanwhile.</summary>
            sealed class Room
            {
                static WeakReference _last;
                internal readonly long[] Bytes, Newest;
                internal readonly int[] Largest, Files;

                Room(int folders) => (Bytes, Largest, Files, Newest) = (new long[folders], new int[folders], new int[folders], new long[folders]);

                internal static Room Take(FileTree tree)
                {
                    int folders = tree.DirCount;
                    if (folders <= Few || Interlocked.Exchange(ref _last, null)?.Target is not Room room || room.Bytes.Length != folders) return new Room(folders);
                    _ = tree.DirectoryOrder;   // (counts those that are still in the scan: each of these writes its own place first)
                    if (tree._dirOrderCount == folders) return room;
                    Array.Clear(room.Bytes, 0, folders);
                    Array.Clear(room.Largest, 0, folders);
                    Array.Clear(room.Files, 0, folders);
                    Array.Clear(room.Newest, 0, folders);
                    return room;
                }

                internal void GiveBack() => Interlocked.Exchange(ref _last, new WeakReference(this));
            }

            const int Few = 1024;

            /// <summary>Keeps only the folders with something in them, where those are the smaller part.</summary>
            bool Pack(ulong[] some)
            {
                var before = new int[some.Length];
                int count = 0;
                for (int w = 0; w < some.Length; w++)
                {
                    before[w] = count;
                    count += DirIndex.PopCount64(some[w]);
                }
                if (count > _bytes.Length / 2) return false;
                var (bytes, largest, files, newest) = (new long[count], new int[count], new int[count], new long[count]);
                int at = 0;
                for (int w = 0; w < some.Length; w++)
                    for (ulong bits = some[w]; bits != 0; bits &= bits - 1)
                    {
                        int slot = (w << 6) + DirIndex.PopCount64((bits & (0 - bits)) - 1);
                        (bytes[at], largest[at], files[at], newest[at]) = (_bytes[slot], _largest[slot], _files[slot], _newest[slot]);
                        at++;
                    }
                (_bytes, _largest, _files, _newest, _some, _before) = (bytes, largest, files, newest, some, before);
                return true;
            }

            /// <summary>Where a folder stands in the four; -1 where nothing is in it.</summary>
            int PlaceOf(int folder)
            {
                if (_bytes == null) return -1;
                int slot = _tree._dirIndex.SlotOf(folder);
                if (slot < 0 || _some == null) return slot;
                ulong word = _some[slot >> 6], bit = 1UL << (slot & 63);
                return (word & bit) == 0 ? -1 : _before[slot >> 6] + DirIndex.PopCount64(word & (bit - 1));
            }

            /// <summary>True while neither the scan nor the choice changed since.</summary>
            internal bool Holds(FileTree tree, BitArray lit) => tree == _tree && lit == _lit && tree.Metric == _metric && tree.Version == _version;

            internal long Bytes(int folder) => PlaceOf(folder) is int at && at >= 0 ? _bytes[at] : 0;
            internal int Files(int folder) => PlaceOf(folder) is int at && at >= 0 ? _files[at] : 0;
            internal long Newest(int folder) => PlaceOf(folder) is int at && at >= 0 ? _newest[at] : 0;
            internal int Largest(int folder) => PlaceOf(folder) is int at && at >= 0 ? _largest[at] : -1;

            static bool Has(int[] words, int node) => (uint)(node >> 5) < (uint)words.Length && (words[node >> 5] >> (node & 31) & 1) != 0;

            // The files of each folder, which are nearly all there is to go through: every core takes folders of its own.
            void AddFiles(int[] words, CancellationToken stop)
            {
                var (tree, bytes, largest, files, newest) = (_tree, _bytes, _largest, _files, _newest);
                long now = (DateTime.UtcNow + Format.ClockError).ToFileTimeUtc();
                var directories = tree.DirectoryOrder;
                var sizes = tree.MetricArray;
                void Range(int from, int to)
                {
                    int* order = directories.Ptr, starts = tree._dirChildStart.Ptr, counts = tree._dirChildCount.Ptr, list = tree.ChildList.Ptr;
                    ushort* flags = tree.Flags.Lo;
                    long* modified = tree.Modified.Ptr;
                    for (int k = from; k < to; k++)
                    {
                        int slot = tree._dirIndex.DirSlotOf(order[k]), end = starts[slot] + counts[slot], first = -1, many = 0;
                        long sum = 0, last = 0;
                        for (int j = starts[slot]; j < end; j++)
                        {
                            if ((j & 16383) == 0) stop.ThrowIfCancellationRequested();
                            int node = list[j];
                            if (!Has(words, node) || (flags[node] & (ushort)(NodeFlags.Directory | NodeFlags.Deleted)) != 0) continue;
                            if (first < 0) first = node;   // (the largest comes first)
                            sum += sizes[node];
                            many++;
                            if (modified[node] > last && modified[node] <= now) last = modified[node];   // (as for all of a folder)
                        }
                        bytes[slot] = sum;
                        largest[slot] = first;
                        files[slot] = many;
                        newest[slot] = last;
                    }
                }
                if (tree._dirOrderCount < 4096) Range(0, tree._dirOrderCount);
                else Parallel.ForEach(Partitioner.Create(0, tree._dirOrderCount, 1024), new ParallelOptions { CancellationToken = stop }, range => Range(range.Item1, range.Item2));
            }

            // Then each folder to the one it is in, the innermost first.  A folder that is chosen itself counts whole.
            void AddFolders(int[] words, ulong[] some, CancellationToken stop)
            {
                int* order = _tree._dirOrder.Ptr;
                var index = _tree._dirIndex;
                for (int k = _tree._dirOrderCount - 1; k > 0; k--)
                {
                    if ((k & 65535) == 0) stop.ThrowIfCancellationRequested();
                    int folder = order[k], slot = index.DirSlotOf(folder);
                    bool whole = Has(words, folder);
                    if (whole)
                    {
                        _bytes[slot] = _tree.MetricOf(folder);
                        _largest[slot] = _tree.LargestLeaf(folder);
                        _files[slot] = _tree.Files[folder];
                        _newest[slot] = _tree.Modified[folder];
                    }
                    bool none = _bytes[slot] <= 0 && _files[slot] == 0;
                    if (whole || !none) some[slot >> 6] |= 1UL << (slot & 63);
                    if (none || _tree.Has(folder, NodeFlags.Deleted)) continue;
                    int around = index.SlotOf(_tree.Parent[folder]), largest = _largest[slot];
                    if (around < 0) continue;
                    _bytes[around] += _bytes[slot];
                    _files[around] += _files[slot];
                    _newest[around] = Math.Max(_newest[around], _newest[slot]);
                    if (largest >= 0 && (_largest[around] < 0 || _tree.MetricOf(_largest[around]) < _tree.MetricOf(largest))) _largest[around] = largest;
                }
                if (_tree._dirOrderCount > 0 && index.DirSlotOf(order[0]) is int top) some[top >> 6] |= 1UL << (top & 63);
            }
        }
    }
}
