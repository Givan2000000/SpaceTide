using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A page's large numbers, side by side with a line between them: as many as have room, the first ones first, each as
    /// wide as the others.  Where each of them counts (<see cref="AllShown"/>), those without room stand in a second line.
    /// </summary>
    public sealed class FigureBand : Panel
    {
        internal const double Least = 190;
        const double Tall = 80;

        bool _framed;

        public bool AllShown { get; set; }

        public FigureBand()
        {
            Framed = true;
        }

        /// <summary>A section of its own, with a line to the next one under it; else a part of the one it is in.</summary>
        public bool Framed
        {
            get => _framed;
            set
            {
                _framed = value;
                Margin = new Thickness(0, 0, 0, value ? Pane.Line : 0);
                if (value) SetResourceReference(BackgroundProperty, "CardBg");
                else Background = null;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_framed) dc.DrawRectangle(Theme.Live("SectionLine"), null, new Rect(0, ActualHeight, ActualWidth, Pane.Line));   // (in its margin)
        }

        internal FigureBand(params Figure[] figures) : this()
        {
            foreach (var figure in figures) Children.Add(figure);
        }

        /// <summary>How many stand beside each other, and in how many lines.</summary>
        (int Across, int Lines) Fitting(double width)
        {
            int there = 0;
            foreach (UIElement child in Children) if (child.Visibility == Visibility.Visible) there++;
            if (there == 0 || double.IsInfinity(width)) return (Math.Max(1, there), 1);
            int across = Math.Min(there, Math.Max(1, (int)(width / (AllShown ? 175 : Least))));
            if (!AllShown) return (across, 1);
            int lines = (there + across - 1) / across;
            return ((there + lines - 1) / lines, lines);
        }

        protected override Size MeasureOverride(Size room)
        {
            var (across, lines) = Fitting(room.Width);
            double each = double.IsInfinity(room.Width) ? Least : Math.Floor(room.Width / across);
            foreach (UIElement child in Children)
            {
                if (AllShown) ((Figure)child).Small = each < 205;
                child.Measure(new Size(each, Tall));
            }
            return new Size(double.IsInfinity(room.Width) ? each * across : room.Width, Tall * lines);
        }

        protected override Size ArrangeOverride(Size size)
        {
            var (across, lines) = Fitting(size.Width);
            int at = 0;
            foreach (UIElement child in Children)
            {
                if (child.Visibility != Visibility.Visible) continue;
                bool shown = at < across * lines;
                int column = at % across;
                double left = Math.Round(size.Width * column / across), right = Math.Round(size.Width * (column + 1) / across);
                ((Figure)child).First = column == 0;
                child.Arrange(shown ? new Rect(left, at / across * Tall, right - left, Tall) : new Rect(-10, 0, 0, 0));
                at++;
            }
            return size;
        }
    }

    /// <summary>One large number: what it is over it, more about it under it, and a small picture of it where there is room.</summary>
    public sealed class Figure : Border
    {
        readonly TextBlock _caption = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _value = new TextBlock { FontSize = 23, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, -1, 0, 0) };
        readonly TextBlock _note = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };

        internal FigurePicture Picture { get; } = new FigurePicture();

        internal bool First { set => BorderThickness = new Thickness(value ? 0 : Pane.Line, 0, 0, 0); }

        internal bool Small { set => _value.FontSize = value ? 20 : 23; }

        internal Figure(string caption)
        {
            _caption.Text = caption;
            Padding = new Thickness(14, 8, 12, 8);
            SetResourceReference(BorderBrushProperty, "SectionLine");
            _caption.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _note.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _value.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            // the picture beside the number, and the whole width for what is said under it
            var grid = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { _caption, _value, _note, Picture } };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // (as high with a dash or without a picture: the lines of all figures are level)
            foreach (double height in new[] { 16, 30, 17 }) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });
            Grid.SetRow(_value, 1);
            Grid.SetRow(_note, 2);
            Grid.SetColumnSpan(_note, 2);
            Grid.SetColumn(Picture, 1);
            Grid.SetRowSpan(Picture, 2);
            Picture.LineOnly = line => Grid.SetColumnSpan(_caption, line ? 2 : 1);
            Child = grid;
            SizeChanged += (s, e) =>
            {
                FitPicture();
                PlaceNote();
            };
            Picture.Changed = FitPicture;
        }

        Button _ask;
        Action _asked;
        bool _beside;

        /// <summary>There is no number yet: the button that gets one stands in its place.</summary>
        /// <param name="note">Why there is none.</param>
        internal void Ask(string button, string note, Action act)
        {
            _asked = act;
            if (_ask == null)
            {
                _ask = V.Button(button, (s, e) => _asked(), "Chip");
                _ask.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetRow(_ask, 1);
                Grid.SetColumnSpan(_ask, 2);
                ((Grid)Child).Children.Add(_ask);
                _ask.SizeChanged += (s, e) => PlaceNote();
            }
            else _ask.Content = button;
            _ask.Visibility = Visibility.Visible;
            Picture.Clear();
            Put("", note, "Text", null);
        }

        /// <summary>What is said stands under the number; beside the button that is there instead of one, where all buttons of the
        /// row have that room.</summary>
        void PlaceNote()
        {
            double at = _ask?.Visibility == Visibility.Visible ? _ask.ActualWidth + 10 : 0;
            // (two units of air: the lines are laid out in whole pixels)
            _beside = at > 10 && at + Math.Ceiling(Visuals.WidthOf(_note, _note.Text)) + 2 <= ActualWidth - BorderThickness.Left - Padding.Left - Padding.Right;
            if (at == 0) SetNote(0, 0);
            var row = (Parent as Panel)?.Children.OfType<Figure>().Where(one => one._ask?.Visibility == Visibility.Visible && LayoutInformation.GetLayoutSlot(one).Width > 0).ToList();
            if (row == null) return;
            // with no third line in any of them the buttons need not touch their captions; in a row they stand level
            double down = row.All(one => one._beside) ? 4 : 0;
            foreach (var one in row)
            {
                one._ask.Margin = new Thickness(0, down, 0, -down);
                one.SetNote(down > 0 ? one._ask.ActualWidth + 10 : 0, down);
            }
        }

        /// <param name="at">How far from the left, beside the button; 0 under it.</param>
        void SetNote(double at, double down)
        {
            Grid.SetRow(_note, at > 0 ? 1 : 2);
            _note.Margin = new Thickness(at, down, 0, -down);
            _note.VerticalAlignment = at > 0 ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        }

        /// <summary>The picture has what the words over and beside it leave; where that is too little it goes, not they.</summary>
        void FitPicture()
        {
            bool shown = Picture.Any && (ActualWidth == 0 || ActualWidth >= 215);
            if (shown && ActualWidth > 0)
            {
                var wordings = (Visuals.GetWordings(_caption) ?? _caption.Text).Split('|');
                double words = Math.Max(Visuals.WidthOf(_caption, wordings[wordings.Length - 1]), Visuals.WidthOf(_value, _value.Text));
                shown = Picture.Fit(ActualWidth - BorderThickness.Left - Padding.Left - Padding.Right - Math.Ceiling(words) - 1);
            }
            Picture.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The page the number is from opens with a click on it, or with Enter.</summary>
        internal void LeadTo(string tip, Action open)
        {
            SetResourceReference(FocusVisualStyleProperty, "KeyboardFocusMark");
            MouseEnter += (s, e) => ShowPlate();
            MouseLeave += (s, e) => ShowPlate();
            V.OnClick(this, () => { if (_leads) open(); });
#if TESTS
            ClickForTest = () => { if (_leads) open(); };
#endif
            KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || !_leads) return;
                e.Handled = true;
                open();
            };
            Lead(tip, true);
        }

        /// <summary>What a click does now; <paramref name="leads"/> is false while there is nothing to show.</summary>
        /// <param name="open">It is open already: its plate stays.</param>
        internal void Lead(string tip, bool leads, bool open = false)
        {
            if (Equals(ToolTip, _lead)) ToolTip = leads ? tip : null;
            (_lead, _leads, _open) = (leads ? tip : null, leads, open);
            Focusable = leads;
            Cursor = leads ? Cursors.Hand : null;
            ShowPlate();
        }

#if TESTS
        internal Action ClickForTest { get; private set; }
#endif

        void ShowPlate()
        {
            if (_open) SetResourceReference(BackgroundProperty, "Elevated");
            else if (_leads && IsMouseOver) SetResourceReference(BackgroundProperty, "HoverOverlay");
            else Background = Brushes.Transparent;
        }

        string _lead;
        bool _leads, _open;

        /// <summary>What the number is, also in several wordings (<see cref="Visuals.WordingsProperty"/>).</summary>
        internal string Caption
        {
            get => _caption.Text;
            set
            {
                Visuals.SetWordings(_caption, value);
                FitPicture();
            }
        }
        internal string Value => _value.Text;
        internal string Note => _note.Text;

        /// <param name="note">What is said under it, also in several wordings (<see cref="Visuals.WordingsProperty"/>).</param>
        /// <param name="ink">The brush of the number: "Text", or the one of what it says (Good, Bad, Warning).</param>
        internal void Show(string value, string note = null, string ink = "Text", string tip = null)
        {
            if (_ask != null) _ask.Visibility = Visibility.Collapsed;
            Put(value, note, ink, tip);
        }

        void Put(string value, string note, string ink, string tip)
        {
            if (_value.Text != value)
            {
                _value.Text = value;
                FitPicture();
            }
            if (note != null) note = string.Join("|", Array.ConvertAll(note.Split('|'), Words.Alone));
            Visuals.SetWordings(_note, note);
            note = note?.Split('|')[0];
            _value.SetResourceReference(TextBlock.ForegroundProperty, Visuals.OfWords(ink));
            ToolTip = tip ?? _lead;
            AutomationProperties.SetName(this, Caption + ": " + value + (string.IsNullOrEmpty(note) ? "" : (value.Length > 0 ? ", " : "") + note));
            PlaceNote();
        }

        /// <summary>The filter lets nothing through that could be counted.</summary>
        internal void ShowNone()
        {
            Show(Format.Unknown);
            Picture.Clear();
        }
    }

    /// <summary>The small picture beside a large number, drawn: a ring or a line filled in part, bars, a course over time.</summary>
    public sealed class FigurePicture : FrameworkElement
    {
        enum Form { None, Ring, Meter, Bars, Course, Parts, Squares, Scale }

        const int SquaresAcross = 13, SquaresDown = 3;
        const double SquarePitch = 8;
        const double LineTop = 21;   // a line stands beside the number, level with the middle of its digits
        const double LeastWidth = 44;

        Form _form;
        (int Count, SignMark Sign, string Ink)[] _runs = Array.Empty<(int, SignMark, string)>();
        double[] _values = Array.Empty<double>();
#if TESTS
        internal (double[] Values, Brush[] Inks) PartsForTest => _form == Form.Parts ? (_values, _inks) : default;
#endif
        double _share;
        int _lit = -1;
        Brush _color;
        Brush[] _inks;

        public FigurePicture()
        {
            Width = 76;
            Height = 38;
            Margin = new Thickness(10, 0, 0, 0);
            VerticalAlignment = VerticalAlignment.Center;
            FlowDirection = FlowDirection.LeftToRight;
            Visibility = Visibility.Collapsed;
        }

        internal bool Any => _form != Form.None && (_form is Form.Ring or Form.Meter or Form.Squares or Form.Scale || Array.Exists(_values, value => value > 0));

        /// <summary>Told when it shows something else.</summary>
        internal Action Changed;

        /// <summary>Told whether the picture is one line beside the number, so that there is room over it.</summary>
        internal Action<bool> LineOnly;

        void Set(Form form, double[] values, double share, int lit, Brush color)
        {
            (_form, _values, _share, _lit, _color) = (form, values ?? Array.Empty<double>(), share, lit, color);
            LineOnly?.Invoke(form is Form.Meter or Form.Parts or Form.Scale);
            Changed?.Invoke();
            InvalidateVisual();
        }

        /// <summary>Takes its usual width or what there is of this room; false where it says nothing in so little.</summary>
        internal bool Fit(double room)
        {
            room -= Margin.Left;
            double usual = _form == Form.Ring ? 38 : _form == Form.Squares ? SquaresAcross * SquarePitch - 1 : 76;
            bool firm = _form is Form.Ring or Form.Squares;
            Width = firm ? usual : Math.Max(LeastWidth, Math.Min(usual, Math.Floor(room)));
            return room >= (firm ? usual : LeastWidth);
        }

        internal void Clear() => Set(Form.None, null, 0, -1, null);
        internal void Ring(double share, Brush color = null) => Set(Form.Ring, null, share, -1, color);
        internal void Meter(double share, Brush color = null) => Set(Form.Meter, null, share, -1, color);
        /// <summary>How full a drive is.</summary>
        internal void Room(double used) => Meter(Math.Min(1, used), Theme.Live(used > 1 ? "DangerText" : VolumeInfo.IsFull(used) ? "Warning" : "Text2"));
        /// <param name="lit">The bar the number is about; -1 for all of them.</param>
        /// <param name="inks">What color each bar has, where they are not all the same.</param>
        internal void Bars(double[] values, int lit = -1, Brush color = null, Brush[] inks = null)
        {
            _inks = inks;
            Set(Form.Bars, values, 0, lit, color);
        }
        /// <summary>One line of several colours: what a whole is made of, each part by its size.</summary>
        /// <param name="inks">null for a part that has no room.</param>
        internal void Parts(double[] values, Brush[] inks)
        {
            _inks = inks;
            Set(Form.Parts, values, 0, -1, null);
        }
        internal void Course(double[] values, Brush color = null) => Set(Form.Course, values, 0, -1, color);
        /// <summary>The room on a drive: what is free of it now, and what more there will be, or what a copy takes of it and has no room for.</summary>
        /// <param name="change">By how much the free space changes; below zero for a copy.</param>
        internal void FreeRoom(long free, long change)
        {
            long taken = Math.Max(0, -change), missing = taken - free;
            if (missing > 0) Parts(new double[] { free, missing }, new Brush[] { Theme.Live("Text2"), null });
            else Parts(new double[] { free - taken, taken + Math.Max(0, change) }, new Brush[] { Theme.Live("Text2"), Theme.Live(taken > 0 ? "Water" : "SuccessFill") });
        }
        /// <summary>Lines at a slant over a quiet red: there is no room for this.</summary>
        internal static void DrawHatched(DrawingContext dc, Rect box, double step)
        {
            dc.DrawRectangle(Theme.Live("DangerSoft"), null, box);
            dc.PushClip(new RectangleGeometry(box));
            var line = new Pen(Theme.Live("DangerText"), step / 4);
            for (double x = box.X; x < box.Right + box.Height; x += step) dc.DrawLine(line, new Point(x, box.Y), new Point(x - box.Height, box.Bottom));
            dc.Pop();
        }
        /// <summary>A temperature on a scale from 20 °C to a little over the one it warns at, which has a mark.</summary>
        /// <param name="ink">The color of one that is too high; null: it is fine.</param>
        internal void Scale(int degrees, int warnAt, string ink)
        {
            double Along(double value) => Math.Max(0, Math.Min(1, (value - 20) / Math.Max(1, warnAt + 10 - 20)));
            Set(Form.Scale, new[] { Along(warnAt) }, Along(degrees), -1, Theme.Live(ink ?? "Text2"));
        }
        /// <summary>Small squares, a run of them for each kind of thing counted: one for each, or a share of them where there are more.</summary>
        internal void Squares(params (int Count, SignMark Sign, string Ink)[] runs)
        {
            _runs = runs;
            Set(Form.Squares, null, 0, -1, null);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            var color = _color ?? Theme.Live("Water");
            var quiet = Theme.Track;
            double most = 0;
            foreach (double value in _values) most = Math.Max(most, value);
            // (what is half opaque is drawn in a layer of its own, as large as what it is in: this picture, not the window)
            dc.PushClip(new RectangleGeometry(new Rect(-1, -1, w + 2, h + 2)));
            switch (_form)
            {
                case Form.Ring:
                    var middle = new Point(w / 2, h / 2);
                    double r = (Math.Min(w, h) - 6) / 2;
                    RingGauge.Arc(dc, new Pen(quiet, 6), middle, r, 1);
                    if (_share > 0) RingGauge.Arc(dc, new Pen(color, 6), middle, r, Math.Max(0.02, Math.Min(1, _share)));
                    break;
                case Form.Meter:
                    dc.DrawRectangle(quiet, null, new Rect(0, LineTop, w, 10));
                    dc.DrawRectangle(color, null, new Rect(0, LineTop, Math.Max(_share > 0 ? 2 : 0, w * Math.Min(1, _share)), 10));
                    break;
                case Form.Scale:
                    double mark = Math.Round(w * _values[0]), reached = Math.Max(2, Math.Round(w * _share));
                    dc.DrawRectangle(quiet, null, new Rect(0, LineTop, mark, 10));
                    dc.PushOpacity(0.4);
                    dc.DrawRectangle(Theme.Live("Warning"), null, new Rect(mark, LineTop, w - mark, 10));
                    dc.Pop();
                    dc.DrawRectangle(color, null, new Rect(0, LineTop, reached, 10));
                    dc.DrawRectangle(Theme.Live("Warning"), null, new Rect(mark - 1, LineTop - 3, 2, 16));
                    break;
                case Form.Parts when most > 0:
                    double sum = 0, along = 0;
                    foreach (double value in _values) sum += value;
                    for (int i = 0; i < _values.Length; i++)
                    {
                        double wide = w * _values[i] / sum;
                        if (_values[i] > 0)
                        {
                            double drawn = Math.Max(1, wide - 1);
                            var part = new Rect(Math.Min(along, w - drawn), LineTop, drawn, 10);
                            if (_inks[i] == null) DrawHatched(dc, part, 4);
                            else dc.DrawRectangle(_inks[i], null, part);
                        }
                        along += wide;
                    }
                    break;
                case Form.Squares:
                    int all = 0, at = 0, upTo = 0;
                    foreach (var run in _runs) all += run.Count;
                    int squares = Math.Min(all, SquaresAcross * SquaresDown);
                    foreach (var run in _runs)
                    {
                        upTo += run.Count;
                        // (a kind that is there has a square, however few it has of many)
                        int to = Math.Min(squares, Math.Max(run.Count > 0 ? at + 1 : at, (int)Math.Round(upTo * (double)squares / Math.Max(1, all))));
                        for (; at < to; at++)
                            StateSign.Draw(dc, run.Sign, Theme.Live(run.Ink), new Rect(at % SquaresAcross * SquarePitch, (h - SquaresDown * SquarePitch) / 2 + at / SquaresAcross * SquarePitch, 7, 7));
                    }
                    break;
                case Form.Bars when most > 0:
                    double step = w / _values.Length, gap = step >= 8 ? 3 : step >= 4 ? 1 : 0;
                    for (int i = 0; i < _values.Length; i++)
                    {
                        double height = Math.Max(_values[i] > 0 ? 2 : 1, h * _values[i] / most);
                        bool aside = _lit >= 0 && i != _lit;
                        if (aside) dc.PushOpacity(0.5);
                        dc.DrawRectangle(_inks?[i] ?? (aside ? Theme.Live("Muted") : color), null, new Rect(Math.Round(i * step), h - height, Math.Max(1, Math.Round(step - gap)), height));
                        if (aside) dc.Pop();
                    }
                    break;
                case Form.Course when most > 0 && _values.Length > 1:
                    DrawCourse(dc, new Rect(0, 0, w, h), _values, new Pen(color, 2) { LineJoin = PenLineJoin.Round });
                    break;
            }
            dc.Pop();
        }

        /// <summary>A line over time, from the lowest of the values to the highest.</summary>
        internal static void DrawCourse(DrawingContext dc, Rect box, double[] values, Pen pen)
        {
            double low = double.MaxValue, high = double.MinValue;
            foreach (double value in values) (low, high) = (Math.Min(low, value), Math.Max(high, value));
            Point At(int i) => new Point(box.X + box.Width * i / (values.Length - 1),
                high == low ? box.Y + box.Height / 2 : box.Bottom - 2 - (box.Height - 4) * (values[i] - low) / (high - low));
            var line = new StreamGeometry();
            using (var to = line.Open())
            {
                to.BeginFigure(At(0), false, false);
                for (int i = 1; i < values.Length; i++) to.LineTo(At(i), true, true);
            }
            line.Freeze();
            dc.DrawGeometry(null, pen, line);
        }
    }
}
