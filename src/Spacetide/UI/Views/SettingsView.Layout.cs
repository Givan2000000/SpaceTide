using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        TextBlock _zoomShown;
        Button _orderReset;

        /// <summary>Layout: where the pages and the tools stand, how close everything is, and the status line.</summary>
        void AddLayout(Panel page)
        {
            _orderReset = V.Button(Words.Get("Reset order"), (s, e) => _main.SetPageOrder(""));
            PagesOrdered();
            page.Children.Add(Section("Pages and panes",
                Row("Page names", "Ctrl+B switches between the two.",
                    Choice("pages", S.PagesAtSide, v =>
                    {
                        _main.SetPagesAtSide(v);
                        Dispatcher.BeginInvoke(new Action(Rebuild));   // the width of the list is only asked for while it shows
                    }, (Words.Get("Title row"), false), (Words.Get("At the side"), true))),
                Row("Order of the pages", "Drag a page’s name to where you want it, or right-click it.", _orderReset),
                !S.PagesAtSide ? null : Row("Width of the page list", "Or just drag its edge.",
                    Choice("sidebar", S.SidebarWidth, v => _main.SetSidebarWidth(v),
                        (Words.Get("Narrow"), MainWindow.SidebarMin), (Words.Get("Standard"), MainWindow.SidebarStandard), (Words.Get("Wide"), 260), (Words.Get("Widest"), MainWindow.SidebarMax))),
                S.WindowsTheme ? null : Row("Classic layout", "Square corners and less space between things.",
                    Toggle(S.ClassicLayout, v =>
                    {
                        S.ClassicLayout = v;
                        _main.ApplyLayout();
                    })),
                Row("Simple view", "Just Overview, Disk usage and Rename. The rest is under More tools.",
                    Toggle(S.Simple, v =>
                    {
                        S.Simple = v;
                        _main.ApplySimple();
                    })),
                Row("Divider size", "Makes the lines between parts of a page easier to grab.", DividerButton())));
            page.Children.Add(Section("Status line and messages",
                Row("Memory use", "Shown at the bottom of the window. Point to it for a graph.",
                    Choice("memory", !S.ShowMemory ? 0 : S.MemoryAsShare ? 2 : 1, v =>
                    {
                        S.ShowMemory = v != 0;
                        S.MemoryAsShare = v == 2;
                        _main.ApplyMemoryUse();
                    }, (Words.Get("Amount"), 1), (Words.Get("Share of this PC"), 2), (Words.Get("Off"), 0))),
                Row("Notes above lists", "Small tips on some pages. ✕ hides one until next time.",
                    Toggle(S.ShowNotes, v => S.ShowNotes = v)),
                Row("Search suggestions", "Recent searches and filters under an empty search box.",
                    Toggle(S.SearchSuggestions, v => S.SearchSuggestions = v))));
        }

        internal void PagesOrdered()
        {
            if (_orderReset != null) _orderReset.IsEnabled = S.PageOrder.Length > 0;
        }

        /// <summary>The zoom in tenths, a step down and up on either side of it, and a way back to 100%.</summary>
        FrameworkElement ZoomControl()
        {
            Button Step(string text, string name, double step)
            {
                var button = new Button { Content = text, Width = 36, MinHeight = 32, Padding = new Thickness(0), FontSize = 15 };
                AutomationProperties.SetName(button, name);
                button.Click += (s, e) => _main.ChangeZoom(step);
                return button;
            }
            _zoomShown = new TextBlock { Width = 54, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            var reset = V.Button(Words.Get("Reset"), (s, e) => _main.ChangeZoom(0));
            reset.Margin = V.Space(left: 8);
            AutomationProperties.SetName(reset, Words.Get("Reset zoom to 100%"));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { Step("−", Words.Get("Zoom out"), -0.1), _zoomShown, Step("+", Words.Get("Zoom in"), +0.1), reset } };
            ZoomChanged();
            return row;
        }

        /// <summary>The zoom changed (here, or with Ctrl and the wheel anywhere): its row says the new size.</summary>
        internal void ZoomChanged()
        {
            if (_zoomShown == null) return;
            double zoom = Settings.ClampZoom(S.Zoom);
            _zoomShown.Text = Core.Format.Percent(Math.Round(zoom * 100) / 100, 0);
            AutomationProperties.SetName(_zoomShown, string.Format(Words.Get("Zoom {0}"), _zoomShown.Text));
        }

        Button DividerButton()
        {
            var button = new Button { Content = Words.Get("Adjust dividers"), ContentTemplate = (DataTemplate)Application.Current.Resources["DropdownLabel"] };
            button.Click += (sender, args) => ButtonMenu.Toggle(button, () =>
            {
                var menu = new ContextMenu();
                foreach (var section in DividerSizes.Sections)
                {
                    // Preserve older preferences without offering adjustments for a page with no dividers.
                    if (section.Key == "about") continue;
                    var item = new MenuItem { Header = section.Label };
                    bool all = section.Key == "default";
                    int current = S.DividerWidths.TryGetValue(section.Key, out int value) ? value : all ? DividerSizes.Sizes[0].Width : 0;
                    void Option(string label, int width)
                    {
                        var option = new MenuItem { Header = label, IsCheckable = true, IsChecked = width == current };
                        option.Click += (s, e) =>
                        {
                            if (width == 0) S.DividerWidths.Remove(section.Key);
                            else S.DividerWidths[section.Key] = width;
                            DividerSizes.Apply();
                            Changed();
                        };
                        item.Items.Add(option);
                    }
                    if (!all) Option(Words.Get("Use default"), 0);
                    foreach (var size in DividerSizes.Sizes) Option(size.Label, size.Width);
                    menu.Items.Add(item);
                    if (all) menu.Items.Add(new Separator());
                }
                return menu;
            });
            return button;
        }
    }
}
