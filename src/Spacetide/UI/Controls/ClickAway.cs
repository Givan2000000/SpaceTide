using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>A click beside a text box or a divider lets go of it, in every window.  Windows leaves the keyboard, and with it
    /// the outline, where it is when what was clicked does not take it: a chart, or the empty part of a page.</summary>
    static class ClickAway
    {
        internal static void Prepare()
        {
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((sender, e) =>
                LetGo((Window)sender, V.Seen(e.OriginalSource))), true);
            // (a divider that is dragged never takes the keyboard: it stays with the list)
            EventManager.RegisterClassHandler(typeof(GridSplitter), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((sender, e) =>
            {
                var divider = (GridSplitter)sender;
                divider.Focusable = false;
                divider.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => divider.ClearValue(UIElement.FocusableProperty)));
            }));
        }

        static void LetGo(Window window, Visual clicked)
        {
            if (Keyboard.FocusedElement is not UIElement held || held is not (TextBoxBase or GridSplitter) || held.IsMouseOver || clicked == null) return;
            // words are still typed after a look further down the list, and after a button that leaves the keyboard on purpose
            if (held is TextBoxBase && (V.Above<ScrollBar>(clicked) ?? (object)V.Above<ButtonBase>(clicked)) != null) return;
            if (PresentationSource.FromDependencyObject(clicked) != PresentationSource.FromVisual(window)) return;   // (a menu of the box)
            window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (held.IsKeyboardFocused) window.Focus();
            }));
        }
    }
}
