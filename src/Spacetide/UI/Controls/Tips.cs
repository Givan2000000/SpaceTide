using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Spacetide.UI.Controls
{
    /// <summary>A tip opens for what the pointer rests on, and for what the keyboard was moved to.  Windows also opens one for a
    /// button that gets the keyboard back when a menu or a dialog closes; that one nobody asked for.</summary>
    static class Tips
    {
        static Key _key;   // the last one pressed, in whatever window or menu

        internal static void Prepare()
        {
            // .NET 4.8.1 keeps a tip open for int.MaxValue milliseconds.  Dispatcher works out which timer is next with 32-bit
            // differences: against that one, a timer that is a moment late counts as due in weeks, and no timer of the
            // program goes on until the tip closes.  An hour is as good, and harmless.
            ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(3600000));
            InputManager.Current.PreProcessInput += (s, e) =>
            {
                if (e.StagingItem.Input is KeyEventArgs key && key.RoutedEvent == Keyboard.PreviewKeyDownEvent) _key = key.Key;
            };
            EventManager.RegisterClassHandler(typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((sender, e) =>
            {
                // (one of a box would lie over the list while words are typed)
                if (!((FrameworkElement)sender).IsMouseOver && (sender is SearchBox || _key is not (Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)))
                    e.Handled = true;
                else if (sender is MenuItem row)
                {
                    // beside the menu, not over the rows that come next
                    ToolTipService.SetPlacement(row, PlacementMode.Right);
                    ToolTipService.SetPlacementRectangle(row, new Rect(-ButtonMenu.Gap - 5, 0, row.ActualWidth + 2 * (ButtonMenu.Gap + 5), row.ActualHeight));
                }
            }));
        }
    }
}
