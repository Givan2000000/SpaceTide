using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Says that a list is filtered, in words, and by what: each filter is a chip that a click takes off, and
    /// Show all takes off every one of them (the page's own Filters button adds one).  All of it stands on one line: in a narrow
    /// list the words are left out before the filters take a second one.  Not there while nothing is filtered.
    /// A filter is what was typed or picked in a menu.  A row of tabs is none: it is in sight and says itself which section
    /// of the list is open, so that is no chip here, Show all leaves it, and "3 of 25" counts what the open section holds.
    /// </summary>
    public sealed class ActiveFilterBar : Border
    {
        (string Text, Action Remove, string Details, Picker From)[] _shown = Array.Empty<(string, Action, string, Picker)>();
        readonly Run _title = new Run { FontWeight = FontWeights.SemiBold }, _what = new Run();
        readonly Lines _chips = new Lines { VerticalAlignment = VerticalAlignment.Center };   // the words first, Show all last
        readonly TextBlock _words = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(0, 4, 12, 5), TextWrapping = TextWrapping.Wrap };
        readonly DockPanel _head = new DockPanel { VerticalAlignment = VerticalAlignment.Center };   // the sign and the words
        readonly Button _all;
        readonly System.Windows.Shapes.Path _sign;
        Action _clear;

        /// <summary>The first word: "Filtered:" unless the filters are paused or cannot be used.</summary>
        internal string Title
        {
            get => _label;
            set
            {
                _label = value;
                _title.Text = value + " ";
            }
        }
        string _label;

        internal bool IsSearch { get; private set; }

        internal void Describe(bool search, bool clearFiltersOnly)
        {
            IsSearch = search;
            _sign.Data = Visuals.Icon(search ? "IcSearch" : "IcFilter");
            Title = search ? Words.Get("Found") + ":" : Words.Get("Filtered:");
            _all.Content = Words.Get(clearFiltersOnly ? "Clear filters" : "Show all");
            _all.ToolTip = search ? null : Words.Get("Remove all filters");
        }

        /// <summary>What the filters do to this list: "5,413 files (187 GB) hidden".</summary>
        internal string Summary
        {
            get => _what.Text;
            set
            {
                _what.Text = value ?? "";
                _head.ToolTip = _label + " " + _what.Text;
                AutomationProperties.SetName(this, _label + " " + _what.Text);
            }
        }

        /// <summary>What the filters do to this list.  What is wrong with one, the box and the empty list say.</summary>
        /// <param name="notice">Something to know about a filter that works.</param>
        internal void Say(string summary, string notice = null)
        {
            _notice = notice != null;
            Summary = summary + (_notice ? ". " + Words.Get(notice) : "");
        }
        bool _notice;

        /// <summary>How many of the rows are left.</summary>
        /// <param name="named">The same words with what the rows are, for more than one.</param>
        internal void Say(long shown, long all, string notice = null, string named = "{0} of {1} shown") =>
            Say(string.Format(Words.Get(all == 1 ? "{0} of {1} shown" : named), shown.ToString("N0"), all.ToString("N0")), notice);

        public ActiveFilterBar()
        {
            Visibility = Visibility.Collapsed;
            Padding = new Thickness(12, 1, 10, 1);
            SetResourceReference(BackgroundProperty, "SelectionBg");
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
            _all = V.Button(Words.Get("Show all"), (s, e) => _clear?.Invoke(), "Chip");
            _all.VerticalAlignment = VerticalAlignment.Center;
            _all.Margin = V.Space(10, 3, 0, 3);   // (clear of the edges, as the filters are)
            _all.ToolTip = Words.Get("Remove all filters");
            // (on this band, not on the page)
            _all.SetResourceReference(Control.BackgroundProperty, "PickBar");
            _all.SetResourceReference(Control.BorderBrushProperty, "PickEdge");
            _all.SetResourceReference(Control.ForegroundProperty, "OnPick");
            Title = Words.Get("Filtered:");
            _words.Inlines.Add(_title);
            _words.Inlines.Add(_what);
            _words.SetResourceReference(TextBlock.ForegroundProperty, "OnPick");
            _sign = V.Icon("IcFilter", 14, V.Res("OnPick"));
            _sign.Margin = V.Space(right: 8);
            DockPanel.SetDock(_sign, Dock.Left);
            _head.Children.Add(_sign);
            _head.Children.Add(_words);
            _chips.Children.Add(_head);
            _chips.Children.Add(_all);
            _chips.Shorten = step =>
            {
                bool usual = IsSearch || _label == Words.Get("Filtered:");   // (that they are paused is said in any width)
                string title = step > 0 && usual ? "" : _label + " ";
                if (_title.Text != title) _title.Text = title;
                _words.Visibility = step == 2 && usual && !_notice ? Visibility.Collapsed : Visibility.Visible;
            };
            Child = _chips;
        }

#if TESTS
        internal Panel ChipsForTest => _chips;
        internal Button ShowAllForTest => _all;
#endif

        /// <summary>What the chip of a filter typed in the box says.</summary>
        internal static string Typed(string words) => string.Format(Words.Get("“{0}”"), words);

        internal void Show(Action clear, params (string Text, Action Remove, string Details)[] filters) =>
            Show(clear, Array.ConvertAll(filters, f => (f.Text, f.Remove, f.Details, (Picker)null)));

        /// <summary>Nothing is filtered.</summary>
        internal void ShowNone() => Show(null, Array.Empty<(string, Action, string, Picker)>());

        /// <summary>As the other; a chip that says where its filter was picked offers the other choices of it with a click.</summary>
        internal void Show(Action clear, params (string Text, Action Remove, string Details, Picker From)[] filters)
        {
            _clear = clear;
            if (SameFilters(filters)) return;
            _shown = filters;
            _chips.Children.RemoveRange(1, _chips.Children.Count - 1);
            int chips = 0;
            foreach (var filter in filters)
                if (!string.IsNullOrEmpty(filter.Text)) chips = _chips.Children.Add(V.FilterChip(filter.Text, filter.Remove, filter.Details, filter.From));
            Visibility = chips == 0 ? Visibility.Collapsed : Visibility.Visible;
            _chips.Children.Add(_all);
        }

        bool SameFilters((string Text, Action Remove, string Details, Picker From)[] filters)
        {
            if (_shown.Length != filters.Length) return false;
            for (int i = 0; i < filters.Length; i++)
                if (_shown[i].Text != filters[i].Text || _shown[i].Details != filters[i].Details) return false;
            return true;
        }

        /// <summary>
        /// Everything on one line, or the words on a line of their own and the filters on as many as they need.  Show all
        /// stands at the end of the first line with room for it, the words' before the filters', or on a line of its own.
        /// </summary>
        sealed class Lines : Panel
        {
            /// <summary>What is left out for want of room, one after the other: 1 "Filtered:", which the sign says too, 2 the count,
            /// which the list's own line has.</summary>
            internal Action<int> Shorten;
            const double Bit = 0.01;

            protected override Size MeasureOverride(Size available)
            {
                var parts = InternalChildren;
                for (int i = parts.Count - 1; i > 0; i--) parts[i].Measure(available);
                double chips = 0;
                for (int i = 1; i < parts.Count; i++) chips += parts[i].DesiredSize.Width;
                bool Fits(int step, double others)
                {
                    Shorten(step);
                    parts[0].Measure(new Size(double.PositiveInfinity, available.Height));
                    return parts[0].DesiredSize.Width + others <= available.Width + Bit;
                }
                // all on one line; else the words on a line with Show all, the filters under them
                double all = parts[parts.Count - 1].DesiredSize.Width;
                if (!Fits(0, chips) && !Fits(1, chips) && !Fits(2, chips) && !Fits(0, all) && !Fits(1, all)) parts[0].Measure(available);
                return Place(available.Width, arrange: false);
            }

            protected override Size ArrangeOverride(Size size)
            {
                Place(size.Width, arrange: true);
                return size;
            }

            Size Place(double width, bool arrange)
            {
                var parts = InternalChildren;
                int all = parts.Count - 1;   // Show all
                double Wide(int part) => parts[part].DesiredSize.Width;
                double line = Wide(all), widest = 0, y = 0;
                for (int i = 0; i < all; i++) line += Wide(i);
                bool one = line <= width + Bit, closed = false;
                for (int from = 0, to; from < all; from = to)
                {
                    bool closes = !closed && Wide(from) + Wide(all) <= width + Bit;   // Show all is at the end of this line
                    closed |= closes;
                    double x = 0, room = width - (closes ? Wide(all) : 0) + Bit, height = closes ? parts[all].DesiredSize.Height : 0;
                    for (to = from; to < all && (to == from || (one || from > 0) && x + Wide(to) <= room); to++)
                    {
                        x += Wide(to);
                        height = Math.Max(height, parts[to].DesiredSize.Height);
                    }
                    if (arrange)
                    {
                        if (closes) parts[all].Arrange(new Rect(Math.Max(0, width - Wide(all)), y, Wide(all), height));
                        x = 0;
                        for (int i = from; i < to; x += Wide(i++)) parts[i].Arrange(new Rect(x, y, Wide(i), height));
                    }
                    widest = Math.Max(widest, closes ? x + Wide(all) : x);
                    y += height + 3;
                }
                if (!closed)
                {
                    if (arrange) parts[all].Arrange(new Rect(-((FrameworkElement)parts[all]).Margin.Left, y, Wide(all), parts[all].DesiredSize.Height));   // (under the filters)
                    widest = Math.Max(widest, Wide(all));
                    y += parts[all].DesiredSize.Height + 3;
                }
                return new Size(widest, Math.Max(0, y - 3));
            }
        }
    }
}
