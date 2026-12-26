using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>One end of a comparison: a button with the date of its scan, which opens what can be chosen, and beside it the
    /// steps to the scan before and after.  The arrow keys step too.</summary>
    public sealed class ScanEnd : StackPanel
    {
        readonly Run _date = new Run { FontWeight = FontWeights.SemiBold };
        readonly string _name;
        internal readonly Button Face, Back, On;

        internal event Action<int> Stepped;

        /// <param name="name">"From" or "To".</param>
        internal ScanEnd(string name)
        {
            _name = name;
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
            var caption = new Run(name + "  ");
            caption.SetResourceReference(TextElement.ForegroundProperty, "Text2");
            var arrow = new System.Windows.Shapes.Path { Style = V.StyleOf("DropdownChevron") };
            Face = new Button
            {
                Padding = V.Space(10, 0, 9, 1), Height = 27, FontSize = 12.5,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { V.Icon("IcCalendar", 13, V.Res("Text2")), new TextBlock { Margin = V.Space(left: 8), Inlines = { caption, _date } }, arrow },
                },
            };
            Face.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Left && e.Key != Key.Right) return;
                Stepped?.Invoke(e.Key == Key.Left ? -1 : 1);
                e.Handled = true;
            };
            Back = Step("IcArrowLeft", "IcArrowRight", -1);
            On = Step("IcArrowRight", "IcArrowLeft", 1);
            // (the chart runs from left to right in every language, and these go along it; its icons are turned over by then)
            Children.Add(Face);
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, Children = { Back, On } });
        }

        Button Step(string icon, string turned, int way)
        {
            var step = new Button { Width = 26, Height = 27, Padding = new Thickness(0), Margin = V.Space(left: 4), Content = V.Icon(Reading.FromRight ? turned : icon, 12, V.Res("Text2")) };
            step.ToolTip = Words.Get(way < 0 ? "The scan before (Left arrow)" : "The scan after (Right arrow)");
            AutomationProperties.SetName(step, _name + ": " + step.ToolTip);
            ToolTipService.SetShowOnDisabled(step, true);
            step.Click += (s, e) => Stepped?.Invoke(way);
            return step;
        }

        internal void Show(string date, string whole)
        {
            _date.Text = date;
            Face.ToolTip = _name + " " + whole;
            AutomationProperties.SetName(Face, _name + " " + whole);
        }
    }
}
