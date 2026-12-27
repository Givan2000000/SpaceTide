using System;
using System.Collections;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Letters typed in a list go to the next row whose name begins with them, as in File Explorer; the same letter again
    /// goes on to the one after it.  WPF's own way makes a row for every entry it passes: in a list of 17 million files one
    /// letter held the window for 3 seconds and kept 1 GB.  Here a row says its name (ToString) and is let go again.
    /// </summary>
    public static class TypeAhead
    {
        const int Pause = 1000;   // ms after which a letter begins a new name
        const int Longest = 250;  // ms looked for at most

        public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(TypeAhead),
            new PropertyMetadata(false, (d, e) =>
            {
                if ((bool)e.NewValue) ((ListView)d).TextInput += Typed;
                else ((ListView)d).TextInput -= Typed;
            }));
        public static void SetOn(DependencyObject list, bool on) => list.SetValue(OnProperty, on);
        public static bool GetOn(DependencyObject list) => (bool)list.GetValue(OnProperty);

        static string _typed = "";
        static int _at;

        /// <summary>A name is being typed in the list that has the keyboard: the next letter belongs to it.</summary>
        internal static bool Going => _typed.Length > 0 && unchecked(Environment.TickCount - _at) <= Pause &&
            Keyboard.FocusedElement is DependencyObject at && (at as ListView ?? ItemsControl.ItemsControlFromItemContainer(at) as ListView) is { } list && GetOn(list);

        static void Typed(object sender, TextCompositionEventArgs e)
        {
            var list = (ListView)sender;
            if (e.Handled || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || !(list.ItemsSource is IList rows) || rows.Count == 0) return;
            if (unchecked(e.Timestamp - _at) > Pause) _typed = "";
            if (_typed.Length == 0 && e.Text == " ") return;
            _at = e.Timestamp;
            _typed += e.Text;
            bool same = _typed.Trim(_typed[0]).Length == 0;
            string start = same ? _typed.Substring(0, 1) : _typed;
            int from = Math.Max(list.SelectedIndex, 0) + (same && list.SelectedIndex >= 0 ? 1 : 0);
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < rows.Count && ((i & 1023) != 1023 || clock.ElapsedMilliseconds < Longest); i++)
            {
                int place = (int)(((long)from + i) % rows.Count);
                string name = (rows is ILazyRows lazy ? lazy.Peek(place) : rows[place])?.ToString();
                if (name == null || !name.StartsWith(start, StringComparison.CurrentCultureIgnoreCase)) continue;
                V.ToTop(list, place, stay: true);
                V.GoTo(list, place);
                break;
            }
            e.Handled = true;
        }
    }
}
