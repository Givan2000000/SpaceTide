using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What a search can start with, under its box while the box is empty and has the keyboard: the last searches, and filters
    /// by kind, size and last change.  Down goes into it, Esc back.  Its cross asks once whether it is to come back.
    /// </summary>
    sealed class SearchStart : Plate
    {
        readonly Action<string> _search;
        readonly StackPanel _recent = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        readonly DockPanel _body = new DockPanel();
        readonly StackPanel _last;
        readonly FrameworkElement _help, _foot, _offers, _question;

        /// <param name="search">Makes one of the last searches again.</param>
        /// <param name="choose">Writes a filter into the box.</param>
        /// <param name="close">Its cross.</param>
        /// <param name="answer">The answer to the question: whether it is shown the next time.</param>
        internal SearchStart(Action<string> search, Action<SearchView.Offer> choose, Action close, Action<bool> answer)
        {
            _search = search;
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Top;
            Style = V.StyleOf("PopCard");
            Padding = new Thickness();
            KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);

            var clear = V.Button(Words.Get("Clear"), (s, e) => RecentSearches.Clear(), "StatusCommand");
            clear.Margin = V.Space(top: -3, right: -8, bottom: -3);   // (its word ends with the rows, and the heading stays in line with the others)
            clear.ToolTip = Words.Get("Forget all recent searches");
            DockPanel.SetDock(clear, Dock.Right);
            var last = Heading("Recent searches");
            _last = new StackPanel { Width = 224, Margin = new Thickness(0, 0, 24, 0), Children = { new DockPanel { Children = { clear, last } }, _recent } };
            DockPanel.SetDock(_last, Dock.Left);

            var filters = new StackPanel();
            void Group(string name, IEnumerable<SearchView.Offer> offers)
            {
                filters.Children.Add(Heading(name));
                var row = new WrapPanel { Margin = new Thickness(0, 3, -8, 6) };
                foreach (var offer in offers)
                {
                    var chosen = offer;
                    var words = new StackPanel { Orientation = Orientation.Horizontal };
                    if (offer.Of == Core.NameSearch.TermKind.Category)
                        words.Children.Add(new Rectangle { Width = 9, Height = 9, RadiusX = 2, RadiusY = 2, Fill = Visuals.CategoryBrush(offer.Kind), Margin = new Thickness(0, 1, 9, 0) });
                    words.Children.Add(new TextBlock { Text = offer.Name });
                    var button = new Button { Style = V.StyleOf("Chip"), Content = words, Margin = new Thickness(0, 0, 8, 8) };
                    button.Click += (s, e) => choose(chosen);
                    row.Children.Add(button);
                }
                filters.Children.Add(row);
            }
            Group("Kind", SearchView.Kinds().Take(SearchView.UsualKinds));
            Group("Size", SearchView.Sizes().Where(size => size.Token != "size:<1mb"));
            Group("Last change", SearchView.Times().Where(time => time.Token is not ("date:90days" or "date:<6months" or "date:<3years")));

            var help = V.Text(Words.Get("Enter part of a name. Use *.mp4 to find MP4 files."), "Sub");
            help.TextWrapping = TextWrapping.NoWrap;
            var foot = new Border { BorderBrush = V.Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 9, 16, 10), Child = help };
            (_help, _foot) = (help, foot);
            _body.Margin = new Thickness(16, 12, 10, 2);
            _body.Children.Add(_last);
            _body.Children.Add(filters);
            // (its cross in line with the first heading)
            Button Cross()
            {
                var cross = new Button { Style = V.StyleOf("CloseButton"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 7, 0) };
                cross.Click += (s, e) => close();
                return cross;
            }
            DockPanel.SetDock(foot, Dock.Bottom);
            _offers = new DockPanel
            {
                Children = { foot, new ScrollViewer { Content = new Grid { Children = { _body, Cross() } }, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } },
            };

            var ask = V.Text(Words.Get("Show suggestions the next time you search?"));
            ask.FontWeight = FontWeights.SemiBold;
            var again = V.Button(Words.Get("Show again"), (s, e) => answer(true));
            var never = V.Button(Words.Get("Don’t show again"), (s, e) => answer(false));
            again.Margin = V.Space(right: 8);
            _question = new Grid
            {
                Children =
                {
                    new StackPanel
                    {
                        Margin = new Thickness(16, 12, 46, 14),   // (clear of the cross)
                        Children =
                        {
                            ask, V.Text(Words.Get("You can change this in Settings."), "Sub"),
                            new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { again, never } },
                        },
                    },
                    Cross(),
                },
            };
            Child = _offers;
            ShowRecent();
        }

        /// <summary>Whether the question stands in the place of what it offers.</summary>
        internal bool Asks
        {
            get => Child == _question;
            set => Child = value ? _question : _offers;
        }

        static TextBlock Heading(string name)
        {
            var text = V.Text(Words.Get(name), "Sub");
            text.Margin = new Thickness(0, 0, 0, 3);
            return text;
        }

        internal void ShowRecent()
        {
            _recent.Children.Clear();
            foreach (string words in RecentSearches.All)
            {
                var sign = V.Icon("IcHistory", 13, V.Res("Muted"));
                sign.Margin = new Thickness(0, 2, 10, 0);
                DockPanel.SetDock(sign, Dock.Left);
                // (the words as a TextBlock: a plain string would lose its first underscore, IMG_2024, read as a shortcut key)
                var again = new Button
                {
                    Style = V.StyleOf("Bare"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(-8, 0, 0, 0), MinHeight = 28,
                    Content = new DockPanel { Children = { sign, new TextBlock { Text = words, FlowDirection = FlowDirection.LeftToRight, TextTrimming = TextTrimming.CharacterEllipsis } } },
                    ToolTip = string.Format(Words.Get("Search for {0} again"), words),
                };
                again.Click += (s, e) => _search(words);
                var menu = new ContextMenu();
                new PageMenu(menu.Items).Add(Words.Get("Remove from recent searches"), () => RecentSearches.Remove(words), "IcClose");
                again.ContextMenu = menu;
                _recent.Children.Add(again);
            }
            _last.Visibility = _recent.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Under the box and in line with its start, no wider than its filters need; on a narrow page the last searches stand over them.</summary>
        internal void Place(Point at, Size page)
        {
            if (Asks) _question.Measure(new Size(page.Width - 18, double.PositiveInfinity));
            Width = Math.Min(page.Width - 16, Asks ? Math.Ceiling(_question.DesiredSize.Width) + 2 : _last.Visibility == Visibility.Visible ? 900 : 680);
            Margin = new Thickness(Math.Max(8, Math.Min(at.X, page.Width - Width - 8)), at.Y, 0, 0);
            MaxHeight = Math.Max(120, page.Height - at.Y - 12);
            if (Asks) return;
            bool narrow = Width < 640;
            // (the box itself says what to enter: where the sentence has no room it is left out, never broken into a column)
            _help.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _foot.Visibility = _help.DesiredSize.Width + 34 > Width ? Visibility.Collapsed : Visibility.Visible;
            DockPanel.SetDock(_last, narrow ? Dock.Top : Dock.Left);
            _last.Width = narrow ? double.NaN : 224;
            _last.Margin = new Thickness(0, 0, narrow ? 34 : 24, 0);   // (clear of the cross)
        }

        internal void GoIn() => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
