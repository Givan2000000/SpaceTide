using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The rules beside the list, in the order they run. One of them is open at a time and has its settings under it.
    public partial class RenameView
    {
        static readonly (RuleKind Kind, string Name, string Tip, string Icon)[] Kinds =
        {
            (RuleKind.Replace, "Replace", "Replace or remove text or a pattern", "IcSwap"),
            (RuleKind.Add, "Add text", "Before or after the name", "IcText"),
            (RuleKind.Remove, "Remove", "Characters from the start or end", "IcErase"),
            (RuleKind.Number, "Number", "In list order, or restart in each folder", "IcNumber"),
            (RuleKind.Date, "Date", "Changed, created or taken", "IcCalendar"),
            (RuleKind.Case, "Letter case", "lower, UPPER, Title or Sentence case", "IcCase"),
            (RuleKind.Extension, "Extension", "Change its case, or replace it", "IcShapes"),
            (RuleKind.Tidy, "Tidy up", "Dots, underscores, spaces and copy markers", "IcBroom"),
            (RuleKind.Name, "Build whole name", "Text, numbers, dates and file details", "IcTemplate"),
        };

        static string Purpose(RuleKind kind) => kind switch
        {
            RuleKind.Replace => Words.Get("Find part of a name and type its replacement. Leave the second box empty to remove the match."),
            RuleKind.Add => Words.Get("Keep the name and add the same text to every item. Include any spaces you want."),
            RuleKind.Remove => Words.Get("Trim a fixed number of characters. Removing the first 4 turns IMG_1234 into 1234."),
            RuleKind.Number => Words.Get("Add a sequence in list order. For 001, 002, 003, set Digits to 3."),
            RuleKind.Date => Words.Get("Keep the name and add a date. Choose its position and where the date comes from."),
            RuleKind.Case => Words.Get("Change capitalization. Title Case turns summer trip into Summer Trip."),
            RuleKind.Extension => Words.Get("Change the ending of a file name, such as .jpeg to .jpg. The file contents stay the same."),
            RuleKind.Tidy => Words.Get("Clean up names in one step. Copy of Summer_trip (2) becomes Summer trip."),
            _ => Words.Get("Type { for suggestions. Keep {name} to include the current name. Extensions stay.")
        };
        static int _segments;
        readonly OrderDrag _ruleOrder;
        Rule _editing;
        RuleItem _open, _openAtPress;

        // Without rules the page offers each kind with what it does.
        void OfferRules()
        {
            Grid.SetIsSharedSizeScope(StartRules, true);   // the names are as long as the language makes them; what they do starts at one place
            foreach (var (kind, name, tip, sign) in Kinds)
            {
                var icon = V.Icon(sign, 14, V.Res("Text2"));
                var what = V.Text(Words.Get(name), weight: FontWeights.SemiBold);
                var text = V.Text(Words.Get(tip), "Sub");
                var plus = V.Icon("IcPlus", 10, V.Res("Text2"));
                (text.TextWrapping, text.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);   // (rows of one height; the tip has all of it)
                icon.VerticalAlignment = what.VerticalAlignment = text.VerticalAlignment = plus.VerticalAlignment = VerticalAlignment.Center;
                icon.Margin = V.Space(right: 9);
                what.Margin = V.Space(right: 16);
                plus.Margin = V.Space(left: 12);
                var button = V.Button(null, (s, e) => AddRuleOf(kind));
                button.ToolTip = Words.Get(tip);
                Grid.SetColumn(text, 1);
                Grid.SetColumn(plus, 2);
                button.Content = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "Rule" }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } },
                    Children = { new DockPanel { Children = { icon, what } }, text, plus },
                };
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.MinHeight = 34;
                button.Margin = V.Space(bottom: 6);
                button.Padding = new Thickness(12, 4, 12, 5);
                AutomationProperties.SetName(button, Words.Get(name) + ". " + Words.Get(tip));
                StartRules.Children.Add(button);
            }
        }

        void AddRuleOf(RuleKind kind)
        {
            Rules.Add(new Rule(kind));
            BuildRules(Rules.Count - 1, focus: true);
            RulesChanged();
        }

        // Keep the virtualized list in place while inserting or moving a rule. Only the selected rule
        // needs controls, and moving it shouldn't discard the caret, selection or an unfinished edit.
        void BuildRules(int select = 0, bool focus = false)
        {
            while (RuleList.Items.Count > Rules.Count) RuleList.Items.RemoveAt(RuleList.Items.Count - 1);
            for (int i = 0; i < Rules.Count; i++)
            {
                if (i == RuleList.Items.Count) RuleList.Items.Add(new RuleItem(i + 1, Rules[i]));
                else ((RuleItem)RuleList.Items[i]).SetRule(Rules[i]);
            }
            ScrollViewer.SetCanContentScroll(RuleList, Rules.Count > 30);   // (rows made when seen: their height is a guess, and room is kept for a scroll bar a short list does not need)
            bool any = Rules.Count > 0;
            StartHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            RuleCard.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            SelectRule(Math.Min(select, Rules.Count - 1), focus);
            RefreshRuleCount();
        }

        void SelectRule(int index, bool focus = false)
        {
            RuleList.SelectedIndex = index;
            EditSelected();
            if (index < 0) return;
            RevealRule();
            if (focus) FocusRules();
        }

        // The settings can be higher than the last rule's. Wait for the list to have its new size.
        void RevealRule() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (RuleList.SelectedItem == null) return;
            RuleList.ScrollIntoView(RuleList.SelectedItem);
            RuleList.UpdateLayout();
            HostEditor();   // (a row made just now asks for its settings only later)
            (RuleList.ItemContainerGenerator.ContainerFromItem(RuleList.SelectedItem) as FrameworkElement)?.BringIntoView();   // the whole card, with its line
        }), DispatcherPriority.Loaded);

        void RuleList_SelectionChanged(object sender, SelectionChangedEventArgs e) => EditSelected();

        void EditSelected()
        {
            var item = RuleList.SelectedItem as RuleItem;
            if (_open != item)
            {
                _open?.SetOpen(false);
                _open = item;
                item?.SetOpen(true);
                HostEditor();
            }
            int index = RuleList.SelectedIndex;
            if (item == null || index >= Rules.Count)
            {
                _editing = null;
                _suggestions?.Close();
                _suggestions = null;
                EditorFields.Children.Clear();
                UpdateGuide();
                return;
            }
            Earlier.IsEnabled = index > 0;
            Later.IsEnabled = index < Rules.Count - 1;
            if (_editing == item.Rule) return;
            _suggestions?.Close();
            _suggestions = null;
            _template = null;
            _editing = item.Rule;
            RulePurpose.Text = Purpose(_editing.Kind);
            EditorFields.Children.Clear();
            Fill(EditorFields, _editing);
            AlignCaptions();
            UpdateGuide();
        }

        // Everything in the open rule begins at one edge, right of its longest caption in any language.
        void AlignCaptions()
        {
            var lines = EditorFields.Children.OfType<FormLine>().ToArray();
            double room = Math.Max(76, lines.Max(line => line.CaptionRoom()));
            foreach (var line in lines) line.Captions = room;
            GivesLabel.Width = ExampleLabel.Width = room;
            VariableGuide.Margin = new Thickness(room, 0, 0, 8);
            RuleProblem.Margin = new Thickness(room, 0, 0, 6);
        }

        // ------------------------------------------------------------------ the open rule: its tools and settings stand in its row

        // There is one set of them. They move to the row that is open, also when that row is made anew after scrolling.
        void HostEditor()
        {
            if (_open == null)
            {
                PageBar.Free(RuleTools);
                PageBar.Free(RuleDetails);
            }
            else if (RuleList.ItemContainerGenerator.ContainerFromItem(_open) is ListBoxItem row && VisualTreeHelper.GetChildrenCount(row) > 0 &&
                VisualTreeHelper.GetChild(row, 0) is ContentPresenter shown && RuleList.ItemTemplate.FindName("Body", shown) is ContentControl body)
            {
                Move(RuleTools, (ContentControl)RuleList.ItemTemplate.FindName("Tools", shown));
                Move(RuleDetails, body);
            }
        }

        static void Move(FrameworkElement part, ContentControl to)
        {
            if (to.Content == part) return;
            to.Content = PageBar.Free(part);
        }

        void RuleHead_Loaded(object sender, RoutedEventArgs e)
        {
            var head = (FrameworkElement)sender;
            if (!head.AllowDrop) _ruleOrder.Attach(head, () => RuleList.Items.IndexOf(head.DataContext));
            if (head.DataContext == _open) HostEditor();
        }

        void RuleList_Press(object sender, MouseButtonEventArgs e) => _openAtPress = _open;

        /// <summary>A click on a rule opens it, on the open one closes it.</summary>
        void RuleHead_Click(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext == _openAtPress) RuleList.SelectedIndex = -1;
        }

        // Keys used inside the settings are not the list's: it would open another rule.
        void RuleDetails_KeyDown(object sender, KeyEventArgs e)
        {
            bool back = e.Key == Key.Up || Reading.Along(e.Key) == Key.Left, on = e.Key == Key.Down || Reading.Along(e.Key) == Key.Right;
            if (e.OriginalSource is RadioButton choice && (back || on))
            {
                var next = choice.PredictFocus(back != Reading.FromRight ? FocusNavigationDirection.Left : FocusNavigationDirection.Right) as RadioButton;
                if (next?.GroupName == choice.GroupName)
                {
                    next.Focus();
                    next.IsChecked = true;
                }
            }
            if (back || on || e.Key == Key.Home || e.Key == Key.End || e.Key == Key.PageUp || e.Key == Key.PageDown) e.Handled = true;
        }

        void Rules_KeyDown(object sender, KeyEventArgs e)
        {
            if (_running || _done != null) return;
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && (e.OriginalSource is CheckBox || e.OriginalSource is RadioButton))
            {
                // Space sets a choice, so Enter does what it does everywhere on the page
                e.Handled = true;
                if (!e.Held()) DefaultAction(typing: false);
                return;
            }
            if (e.Key == Key.Escape && _open != null && !(e.OriginalSource is ComboBoxItem) && !(e.OriginalSource is ComboBox { IsDropDownOpen: true }))
            {
                // a suggestion list that is open closes first
                if (_suggestions?.Handle(Key.Escape) != true)
                {
                    int index = RuleList.SelectedIndex;
                    RuleList.SelectedIndex = -1;
                    (RuleList.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus();
                }
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Alt) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key != Key.Up && key != Key.Down) return;
            MoveRule(RuleList.SelectedIndex + (key == Key.Up ? -1 : 1));
            e.Handled = true;
        }

        // ------------------------------------------------------------------ what is done with the rules

        void AddStep_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(AddStep, RuleMenu);

        ContextMenu RuleMenu()
        {
            var menu = new ContextMenu();
            var page = new PageMenu(menu.Items);
            foreach (var (kind, name, tip, icon) in Kinds) page.Add(Words.Get(name), () => AddRuleOf(kind), icon, keys: Words.Get(tip));
            AddSavedRules(menu, singleOnly: true);
            return menu;
        }

        void Presets_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle((Button)sender, () => PresetMenu((Button)sender));

        void ClearRules_Click(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            Rules.Clear();
            BuildRules();
            RulesChanged();
        }

        void RuleSwitch_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox box || box.DataContext is not RuleItem item) return;
            item.Rule.On = box.IsChecked == true;
            item.Refresh();
            RefreshRuleCount();
            RulesChanged();
        }

        void RefreshRuleCount()
        {
            int on = Rules.Count(r => r.On);
            RuleCount.Text = _done != null && Rules.Count > 0 ? Words.Get("The rules used for this rename") : Rules.Count == 0 ? "" :
                on != Rules.Count ? string.Format(Words.Get("{0} of {1} on"), on, Rules.Count) : string.Format(Words.Get("{0} on"), on);
            RuleCount.Visibility = Rules.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Presets.Visibility = _done != null ? Visibility.Collapsed : Visibility.Visible;
        }

        void FixRule_Click(object sender, RoutedEventArgs e)
        {
            int index = _problemRule;
            if (index < 0 || index >= Rules.Count) return;
            Panes.SideOpen = true;
            SelectRule(index, focus: true);
        }

        void Earlier_Click(object sender, RoutedEventArgs e) =>
            MoveRule(Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 0 : RuleList.SelectedIndex - 1);

        void Later_Click(object sender, RoutedEventArgs e) =>
            MoveRule(Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? Rules.Count - 1 : RuleList.SelectedIndex + 1);

        void MoveRule(int to) => MoveRule(RuleList.SelectedIndex, to);

        void MoveRule(int from, int to)
        {
            if (from < 0 || to < 0 || to >= Rules.Count || from == to || _running) return;
            var open = _editing;
            var rule = Rules[from];
            Rules.RemoveAt(from);
            Rules.Insert(to, rule);
            BuildRules(open == null ? -1 : Rules.IndexOf(open));
            RulesChanged();
        }

        void CopyRule_Click(object sender, RoutedEventArgs e)
        {
            int index = RuleList.SelectedIndex;
            if (index < 0) return;
            Rules.Insert(index + 1, Rules[index].Copy());
            BuildRules(index + 1, focus: true);
            RulesChanged();
        }

        void RemoveRule_Click(object sender, RoutedEventArgs e)
        {
            int index = RuleList.SelectedIndex;
            if (index < 0) return;
            Rules.RemoveAt(index);
            BuildRules(index);
            RulesChanged();
        }

        // ------------------------------------------------------------------ the settings of a rule

        /// <summary>The settings of one rule, a line for each: what it is, then its field or choice.</summary>
        void Fill(StackPanel rows, Rule r)
        {
            void Line(params (TextBlock, FrameworkElement)[] parts) => rows.Children.Add(new FormLine(parts) { Margin = new Thickness(0, 0, 0, 6) });
            (TextBlock, FrameworkElement) Named(string label, FrameworkElement field)
            {
                field.VerticalAlignment = VerticalAlignment.Center;
                if (label == null) return (null, field);
                var caption = V.Text(label, "Sub");
                caption.VerticalAlignment = VerticalAlignment.Center;
                caption.Margin = new Thickness(0, 0, 0, 1);
                if (field is Control) AutomationProperties.SetLabeledBy(field, caption);
                return (caption, field);
            }
            TextBox Box(string text, string hint, Action<string> set, string tip = null, double width = double.NaN)
            {
                var b = new TextBox { Text = text ?? "", Width = width, Tag = hint, ToolTip = tip };
                b.TextChanged += (s, e) =>
                {
                    set(b.Text);
                    RulesChanged();
                };
                return b;
            }
            TextBox Number(int value, string hint, int fallback, int most, Action<int> set, string tip = null) =>
                Box(value == fallback && hint.Length > 0 ? "" : value.ToString(), hint, t => set(int.TryParse(t.Trim(), out int n) && n >= 0 && n <= most ? n : fallback), tip, 64);
            CheckBox Tick(string label, bool value, Action<bool> set, string tip)
            {
                var c = new CheckBox { Content = label, IsChecked = value, ToolTip = tip };
                c.Click += (s, e) =>
                {
                    set(c.IsChecked == true);
                    RulesChanged();
                };
                return c;
            }
            FrameworkElement Choice<T>(T current, Action<T> set, params (string Label, T Value)[] options)
            {
                var row = V.Segments("rename-rule-" + ++_segments, current, v =>
                {
                    set(v);
                    RulesChanged();
                }, options);
                return V.Folding((Panel)row.Child, row);
            }
            void Place() => Line(Named(Words.Get("Place"), Choice(r.AtEnd, v => r.AtEnd = v, (Words.Get("Before name"), false), (Words.Get("After name"), true))));

            switch (r.Kind)
            {
                case RuleKind.Replace:
                    var find = new SearchBox
                    {
                        Input = SearchBox.PatternInput.Replacement, Text = r.Text ?? "", Tag = Words.Get("Text to find"), ShowSearchTools = false, RegexEnabled = r.Pattern,
                        RegexToolTip = Words.Get("Match a regular expression. Parentheses capture groups. The preview highlights each group. " +
                                  "Use $1 or $2 for numbered groups, ${name} for a named group, and $& for the whole match. " +
                                  "Use \\U or \\L to change case until \\E, or \\u and \\l for just the next letter. " +
                                  "For example, ^(?<year>\\d{4})_(?<title>.+)$ with ${title} - ${year} changes 2026_Trip to Trip - 2026. " +
                                  ".NET patterns support lookarounds, backreferences and inline options such as (?-i:...). " +
                                  "You can also type /pattern/ to use a regular expression."),
                    };
                    find.FilterChanged += (s, e) =>
                    {
                        r.Text = find.Text;
                        r.Pattern = find.RegexEnabled;
                        RulesChanged();
                    };
                    var replacement = Box(r.With, Words.Get("Leave blank to remove"), t => r.With = t);
                    Line(Named(Words.Get("Find"), find));
                    Line(Named(Words.Get("with"), replacement));
                    AutomationProperties.SetName(find, Words.Get("Find text or pattern"));
                    AutomationProperties.SetName(replacement, Words.Get("Replacement text"));
                    Line(Named(null, Tick(Words.Get("Match case"), r.MatchCase, v => r.MatchCase = v, Words.Get("Find the text only with the same capitals"))),
                        Named(null, Tick(Words.Get("Include extension"), r.WholeName, v => r.WholeName = v, Words.Get("Include the extension when matching. For photo.jpeg, $ then matches the end of .jpeg."))),
                        Named(null, Tick(Words.Get("Keep spaces"), r.KeepSpaces, v => r.KeepSpaces = v, Words.Get("Keeps double spaces that are left over."))));
                    break;
                case RuleKind.Add:
                    Line(Named(Words.Get("Text"), Box(r.Text, Words.Get("Text to add"), t => r.Text = t)));
                    Place();
                    break;
                case RuleKind.Remove:
                    var count = Number(r.Count, "", 0, 255, v => r.Count = v);
                    count.HorizontalAlignment = HorizontalAlignment.Left;
                    Line(Named(Words.Get("Characters"), count));
                    Line(Named(Words.Get("From"), Choice(r.AtEnd, v => r.AtEnd = v, (Words.Get("Start"), false), (Words.Get("End"), true))));
                    break;
                case RuleKind.Number:
                    Place();
                    Line(Named(Words.Get("Start at"), Number(r.Start, "", 1, 9999999, v => r.Start = v)),
                        Named(Words.Get("Digits"), Number(r.Digits, Words.Alone(Words.Get("auto")), 0, 9, v => r.Digits = v, Words.Get("Enter 3 for 001. Leave blank to match the width of the last number."))),
                        Named(Words.Get("Separator"), Box(r.With, "", t => r.With = t, Words.Get("Text between the number and the name, such as a space or a dash."), 52)));
                    Line(Named(null, Tick(Words.Get("Start over in each folder"), r.PerFolder, v => r.PerFolder = v, Words.Get("Restart numbering in each folder"))));
                    break;
                case RuleKind.Date:
                    Line(Named(Words.Get("Date"), Choice(r.Of, v =>
                    {
                        r.Of = v;
                        UpdateGuide();
                    }, (Words.Get("Modified"), DateOf.Changed), (Words.Get("Created"), DateOf.Made), (Words.Get("Date taken"), DateOf.Taken))));
                    Place();
                    Line(Named(Words.Get("Format"), Box(r.Text, "yyyy-MM-dd", t => r.Text = t, Words.Get("yyyy-MM-dd gives 2024-07-15. yyyyMMdd HH.mm.ss gives 20240715 14.32.07. " +
                        "Date taken uses the date recorded in a photo or video. Files without that date keep their names."), 132)),
                        Named(Words.Get("Separator"), Box(r.With, "", t => r.With = t, Words.Get("Text between the date and the name."), 52)));
                    break;
                case RuleKind.Case:
                    Line(Named(Words.Get("Case"), Choice(r.Case, v => r.Case = v, (Words.Get("lower case"), CaseMode.Lower), (Words.Get("UPPER CASE"), CaseMode.Upper), (Words.Get("Title Case"), CaseMode.Title), (Words.Get("Sentence case"), CaseMode.Sentence))));
                    break;
                case RuleKind.Extension:
                    var source = Box(r.FromExtensions, Words.Get("Any extension"), t => r.FromExtensions = t,
                        Words.Get("Such as jpeg; jpe. Leave empty to change every file."), 132);
                    var target = Box(r.Text, Words.Get("e.g. jpg"), t => r.Text = t,
                        Words.Get("The new extension. This changes the filename only. It does not convert the file's contents."), 90);
                    void ShowFields() => rows.Children[1].Visibility = r.Case == CaseMode.Keep ? Visibility.Visible : Visibility.Collapsed;
                    Line(Named(Words.Get("Extension"), Choice(r.Case, v =>
                    {
                        r.Case = v;
                        ShowFields();
                    }, (Words.Get("Lowercase"), CaseMode.Lower), (Words.Get("Uppercase"), CaseMode.Upper), (Words.Get("Replace"), CaseMode.Keep))));
                    Line(Named(Words.Get("From"), source), Named(Words.Get("to"), target));
                    AutomationProperties.SetName(source, Words.Get("Extensions to replace"));
                    AutomationProperties.SetName(target, Words.Get("New extension"));
                    ShowFields();
                    break;
                case RuleKind.Tidy:
                    Line(Named(null, V.Text(Words.Get("Nothing to set."), "Sub")));
                    break;
                case RuleKind.Name:
                    _template = Box(r.Text, Words.Get("Type text or insert a variable"), t => r.Text = t, Words.Get("Type text and insert variables where you want their values. File extensions stay."));
                    Line(Named(Words.Get("Name"), _template));
                    AutomationProperties.SetName(_template, Words.Get("New name with variables"));
                    AutomationProperties.SetHelpText(_template, Words.Get("Select text to replace it or place the cursor where you want a variable. The extension is kept."));
                    _template.CaretIndex = _template.Text.Length;
                    _suggestions = new VariableSuggestions(_template, () =>
                    {
                        if (!_unfinished) return;
                        _unfinished = false;
                        Replan();
                    });
                    Line(Named(null, VariablePicker(_template)));
                    break;
            }
        }

        static bool Slashed(string text) => text?.Length > 2 && text[0] == '/' && text[text.Length - 1] == '/';
    }
}
