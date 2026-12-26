using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>What a closed pane leaves at the edge it was closed to: its name, and a click brings it back.</summary>
    public sealed class PaneEdge : Button
    {
        readonly TextBlock _name = V.Text("", size: 12.5, brush: V.Res("Text"));

        readonly RotateTransform _turn = new RotateTransform(90);

        /// <summary>It stands at the page's start: the pane opens towards the end.</summary>
        internal bool AtStart { set => _turn.Angle = value ? 270 : 90; }

        public PaneEdge()
        {
            Style = V.StyleOf("Quiet");
            Width = 24;
            Margin = new Thickness(2, 5, 4, 5);
            Padding = new Thickness(0);
            VerticalAlignment = VerticalAlignment.Top;
            var arrow = V.Icon("IcChevronRight", 9, V.Res("Text"));
            arrow.LayoutTransform = _turn;
            arrow.Margin = new Thickness(0, 0, 8, 0);
            // (the margins are the upright button's, not the turned words')
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 12), LayoutTransform = new RotateTransform(90), Children = { arrow, _name },
            };
        }

        /// <summary>The pane it brings back.</summary>
        public string Pane
        {
            get => _name.Text;
            set
            {
                _name.Text = value;
                ToolTip = string.Format(Words.Get("Show {0}"), value);
                AutomationProperties.SetName(this, (string)ToolTip);
            }
        }
    }
}
