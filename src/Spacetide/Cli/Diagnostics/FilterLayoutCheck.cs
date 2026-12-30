using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --render out.png --demo --view recover --action filter-layout
        async Task<bool> CheckFilterLayout(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string text) => report.Add((ok ? "PASS " : "FAIL ") + text);
            async Task SetWidth(double width)
            {
                Width = width;
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }
            var page = GetView<RecoverView>("recover");
            double start = Width;
            await SetWidth(MinWidth);
            var filters = page.Filters;
            int all = page.List.Items.Count;
            double Middle(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), page).Y;
            Check(filters.IsVisible && page.Search.ActualWidth >= 190 && Middle(filters) < Middle(page.List) && Middle(page.List) < Middle(page.Summary) &&
                filters.TranslatePoint(new Point(filters.ActualWidth, 0), page.List).X <= page.List.ActualWidth + 1, "The filters stand in the line over the list in the smallest window, the count under it.");
            Check(filters.PickForTest(page.StateFilter.Caption, "Complete", closes: true) != null && page.StateWhole.IsChecked == true && page.List.Items.Count > 0 && page.List.Items.Count < all,
                "The status choice of the menu filters actual results.");
            Check(filters.PickForTest(page.DateFilter.Caption, "Custom range", closes: true) != null && page.CustomDates.IsVisible, "A custom range opens its dates over the list.");
            await SetWidth(1600 * UiScale);
            Check(filters.IsVisible && page.StateWhole.IsChecked == true && page.CustomDates.IsVisible, "Both filters and custom dates survive a wider window.");
            await SetWidth(MinWidth);
            filters.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var compact = filters.ContextMenu;
            Check(compact.IsOpen, "Filters opens from its visible button.");
            var groups = compact.Items.OfType<MenuItem>().Where(m => m.Visibility == Visibility.Visible).ToArray();
            Check(groups.Select(m => ((string)m.Header).Split('(')[0].TrimEnd()).SequenceEqual(
                    new[] { page.DateFilter.Caption, page.Kinds.Caption, page.StateFilter.Caption }) &&
                groups.All(m => m.Items.OfType<MenuItem>().Count(i => i.IsChecked) == 1),
                "The menu keeps the checked choice of each filter and omits an unavailable drive filter.");

            // Several kinds one after the other, one of them taken back, then "All" - as in the list of the full filter.
            var kinds = groups[1];
            bool Marked(int index) => ((MenuItem)kinds.Items[index]).IsChecked;
            async Task Click(int index)
            {
                typeof(MenuItem).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(kinds.Items[index], null);
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            }
            int KindOf(int index) => (int)page.Kinds.Choices[index].Tag;
            await Click(1);
            await Click(2);
            Check(compact.IsOpen && KindFilter.Checked(page.Kinds) == (KindOf(1) | KindOf(2)) && !Marked(0) && Marked(1) && Marked(2) &&
                (string)kinds.Header == $"{page.Kinds.Caption} ({string.Format(Words.Get("{0} selected"), 2)})",
                "Several kinds can be picked while the menu stays open.");
            await Click(1);
            Check(compact.IsOpen && KindFilter.Checked(page.Kinds) == KindOf(2) && !Marked(1) && Marked(2), "A picked kind can be taken back.");
            await Click(0);
            // (on a desktop that is not on the screen WPF's menus take no input and stay open whatever is chosen: there the entry says that it closes its menu)
            var takesInput = typeof(System.Windows.Controls.Primitives.MenuBase).GetProperty("IsMenuMode", BindingFlags.Instance | BindingFlags.NonPublic);
            bool closes = compact.IsOpen ? !(bool)takesInput.GetValue(compact) && !((MenuItem)kinds.Items[0]).StaysOpenOnClick && ((MenuItem)kinds.Items[1]).StaysOpenOnClick : true;
            compact.IsOpen = false;
            Check(closes && KindFilter.Checked(page.Kinds) == 0 && page.KindAll.IsChecked == true && Marked(0) && !Marked(2),
                $"All clears the kinds and closes the menu (open: {compact.IsOpen}, kinds: {KindFilter.Checked(page.Kinds)}, marked: {Marked(0)}/{Marked(2)}).");
            compact.IsOpen = false;

            var bar = page.ActiveFilters;
            bar.MaxWidth = 250;
            UpdateLayout();
            var chips = bar.ChipsForTest.Children.OfType<Border>().ToArray();
            Check(chips.Length == 2 && chips.All(chip => chip.TranslatePoint(new Point(chip.ActualWidth, 0), bar).X <= bar.ActualWidth + 0.5) &&
                bar.ShowAllForTest.IsVisible, "Each active filter has its own chip, and all of them and Show all are in sight in a narrow row.");
            Descendants<Button>(chips[1]).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(page.StateAll.IsChecked == true && page.CustomDates.IsVisible, "Removing one filter leaves the other in place.");
            bar.ShowAllForTest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            bar.ClearValue(MaxWidthProperty);
            Check(page.DateAny.IsChecked == true && page.List.Items.Count == all && !bar.IsVisible, "Show all restores all results.");

            // At high zoom the two sources still need their full width, with the filters in Options.
            page.Top.MaxWidth = 365;
            UpdateLayout();
            var line = (OneLine)page.Top.Head;
            var underOptions = page.Top.Menu().Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Header, Words.Get("Filters")));
            Check(CutParts(page.Top).Count == 0 && line.LeavesOut(filters) && underOptions != null &&
                underOptions.Items.OfType<MenuItem>().Select(m => ((string)m.Header).Split('(')[0].TrimEnd()).SequenceEqual(
                    new[] { page.DateFilter.Caption, page.Kinds.Caption, page.StateFilter.Caption }),
                "A narrow heading keeps both sources and all three filters are available in Options.");
            page.Top.ClearValue(MaxWidthProperty);
            UpdateLayout();

            // a list of any width, with filters in long words: nothing of the band is cut, and Show all is always there
            var cut = new List<string>();
            foreach (var texts in new[] { new[] { "\u0411\u0435\u0437 \u0441\u043A\u0440\u044B\u0442\u044B\u0445 \u044D\u043B\u0435\u043C\u0435\u043D\u0442\u043E\u0432" }, new[] { "Ohne ausgeblendete Elemente", "PDF", "Letzte 12 Monate" } })
                for (int width = 200; width <= 700; width += 10)
                {
                    var band = new ActiveFilterBar { Summary = "1,234 files (684 KB) hidden" };
                    band.Show(() => { }, Array.ConvertAll(texts, text => (text, (Action)(() => { }), text)));
                    band.Measure(new Size(width, double.PositiveInfinity));
                    band.Arrange(new Rect(0, 0, width, band.DesiredSize.Height));
                    var parts = band.ChipsForTest.Children.Cast<FrameworkElement>().Where(part => part.Visibility == Visibility.Visible)
                        .Select(part => new Rect(part.TranslatePoint(new Point(), band), part.RenderSize)).ToArray();
                    bool whole = parts.All(part => part.Left >= 0 && part.Right <= width - band.Padding.Right + 0.5 && part.Bottom <= band.ActualHeight + 0.5);
                    bool apart = !parts.Where((part, i) => parts.Skip(i + 1).Any(other => { var both = Rect.Intersect(part, other); return both.Width > 0.5 && both.Height > 0.5; })).Any();
                    if (!whole || !apart || band.ShowAllForTest.ActualWidth < band.ShowAllForTest.DesiredSize.Width - band.ShowAllForTest.Margin.Left - 0.5) cut.Add(width + " " + texts[0].Substring(0, 4));
                }
            Check(cut.Count == 0, "From 200 to 700 wide, every filter and Show all are whole and none lies on another." + (cut.Count > 0 ? " Not at " + string.Join(", ", cut.Take(12)) : ""));
            await SetWidth(start);
            return FinishCheck(output + ".layout.txt", report, "FILTER LAYOUT", !report.Any(line => line.StartsWith("FAIL")));
        }
    }
}
