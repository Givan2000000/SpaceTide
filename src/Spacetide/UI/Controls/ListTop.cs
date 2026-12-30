using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The head of a list, the same on every page: a line with its menus, the page's own one after them, and at the right what is
    /// said of the list; and under it the field that searches the list, as wide as the list, right over the columns.
    /// </summary>
    [ContentProperty(nameof(Head))]
    public sealed class ListTop : Panel
    {
        // (as high as the heads of the other panes without their line, the style PaneHead; the signs of its menus, the box and the
        // rows all begin at Start)
        internal const double Line = 40, BoxLine = 40, Before = 12, After = 9, Side = 8, Start = 21;
        /// <summary>What the head's parts have of the line: a unit less, so that words without a button stand on the line of those on one.</summary>
        internal const double Parts = Line - 1;
        const double BoxHeight = 32;
        SearchBox _box;
        UIElement _head;
        IPageMenu _page;

        public ListTop()
        {
            Background = Brushes.Transparent;
            Level.SetLine(this, true);
        }

        /// <summary>The box; one that several pages share is taken out of the list it was at.</summary>
        public SearchBox Box
        {
            get => _box;
            set
            {
                if (_box == value) return;
                if (_box != null) Children.Remove(_box);
                _box = value;
                if (value == null) return;
                if (value.Parent is ListTop other) other.Box = null;
                value.InList = true;
                Children.Add(value);
            }
        }

        /// <summary>Stands beside the box, at its end, as long as the box is there; null for nothing.</summary>
        internal UIElement Aside
        {
            get => _aside;
            set
            {
                if (_aside == value) return;
                if (_aside != null) Children.Remove(_aside);
                _aside = value;
                if (value != null) Children.Add(value);
            }
        }
        UIElement _aside;
        double AsideWidth => _aside == null || _aside.DesiredSize.Width == 0 ? 0 : _aside.DesiredSize.Width + 4;

        public UIElement Head { get => _head; set => Children.Add(_head = value); }

        IEnumerable<OneLine> Lines => _head is Panel heads and not OneLine ? heads.Children.OfType<OneLine>() : _head is OneLine one ? new[] { one } : Array.Empty<OneLine>();

        /// <summary>The button of the page's own menu, in the same place over every list; null where the page has none.</summary>
        internal Button Options { get; private set; }

        internal IPageMenu Page
        {
            set
            {
                if (_page != null || value == null || _head == null) return;
                _page = value;
                Children.Add(Options = new Button { Content = Words.Get("Options"), Style = V.StyleOf("HeadMenu"), Margin = default });
                Options.SetResourceReference(FrameworkElement.TagProperty, "IcOptions");
                ButtonMenu.Under(Options, Menu);
            }
        }

        /// <summary>The page's own menu, and first in it the menus the line has no room for.</summary>
        internal ContextMenu Menu()
        {
            var menu = new ContextMenu();
            var entries = new PageMenu(menu.Items);
            foreach (var line in Lines)
                if (line.Visibility == Visibility.Visible)
                    foreach (var part in line.Children.OfType<ContentControl>().Where(line.LeavesOut))
                        if (part is Picker picker) menu.Items.Add(picker.AsMenu());
                        else if (part is Button { IsEnabled: true } button && ButtonMenu.MenuOf(button) is { } more)
                            entries.Sub(button is FilterMenu ? Words.Get("Filters") : button.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(button), button is FilterMenu ? "IcFilter" : null).Take(more());
            entries.Line();
            _page.FillMenu(entries);
            return menu;
        }

        static double HeadRoom(double width) => Math.Max(0, width - Before - After);

        /// <summary>A box with no name over it stands clear of the row above.</summary>
        internal const double Alone = 48;

        double BoxAt => _head == null ? (Alone - BoxHeight) / 2 : Line;

        /// <summary>The page's own menu comes right after the other menus of the line, which leaves it that room.</summary>
        void KeepRoom()
        {
            foreach (var line in Lines) line.Tail = Options?.DesiredSize.Width ?? 0;
        }

        protected override Size MeasureOverride(Size room)
        {
            Options?.Measure(new Size(double.PositiveInfinity, Line));
            KeepRoom();
            _head?.Measure(new Size(HeadRoom(room.Width), Line));
            _aside?.Measure(new Size(_box == null ? 0 : Math.Max(0, (room.Width - 2 * Side) / 2), BoxHeight));
            _box?.Measure(new Size(Math.Max(0, room.Width - 2 * Side - AsideWidth), BoxHeight));
            return new Size(double.IsInfinity(room.Width) ? 0 : room.Width, _box == null ? Line : _head == null ? Alone : Line + BoxLine);
        }

        protected override Size ArrangeOverride(Size final)
        {
            _head?.Arrange(new Rect(Before, 0, HeadRoom(final.Width), Parts));
            Options?.Arrange(new Rect(Before + (Lines.FirstOrDefault(line => line.Visibility == Visibility.Visible)?.TailAt ?? 0), 0, Options.DesiredSize.Width, Parts));
            _box?.Arrange(new Rect(Side, BoxAt, Math.Max(0, final.Width - 2 * Side - AsideWidth), BoxHeight));
            _aside?.Arrange(_box == null ? default : new Rect(Math.Max(Side, final.Width - Side - _aside.DesiredSize.Width), BoxAt, _aside.DesiredSize.Width, BoxHeight));
            return final;
        }
    }
}
