using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What the two windows that choose drives, folders and files share (<see cref="Places"/> and
    /// <see cref="FindFilesDialog"/>): the filter over the whole width under the title, a line for what went wrong, the foot
    /// with what is chosen, the way to clear it and the one button, and the keys. The lists stand between, as its last child.
    /// </summary>
    public sealed class PickFrame : DockPanel
    {
        internal readonly SearchBox Filter = new SearchBox
        {
            VerticalAlignment = VerticalAlignment.Center, Tag = SearchBox.OfFiles,
            ToolTip = Words.Get("Shows what matches in the open folder and in every folder below it. You can also paste a full path."),
        };
        internal readonly Button Done = new Button { MinWidth = 120, MinHeight = 32, Margin = V.Space(left: 2), IsDefault = true };
        internal readonly Button Clear = new Button { Margin = V.Space(right: 12) };
        readonly TextBlock _total = Line("Text"), _note = Line("Text2");
        readonly TextBlock _trouble = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, MaxHeight = 70, Margin = new Thickness(0, 0, 12, 8), Visibility = Visibility.Collapsed };
        readonly DockPanel _finder = new DockPanel { Margin = V.Space(left: 8, right: 9, bottom: 8) };
        readonly Grid _top = new Grid();
        Window _window;
        Action<string[]> _take;
        ListView _list;

        public PickFrame()
        {
            Background = System.Windows.Media.Brushes.Transparent;
            _finder.Children.Add(Filter);
            _top.Children.Add(_finder);
            var head = new Border { BorderThickness = new Thickness(0, 0, 0, Pane.Line), Child = _top };
            head.SetResourceReference(Border.BorderBrushProperty, "SectionLine");
            SetDock(head, Dock.Top);
            Children.Add(head);
            _total.FontWeight = FontWeights.SemiBold;
            _total.Margin = V.Space(right: 12);
            _total.MaxWidth = 420;   // (a long name leaves room for what stands after it)
            AutomationProperties.SetLiveSetting(_total, AutomationLiveSetting.Polite);
            _note.Margin = V.Space(right: 12);
            Done.Style = V.StyleOf("Primary");
            Clear.Style = V.StyleOf("Chip");
            Clear.Content = Words.Get("Clear");
            Clear.ToolTip = Words.Get("Clear the current selection");
            AutomationProperties.SetName(Clear, Words.Get("Clear selection"));
            SetDock(Done, Dock.Right);
            var foot = new Border { Style = V.StyleOf("PopFoot"), Padding = new Thickness(21, 8, 9, 8), Child = new DockPanel { Children = { _trouble, Done, _total, Clear, _note } } };
            SetDock(_trouble, Dock.Top);
            SetDock(foot, Dock.Bottom);
            Children.Add(foot);
            _trouble.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = _trouble });
            AutomationProperties.SetLiveSetting(_trouble, AutomationLiveSetting.Assertive);
            Filter.PreviewKeyDown += FilterKey;
            Filter.FilterChanged += (s, e) => Say(null);   // (what was wrong was about what stood in it before)
            Loaded += (s, e) => Begin();
            // (a button that goes with its click, such as Stop or Clear, would take the keyboard with it)
            AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { if (e.OriginalSource is Button { IsVisible: false }) Begin(); }));
        }

        static TextBlock Line(string ink)
        {
            var line = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            line.SetResourceReference(TextBlock.ForegroundProperty, ink);
            line.SetBinding(ToolTipProperty, new Binding(nameof(TextBlock.Text)) { Source = line });
            return line;
        }

        /// <summary>What is chosen, in words; the chosen in full for its tip.</summary>
        internal void ShowTotal(string total, string tip = null)
        {
            _total.Text = total;
            _total.Visibility = total.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _total.ToolTip = tip ?? total;
        }

        internal string Total => _total.Text;
        /// <summary>What else is worth knowing before the button is pressed.</summary>
        internal string Note { get => _note.Text; set => _note.Text = value; }

        /// <summary>What narrows the list besides the words, at the end of their row.</summary>
        public FrameworkElement Beside
        {
            set
            {
                SetDock(value, Dock.Right);
                value.Margin = V.Space(left: 8);
                _finder.Children.Insert(0, value);
            }
        }

        /// <param name="list">The list that shows what the filter finds: the keys go on into it.</param>
        /// <param name="take">Takes full paths, pasted anywhere in the window or typed whole into the filter.</param>
        /// <param name="filters">False where there is nothing to look through: neither the filter nor its keys are there.</param>
        internal void Attach(Window window, ListView list, Action<string[]> take, bool filters = true)
        {
            (_window, _list, _take) = (window, list, take);
            var bar = Loading.BarFor(window);
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            _top.Children.Add(bar);
            if (!filters) _top.Children.Remove(_finder);
            window.PreviewKeyDown += WindowKey;
            window.PreviewTextInput += Typed;
        }

        bool Filters => _finder.IsVisible && IsEnabled;

        internal void Say(string trouble)
        {
            _trouble.Text = trouble ?? "";
            _trouble.Visibility = trouble == null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>Other rows for the list: what is shown stays where it is, and the row with the keyboard keeps it. Only a click on
        /// a heading goes to the first of its order.</summary>
        internal void Relist(System.Collections.IList rows, object selected)
        {
            var scroll = GridColumns.ScrollOf(_list);
            double at = GridColumns.Sorting == _list ? 0 : scroll?.VerticalOffset ?? 0;
            bool keys = _list.IsKeyboardFocusWithin;
            _list.ItemsSource = rows;
            _list.SelectedItem = selected;
            scroll?.ScrollToVerticalOffset(at);
            if (keys) FocusRow();   // (its row was made anew)
        }

        // The keyboard starts in the filter, so what is typed at once is looked for. Where there is none it starts in the list.
        void Begin()
        {
            if (Filters) Filter.Focus();
            else if (_list?.IsVisible == true)
            {
                if (_list.SelectedItem == null) _list.SelectedIndex = 0;
                FocusRow();
            }
        }

        /// <summary>Goes to a row, with a few of its neighbors in view.</summary>
        internal void ShowRow(int place)
        {
            _list.ScrollIntoView(_list.Items[Math.Min(_list.Items.Count - 1, place + 5)]);
            _list.ScrollIntoView(_list.Items[Math.Max(0, place - 5)]);
        }

        internal void FocusRow()
        {
            _list.UpdateLayout();
            if (_list.SelectedItem != null && _list.ItemContainerGenerator.ContainerFromItem(_list.SelectedItem) is UIElement row) row.Focus();
            else _list.Focus();
        }

        /// <summary>The full paths a text consists of, in lines or with semicolons between them; null when anything else is in it.</summary>
        internal static string[] PathsIn(string text)
        {
            var paths = ScanSet.ParsePaths(text);
            return paths.Count > 0 && paths.TrueForAll(path => path.Length > 2 && (path[1] == ':' && path[2] is '\\' or '/' || path.StartsWith(@"\\"))) ? paths.ToArray() : null;
        }

        void WindowKey(object sender, KeyEventArgs e)
        {
            if (!IsEnabled || !IsVisible) return;
            if (e.Key == Key.Escape && Filters && Filter.Text.Length > 0)
            {
                Filter.Clear();
                Filter.Focus();
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && Filters)
            {
                Filter.Focus();
                Filter.SelectAll();
            }
            else if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control || !Paste(V.ClipboardPaths(typing: true), V.ClipboardText())) return;
            e.Handled = true;
        }

        /// <summary>Copied files and folders, and copied paths, are taken wherever the keyboard is. Other text goes to the box being
        /// typed in, or to the filter when none is.</summary>
        internal bool Paste(string[] files, string text)
        {
            if (_take == null) return false;
            if ((files ?? PathsIn(text)) is string[] paths) _take(paths);
            else if (Filters && !string.IsNullOrEmpty(text) && !(Keyboard.FocusedElement is TextBoxBase)) Type(text);
            else return false;
            return true;
        }

        void Type(string text)
        {
            Filter.Focus();
            Filter.AppendText(text);
            Filter.CaretIndex = Filter.Text.Length;
        }

        // Letters typed anywhere in the window go to the filter.
        void Typed(object sender, TextCompositionEventArgs e)
        {
            if (!Filters || Keyboard.FocusedElement is TextBoxBase || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            e.Handled = true;
            Type(e.Text);
        }

        // A whole path is taken with Enter, also while Ctrl is still down from pasting it. Of words the list has the answer: Enter and
        // Down go on into it, and only Enter in an empty box, or in the list, is the button.
        void FilterKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Alt || e.Key is not (Key.Enter or Key.Down)) return;
            if (e.Key == Key.Enter && PathsIn(Filter.Text) is string[] paths) _take(paths);
            else if (e.Key == Key.Enter && Filter.Text.Length == 0) return;
            else if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = 0;
                _list.ScrollIntoView(_list.Items[0]);
                FocusRow();
            }
            e.Handled = true;
        }
    }
}
