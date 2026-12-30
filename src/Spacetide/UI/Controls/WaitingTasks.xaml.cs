using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The tasks that wait for their turn, in the order they will start: one low row each, made only while it is in
    /// view, so that fifty are as easy to look after as two.  Drag one to another place, or pick several and put them first
    /// or take them off.</summary>
    internal sealed partial class WaitingTasks : UserControl
    {
        const double RowHeight = 28 + 2, HeadHeight = 44 + 2;   // (with the room around each row, and the list's edge)

        /// <summary>How high it is with this many tasks in view, and how many whole ones there is room for.</summary>
        internal static double HeightFor(int rows) => HeadHeight + RowHeight * rows;
        internal static int RowsIn(double height) => Math.Max(0, (int)Math.Floor((height - HeadHeight + 0.5) / RowHeight));

        /// <summary>The queue is dragged higher or lower by so many tasks.</summary>
        internal event Action<int> Resizing;
        internal event Action<bool> Resized;   // (true: as high as it is by itself again)

        readonly ObservableCollection<MainWindow.WorkSlot> _waiting = new ObservableCollection<MainWindow.WorkSlot>();

        /// <summary>The waiting tasks in another order.</summary>
        internal event Action<IEnumerable<MainWindow.WorkSlot>> Ordered;

        public WaitingTasks()
        {
            InitializeComponent();
            Rows.ItemsSource = _waiting;
            Rows.Moved += (task, gap) => Put(new[] { (MainWindow.WorkSlot)task }, gap);
            // (the handle moves along with what it makes higher, a whole task at a time)
            Handle.DragDelta += (s, e) =>
            {
                int more = (int)Math.Round(-e.VerticalChange / RowHeight);
                if (more != 0) Resizing?.Invoke(more);
            };
            Handle.DragCompleted += (s, e) => Resized?.Invoke(false);
            Handle.MouseDoubleClick += (s, e) => Resized?.Invoke(true);
        }

        /// <summary>Shows these, changing only the rows that changed: what is picked stays picked.</summary>
        /// <param name="inTurn">What is said of tasks that only wait for their turn.</param>
        internal void Show(IList<MainWindow.WorkSlot> waiting, string inTurn)
        {
            for (int i = 0; i < waiting.Count; i++)
            {
                if (i < _waiting.Count && _waiting[i] == waiting[i]) continue;
                int at = _waiting.IndexOf(waiting[i]);
                if (at < 0) _waiting.Insert(i, waiting[i]);
                else _waiting.Move(at, i);
            }
            while (_waiting.Count > waiting.Count) _waiting.RemoveAt(_waiting.Count - 1);
            Visibility = waiting.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Total.Text = string.Format(Words.Get("{0} queued"), waiting.Count.ToString("N0"));
            // why they wait is mostly the same for all: said once, here; else each says it in its row
            string why = waiting.Count == 0 ? null : waiting[0].Reason;
            bool same = waiting.All(slot => slot.Reason == why);
            Why.Text = waiting.Count == 0 || !same ? "" : why ?? inTurn;
            foreach (var slot in waiting) slot.SayReason(own: !same);
            RemoveAll.Visibility = waiting.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            ShowChosen();
        }

        MainWindow.WorkSlot[] Picked() => Rows.SelectedItems.Cast<MainWindow.WorkSlot>().OrderBy(_waiting.IndexOf).ToArray();

        void ShowChosen()
        {
            int picked = Rows.SelectedItems.Count;
            Chosen.Visibility = picked > 0 && _waiting.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            NextButton.IsEnabled = picked > 0 && !Picked().SequenceEqual(_waiting.Take(picked));
        }

        /// <summary>Puts tasks, in their own order, into the gap before the task at that place.</summary>
        void Put(MainWindow.WorkSlot[] tasks, int gap)
        {
            tasks = tasks.Where(_waiting.Contains).ToArray();   // (one may have started since it was picked)
            if (tasks.Length == 0) return;
            var others = _waiting.Except(tasks).ToList();
            others.InsertRange(_waiting.Take(gap).Except(tasks).Count(), tasks);
            if (others.SequenceEqual(_waiting)) return;
            Ordered?.Invoke(others);
            Rows.ScrollIntoView(tasks[0]);
        }

        void Next() => Put(Picked(), 0);

        void Remove()
        {
            var picked = Picked();
            if (picked.Length == 0) return;
            int at = _waiting.IndexOf(picked[0]);
            foreach (var task in picked) task.Remove();
            if (_waiting.Count == 0) return;
            Rows.SelectedIndex = Math.Min(at, _waiting.Count - 1);   // the keyboard carries on where it was
            Rows.UpdateLayout();
            (Rows.ItemContainerGenerator.ContainerFromIndex(Rows.SelectedIndex) as UIElement)?.Focus();
        }

        static MainWindow.WorkSlot TaskOf(object sender) => (MainWindow.WorkSlot)((FrameworkElement)sender).DataContext;

        void Rows_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowChosen();
        void Next_Click(object sender, RoutedEventArgs e) => Next();
        void Remove_Click(object sender, RoutedEventArgs e) => Remove();
        void RemoveOne_Click(object sender, RoutedEventArgs e) => TaskOf(sender).Remove();
        void Start_Click(object sender, RoutedEventArgs e) => TaskOf(sender).Start();

        void RemoveAll_Click(object sender, RoutedEventArgs e)
        {
            var all = _waiting.ToArray();
            if (Dialogs.Confirm(Window.GetWindow(this), string.Format(Words.Get("Remove {0} queued tasks?"), all.Length.ToString("N0")),
                    Words.Get("None of them has started. Running tasks continue."), Words.Get("Remove all")))
                foreach (var task in all) task.Remove();
        }

        void Rows_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemsControl.ContainerFromElement(Rows, (DependencyObject)e.OriginalSource) is ListBoxItem row) ((MainWindow.WorkSlot)row.DataContext).Open();
        }

        void Rows_KeyDown(object sender, KeyEventArgs e)
        {
            var picked = Picked();
            if (picked.Length == 0) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool alt = Keyboard.Modifiers == ModifierKeys.Alt;
            if (key == Key.Delete) Remove();
            else if (key == Key.Enter) picked[0].Open();
            else if (alt && key == Key.Up) Put(picked, Math.Max(0, _waiting.IndexOf(picked[0]) - 1));
            else if (alt && key == Key.Down) Put(picked, Math.Min(_waiting.Count, _waiting.IndexOf(picked[picked.Length - 1]) + 2));
            else return;
            e.Handled = true;
        }

        void Rows_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            var picked = Picked();
            if (picked.Length == 0) return;
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Add(Words.Get("Start now"), () => { foreach (var task in picked) task.Start(); }, "IcTaskPlay", enabled: picked.Any(task => task.Startable));
            items.Add(Words.Get("Do next"), Next, "IcArrowUp", enabled: NextButton.IsEnabled);
            items.Add(Words.Get("Move up"), () => Put(picked, Math.Max(0, _waiting.IndexOf(picked[0]) - 1)), "IcArrowUp", keys: "Alt+Up", enabled: NextButton.IsEnabled);
            items.Add(Words.Get("Move down"), () => Put(picked, _waiting.IndexOf(picked[picked.Length - 1]) + 2), "IcArrowDown", keys: "Alt+Down",
                enabled: !picked.SequenceEqual(_waiting.Skip(_waiting.Count - picked.Length)));
            items.Line();
            items.Add(Words.Get("Remove from queue"), Remove, "IcTaskRemove", keys: "Del");
            menu.PlacementTarget = Rows;
            menu.IsOpen = true;
        }
    }

    /// <summary>A list whose rows can be dragged to another place.</summary>
    internal sealed class OrderedList : ListBox
    {
        readonly OrderDrag _drag;
        object _held;   // the item pressed: the list may change while it is dragged

        /// <summary>An item was dropped into the gap before another.</summary>
        internal event Action<object, int> Moved;

        public OrderedList()
        {
            SetResourceReference(StyleProperty, typeof(ListBox));
            _drag = new OrderDrag(this, Orientation.Vertical, (from, gap) => Moved?.Invoke(_held, gap));
        }

        protected override DependencyObject GetContainerForItemOverride()
        {
            var row = new ListBoxItem();
            row.PreviewMouseLeftButtonDown += (s, e) => _held = row.DataContext;
            _drag.Attach(row, () => ItemContainerGenerator.IndexFromContainer(row));
            return row;
        }
    }
}
