using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Input;

namespace Spacetide.UI
{
    public static class ButtonMenu
    {
        /// <summary>The clear room between a control and the list or menu it opens: flush against its button a menu looked stuck
        /// to it.  (A submenu does touch its menu, MenuPopup.Aside.)</summary>
        internal const double Gap = 6;

        /// <summary>On a button while the menu, list or card it opened is open: it stays lit, and the press that closes it turns it off.</summary>
        public static readonly DependencyProperty IsOpenProperty =
            DependencyProperty.RegisterAttached("IsOpen", typeof(bool), typeof(ButtonMenu), new FrameworkPropertyMetadata(false));
        public static bool GetIsOpen(DependencyObject button) => (bool)button.GetValue(IsOpenProperty);
        public static void SetIsOpen(DependencyObject button, bool open) => button.SetValue(IsOpenProperty, open);

        // A dropdown uses WPF's menu navigation and placement. Its button owns the opening gesture.
        internal static void Open(ContextMenu menu)
        {
            if (menu.PlacementTarget is FrameworkElement owner && owner.ContextMenu == menu)
                ContextMenuService.SetIsEnabled(owner, false);
            Controls.MenuPopup.FromButton(menu);
            menu.PreviewMouseDown += IgnoreRightClick;
            menu.PreviewMouseUp += IgnoreRightClick;
            menu.IsOpen = true;
        }

        // A press beside an open menu or card closes it, and WPF then hands the same press to what is under the pointer:
        // on its own button that ends in a click, when the finger lifts, which would open it again. That button is kept
        // in mind until then.
        static UIElement _closed;

        /// <summary>Whether this click of <paramref name="button"/> comes from the press that has just closed its menu or card.</summary>
        internal static bool JustClosed(UIElement button) => _closed == button;

        /// <summary>An open menu or card of <paramref name="button"/> is closed by a press beside it.</summary>
        internal static void ClosedBy(MouseButtonEventArgs press, UIElement button)
        {
            if (press.ChangedButton != MouseButton.Left || !new Rect(button.RenderSize).Contains(press.GetPosition(button))) return;
            if (_closed == null) InputManager.Current.PostProcessInput += Forget;
            _closed = button;
            SetIsOpen(button, false);
            button.PreviewMouseLeftButtonDown -= Spent;
            button.PreviewMouseLeftButtonDown += Spent;
        }

        // (the button does not go down for the press that has already closed its menu)
        static void Spent(object sender, MouseButtonEventArgs e)
        {
            ((UIElement)sender).PreviewMouseLeftButtonDown -= Spent;
            e.Handled = JustClosed((UIElement)sender);
        }

        static void Forget(object sender, ProcessInputEventArgs e)
        {
            var done = e.StagingItem.Input.RoutedEvent;   // (after the click, which the release raises)
            if (done != Mouse.MouseUpEvent && done != Keyboard.PreviewKeyDownEvent) return;
            InputManager.Current.PostProcessInput -= Forget;
            _closed = null;
        }

        internal static void Toggle(ButtonBase button, Func<ContextMenu> build)
        {
            if (button.ContextMenu?.IsOpen == true)
            {
                button.ContextMenu.IsOpen = false;
                return;
            }
            if (JustClosed(button)) return;
            var menu = build();
            button.ContextMenu = menu;
            menu.PlacementTarget = button;
            // The popup can finish its close animation after the input reaches the button. Observe the
            // outside press while the menu owns mouse capture, including presses handled by MenuBase.
            menu.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent, new MouseButtonEventHandler((s, e) => ClosedBy(e, button)), true);
            menu.Closed += (s, e) => { if (button.ContextMenu == menu) SetIsOpen(button, false); };
            Open(menu);
            SetIsOpen(button, menu.IsOpen);
        }

        static readonly DependencyProperty MenuProperty = DependencyProperty.RegisterAttached("Menu", typeof(Func<ContextMenu>), typeof(ButtonMenu));

        /// <summary>The menu under a button: a click opens and closes it, and where a line has no room for the button, its entries stand
        /// in the list's Options (ListTop).</summary>
        /// <param name="instead">What a click does in place of that, where it says so.</param>
        internal static void Under(Button button, Func<ContextMenu> build, Func<bool> instead = null)
        {
            button.SetValue(MenuProperty, build);
            button.Click += (s, e) => { if (instead?.Invoke() != true) Toggle(button, build); };
        }

        internal static Func<ContextMenu> MenuOf(DependencyObject button) => (Func<ContextMenu>)button.GetValue(MenuProperty);

        /// <summary>Home and End go to the first and the last row of the menu the keyboard is in.  (The part that scrolls a long menu
        /// takes both keys for itself.)</summary>
        internal static void ToItsEnds(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Home && e.Key != Key.End) return;
            var menu = e.OriginalSource is MenuItem at ? ItemsControl.ItemsControlFromItemContainer(at) : (ItemsControl)sender;
            var rows = (menu ?? (ItemsControl)sender).Items.OfType<MenuItem>().Where(row => row.IsVisible && row.IsEnabled && row.Focusable);
            (e.Key == Key.Home ? rows.FirstOrDefault() : rows.LastOrDefault())?.Focus();
            e.Handled = true;
        }

        static void IgnoreRightClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Right) e.Handled = true;
        }
    }
}
