using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // Where the keyboard is on the pages with such a list, and what Enter does there: the page's main button in the list itself,
    // never in another list or a box beside it.
    internal partial class QueueList
    {
        FrameworkElement _host;

        /// <summary>Enter is the page's: the keyboard is in its list, nowhere, on a choice Enter does nothing with, or in a box of the page (<see cref="LeaveBox"/>).</summary>
        internal bool TakesEnter(object at) => at switch
        {
            null or Window => true,
            TextBox box => box != Filters.Names && !box.AcceptsReturn && box.IsDescendantOf(_host),
            ToggleButton choice => choice.IsDescendantOf(_host),
            ButtonBase => false,
            _ => at == _host || IsKeyboardFocusWithin
        };

        /// <summary>Enter in a box is done with the box and starts nothing: the keyboard goes on to the button, where a second Enter
        /// starts.  (The names that filter the list lead to the list.)</summary>
        internal void LeaveBox(Button main)
        {
            if (main.IsEnabled) main.Focus();
        }

        // _closeGaps keeps new items at the end. A partial add can include replacements
        // or exclusions. Match those by reference without expanding rows backed by a scan.
        static int FirstAdded(Listing list, IReadOnlyList<IPickedItem> added, int before)
        {
            if (list.Items.Count - before == added.Count)
                return System.Array.FindIndex(list.Shown, i => i >= before);
            int start = (list.Items as Results)?.FromScan ?? 0;
            var fresh = new HashSet<IPickedItem>(added.Count);
            fresh.UnionWith(added);
            for (int i = 0; i < list.Shown.Length; i++)
                if (list.Shown[i] >= start && fresh.Contains(list.Items[list.Shown[i]])) return i;
            return -1;
        }

        /// <summary>The keyboard goes to the first new row without picking it. A box being written in keeps it.</summary>
        internal void KeysToNew(int place)
        {
            if (!IsVisible || _outcome != null || Keyboard.FocusedElement is TextBox || (uint)place >= (uint)_shown.Length) return;
            KeysTo(_items.Path(_shown[place]), scroll: true, hint: place);
        }

        string _keysPath;   // the item whose row gets the keyboard, once the list has room for its rows
        bool _keysScroll;
        int _keysPlace;

        /// <summary>The item whose row has the keyboard, or is about to; null for none.</summary>
        string KeysPath => _keysPath ?? (Files.IsKeyboardFocusWithin && Keyboard.FocusedElement is ListViewItem { Content: QueueRow row } ? row.Path : null);

        void KeysTo(string path, bool scroll, int hint = -1)
        {
            _keysPlace = hint;
            bool queued = _keysPath != null;
            (_keysPath, _keysScroll) = (path, scroll || queued && _keysScroll);
            if (queued) return;
            // (before the page would give the keyboard to what had it last)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new System.Action(() =>
            {
                (path, scroll, _keysPath) = (_keysPath, _keysScroll, null);
                if (!Files.IsVisible || !Files.IsEnabled || Keyboard.FocusedElement is TextBox && !Filters.Names.IsKeyboardFocusWithin) return;
                // Reuse the position if the row is still there. Looking up a scan result by
                // path would have to materialize all the paths before it.
                int place = _keysPlace;
                if ((uint)place >= (uint)_shown.Length || _items.Path(_shown[place]) != path)
                    place = Scanned != null ? 0 : System.Array.FindIndex(_shown, i => _items.Path(i) == path);
                if (place < 0 || place >= _shown.Length) return;
                if (scroll) Files.ScrollIntoView(_rows[place]);
                Files.UpdateLayout();
                ((Files.ItemContainerGenerator.ContainerFromIndex(place) as UIElement) ?? Files).Focus();
            }));
        }
    }
}
