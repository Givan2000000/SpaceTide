using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // The size over time, what came and went: a bar for each hour, day, week or month, up for what was added and down for what
    // was freed, each folder in its color.
    public sealed partial class TideChart
    {
        /// <summary>A stretch of time with one bar, and the scans whose changes are in it.</summary>
        sealed class Slot
        {
            internal DateTime Start, End;
            internal int First, Last;           // the scans; what they are compared with is the one before the first
            internal long[] Added, Freed;       // by layer; freed is below zero
            internal long AllAdded, AllFreed;
            internal Rect Up, Down;             // where it is drawn
            internal bool Cut;                  // longer than there is room for
        }

        enum Unit { Minute, Hour, Day, Week, Month, Year }

        List<Slot> _slots = new List<Slot>();
        int _hoverSlot = -1;
        (Unit Unit, int Count) _slotSize;       // what the scans are put together by; none (0) where each has its own bar

        /// <summary>A bar was clicked: the scan before it, and the last one in it.</summary>
        internal event Action<int, int> SlotPicked;

        /// <summary>The start of the hour, day, week... a time is in.</summary>
        static DateTime Begin(DateTime time, Unit unit, int count)
        {
            int Past(int number) => (number % count + count) % count;
            switch (unit)
            {
                case Unit.Minute: return time.Date.AddMinutes((int)time.TimeOfDay.TotalMinutes / count * count);
                case Unit.Hour: return time.Date.AddHours(time.Hour / count * count);
                case Unit.Day: return time.Date.AddDays(-Past((time.Date - new DateTime(2000, 1, 1)).Days));
                case Unit.Week:
                    int since = ((int)time.DayOfWeek - (int)DateTimeFormatInfo.CurrentInfo.FirstDayOfWeek + 7) % 7;
                    var week = time.Date.AddDays(-since);
                    return week.AddDays(-7 * Past((week - new DateTime(1999, 12, 26)).Days / 7));
                case Unit.Month: return new DateTime(time.Year, (time.Month - 1) / count * count + 1, 1);
                default: return new DateTime(Math.Max(1, time.Year / count * count), 1, 1);
            }
        }

        static DateTime Next(DateTime start, Unit unit, int count) => unit switch
        {
            Unit.Minute => start.AddMinutes(count),
            Unit.Hour => start.AddHours(count),
            Unit.Day => start.AddDays(count),
            Unit.Week => start.AddDays(7 * count),
            Unit.Month => start.AddMonths(count),
            _ => start.AddYears(count),
        };

        static double Seconds(Unit unit, int count) => count * (unit switch
        {
            Unit.Minute => 60.0, Unit.Hour => 3600, Unit.Day => 86400, Unit.Week => 7 * 86400, Unit.Month => 30.4 * 86400, _ => 365.25 * 86400,
        });

        static readonly (Unit Unit, int Count)[] SlotSizes =
        {
            (Unit.Minute, 1), (Unit.Minute, 5), (Unit.Minute, 15), (Unit.Hour, 1), (Unit.Hour, 3), (Unit.Hour, 6), (Unit.Day, 1), (Unit.Week, 1), (Unit.Month, 1), (Unit.Month, 3), (Unit.Year, 1),
        };

        /// <summary>
        /// Few scans, far apart, have a bar between each of them and the one before, for that is when it happened.  More of them are
        /// put together by the hour, day, week or month: as short as the bars can still be told apart, and as the scans are taken.
        /// </summary>
        List<Slot> SlotsOf(int first, int last, double seconds, double width)
        {
            var slots = new List<Slot>();
            _slotSize = default;
            if (last <= first) return slots;
            var apart = new List<double>();
            for (int i = first + 1; i <= last; i++) apart.Add((_all[i].Time - _all[i - 1].Time).TotalSeconds);
            const double leastBetween = 14, leastBar = 12;
            // (what was chosen, unless it is longer than all that is in sight or as thin as a line)
            var own = Chosen(Look.Bars);
            if (own.Count > 0 && (Seconds(own.Unit, own.Count) > seconds || Seconds(own.Unit, own.Count) / seconds * width < 3)) own = default;
            if (own.Count == 0 && (apart.Min() / seconds * width >= leastBetween || apart.Count == 1))
            {
                for (int i = first + 1; i <= last; i++) slots.Add(new Slot { Start = _all[i - 1].Time, End = _all[i].Time, First = i, Last = i });
            }
            else
            {
                apart.Sort();
                double usual = Math.Min(apart[apart.Count / 2] / 2, seconds / 10);   // (a week is not one bar or two)
                var (unit, count) = SlotSizes.FirstOrDefault(size => Seconds(size.Unit, size.Count) >= usual && Seconds(size.Unit, size.Count) / seconds * width >= leastBar);
                if (count == 0) (unit, count) = SlotSizes[SlotSizes.Length - 1];
                if (own.Count > 0) (unit, count) = own;
                _slotSize = (unit, count);
                for (int i = first + 1; i <= last; i++)
                {
                    var start = Begin(_all[i].Time, unit, count);
                    if (slots.Count > 0 && slots[slots.Count - 1].Start == start) slots[slots.Count - 1].Last = i;
                    else slots.Add(new Slot { Start = start, End = Next(start, unit, count), First = i, Last = i });
                }
            }
            foreach (var slot in slots) Sum(slot);
            return slots;
        }

        static (Unit Unit, int Count) Chosen(TideBars bars) => bars switch
        {
            TideBars.Hour => (Unit.Hour, 1), TideBars.Day => (Unit.Day, 1), TideBars.Week => (Unit.Week, 1), TideBars.Month => (Unit.Month, 1), _ => default,
        };

        void Sum(Slot slot)
        {
            slot.Added = new long[Math.Max(1, _layers.Length)];
            slot.Freed = new long[slot.Added.Length];
            for (int i = slot.First; i <= slot.Last; i++)
                for (int j = 0; j < slot.Added.Length; j++)
                {
                    long change = _layers.Length == 0 ? _all[i].Value - _all[i - 1].Value : _layers[j].Sizes[i] - _layers[j].Sizes[i - 1];
                    if (change > 0) slot.Added[j] += change;
                    else slot.Freed[j] += change;
                }
            slot.AllAdded = slot.Added.Sum();
            slot.AllFreed = slot.Freed.Sum();
        }

        /// <summary>What came and what went between the two that are compared.</summary>
        internal (long Added, long Freed) Flowed()
        {
            if (From < 0 || To <= From || _layers.Length > 0 && _layers[0].Sizes.Length != _all.Count) return default;
            var all = new Slot { First = From + 1, Last = To };
            Sum(all);
            return (all.AllAdded, all.AllFreed);
        }

        /// <summary>
        /// How high the bars go.  One that is many times as high as all others would leave nothing of them: it fades out where the
        /// room ends, with its number and an arrow.
        /// </summary>
        double Reach()
        {
            var heights = _slots.SelectMany(slot => new[] { (double)slot.AllAdded, -(double)slot.AllFreed }).Where(height => height > 0).OrderByDescending(height => height).ToArray();
            if (heights.Length == 0) return 0;
            double reach = heights[0];
            if (!Look.Shorten) return reach;
            for (int k = 0; k < Math.Max(1, heights.Length / 6) && heights.Length - k >= 4; k++)
                if (heights[k] > heights[k + 1] * 5) reach = heights[k + 1] * 1.5;
            return reach;
        }

        const double MostBar = 64;

        void DrawBars(DrawingContext dc, Func<double, double> y, DateTime t0, double seconds, int from, int to, List<Rect> taken)
        {
            double zero = Math.Round(y(0)) + 0.5, reach = Reach();
            var gap = Still("CardBg");
            bool folders = _layers.Length > 0 && Settings.Current.Appearance(PageCharts.Added).Coloring != ChartColoring.Change;
            Brush Whole(int part) => Theme.Solid(PageCharts.Of(PageCharts.Added).Color(part));
            Brush added = folders ? null : Whole(0), freed = folders ? null : Whole(1);
            foreach (var slot in _slots)
            {
                slot.Cut = Math.Max(slot.AllAdded, -(double)slot.AllFreed) > reach;
                double left = TimeX(slot.Start, t0, seconds), right = TimeX(slot.End, t0, seconds), width = right - left;
                double inset = width >= 24 ? Math.Min(6, width * 0.12) : width >= 8 ? 1.5 : 0.5;
                double bar = Math.Max(2, Math.Min(MostBar, width - 2 * inset));
                double x = Math.Round(Math.Max(_past.Left, Math.Min(_past.Right - bar, (left + right - bar) / 2)));
                bar = Math.Round(bar);
                bool quiet = from >= 0 && (slot.First <= from || slot.Last > to);
                if (quiet) dc.PushOpacity(Quiet);
                slot.Up = Stack(slot.Added, slot.AllAdded, up: true);
                slot.Down = Stack(slot.Freed, slot.AllFreed, up: false);
                if (quiet) dc.Pop();

                Rect Stack(long[] parts, long all, bool up)
                {
                    if (all == 0) return Rect.Empty;
                    bool cut = Math.Abs((double)all) > reach;
                    // (a cut one keeps the shares of its parts)
                    double whole = Math.Max(1.5, Math.Abs(y(cut ? up ? reach : -reach : all) - zero)), at = zero, sum = 0;
                    if (cut) dc.PushOpacityMask(FadeOut(whole, up));
                    // the folders from the line outward, and what is in none of them last
                    for (int n = 1; n <= parts.Length; n++)
                    {
                        int j = n % parts.Length;
                        if (parts[j] == 0) continue;
                        sum += parts[j] / (double)all;
                        double next = zero + (up ? -1 : 1) * whole * sum, height = Math.Abs(next - at);
                        bool aside = Picked != null && (_layers.Length == 0 || Picked != _layers[j]);
                        if (aside) dc.PushOpacity(0.3);
                        dc.DrawRectangle(!folders ? up ? added : freed : new SolidColorBrush(_layers[j].Color), null, new Rect(x, Math.Min(at, next), bar, Math.Max(0.5, height)));
                        if (aside) dc.Pop();
                        if (folders && height > 4 && sum < 0.999) dc.DrawRectangle(gap, null, new Rect(x, next - 0.5, bar, 1));
                        at = next;
                    }
                    if (cut) dc.Pop();
                    return new Rect(x, up ? zero - whole : zero, bar, whole);
                }
            }
            dc.DrawLine(new Pen(Still("Text2"), 1), new Point(_plot.Left, zero), new Point(_plot.Right, zero));
            if (Look.Labels) SayBars(dc, taken, reach, folders);
        }

        /// <summary>A bar that goes on further than the chart: its end is lost in the background.</summary>
        static Brush FadeOut(double height, bool up)
        {
            double from = Math.Max(0.35, 1 - 34 / height);
            var brush = new LinearGradientBrush { StartPoint = new Point(0, up ? 1 : 0), EndPoint = new Point(0, up ? 0 : 1) };
            brush.GradientStops.Add(new GradientStop(Colors.Black, from));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(18, 0, 0, 0), 1));
            brush.Freeze();
            return brush;
        }

        /// <summary>A few words on the largest bars: the folder most of it was in and how much that was, or how much in all.</summary>
        void SayBars(DrawingContext dc, List<Rect> taken, double reach, bool colors)
        {
            var bars = _slots.SelectMany(slot => new[] { (Parts: slot.Added, All: slot.AllAdded, Box: slot.Up, Up: true, slot.Cut), (Parts: slot.Freed, All: slot.AllFreed, Box: slot.Down, Up: false, slot.Cut) }).Where(bar => bar.All != 0).ToArray();
            if (bars.Length == 0) return;
            double most = bars.Max(bar => bar.Box.Height);
            // (the words of one do not lie on the bar of another)
            var drawn = bars.Select(bar => bar.Box).ToArray();
            foreach (var bar in bars.OrderByDescending(bar => Math.Abs(bar.All)).Take(5))
            {
                if (bar.Box.Height < most * 0.25) continue;
                int main = 0;
                for (int j = 1; j < bar.Parts.Length; j++) if (Math.Abs(bar.Parts[j]) > Math.Abs(bar.Parts[main])) main = j;
                bool told = _layers.Length > 0 && _layers[main].Path != null && bar.Parts[main] / (double)bar.All >= 0.5;
                bool cut = bar.Cut && Math.Abs((double)bar.All) > reach;
                var name = told ? Txt(_layers[main].Name, 11.5, Still("Text")) : null;
                if (name != null)
                {
                    name.MaxTextWidth = 150;
                    name.MaxLineCount = 1;
                    name.Trimming = TextTrimming.CharacterEllipsis;
                }
                foreach (bool full in told ? new[] { true, false } : new[] { false })
                {
                    int sign = colors ? 12 : 0;   // (the color of the folder)
                    var change = Txt((cut ? bar.Up ? "\u2191 " : "\u2193 " : "") + Format.SignedBytes(full ? bar.Parts[main] : bar.All), 11.5, Still("Text"), semi: true);
                    double width = change.Width + (full ? Math.Min(150, name.Width) + 13 + sign : 8), center = bar.Box.X + bar.Box.Width / 2;
                    var box = new Rect(Math.Max(_plot.Left + 2, Math.Min(_plot.Right - width - 2, center - width / 2)), bar.Up ? bar.Box.Top - 20 : bar.Box.Bottom + 2, width, 18);
                    if (box.Top < 0 || box.Bottom > _plot.Bottom + 4 || taken.Any(other => !other.IsEmpty && other.IntersectsWith(box)) || drawn.Any(other => !other.IsEmpty && other != bar.Box && other.IntersectsWith(box))) continue;
                    taken.Add(box);
                    dc.DrawRectangle(Still("CardBg"), null, new Rect(box.X, box.Y + 2, box.Width, box.Height - 3));   // (no line runs through them)
                    double x = box.X + 4;
                    if (full)
                    {
                        if (colors) dc.DrawRectangle(new SolidColorBrush(_layers[main].Color), null, new Rect(x, box.Y + 5, 8, 8));
                        dc.Write(name, new Point(x + sign, box.Y + (18 - name.Height) / 2));
                        x += sign + Math.Min(150, name.Width) + 5;
                    }
                    dc.Write(change, new Point(x, box.Y + (18 - change.Height) / 2));
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ the pointer over a bar

        /// <summary>The bar under the pointer, or above or below it; -1 for none.</summary>
        int SlotAt(double x)
        {
            for (int k = 0; k < _slots.Count; k++)
            {
                var box = _slots[k].Up.IsEmpty ? _slots[k].Down : _slots[k].Up;
                if (!box.IsEmpty && x >= box.Left - 3 && x <= box.Right + 3) return k;
            }
            return -1;
        }

        /// <summary>When it was, in words: an hour of a day, a day, a week or a month, or the two scans it lies between.</summary>
        string WhenOf(Slot slot)
        {
            var length = slot.End - slot.Start;
            if (slot.First == slot.Last && slot.Start == _all[slot.First - 1].Time || length < TimeSpan.FromHours(23))
                return Format.ShortDay(slot.Start, weekday: true) + ", " + Format.Clock(slot.Start) + " \u2013 " +
                    (slot.End.Date == slot.Start.Date || slot.End == slot.Start.Date.AddDays(1) ? "" : Format.ShortDay(slot.End, weekday: true) + ", ") + Format.Clock(slot.End);
            if (length < TimeSpan.FromHours(26)) return Format.FullDay(slot.Start);
            if (length < TimeSpan.FromDays(8)) return Format.ShortDay(slot.Start) + " \u2013 " + Format.ShortDay(slot.End.AddDays(-1));
            return length < TimeSpan.FromDays(32) ? Format.Month(slot.Start) : length < TimeSpan.FromDays(100) ? Format.Month(slot.Start) + " \u2013 " + Format.Month(slot.End.AddDays(-1)) : slot.Start.Year.ToString(CultureInfo.CurrentCulture);
        }

        void DrawSlotHover(DrawingContext dc)
        {
            if (_hoverSlot < 0 || _hoverSlot >= _slots.Count) return;
            var slot = _slots[_hoverSlot];
            var box = slot.Up.IsEmpty ? slot.Down : slot.Down.IsEmpty ? slot.Up : Rect.Union(slot.Up, slot.Down);
            if (box.IsEmpty) return;
            dc.DrawRectangle(null, new Pen(Theme.Text, 1.5), Rect.Inflate(box, 1.5, 1.5));
            var lines = new List<(Color? Color, FormattedText Left, FormattedText Right)>
            {
                (null, Txt(WhenOf(slot), 12.5, Theme.TipText, semi: true), null),
                (null, Txt(Words.Get("Added"), 12, Theme.TipText), Txt(Format.SignedBytes(slot.AllAdded), 12, Theme.TipText, semi: true)),
                (null, Txt(Words.Get("Freed"), 12, Theme.TipText), Txt(Format.SignedBytes(slot.AllFreed), 12, Theme.TipText, semi: true)),
            };
            AddFolders(lines, _layers.Select((layer, j) => (layer, slot.Added[j] + slot.Freed[j])));
            if (slot.Cut) lines.Add((null, Txt(Words.Get("Shortened to fit the chart."), 12, Theme.TipText), null));
            // (what a scan finds can have happened long before it)
            var before = _all[slot.First - 1].Time;
            if (before < slot.Start && (slot.Start - before) > slot.End - slot.Start)
                lines.Add((null, Txt(Words.Alone(string.Format(Words.Get("since the scan of {0}"), Format.ShortDay(before))), 12, Theme.TipText), null));
            DrawCard(dc, lines, box.X + box.Width / 2, box.Width / 2);
        }
    }
}
