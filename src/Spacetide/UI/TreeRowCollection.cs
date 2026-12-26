using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using Spacetide.Core;
using System.ComponentModel;

namespace Spacetide.UI
{
    // Expansion stores node IDs and depths. The list asks for rows as they scroll into view.
    internal sealed class TreeRowCollection : IList, IReadOnlyList<TreeRow>, INotifyCollectionChanged, INotifyPropertyChanged
    {
        // An unrealized slot stores depth and the initial fold bit. Once realized it indexes
        // the much smaller row cache, where the current depth and fold state live.
        internal readonly struct Entry
        {
            public readonly int Node, State;
            internal Entry(int node, int depth, bool expanded = false)
            {
                Node = node;
                State = (depth << 1) | (expanded ? 1 : 0);
            }
            internal Entry(TreeRow row, int slot) { Node = row.Node; State = ~slot; }
        }

        Entry[] _entries = Array.Empty<Entry>();
        readonly List<TreeRow> _rows = new List<TreeRow>();
        readonly Stack<int> _free = new Stack<int>();
        readonly Func<int, int, TreeRow> _make;
        internal TreeRowCollection(Func<int, int, TreeRow> make) { _make = make; }
        public int Count { get; private set; }
        internal ArraySegment<Entry> Entries => new ArraySegment<Entry>(_entries, 0, Count);
        internal int NodeAt(int index) => _entries[index].Node;
        internal IEnumerable<TreeRow> Realized
        {
            get
            {
                for (int i = 0; i < _rows.Count; i++)
                    if (_rows[i] != null) yield return _rows[i];
            }
        }
        internal int CreatedCount => _rows.Count - _free.Count;
        internal bool IsExpanded(Entry e) => e.State < 0 ? _rows[~e.State].IsExpanded : (e.State & 1) != 0;
        internal int DepthAt(int index)
        {
            int state = _entries[index].State;
            return state < 0 ? _rows[~state].Depth : state >> 1;
        }

        Entry Cache(TreeRow row)
        {
            int slot = _free.Count > 0 ? _free.Pop() : _rows.Count;
            if (slot == _rows.Count) _rows.Add(row);
            else _rows[slot] = row;
            return new Entry(row, slot);
        }

        TreeRow Cached(int index)
        {
            int state = _entries[index].State;
            return state < 0 ? _rows[~state] : null;
        }

        public TreeRow this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                var entry = _entries[index];
                TreeRow row;
                if (entry.State < 0) row = _rows[~entry.State];
                else
                {
                    row = _make(entry.Node, entry.State >> 1);
                    if ((entry.State & 1) != 0) row.IsExpanded = true;
                    _entries[index] = Cache(row);
                }
                row.Position = index;
                return row;
            }
        }

        internal int IndexOfNode(int node, int start = 0)
        {
            for (int i = start; i < Count; i++) if (_entries[i].Node == node) return i;
            return -1;
        }

        public int IndexOf(TreeRow row)
        {
            if (row == null) return -1;
            int pos = row.Position;
            if ((uint)pos < (uint)Count && Cached(pos) == row) return pos;
            pos = IndexOfNode(row.Node);
            if (pos < 0 || Cached(pos) != row) return -1;
            row.Position = pos;
            return pos;
        }

        public void Add(TreeRow row)
        {
            row.Position = Count;
            if (Count == _entries.Length) Array.Resize(ref _entries, Math.Max(4, Count * 2));
            _entries[Count++] = Cache(row);
            Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, row, row.Position));
        }

        internal unsafe void InsertChildren(int at, int[] children, int start, int count, int depth)
        {
            if (start < 0 || count < 0 || start > children.Length - count) throw new ArgumentOutOfRangeException();
            fixed (int* ids = children) InsertChildren(at, ids + start, count, depth);
        }

        internal unsafe void InsertChildren(int at, NativeArray<int> children, int start, int count, int depth)
        {
            if (start < 0 || count < 0 || start > children.Length - count) throw new ArgumentOutOfRangeException();
            InsertChildren(at, children.Ptr + start, count, depth);
            GC.KeepAlive(children);
        }

        unsafe void InsertChildren(int at, int* children, int count, int depth)
        {
            if ((uint)at > (uint)Count) throw new ArgumentOutOfRangeException(nameof(at));
            int size = checked(Count + count);
            // Leave the gap in the new array as we grow. Never allocate a second
            // folder-sized array or copy the tail twice for a middle insertion.
            if (size > _entries.Length)
            {
                var grown = new Entry[Math.Max(size, Math.Max(4, _entries.Length * 2))];
                Array.Copy(_entries, grown, at);
                if (at < Count) Array.Copy(_entries, at, grown, at + count, Count - at);
                _entries = grown;
            }
            else if (at < Count) Array.Copy(_entries, at, _entries, at + count, Count - at);
            var entries = _entries;
            for (int i = 0; i < count; i++) entries[at + i] = new Entry(children[i], depth);
            Count = size;
            if (count == 1) Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, this[at], at));
            else Reset();
        }

        internal void RemoveChildren(int at, int parentDepth, int directChildren)
        {
            // An open folder spans at least its immediate children, even with nested folders open.
            int end = at + directChildren;
            while (end < Count && DepthAt(end) > parentDepth) end++;
            int count = end - at;
            if (count == 0) return;
            var change = count == 1 ? new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, this[at], at) :
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);
            for (int i = at; i < end; i++)
            {
                int slot = ~_entries[i].State;
                if (slot < 0) continue;
                _rows[slot] = null;
                _free.Push(slot);
            }
            if (end < Count) Array.Copy(_entries, end, _entries, at, Count - end);
            Count -= count;
            Changed(change);
        }

        public void Clear() => Replace(_entries.Length > 16384 ? Array.Empty<Entry>() : _entries, 0);
        internal void Replace(Entry[] entries, int count)
        {
            _entries = entries;
            Count = count;
            _rows.Clear();
            _free.Clear();
            if (_rows.Capacity > 16384) _rows.TrimExcess();
            _free.TrimExcess();
            Reset();
        }
        void Reset() => Changed(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        void Changed(NotifyCollectionChangedEventArgs args)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            CollectionChanged?.Invoke(this, args);
        }
        public event NotifyCollectionChangedEventHandler CollectionChanged;
        public event PropertyChangedEventHandler PropertyChanged;
        public IEnumerator<TreeRow> GetEnumerator() { for (int i = 0; i < Count; i++) yield return this[i]; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        bool IList.IsReadOnly => true;
        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        object IList.this[int i] { get => this[i]; set => throw new NotSupportedException(); }
        int IList.IndexOf(object row) => IndexOf(row as TreeRow);
        bool IList.Contains(object row) => IndexOf(row as TreeRow) >= 0;
        void ICollection.CopyTo(Array dest, int at) { foreach (var row in this) dest.SetValue(row, at++); }
        int IList.Add(object row) => throw new NotSupportedException();
        void IList.Insert(int at, object row) => throw new NotSupportedException();
        void IList.Remove(object row) => throw new NotSupportedException();
        void IList.Clear() => throw new NotSupportedException();
        void IList.RemoveAt(int at) => throw new NotSupportedException();
    }
}
