using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    public sealed partial class Picker
    {
        /// <summary>One of hundreds of choices: its name, a sample shown in gray beside it, and the words that find it.</summary>
        internal sealed class Entry
        {
            readonly Func<string> _sample;

            internal Entry(string value, string label, Func<string> sample, string words)
            {
                Value = value;
                Label = label;
                _sample = sample;
                Words = SettingsSearch.Fold(words, null);
            }

            internal readonly string Value, Words;
            public string Label { get; }
            public string Sample => _sample();   // worked out for the lines on screen only
            public bool Chosen { get; internal set; }
        }

        Func<Entry[]> _entries;
        Action<string> _set;
        string _chosenValue, _hint;
        LongList _long;

        /// <summary>
        /// A picker of more choices than a list can show at a glance: it opens a search field with the choices under it.
        /// They are asked for when it is opened for the first time, and only the lines on screen are made.
        /// Its button is as wide as <see cref="Fits"/> says; a longer name is cut short there.
        /// </summary>
        /// <param name="label">The name of the choice as it is now.</param>
        /// <param name="hint">What the empty search field asks for.</param>
        internal static Picker OfMany(string value, string label, string hint, Func<Entry[]> entries, Action<string> set)
        {
            var picker = new Picker { _entries = entries, _set = set, _chosenValue = value, _hint = hint };
            picker.ShowValue(label);
            return picker;
        }

        /// <summary>The keyboard to the button (its page was made anew after a choice).</summary>
        internal void FocusButton() => _face.Focus();

        void OpenLong()
        {
            if (_long == null) _card.Child = _long = new LongList(this, _entries());
            _popup.IsOpen = true;
            _long.Show(_chosenValue);
            Dispatcher.BeginInvoke(new Action(_long.FocusSearch), DispatcherPriority.Input);
        }

        void Take(Entry entry)
        {
            if (entry == null) return;
            _popup.IsOpen = false;
            _face.Focus();
            if (entry.Value == _chosenValue) return;
            _chosenValue = entry.Value;
            ShowValue(entry.Label);
            _set(entry.Value);
        }

        sealed class LongList : DockPanel
        {
            readonly Entry[] _all;
            readonly SearchBox _search;
            readonly ListBox _lines = new ListBox { SelectionMode = SelectionMode.Single };
            readonly TextBlock _none = V.Text(UI.Words.Get("No matching items."), "Sub");

            internal LongList(Picker owner, Entry[] all)
            {
                _all = all;
                Width = 430;
                Height = 320;
                _search = new SearchBox { OffersRegex = false, Tag = owner._hint, Margin = new Thickness(1, 1, 1, 6) };
                AutomationProperties.SetName(_search, owner._hint);
                SetDock(_search, Dock.Top);
                _lines.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "PickLine");
                AutomationProperties.SetName(_lines, owner._hint);
                _none.Margin = new Thickness(10, 7, 10, 7);
                _none.VerticalAlignment = VerticalAlignment.Top;
                Children.Add(_search);
                Children.Add(new Grid { Children = { _lines, _none } });

                _search.FilterChanged += (s, e) => Filter();
                _search.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter) owner.Take(_lines.SelectedItem as Entry);
                    else if (e.Key == Key.Down) FocusLine();
                    else return;
                    e.Handled = true;
                };
                _lines.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter || e.Key == Key.Space) owner.Take(_lines.SelectedItem as Entry);
                    else if (e.Key == Key.Up && _lines.SelectedIndex <= 0) _search.Focus();
                    else
                    {
                        // Typing goes on in the search field, wherever the arrow keys are.
                        if (e.Key == Key.Back || (e.Key >= Key.D0 && e.Key <= Key.Z)) _search.Focus();
                        return;
                    }
                    e.Handled = true;
                };
                _lines.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    if (ItemsControl.ContainerFromElement(_lines, (DependencyObject)e.OriginalSource) is ListBoxItem line)
                        owner.Take(line.DataContext as Entry);
                };
            }

            /// <summary>All the lines, the chosen one in the middle of them.</summary>
            internal void Show(string chosen)
            {
                foreach (var entry in _all) entry.Chosen = entry.Value == chosen;
                _search.Clear();
                Filter();
                UpdateLayout();
                int at = Math.Max(0, _lines.SelectedIndex);
                _lines.ScrollIntoView(_all[Math.Min(_all.Length - 1, at + 4)]);
                _lines.ScrollIntoView(_all[Math.Max(0, at - 4)]);
            }

            internal void FocusSearch() => _search.Focus();

            void Filter()
            {
                var words = SettingsSearch.Words(_search.Text);
                var found = words.Length == 0 ? _all : _all.Where(entry => words.All(entry.Words.Contains)).ToArray();
                _lines.ItemsSource = null;   // (the marks of the lines are read again)
                _lines.ItemsSource = found;
                _lines.SelectedIndex = Math.Max(0, words.Length == 0 ? Array.FindIndex(found, entry => entry.Chosen) : 0);
                if (found.Length > 0) _lines.ScrollIntoView(_lines.SelectedItem);
                _lines.Visibility = found.Length > 0 ? Visibility.Visible : Visibility.Hidden;
                _none.Visibility = found.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            }

            void FocusLine()
            {
                if (_lines.SelectedItem == null) return;
                _lines.ScrollIntoView(_lines.SelectedItem);
                UpdateLayout();
                (_lines.ItemContainerGenerator.ContainerFromItem(_lines.SelectedItem) as ListBoxItem)?.Focus();
            }
        }

#if TESTS   // the developer copy only
        internal bool IsLong => _entries != null;

        /// <summary>The list opened as a click on the button does: its card, the search field and the lines in it.</summary>
        internal (FrameworkElement Card, SearchBox Search, ListBox Lines) OpenForTest()
        {
            _face.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            return (_card, (SearchBox)_long.Children[0], (ListBox)((Grid)_long.Children[1]).Children[0]);
        }

        internal bool IsOpenForTest => _popup.IsOpen;
#endif
    }
}
