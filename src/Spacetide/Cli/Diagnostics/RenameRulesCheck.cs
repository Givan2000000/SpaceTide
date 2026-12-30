using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;
using PartKind = Spacetide.Core.Organize.Organizer.CompiledTemplate.PartKind;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        void DragRulesToList(bool cancel, bool previewOnly = false)
        {
            var handles = Panes.Children.OfType<Thumb>().Where(t => !(t is GridSplitter)).ToArray();
            var rules = handles.Single(t => Equals(t.Tag, Words.Get("Rename rules")));
            var list = handles.Single(t => Equals(t.Tag, Words.Get("File list")));
            var delta = list.TranslatePoint(new Point(), rules);
            rules.RaiseEvent(new DragStartedEventArgs(10, 10));
            rules.RaiseEvent(new DragDeltaEventArgs(delta.X, delta.Y));
            if (!previewOnly) rules.RaiseEvent(new DragCompletedEventArgs(delta.X, delta.Y, cancel));
        }

        // --view rename --action "|rules-check" exercises the real list, editor and controls without touching disk.
        async Task<bool> CheckRuleEditor()
        {
            bool passed = true;
            void Check(bool condition, string what)
            {
                RenderReport.Add((condition ? "PASS " : "FAIL ") + what);
                passed &= condition;
            }
            async Task Layout()
            {
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }
            void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            ListBoxItem Selected() => RuleList.ItemContainerGenerator.ContainerFromIndex(RuleList.SelectedIndex) as ListBoxItem;
            bool InView()
            {
                var row = Selected();
                if (row == null || !row.IsVisible) return false;
                double top = row.TranslatePoint(new Point(), RuleList).Y;
                return top >= -1 && top + row.ActualHeight <= RuleList.ActualHeight + 1;
            }

            await Layout();
            Check(!RuleDetails.IsVisible && ExampleName.Text.Length == 0 && EmptyPreview.IsVisible && AddBtn.IsVisible, "no default rule or sample, and the empty list offers to add files");
            // Selecting an empty folder's heading and asking for its menu used to ask for the first file.
            var empty = new AddedFolder(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Empty"), FolderUse.Files);
            SetList(RenameList.Empty.AddedWithFolders(0, new[] { empty }, default), sameFiles: false);
            await Layout();
            List.Pick(0, 0);
            var headings = RowMenu().Items.OfType<MenuItem>().ToArray();
            Check(_rows.Count == 1 && !_rows[0].IsName && List.PickedCount == 1 && !Picked().Any() &&
                headings.Any(item => Equals(item.Header, Words.Get("Clear list")) && item.IsEnabled) &&
                headings.Any(item => Equals(item.Header, Words.Get("Select all")) && !item.IsEnabled) &&
                !headings.Any(item => Equals(item.Header, Words.Get("Remove from list"))),
                "an empty folder heading offers list commands without acting on a file");
            SetList(RenameList.Empty, sameFiles: false);
            await Layout();
            var offered = StartRules.Children.OfType<Button>().ToArray();
            Check(StartHint.IsVisible && !RuleCard.IsVisible && offered.Length == Kinds.Length &&
                Kinds.All(k => offered.Count(o => Descend(o).OfType<TextBlock>().Any(s => s.Text == Words.Get(k.Name)) && Descend(o).OfType<TextBlock>().Any(s => s.Text == Words.Get(k.Tip))) == 1),
                "without rules each kind of rule is offered with what it does");
            Click(offered[3]);
            await Layout();
            Check(Rules.Count == 1 && Rules[0].Kind == RuleKind.Number && RuleDetails.IsVisible && !StartHint.IsVisible, "a kind picked there becomes the first rule, open");
            Click(ClearRules);
            await Layout();
            string Why(params Rule[] rules) => ExplainReads(RuleSet.Compile(rules));
            string date = Why(new Rule(RuleKind.Name) { Text = "{artist}", On = false }, new Rule(RuleKind.Name) { Text = "{taken:yyyy}" });
            string music = Why(new Rule(RuleKind.Name) { Text = "{artist} {album}" }, new Rule(RuleKind.Name) { Text = "{track}" });
            string Taken(int rule) => string.Format(Words.Get("Rule {0} needs the date taken, which is stored inside each photo or video."), rule)
                + " " + Words.Get("Windows date modified is available without opening files.");
            Check(date == Taken(2) && !date.Contains("artist") &&
                Why(new Rule(RuleKind.Name) { Text = "{{taken}} {date} {number}" }) == "" &&
                Why(new Rule(RuleKind.Date) { Of = DateOf.Taken }) == Taken(1) &&
                music == string.Format(Words.Get("Rules {0} need tags stored inside files ({1})."), "1, 2", "artist, album, track number")
                    + " " + Words.Get("Windows doesn’t include these in the folder listing."),
                "read explanations name the active rules, fields and sources, ignoring escaped braces and Windows dates");
            double beforeGuide = ActualWidth;
            Click(RuleGuide);
            await Layout();
            var guide = _main.GuideCard.Child as GuidePane;
            Check(ActualWidth == beforeGuide && _main.GuideCard.ActualHeight < ActualHeight, "the guide floats over the page without changing its width");
            Check(guide?.IsVisible == true && RulesPane.IsVisible && RuleGuide.IsVisible && RuleGuide.IsChecked == true, "the guide opens in this window, beside the rules, and its button stays pressed");
            Check(guide.Topics.Select(topic => (string)topic.Header).SequenceEqual(new[] { "Overview", "Rename rules", "Variables", "File dates" }.Select(name => Words.Get(name))), "the guide has its four topics");
            Check(guide.Topics.Select(topic => topic.IsExpanded).SequenceEqual(new[] { true, false, false, false }), "the first topic is open");
            foreach (var topic in guide.Topics)
            {
                topic.IsExpanded = true;
                await Layout();
                Check(((FrameworkElement)topic.Content).IsVisible, "the guide opens " + topic.Header);
            }
            var words = Descend(guide).OfType<TextBlock>().Select(s => s.Text).ToArray();
            Check(Kinds.All(k => words.Contains(Words.Get(k.Name))) && words.Contains("Trip {date modified} {number:3}") &&
                Enum.GetValues(typeof(PartKind)).Cast<PartKind>().Where(k => k != PartKind.Literal).All(k => words.Contains("{" + Variable(k).Token + "}")),
                "guide includes each rule, the template and every variable");
            Button Use(string action, string name) => Descend(guide).OfType<Button>().Single(b =>
                System.Windows.Automation.AutomationProperties.GetName(b) == Words.Get(action) + " " + name);
            Click(Use("Insert", "{number}"));
            Click(Use("Insert", "{folder}"));
            await Layout();
            Check(Rules.Count == 1 && Rules[0].Kind == RuleKind.Name && Rules[0].Text == "{number}{folder}", "a variable clicked in the guide goes into the Build whole name rule, which is added when there is none");
            Click(Use("Use", "Trip {date modified} {number:3}"));
            Check(Rules.Count == 1 && Rules[0].Text == "Trip {date modified} {number:3}", "the template clicked there becomes the whole new name");
            Click(Use("Add", Words.Get("Tidy up")));
            Check(Rules.Count == 2 && Rules[1].Kind == RuleKind.Tidy, "a rule clicked in the guide is added");
            Click(ClearRules);
            Click(RuleGuide);
            await Layout();
            Check(!guide.IsVisible && RuleGuide.IsChecked == false, "the same button closes the guide again");
            // Rules of one kind are told apart by what each does: the example of what it gives has only the rest of the line.
            foreach (double room in new[] { 500d, 240d, 90d })
            {
                var does = new TextBlock { Text = "[Windows date modified] [Containing folder]", TextTrimming = TextTrimming.CharacterEllipsis };
                var gives = new TextBlock();
                NameDiff.Compare("IMG_0001.jpg", "2024-07-15 Summer in the mountains.jpg", out _, out var added);
                DiffText.SetLine(gives, new NameLine { Parts = added, KeepInView = true, Ink = "Text" });
                var line = new TwoTexts { Children = { does, gives } };
                line.Measure(new Size(5000, 20));
                double wants = does.DesiredSize.Width;
                line.Measure(new Size(room, 20));
                line.Arrange(new Rect(0, 0, room, 20));
                Check((room > wants ? Math.Abs(does.DesiredSize.Width - wants) < 1 : does.DesiredSize.Width > room - 15) && (gives.Opacity == 0) == (room - does.DesiredSize.Width < 48),
                    $"in {room:0} units a rule says what it does in {does.DesiredSize.Width:0} of the {wants:0} it needs, before its example (seen: {gives.Opacity})");
            }
            foreach (var button in new[] { AddStep, Presets })
            {
                Click(button);
                var open = button.ContextMenu;
                Click(button);
                await Layout();
                Check(!open.IsOpen && button.ContextMenu == open && button.ClickMode == ClickMode.Press, button.Name + " closes on the second press");
            }

            Rules.Clear();
            for (int i = 0; i < 200; i++)
                Rules.Add(new Rule(RuleKind.Replace) { Text = $"text-{i}", With = "test" });
            var last = new Rule(RuleKind.Add) { Text = "Trip " };
            Rules.Add(last);
            BuildRules(Rules.Count - 1, focus: true);
            RulesChanged();
            await Layout();
            Check(AddStep.IsVisible && AddStep.TranslatePoint(new Point(0, AddStep.ActualHeight), RulesPane).Y <= RulesPane.ActualHeight && EmptyPreview.IsVisible,
                "201 rules scroll in their list and Add a rule stays in view");
            int realized = Descend(RuleList).OfType<ListBoxItem>().Count();
            Check(realized > 0 && realized < 40 && InView() && !Later.IsEnabled && Earlier.IsEnabled,
                $"{realized} of {Rules.Count} rule rows created, last rule in view with correct move actions");
            var box = FirstBox(EditorFields);
            Check(box?.Text == "Trip " && box.IsKeyboardFocused, "new rule has editing focus");
            Check(Descend(Selected()).Contains(box) && Descend(Selected()).Contains(RemoveRule), "a rule's settings and tools stand in its own row");
            Click(Earlier);
            await Layout();
            Check(Rules[199] == last && RuleList.SelectedIndex == 199 && InView() && FirstBox(EditorFields) == box,
                "moving keeps the same rule and editor in view");
            Click(CopyRule);
            await Layout();
            var copy = Rules[200];
            Check(copy != last && copy.Text == last.Text && _editing == copy && InView(), "duplicate is selected directly after its source");
            FirstBox(EditorFields).Text = "Photo ";
            Check(last.Text == "Trip " && copy.Text == "Photo " && ((RuleItem)RuleList.SelectedItem).Explanation.Contains("Photo Trip "),
                "editing a copy preserves its source and shows the cumulative result");

            CheckBox Switch() => Descend(Selected()).OfType<CheckBox>().First(c => c.DataContext == RuleList.SelectedItem && c.Content == null);
            Switch().SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            Click(Switch());
            Check(!copy.On && ((RuleItem)RuleList.SelectedItem).Explanation == Words.Get("Off"), "the check box pauses a rule without losing its settings");
            MoveRule(0);
            await Layout();
            Check(InView() && !Earlier.IsEnabled && Later.IsEnabled && Rules[0] == copy &&
                Switch().IsChecked == false, "first rule remains off after scrolling and recycling");
            Click(RemoveRule);
            await Layout();
            Check(!Rules.Contains(copy) && _editing == Rules[0] && InView(), "removal selects the adjacent rule");
            var find = (SearchBox)FirstBox(EditorFields);
            find.RegexEnabled = true;
            find.Text = "[";
            SelectRule(200);
            await Layout();
            Check(FixRule.IsVisible && _shown.ProblemRule == 0 && !RenameBtn.IsEnabled, "invalid rule is identified even offscreen");
            Click(FixRule);
            await Layout();
            Check(InView() && _editing == Rules[0] && FirstBox(EditorFields).Text == "[", "fix link reveals and focuses the invalid rule");
            FirstBox(EditorFields).Text = "IMG_";
            await Layout();
            // Esc closes the open rule, and a click on its name opens and closes it
            var kept = Rules[0];
            UIElement inRule = FirstBox(EditorFields);
            inRule.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(inRule), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            await Layout();
            Check(!RuleDetails.IsVisible && RuleList.SelectedIndex < 0 && Rules[0] == kept && ClearRules.IsVisible && !FixRule.IsVisible, "Esc in a rule closes it and keeps it");
            RuleList.SelectedIndex = 1;
            await Layout();
            Check(RuleDetails.IsVisible && _editing == Rules[1] && InView(), "a rule opens when it is chosen");
            void Mouse_(RoutedEvent what) => ((UIElement)RuleList.ItemTemplate.FindName("Head", (FrameworkElement)VisualTreeHelper.GetChild(Selected(), 0))).RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = what });
            Mouse_(Mouse.PreviewMouseDownEvent);
            Mouse_(Mouse.MouseUpEvent);
            await Layout();
            Check(!RuleDetails.IsVisible && RuleList.SelectedIndex < 0, "a click on the open rule closes it");
            Click(ClearRules);
            await Layout();
            Check(RuleList.Items.Count == 0 && !RuleDetails.IsVisible && !ClearRules.IsVisible, "clear removes the editor and all rules");
            var preset = PresetMenu(Presets).Items.OfType<MenuItem>().SelectMany(m => m.Items.OfType<MenuItem>()).Single(m => Equals(m.Header, Words.Get("Web friendly")));
            preset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Layout();
            Check(RuleList.Items.Count == 3 && RuleList.SelectedIndex == 0 && InView() && Rules[2].Kind == RuleKind.Extension,
                "a multi-rule preset opens on the first added rule");
            void Confirm(Window owner, string action)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var prompt = owner.OwnedWindows.OfType<Window>().Single(w => w.Title == Words.Get(action + "?"));
                    Click(Descend(prompt).OfType<Button>().Single(b => Equals(b.Content, Words.Get(action))));
                }), DispatcherPriority.ApplicationIdle);
            }
            void Save(string name, bool one)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = _main.OwnedWindows.OfType<Window>().Single(w => w.Title == Words.Get("Save rename preset"));
                    var field = Descend(dialog).OfType<TextBox>().Single();
                    var save = Descend(dialog).OfType<Button>().Single(b => Equals(b.Content, Words.Get("Save preset")));
                    Check(!save.IsEnabled, "a preset needs a name");
                    field.Text = name;
                    if (one) Descend(dialog).OfType<RadioButton>().Last().IsChecked = true;
                    if (Settings.Current.RenamePresets.ContainsKey(name)) Confirm(dialog, "Replace preset");
                    Click(save);
                }), DispatcherPriority.ApplicationIdle);
                Click(SaveRules);
            }
            if (Settings.Current.RenamePresets.Count != 0)
                throw new InvalidOperationException("The preset check needs empty test settings.");
            Save("Cleanup set", false);
            Save("One pattern", true);
            Click(ClearRules);
            var single = RuleMenu().Items.OfType<MenuItem>().Single(m => Equals(m.Header, Words.Get("My rules")));
            single.Items.OfType<MenuItem>().Single().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(Rules.Count == 1 && Rules[0].Pattern, "a custom rule is available from Add a rule");
            await Layout();
            var saved = PresetMenu(Presets).Items.OfType<MenuItem>().Single(m => Equals(m.Header, Words.Get("My presets")));
            saved.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Cleanup set")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(Rules.Count == 4 && Rules[1] != Rules[0] && Rules[1].Text == Rules[0].Text && Rules[3].Kind == RuleKind.Extension,
                "a saved sequence appends independent copies in order");
            Save("CLEANUP SET", false);
            Check(Settings.Current.RenamePresets.Count == 2 && Settings.Current.RenamePresets["Cleanup set"].Count == 4,
                "confirming replacement updates one preset regardless of casing");
            var remove = PresetMenu(Presets).Items.OfType<MenuItem>().Single(m => Equals(m.Header, Words.Get("Delete preset…")));
            foreach (var entry in remove.Items.OfType<MenuItem>().Where(m => (string)m.Header is "CLEANUP SET" or "One pattern"))
            {
                Confirm(_main, "Delete preset");
                entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            Check(Settings.Current.RenamePresets.Count == 0 && Rules.Count == 4, "deleting saved presets keeps the active rules");
            Click(ClearRules);
            AppendRules(new[] { new Rule(RuleKind.Name) { Text = "{track} {artist} - {title}" },
                new Rule(RuleKind.Remove), new Rule(RuleKind.Replace) { Text = "_", With = " " } });
            SelectRule(2);
            await Layout();
            // the sample photo has no track number: the rule does not match it, as any rule that finds nothing to change,
            // and the rules after it still run on its name
            var track = (RuleItem)RuleList.Items[0];
            Check(!FixRule.IsVisible && !RuleProblem.IsVisible && track.Result.Note == Words.Get("No change") && !track.Problem &&
                track.Explanation == string.Format(Words.Get("No change: {0}"), Words.Get("Missing track number")) &&
                ((RuleItem)RuleList.Items[2]).Explanation != null && !((RuleItem)RuleList.Items[2]).Explanation.Contains(string.Format(Words.Get("Waits for rule {0}"), 1)) &&
                ExampleName.Text != Words.Get("Preview paused"),
                $"a missing tag is no error: that rule leaves the name as it is and the later rules run ({track.Explanation}; {((RuleItem)RuleList.Items[2]).Explanation})");
            SelectRule(0);
            await Layout();
            var variables = Descend(EditorFields).OfType<Button>().Single(b => Equals(b.Content, Words.Get("Insert variable")));
            Click(variables);
            var popup = variables.ContextMenu;
            Click(variables);
            Check(variables.ContextMenu == popup && !popup.IsOpen, "Insert variable closes on the second press");
            var template = FirstBox(EditorFields);
            template.Text = "{date} {n:3}";
            await Layout();
            Check(VariableGuide.IsVisible && VariableGuide.Text.Contains(Words.Get("Windows date modified")) &&
                VariableGuide.Text.Contains("2024-07-15") && VariableGuide.Text.Contains(Words.Get("Number in list order")) &&
                VariableGuide.Text.Contains("001"), "variable guide decodes the date source and actual formatted list number");
            template.Select(0, 6);
            Click(variables);
            var choices = variables.ContextMenu.Items.OfType<MenuItem>().ToList();
            var created = choices.Single(x => Equals(x.Header, Words.Get("Windows date created")));
            var formats = choices.Single(x => Equals(x.Header, Words.Get("Date, time and number formats")));
            Check(created.InputGestureText.Contains("{date created}") && created.InputGestureText.Contains("2024-07-16") &&
                formats.Items.OfType<MenuItem>().Any(m => m.InputGestureText.Contains("{date taken:yyyy-MM-dd HH.mm.ss}")),
                "picker shows sources and examples, including a ready-made date and time");
            variables.ContextMenu.IsOpen = false;
            created.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Layout();
            Check(template.Text == "{date created} {n:3}" && template.CaretIndex == 14 && VariableGuide.Text.Contains(Words.Get("Windows date created")),
                "choosing a variable replaces the selected field and explains the new source");
            template.Text = "{taken:yyyy-MM-dd HH.mm.ss}";
            await Layout();
            Check(VariableGuide.Text.Contains(Words.Get("EXIF date taken (original)")) && VariableGuide.Text.Contains("2024-07-15 14.32.07"),
                "the date taken example names EXIF and shows the time");
            async Task TypePrefix(string text, int caret = -1)
            {
                template.Focus();
                template.Text = text;
                template.Select(caret < 0 ? text.Length : caret, 0);
                await Layout();
            }
            void Press(Key key) => template.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(template), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            await TypePrefix("Trip {dat");
            var matches = _suggestions.Choices;
            Check(_suggestions.Popup.IsOpen && matches.Items.Count == 4 &&
                (string)((ListBoxItem)matches.SelectedItem).Tag == "{date modified}", "typing a variable lists all date sources");
            Press(Key.Down);
            Press(Key.Enter);
            await Layout();
            Check(template.Text == "Trip {date created}" && template.IsKeyboardFocused && !_suggestions.Popup.IsOpen,
                "arrow and Enter complete the chosen variable in the editor");
            await TypePrefix("A {orig {number}", 7);
            Press(Key.Tab);
            Check(template.Text == "A {original name} {number}" && template.CaretIndex == 17,
                "Tab completes just the prefix and leaves the next variable intact");
            await TypePrefix("{date tak:yyyy} end", 9);
            Press(Key.Tab);
            Check(template.Text == "{date taken:yyyy} end", "editing a variable preserves its format and trailing words");
            await TypePrefix("{number:3");
            var match = (ListBoxItem)matches.Items[0];
            match.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                { RoutedEvent = PreviewMouseLeftButtonDownEvent });
            Check(template.Text == "{number:3}", "a click inserts the suggested number format");
            await TypePrefix("{date taken:yyyyM");
            Press(Key.Enter);
            Check(template.Text == "{date taken:yyyyMMdd}", "date format suggestions work after a colon");
            await TypePrefix("{abc");
            Check(_suggestions.Popup.IsOpen && matches.Items.Count == 0, "unknown prefixes show help without a false match");
            Press(Key.Escape);
            Check(!_suggestions.Popup.IsOpen && template.Text == "{abc", "Escape leaves partial text alone");
            await TypePrefix("Trip ");
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, template, "{"));
            await Layout();
            Check(template.Text == "Trip {" && _suggestions.Popup.IsOpen && !RuleProblem.IsVisible && !FixRule.IsVisible && !RenameBtn.IsEnabled,
                "a variable being written is not called a mistake yet, and nothing is renamed meanwhile");
            Press(Key.Escape);
            await Layout();
            Check(!_suggestions.Popup.IsOpen && RuleProblem.IsVisible && FixRule.IsVisible, "left without its }, it is");
            await TypePrefix("{{");
            Check(!_suggestions.Popup.IsOpen, "a literal brace does not open suggestions");
            FirstBox(EditorFields).Text = "{name}";
            await Layout();
            Check(!RuleProblem.IsVisible && ((RuleItem)RuleList.Items[2]).Explanation.Contains("MG "), "later rules run after correction");
            var alignment = Cli.TextAlignCheck.Find(this, "Rename rule sequence");
            Check(alignment.Count == 0, "rule and action alignment " + string.Join(", ", alignment));
            var divider = Panes.Children.OfType<GridSplitter>().Single();
            double start = RulesPane.ActualWidth;
            double available = Panes.ActualWidth - DividerSizes.Room(divider.Width) - Panes.LeastList;
            divider.RaiseEvent(new DragStartedEventArgs(0, 0));
            divider.RaiseEvent(new DragDeltaEventArgs(-60, 0));
            await Layout();
            divider.RaiseEvent(new DragCompletedEventArgs(-60, 0, false));
            await Layout();
            double wide = RulesPane.ActualWidth;
            Check(divider.IsVisible && wide > start && Math.Abs(wide - Math.Min(start + 60, available)) <= 2,
                $"the divider gives the rules more of the page up to the file list's minimum width ({start:F0} to {wide:F0})");
            Panes.SideOpen = false;
            await Layout();
            var edge = Panes.Children.OfType<PaneEdge>().Single();
            Check(!RulesPane.IsVisible && edge.IsVisible && edge.Pane == Words.Get("Rename rules"), "the rules can be put away, and leave a button with their name at the edge");
            Click(edge);
            await Layout();
            Check(RulesPane.IsVisible && !edge.IsVisible && Math.Abs(RulesPane.ActualWidth - wide) <= 2, "they come back as wide as they were");
            void OpenAgain(string what, bool rulesFirst)
            {
                var again = new RenameView(_main);
                var room = new Size(ActualWidth, ActualHeight);
                again.Measure(room);
                again.Arrange(new Rect(room));
                again.UpdateLayout();
                Check(again.Panes.SideOpen && again.RuleList.Items.Count == Rules.Count && Math.Abs(again.RulesPane.ActualWidth - wide) <= 2 &&
                    RulesFirst(again) == rulesFirst, $"{what} ({again.RulesPane.ActualWidth:F0} wide)");
                again.Detach();
            }
            bool RulesFirst(RenameView page) => page.RulesPane.TranslatePoint(new Point(), page.Panes).X < page.List.TranslatePoint(new Point(), page.Panes).X;
            OpenAgain("the page opens again with the same rules beside its list, as wide as they were", rulesFirst: false);

            // Arrange layout: the rules can stand on the other side of the list
            Check(_main.CanArrange && !Panes.Children.OfType<Thumb>().Any(t => t != divider), "the panes stay put outside Arrange layout");
            MainWindow.Pick(_main.BuildViewMenu(), "Arrange layout");
            await Layout();
            var current = RuleList.SelectedItem;
            DragRulesToList(true, previewOnly: true);
            await Layout();
            string swap = string.Format(Words.Get("Release to swap {0} and {1}"), Words.Get("Rename rules"), Words.Get("File list"));
            Check(_main.ArrangeHint.Text == swap && Panes.Children.OfType<Canvas>().Any() && !RulesFirst(this), "the drag previews the swap while the live panes stay in place");
            Panes.Children.OfType<Thumb>().Single(t => Equals(t.Tag, Words.Get("Rename rules"))).RaiseEvent(new DragCompletedEventArgs(0, 0, true));
            await Layout();
            Check(!Panes.Children.OfType<Canvas>().Any() && _main.ArrangeHint.Text == MainWindow.ArrangeInstructions && !RulesFirst(this),
                "canceling removes the drag preview and leaves the rules after the list");
            DragRulesToList(false);
            await Layout();
            Check(RulesFirst(this) && RuleList.SelectedItem == current && Math.Abs(RulesPane.ActualWidth - wide) <= 2, "dragging the rules to the list swaps them and keeps their width and what is open");
            OpenAgain("Rename opens again with the rules first", rulesFirst: true);
            Click(_main.ResetArrangement);
            Click(_main.FinishArrangement);
            await Layout();
            Check(!RulesFirst(this) && !_main.Arranging && Math.Abs(RulesPane.ActualWidth - start) <= 2, "Reset layout restores the order and the widths");

            // where one button gives its place to another, a double click presses only the first
            bool Pressed(Button b, int click)
            {
                var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = PreviewMouseLeftButtonDownEvent };
                typeof(MouseButtonEventArgs).GetProperty("ClickCount").SetValue(press, click);
                b.RaiseEvent(press);
                return !press.Handled;
            }
            Button one = new Button { Content = "Stop" }, other = new Button { Content = "Rename the other 2 files…" };
            Check(Pressed(one, 1) && Pressed(one, 2) && Pressed(one, 1) && !Pressed(other, 2) && Pressed(other, 1), "a double click on a button does not press the one that took its place");
            RenderReport.Add(passed ? "RENAME RULES PASSED" : "RENAME RULES FAILED");
            return passed;
        }
    }
}
