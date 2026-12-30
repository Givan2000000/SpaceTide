using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A message on a page: what it is good to know there, with an action at most.  One to a list stands over it; one to the whole
    /// page over its strip, so that the list and its box begin at the same height on every page.  The cross at its end closes it
    /// until SpaceTide starts again; Settings can leave all of them out.
    /// </summary>
    public sealed class NoteBar : Border
    {
        readonly TextBlock _words = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 12, 0) };
        static readonly HashSet<string> Closed = new HashSet<string>();
        readonly Button _action, _close;
        Action _act;
        readonly Path _sign;
        bool _wanted;

        /// <summary>The name it is known by once closed; none, and it stays.</summary>
        public string Key { get; set; }

        /// <summary>It says what just happened: its cross closes that alone, and the next one shows.</summary>
        public bool Passing { get; set; }

        /// <summary>It is a warning: an amber sign stands before it.</summary>
        public bool Warns
        {
            set
            {
                _sign.Data = Visuals.Icon(value ? "IcAlert" : "IcInfo");
                _sign.Fill = V.Res(value ? "Warning" : "Text2");
            }
        }

        /// <summary>It is under the sections of a page instead of in one.</summary>
        public bool Alone
        {
            set
            {
                BorderThickness = value ? new Thickness(0, Pane.Line, 0, 0) : new Thickness(0, 0, 0, 1);
                SetResourceReference(BorderBrushProperty, value ? "SectionLine" : "Line");
            }
        }

        /// <summary>It was closed, or is open again.</summary>
        internal event Action Closing;

        /// <summary>There is something to say, but it was closed.</summary>
        internal bool Silenced => _wanted && Visibility != Visibility.Visible;

        /// <summary>Opens it again after it was closed.</summary>
        internal void ShowAgain()
        {
            Closed.Remove(Key);
            Visibility = _wanted ? Visibility.Visible : Visibility.Collapsed;
            Closing?.Invoke();
        }

        public NoteBar()
        {
            Visibility = Visibility.Collapsed;
            Padding = new Thickness(21, 5, 9, 5);
            BorderThickness = new Thickness(0, 0, 0, Pane.Line);
            SetResourceReference(BackgroundProperty, "Elevated");
            SetResourceReference(BorderBrushProperty, "SectionLine");
            _sign = V.Icon("IcInfo", 14, V.Res("Text2"));
            _sign.Margin = new Thickness(0, .5, 0, -.5);   // center on the letters in both odd and even row heights
            _action = V.Button("", (s, e) => _act?.Invoke(), "Chip");
            _action.Margin = new Thickness(12, 0, 8, 0);
            _close = V.Button(null, (s, e) => Hide(), "CloseButton");
            DockPanel.SetDock(_sign, Dock.Left);
            DockPanel.SetDock(_close, Dock.Right);
            DockPanel.SetDock(_action, Dock.Right);
            Child = new DockPanel { Children = { _sign, _close, _action, _words } };
        }

        /// <param name="text">What it says; null while there is nothing to say.</param>
        /// <param name="first">Its first sentence, where that is what counts.</param>
        internal void Show(string text, string action = null, Action act = null, string first = null)
        {
            _wanted = !string.IsNullOrEmpty(text);
            _words.Text = text ?? "";
            if (_wanted && first != null)
            {
                _words.Text = "";
                _words.Inlines.Add(new Run(first) { FontWeight = FontWeights.SemiBold });
                _words.Inlines.Add(new Run("  " + text));
            }
            _action.Content = action;
            _action.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            _act = act;
            _close.Visibility = Key == null && !Passing ? Visibility.Collapsed : Visibility.Visible;
            Visibility = _wanted && (Key == null || Settings.Current.ShowNotes && !Closed.Contains(Key)) ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void Hide()
        {
            if (Key != null) Closed.Add(Key);
            Visibility = Visibility.Collapsed;
            Closing?.Invoke();
        }
    }
}
