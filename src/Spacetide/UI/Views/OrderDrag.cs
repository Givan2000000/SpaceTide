using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Views
{
    // A drop chooses the gap on either side of a shortcut or a list row. Each surface accepts only its own drag.
    sealed class OrderDrag
    {
        readonly Orientation _orientation;
        readonly Action<int, int> _move;
        readonly bool _names;
        FrameworkElement _pressed;
        int _pressedIndex;
        int _from = -1;
        Point _down;
        GapMark _mark;
        AdornerLayer _layer;

        /// <summary>With <paramref name="names"/> it moves the names of pages: files over one go on to the window, which opens the page, and
        /// a click with an unsteady hand or a pull out of the row moves nothing.</summary>
        public OrderDrag(FrameworkElement host, Orientation orientation, Action<int, int> move, bool names = false)
        {
            _names = names;
            _orientation = orientation;
            _move = move;
            host.PreviewMouseLeftButtonDown += (s, e) => _pressed = null;
            host.PreviewMouseLeftButtonUp += (s, e) => _pressed = null;
            host.PreviewMouseMove += StartDrag;
        }

        void StartDrag(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) _pressed = null;
            if (_pressed == null) return;
            var distance = e.GetPosition(_pressed) - _down;
            if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (_names)
            {
                double along = Math.Abs(distance.X), across = Math.Abs(distance.Y);
                if (_orientation == Orientation.Vertical) (along, across) = (across, along);
                if (along < 8 || along <= across) return;
            }
            var source = _pressed;
            _pressed = null;
            _from = _pressedIndex;
            e.Handled = true;
            try
            {
                Mouse.Capture(null);
#if TESTS
                if (Cli.Walk.Alone) return;
#endif
                using (AdminDrop.Within(source)) DragDrop.DoDragDrop(source, new DataObject("SpaceTide.Order", ""), DragDropEffects.Move);
            }
            finally { ClearMark(); _from = -1; }
        }

#if TESTS
        internal bool DropForTest(int from, FrameworkElement target, bool after)
        {
            _from = from;
            try
            {
                var data = new DataObject("SpaceTide.Order", "");
                var point = new Point(target.ActualWidth * (after ? .75 : .25), target.ActualHeight / 2);
                var drop = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
                    new object[] { data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Move, target, point }, null);
                drop.RoutedEvent = DragDrop.DropEvent;
                target.RaiseEvent(drop);
                return drop.Handled;
            }
            finally { _from = -1; }
        }
#endif

        public void Attach(FrameworkElement item, int index) => Attach(item, () => index);

        public void Attach(FrameworkElement item, Func<int> index)
        {
            item.AllowDrop = true;
            item.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _pressed = item;
                _pressedIndex = index();
                _down = e.GetPosition(item);
            };
            item.DragOver += (s, e) =>
            {
                if (_names && _from < 0) return;
                e.Handled = true;
                e.Effects = _from >= 0 ? DragDropEffects.Move : DragDropEffects.None;
                if (_from < 0) return;
                bool after = After(item, e);
                if (_mark?.AdornedElement == item && _mark.After == after) return;
                ClearMark();
                _layer = AdornerLayer.GetAdornerLayer(item);
                if (_layer != null)
                {
                    _mark = new GapMark(item, _orientation, after);
                    _layer.Add(_mark);
                }
                if (_orientation == Orientation.Vertical) item.BringIntoView();
            };
            item.DragLeave += (s, e) => { if (_mark?.AdornedElement == item) ClearMark(); };
            item.Drop += (s, e) =>
            {
                if (_names && _from < 0) return;
                e.Handled = true;
                if (_from >= 0) _move(_from, index() + (After(item, e) ? 1 : 0));
            };
        }

        bool After(FrameworkElement item, DragEventArgs e) => _orientation == Orientation.Horizontal
            ? e.GetPosition(item).X >= item.ActualWidth / 2 : e.GetPosition(item).Y >= item.ActualHeight / 2;

        void ClearMark()
        {
            if (_mark != null) _layer.Remove(_mark);
            _mark = null;
        }

        sealed class GapMark : Adorner
        {
            readonly Orientation _orientation;
            public readonly bool After;
            public GapMark(UIElement item, Orientation orientation, bool after) : base(item)
            {
                _orientation = orientation;
                After = after;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext dc)
            {
                var size = AdornedElement.RenderSize;
                var mark = _orientation == Orientation.Horizontal
                    ? new Rect(After ? Math.Max(0, size.Width - 2) : 0, 0, 2, size.Height)
                    : new Rect(0, After ? Math.Max(0, size.Height - 2) : 0, size.Width, 2);
                dc.DrawRectangle(V.Res("Accent"), null, mark);
            }
        }
    }
}
