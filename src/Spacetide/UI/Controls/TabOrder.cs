using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Tab goes along a row as it is read.  Windows takes the order in which the parts were added, and what stands at the end of a row
    /// is often added before what fills it.  So each Tab first looks where the parts of the window are now.
    /// </summary>
    static class TabOrder
    {
        /// <summary>A panel whose parts have places of their own: they are looked at again each time, as a row can change with the window's width.</summary>
        static readonly DependencyProperty SetProperty = DependencyProperty.RegisterAttached("Set", typeof(bool), typeof(TabOrder));

        internal static void Prepare() => InputManager.Current.PreProcessInput += (s, e) =>
        {
            if (e.StagingItem.Input is KeyEventArgs { Key: Key.Tab } key && key.RoutedEvent == Keyboard.PreviewKeyDownEvent && key.InputSource?.RootVisual is { } root) Read(root);
        };

        static void Read(DependencyObject within)
        {
            // (a stack is in order as it is; the rows of a long list are the list's own)
            if (within is VirtualizingPanel) return;
            if (within is Panel { Children: { Count: > 1 and < 60 } } panel and not StackPanel) Order(panel);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(within); i++)
                if (VisualTreeHelper.GetChild(within, i) is UIElement { IsVisible: true } child) Read(child);
        }

        static void Order(Panel panel)
        {
            var parts = new List<(UIElement part, Rect at)>();
            bool moved = (bool)panel.GetValue(SetProperty);
            foreach (UIElement part in panel.Children)
            {
                if (!part.IsVisible || !part.IsEnabled) continue;
                var at = new Rect(part.TranslatePoint(new Point(), panel), part.TranslatePoint(new Point(part.RenderSize.Width, part.RenderSize.Height), panel));
                int place = parts.FindIndex(other => Before(at, other.at));
                moved |= place >= 0;
                parts.Insert(place < 0 ? parts.Count : place, (part, at));
            }
            if (!moved) return;
            panel.SetValue(SetProperty, true);
            Alone(panel);
            for (int i = 0; i < parts.Count; i++)
            {
                KeyboardNavigation.SetTabIndex(parts[i].part, i);
                Alone(parts[i].part);
            }
        }

        /// <summary>Whether one part ends before the other begins, in the same row.</summary>
        internal static bool Before(Rect one, Rect other) =>
            one.Right <= other.Left + 1 && Math.Min(one.Bottom, other.Bottom) - Math.Max(one.Top, other.Top) > Math.Min(one.Height, other.Height) / 2;

        /// <summary>The places inside a part count only there.</summary>
        static void Alone(DependencyObject part)
        {
            if (KeyboardNavigation.GetTabNavigation(part) == KeyboardNavigationMode.Continue) KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.Local);
        }
    }
}
