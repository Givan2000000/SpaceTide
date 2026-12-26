using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Spacetide.Core.Rename
{
    /// <summary>What few files of a list have, by the file's index: the array is made with the first of them, so a list of millions
    /// without any holds no room for it.</summary>
    public sealed class RareArray<T> : IEnumerable<T> where T : class
    {
        readonly int _count;
        T[] _all;
        readonly object _gate = new object();

        internal RareArray(int count) { _count = count; }

        public T this[int i]
        {
            get => Volatile.Read(ref _all)?[i];
            internal set
            {
                var all = Volatile.Read(ref _all);
                if (all == null)
                {
                    if (value == null) return;
                    all = Allocate();
                }
                all[i] = value;
            }
        }

        // Several workers can reach the first note or copied block together.
        // Allocate a column of millions of references only once.
        T[] Allocate()
        {
            lock (_gate)
            {
                var all = _all;
                if (all == null) Volatile.Write(ref _all, all = new T[_count]);
                return all;
            }
        }

        internal void CopyTo(RareArray<T> to, int start, int at, int length)
        {
            var all = Volatile.Read(ref _all);
            if (all != null) Array.Copy(all, start, Volatile.Read(ref to._all) ?? to.Allocate(), at, length);
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < _count; i++) yield return this[i];
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        internal RareArray<T> Copy() => new RareArray<T>(_count) { _all = (T[])Volatile.Read(ref _all)?.Clone() };
    }
}
