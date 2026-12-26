using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A list in which many rows can be picked, kept as ranges of places: everything picked in a list of a million entries is
    /// one range, and no row is made for it.  WPF itself only knows the row the keyboard is on (SelectedIndex); the picked
    /// ones are told apart by <see cref="RangeItem.IsPicked"/>.  Click, Ctrl, Shift, dragging and Ctrl+A work as in File Explorer.
    /// </summary>
    public sealed class RangeList : RowList
    {
        List<(int From, int To)> _picked = new List<(int, int)>();   // in order, none touching the next
        readonly HashSet<RangeItem> _live = new HashSet<RangeItem>();
        int _anchor;
        bool _byKey, _byMouse, _dragging;
        bool _marking;         // rows are marked one by one with the keyboard, which goes on without letting them go
        Point? _held;          // where the button went down on what can be dragged out of the list
        int _heldSince;        // ... and when
        int _heldPlace = -1;   // picked, or let go of, when the button is let go: with the press, a drag would lose the others

        /// <summary>The rows picked were dragged by an icon or a name, or by any part of one that was picked before: they are files, to
        /// be given to another window.  Without it, dragging picks rows wherever it begins.</summary>
        internal Action FilesDragged;

        public RangeList() => SelectionMode = SelectionMode.Single;

        /// <summary>Told after other rows are picked.</summary>
        internal event Action PicksChanged;

        internal int PickedCount { get; private set; }

        internal bool IsPicked(int place)
        {
            int lo = 0, hi = _picked.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (_picked[mid].To < place) lo = mid + 1;
                else if (_picked[mid].From > place) hi = mid - 1;
                else return true;
            }
            return false;
        }

        /// <summary>The selection at this instant, for work off the window thread.</summary>
        internal (int From, int To)[] PickedRanges() => _picked.ToArray();

        /// <summary>The places picked, or the ones left out, in list order.</summary>
        internal IEnumerable<int> PickedPlaces(bool others = false)
        {
            foreach (var (from, to) in others ? Gaps() : _picked)
                for (int i = from; i <= to; i++) yield return i;
        }

        /// <summary>The last place picked, or -1. Some lists know the number
        /// of rows before they know every row's file.</summary>
        internal int LastPicked => _picked.Count == 0 ? -1 : _picked[_picked.Count - 1].To;

        /// <summary>The numbers behind the picked rows, in list order. A whole
        /// range of an array can be taken at once, even after sorting or filtering.</summary>
        internal int[] PickedFrom(IList<int> numbers)
        {
            if (LastPicked < 0 || numbers == null || LastPicked >= numbers.Count) return Array.Empty<int>();
            var picked = new int[PickedCount];
            int at = 0;
            foreach (var (from, to) in _picked)
            {
                int count = to - from + 1;
                if (count == 1) picked[at] = numbers[from];
                else if (numbers is int[] array) Array.Copy(array, from, picked, at, count);
                else if (numbers is List<int> list) list.CopyTo(from, picked, at, count);
                else for (int i = 0; i < count; i++) picked[at + i] = numbers[from + i];
                at += count;
            }
            return picked;
        }

        /// <summary>Picks these rows and no others.</summary>
        internal void Pick(int from, int to)
        {
            _marking = false;
            _picked = new List<(int, int)>();
            if (from >= 0 && from <= to) _picked.Add((from, to));
            Tell();
        }

        /// <summary>Picks these rows, given from the first to the last, and no others.</summary>
        internal void Pick(IEnumerable<int> places)
        {
            _marking = false;
            _picked = new List<(int, int)>();
            foreach (int place in places)
                if (_picked.Count > 0 && _picked[_picked.Count - 1].To == place - 1) _picked[_picked.Count - 1] = (_picked[_picked.Count - 1].From, place);
                else _picked.Add((place, place));
            Tell();
        }

        /// <summary>The new list starts with the same rows in the same order.
        /// Keep the ranges themselves, even when every row was picked.</summary>
        internal void KeepPicks(Action relist)
        {
            var picked = _picked;
            relist();
            _picked = picked;
            _marking = false;
            Tell();
        }

        /// <summary>Picks one row, which has the keyboard from then on.</summary>
        internal void PickOne(int place)
        {
            SelectedIndex = place;
            Pick(place, place);
        }

        /// <summary>Marks the row the keyboard is on, or takes its mark off, and goes on to the next.</summary>
        internal void MarkOn()
        {
            int at = SelectedIndex;
            if (at < 0) return;
            Change(at, at, !_marking || !IsPicked(at));   // (the row the keyboard is on is picked already: the first press keeps it)
            _marking = true;
            if (at + 1 < Items.Count) V.GoTo(this, at + 1);
        }

        IEnumerable<(int From, int To)> Gaps()
        {
            int from = 0;
            foreach (var range in _picked)
            {
                if (range.From > from) yield return (from, range.From - 1);
                from = range.To + 1;
            }
            if (from < Items.Count) yield return (from, Items.Count - 1);
        }

        internal void Invert()
        {
            _picked = new List<(int, int)>(Gaps());
            _marking = true;
            Tell();
        }

        /// <summary>Puts a range in, or takes it out, and leaves the rest as it is.</summary>
        void Change(int from, int to, bool picked)
        {
            var next = new List<(int From, int To)>();
            foreach (var range in _picked)
            {
                if (range.To < from - 1 || range.From > to + 1) next.Add(range);
                else if (picked)
                {
                    from = Math.Min(from, range.From);
                    to = Math.Max(to, range.To);
                }
                else
                {
                    if (range.From < from) next.Add((range.From, Math.Min(range.To, from - 1)));
                    if (range.To > to) next.Add((Math.Max(range.From, to + 1), range.To));
                }
            }
            if (picked) next.Insert(next.FindIndex(r => r.From > from) is int at && at >= 0 ? at : next.Count, (from, to));
            _picked = next;
            Tell();
        }

        void Tell()
        {
            int count = 0;
            foreach (var (from, to) in _picked) count += to - from + 1;
            PickedCount = count;
            foreach (var item in _live) item.IsPicked = IsPicked(PlaceOf(item));
            PicksChanged?.Invoke();
        }

        internal int PlaceOf(RangeItem item) => (ItemsSource as IList)?.IndexOf(item.Content) ?? -1;

        void Extend(int to, bool add)
        {
            if (add) Change(Math.Min(_anchor, to), Math.Max(_anchor, to), true);
            else Pick(Math.Min(_anchor, to), Math.Max(_anchor, to));
        }

        internal void Click(RangeItem item, MouseButtonEventArgs e)
        {
            bool right = e.ChangedButton == MouseButton.Right;
            int place = PlaceOf(item);
            (_held, _heldPlace) = (null, -1);
            if (place < 0 || !item.Focus()) return;
            if (right && IsPicked(place)) return;
            var keys = right ? ModifierKeys.None : Keyboard.Modifiers;
            if (!right && FilesDragged != null && (keys & ModifierKeys.Shift) == 0 && (IsPicked(place) || FileDrag.OnItem(item, e)))
            {
                (_held, _heldSince) = (FileDrag.Pointer(this), e.Timestamp);
                _dragging = false;
                Mouse.Capture(this);
                if (IsPicked(place) && e.ClickCount == 1)
                {
                    _heldPlace = place;
                    return;
                }
                Take(place, keys);
                _dragging = false;
                return;
            }
            Take(place, keys);
            _dragging = !right && (keys & ModifierKeys.Control) == 0;
        }

        void Take(int place, ModifierKeys keys)
        {
            bool more = (keys & ModifierKeys.Control) != 0, range = (keys & ModifierKeys.Shift) != 0;
            _marking = false;
            _byMouse = true;
            SelectedIndex = place;
            _byMouse = false;
            if (range) Extend(place, more);
            else
            {
                _anchor = place;
                if (more) Change(place, place, !IsPicked(place));
                else Pick(place, place);
            }
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (e.LeftButton != MouseButtonState.Pressed) (_held, _heldPlace) = (null, -1);
            if (_held is not { } from) return;
            e.Handled = true;
            if (!FileDrag.Begins(e.GetPosition(this) - from, unchecked(e.Timestamp - _heldSince))) return;
            (_held, _heldPlace) = (null, -1);
            FilesDragged();
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            int place = _heldPlace;
            bool held = _held != null;
            (_held, _heldPlace) = (null, -1);
            if (held && IsMouseCaptured) ReleaseMouseCapture();
            if (place >= 0 && place < Items.Count) Take(place, Keyboard.Modifiers);
        }

        internal void DragTo(RangeItem item, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) _dragging = false;
            int place = _dragging ? PlaceOf(item) : -1;
            if (place >= 0) Extend(place, add: false);
        }

        // (before the list itself sees it: WPF's own Ctrl+A is refused by a list of one selected row, and takes the key with it)
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (_marking && e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                Pick(SelectedIndex, SelectedIndex);
                e.Handled = true;
            }
            if (e.Handled || e.Key != Key.A || Keyboard.Modifiers != ModifierKeys.Control || Items.Count == 0) return;
            Pick(0, Items.Count - 1);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Space && ItemsControl.ContainerFromElement(this, (DependencyObject)Keyboard.FocusedElement) is RangeItem item)
            {
                int place = PlaceOf(item);
                if (place < 0) return;
                _anchor = place;
                Change(_anchor, _anchor, !IsPicked(_anchor));
                e.Handled = true;
            }
            else
            {
                _byKey = true;
                base.OnKeyDown(e);
                _byKey = false;
            }
        }

        // the row the keyboard went to, or the one the page chose
        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
            int place = SelectedIndex;
            if (place >= 0 && !_byMouse)
                if (_byKey && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) Extend(place, add: _marking);
                else if (_marking) _anchor = place;
                else
                {
                    _anchor = place;
                    Pick(place, place);
                }
            base.OnSelectionChanged(e);
        }

        protected override void OnItemsSourceChanged(IEnumerable oldValue, IEnumerable newValue)
        {
            _anchor = 0;
            Pick(0, -1);
            base.OnItemsSourceChanged(oldValue, newValue);
        }

        protected override ListViewItem NewRow() => new RangeItem();
        protected override bool IsItemItsOwnContainerOverride(object item) => item is RangeItem;

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            var row = (RangeItem)element;
            _live.Add(row);
            row.IsPicked = IsPicked(PlaceOf(row));
        }

        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        {
            _live.Remove((RangeItem)element);
            base.ClearContainerForItemOverride(element, item);
        }
    }

    /// <summary>A row of a <see cref="RangeList"/>.</summary>
    public sealed class RangeItem : ListViewItem
    {
        public static readonly DependencyProperty IsPickedProperty =
            DependencyProperty.Register(nameof(IsPicked), typeof(bool), typeof(RangeItem), new PropertyMetadata(false));

        public bool IsPicked { get => (bool)GetValue(IsPickedProperty); set => SetValue(IsPickedProperty, value); }

        RangeList List => ItemsControl.ItemsControlFromItemContainer(this) as RangeList;

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.Handled) return;
            e.Handled = true;
            List?.Click(this, e);
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            if (e.Handled) return;
            e.Handled = true;
            List?.Click(this, e);
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            List?.DragTo(this, e);
        }
    }
}
