using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Panels that fill a room together, side by side and over each other as the person put them.  One more takes its place from the one
    /// it is put beside, one that goes leaves its place to its neighbors, and the line between two gives more to one of them.  Only
    /// their places change: a panel is never taken out of the window for it, so a long list is not made again.
    /// </summary>
    internal sealed partial class PanelRoom : Panel
    {
        /// <summary>What a panel is to have at the least when another is put beside it, and when a line is moved.</summary>
        internal const double Wide = 220, High = 150, Least = 70;

        // a panel, or several parts side by side or (stacked) over each other
        sealed class Part
        {
            internal Part In;
            internal bool Stacked;
            internal readonly List<Part> Parts = new List<Part>();
            internal double Share = 1;
            internal FrameworkElement Of;
            internal Rect Place;
            internal double Length => In.Stacked ? Place.Height : Place.Width;
        }

        sealed class Line
        {
            internal GridSplitter Bar;
            internal Part In;
            internal int After;
            internal Rect Place;
        }

        Part _all;
        readonly List<Line> _lines = new List<Line>();
        readonly Border _mark = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed, BorderThickness = new Thickness(2) }, _veil = new Border { Opacity = .3 };
        // (the room as it would be, over the panels, and what follows the pointer over that: as in Arrange layout)
        readonly Canvas _ahead = Layer(), _over = Layer();
        readonly Border _hand = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1), Padding = new Thickness(10, 5, 10, 6) };
        Rect _marked;
        Point _at;

        /// <summary>A line was moved.</summary>
        internal event Action Resized;

        public PanelRoom()
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            _veil.SetResourceReference(Border.BackgroundProperty, "Accent");
            _mark.Child = _veil;
            _hand.SetResourceReference(Border.BackgroundProperty, "Elevated");
            _hand.SetResourceReference(Border.BorderBrushProperty, "Accent");
            _hand.SetResourceReference(Border.CornerRadiusProperty, "Radius5");
            SetZIndex(_hand, 3);
            foreach (var layer in new UIElement[] { _ahead, _over, _mark })
            {
                SetZIndex(layer, 2);
                Children.Add(layer);
            }
            Children.Add(_hand);
        }

        static Canvas Layer() => new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };

        // ------------------------------------------------------------------ which panels, and where

        static IEnumerable<Part> Panels(Part part) => part == null ? Enumerable.Empty<Part>() : part.Parts.Count == 0 ? new[] { part } : part.Parts.SelectMany(Panels);
        static Part Find(Part whole, FrameworkElement panel) => Panels(whole).First(part => part.Of == panel);

        /// <summary>The panels, from the first at the top left on.</summary>
        internal FrameworkElement[] Order => Panels(_all).Select(part => part.Of).ToArray();
        internal Rect PlaceOf(FrameworkElement panel) => Find(_all, panel).Place;

        /// <summary>The panel at this place: on a line, or a little outside the room, the one next to it.</summary>
        internal FrameworkElement At(Point at)
        {
            var next = Panels(_all).OrderBy(part => DragWay.Off(part.Place, at)).FirstOrDefault();
            return next != null && DragWay.Off(next.Place, at) <= 24 ? next.Of : null;
        }

        /// <summary>Puts a panel at this side of another, or of all of them; in a row of equal ones all stay equal.</summary>
        internal void Put(FrameworkElement panel, FrameworkElement beside, Dock side)
        {
            Put(ref _all, panel, beside, side);
            if (panel.Parent != this) Children.Add(panel);
            Renew();
        }

        static void Put(ref Part whole, FrameworkElement panel, FrameworkElement beside, Dock side)
        {
            var part = new Part { Of = panel };
            bool stacked = side is Dock.Top or Dock.Bottom, after = side is Dock.Right or Dock.Bottom;
            var next = whole == null ? null : beside == null ? whole : Find(whole, beside);
            if (next == null) whole = part;
            else
            {
                if (beside == null && next.Of == null && next.Stacked == stacked) next = next.Parts[after ? next.Parts.Count - 1 : 0];
                if (next.In == null || next.In.Stacked != stacked)
                {
                    var row = new Part { Stacked = stacked, Share = next.Share, In = next.In };
                    if (next.In == null) whole = row;
                    else next.In.Parts[next.In.Parts.IndexOf(next)] = row;
                    (next.In, next.Share) = (row, 1);
                    row.Parts.Add(next);
                }
                var all = next.In.Parts;
                if (all.All(one => Math.Abs(one.Share / all[0].Share - 1) < .02)) part.Share = all[0].Share;
                else part.Share = next.Share /= 2;
                part.In = next.In;
                all.Insert(all.IndexOf(next) + (after ? 1 : 0), part);
            }
        }

        /// <summary>Takes a panel away; <paramref name="moves"/>, it is put elsewhere in here.</summary>
        internal void Take(FrameworkElement panel, bool moves = false)
        {
            Take(ref _all, panel);
            if (!moves) Children.Remove(panel);
            Renew();
        }

        static void Take(ref Part whole, FrameworkElement panel)
        {
            var part = Find(whole, panel);
            var row = part.In;
            if (row == null) { whole = null; return; }
            row.Parts.Remove(part);
            if (row.Parts.Count == 1) Dissolve(ref whole, row, row.Parts[0]);
        }

        // One part is no row: it stands where the row stood.  A row in a row of the same way joins it.
        static void Dissolve(ref Part whole, Part row, Part last)
        {
            var over = row.In;
            (last.In, last.Share) = (over, row.Share);
            if (over == null) { whole = last; return; }
            int at = over.Parts.IndexOf(row);
            over.Parts.RemoveAt(at);
            if (last.Of != null || last.Stacked != over.Stacked) { over.Parts.Insert(at, last); return; }
            double all = last.Parts.Sum(one => one.Share);
            foreach (var one in last.Parts) (one.In, one.Share) = (over, row.Share * one.Share / all);
            over.Parts.InsertRange(at, last.Parts);
        }

        internal void Swap(FrameworkElement one, FrameworkElement other)
        {
            _carried?.Invoke(null);   // (what is on its way was meant for the room as it was)
            Swap(_all, one, other);
            InvalidateMeasure();
        }

        static void Swap(Part whole, FrameworkElement one, FrameworkElement other)
        {
            var (a, b) = (Find(whole, one), Find(whole, other));
            (a.Of, b.Of) = (b.Of, a.Of);
        }

        // ------------------------------------------------------------------ the room as it would be

        /// <summary>The panels with the places they would come to.  Nothing has moved for it.</summary>
        internal sealed class Plan
        {
            internal string Shape;
            internal (FrameworkElement Of, Rect Place)[] Places;

            /// <summary>The same panels beside and over each other, whatever each has of the room.</summary>
            internal bool Like(Plan other) => Shape == other.Shape && Places.Select(one => one.Of).SequenceEqual(other.Places.Select(one => one.Of));
        }

        // (made by the same steps on a copy, and laid out in the same way: what is shown is what comes)
        Plan Planned(Func<Part, Part> change)
        {
            static Part Copy(Part part, Part into)
            {
                var copy = new Part { In = into, Stacked = part.Stacked, Share = part.Share, Of = part.Of };
                foreach (var one in part.Parts) copy.Parts.Add(Copy(one, copy));
                return copy;
            }
            var whole = change(Copy(_all, null));
            Lay(whole, new Rect(RenderSize), Thick());
            return new Plan { Shape = Shape(Said(whole)), Places = Panels(whole).Select(part => (part.Of, part.Place)).ToArray() };
        }

        internal Plan AsItIs() => Planned(whole => whole);

        internal Plan Swapped(FrameworkElement one, FrameworkElement other) => Planned(whole =>
        {
            Swap(whole, one, other);
            return whole;
        });

        /// <summary>With this panel, one of these or one more, at that side of another, or of all of them.</summary>
        internal Plan With(FrameworkElement panel, FrameworkElement beside, Dock side) => Planned(whole =>
        {
            if (Panels(whole).Any(part => part.Of == panel)) Take(ref whole, panel);
            Put(ref whole, panel, beside, side);
            return whole;
        });

        /// <summary>Gives all beside each other the same.</summary>
        internal void Even()
        {
            static void All(Part part)
            {
                foreach (var one in part.Parts)
                {
                    one.Share = 1;
                    All(one);
                }
            }
            if (_all != null) All(_all);
            InvalidateMeasure();
        }

        /// <summary>The panel at this side of one, the one that lies longest beside it; null for none.</summary>
        internal FrameworkElement Beside(FrameworkElement panel, Dock side)
        {
            var from = PlaceOf(panel);
            double Along(Rect to)
            {
                bool level = side is Dock.Left or Dock.Right;
                double gap = side switch { Dock.Left => from.Left - to.Right, Dock.Right => to.Left - from.Right, Dock.Top => from.Top - to.Bottom, _ => to.Top - from.Bottom };
                if (gap < -1 || gap > 40) return 0;
                return level ? Math.Min(from.Bottom, to.Bottom) - Math.Max(from.Top, to.Top) : Math.Min(from.Right, to.Right) - Math.Max(from.Left, to.Left);
            }
            return Panels(_all).Where(part => part.Of != panel && Along(part.Place) > 0).OrderByDescending(part => Along(part.Place)).FirstOrDefault()?.Of;
        }

        /// <summary>Where there is the most room for one more: beside this panel, else beside the largest.  Null: nowhere.</summary>
        internal (FrameworkElement Beside, Dock Side)? RoomFor(FrameworkElement wanted)
        {
            (FrameworkElement, Dock)? In(Part part)
            {
                double Left(bool stacked)
                {
                    var all = part.In != null && part.In.Stacked == stacked ? part.In.Parts : null;
                    double length = stacked ? part.Place.Height : part.Place.Width;
                    return all != null && all.All(one => Math.Abs(one.Share / all[0].Share - 1) < .02) ? length * all.Count / (all.Count + 1) : length / 2;
                }
                double beside = Math.Min(Left(false) / Wide, part.Place.Height / High), under = Math.Min(Left(true) / High, part.Place.Width / Wide);
                return Math.Max(beside, under) < 1 ? ((FrameworkElement, Dock)?)null : (part.Of, beside >= under ? Dock.Right : Dock.Bottom);
            }
            return In(Find(_all, wanted)) ?? Panels(_all).OrderByDescending(part => part.Place.Width * part.Place.Height).Select(In).FirstOrDefault(found => found != null);
        }

        // ------------------------------------------------------------------ as a text: "h(500,v500(300,700))"

        internal string Layout => Said(_all);

        static string Said(Part whole)
        {
            static string Of(Part part, double share)
            {
                string said = ((int)Math.Round(share * 1000)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                double all = part.Parts.Sum(one => one.Share);
                return part.Of != null ? said : (part.Stacked ? "v" : "h") + said + "(" + string.Join(",", part.Parts.Select(one => Of(one, one.Share / all))) + ")";
            }
            return whole == null ? "" : Of(whole, 1);
        }

        /// <summary>The layout without the sizes: the same for all that are alike but for those.</summary>
        internal static string Even(string layout) => System.Text.RegularExpressions.Regex.Replace(layout, "[0-9]+", "1");

        internal static string Shape(string layout) => string.Concat(layout.Where(sign => !char.IsDigit(sign)));

        /// <summary>A layout as a small picture, for a menu.</summary>
        internal static UIElement Picture(string layout)
        {
            var shape = new GeometryGroup();
            void Draw(Part part, Rect at)
            {
                if (part.Parts.Count == 0) { shape.Children.Add(new RectangleGeometry(at, 1, 1)); return; }
                const double gap = 1.5;
                double all = part.Parts.Sum(one => one.Share), whole = (part.Stacked ? at.Height : at.Width) - gap * (part.Parts.Count - 1), begin = part.Stacked ? at.Y : at.X;
                foreach (var one in part.Parts)
                {
                    double length = whole * one.Share / all;
                    Draw(one, part.Stacked ? new Rect(at.X, begin, at.Width, length) : new Rect(begin, at.Y, length, at.Height));
                    begin += length + gap;
                }
            }
            if (Read(layout) is { } read) Draw(read, new Rect(0, 0, 16, 12));
            shape.Freeze();
            return new System.Windows.Shapes.Path { Data = shape, Fill = V.Res("Text2"), Width = 16, Height = 12 };
        }

        /// <summary>How many panels it has; 0 for a text that is no layout.</summary>
        internal static int Count(string layout) => Panels(Read(layout)).Count();

        static Part Read(string text)
        {
            int at = 0;
            Part One(int depth)
            {
                if (at >= text.Length || depth > 12) return null;
                var part = new Part();
                bool row = text[at] is 'h' or 'v';
                if (row) part.Stacked = text[at++] == 'v';
                int digits = at;
                while (at < text.Length && at < digits + 5 && text[at] is >= '0' and <= '9') at++;
                if (at == digits) return null;
                part.Share = Math.Max(1, int.Parse(text.Substring(digits, at - digits), System.Globalization.CultureInfo.InvariantCulture)) / 1000.0;
                if (!row) return part;
                if (at >= text.Length || text[at] != '(') return null;
                do
                {
                    at++;
                    if (One(depth + 1) is not { } one) return null;
                    one.In = part;
                    part.Parts.Add(one);
                }
                while (at < text.Length && text[at] == ',');
                return part.Parts.Count > 1 && at < text.Length && text[at++] == ')' ? part : null;
            }
            var all = One(0);
            return at == text.Length ? all : null;
        }

        /// <summary>These panels, in this order, as the layout has them; side by side where it has another number of them.</summary>
        internal void Fill(string layout, IList<FrameworkElement> panels)
        {
            foreach (var gone in Order.Except(panels)) Children.Remove(gone);
            _all = Read(layout);
            var places = Panels(_all).ToArray();
            if (places.Length != panels.Count)
            {
                _all = new Part();
                if (panels.Count > 1)
                    foreach (var _ in panels) _all.Parts.Add(new Part { In = _all });
                places = panels.Count > 1 ? _all.Parts.ToArray() : new[] { _all };
            }
            for (int i = 0; i < panels.Count; i++)
            {
                places[i].Of = panels[i];
                if (panels[i].Parent != this) Children.Add(panels[i]);
            }
            Renew();
        }

        // ------------------------------------------------------------------ the lines between them

        void Renew()
        {
            _carried?.Invoke(null);
            foreach (var line in _lines) Children.Remove(line.Bar);
            _lines.Clear();
            void Divide(Part row)
            {
                for (int i = 0; i < row.Parts.Count; i++)
                {
                    Divide(row.Parts[i]);
                    if (i == row.Parts.Count - 1) continue;
                    var line = new Line { In = row, After = i };
                    line.Bar = SectionMoves.Divider("commander", !row.Stacked, "sections", () => Resized?.Invoke(), () =>
                    {
                        foreach (var part in row.Parts) part.Share = 1;
                        InvalidateMeasure();
                        Resized?.Invoke();
                    });
                    line.Bar.DragDelta += (s, e) => Shift(line, row.Stacked ? e.VerticalChange : e.HorizontalChange);
                    line.Bar.KeyDown += (s, e) =>
                    {
                        var key = Reading.Along(e.Key);
                        int way = row.Stacked ? key == Key.Down ? 1 : key == Key.Up ? -1 : 0 : key == Key.Right ? 1 : key == Key.Left ? -1 : 0;
                        if (way == 0) return;
                        e.Handled = true;
                        Shift(line, 8 * way);
                    };
                    SetZIndex(line.Bar, 1);
                    Children.Add(line.Bar);
                    _lines.Add(line);
                }
            }
            if (_all != null) Divide(_all);
            InvalidateMeasure();
        }

        void Shift(Line line, double by)
        {
            var (one, next) = (line.In.Parts[line.After], line.In.Parts[line.After + 1]);
            double a = one.Length, b = next.Length;
            if (a + b < 2 * Least) return;
            a = Math.Max(Least, Math.Min(a + b - Least, a + by));
            double share = one.Share + next.Share;
            one.Share = share * a / (one.Length + next.Length);
            next.Share = share - one.Share;
            InvalidateMeasure();
        }

        // What a line takes from the two it divides: the same for all of them.
        double Thick()
        {
            if (_lines.Count == 0) return TryFindResource("Divider.commander") is double whole ? DividerSizes.Room(whole) : Pane.Line;
            var bar = _lines[0].Bar;
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return _lines[0].In.Stacked ? bar.DesiredSize.Height : bar.DesiredSize.Width;
        }

        void Lay(Part part, Rect place, double thick)
        {
            part.Place = place;
            if (part.Of != null) return;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, all = part.Parts.Sum(one => one.Share), begun = 0, used = 0;
            double room = Math.Max(0, (part.Stacked ? place.Height : place.Width) - thick * (part.Parts.Count - 1));
            for (int i = 0; i < part.Parts.Count; i++)
            {
                used += part.Parts[i].Share;
                double end = Math.Round((room * used / all + thick * i) * scale) / scale, length = Math.Max(0, end - begun);
                Lay(part.Parts[i], part.Stacked ? new Rect(place.X, place.Y + begun, place.Width, length) : new Rect(place.X + begun, place.Y, length, place.Height), thick);
                var line = _lines.Find(one => one.In == part && one.After == i);    // (none in a plan)
                if (line != null) line.Place = part.Stacked ? new Rect(place.X, place.Y + end, place.Width, thick) : new Rect(place.X + end, place.Y, thick, place.Height);
                begun = end + thick;
            }
        }

        protected override Size MeasureOverride(Size size)
        {
            size = new Size(double.IsInfinity(size.Width) ? 0 : size.Width, double.IsInfinity(size.Height) ? 0 : size.Height);
            foreach (var line in _lines) line.Bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (_all != null) Lay(_all, new Rect(size), Thick());
            foreach (var part in Panels(_all)) part.Of.Measure(part.Place.Size);
            _ahead.Measure(size);
            _over.Measure(size);
            _mark.Measure(_marked.Size);
            _hand.Measure(new Size(340, 200));
            return size;
        }

        protected override Size ArrangeOverride(Size size)
        {
            foreach (var part in Panels(_all)) part.Of.Arrange(part.Place);
            foreach (var line in _lines) line.Bar.Arrange(line.Place);
            _ahead.Arrange(new Rect(size));
            _over.Arrange(new Rect(size));
            _mark.Arrange(_marked);
            // (beside the pointer, and inside the room)
            _hand.Arrange(new Rect(new Point(Math.Max(0, Math.Min(_at.X + 14, size.Width - _hand.DesiredSize.Width)), Math.Max(0, Math.Min(_at.Y + 14, size.Height - _hand.DesiredSize.Height))), _hand.DesiredSize));
            return size;
        }

        // ------------------------------------------------------------------ something is carried through the room

        /// <summary>Shows a part of the room as the one meant; none for an empty one.</summary>
        /// <param name="lands">Something comes there; else it is only said which one it is about.</param>
        internal void Mark(Rect place, bool lands = true)
        {
            if (place == _marked) return;
            _marked = place;
            _veil.Visibility = lands ? Visibility.Visible : Visibility.Hidden;
            _mark.SetResourceReference(Border.BorderBrushProperty, lands ? "Accent" : "Text2");
            _mark.Visibility = place.Width > 0 && place.Height > 0 ? Visibility.Visible : Visibility.Collapsed;
            InvalidateMeasure();
        }

        /// <summary>What letting go would do: the whole room as it would be then, or one place in it and what happens there.</summary>
        internal sealed class Landing
        {
            internal Plan Room;
            internal Rect Place;
            internal string Says;
        }

        Action<Point?> _carried;

        /// <summary>What is carried follows the pointer until the button is let go, and the panels stand where they would come to, as in Arrange layout.</summary>
        /// <param name="carried">One of the panels, or what stands in the plans for one more.</param>
        /// <param name="held">Where it was taken hold of.</param>
        /// <param name="seen">What each panel is called then, and what it shows (null for nothing yet).</param>
        /// <param name="over">What is meant where the pointer is; null for nothing.</param>
        /// <param name="put">It was let go there; null: it was given up.</param>
        internal void Carry(FrameworkElement carried, Point held, Func<FrameworkElement, (string Name, FrameworkElement Picture)> seen, Func<Point, Landing> over, Action<Point?> put)
        {
            var window = Window.GetWindow(this);
            if (window == null || _carried != null || !CaptureMouse()) return;
            bool panel = carried.Parent == this;
            string name = seen(carried).Name;
            var preview = new MovePreview(this, panel ? carried : null, name, null, _ahead, _over, of => seen(of).Picture);
            var begin = new Rect(held, new Size(100, 30));   // (one more comes from the pointer)
            Plan shown = null;
            int changes = 0;
            var title = V.Text(name, weight: FontWeights.SemiBold);
            var says = V.Text("", brush: V.Res("Text2"));
            title.TextTrimming = says.TextTrimming = TextTrimming.CharacterEllipsis;
            _hand.Child = new StackPanel { Children = { title, says } };
            Cursor = Cursors.SizeAll;

            void Show(Point at)
            {
                _at = at;
                var found = over(at);
                Mark(found?.Place ?? default);
                if (found?.Room is { } plan)
                {
                    if ((shown == null || !plan.Places.SequenceEqual(shown.Places)) && preview.Select(changes++, at))
                    {
                        preview.Cover(new Rect(RenderSize));
                        foreach (var (of, place) in plan.Places) preview.Place(of, seen(of).Name, place, of == carried, begin: of.Parent == this ? null : begin);
                    }
                }
                else if (found == null && panel) preview.Select(-1, at);
                else preview.Rest();
                shown = found?.Room;
                says.Text = found?.Says ?? "";
                says.Visibility = says.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                _hand.Visibility = shown == null && (found != null || !panel) ? Visibility.Visible : Visibility.Collapsed;
                InvalidateMeasure();
            }
            void End(Point? at)
            {
                if (_carried == null) return;
                _carried = null;
                MouseMove -= Moved;
                MouseLeftButtonUp -= LetGo;
                LostMouseCapture -= Lost;
                window.RemoveHandler(Keyboard.PreviewKeyDownEvent, (KeyEventHandler)Pressed);
                ReleaseMouseCapture();
                ClearValue(CursorProperty);
                Mark(default);
                preview.Close();
                _hand.Visibility = Visibility.Collapsed;
                _hand.Child = null;
                put(at);
            }
            void Moved(object sender, MouseEventArgs e) => Show(e.GetPosition(this));
            void LetGo(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                End(e.GetPosition(this));
            }
            void Lost(object sender, MouseEventArgs e) => End(null);
            void Pressed(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                End(null);
            }
            _carried = End;
#if TESTS
            _follows = Show;
#endif
            MouseMove += Moved;
            MouseLeftButtonUp += LetGo;
            LostMouseCapture += Lost;
            window.AddHandler(Keyboard.PreviewKeyDownEvent, (KeyEventHandler)Pressed, handledEventsToo: true);
            Show(held);
        }
    }
}
