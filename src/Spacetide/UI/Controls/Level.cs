using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Keeps the words of a line on one line at every scale of the screen.  Each part of a line is centred by itself; at a scale
    /// like 125 % that leaves half pixels, which WPF rounds up for one part and down for the next, and the words beside each other
    /// stand a pixel apart.  The parts that came out so are moved by that pixel.  At 100 % none do, and nothing of this runs.
    /// </summary>
    static class Level
    {
        /// <summary>On what holds such a line: the head of a list or a pane, the row under the tabs.</summary>
        public static readonly DependencyProperty LineProperty = DependencyProperty.RegisterAttached(
            "Line", typeof(bool), typeof(Level), new PropertyMetadata(false, (o, e) =>
            {
                var line = (FrameworkElement)o;
                line.Loaded += (s, a) => Add(line);
                line.Unloaded += (s, a) => Lines.Remove(line);
                if (line.IsLoaded) Add(line);
            }));
        public static bool GetLine(DependencyObject o) => (bool)o.GetValue(LineProperty);
        public static void SetLine(DependencyObject o, bool value) => o.SetValue(LineProperty, value);

        static readonly HashSet<FrameworkElement> Lines = new HashSet<FrameworkElement>();
        static bool _watched;

        /// <summary>The letters are set for another scale now (<see cref="Reading.SetLetters"/>).</summary>
        internal static void Watch(FrameworkElement window)
        {
            if (_watched) return;
            _watched = true;
            window.LayoutUpdated += (s, e) => { foreach (var line in Lines) if (line.IsVisible) Adjust(line); };
        }

        static void Add(FrameworkElement line)
        {
            Lines.Add(line);
            if (_watched && line.IsVisible) Adjust(line);
        }

        static void Adjust(FrameworkElement line)
        {
            // where the words of the usual size belong: their capitals in the middle, as on every button
            double pixel = 1 / VisualTreeHelper.GetDpi(line).PixelsPerDip, at = (line is ListTop ? ListTop.Line : line.ActualHeight - (line as Border)?.BorderThickness.Bottom ?? 0) / 2 + 5;
            foreach (var part in Parts(line))
            {
                var words = Words(part);
                if (words == null) continue;
                var moved = part.RenderTransform as TranslateTransform;
                if (moved == null && !part.RenderTransform.Value.IsIdentity) continue;
                double now = words.TranslatePoint(new Point(0, words.BaselineOffset), line).Y - (moved?.Y ?? 0);
                double off = Math.Round((at - now) / pixel);
                double y = Math.Abs(off) <= 2 ? off * pixel : 0;   // (more than that: it is not of this line)
                if (Math.Abs(y - (moved?.Y ?? 0)) < 0.01) continue;
                if (moved == null || moved.IsFrozen) part.RenderTransform = new TranslateTransform(0, y);
                else moved.Y = y;
            }
        }

        static IEnumerable<FrameworkElement> Parts(DependencyObject of)
        {
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(of); i < n; i++)
            {
                if (!(VisualTreeHelper.GetChild(of, i) is FrameworkElement { IsVisible: true } child) || child is SearchBox) continue;
                if (child is Panel || child is ContentPresenter || child is Border { BorderBrush: null } || child.GetType() == typeof(ContentControl))
                    foreach (var part in Parts(child)) yield return part;
                else yield return child;
            }
        }

        static TextBlock Words(DependencyObject of)
        {
            if (of is TextBlock { Text: { Length: > 0 } } words) return words.ActualHeight < 24 ? words : null;
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(of); i < n; i++)
                if (VisualTreeHelper.GetChild(of, i) is UIElement { IsVisible: true } child && Words(child) is TextBlock found) return found;
            return null;
        }
    }
}
