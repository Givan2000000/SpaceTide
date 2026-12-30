using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        void AddKeyboard(Panel page)
        {
            page.Children.Add(Section("Keyboard",
                Row("Keys", null, V.Segments("key-sets", S.Keys, set =>
                {
                    _main.SetKeys(set, set == KeySet.Commander);
                    Dispatcher.BeginInvoke(new Action(Rebuild));
                }, KeysDialog.Sets.Select(set => (set.ToString(), set)).ToArray())),
                Row("Function keys at the bottom", "Shows what F1 to F12 do. You can click them too.", Toggle(S.KeyBar, on => _main.SetKeys(S.Keys, on))),
                Row("All keys and commands", "Find any shortcut or command. F1 opens it too.", V.Button(Words.Get("Open"), (s, e) => KeysDialog.Show(_main)))));
        }

        // Windows' keys for what people do most, in the order they are shown in
        static readonly string[] Everyday = { "Ctrl+F", "Alt+Up", "Enter", "F2", "Ctrl+C", "Ctrl+V", "Ctrl+M", "Del", "Insert", "F6", "Ctrl+Tab", "F5", "F1" };

        /// <summary>What people do most, with its keys in the chosen set as they look on the keyboard.</summary>
        FrameworkElement KeyboardPreview(bool small)
        {
            var table = _main.KeyTable;
            Grid List(IEnumerable<string> keys)
            {
                var list = new Grid { Margin = V.Space(14, 5, 14, 7) };
                list.ColumnDefinitions.Add(new ColumnDefinition());
                list.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                foreach (string key in keys)
                {
                    var command = table.Commands.FirstOrDefault(c => Array.IndexOf(KeyTable.Split(c.Windows), key) >= 0);
                    string own = command == null ? null : table.Of(command).FirstOrDefault();
                    if (own == null) continue;
                    var name = V.Text(command.Name);
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    name.VerticalAlignment = VerticalAlignment.Center;
                    var plates = KeyNames.Plates(own);
                    plates.Margin = V.Space(left: 18);
                    plates.HorizontalAlignment = HorizontalAlignment.Right;
                    Grid.SetColumn(plates, 1);
                    foreach (UIElement part in new UIElement[] { name, plates })
                    {
                        Grid.SetRow(part, list.RowDefinitions.Count);
                        list.Children.Add(part);
                    }
                    list.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
                }
                return list;
            }
            return Scenes(small, Scene("Keys", !small ? List(Everyday) :
                new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Center, Children = { List(Everyday.Take(4)), List(Everyday.Skip(4).Take(4)) } }));
        }
    }
}
