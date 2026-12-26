#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        async Task CheckTextCarets(string output)
        {
            var report = new List<string>();
            bool passed = true;
            ToggleButton RegexToggle(SearchBox box) => (ToggleButton)box.Template.FindName("PART_Regex", box);
            void CheckRegexLayout(SearchBox box, FrameworkElement group, IEnumerable<FrameworkElement> parts, string name)
            {
                var toggle = RegexToggle(box);
                Rect[] Positions() => parts.Append(toggle).Select(p => new Rect(p.TranslatePoint(new Point(), group), p.RenderSize)).ToArray();
                var before = Positions();
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                UpdateLayout();
                bool still = box.RegexEnabled && before.SequenceEqual(Positions());
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
                UpdateLayout();
                still &= !box.RegexEnabled && before.SequenceEqual(Positions());
                report.Add($"{name}: controls hold their positions when toggled {still}");
                passed &= still;
            }
            void Check(TextBox box)
            {
                box.Text = "";
                box.UpdateLayout();
                var hint = (TextBlock)box.Template.FindName("Hint", box);
                // All of it counted from the edge a line begins at.  On a page from right to left a Latin text turns its box or
                // hint over, and ends where an Arabic one begins.
                var page = (FrameworkElement)VisualTreeHelper.GetParent(box);
                Rect At(int index) => box.TransformToVisual(page).TransformBounds(box.GetRectFromCharacterIndex(index));
                double left = Area(box, page).Left;
                bool turned = hint.FlowDirection != page.FlowDirection;
                var place = Area(hint, page);
                double hintStart = place.Left + (turned ? hint.Padding.Right : hint.Padding.Left) - left, hintMiddle = place.Top + place.Height / 2;
                var empty = At(0);
                double caret = empty.Left - left;
                foreach (string text in Reading.FromRight ? new[] { "MiWi", "\u0633\u0644\u0627\u0645" } : new[] { "MiWi" })
                {
                    box.Text = text;
                    box.UpdateLayout();
                    double typed = Math.Min(At(0).Left, At(text.Length).Left) - left;
                    var first = box.GetRectFromCharacterIndex(0);
                    int middle = box.GetCharacterIndexFromPoint(new Point(box.GetRectFromCharacterIndex(2).X + 0.5, first.Top + first.Height / 2), true);
                    bool aligned = Math.Abs(caret - hintStart) <= 1 && Math.Abs(empty.Y + empty.Height / 2 - hintMiddle) <= 1 &&
                        Math.Abs(typed - caret) <= 1 && middle == 2;
                    report.Add($"{box.Tag}: hint {hintStart:F1}, caret {caret:F1}, typed {typed:F1}, click {middle}, aligned {aligned}");
                    passed &= aligned;
                }
                box.Clear();
            }
            var focusBrush = FindResource("FocusOutline");
            async Task CheckEditingOutline(TextBox box, string name)
            {
                var frame = (Border)box.Template.FindName("Bd", box);
                var size = box.RenderSize;
                var thickness = frame.BorderThickness;
                bool focused = box.Focus();
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                bool editing = focused && box.IsKeyboardFocused && Equals(frame.BorderBrush, focusBrush) &&
                    frame.BorderThickness == thickness && box.RenderSize == size;
                await Capture(output + "." + name + ".png", box);
                box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                bool cleared = !box.IsKeyboardFocused && Equals(frame.BorderBrush, box.BorderBrush);
                report.Add($"{name}: focus outline {editing}, clears on leaving {cleared}");
                passed &= editing && cleared;
            }
            ShowView("rename");
            var rename = GetView<RenameView>("rename");
            rename.PrepareForRender("|replace:|add:");
            await Task.Delay(200); // let the page's entrance fade finish before capturing its controls
            UpdateLayout();
            TextBox[] RuleFields(int index)
            {
                rename.RuleList.SelectedIndex = index;
                UpdateLayout();
                var boxes = Descendants<TextBox>(rename.EditorFields).Where(b => b.IsVisible && b.Tag is string).ToArray();
                foreach (var box in boxes) Check(box);
                return boxes;
            }
            // Both rules use the same editor. Exercise every field in each before checking the regex switch.
            var addFields = RuleFields(1);
            var rules = RuleFields(0);
            passed &= addFields.Length >= 1 && rules.Length >= 2 && addFields.Length + rules.Length >= 3;
            if (rules.Length > 0) await CheckEditingOutline(rules[0], "rename");
            if (rules.FirstOrDefault() is SearchBox find && VisualTreeHelper.GetParent(find) is FormLine line)
                CheckRegexLayout(find, rename.EditorFields, line.Children.OfType<FrameworkElement>().Concat(Descendants<CheckBox>(rename.EditorFields)), "Rename");
            else passed = false;
            ShowView("explore");
            await Task.Delay(200);
            UpdateLayout();
            var search = GetView<ExploreView>("explore").Find;
            if (search.IsVisible)
            {
                Check(search);
                await CheckEditingOutline(search, "search");
                CheckRegexLayout(search, search, new[] { search }, "Search");
            }
            else passed = false;
            var pick = Find<Picker>(ViewHost, p => p.IsVisible);
            var face = pick == null ? null : Find<Button>(pick, b => b.IsVisible);
            if (face != null)
            {
                // Use WPF's input pipeline in this window; the real keyboard and pointer stay with their owner.
                var source = (HwndSource)PresentationSource.FromVisual(face);
                var tab = new MSG { hwnd = source.Handle, message = 0x0100, wParam = (IntPtr)0x09, lParam = (IntPtr)0x000F0001 };
                ComponentDispatcher.RaiseThreadMessage(ref tab);
                tab.message = 0x0101; // matching WM_KEYUP for Tab
                tab.lParam = new IntPtr(unchecked((int)0xC00F0001));
                ComponentDispatcher.RaiseThreadMessage(ref tab);
                face.Focus();
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                var layer = AdornerLayer.GetAdornerLayer(face);
                var adorners = layer?.GetAdorners(face) ?? Array.Empty<Adorner>();
                var ink = adorners.Select(a => Find<Border>(a, b => Equals(b.BorderBrush, focusBrush))).FirstOrDefault(b => b != null);
                var frame = (Border)face.Template.FindName("Bd", face);
                bool marked = face.IsKeyboardFocused && Equals(frame.BorderBrush, face.BorderBrush) &&
                    ink != null && ink.ActualWidth >= face.ActualWidth && ink.ActualHeight >= face.ActualHeight &&
                    ink.BorderThickness == new Thickness(2) && !ink.IsHitTestVisible;
                report.Add($"Dropdown: focused {face.IsKeyboardFocused}, input {InputManager.Current.MostRecentInputDevice?.GetType().Name}, adorners {adorners.Length}, focus outline {marked}");
                passed &= marked;
                await Capture(output + ".dropdown.png", face, includeAdorners: true);
            }
            else passed = false;
            ShowView("settings");
            var settings = GetView<SettingsView>("settings");
            settings.ShowCategory("explore");
            await Task.Delay(200);
            UpdateLayout();
            IEnumerable<SearchBox> PatternBoxes() => Descendants<SearchBox>(settings)
                .Where(b => AutomationProperties.GetAutomationId(b).StartsWith("settings-explore-", StringComparison.Ordinal));
            var filters = PatternBoxes().ToArray();
            bool linked = filters.Length == 3;
            if (linked)
            {
                var filter = filters.First(b => b.IsVisible);
                bool start = filter.RegexEnabled;
                var toggle = RegexToggle(filter);
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, !start);
                linked = Settings.Current.ExploreFilter.Regex == !start && filters.All(b => b.RegexEnabled == !start);
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, start);
                linked &= Settings.Current.ExploreFilter.Regex == start && filters.All(b => b.RegexEnabled == start);
            }
            report.Add($"Explore: all three in-field switches follow the saved mode {linked}");
            passed &= linked;
            settings.SearchField.Text = "regular expressions";
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            bool found = PatternBoxes().Count(b => b.IsVisible) == 3;
            report.Add($"Explore: Settings search finds all three pattern fields {found}");
            passed &= found;
            settings.SearchField.Clear();
            ShowView("rename");
            report.Add(passed ? "TEXT CARETS PASSED" : "TEXT CARETS FAILED");
            File.WriteAllLines(output + ".carets.txt", report);
        }
    }
}
#endif
