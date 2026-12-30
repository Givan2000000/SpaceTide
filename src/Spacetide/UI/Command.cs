using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>The keys people have in their fingers: those of Windows and File Explorer, of file managers with two panes (Total Commander,
    /// Midnight Commander), or of Vim and ranger.</summary>
    public enum KeySet { Windows, Commander, Vim }

    /// <summary>One thing the keyboard can do: what it is called, its keys in each set, and what it does.  The same entry answers the key, stands
    /// in the window with all keys and names the key in tips and menus, so none of them can say something else.</summary>
    internal sealed class Command
    {
        internal string Name, Group;
        internal FrameworkElement Page;   // the tab, for one that opens a page
        internal string Short;     // under its function key at the bottom of the window
        internal string Shown;     // its keys as the window with all of them has them, where one line stands for several
        /// <summary>Several keys for the same with a | between them; pressed one after the other with a space ("g h").  Windows' keys work in the other
        /// sets too, where those have no use of their own for them.</summary>
        internal string Windows = "", Commander = "", Vim = "";
        internal Action Do;
        internal Func<bool> Can;   // null: always
        internal Func<string> Why; // what is missing while it cannot be done, for a key that is not to do something else then
        internal bool ByList;      // the list answers Windows' key for it by itself
        internal bool Repeats;     // again and again while the key is held
        internal bool Always;      // also while a progress card lies over the page

        internal bool Ready => Can?.Invoke() != false;
        internal string KeysIn(KeySet set) => set == KeySet.Commander ? Commander : set == KeySet.Vim ? Vim : Windows;
    }

    /// <summary>Which key means what in one of the sets.</summary>
    internal sealed class KeyTable
    {
        readonly Dictionary<string, (Command Command, bool Own)> _by = new Dictionary<string, (Command, bool)>(StringComparer.Ordinal);
        readonly HashSet<string> _begins = new HashSet<string>(StringComparer.Ordinal);

        internal KeySet Set { get; }
        internal IReadOnlyList<Command> Commands { get; }

        internal KeyTable(IReadOnlyList<Command> commands, KeySet set)
        {
            Set = set;
            Commands = commands;
            foreach (var command in commands) Take(command, command.KeysIn(set), own: true);
            if (set != KeySet.Windows)
                foreach (var command in commands) Take(command, command.Windows, own: false);
        }

        void Take(Command command, string keys, bool own)
        {
            foreach (string key in Split(keys))
            {
                // (Vim has a use for every letter: one it leaves alone does nothing, rather than what it does elsewhere)
                if (_by.ContainsKey(key) || !own && Set == KeySet.Vim && IsPlain(key.Replace("Shift+", ""))) continue;
                _by[key] = (command, own);
                for (int cut = key.IndexOf(' '); cut >= 0; cut = key.IndexOf(' ', cut + 1)) _begins.Add(key.Substring(0, cut));
            }
        }

        internal static string[] Split(string keys) => keys.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>A letter or a sign, as typed into a box.</summary>
        internal static bool IsPlain(string key) => key.Length == 1;

        internal (Command Command, bool Own) Find(string keys) => _by.TryGetValue(keys, out var found) ? found : default;
        internal bool Begins(string keys) => _begins.Contains(keys);

        /// <summary>What can follow the keys pressed so far, by the next key.</summary>
        internal IEnumerable<(string Key, Command Command)> After(string begun) =>
            _by.Where(entry => entry.Key.StartsWith(begun + " ", StringComparison.Ordinal)).Select(entry => (entry.Key.Substring(begun.Length + 1), entry.Value.Command));

        /// <summary>The keys of a command in this set, its own first.</summary>
        internal IEnumerable<string> Of(Command command) => _by.Where(entry => entry.Value.Command == command).OrderByDescending(entry => entry.Value.Own).Select(entry => entry.Key);

        /// <summary>A key as the table writes it; null for one that means nothing by itself, and for signs that a keyboard has in different places
        /// (they come as text).</summary>
        internal static string Said(Key key, ModifierKeys mods, bool letters)
        {
            string name = key switch
            {
                >= Key.A and <= Key.Z => key.ToString(),
                >= Key.D0 and <= Key.D9 => (key - Key.D0).ToString(),
                >= Key.NumPad0 and <= Key.NumPad9 => (key - Key.NumPad0).ToString(),
                >= Key.F1 and <= Key.F12 => key.ToString(),
                Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Tab or Key.Space or Key.Insert => key.ToString(),
                Key.Enter => "Enter",
                Key.Back => "Backspace",
                Key.Delete => "Del",
                Key.PageUp => "PgUp",
                Key.PageDown => "PgDn",
                Key.Add or Key.OemPlus => "+",
                Key.Subtract or Key.OemMinus => "-",
                Key.Multiply => "*",
                Key.OemComma => ",",
                Key.OemPipe or Key.OemBackslash => "\\",
                _ => null
            };
            // (Alt with the digits at the right writes any sign by its number)
            if (name == null || (mods & ModifierKeys.Alt) != 0 && key is >= Key.NumPad0 and <= Key.NumPad9) return null;
            bool letter = key is >= Key.A and <= Key.Z;
            if (letters && letter && (mods & ~ModifierKeys.Shift) == 0) return mods == 0 ? name.ToLowerInvariant() : name;
            // (typed with Shift or without, in different places on every keyboard: these come as text)
            if (mods == 0 && !letter && name.Length == 1 && key is Key.OemPlus or Key.OemMinus or Key.OemComma or Key.OemPipe or Key.OemBackslash) return null;
            // (the plus sign needs Shift on some keyboards)
            if (name == "+") mods &= ~ModifierKeys.Shift;
            return ((mods & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((mods & ModifierKeys.Alt) != 0 ? "Alt+" : "") + ((mods & ModifierKeys.Shift) != 0 ? "Shift+" : "") + name;
        }
    }

    /// <summary>Keys as they are written in the language of the window.</summary>
    public static class KeyNames
    {
        /// <summary>The caps of one key with what is held for it: "Ctrl+Shift+E" gives three, "g h" two.</summary>
        internal static string[] Caps(string keys) =>
            keys.Split(' ').SelectMany(key => key.Length == 1 ? new[] { key } : key.EndsWith("++", StringComparison.Ordinal) ? key.Substring(0, key.Length - 2).Split('+').Append("+") : key.Split('+')).Select(Cap).ToArray();

        static string Cap(string key) => key switch
        {
            "Left" => "←",
            "Right" => "→",
            "Up" => "↑",
            "Down" => "↓",
            "Insert" => Words.Get("Ins"),
            "Space" => Words.Get("Spacebar"),
            "Home" => Words.Get("Home"),
            "Ctrl" => Words.Get("Ctrl"),
            "Shift" => Words.Get("Shift"),
            "Enter" => Words.Get("Enter"),
            "Backspace" => Words.Get("Backspace"),
            "Del" => Words.Get("Del"),
            "PgUp" => Words.Get("PgUp"),
            "PgDn" => Words.Get("PgDn"),
            _ => key
        };

        /// <summary>"Ctrl+Shift+E" as the texts of the program have it: "Strg+Umschalt+E".</summary>
        internal static string Say(string keys) => keys == null ? null : string.Join(keys.IndexOf(' ') >= 0 ? " " : "+", Caps(keys));

        /// <summary>Keys as they look on the keyboard, each on a plate of its own.  Like an icon beside words, a plate stands one unit under the
        /// middle of the line, where its letters are level with them.</summary>
        internal static StackPanel Plates(string keys)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
            foreach (string cap in Caps(keys))
            {
                var plate = new Border
                {
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), MinWidth = 20, Height = 20, Padding = new Thickness(5, 1, 5, 0), Margin = new Thickness(row.Children.Count == 0 ? 0 : 3, 1, 0, -1),
                    Child = new TextBlock { Text = cap, FontSize = 11, Foreground = V.Res("Text"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                plate.SetResourceReference(Border.BackgroundProperty, "Elevated");
                plate.SetResourceReference(Border.BorderBrushProperty, "FieldLine");
                row.Children.Add(plate);
            }
            return row;
        }

        /// <summary>The keys beside an entry of a menu, for its template: those of the set in use, in the language of the window.  Other words
        /// that stand there (a count, an example) stay as they are.</summary>
        public static readonly IValueConverter Shown = new InMenus();

        sealed class InMenus : IValueConverter
        {
            public object Convert(object value, Type type, object parameter, CultureInfo culture)
            {
                if (value is not string { Length: > 0 } keys || Application.Current?.MainWindow is not MainWindow { KeyTable: { } table } main) return value;
                Command In(KeyTable keysOf) => keysOf?.Commands.FirstOrDefault(c => Array.IndexOf(KeyTable.Split(c.Windows), keys) >= 0);
                var command = In(main.PageKeys);
                if (command != null) table = main.PageKeys;
                else command = In(table);
                return command == null ? value : Say(table.Set == KeySet.Windows ? keys : table.Of(command).FirstOrDefault() ?? keys);
            }

            public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
        }
    }
}
