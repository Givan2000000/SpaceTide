using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Spacetide.UI.Controls
{
    /// <summary>The keyboard's way between a box and the list it filters, the same on every page: Down and Enter in the box go on to
    /// the row chosen in the list or to the first match, Up in the first row comes back.</summary>
    static class IntoList
    {
        /// <summary>The box the keyboard came from, where a list has two.</summary>
        static readonly DependencyProperty From = DependencyProperty.RegisterAttached("From", typeof(SearchBox), typeof(IntoList));

        /// <param name="waits">The list still shows the answer to what was typed before: the key works once the new one is there.</param>
        /// <param name="choose">Whether the row is chosen as well: not where the page's button is for the whole list until a row is.</param>
        /// <param name="match">Tells a row from a heading.</param>
        internal static void LeadsTo(this SearchBox box, ListBox list, Func<bool> waits = null, bool choose = true, Func<object, bool> match = null)
        {
            box.Leads = true;
            list.SetValue(From, list.GetValue(From) ?? box);
            int keys = 0;
            box.PreviewKeyDown += async (s, e) =>
            {
                int key = ++keys;
                if (e.Key != Key.Down && e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource != box || !list.IsVisible || !list.IsEnabled) return;
                e.Handled = true;
                while (waits?.Invoke() == true)
                {
                    await Task.Delay(15);
                    if (key != keys || !box.IsKeyboardFocused) return;
                }
                int count = list.Items.Count, row = list.SelectedIndex;
                if (count == 0 || !list.IsVisible) return;
                if (row < 0 && match != null) row = Enumerable.Range(0, count).FirstOrDefault(i => match(list.Items[i]));
                row = Math.Max(0, row);
                list.SetValue(From, box);
                if (choose) list.SelectedIndex = row;
                list.ScrollIntoView(list.Items[row]);
                list.UpdateLayout();
                ((list.ItemContainerGenerator.ContainerFromIndex(row) as UIElement) ?? list).Focus();
            };
            list.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Up || Keyboard.Modifiers != ModifierKeys.None || list.GetValue(From) != box || !box.IsVisible || !box.IsEnabled || e.OriginalSource is not ListBoxItem item) return;
                int row = list.ItemContainerGenerator.IndexFromContainer(item);
                while (row > 0 && list.ItemContainerGenerator.ContainerFromIndex(row - 1) is UIElement { Focusable: false }) row--;   // (a heading)
                if (row != 0) return;
                box.Focus();
                e.Handled = true;
            };
        }
    }
}
