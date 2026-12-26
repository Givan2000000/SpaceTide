using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a clean-up takes away, washed off: each item is a tile as large as its size (the small ones large enough to be seen),
    /// in the color it has in the page's map, and a jet of water takes the color off lane by lane, as far as its files are really
    /// gone: an empty place is left.  Below, the free space of the drive climbs with it.
    /// </summary>
    internal sealed class Washing : FrameworkElement
    {
        const int Most = 48;
        const double Lane = 26, Foot = 44, Shine = .45;

        sealed class Tile
        {
            internal string Name;
            internal double Bytes, Gone, Shown;   // (Shown: the share that is washed on screen; it follows what is gone)
            internal double Area;   // (its share of the floor, and of the time the water takes)
            internal bool OnDrive, Taken;
            internal int Turn;   // (the order they are worked on, which the water keeps)
            internal int Hue;   // (its place among the colors of boxes; below zero, gray)
            internal Rect Box;
            internal double Real => Bytes <= 0 ? Taken ? 1 : 0 : Math.Min(1, Gone / Bytes);
        }

        readonly List<Tile> _tiles = new List<Tile>();
        readonly Tile[] _of;
        readonly double _all;
        readonly DispatcherTimer _clock = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        Tile _at, _work;   // where the water is, and what is worked on
        DrawingGroup _full, _empty;
        Brush _made;   // (what came back; another one is another theme)
        double _now, _pace, _shine = -1;
        int _turns;
        DateTime _last;

        /// <summary>The drive most of it is on, as it was before; null while it has not answered.</summary>
        internal VolumeInfo Drive;
        /// <summary>False while the task is held: then the water is off.</summary>
        internal Func<bool> Runs = () => true;
        /// <summary>The example in Settings begins again when all is gone.</summary>
        internal bool Again;

        internal Washing(IList<(string Name, long Bytes, bool OnDrive, int Hue)> items)
        {
            FlowDirection = FlowDirection.LeftToRight;   // (what is drawn is not turned round with the page)
            IsHitTestVisible = false;
            _of = new Tile[items.Count];
            foreach (int i in Enumerable.Range(0, items.Count).OrderByDescending(i => items[i].Bytes))
            {
                var (name, bytes, on, hue) = items[i];
                if (_tiles.Count < Most) _tiles.Add(_of[i] = new Tile { Name = name, OnDrive = on, Bytes = bytes, Hue = hue });
                else
                {
                    (_of[i] = _tiles[Most - 1]).Bytes += bytes;
                    _of[i].Name = Words.Get("Everything else");
                    _of[i].Hue = -1;
                }
            }
            _tiles.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
            _all = Math.Max(1, _tiles.Sum(tile => tile.Bytes));
            double least = Math.Min(.07, .6 / Math.Max(1, _tiles.Count));
            foreach (var tile in _tiles) tile.Area = Math.Max(least, tile.Bytes / _all);
            double areas = _tiles.Sum(tile => tile.Area);
            foreach (var tile in _tiles) tile.Area /= areas;
            _at = _tiles.FirstOrDefault();
            _clock.Tick += (s, e) => Step();
#if TESTS
            if (Actions.Film != null) _clock.Interval = TimeSpan.FromMilliseconds(8);
#endif
            IsVisibleChanged += (s, e) =>
            {
                _last = DateTime.UtcNow;
                _clock.IsEnabled = IsVisible;
            };
        }

        /// <summary>So many more bytes of an item are gone; it is the one that is worked on.</summary>
        internal void Take(int item, long bytes)
        {
            if (_of[item] is not { } tile) return;
            tile.Gone += bytes;
            if (!tile.Taken) tile.Turn = ++_turns;
            tile.Taken = true;
            _work = tile;
        }

        /// <summary>The work is over: the last lanes in one stroke, then a light over the empty places.  At once where nobody sees it.</summary>
        internal async Task Finish()
        {
            // (a moment for each that is still to do, all of them within less than a second)
            _pace = Math.Max(.6, Left / Math.Min(.8, .3 + .12 * _tiles.Count(tile => tile.Shown < tile.Real)));
            for (int i = 0; i < 45 && IsVisible && !(_shine > 1); i++) await Task.Delay(30);
        }

#if TESTS
        internal bool TakenForTest(int item) => _of[item]?.Gone > 0;
        internal (double Shown, double Real, bool Shines) StateForTest => (_tiles.Sum(tile => tile.Shown * tile.Bytes) / _all, _tiles.Sum(tile => tile.Real * tile.Bytes) / _all, _shine >= 0);
#endif

        double Left => Behind(null);

        double Behind(Tile but) => _tiles.Sum(tile => tile == but ? 0 : Math.Max(0, tile.Real - tile.Shown) * tile.Area);

        void Step()
        {
            double past = Math.Min(.1, (DateTime.UtcNow - _last).TotalSeconds);
            _last = DateTime.UtcNow;
            if (_work == null || !Runs() || Window.GetWindow(this)?.WindowState == WindowState.Minimized) { if (_now != 0) InvalidateVisual(); _now = 0; return; }
            _now += past;
            // (slow work: the water waits where the files are; fast work: it makes up for it within a moment, soonest what the work has left behind)
            double left = Left, late = Again || _pace > 0 ? 0 : Behind(_work);
            double reach = past * (_pace > 0 ? _pace : Again ? .24 : late > 0 ? Math.Max(1.2, late / .2) : Math.Max(.2, left / .7));
            while (reach > 0 && left > 0)
            {
                if (_at.Shown >= _at.Real && _tiles.Where(tile => tile.Shown < tile.Real).OrderBy(tile => tile.Turn).FirstOrDefault() is { } next) _at = next;
                double need = (_at.Real - _at.Shown) * _at.Area;
                if (need <= 0) break;
                if (need <= reach) _at.Shown = _at.Real;
                else _at.Shown += reach / _at.Area;
                reach -= need;
            }
            left = Left;
            if (left <= 0 && _work != null) _at = _work;
            if ((_pace > 0 || Again) && left <= 0) _shine = Math.Max(0, _shine) + past / Shine;
            if (Again && _shine > 3)
            {
                _shine = -1;
                foreach (var tile in _tiles) tile.Shown = 0;
                _at = _tiles[0];
            }
            InvalidateVisual();
        }

        protected override Size ArrangeOverride(Size size)
        {
            _made = null;
            return size;
        }

        /// <summary>The floor before and after, drawn once: full of color, and empty.</summary>
        void Make(Rect floor)
        {
            var boxes = new Rect[_tiles.Count];
            TreemapChart.Squarify(_tiles.ConvertAll(tile => tile.Area * floor.Width * floor.Height), floor, boxes);
            var sheen = new LinearGradientBrush(Color.FromArgb(20, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
            var edge = new Pen(V.Res("Line"), 1);
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            DrawingGroup Floor(bool empty)
            {
                var drawing = new DrawingGroup();
                using (var dc = drawing.Open())
                    foreach (var tile in _tiles)
                    {
                        if (tile.Box.Width < 1 || tile.Box.Height < 1) continue;
                        uint color = CleanMap.ColorOf(tile.Hue);
                        dc.DrawRectangle(empty ? V.Res("Track") : new SolidColorBrush(Visuals.FromArgb(color)), null, tile.Box);
                        if (!empty) dc.DrawRectangle(sheen, null, tile.Box);
                        else if (tile.Box.Width > 2 && tile.Box.Height > 2) dc.DrawRectangle(null, edge, Rect.Inflate(tile.Box, -.5, -.5));
                        CleanMap.Label(dc, tile.Name, Format.Bytes((long)tile.Bytes), tile.Box, empty ? V.Res("Muted") : Theme.LettersOn(color), dip);
                    }
                return drawing;
            }
            for (int i = 0; i < boxes.Length; i++)
            {
                double x = Math.Round(boxes[i].X), y = Math.Round(boxes[i].Y);
                _tiles[i].Box = new Rect(x, y, Math.Max(0, Math.Round(boxes[i].Right) - x - 1), Math.Max(0, Math.Round(boxes[i].Bottom) - y - 1));
            }
            _full = Floor(false);
            _empty = Floor(true);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_tiles.Count == 0 || ActualWidth < 40 || ActualHeight < Foot + 20) return;
            var floor = new Rect(0, 0, ActualWidth, ActualHeight - Foot);
            if (_made != V.Res("SuccessFill"))
            {
                _made = V.Res("SuccessFill");
                Make(floor);
            }
            dc.DrawDrawing(_full);
            var washed = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var tile in _tiles)
                if (tile.Shown > 0) Lanes(tile, washed.Children);
            dc.PushClip(washed);
            dc.DrawDrawing(_empty);
            if (_shine >= 0 && _shine < 1)
            {
                double x = -120 + _shine * (floor.Width + 240);
                dc.DrawRectangle(Light(new Point(x - 90, 0), new Point(x + 90, 60), 0, 46, 0), null, floor);
            }
            dc.Pop();
            if (_now > 0 && _shine < 0 && _at.Shown < 1)
            {
                dc.PushClip(new RectangleGeometry(new Rect(RenderSize)));   // no drop flies out of the picture
                Water(dc, _at);
                dc.Pop();
            }
            Free(dc, floor.Bottom);
        }

        static (int Lane, double Along, double High, bool Back) Front(Tile tile)
        {
            int lanes = Math.Max(1, (int)Math.Round(tile.Box.Height / Lane));
            double at = Math.Min(lanes - 1e-6, tile.Shown * lanes);
            return ((int)at, (at - (int)at) * tile.Box.Width, tile.Box.Height / lanes, (int)at % 2 == 1);
        }

        static void Lanes(Tile tile, GeometryCollection washed)
        {
            var box = tile.Box;
            var (lane, along, high, back) = Front(tile);
            if (tile.Shown >= 1) { washed.Add(new RectangleGeometry(box)); return; }
            if (lane > 0) washed.Add(new RectangleGeometry(new Rect(box.X, box.Y, box.Width, lane * high)));
            // the lane it is in, its front round as the water spreads, and flat against the wall
            double y = box.Y + lane * high, round = Math.Min(Math.Min(along, high) / 2, box.Width - along);
            if (along < 1) return;
            washed.Add(new RectangleGeometry(new Rect(back ? box.Right - along : box.X, y, along, high), round, high / 2));
            washed.Add(new RectangleGeometry(new Rect(back ? box.Right - along + round : box.X, y, along - round, high)));
        }

        /// <summary>The jet at the front of the lane: a fan of water, wet floor behind it, and drops that carry the color off.</summary>
        void Water(DrawingContext dc, Tile tile)
        {
            var box = tile.Box;
            var (lane, along, high, back) = Front(tile);
            double ahead = back ? -1 : 1, x = (back ? box.Right : box.X) + ahead * (along + .5 * Math.Sin(_now * 9)), y = box.Y + (lane + .5) * high;
            double wet = Math.Min(along, 90);
            dc.PushClip(new RectangleGeometry(box));
            if (wet > 1)
                dc.DrawRectangle(Light(new Point(x - ahead * wet, 0), new Point(x, 0), 0, 22, 56), null,
                    new Rect(Math.Min(x, x - ahead * wet), y - high / 2, wet, high));
            dc.Pop();
            var fan = new StreamGeometry();
            using (var to = fan.Open())
            {
                to.BeginFigure(new Point(x - ahead * 46, y - 1.5), true, true);
                to.LineTo(new Point(x, y - high * .56), false, false);
                to.QuadraticBezierTo(new Point(x + ahead * 7, y), new Point(x, y + high * .56), false, false);
                to.LineTo(new Point(x - ahead * 46, y + 1.5), false, false);
            }
            dc.DrawGeometry(Light(new Point(x - ahead * 46, 0), new Point(x + ahead * 4, 0), 8, 34, 105), null, fan);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(62, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, new Point(x + ahead * 2, y), high * .55, high * .85);
            var color = new SolidColorBrush(Visuals.FromArgb(CleanMap.ColorOf(tile.Hue)));
            for (int i = 0; i < 9; i++)
            {
                double own = i * .618 % 1, fly = (_now * (.8 + .5 * own) + i * .37) % 1, turn = (i * .7548 % 1 - .5) * 2.7;
                double far = 5 + fly * (10 + 16 * own);
                dc.PushOpacity((1 - fly) * (i % 2 == 0 ? .9 : .45));
                dc.DrawEllipse(i % 2 == 0 ? color : Brushes.White, null, new Point(x + ahead * Math.Cos(turn) * far, y + Math.Sin(turn) * far + 9 * fly * fly), .8 + own, .8 + own);
                dc.Pop();
            }
        }

        static Brush Light(Point from, Point to, params byte[] strength)
        {
            var stops = new GradientStopCollection(strength.Select((at, i) => new GradientStop(Color.FromArgb(at, 255, 255, 255), i / (double)(strength.Length - 1))));
            return new LinearGradientBrush(stops, from, to) { MappingMode = BrushMappingMode.Absolute };
        }

        /// <summary>The drive under it: what is used, what came back, and what was free before.</summary>
        void Free(DrawingContext dc, double top)
        {
            if (Drive == null || Drive.TotalBytes <= 0) return;
            double won = _tiles.Where(tile => tile.OnDrive).Sum(tile => tile.Shown * tile.Bytes), free = Math.Min(Drive.TotalBytes, Drive.FreeBytes + won);
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip, wide = ActualWidth;
            var name = Reading.Drawn(string.Format(Words.Get("Free on {0}"), LocationButton.DriveName(Drive.Root)), Reading.Plain, 13, V.Res("Text2"), dip);
            var amount = Reading.Drawn(Format.Bytes((long)free), Reading.Strong, 18, V.Res(won > 0 ? "Success" : "Text"), dip);
            name.MaxTextWidth = Math.Max(20, wide - amount.Width - 14);
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            bool mirrored = Reading.FromRight;
            dc.Write(name, new Point(mirrored ? wide - name.Width : 0, top + 13));
            dc.Write(amount, new Point(mirrored ? 0 : wide - amount.Width, top + 8));
            double back = won <= 0 ? 0 : Math.Max(3, wide * won / Drive.TotalBytes), used = Math.Max(0, Math.Min(wide - back, wide * (1 - free / Drive.TotalBytes)));
            void Part(Brush ink, double from, double to) => dc.DrawRectangle(ink, null, new Rect(mirrored ? wide - to : from, top + 37, Math.Max(0, to - from), 7));
            Part(V.Res("Track"), 0, wide);
            Part(V.Res("Text2"), 0, used);
            Part(_made, used, used + back);
        }
    }
}
