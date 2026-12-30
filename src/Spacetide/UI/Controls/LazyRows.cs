using System;
using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    internal interface ILazyRows { object Peek(int index); }

    internal static class LazyRows
    {
        /// <summary>For a list where some rows have a reason under them: a short one glides by the pixel, a long one goes row by row.</summary>
        internal static void ScrollBy(ListView list, int rows)
        {
            bool was = VirtualizingPanel.GetScrollUnit(list) == ScrollUnit.Item;
            VirtualizingPanel.SetScrollUnit(list, rows > 1000 ? ScrollUnit.Item : ScrollUnit.Pixel);
            // A panel remembers for good that rows it had by the pixel were not all of one height, and would ask for every row of a
            // long list too, at each layout: that list gets a new one, which begins at the top.
            if (rows > 1000 && !was) list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        }

        /// <summary>How far a list of rows of one height scrolls for one of them: its height, or 1 where the list goes row by row.</summary>
        internal static double RowIn(ScrollViewer scroll, int rows) => scroll == null || rows == 0 ? 0 : scroll.ExtentHeight / rows;
    }

    /// <summary>
    /// The rows of a long list, each made when it comes into view: a list of a million entries costs their count and what has
    /// been looked at.  A row says its own place, so finding one in the list costs nothing either.  Where the rows are not all of
    /// one height the list scrolls by ScrollUnit.Item: by the pixel WPF asks for every row, seen or not, at each layout.
    /// </summary>
    internal sealed class LazyRows<T> : IList, ILazyRows where T : class
    {
        const int Block = 256;   // rows looked at lie together

        readonly T[][] _made;
        Func<int, T> _make;
        readonly Func<T, int> _place;

        /// <param name="make">The row at a place.</param>
        /// <param name="place">The place a row was made for.</param>
        internal LazyRows(int count, Func<int, T> make, Func<T, int> place)
        {
            Count = count;
            _make = make;
            _place = place;
            _made = new T[(count + Block - 1) / Block][];
        }

        public int Count { get; }

        public T this[int index] => (_made[index / Block] ??= new T[Block])[index % Block] ??= _make(index);

        /// <summary>The row at a place if it was looked at, else null.</summary>
        internal T Made(int index) => (uint)index < (uint)Count ? _made[index / Block]?[index % Block] : null;

        /// <summary>A row of the list before this one, at the place it has now.</summary>
        internal void Keep(T row) => (_made[_place(row) / Block] ??= new T[Block])[_place(row) % Block] = row;

        /// <summary>The row at a place, to ask it something: it is not kept.</summary>
        public object Peek(int index) => Made(index) ?? _make(index);

        /// <summary>
        /// The window with this list is closed. WPF remembers a list for a while after it was shown (its ViewManager), and with it
        /// all that rows could still be made from: a scan, or the names of a search.
        /// </summary>
        internal void LetGo()
        {
            _make = _ => null;
            Array.Clear(_made, 0, _made.Length);
        }

        /// <summary>Something for every row looked at so far.</summary>
        internal void Each(Action<T> action)
        {
            foreach (var block in _made)
                if (block != null)
                    foreach (var row in block)
                        if (row != null) action(row);
        }

        public int IndexOf(object value) => Count > 0 && value is T row && ReferenceEquals(Made(_place(row)), row) ? _place(row) : -1;
        public bool Contains(object value) => IndexOf(value) >= 0;

        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }

        public void CopyTo(Array array, int index)
        {
            for (int i = 0; i < Count; i++) array.SetValue(this[i], index + i);
        }

        object IList.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
        public bool IsFixedSize => true;
        public bool IsReadOnly => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public int Add(object value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object value) => throw new NotSupportedException();
        public void Remove(object value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}
