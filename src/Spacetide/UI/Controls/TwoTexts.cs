using System;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a rule does and what it gives, on one line: the first has the room it asks for as far as there is any, the second all
    /// that is left, at the end of the line.  Rules of one kind are told apart by the first alone, so a name that is only the
    /// example of the second gives way to it, down to nothing.  A second that says why there is no name is always read whole.
    /// </summary>
    public sealed class TwoTexts : Panel
    {
        const double Least = 48;   // less than this of a name says nothing

        protected override Size MeasureOverride(Size available)
        {
            UIElement first = InternalChildren[0], second = InternalChildren[1];
            double most = available.Width;
            if (DiffText.GetLine(second)?.KeepInView != true)
            {
                second.Measure(new Size(double.PositiveInfinity, available.Height));
                most = Math.Max(0, available.Width - second.DesiredSize.Width);
            }
            first.Measure(new Size(most, available.Height));
            _rest = available.Width - first.DesiredSize.Width;
            if (_rest < Least) _rest = 0;
            second.Measure(new Size(_rest, available.Height));
            return new Size(available.Width, Math.Max(first.DesiredSize.Height, second.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double first = InternalChildren[0].DesiredSize.Width;
            InternalChildren[0].Arrange(new Rect(0, 0, first, final.Height));
            // (nothing of it: WPF would draw it over the first)
            InternalChildren[1].Opacity = _rest > 0 ? 1 : 0;
            InternalChildren[1].Arrange(new Rect(first, 0, Math.Max(0, final.Width - first), final.Height));
            return final;
        }

        double _rest;
    }
}
