using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Spacetide.UI.Controls
{
    public sealed class SectionHandle : Thumb
    {
        public static readonly DependencyProperty DirectionsProperty = DependencyProperty.Register(nameof(Directions),
            typeof(string), typeof(SectionHandle), new PropertyMetadata("↔ ↕"));

        public string Directions
        {
            get => (string)GetValue(DirectionsProperty);
            set => SetValue(DirectionsProperty, value);
        }
    }

    /// <summary>Which side a drag means, the same for everything that is moved: the outer part of a place is its side, and so is all
    /// beyond it, however far. It has to have gone that way, though: where a thing was taken hold of, no side was chosen yet.</summary>
    internal sealed class DragWay
    {
        /// <summary>How much of a place each of its sides has; only what is beyond it; not even that.</summary>
        internal const double Outer = 1 / 3.0, Beyond = 0, Never = double.NegativeInfinity;
        const double Least = 48, Near = 24;   // (less is a hand that is not quite steady)
        internal static readonly Dock[] Sides = { Dock.Left, Dock.Top, Dock.Right, Dock.Bottom };
        Rect _been;

        internal DragWay(Point start) => _been = new Rect(start, start);

        internal void To(Point at) => _been.Union(at);

        /// <summary>It is where it was taken hold of, still or again: there it stays as it was.</summary>
        internal static bool Back(Vector moved) => moved.Length < Near;

        /// <summary>It came nearer to this side, from the farthest it was from there.</summary>
        internal bool Towards(Dock side, Point at) => side switch
        {
            Dock.Left => _been.Right - at.X, Dock.Right => at.X - _been.Left, Dock.Top => _been.Bottom - at.Y, _ => at.Y - _been.Top
        } >= Least;

        /// <summary>It went up or down (for those two sides), or to the left or right, at all.</summary>
        internal bool Along(Dock side) => (side is Dock.Left or Dock.Right ? _been.Width : _been.Height) >= Least;

        /// <summary>The side the pointer is at; null for none.</summary>
        /// <param name="part">How much of the place each side has.</param>
        internal static Dock? Side(Rect place, Point at, Func<Dock, double> part)
        {
            Dock? found = null;
            double nearest = double.MaxValue;
            foreach (var side in Sides)
            {
                // measured by the size of the place: in pixels, a wide one would be mostly left and right
                double off = side switch
                {
                    Dock.Left => (at.X - place.Left) / place.Width, Dock.Right => (place.Right - at.X) / place.Width,
                    Dock.Top => (at.Y - place.Top) / place.Height, _ => (place.Bottom - at.Y) / place.Height
                };
                if (off >= part(side)) continue;
                // in a corner, up and down go before left and right: those have all the height between them
                if (off > 0 && side is Dock.Top or Dock.Bottom) off /= 2;
                if (off < nearest) (found, nearest) = (side, off);
            }
            return found;
        }

        /// <summary>The nearest point of a place.</summary>
        internal static Point Into(Rect place, Point at) => place.IsEmpty ? at :
            new Point(Math.Max(place.Left, Math.Min(at.X, place.Right)), Math.Max(place.Top, Math.Min(at.Y, place.Bottom)));

        /// <summary>How far a place is from a point; less than 0 in it.</summary>
        internal static double Off(Rect place, Point at) => Math.Max(Math.Max(place.Left - at.X, at.X - place.Right), Math.Max(place.Top - at.Y, at.Y - place.Bottom));
    }

    /// <summary>One drag. The overlays ignore input, so the live sections never move under a captured pointer.
    /// A VisualBrush can show both destinations without copying a large list or reopening a chart.</summary>
    internal sealed class MovePreview
    {
        readonly FrameworkElement _host;
        readonly MainWindow _window;
        readonly Canvas _targets, _guides;
        readonly Border[] _choices = new Border[4];
        readonly Rect[] _hits = new Rect[4];
        readonly FrameworkElement _source;
        readonly string _name;
        Border _ghost;
        readonly Rect _area;
        readonly bool _temporary;
        readonly string _moving;
        readonly Func<FrameworkElement, FrameworkElement> _picture;
        readonly bool _animate = Settings.Current.Animations;
        // At most one set of visuals per section reached in this drag. No page keeps them after release.
        sealed class Preview
        {
            internal Border Frame, Backing, Label, Outline;
            internal Rect Start;
        }
        readonly Dictionary<FrameworkElement, Preview> _panels = new Dictionary<FrameworkElement, Preview>();
        readonly Border[] _covers = new Border[2];
        AnimationClock _scale, _fade;
        int _covered;
        Rect _compass = Rect.Empty;
        int _target = -1;
        static readonly string[] Arrows = { "→", "↓", "←", "↑" };
        static string Arrow(ChartPosition side) => Arrows[(int)Reading.Side(side)];

        /// <param name="host">A grid, or anything else that brings its own two layers.</param>
        /// <param name="source">What a small picture follows the pointer of, where nothing is meant; null for none.</param>
        /// <param name="allowed">The directions of the guide in the middle; null for no guide.</param>
        /// <param name="picture">What is drawn for each (null: nothing), in its own size as it will be there; without this each itself, made to fit.</param>
        internal MovePreview(FrameworkElement host, FrameworkElement source, string name, bool[] allowed, Canvas targets = null, Canvas guides = null,
            Func<FrameworkElement, FrameworkElement> picture = null)
        {
            _picture = picture;
            _host = host;
            _source = source;
            _name = name;
            _window = Window.GetWindow(host) as MainWindow;
            _area = new Rect(host.RenderSize);
            if (_window != null && _window.ViewHost.IsAncestorOf(host))
                _area.Intersect(_window.ViewHost.TransformToDescendant(host).TransformBounds(new Rect(_window.ViewHost.RenderSize)));
            _temporary = targets == null;
            _targets = targets ?? Layer();
            _guides = guides ?? Layer();
            _moving = string.Format(Words.Get("Moving {0} (Esc cancels the drag)"), name);
            if (_window != null) _window.ArrangeHint.Text = _moving;
            if (allowed != null) Compass(allowed);
            _guides.Visibility = Visibility.Visible;
        }

        Canvas Layer()
        {
            var layer = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            var host = (Grid)_host;
            Grid.SetRowSpan(layer, Math.Max(1, host.RowDefinitions.Count));
            Grid.SetColumnSpan(layer, Math.Max(1, host.ColumnDefinitions.Count));
            Panel.SetZIndex(layer, 10);
            host.Children.Add(layer);
            return layer;
        }

        void Compass(bool[] allowed)
        {
            var grid = new Grid();
            for (int i = 0; i < 3; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            bool dock = allowed.All(a => a);
            string[] labels = { "Right", dock ? "Bottom" : "Down", "Left", dock ? "Top" : "Up" };
            for (int i = 0; i < 4; i++)
            {
                if (!allowed[i]) continue;
                var label = new TextBlock { Text = Arrow((ChartPosition)i) + "  " + Words.Get(labels[(int)Reading.Side((ChartPosition)i)]), FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.Live("Text"), HorizontalAlignment = HorizontalAlignment.Center };
                var button = _choices[i] = new LayoutBorder(7)
                {
                    Background = Theme.Live("Track"), Margin = new Thickness(2), Padding = new Thickness(10, 6, 10, 6),
                    Child = label
                };
                Grid.SetColumn(button, i == 0 ? 2 : i == 2 ? 0 : 1);
                Grid.SetRow(button, i == 1 ? 2 : i == 3 ? 0 : 1);
                grid.Children.Add(button);
            }
            var frame = new LayoutBorder(12)
            {
                Background = Theme.Live("Elevated"), BorderBrush = Theme.Live("BorderBrush"), BorderThickness = new Thickness(1),
                Padding = new Thickness(5), Child = grid,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .36 }
            };
            _guides.Children.Add(frame);
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = frame.DesiredSize;
            Canvas.SetLeft(frame, _area.X + (_area.Width - size.Width) / 2);
            Canvas.SetTop(frame, _area.Y + (_area.Height - size.Height) / 2);
            // The first mouse move can already be over an arrow, before the next layout pass.
            _compass = new Rect(Canvas.GetLeft(frame), Canvas.GetTop(frame), size.Width, size.Height);
            frame.Arrange(_compass);
            for (int i = 0; i < _choices.Length; i++)
                if (_choices[i] is Border button)
                    _hits[i] = new Rect(button.TranslatePoint(new Point(), frame) + (Vector)_compass.TopLeft, button.RenderSize);
        }

        internal ChartPosition? GuideAt(Point point)
        {
            for (int i = 0; i < _choices.Length; i++)
            {
                if (_choices[i] != null && _hits[i].Contains(point))
                    return (ChartPosition)i;
            }
            return null;
        }

        internal static bool Moved(DragDeltaEventArgs e) => !DragWay.Back(new Vector(e.HorizontalChange, e.VerticalChange));

        /// <summary>The nearest point that is in sight here: outside, the pointer means what it is next to.</summary>
        internal Point Inside(Point point) => DragWay.Into(_area, point);

        // Only the small outline follows the pointer. A drag straight to a destination never needs it.
        internal bool Select(int target, Point pointer, ChartPosition? direction = null, string hint = null)
        {
            bool show = target >= 0;
            if (!show && _source != null)
            {
                if (_ghost == null)
                {
                    _ghost = Frame(_source, true, Stretch.Uniform, out _);
                    ((Grid)_ghost.Child).Children.Add(Caption(_name, true));
                    _ghost.Width = Math.Min(174, _area.Width);
                    _ghost.Height = Math.Min(76, _area.Height);
                    _guides.Children.Insert(0, _ghost);
                }
                _ghost.Visibility = Visibility.Visible;
                Canvas.SetLeft(_ghost, Math.Max(_area.Left, Math.Min(pointer.X + 14, _area.Right - _ghost.Width)));
                Canvas.SetTop(_ghost, Math.Max(_area.Top, Math.Min(pointer.Y + 18, _area.Bottom - _ghost.Height)));
            }
            if (target == _target) return false;
            _target = target;
            _scale = _fade = null;
            // Crossing from one destination to another can interrupt a swap halfway through.
            _covered = 0;
            if (show)
                foreach (var panel in _panels.Values)
                {
                    var frame = panel.Frame;
                    panel.Start = _animate && frame.IsVisible && frame.IsArrangeValid
                        ? frame.TransformToAncestor(_targets).TransformBounds(new Rect(frame.RenderSize)) : Rect.Empty;
                    // Unlike the two docked panes, a chart or list may cease to be part of the swap.
                    if (_temporary) frame.Visibility = Visibility.Collapsed;
                    if (panel.Outline != null) panel.Outline.Visibility = Visibility.Collapsed;
                }
            _targets.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && _ghost != null) _ghost.Visibility = Visibility.Collapsed;
            if (_window != null) _window.ArrangeHint.Text = hint ?? _moving;
            for (int i = 0; i < _choices.Length; i++)
            {
                if (_choices[i] == null) continue;
                bool selected = direction == (ChartPosition)i;
                _choices[i].Background = Theme.Live(selected ? "ButtonFill" : "Track");
                ((TextBlock)_choices[i].Child).Foreground = Theme.Live(selected ? "ButtonInk" : "Text");
            }
            return show;
        }

        /// <summary>Nothing of it is on show until the next place: what happens here is shown another way.</summary>
        internal void Rest()
        {
            _target = -2;
            _targets.Visibility = Visibility.Collapsed;
            if (_ghost != null) _ghost.Visibility = Visibility.Collapsed;
        }

        static Border Frame(FrameworkElement picture, bool primary, Stretch stretch, out Border backing)
        {
            var content = new Grid { ClipToBounds = true };
            backing = new LayoutBorder(7) { Background = Theme.Live("Panel") };
            content.Children.Add(backing);
            if (picture != null) content.Children.Add(new LayoutBorder(7)
            {
                Background = new VisualBrush(picture) { AutoLayoutContent = false, Stretch = stretch, Opacity = .62,
                    AlignmentX = stretch == Stretch.None ? AlignmentX.Left : AlignmentX.Center, AlignmentY = stretch == Stretch.None ? AlignmentY.Top : AlignmentY.Center }
            });
            if (primary) content.Children.Add(new LayoutBorder(7) { Background = Theme.Live("AccentSoft"), Opacity = .8 });
            return new LayoutBorder(9)
            {
                Child = content,
                BorderBrush = Theme.Live(primary ? "Accent" : "Muted"), BorderThickness = new Thickness(primary ? 3 : 2)
            };
        }

        static Border Caption(string name, bool primary)
        {
            return new LayoutBorder(9)
            {
                Background = Theme.Live(primary ? "ButtonFill" : "Elevated"),
                BorderBrush = Theme.Live(primary ? "Accent" : "Muted"), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(14, 7, 14, 7),
                Child = new TextBlock
                {
                    Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Theme.Live(primary ? "ButtonInk" : "Text")
                }
            };
        }

        // Hide the old divider too when the new split comes to a different place.
        internal void Cover(Rect area)
        {
            var backing = _covers[_covered];
            if (backing == null)
            {
                _covers[_covered] = backing = new Border { Background = Theme.Live("Bg") };
                Panel.SetZIndex(backing, -2);
                _targets.Children.Add(backing);
            }
            _covered++;
            backing.Width = area.Width;
            backing.Height = area.Height;
            Canvas.SetLeft(backing, area.X);
            Canvas.SetTop(backing, area.Y);
        }

        /// <param name="begin">Where it comes from, for one that is not in the window yet.</param>
        internal void Place(FrameworkElement source, string name, Rect box, bool primary, ChartPosition? direction = null, Rect? begin = null)
        {
            if (!_panels.TryGetValue(source, out var panel))
            {
                panel = new Preview { Start = Rect.Empty, Label = Caption(name, primary) };
                panel.Frame = Frame(_picture == null ? source : _picture(source), primary, _picture == null ? Stretch.Uniform : Stretch.None, out panel.Backing);
                ((Grid)panel.Frame.Child).Children.Add(panel.Label);
                if (primary) Panel.SetZIndex(panel.Frame, 1);
                _targets.Children.Add(panel.Frame);
                _panels.Add(source, panel);
            }
            var frame = panel.Frame;
            frame.Visibility = Visibility.Visible;
            Canvas.SetLeft(frame, box.X);
            Canvas.SetTop(frame, box.Y);
            frame.Width = box.Width;
            frame.Height = box.Height;
            PlaceCaption(panel.Label, box, direction.HasValue ? Arrow(direction.Value) + "   " + name : name);
            if (!_animate) return;
            var start = panel.Start.IsEmpty ? begin ?? new Rect(source.TranslatePoint(new Point(), _host), source.RenderSize) : panel.Start;
            if (frame.HasAnimatedProperties)
            {
                frame.BeginAnimation(FrameworkElement.WidthProperty, null);
                frame.BeginAnimation(FrameworkElement.HeightProperty, null);
            }
            if ((start.TopLeft - box.TopLeft).LengthSquared > 2 || (start.BottomRight - box.BottomRight).LengthSquared > 2)
                Move(panel, start, box, primary);
            else
            {
                frame.RenderTransform = Transform.Identity;
                panel.Backing.BeginAnimation(UIElement.OpacityProperty, null);
                panel.Label.BeginAnimation(UIElement.OpacityProperty, null);
            }
        }

        void PlaceCaption(Border label, Rect box, string name)
        {
            var center = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
            box.Intersect(_area);
            if (box.IsEmpty || box.Width < 30 || box.Height < 24) { label.Visibility = Visibility.Collapsed; return; }
            label.Visibility = Visibility.Visible;
            ((TextBlock)label.Child).Text = name;
            label.MaxWidth = box.Width - 8;
            label.MaxHeight = box.Height - 4;
            label.Measure(new Size(box.Width, box.Height));
            var size = label.DesiredSize;
            var at = new Rect(box.X + (box.Width - size.Width) / 2, box.Y + (box.Height - size.Height) / 2, size.Width, size.Height);
            if (_compass.IntersectsWith(at))
            {
                if (box.Left + size.Width + 14 < _compass.Left) at.X = box.Left + 10;
                else at.Y = box.Top + 6;
            }
            label.RenderTransform = new TranslateTransform(at.X + size.Width / 2 - center.X, at.Y + size.Height / 2 - center.Y);
        }

        // Move the whole panel. Pull the two previews toward opposite edges as they pass each other.
        // Only a change of slot size needs layout, and only in the preview, never in the source list or chart.
        void Move(Preview panel, Rect start, Rect end, bool primary)
        {
            int duration = Settings.Current.Moves(300);
            var frame = panel.Frame;
            // Keep the destination visible even at the point where the two previews cross.
            if (panel.Outline == null)
            {
                panel.Outline = new LayoutBorder(9) { Background = Theme.Live("Panel"),
                    BorderBrush = frame.BorderBrush, BorderThickness = new Thickness(1), Opacity = .42 };
                Panel.SetZIndex(panel.Outline, -1);
                _targets.Children.Add(panel.Outline);
            }
            var outline = panel.Outline;
            outline.Visibility = Visibility.Visible;
            outline.Width = end.Width;
            outline.Height = end.Height;
            Canvas.SetLeft(outline, end.Left);
            Canvas.SetTop(outline, end.Top);
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            DoubleAnimation Slide(double from, double to, bool reverse = false)
            {
                var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(reverse ? duration / 2 : duration))
                    { EasingFunction = ease, AutoReverse = reverse, FillBehavior = FillBehavior.Stop };
                animation.Freeze();
                return animation;
            }
            if (start.Width != end.Width) frame.BeginAnimation(FrameworkElement.WidthProperty, Slide(start.Width, end.Width));
            if (start.Height != end.Height) frame.BeginAnimation(FrameworkElement.HeightProperty, Slide(start.Height, end.Height));

            var offset = start.TopLeft - end.TopLeft;
            double edge = primary ? 0 : 1;
            frame.RenderTransformOrigin = Math.Abs(offset.X) > Math.Abs(offset.Y) ? new Point(.5, edge) : new Point(edge, .5);
            var scale = new ScaleTransform();
            var travel = new TranslateTransform();
            frame.RenderTransform = new TransformGroup { Children = { scale, travel } };
            // Share clocks across all panels in this transition. Only the front backing turns translucent.
            if (primary) panel.Backing.BeginAnimation(UIElement.OpacityProperty, Slide(1, .62, true));
            _fade ??= (AnimationClock)Slide(1, 0, true).CreateClock(false);
            _scale ??= (AnimationClock)Slide(1, .84, true).CreateClock(false);
            panel.Label.ApplyAnimationClock(UIElement.OpacityProperty, _fade);
            scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, _scale);
            scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, _scale);
            if (offset.X != 0) travel.BeginAnimation(TranslateTransform.XProperty, Slide(offset.X, 0));
            if (offset.Y != 0) travel.BeginAnimation(TranslateTransform.YProperty, Slide(offset.Y, 0));
        }

        internal void Close()
        {
            if (_window != null) _window.ArrangeHint.Text = MainWindow.ArrangeInstructions;
            _guides.Visibility = _targets.Visibility = Visibility.Collapsed;
            _guides.Children.Clear();
            _targets.Children.Clear();
            if (!_temporary) return;
            ((Grid)_host).Children.Remove(_targets);
            ((Grid)_host).Children.Remove(_guides);
        }
    }
}
