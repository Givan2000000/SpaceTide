using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// A guide, beside what it explains (MainWindow.Guide.cs): its topics one under the other, each opened and closed by its name,
    /// the first one open.  What it gives as an example can be used with a click, or copied.
    /// </summary>
    sealed class GuidePane : Decorator
    {
        readonly StackPanel _topics = new StackPanel();
        StackPanel _body;

        internal GuidePane(string title)
        {
            var name = V.Text(title);
            name.Style = V.StyleOf("PaneTitle");
            var sign = V.Icon("IcInfo", 13, V.Res("Text2"));
            sign.Margin = V.Space(right: 9);
            DockPanel.SetDock(sign, Dock.Left);
            var close = new Button { Style = V.StyleOf("CloseButton") };
            Controls.Pane.SetCloses(close, true);
            close.Click += (s, e) => (Window.GetWindow(this) as MainWindow)?.ShowGuide(null);
            DockPanel.SetDock(close, Dock.Right);
            var head = new Border { Style = V.StyleOf("PaneHead"), Child = new DockPanel { Children = { close, sign, name } } };
            DockPanel.SetDock(head, Dock.Top);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _topics };
            Child = new Controls.Pane { Child = new DockPanel { Children = { head, scroll } } };
        }

        internal IEnumerable<Expander> Topics => _topics.Children.OfType<Expander>();

        /// <summary>Begins a topic: what is added next belongs to it.</summary>
        internal void Section(string name, string of = null)
        {
            _body = new StackPanel { Margin = new Thickness(0, 8, 0, 10) };
            _topics.Children.Add(new Expander { Style = V.StyleOf("Topic"), Header = Words.Get(name) + (of == null ? "" : " (" + of + ")"), Content = _body, IsExpanded = _topics.Children.Count == 0 });
        }

        internal void Line(string text)
        {
            var block = V.Text(Words.Get(text), "Sub");
            block.TextWrapping = TextWrapping.Wrap;
            block.LineHeight = 18;
            bool afterRow = _body.Children.Count > 0 && _body.Children[_body.Children.Count - 1] is Border;
            block.Margin = new Thickness(14, afterRow ? 8 : 0, 12, 8);
            _body.Children.Add(block);
        }

        /// <summary>
        /// A variable or a rule and what it gives.
        /// </summary>
        /// <param name="act">The word that uses it, and what it does.</param>
        /// <param name="copy">It is something to type: it can be copied.</param>
        /// <param name="below">It is long: what it gives stands under it instead of beside it.</param>
        internal void Row(string label, string description, string example, string act, Action use, bool copy = true, bool below = false, string icon = null)
        {
            var name = copy ? Syntax(label) : V.Text(Words.Get(label), weight: FontWeights.SemiBold);
            if (!below) name.Width = copy ? 138 : 122;
            name.TextWrapping = TextWrapping.Wrap;
            var meaning = V.Text(Words.Get(description), "Sub");
            meaning.TextWrapping = TextWrapping.Wrap;
            if (example != null)
            {
                meaning.Inlines.Add(new Run(Reading.To));
                meaning.Inlines.Add(new Run(example) { Foreground = V.Res("Text") });
            }
            name.VerticalAlignment = meaning.VerticalAlignment = VerticalAlignment.Center;
            var row = new DockPanel { MinHeight = 28, Margin = new Thickness(14, 2, 6, 2) };
            if (copy)
            {
                var button = Copy(label);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
            }
            var link = V.Button(Words.Get(act), (s, e) => use(), "Chip");
            link.Margin = new Thickness(12, 0, copy ? 0 : 6, 0);
            AutomationProperties.SetName(link, Words.Get(act) + " " + name.Text);
            DockPanel.SetDock(link, Dock.Right);
            row.Children.Add(link);
            if (icon != null)
            {
                var sign = V.Icon(icon, 14, V.Res("Text2"));
                sign.Margin = V.Space(right: 9);
                row.Children.Add(sign);
            }
            if (below) row.Children.Add(new StackPanel { Margin = V.Space(top: 3, bottom: 5), Children = { name, meaning } });
            else
            {
                row.Children.Add(name);
                row.Children.Add(meaning);
            }
            var ground = new Border { Background = Brushes.Transparent, Child = row };
            ground.MouseEnter += (s, e) => ground.Background = V.Res("HoverOverlay");
            ground.MouseLeave += (s, e) => ground.Background = Brushes.Transparent;
            _body.Children.Add(ground);
        }

        static TextBlock Syntax(string text)
        {
            var code = V.Text(text, size: 12.5, brush: V.Res("Text"));
            code.FontFamily = new FontFamily("Consolas");
            code.FlowDirection = FlowDirection.LeftToRight;
            return code;
        }

        static Button Copy(string text)
        {
            var icon = V.Icon("IcCopy", 15, V.Res("Text2"));
            var button = new Button { Style = V.StyleOf("IconButton"), Content = icon, ToolTip = Words.Get("Copy"),
                VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 4) };
            AutomationProperties.SetName(button, Words.Get("Copy") + " " + text);
            button.Click += async (s, e) =>
            {
                if (!Actions.CopyText(text, Window.GetWindow(button))) return;
                var check = V.Icon("IcCheck", 15, V.Res("Text"));
                button.Content = check;
                await Task.Delay(1500);
                if (button.Content == check) button.Content = icon;
            };
            return button;
        }
    }
}
