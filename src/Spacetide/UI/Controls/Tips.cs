using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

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
                {
                    e.Handled = true;
                    return;
                }
                HoverPath.Opening((FrameworkElement)sender);
                if (sender is MenuItem row)
                {
                    // beside the menu, not over the rows that come next
                    ToolTipService.SetPlacement(row, PlacementMode.Right);
                    ToolTipService.SetPlacementRectangle(row, new Rect(-ButtonMenu.Gap - 5, 0, row.ActualWidth + 2 * (ButtonMenu.Gap + 5), row.ActualHeight));
                }
            }));
        }
    }

    /// <summary>The tip of a map: one for each of its parts, made when the pointer rests on it.</summary>
    sealed class PartTip
    {
        readonly ToolTip _tip = new ToolTip { Placement = PlacementMode.Mouse, MaxWidth = 440 };
        readonly DispatcherTimer _wait;
        readonly Func<int, string> _says;
        int _part = -1;

        /// <param name="says">What a part is; null: no tip for it.</param>
        internal PartTip(FrameworkElement map, Func<int, string> says)
        {
            _says = says;
            _tip.PlacementTarget = map;
            _wait = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(ToolTipService.GetInitialShowDelay(map)) };
            _wait.Tick += (s, e) =>
            {
                _wait.Stop();
                _tip.Content = _says(_part);
                _tip.IsOpen = _tip.Content != null;
            };
            map.MouseLeave += (s, e) => PointAt(-1);
            map.Unloaded += (s, e) => PointAt(-1);
        }

        internal void PointAt(int part)
        {
            if (part == _part) return;
            _part = part;
            _wait.Stop();
            _tip.IsOpen = false;
            if (part >= 0) _wait.Start();
        }
    }
}
