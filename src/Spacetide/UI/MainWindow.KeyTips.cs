using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // What the keyboard shows of itself: what can follow the keys pressed so far, a letter on everything that can be pressed, and the function
    // keys at the bottom of the window.
    public partial class MainWindow
    {
        FrameworkElement _next;                              // what can follow the first of several keys
        Dictionary<string, FrameworkElement> _letters;       // while they are shown: what each of them presses
        Canvas _letterPlates;
        string _letter = "";
        bool _altAlone;
        EventHandler _keyRowAgain;                           // (Windows' own list of those to tell does not keep it)

        /// <summary>Another key, a click or another window: the keys pressed so far, and the letters, are for nothing.</summary>
        void EndTips()
        {
            _begun = "";
            _altAlone = false;
            if (_next != null) RootGrid.Children.Remove(_next);
            if (_letterPlates != null) AdornerLayer.GetAdornerLayer(RootGrid)?.Remove((Adorner)_letterPlates.Tag);
            (_next, _letterPlates, _letters, _letter) = (null, null, null, "");
        }

        // ------------------------------------------------------------------ what can follow

        void ShowNext(string begun)
        {
            EndTips();
            _begun = begun;
            var rows = new UniformGrid { Columns = Math.Max(1, (int)((PageRoom.ActualWidth - 72) / 270)), Margin = V.Space(0, 8, 0, 0) };
            foreach (var (key, command) in KeyTable.After(begun).Where(next => next.Command.Name != null && next.Command.Ready && (next.Command.Always || !BusyOverlay.IsVisible)))
            {
                var name = V.Text(command.Name, size: 12.5);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.VerticalAlignment = VerticalAlignment.Center;
                name.Margin = V.Space(left: 9);
                var plates = KeyNames.Plates(key);
                DockPanel.SetDock(plates, Dock.Left);
                rows.Children.Add(new DockPanel { Margin = V.Space(0, 3, 12, 3), Children = { plates, name } });
            }
            var dots = V.Text("…", size: 13);
            dots.Margin = V.Space(left: 4, top: 1);
            var pressed = new StackPanel { Orientation = Orientation.Horizontal, Children = { KeyNames.Plates(begun), dots } };
            _next = new Plate
            {
                Style = V.StyleOf("PopCard"), Padding = V.Space(16, 12, 6, 12), Margin = V.Space(16, 0, 16, 14), VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
                Child = new StackPanel { Children = { pressed, rows } },
            };
            Grid.SetRow(_next, 2);
            Grid.SetColumn(_next, 1);
            Panel.SetZIndex(_next, 3);
            RootGrid.Children.Add(_next);
        }

        // ------------------------------------------------------------------ a letter on every button

        const string Alphabet = "SADFJKLEWCMPGHRUIOVNTYBXZQ";   // (those under the fingers first)

        /// <summary>Alt pressed and let go by itself, as in Office and File Explorer.</summary>
        void OnKeyUp(object sender, KeyEventArgs e)
        {
            _altAlone &= (e.Key == Key.System ? e.SystemKey : e.Key) == Key.LeftAlt;   // (a key let go of meanwhile was pressed with it)
            if (!_altAlone) return;
            if (_letters != null) EndTips();
            else ShowLetters();
            e.Handled = true;   // (else Windows opens the window's own menu)
        }

        void ShowLetters()
        {
            EndTips();
            if (Arranging) return;
            bool under = BusyOverlay.IsVisible;
            var found = new List<(FrameworkElement What, Rect Box)>();
            foreach (var what in V.All<Control>(under ? BusyOverlay : RootGrid))
            {
                if (!what.IsEnabled || what is not (ButtonBase or Picker or TextBox or Expander) || what is GridViewColumnHeader or RepeatButton || what.ActualWidth < 10 || what.ActualHeight < 10) continue;
                if (what.TemplatedParent is ScrollBar or TextBoxBase && !(what is ButtonBase { IsTabStop: true }) || V.Above<ListBoxItem>(what) != null || KeyRow.IsAncestorOf(what) || what is not Picker && V.Above<Picker>(what) != null) continue;
                var box = what.TransformToAncestor(RootGrid).TransformBounds(new Rect(what.RenderSize));
                var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                // what lies under something else, or is scrolled out of its frame, cannot be pressed
                if (V.Seen(RootGrid.InputHitTest(middle)) is not { } hit || hit != what && !what.IsAncestorOf(hit)) continue;
                found.Add((what, box));
            }
            if (found.Count == 0) return;
            _letters = new Dictionary<string, FrameworkElement>();
            _letterPlates = new Canvas { IsHitTestVisible = false };
            var taken = new List<Rect>();
            int digits = found.Count <= Alphabet.Length ? 1 : 2, first = digits == 1 ? 1 : (found.Count + Alphabet.Length - 1) / Alphabet.Length;
            for (int i = 0; i < found.Count && i < Alphabet.Length * Alphabet.Length; i++)
            {
                string letters = digits == 1 ? Alphabet[i].ToString() : new string(new[] { Alphabet[i % first], Alphabet[i / first] });
                _letters[letters] = found[i].What;
                var plate = new Border
                {
                    Background = V.Res("SelectionBg"), BorderBrush = V.Res("PickEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 1),
                    Child = new TextBlock { Text = letters, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = V.Res("OnPick") }, Tag = letters,
                };
                plate.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                // on the lower edge, where it leaves the words free; on the upper one at the bottom of the window
                var (box, size) = (found[i].Box, plate.DesiredSize);
                double wide = Math.Min(box.Width, 160), top = box.Bottom - 7;
                var at = new Rect(new Point(Math.Round(Math.Min(Math.Max(1, box.X + (wide - size.Width) / 2), RootGrid.ActualWidth - size.Width - 1)),
                    Math.Round(top + size.Height < RootGrid.ActualHeight ? top : box.Y - size.Height + 5)), size);
                while (taken.FirstOrDefault(other => other.IntersectsWith(at)) is { Width: > 0 } other) at.X = other.X - size.Width - 1;   // (beside one that is there)
                taken.Add(at);
                Canvas.SetLeft(plate, at.X);
                Canvas.SetTop(plate, at.Y);
                _letterPlates.Children.Add(plate);
            }
            // (over the mark round what has the keyboard, which is drawn over the page itself)
            var over = new Over(RootGrid, _letterPlates);
            _letterPlates.Tag = over;
            AdornerLayer.GetAdornerLayer(RootGrid).Add(over);
        }

        /// <summary>Something laid over the whole window.</summary>
        sealed class Over : Adorner
        {
            readonly UIElement _what;

            public Over(UIElement under, UIElement what) : base(under)
            {
                IsHitTestVisible = false;
                AddVisualChild(_what = what);
            }

            protected override int VisualChildrenCount => 1;
            protected override Visual GetVisualChild(int index) => _what;

            protected override Size MeasureOverride(Size room)
            {
                _what.Measure(AdornedElement.RenderSize);
                return AdornedElement.RenderSize;
            }

            protected override Size ArrangeOverride(Size size)
            {
                _what.Arrange(new Rect(size));
                return size;
            }
        }

        /// <summary>While the letters are shown every key is for them.</summary>
        bool LetterTyped(Key key)
        {
            if (key == Key.LeftAlt) _altAlone = true;
            if (key is Key.LeftAlt or Key.LeftShift or Key.RightShift) return true;
            _letter += key is >= Key.A and <= Key.Z ? key.ToString() : " ";
            if (_letters.TryGetValue(_letter, out var what))
            {
                EndTips();
                what.Focus();
                if (what is TextBox box) box.SelectAll();
                else if (what is Picker picker) picker.Open();
                else if (what is Expander unfolds) unfolds.IsExpanded = !unfolds.IsExpanded;
                else Press((ButtonBase)what);
            }
            else if (!_letters.Keys.Any(letters => letters.StartsWith(_letter, StringComparison.Ordinal))) EndTips();
            else
                foreach (Border plate in _letterPlates.Children)
                    plate.Visibility = ((string)plate.Tag).StartsWith(_letter, StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
            return true;
        }

        // ------------------------------------------------------------------ the function keys at the bottom

        /// <summary>Another set of keys, or the row of function keys on or off.</summary>
        internal void SetKeys(KeySet set, bool bar)
        {
            var s = Settings.Current;
            (s.Keys, s.KeyBar) = (set, bar);
            s.Save();
            EndTips();
            NameRefresh();
            UpdateNavigation();
            ShowKeyRow();
        }

        /// <summary>F5 copies in the file managers with two panes: the texts that tell of it have the key that refreshes there.</summary>
        static void NameRefresh() => Words.Refreshing = Settings.Current.Keys == KeySet.Commander ? KeyNames.Say("Ctrl+R") : null;

        internal void ShowKeyRow()
        {
            KeyRow.Visibility = Settings.Current.KeyBar && _chartRoom == ChartRoom.Page ? Visibility.Visible : Visibility.Collapsed;
            KeyRow.Child = null;
            CommandManager.RequerySuggested -= _keyRowAgain;
            _keyRowAgain = null;
            if (KeyRow.Visibility != Visibility.Visible) return;
            var row = new EvenRow();
            for (int n = 1; n <= 12; n++)
            {
                string key = "F" + n;
                if (Meant(key).Command is not { } command) continue;
                var name = new TextBlock { Text = command.Short.TrimEnd('…'), Margin = V.Space(left: 6, top: 1) };
                var plates = KeyNames.Plates(key);
                plates.Margin = V.Space(top: -1, bottom: 1);   // No extra drop beside the smaller words on a function button.
                var button = new Button
                {
                    Style = V.StyleOf("StatusCommand"), Focusable = false,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { plates, name } }, ToolTip = command.Name + " (" + key + ")",
                };
                AutomationProperties.SetName(button, command.Name);
                button.Click += (s, e) => { if (command.Ready) command.Do(); };
                _keyRowAgain += (s, e) => button.IsEnabled = command.Ready;
                row.Children.Add(button);
            }
            KeyRow.Child = row;
            // after a key, a click or another page: what can be done now
            CommandManager.RequerySuggested += _keyRowAgain;
        }
    }
}
