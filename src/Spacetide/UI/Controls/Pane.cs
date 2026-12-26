using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// One section of a page: a panel in one shade.  Sections reach to the edges of the window and to each other, with a hard line
    /// between two of them.
    /// </summary>
    public sealed class Pane : Border
    {
        /// <summary>That line, and how far beside it a divider can be taken hold of.</summary>
        internal const double Line = 2, Grab = 3;

        /// <summary>On the cross that closes a section: pointed at, it shows what goes away with it by an outline.</summary>
        public static readonly DependencyProperty ClosesProperty = DependencyProperty.RegisterAttached("Closes", typeof(bool), typeof(Pane), new PropertyMetadata(false, (o, e) =>
        {
            var cross = (UIElement)o;
            Pane lit = null;   // (the cross may be gone from it by the time the pointer leaves)
            cross.MouseEnter += (s, a) =>
            {
                lit?.Light(default);
                lit = Of(cross, out var area);
                lit?.Light(area);
            };
            cross.MouseLeave += (s, a) =>
            {
                lit?.Light(default);
                lit = null;
            };
        }));
        public static bool GetCloses(DependencyObject cross) => (bool)cross.GetValue(ClosesProperty);
        public static void SetCloses(DependencyObject cross, bool value) => cross.SetValue(ClosesProperty, value);

        /// <summary>A part of a pane that has a cross of its own, which leaves the rest of the pane.</summary>
        public static readonly DependencyProperty PartProperty = DependencyProperty.RegisterAttached("Part", typeof(bool), typeof(Pane), new PropertyMetadata(false));
        public static bool GetPart(DependencyObject part) => (bool)part.GetValue(PartProperty);
        public static void SetPart(DependencyObject part, bool value) => part.SetValue(PartProperty, value);

        // What a cross closes, and the pane that shows it: the section around it, or the part of one.
        static Pane Of(DependencyObject cross, out Rect area)
        {
            FrameworkElement closed = null;
            for (var at = cross; at != null; at = at is Visual or Visual3D ? VisualTreeHelper.GetParent(at) : null)
            {
                if (closed == null && at is FrameworkElement part && (GetPart(part) || part is Pane { Plain: false })) closed = part;
                if (closed == null || at is not Pane pane) continue;
                area = closed == pane ? new Rect(pane.RenderSize) : closed.TransformToAncestor(pane).TransformBounds(new Rect(closed.RenderSize));
                area.Intersect(new Rect(pane.RenderSize));
                return pane;
            }
            area = default;
            return null;
        }

        readonly Outline _outline = new Outline();
        bool _plain;

        public Pane()
        {
            AddVisualChild(_outline);
            Plain = false;
        }

        /// <summary>No panel of its own: what is in it has several.</summary>
        public bool Plain
        {
            get => _plain;
            set
            {
                _plain = value;
                if (value) Background = null;
                else SetResourceReference(BackgroundProperty, "CardBg");
            }
        }

        void Light(Rect area) => _outline.Draw(area);

        /// <summary>What it outlines now, for the checks.</summary>
        internal Rect Lit => _outline.Area;

        protected override int VisualChildrenCount => base.VisualChildrenCount + 1;
        protected override Visual GetVisualChild(int index) => index < base.VisualChildrenCount ? base.GetVisualChild(index) : _outline;

        /// <summary>Over what is in the section.</summary>
        sealed class Outline : DrawingVisual
        {
            internal Rect Area { get; private set; }

            internal void Draw(Rect area)
            {
                Area = area;
                using var dc = RenderOpen();
                if (area.Width > Line && area.Height > Line) dc.DrawRectangle(null, new Pen(Theme.Live("Text2"), Line), Rect.Inflate(area, -Line / 2, -Line / 2));
            }

            protected override HitTestResult HitTestCore(PointHitTestParameters at) => null;
        }
    }
}
