using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A choice of several that is not the page's main one - the order of a list, the least size shown, the kind of
    /// file - as one button that says what it is and what is chosen ("Sort  Largest"), and opens the choices as a
    /// list, with the sign that is its Tag before it.  A page keeps one row of segments for its main switch; the others were more rows of them, every choice
    /// of every one on show at once.
    ///
    /// Radio choices close the list when picked. Checkboxes keep it open so several choices can be made together.
    /// </summary>
    [ContentProperty(nameof(Choices))]
    public sealed partial class Picker : ContentControl
    {
        readonly TextBlock _caption = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
        readonly TextBlock _value = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly StackPanel _list = new StackPanel { MinWidth = 150 };
        readonly Popup _popup;
        readonly Border _card;
        readonly ScrollViewer _scroll;
        readonly Button _face;
        bool _fit;       // the button is as wide as its longest choice needs
        bool _quiet;

        /// <summary>Other texts it is wide enough for: two pickers under each other are then equally wide.</summary>
        internal IEnumerable<string> Fits { get; set; } = Array.Empty<string>();

        /// <summary>What is chosen here, in a word or two: "Sort", "Kind".</summary>
        public string Caption
        {
            get => _caption.Text;
            set
            {
                _caption.Text = value ?? "";
                _caption.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        /// <summary>Only its words and the arrow, as the other tools of a page's rows are; otherwise it has the look of a field.</summary>
        public bool Quiet
        {
            set
            {
                _quiet = value;
                if (value) _face.SetResourceReference(StyleProperty, "Ghost");
                else _face.ClearValue(StyleProperty);
                if (value) _face.SetResourceReference(PaddingProperty, "GhostPadding");   // (as the menus beside it)
                else _face.Padding = new Thickness(12, 0, 11, 1);
            }
        }

        /// <summary>What a choice does, its tip, stands under its name in the list.  Such a picker is as wide as its chosen words.</summary>
        public bool Explained { get; set; }

        /// <summary>The choices, in the order of the list.</summary>
        public ObservableCollection<ToggleButton> Choices { get; } = new ObservableCollection<ToggleButton>();

        public Picker()
        {
            Focusable = false;
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Left;
            _caption.SetResourceReference(StyleProperty, "OwnInkCaption");
            _value.SetResourceReference(StyleProperty, "OwnInk");
            _caption.Visibility = Visibility.Collapsed;
            var sign = new Path();
            sign.SetResourceReference(StyleProperty, "CommandSign");
            sign.SetBinding(Path.DataProperty, new Binding(nameof(Tag)) { Source = this });
            var chevron = new Path();
            chevron.SetResourceReference(StyleProperty, "DropdownChevron");
            DockPanel.SetDock(chevron, Dock.Right);
            OneLine.SetDrop(_caption, 2);   // (where the room is short, both go before what is chosen is cut)
            OneLine.SetDrop(sign, 1);
            _face = new Button
            {
                // a button wider than its words has them at the left and the arrow at the right, as a field does
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 0, 11, 1),
                Content = new DockPanel { Children = { chevron, new OneLine { Gap = 0, Children = { sign, _caption, _value } } } },
            };
            _face.SetResourceReference(MinHeightProperty, "FieldHeight");
            _face.Click += (s, e) =>
            {
                if (!ButtonMenu.JustClosed(_face)) Open();
            };

            // the list: the look of the app's menus
            _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _card = new Plate { Padding = new Thickness(5), Child = _scroll, UseLayoutRounding = true };
            _card.SetResourceReference(StyleProperty, "PopCard");
            // the gap to the button as room above and below the list, as a menu has it (ButtonMenu.Open): the same when
            // the list opens over the button for want of room under it.  Room inside the popup's content, not a margin
            // on it: WPF puts that content's own box at the button, its margin left out.
            _popup = new MenuPopup
            {
                PlacementTarget = _face, StaysOpen = false, AllowsTransparency = true,
                Child = MenuPopup.Floating(_card),
            };
            _popup.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                _popup.IsOpen = false;
                _face.Focus();
                e.Handled = true;
            };
            Content = new Grid { Children = { _face, _popup } };
            Choices.CollectionChanged += ChoicesChanged;
        }

        void ChoicesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            void Detach(ToggleButton choice)
            {
                choice.Checked -= SelectionChanged;
                choice.Unchecked -= SelectionChanged;
                choice.Click -= ChoiceClicked;
            }
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (ToggleButton old in _list.Children) Detach(old);
                _list.Children.Clear();
            }
            if (e.OldItems != null)
                foreach (ToggleButton old in e.OldItems)
                {
                    Detach(old);
                    _list.Children.Remove(old);
                }
            if (e.NewItems != null)
            {
                int index = e.NewStartingIndex;
                foreach (ToggleButton choice in e.NewItems)
                {
                    choice.SetResourceReference(StyleProperty, choice is CheckBox ? "PickCheckRow" : "PickRow");
                    if (Explained)
                    {
                        // (its tip stands under its name: over the next choice it would only hide that)
                        choice.SetResourceReference(ContentTemplateProperty, "ExplainedChoice");
                        ToolTipService.SetIsEnabled(choice, false);
                    }
                    KeyboardNavigation.SetAcceptsReturn(choice, true);   // (Enter chooses, as Space does)
                    choice.Checked += SelectionChanged;
                    choice.Unchecked += SelectionChanged;
                    choice.Click += ChoiceClicked;
                    _list.Children.Insert(index++, choice);
                }
            }
            _fit = false;
            InvalidateMeasure();
            ShowChosen();
        }

        void SelectionChanged(object sender, RoutedEventArgs e) => ShowChosen();

        void ChoiceClicked(object sender, RoutedEventArgs e)
        {
            if (!(sender is RadioButton)) return;
            bool here = _card.IsKeyboardFocusWithin;   // (a choice may have put the keyboard somewhere itself)
            _popup.IsOpen = false;
            if (here) _face.Focus();
        }

        void ShowChosen()
        {
            string chosen = "";
            int count = 0;
            foreach (var choice in Choices)
                if (choice.IsChecked == true)
                {
                    chosen = choice.Content as string ?? "";
                    count++;
                }
            if (count > 1) chosen = SelectedCount(count);
            ShowValue(chosen);
        }

        internal void KeepValueWidth(double width)
        {
            _value.Width = width;
        }

        /// <summary>As wide as what is chosen, up to this many units.</summary>
        internal void ValueUpTo(double width)
        {
            KeepValueWidth(double.NaN);
            _value.MaxWidth = width;
        }

        internal double ValueWidth => _value.ActualWidth;

        /// <summary>What the button says is chosen: the choice, or how many when there are several.</summary>
        internal string Chosen => _value.Text;

        internal void ShowValue(string text, string description = null)
        {
            _value.Text = text;
            System.Windows.Automation.AutomationProperties.SetName(_face, (Caption + " " + (description ?? text)).Trim());
        }

        static string SelectedCount(int count) => string.Format(Words.Get("{0} selected"), count);

        /// <summary>The choices behind one entry of a menu.</summary>
        internal MenuItem AsMenu()
        {
            var group = new MenuItem { IsEnabled = IsEnabled, ToolTip = ToolTip };
            AddTo(group.Items, () => group.Header = string.IsNullOrEmpty(Caption) ? Chosen : Chosen.Length == 0 ? Caption : $"{Caption} ({Chosen})");
            return group;
        }

        /// <summary>The live choices as entries.  A pick does what a click on the choice itself does: a check box is turned over
        /// and the menu stays open for the next one, anything else is chosen and closes it.</summary>
        internal void AddTo(ItemCollection items, Action chosen = null)
        {
            var entries = new List<MenuItem>();
            void ShowChosen()
            {
                chosen?.Invoke();
                foreach (var entry in entries) entry.IsChecked = ((ToggleButton)entry.Tag).IsChecked == true;
            }
            foreach (var choice in Choices)
            {
                if (choice.Visibility != Visibility.Visible) continue;
                var entry = new MenuItem { Header = choice.Content, Tag = choice, IsEnabled = choice.IsEnabled,
                    IsCheckable = true, StaysOpenOnClick = choice is CheckBox, ToolTip = choice.ToolTip };
                entry.Click += (s, args) =>
                {
                    choice.IsChecked = !(choice is CheckBox) || choice.IsChecked != true;
                    choice.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    ShowChosen();
                };
                entries.Add(entry);
                items.Add(entry);
            }
            ShowChosen();
        }

        internal void Open()
        {
            if (_entries != null) { OpenLong(); return; }
            // as wide as its longest choice from the first time on, so the controls beside it stay where they are
            _list.MinWidth = Math.Max(150, _face.ActualWidth);
            _scroll.MaxHeight = Math.Max(120, MenuPopup.RoomFrom(_face) - 2 * ButtonMenu.Gap - 12);   // (12: the card's own edge)
            _popup.IsOpen = true;
            // the arrow keys then go through the choices, from the one that is chosen
            Dispatcher.BeginInvoke(new Action(() =>
            {
                (Choices.FirstOrDefault(choice => choice.IsChecked == true) ?? Choices.FirstOrDefault())?.Focus();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            if (!_fit && !_quiet) FitWidest();   // (words in a row: the arrow stands right after them)
            return base.MeasureOverride(constraint);
        }

        /// <summary>The button keeps the width of the longest choice: choosing another moves nothing beside it.</summary>
        void FitWidest()
        {
            _fit = true;
            if (_value.Text.Length == 0) ShowChosen();   // (a choice written in XAML is chosen before it has its words)
            if (Explained || _quiet || !double.IsNaN(_value.Width)) return;
            double widest = 0;
            var probe = new TextBlock { FontSize = _value.FontSize, FontWeight = _value.FontWeight, FontFamily = Reading.Font };
            TextOptions.SetTextFormattingMode(probe, Reading.Letters);   // as the window draws it: up to a tenth wider
            foreach (string text in Choices.Select(choice => choice.Content as string ?? "").Concat(Fits))
            {
                probe.Text = text;
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widest = Math.Max(widest, probe.DesiredSize.Width);
            }
            int checks = Choices.Count(choice => choice is CheckBox);
            if (checks > 1)
            {
                probe.Text = SelectedCount(checks);
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widest = Math.Max(widest, probe.DesiredSize.Width);
            }
            if (_entries != null) KeepValueWidth(Math.Ceiling(widest));
            else _value.MinWidth = Math.Ceiling(widest);
        }

#if TESTS   // the developer copy only
        /// <summary>A choice picked the way a click on the button and then on its line in the list picks it; says how
        /// that went, or null when this picker has no such choice.</summary>
        internal string PickForTest(string label) => PickForTest(label, out _);

        internal string PickForTest(string label, out bool passed)
        {
            passed = false;
            ToggleButton wanted = null;
            foreach (var choice in Choices)
                if ((choice.Content as string) == label) wanted = choice;
            if (wanted == null) return null;
            _face.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            bool opened = _popup.IsOpen;
            int checkedBefore = Choices.Count(choice => choice is CheckBox && choice.IsChecked == true);
            // (a click as the mouse makes it: the choice is taken, then its Click is raised)
            typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(wanted, null);
            int chosen = 0;
            foreach (var choice in Choices)
                if (choice.IsChecked == true) chosen++;
            passed = opened && wanted.IsChecked == true && (wanted is CheckBox
                ? _popup.IsOpen && chosen == checkedBefore + 1
                : !_popup.IsOpen && chosen == 1);
            return $"\"{Caption}\": the list opened: {opened}; \"{label}\" chosen: {wanted.IsChecked == true}, the only one: {chosen == 1}; " +
                   $"the list closed again: {!_popup.IsOpen}; the button says \"{_value.Text}\"";
        }
#endif

        /// <summary>A picker made in code, as <c>V.Segments</c> makes a row of segments: <paramref name="set"/> runs
        /// when another choice is picked.</summary>
        public static Picker Of<T>(string caption, string group, T current, Action<T> set, params (string Label, T Value)[] options)
        {
            var picker = new Picker { Caption = caption };
            foreach (var o in options)
            {
                var choice = new RadioButton { GroupName = group, Content = o.Label, IsChecked = Equals(o.Value, current) };
                var value = o.Value;
                choice.Checked += (s, e) => set(value);
                picker.Choices.Add(choice);
            }
            return picker;
        }
    }
}
