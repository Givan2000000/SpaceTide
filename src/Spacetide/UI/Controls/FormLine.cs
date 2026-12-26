using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A line of a form: a caption and its field, and further pairs beside them.  Where they have no room beside each other each
    /// pair has a line of its own, every caption and every field at the same left edge as those of the other lines.
    /// </summary>
    internal sealed class FormLine : Panel
    {
        const double Near = 8, Apart = 14, Least = 28;

        readonly (TextBlock Caption, FrameworkElement Field)[] _pairs;
        bool _stacked;

        /// <summary>The room for the captions at the left edge, the gap after them included: the same in every line of a form.</summary>
        internal double Captions { get; set; }

        internal FormLine(params (TextBlock Caption, FrameworkElement Field)[] pairs)
        {
            _pairs = pairs;
            foreach (var (caption, field) in pairs)
            {
                if (caption != null) Children.Add(caption);
                Children.Add(field);
            }
        }

        /// <summary>The room its widest caption asks for.</summary>
        internal double CaptionRoom()
        {
            double most = 0;
            foreach (var (caption, _) in _pairs)
            {
                caption?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (caption != null) most = Math.Max(most, caption.DesiredSize.Width);
            }
            return most + Near;
        }

        static double High(UIElement part) => Math.Max(Least, part.DesiredSize.Height);

        protected override Size MeasureOverride(Size available)
        {
            double room = Math.Max(0, available.Width - Captions), wide = 0;
            var open = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (var (caption, field) in _pairs)
            {
                caption?.Measure(open);
                field.Measure(_pairs.Length == 1 ? new Size(room, open.Height) : open);
                if (wide > 0) wide += Apart + (caption == null ? 0 : caption.DesiredSize.Width + Near);
                wide += field.DesiredSize.Width;
            }
            _stacked = _pairs.Length > 1 && wide > room;
            if (_stacked)
                foreach (var pair in _pairs) pair.Field.Measure(new Size(room, open.Height));
            return new Size(Math.Min(available.Width, Captions + wide), _stacked ? _pairs.Sum(pair => High(pair.Field)) : _pairs.Max(pair => High(pair.Field)));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double x = 0, y = 0;
            foreach (var (caption, field) in _pairs)
            {
                double height = _stacked ? High(field) : final.Height, before = x == 0 ? Captions : caption == null ? 0 : caption.DesiredSize.Width + Near;
                caption?.Arrange(new Rect(x, y, Math.Max(0, before - Near), height));
                x += before;
                field.Arrange(new Rect(x, y, _pairs.Length == 1 || _stacked ? Math.Max(0, final.Width - x) : field.DesiredSize.Width, height));
                if (_stacked) (x, y) = (0, y + height);
                else x += field.DesiredSize.Width + Apart;
            }
            return final;
        }
    }
}
