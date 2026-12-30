using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The keyboard never ends up nowhere: when what had it is gone (a row that was deleted) or was out of reach for a while (under a
    // progress card, behind a question), it goes back to the page, to the row that is chosen now.
    public partial class MainWindow
    {
        WeakReference<UIElement> _keysAt;    // what had the keyboard last on the page,
        WeakReference<ListBox> _keysList;    // and the list it is in
        bool _keysQueued;

        void WatchKeys()
        {
            void Note(object sender, KeyboardFocusChangedEventArgs e)
            {
                if (e.NewFocus is not UIElement at) return;
                // An inline button can disappear while an unrelated row is selected offscreen.
                // When its own list gets focus, leave the viewport where the user was working.
                bool fromButton = at is ListBox && e.OldFocus is Button &&
                    _keysList?.TryGetTarget(out var previous) == true && previous == at;
                _keysAt = new WeakReference<UIElement>(at);
                DependencyObject up = at;
                while (up != null && up is not ListBox) up = up is Visual ? VisualTreeHelper.GetParent(up) : null;
                _keysList = up is ListBox list ? new WeakReference<ListBox>(list) : null;
                if (!fromButton && at is ListBox { SelectedItem: not null } whole) KeysToRow(whole);   // (its rows were made anew: the next arrow key would start at the top)
            }
            ViewHost.GotKeyboardFocus += Note;
            SheetHost.GotKeyboardFocus += Note;
            IsKeyboardFocusWithinChanged += (s, e) => { if (!IsKeyboardFocusWithin) KeysBack(); };
            GotKeyboardFocus += (s, e) => { if (e.NewFocus == this) KeysBack(); };
            Activated += (s, e) => KeysBack();
        }

        /// <summary>The keyboard in this list goes to the row that is chosen, once that row is there.</summary>
        internal void KeysToRow(ListBox list) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (list.IsKeyboardFocusWithin && list.SelectedItem != null &&
                list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is ListBoxItem { IsKeyboardFocusWithin: false } row &&
                (list is not RangeList || V.InSight(row))) row.Focus();   // (that one finds its row with the next key: it does not jump there by itself)
        }));

        /// <summary>Gives the page the keyboard back, if nothing else has it once what happens now is over.</summary>
        void KeysBack()
        {
            if (_keysQueued || IsClosed) return;
            _keysQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                _keysQueued = false;
                if (IsClosed || !IsActive || BusyOverlay.IsVisible || Keyboard.FocusedElement is { } held && held != this) return;
                UIElement at = null;
                ListBox list = null;
                _keysAt?.TryGetTarget(out at);
                _keysList?.TryGetTarget(out list);
                if (list != null ? !Takes(list) : at == null || !Takes(at))
                {
                    at = null;
                    list = PageList;
                }
                if (list != null) KeysTo(list);
                else if (at != null) at.Focus();
                else if (Keyboard.FocusedElement == null) Focus();   // (so that at least the window's own keys work)
            }));
        }

        /// <summary>To the row chosen now, not to the one that had the keyboard before: that one may show another item, or be gone.</summary>
        static void KeysTo(ListBox list)
        {
            if (list.SelectedItem != null && list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is ListBoxItem { IsVisible: true } row) row.Focus();
            else list.Focus();
        }

        /// <summary>For pages that are gone while the window is closed.  A window remembers what had the keyboard as it lost it, to give it back:
        /// a row, which kept its page and the whole scan.  The page that comes instead gets it by KeysBack.</summary>
        void ForgetKeys()
        {
            FocusManager.SetFocusedElement(this, null);
            if (PresentationSource.FromVisual(this) is not HwndSource source) return;
            // (the other place that remembers it has no way in from outside)
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic;
            object keyboard = typeof(HwndSource).GetField("_keyboard", Own)?.GetValue(source);
            object input = keyboard?.GetType().GetProperty("Value", Own)?.GetValue(keyboard);
            input?.GetType().GetField("_restoreFocus", Own)?.SetValue(input, null);
        }

        bool Takes(UIElement at) => at.IsVisible && at.IsEnabled && at.IsDescendantOf(HostInUse);
    }
}
