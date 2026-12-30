using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// How much was done on each day, as a row of bars up to today, each made of the kinds of what was done.  A longer time has a
    /// bar for each week or month.  A click on a bar, or dragging over several, asks for that time.
    /// </summary>
    public sealed class DayChart : FrameworkElement
    {
        const double Least = 9, Widest = 26, Foot = 20, Head = 6;
        const int Fewest = 30;   // so that the first few days do not stand as wide blocks

        enum Span { Day, Week, Month }

        IReadOnlyList<(DateTime When, int Kind)> _entries = Array.Empty<(DateTime, int)>();
        string[] _inks = Array.Empty<string>();
        (DateTime From, DateTime Through)? _range;
        Func<int, string> _count;
        Span _span;
        DateTime _first;              // where the first bar begins
        int[,] _bars = new int[0, 0];   // how many of each kind in each bar
        int[] _totals = Array.Empty<int>();
        Rect[] _hits = Array.Empty<Rect>();
        int _most, _pointed = -1, _from = -1;
        double _madeFor = -1, _step = Least;   // from one bar to the next

        /// <summary>Asked for with the mouse: the first day and the last one.</summary>
        internal event Action<DateTime, DateTime> Asked;

        public DayChart()
        {
            Height = 92;
            FlowDirection = FlowDirection.LeftToRight;   // time runs on to the right, as in the other charts
            Cursor = Cursors.Arrow;
            SnapsToDevicePixels = true;
        }

        /// <param name="kind">The place in <paramref name="inks"/> of what an entry did.</param>
        /// <param name="range">The time the page shows, null for all of it; the bars outside are drawn quietly.</param>
        /// <param name="count">"4 actions".</param>
        internal void Show(IReadOnlyList<(DateTime When, int Kind)> entries, string[] inks, (DateTime, DateTime)? range, Func<int, string> count)
        {
            (_entries, _inks, _range, _count, _madeFor) = (entries, inks, range, count, -1);
            InvalidateVisual();
        }

        static DateTime StartOf(DateTime day, Span span)
        {
            day = day.Date;
            if (span == Span.Month) return new DateTime(day.Year, day.Month, 1);
            if (span == Span.Week) day = day.AddDays(-(((int)day.DayOfWeek - (int)System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7));
            return day;
        }

        static DateTime Next(DateTime start, Span span, int by) =>
            span == Span.Month ? start.AddMonths(by) : start.AddDays(span == Span.Week ? by * 7 : by);

        int PlaceOf(DateTime when) => _span == Span.Month
            ? (when.Year - _first.Year) * 12 + when.Month - _first.Month
            : (int)Math.Floor((when.Date - _first).TotalDays / (_span == Span.Week ? 7 : 1));

        /// <summary>A bar for each day since the first entry, or each week or month where days are too many, the last one for today;
        /// together they fill the width.</summary>
        void Count(double width)
        {
            if (_madeFor == width) return;
            _madeFor = width;
            int room = Math.Max(1, (int)(width / Least));
            var today = DateTime.Today;
            var oldest = today;
            foreach (var entry in _entries) if (entry.When < oldest && entry.When.Year > 1990) oldest = entry.When.Date;
            for (_span = Span.Day; ; _span++)
            {
                _first = Next(StartOf(today, _span), _span, 1 - room);
                if (_first <= oldest || _span == Span.Month) break;
            }
            if (oldest > _first)
            {
                room = Math.Min(room, Math.Max(Fewest, PlaceOf(StartOf(today, _span)) - PlaceOf(oldest) + 1));
                _first = Next(StartOf(today, _span), _span, 1 - room);
            }
            _step = width / room;
            _bars = new int[room, Math.Max(1, _inks.Length)];
            _totals = new int[room];
            _hits = new Rect[room];
            if (_from < 0)
            {
                _pointed = -1;
                Cursor = Cursors.Arrow;
            }
            _most = 0;
            (_pointed, _from) = (Math.Min(_pointed, room - 1), Math.Min(_from, room - 1));   // (there can be fewer bars now)
            foreach (var entry in _entries)
            {
                int place = PlaceOf(entry.When);
                if (place < 0 || place >= room) continue;
                _bars[place, Math.Max(0, Math.Min(_inks.Length - 1, entry.Kind))]++;
                _most = Math.Max(_most, ++_totals[place]);
            }
        }

        double X(int bar) => Math.Round(bar * _step);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, foot = ActualHeight - Foot;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));   // the mouse is seen between the bars too
            if (w < Least) return;
            Count(w);
            double unit = Math.Min(9, (foot - Head) / Math.Max(1, _most));
            var (from, to) = Chosen();
            if (from >= 0)
            {
                dc.DrawRectangle(Theme.Live("PickTint"), null, new Rect(X(from), 0, X(to + 1) - X(from), foot));
                foreach (double edge in new[] { X(from), X(to + 1) - 1 }) dc.DrawRectangle(Theme.Live("PickEdge"), null, new Rect(edge, 0, 1, foot));
            }
            else if (_pointed >= 0) dc.DrawRectangle(Theme.Live("HoverOverlay"), null, new Rect(X(_pointed), 0, X(_pointed + 1) - X(_pointed), foot));
            for (int i = 0; i < _totals.Length; i++)
            {
                if (_totals[i] == 0) continue;
                bool quiet = from >= 0 && (i < from || i > to);
                double slot = X(i + 1) - X(i), bar = Math.Min(Widest, slot - (slot >= 14 ? 3 : 2)), bottom = foot;
                double x = X(i) + Math.Floor((slot - bar) / 2);
                if (quiet) dc.PushOpacity(0.3);
                for (int kind = 0; kind < _inks.Length; kind++)
                {
                    int count = _bars[i, kind];
                    if (count == 0) continue;
                    double top = Math.Min(bottom - 1, Math.Round(bottom - count * unit));
                    // a hair between two kinds, where there is room for it
                    dc.DrawRectangle(Theme.Live(_inks[kind]), null, new Rect(x, top, bar, Math.Max(1, bottom - top - (unit >= 3 ? 1 : 0))));
                    bottom = top;
                }
                // Give very short bars a few pixels at the baseline, but keep empty days inert.
                double height = Math.Max(6, foot - bottom);
                _hits[i] = new Rect(x, foot - height, bar, height);
                if (quiet) dc.Pop();
            }
            dc.DrawRectangle(Theme.Live("Line"), null, new Rect(0, foot, w, 1));
            DrawTimes(dc, foot);
        }

        (int From, int To) Chosen()
        {
            if (_from >= 0) return (Math.Min(_from, _pointed), Math.Max(_from, _pointed));
            if (_range == null) return (-1, -1);
            int from = Math.Max(0, PlaceOf(_range.Value.From)), to = Math.Min(_totals.Length - 1, PlaceOf(_range.Value.Through));
            return from > to ? (-1, -1) : (from, to);
        }

        /// <summary>The months under the bars (the years, where a bar is a month); in their place what the bar pointed at stands for.</summary>
        void DrawTimes(DrawingContext dc, double foot)
        {
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var face = new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            FormattedText Words(string text, string ink) => Reading.Drawn(text, face, 11.5, Theme.Live(ink), dip);
            double free = double.NegativeInfinity, taken = double.PositiveInfinity, until = double.NegativeInfinity;
            if (_pointed >= 0)
            {
                var said = Words(Say(_pointed), "Text");
                double x = Math.Max(0, Math.Min(ActualWidth - said.Width, (_pointed + 0.5) * _step - said.Width / 2));
                (taken, until) = (x - 14, x + said.Width + 14);
                dc.Write(said, new Point(x, foot + 3));
            }
            foreach (var (place, text) in Times(Words(Format.Month(new DateTime(2026, 9, 30)), "Muted").Width + 18))
            {
                var name = Words(text, "Muted");
                double x = Math.Min(X(place), ActualWidth - name.Width);
                if (x < free || x + name.Width > taken && x < until) continue;
                dc.Write(name, new Point(x, foot + 3));
                free = x + name.Width + 18;
            }
        }

        /// <summary>The bars that get a name: every so many weeks of a few days, else the months or years, as many apart as their names are wide.</summary>
        IEnumerable<(int Place, string Text)> Times(double width)
        {
            if (_span == Span.Day && _totals.Length <= 60)
            {
                int apart = 7;
                while (apart * _step < width) apart += 7;
                for (int i = (_totals.Length - 1) % apart; i < _totals.Length; i += apart)
                    yield return (i, i == _totals.Length - 1 ? UI.Words.Get("Today") : Format.MonthDay(Next(_first, _span, i)));
                yield break;
            }
            double month = _step * (_span == Span.Day ? 30.4 : _span == Span.Week ? 4.35 : 1);
            int every = 1, before = 0;
            while (every * month < width) every = every == 3 ? 6 : every < 12 ? every + (every == 6 ? 6 : 1) : every + 12;
            for (int i = 0; i < _totals.Length; i++)
            {
                var start = Next(_first, _span, i);
                // (a week belongs to the month its last day is in)
                var last = Next(start, _span, 1).AddDays(-1);
                bool begins = last.Month != before && (i > 0 || _span == Span.Month || start.Day <= 3);
                before = last.Month;
                if (!begins) continue;
                int count = last.Year * 12 + last.Month - 1;
                if (count % every == 0) yield return (i, every >= 12 ? last.Year.ToString() : Format.Month(last));
            }
        }

        string Say(int place)
        {
            var start = Next(_first, _span, place);
            string when = _span == Span.Day ? Format.ShortDay(start, weekday: true) : _span == Span.Month ? Format.Month(start)
                : Format.MonthDay(start) + " \u2013 " + Format.MonthDay(start.AddDays(6));
            return when + ": " + _count(_totals[place]);
        }

        // ------------------------------------------------------------------ the mouse

        int At(Point p) => Math.Max(0, Math.Min(_totals.Length - 1, (int)Math.Floor(p.X / _step)));

        int Hit(Point p)
        {
            if (_totals.Length == 0 || _madeFor != ActualWidth) return -1;
            int i = At(p);
            return _totals[i] > 0 && _hits[i].Contains(p) ? i : -1;
        }

        void Point(int place)
        {
            if (_pointed == place) return;
            _pointed = place;
            Cursor = place < 0 ? Cursors.Arrow : Cursors.Hand;
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.GetPosition(this);
            Point(_from < 0 ? Hit(p) : At(p));
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_from < 0) Point(-1);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            int place = Hit(e.GetPosition(this));
            if (place < 0 || !CaptureMouse()) return;
            _from = place;
            Point(place);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_from < 0) return;
            var (from, to) = Chosen();
            ReleaseMouseCapture();
            // (days with nothing on them are no filter: the list would be empty)
            if (Array.FindIndex(_totals, from, to - from + 1, count => count > 0) >= 0) Ask(from, to);
            e.Handled = true;
        }

        void Ask(int from, int to) => Asked?.Invoke(Next(_first, _span, from), Next(_first, _span, to + 1).AddDays(-1));

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _from = -1;
            Point(IsMouseOver ? Hit(e.GetPosition(this)) : -1);
            InvalidateVisual();
        }

#if TESTS
        internal bool BarHitsForTest()
        {
            int i = Array.FindIndex(_totals, count => count > 0);
            if (i < 0) return false;
            var bar = _hits[i];
            double x = bar.Left + bar.Width / 2;
            for (int day = 0; day < _totals.Length; day++)
                if (_totals[day] == 0 && Hit(new Point(X(day) + _step / 2, bar.Bottom - 1)) >= 0) return false;
            return Hit(new Point(x, bar.Bottom - 1)) == i && Hit(new Point(x, bar.Top - 1)) < 0 &&
                Hit(new Point(bar.Right + 1, bar.Bottom - 1)) < 0 && Hit(new Point(x, bar.Bottom + 1)) < 0;
        }

        /// <summary>As dragging from one bar to another, counted back from today's.</summary>
        internal void AskForTest(int from, int to) => Ask(_totals.Length - 1 - from, _totals.Length - 1 - to);
#endif
    }
}
