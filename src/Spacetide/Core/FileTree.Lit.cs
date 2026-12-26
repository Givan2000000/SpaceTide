using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    // What a folder holds of some chosen files and folders: a map draws most folders as one box, colored by this.
    public sealed unsafe partial class FileTree
    {
        /// <summary>For every folder the bytes of what is chosen in it, and the largest file chosen in it (or -1).</summary>
        internal sealed class LitFolders
        {
            readonly FileTree _tree;
            readonly BitArray _lit;
            readonly SizeMetric _metric;
            readonly int _version;
            readonly long[] _bytes;
            readonly int[] _largest;

            internal LitFolders(FileTree tree, BitArray lit, CancellationToken stop = default)
            {
                (_tree, _lit, _metric, _version) = (tree, lit, tree.Metric, tree.Version);
                if (lit.Length == 0) return;   // (nothing is)
                _bytes = new long[tree.DirCount];
                _largest = new int[tree.DirCount];
                var words = new int[(lit.Length + 31) >> 5];
                lit.CopyTo(words, 0);
                AddFiles(words, stop);
                AddFolders(words, stop);
            }

            /// <summary>True while neither the scan nor the choice changed since.</summary>
            internal bool Holds(FileTree tree, BitArray lit) => tree == _tree && lit == _lit && tree.Metric == _metric && tree.Version == _version;

            internal long Bytes(int folder) => _bytes != null && _tree._dirIndex.SlotOf(folder) is int slot && slot >= 0 ? _bytes[slot] : 0;
            internal int Largest(int folder) => _bytes != null && _tree._dirIndex.SlotOf(folder) is int slot && slot >= 0 ? _largest[slot] : -1;

            static bool Has(int[] words, int node) => (uint)(node >> 5) < (uint)words.Length && (words[node >> 5] >> (node & 31) & 1) != 0;

            // The files of each folder, which are nearly all there is to go through: every core takes folders of its own.
            void AddFiles(int[] words, CancellationToken stop)
            {
                var (tree, bytes, largest) = (_tree, _bytes, _largest);
                var directories = tree.DirectoryOrder;
                void Range(int from, int to)
                {
                    int* order = directories.Ptr, starts = tree._dirChildStart.Ptr, counts = tree._dirChildCount.Ptr, list = tree.ChildList.Ptr;
                    ushort* flags = tree.Flags.Lo;
                    for (int k = from; k < to; k++)
                    {
                        int slot = tree._dirIndex.DirSlotOf(order[k]), end = starts[slot] + counts[slot], first = -1;
                        long sum = 0;
                        for (int j = starts[slot]; j < end; j++)
                        {
                            int node = list[j];
                            if (!Has(words, node) || (flags[node] & (ushort)(NodeFlags.Directory | NodeFlags.Deleted)) != 0) continue;
                            if (first < 0) first = node;   // (the largest comes first)
                            sum += tree.MetricOf(node);
                        }
                        bytes[slot] = sum;
                        largest[slot] = first;
                    }
                }
                if (tree._dirOrderCount < 4096) Range(0, tree._dirOrderCount);
                else Parallel.ForEach(Partitioner.Create(0, tree._dirOrderCount, 1024), new ParallelOptions { CancellationToken = stop }, range => Range(range.Item1, range.Item2));
            }

            // Then each folder to the one it is in, the innermost first.  A folder that is chosen itself counts whole.
            void AddFolders(int[] words, CancellationToken stop)
            {
                int* order = _tree._dirOrder.Ptr;
                var index = _tree._dirIndex;
                for (int k = _tree._dirOrderCount - 1; k > 0; k--)
                {
                    if ((k & 65535) == 0) stop.ThrowIfCancellationRequested();
                    int folder = order[k], slot = index.DirSlotOf(folder);
                    if (Has(words, folder))
                    {
                        _bytes[slot] = _tree.MetricOf(folder);
                        _largest[slot] = _tree.LargestLeaf(folder);
                    }
                    if (_bytes[slot] <= 0 || _tree.Has(folder, NodeFlags.Deleted)) continue;
                    int around = index.SlotOf(_tree.Parent[folder]), largest = _largest[slot];
                    if (around < 0) continue;
                    _bytes[around] += _bytes[slot];
                    if (largest >= 0 && (_largest[around] < 0 || _tree.MetricOf(_largest[around]) < _tree.MetricOf(largest))) _largest[around] = largest;
                }
            }
        }
    }
}
