using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>The tabs over a list, each a button with a cross, and one that adds another.  Those there is no room for, the ones
    /// furthest from the one on show first, stand in the menu of "…".</summary>
    internal sealed class TabStrip : OneLine
    {
        readonly Button _more, _add;
        List<Button> _tabs = new List<Button>();
        IList<(string Name, string Tip)> _named;
        int _current;

        internal event Action<int> Chosen, Closed;
        internal event Action Added;
        internal Func<int, ContextMenu> MenuOf;

        public TabStrip()
        {
            Gap = 2;
            ClipToBounds = true;
            _more = Sign("IcMore", Words.Get("More tabs"));
            _more.Click += (s, e) => ButtonMenu.Toggle(_more, () =>
            {
                var menu = new ContextMenu { MaxWidth = 420 };
                var m = new PageMenu(menu.Items);
                for (int i = 0; i < _tabs.Count; i++)
                    if (LeavesOut(_tabs[i]))
                    {
                        int at = i;
                        m.Add(_named[i].Name.Replace("_", "__"), () => Chosen?.Invoke(at), "IcFolder", tip: _named[i].Tip);
                    }
                return menu;
            });
            Rest = _more;
            _add = Sign("IcPlus", Words.Get("New tab"));
            _add.Click += (s, e) => Added?.Invoke();
        }

        static Button Sign(string icon, string tip)
        {
            var button = new Button { Style = V.StyleOf("IconButton"), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            button.Content = V.SignOn(button, icon, 11);
            return button;
        }

        internal void Show(IList<(string Name, string Tip)> tabs, int current)
        {
            if (_named != null && _current == current && _named.SequenceEqual(tabs)) return;
            bool closes = tabs.Count > 1;   // (with its only tab the panel is closed, by the cross of its own)
            (_named, _current) = (tabs, current);
            Children.Clear();
            _tabs = new List<Button>();
            for (int i = 0; i < tabs.Count; i++)
            {
                var tab = Tab(tabs[i].Name, tabs[i].Tip, i, i == current, closes);
                SetDrop(tab, i == current ? 0 : i > current ? 2 * (i - current) : 2 * (current - i) + 1);
                _tabs.Add(tab);
                Children.Add(tab);
            }
            Children.Add(_more);
            Children.Add(_add);
        }

        Button Tab(string name, string tip, int at, bool current, bool closes)
        {
            var text = new TextBlock { Text = name, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal };
            var row = new DockPanel();
            var tab = new Button { Style = V.StyleOf("Bare"), MinHeight = 28, Padding = V.Space(10, 2, closes ? 3 : 10, 3), Content = row, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            Button close = null;
            AutomationProperties.SetName(tab, name);
            if (closes)
            {
                close = new Button { Style = V.StyleOf("CloseButton"), Width = 20, Height = 20, Padding = new Thickness(5), Margin = V.Space(left: 4), ToolTip = Words.Get("Close tab"), Focusable = false };
                close.Click += (s, e) =>
                {
                    e.Handled = true;
                    Closed?.Invoke(at);
                };
                DockPanel.SetDock(close, Dock.Right);
                row.Children.Add(close);
                tab.MouseDown += (s, e) =>
                {
                    if (e.ChangedButton != MouseButton.Middle) return;
                    e.Handled = true;
                    Closed?.Invoke(at);
                };
            }
            row.Children.Add(text);
            string ink = current ? "Text" : "Text2";
            if (current) tab.SetResourceReference(Control.BackgroundProperty, "Elevated");
            tab.SetResourceReference(Control.ForegroundProperty, ink);
            close?.SetResourceReference(Control.ForegroundProperty, ink);
            text.SetResourceReference(TextBlock.ForegroundProperty, ink);
            tab.Click += (s, e) => Chosen?.Invoke(at);
            tab.ContextMenu = new ContextMenu();
            tab.ContextMenuOpening += (s, e) => tab.ContextMenu = MenuOf(at);
            return tab;
        }

        /// <summary>The tab this part of it belongs to; -1 for none.</summary>
        internal int TabAt(DependencyObject part) => _tabs.FindIndex(tab => tab == part || tab.IsAncestorOf(part));
        internal Button this[int at] => _tabs[at];

        /// <summary>This place of the strip is on its tabs, not before or after them.</summary>
        internal bool OnTabs(double x)
        {
            var last = _tabs.FindLast(tab => !LeavesOut(tab));
            return x >= 0 && x < last.TranslatePoint(new Point(last.ActualWidth, 0), this).X;
        }

        /// <summary>Where a tab let go at this place of the strip comes in, and the line that shows it.</summary>
        internal int Before(double x, out Rect line)
        {
            var seen = _tabs.FindAll(tab => !LeavesOut(tab));
            int at = seen.FindIndex(tab => x < tab.TranslatePoint(new Point(tab.ActualWidth / 2, 0), this).X);
            var beside = at < 0 ? seen[seen.Count - 1] : seen[at];
            double edge = beside.TranslatePoint(new Point(at < 0 ? beside.ActualWidth : 0, 0), this).X;
            line = new Rect(Math.Max(0, edge - 2), (ActualHeight - beside.ActualHeight) / 2, 4, beside.ActualHeight);
            return _tabs.IndexOf(beside) + (at < 0 ? 1 : 0);
        }
    }
}
