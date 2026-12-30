using System;
using System.Collections.Generic;
#if TESTS
using System.Linq;
#endif
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Shapes;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The filters of a list as one word over it that says how many are on.  It opens all of them as one menu, the choices of
    /// each behind its name; the same menu is what Add offers in the line that says what is left out.
    /// </summary>
    [ContentProperty(nameof(Filters))]
    public sealed class FilterMenu : Button
    {
        readonly TextBlock _number = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(top: 1) };
        readonly Border _badge;

        /// <summary>The filters, each with its choices; they are only ever seen as this menu.</summary>
        public List<Picker> Filters { get; } = new List<Picker>();

        /// <summary>Fills the menu where the filters are the page's own rather than pickers.</summary>
        internal Action<ItemCollection> Own { get; set; }

        public FilterMenu()
        {
            Style = V.StyleOf("HeadMenu");
            ContentTemplate = null;
            _number.SetResourceReference(TextBlock.ForegroundProperty, "SegmentOn");
            _badge = new LayoutBorder(8) { MinWidth = 16, Height = 16, Padding = V.Space(4, 0, 4), Margin = V.Space(left: 7), Child = _number };
            _badge.SetResourceReference(Border.BackgroundProperty, "OnPick");
            var sign = new Path { Style = V.StyleOf("CommandSign") };
            sign.SetResourceReference(Path.DataProperty, "IcFilter");
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { sign, new TextBlock { Text = Words.Get("Filters"), Style = V.StyleOf("OwnInk") }, _badge, new Path { Style = V.StyleOf("DropdownChevron") } },
            };
            ToolTip = Words.Get("Choose what the list shows");
            On = 0;
            ButtonMenu.Under(this, () =>
            {
                var menu = new ContextMenu();
                AddTo(menu.Items);
                return menu;
            });
        }

        internal void AddTo(ItemCollection items)
        {
            Own?.Invoke(items);
            var filters = Filters.FindAll(filter => filter.Visibility == Visibility.Visible);   // (one that has nothing to choose here is hidden)
            if (filters.Count == 1 && Own == null)   // (its choices at once, not one entry with all of them behind it)
            {
                new PageMenu(items).Heading(filters[0].Caption);
                filters[0].AddTo(items);
            }
            else foreach (var filter in filters) items.Add(filter.AsMenu());
        }

#if TESTS
        /// <summary>A choice taken as a click on the word and then on its entry takes it; says what the entry of the filter reads
        /// then, or null where there is no such choice or the menu does not close (or stay) as it should.</summary>
        internal string PickForTest(string filter, string choice, bool closes)
        {
            RaiseEvent(new RoutedEventArgs(ClickEvent));
            var menu = ContextMenu;
            if (!menu.IsOpen) return null;
            var group = menu.Items.OfType<MenuItem>().First(item => ((string)item.Header).StartsWith(filter, StringComparison.Ordinal));
            var wanted = group.Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Header, choice));
            wanted?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen = false;
            return wanted == null || wanted.StaysOpenOnClick == closes ? null : (string)group.Header;
        }

        /// <summary>The same for a choice of whichever filter has it (--choose); null when none does.</summary>
        internal string PickForTest(string label, out bool passed)
        {
            passed = false;
            var filter = Filters.Find(one => one.Choices.Any(choice => Equals(choice.Content, label)));
            if (filter == null) return Own == null ? null : PickOwnForTest(label, out passed);
            var wanted = filter.Choices.First(choice => Equals(choice.Content, label));
            string reads = PickForTest(filter.Caption, label, closes: !(wanted is CheckBox));
            passed = reads != null && wanted.IsChecked == true && (wanted is CheckBox || filter.Choices.Count(choice => choice.IsChecked == true) == 1);
            return $"\"{filter.Caption}\" of the menu: \"{label}\" chosen: {wanted.IsChecked == true}; the entry says \"{reads}\"";
        }

        /// <summary>The same where the filters are the page's own: the menu opened again says whether the choice is on.</summary>
        string PickOwnForTest(string label, out bool passed)
        {
            (MenuItem Group, MenuItem Choice) Find()
            {
                RaiseEvent(new RoutedEventArgs(ClickEvent));
                ContextMenu.IsOpen = false;
                foreach (var group in ContextMenu.Items.OfType<MenuItem>())
                    if (group.Items.OfType<MenuItem>().FirstOrDefault(item => Equals(item.Header, label)) is { } choice) return (group, choice);
                return default;
            }
            passed = false;
            var wanted = Find().Choice;
            if (wanted == null) return null;
            wanted.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var (entry, now) = Find();
            passed = now.IsChecked;
            return $"\"{label}\" of the menu chosen: {passed}; the entry says \"{entry.Header}\"";
        }
#endif

        /// <summary>How many filters are on.  With one the button looks like everything else that is chosen: nobody has to read
        /// the line under it to see that the list is not all there is.</summary>
        internal int On
        {
            set
            {
                _number.Text = value.ToString();
                _badge.Visibility = value > 0 ? Visibility.Visible : Visibility.Collapsed;
                Light(this, value > 0);
                AutomationProperties.SetName(this, value > 0 ? string.Format(Words.Get("Filters ({0})"), value) : Words.Get("Filters"));
            }
        }

        /// <summary>The colours of what is chosen, also for a menu the filters are folded into.</summary>
        internal static void Light(Button button, bool on)
        {
            foreach (var (part, key) in new[] { (BackgroundProperty, "SegmentOn"), (BorderBrushProperty, "SegmentOnLine"), (ForegroundProperty, "OnPick") })
                if (on) button.SetResourceReference(part, key);
                else button.ClearValue(part);
        }
    }
}
