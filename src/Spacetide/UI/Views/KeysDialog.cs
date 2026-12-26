using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Everything the program can do from the keyboard, with its keys: to look them up, to choose whose keys they are, and to run a
    /// command by a part of its name.</summary>
    static class KeysDialog
    {
        /// <summary>What each set is, in a few words.</summary>
        internal static string About(KeySet set) => Words.Get(set switch
        {
            KeySet.Commander => "As in Total Commander and Midnight Commander: the function keys do the work, Tab goes to the other part of the page, Insert marks.",
            KeySet.Vim => "As in Vim and ranger: h j k l move, g goes to a page, / searches, y, d and p copy, cut and paste.",
            _ => "The keys of Windows and File Explorer."
        });

        internal static readonly KeySet[] Sets = { KeySet.Windows, KeySet.Commander, KeySet.Vim };

        internal static void Show(MainWindow main)
        {
            // (what can be done now: asked before this window takes the keyboard from the page)
            var ready = new HashSet<string>(main.KeyTable.Commands.Where(command => command.Name != null && command.Ready).Select(command => command.Group + command.Name));
            var window = Dialogs.NewWindow(main, Words.Get("All keys and commands"));
            var box = new SearchBox { Tag = Words.Get("Filter by name"), OffersRegex = false, Width = 230 };
            AutomationProperties.SetName(box, Words.Get("Filter by name"));
            var about = V.Text("", "Sub");
            about.Margin = V.Space(0, 10, 0, 10);
            about.TextWrapping = TextWrapping.Wrap;
            about.MinHeight = 34;
            var list = new ListBox { Height = Math.Max(180, Math.Min(440, Dialogs.Room().Height - 230)), ItemContainerStyle = V.StyleOf("CommandRow"), Focusable = false, BorderThickness = new Thickness(0) };
            var none = V.Text(Words.Get("No command has this in its name."), "Sub");
            none.HorizontalAlignment = HorizontalAlignment.Center;
            none.Margin = V.Space(0, 40, 0, 0);
            Command chosen = null;

            void Fill()
            {
                var table = main.KeyTable;
                string[] words = box.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                list.Items.Clear();
                about.Text = About(table.Set);
                foreach (var group in table.Commands.Where(command => command.Name != null && words.All(word => (command.Group + " " + command.Name).IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0)).GroupBy(command => command.Group))
                {
                    var heading = V.Text(group.Key, size: 12, brush: V.Res("Text2"), weight: FontWeights.SemiBold);
                    heading.Margin = V.Space(0, list.Items.Count == 0 ? 2 : 12, 0, 2);
                    list.Items.Add(new ListBoxItem { Content = heading, IsEnabled = false });
                    foreach (var command in group)
                    {
                        bool can = ready.Contains(command.Group + command.Name);
                        list.Items.Add(new ListBoxItem { Content = Row(table, command), Tag = command, Opacity = can ? 1 : 0.5, ToolTip = can ? null : Words.Get("Not possible where you are now") });
                    }
                }
                none.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Choose(words.Length == 0 ? -1 : 0, 1);
            }
            // the next row with a command, from this place on
            void Choose(int place, int way)
            {
                for (int i = place; i >= 0 && i < list.Items.Count; i += way)
                    if (((ListBoxItem)list.Items[i]).Tag is Command)
                    {
                        list.SelectedIndex = i;
                        if (i == 1) ((ListBoxItem)list.Items[0]).BringIntoView();
                        ((ListBoxItem)list.Items[i]).BringIntoView();
                        return;
                    }
                if (place < 0 && way > 0) list.SelectedIndex = -1;
            }
            void Run(object item)
            {
                if ((item as ListBoxItem)?.Tag is not Command command || !ready.Contains(command.Group + command.Name)) return;
                chosen = command;
                window.Close();
            }
            box.TextChanged += (s, e) => Fill();
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Down) Choose(list.SelectedIndex + 1, 1);
                else if (e.Key == Key.Up) Choose(list.SelectedIndex - 1, -1);
                else if (e.Key == Key.PageDown) Choose(Math.Min(list.SelectedIndex + 12, list.Items.Count - 1), list.SelectedIndex + 12 < list.Items.Count ? 1 : -1);
                else if (e.Key == Key.PageUp) Choose(Math.Max(list.SelectedIndex - 12, 1), 1);
                else if (e.Key == Key.Enter) Run(list.SelectedItem);
                else return;
                e.Handled = true;
            };
            list.PreviewMouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject at) Run(ItemsControl.ContainerFromElement(list, at)); };

            var bar = new CheckBox { Content = Words.Get("Function keys at the bottom"), IsChecked = Settings.Current.KeyBar, VerticalAlignment = VerticalAlignment.Center };
            bar.Click += (s, e) => main.SetKeys(Settings.Current.Keys, bar.IsChecked == true);
            var sets = V.Segments("key-sets", Settings.Current.Keys, set =>
            {
                main.SetKeys(set, set == KeySet.Commander);
                bar.IsChecked = Settings.Current.KeyBar;
                Fill();
                box.Focus();
            }, Sets.Select(set => (set.ToString(), set)).ToArray());
            DockPanel.SetDock(sets, Dock.Left);
            box.HorizontalAlignment = HorizontalAlignment.Right;
            Dialogs.Fill(window, 620, new UIElement[]
            {
                new DockPanel { Margin = V.Space(0, 14, 0, 0), Children = { sets, box } }, about, new Grid { Children = { list, none } },
            }, new[] { V.Button(Words.Get("Close"), (s, e) => window.Close()) }, bar);
            window.Loaded += (s, e) => box.Focus();
            window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.F1 && (e.Key != Key.Escape || box.Text.Length > 0)) return;
                window.Close();
                e.Handled = true;
            };
            Fill();
            Dialogs.ShowModal(window);
            // (once the page has the keyboard again: some commands are for what has it)
            if (chosen != null) main.Dispatcher.BeginInvoke(DispatcherPriority.Background, chosen.Do);
        }

        static DockPanel Row(KeyTable table, Command command)
        {
            var keys = new StackPanel { Orientation = Orientation.Horizontal };
            var own = command.Shown != null ? new[] { command.Shown } : table.Of(command).ToArray();
            for (int i = 0; i < own.Length && i < 3; i++)
            {
                var plates = KeyNames.Plates(own[i]);
                plates.Margin = V.Space(left: i == 0 ? 12 : 14);
                keys.Children.Add(plates);
            }
            DockPanel.SetDock(keys, Dock.Right);
            var name = new TextBlock { Text = command.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            return new DockPanel { Children = { keys, name } };
        }
    }
}
