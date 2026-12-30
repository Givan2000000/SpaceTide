using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>How long something took, with a stopwatch: beside every result, on every page.</summary>
    public sealed class Took : StackPanel
    {
        readonly TextBlock _text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        readonly Path _watch = V.Icon("IcTimer", 13, V.Res("Text2"));

        /// <summary>Its letters, where those beside it are smaller than usual.</summary>
        public double Letters
        {
            set
            {
                _text.FontSize = value;
                _watch.Margin = V.Space(right: 4);
            }
        }

        public Took()
        {
            Orientation = Orientation.Horizontal;
            Visibility = Visibility.Collapsed;
            ToolTip = Words.Get("How long this took");
            _watch.Style = V.StyleOf("SmallMark");
            Children.Add(_watch);
            _text.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            Children.Add(_text);
        }

        /// <summary>The words, such as "Fast scan in 2.8 s"; none hides the whole.</summary>
        public string Text
        {
            get => _text.Text;
            set
            {
                if (_text.Text == (value ?? "")) return;
                _text.Text = value ?? "";
                Visibility = _text.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetName(this, _text.Text);
            }
        }

        internal void Show(TimeSpan? time) => Text = time == null ? "" : Format.Duration(time.Value);

        internal void Search(TimeSpan? elapsed)
        {
            Show(elapsed);
            if (elapsed.HasValue) ToolTip = Words.Get("Search") + ", " + Words.Get("Elapsed time") + ": " + Text;
        }
    }
}
