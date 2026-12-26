using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>Buttons spread over the whole width, each as wide as its words.  Where there is no room for all, the last ones are left out,
    /// rather than words cut.</summary>
    internal sealed class EvenRow : Panel
    {
        const double Least = 6;
        int _shown;

        protected override Size MeasureOverride(Size room)
        {
            foreach (UIElement child in InternalChildren) child.Measure(new Size(double.PositiveInfinity, room.Height));
            double width = -Least;
            _shown = 0;
            foreach (UIElement child in InternalChildren)
            {
                if ((width += Least + child.DesiredSize.Width) > room.Width) break;
                _shown++;
            }
            return new Size(double.IsInfinity(room.Width) ? Math.Max(0, width) : 0, InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max());
        }

        protected override Size ArrangeOverride(Size size)
        {
            var shown = InternalChildren.Cast<UIElement>().Take(_shown).ToList();
            double gap = shown.Count < 2 ? 0 : (size.Width - shown.Sum(child => child.DesiredSize.Width)) / (shown.Count - 1), x = 0;
            foreach (UIElement child in InternalChildren)
            {
                bool fits = _shown-- > 0;
                child.Arrange(fits ? new Rect(x, 0, child.DesiredSize.Width, size.Height) : default);
                if (fits) x += child.DesiredSize.Width + gap;
            }
            _shown = shown.Count;
            return size;
        }
    }
}
