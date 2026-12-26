using System;
using System.Collections;
using System.Collections.Generic;

namespace Spacetide.Core
{
    /// <summary>
    /// Entries of a scan in an order, however many: written once, then only read.  Kept the way the scan itself is
    /// (<see cref="NativeArena"/>) and not in managed memory, where a list of 17 million files is 66 MB that stay in use until
    /// the next full garbage collection, and as much again for every order it is put in.
    /// </summary>
    internal sealed unsafe class NodeList : IList<int>, IDisposable
    {
        readonly NativeArray<int> _nodes;

        internal NodeList(int count) => _nodes = NativeArray<int>.Allocate(count);

        /// <summary>To write into while the list is made.</summary>
        internal int* Ptr => _nodes.Ptr;

        public int Count => _nodes.Length;
        public bool IsReadOnly => true;

        public int this[int place]
        {
            get => (uint)place < (uint)_nodes.Length ? _nodes[place] : throw new ArgumentOutOfRangeException(nameof(place));
            set => throw new NotSupportedException();
        }

        public void CopyTo(int[] array, int index) => _nodes.CopyTo(0, array, index, _nodes.Length);

        public int IndexOf(int node)
        {
            for (int i = 0; i < _nodes.Length; i++)
                if (_nodes[i] == node) return i;
            return -1;
        }

        public bool Contains(int node) => IndexOf(node) >= 0;

        public IEnumerator<int> GetEnumerator()
        {
            for (int i = 0; i < _nodes.Length; i++) yield return _nodes[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>Given back at once; without it when nothing refers to the list any more.</summary>
        public void Dispose() => _nodes.Owner?.Dispose();

        public void Add(int node) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int place, int node) => throw new NotSupportedException();
        public bool Remove(int node) => throw new NotSupportedException();
        public void RemoveAt(int place) => throw new NotSupportedException();
    }
}
