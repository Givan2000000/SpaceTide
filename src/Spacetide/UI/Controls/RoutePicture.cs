using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Where files go, drawn: at one side what is taken, each item as large as the space it needs, at the other where it
    /// comes to lie - in the room a drive has, or in the folders it is sorted into - and bands from one to the other.
    /// </summary>
    internal sealed class RoutePicture : FrameworkElement
    {
        /// <summary>A block of either side.</summary>
        internal sealed class Box
        {
            internal string Name, Note;
            internal long Bytes;
            /// <summary>The kind of file that fills it: its colour.</summary>
            internal FileCategory Kind = FileCategory.Other;
            /// <summary>What is inside, the largest first: shown as its parts.</summary>
            internal long[] Parts;
            /// <summary>Not among what is chosen.</summary>
            internal bool Dim;
            /// <summary>What a click on it stands for; null, and it cannot be clicked.</summary>
            internal string Path;
            /// <summary>A drive that can be chosen: the share of it in use, else -1.</summary>
            internal double Used = -1;
            /// <summary>How much it is nobody knows (yet): a low quiet row, never a height that would say something.</summary>
            internal bool Unknown;
            /// <summary>The drives there was no room for, in one row of text; a click asks for them.</summary>
            internal IReadOnlyList<Box> More;
            /// <summary>Its place among the others, for a colour of its own where the kind of file has none; -1 for several together.</summary>
            internal int Place = -1;
        }

        internal string From = "", To = "", Hint = "";
        /// <summary>The largest first.</summary>
        internal IReadOnlyList<Box> Left = Array.Empty<Box>(), Right = Array.Empty<Box>();
        /// <summary>What goes from a left box to a right one, in the order it is drawn.</summary>
        internal IReadOnlyList<(int From, int To, long Bytes)> Bands = Array.Empty<(int, int, long)>();
        /// <summary>The drive all of it goes to, with its room; null while none is chosen or known.</summary>
        internal VolumeInfo Drive;
        /// <summary>What the drive gets fuller by; and that it is at least so much, as the size of some of it is not known.</summary>
        internal long Added;
        internal bool AtLeast;
        /// <summary>The right boxes are drawn as the folders it is sorted into, and the drive as a line of its own under them.</summary>
        internal bool Sorted;
        /// <summary>It cannot go there: nothing flows.</summary>
        internal bool Blocked;
        internal string AddedNote = "";
        /// <summary>The folders to choose from stand at the lower end of the right side.</summary>
        internal bool Folders;
        /// <summary>How much of the height is theirs.  (From the height it has now: a window made smaller draws before anything else hears of it.)</summary>
        internal double Foot => Folders ? Math.Round(Math.Max(ActualHeight * 0.5, ActualHeight - 300)) : 0;

        internal event Action<Box> Picked;
        internal event Action<Box> MenuWanted;

        /// <summary>All bands that carry something, as one shape: what <see cref="Ripples"/> run along.</summary>
        internal Geometry Stream { get; private set; }
        GeometryGroup _stream;

        internal const double Head = 38;
        const double NameHigh = 20, Gap = 8, Low = 4, LeastDrive = 10, MeterHigh = NameHigh + LeastDrive + Gap;
        readonly List<(Rect Area, Box Box)> _areas = new List<(Rect, Box)>();
        Box _over;

        public RoutePicture()
        {
            // (drawn from left to right and turned as a whole where the page runs the other way, so that no name is mirrored)
            FlowDirection = FlowDirection.LeftToRight;
            ClipToBounds = true;
            ToolTipService.SetInitialShowDelay(this, 300);
        }

        internal static Brush Ink(Box box) => PageCharts.InCopy(box.Kind, box.Place) is uint own ? new SolidColorBrush(Visuals.FromArgb(own)) : box.Kind != FileCategory.Folder && box.Kind != FileCategory.Other ? Visuals.CategoryBrush(box.Kind) :
            box.Place < 0 ? Theme.Live("Muted") : new SolidColorBrush(Visuals.FromArgb(Visuals.PaletteColor(box.Place)));

        /// <summary>How wide the right side is; wider with folders under it, which are read.</summary>
        internal double RightWide => Foot > 0 ? Math.Max(150, Math.Min(330, ActualWidth * 0.42)) : Math.Min(260, ActualWidth * 0.30);

        double Turned(double x, double width) => Reading.FromRight ? ActualWidth - x - width : x;

        /// <summary>A text with its beginning at x, no wider than there is room.</summary>
        double Write(DrawingContext dc, string text, double x, double y, double room, Typeface face, double size, Brush ink, int lines = 1)
        {
            if (string.IsNullOrEmpty(text) || room < 12) return 0;
            var drawn = Reading.Drawn(text, face, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawn.MaxLineCount = lines;
            drawn.Trimming = TextTrimming.CharacterEllipsis;
            double width = Math.Min(drawn.Width, room);
            drawn.MaxTextWidth = width + 1;
            dc.Write(drawn, new Point(Turned(x, width + 1), y));
            return width;
        }

        /// <summary>One end of the way, "From" and its name, in the order of the language ("{0}から"); returns where it ends.</summary>
        double End(DrawingContext dc, string way, string name, double x, double room)
        {
            int at = way.IndexOf("{0}", StringComparison.Ordinal);
            string before = at < 0 ? way : way.Substring(0, at).Trim(), after = at < 0 ? "" : way.Substring(at + 3).Trim();
            double end = x + room, more = after.Length > 0 ? Wide(after, Reading.Plain, 17) + 6 : 0;
            if (before.Length > 0) x += Write(dc, before, x, 4, room, Reading.Plain, 17, Theme.Live("Text2")) + 10;
            x += Write(dc, name, x, 4, end - x - more, Reading.Strong, 17, Theme.Live("Text"));
            if (after.Length > 0) x += 6 + Write(dc, after, x + 6, 4, end - x - 6, Reading.Plain, 17, Theme.Live("Text2"));
            return x;
        }

        double Wide(string text, Typeface face, double size) =>
            string.IsNullOrEmpty(text) ? 0 : Reading.Drawn(text, face, size, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).Width;

        void Label(DrawingContext dc, string name, string note, double x, double y, double room, bool dim, string ink = "Text2", string strong = "Text")
        {
            // Write allows an extra pixel to fit the last letter. Leave it and a pixel for the ink at the outer edge.
            room -= 2;
            double wide = Wide(name, Reading.Strong, 12.5), says = Wide(note, Reading.Plain, 12.5);
            // A number cut short would be another number: without room for all of it the size stands alone. The name gives way
            // to it, but for half of the row.
            if (wide + 9 + says > room && note.IndexOf(", ") is > 0 and var size) says = Wide(note = note.Substring(0, size), Reading.Plain, 12.5);
            bool both = note.Length > 0 && says <= Math.Max(room - wide - 9, room / 2);
            wide = Write(dc, name, x + 1, y, both ? room - says - 9 : room - 1, Reading.Strong, 12.5, Theme.Live(dim ? "Muted" : strong));
            if (both) Write(dc, note, x + 9 + wide, y, says + 1, Reading.Plain, 12.5, Theme.Live(dim ? "Muted" : ink));
        }

        /// <summary>How high each box is, with its name over it; those too small to see are still a line.</summary>
        static double[] Heights(IReadOnlyList<Box> boxes, double room, Func<Box, double> weight)
        {
            double left = room - boxes.Count * NameHigh - (boxes.Count - 1) * Gap - boxes.Count(box => box.Unknown) * Low, sum = boxes.Sum(weight);
            var heights = new double[boxes.Count];
            for (int i = 0; i < heights.Length; i++) heights[i] = boxes[i].Unknown ? Low : Math.Max(3, sum > 0 ? left * weight(boxes[i]) / sum : 0);
            // (the lines of the small ones are taken from the largest)
            double over = heights.Sum() - left - boxes.Count(box => box.Unknown) * Low;
            if (over > 0 && heights.Length > 0)
            {
                int most = Array.IndexOf(heights, heights.Max());
                heights[most] = Math.Max(3, heights[most] - over);
            }
            return heights;
        }

        /// <summary>No more boxes than their names have room for: the smallest of them stand together.</summary>
        internal static int Fitting(int count, double height) => Math.Min(count, Math.Max(1, (int)((height - Head) * 0.5 / (NameHigh + Gap))));

        static IReadOnlyList<Box> Fit(IReadOnlyList<Box> boxes, double height, out int kept)
        {
            kept = Fitting(boxes.Count, height);
            if (kept == boxes.Count) return boxes;
            kept--;
            var rest = boxes.Skip(kept).ToList();
            long bytes = rest.Sum(box => box.Bytes);
            bool unknown = rest.All(box => box.Unknown);
            return boxes.Take(kept).Append(new Box
            {
                Name = string.Format(Words.Get("{0} more"), rest.Count.ToString("N0")), Note = unknown ? rest[0].Note : Format.Bytes(bytes), Bytes = bytes,
                Dim = rest.All(box => box.Dim), Unknown = unknown,
            }).ToList();
        }

        /// <summary>The drives to choose from, all of one height that can be read; where some have no room they are one row of text.</summary>
        static IReadOnlyList<Box> FitDrives(IReadOnlyList<Box> drives, double height, out double each)
        {
            double room = height - Head;
            int fit = Math.Max(1, (int)((room + Gap) / (NameHigh + LeastDrive + Gap)));
            int kept = drives.Count <= fit ? drives.Count : Math.Max(1, (int)((room - NameHigh) / (NameHigh + LeastDrive + Gap)));
            bool more = kept < drives.Count;
            each = kept == 0 ? 0 : Math.Max(LeastDrive, (room - (more ? NameHigh : -Gap)) / kept - NameHigh - Gap);
            if (!more) return drives;
            var rest = drives.Skip(kept).ToList();
            return drives.Take(kept).Append(new Box { Name = string.Format(Words.Get("{0} more"), rest.Count.ToString("N0")), Note = "", Path = "", More = rest }).ToList();
        }

        protected override void OnRender(DrawingContext dc)
        {
            _areas.Clear();
            _stream = new GeometryGroup { FillRule = FillRule.Nonzero };
            DrawAll(dc);
            _stream.Freeze();
            Stream = _stream;
        }

        void DrawAll(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // (so that the tips and clicks find it)
            if (w < 220 || h < 140) return;
            double leftWide = Math.Min(280, w * 0.37), rightWide = RightWide, rightAt = w - rightWide, rightHigh = h - Foot;
            // Leave room beside a long source name for the destination's heading and the start of its name.
            string toward = To.Length == 0 ? Words.Get("Choose a drive") : Words.Get("To {0}");
            double heading = Wide(toward.Replace("{0}", ""), Reading.Plain, 17);
            double reserve = Math.Min(w / 2, heading + (To.Length == 0 ? 14 : 44));
            double from = End(dc, Words.Get("From {0}"), From, 1, Math.Min(rightAt, w - reserve) - 25);
            double toAt = Math.Max(from + 24, Math.Min(rightAt, w - heading - Wide(To, Reading.Strong, 17) - 14));
            End(dc, toward, To, toAt + 1, w - toAt - 3);
            _areas.Add((new Rect(Turned(toAt, w - toAt), 0, w - toAt, Head), new Box { Name = To, Note = "" }));

            var left = Fit(Left, h, out int keptLeft);
            var starts = Side(dc, left, 0, leftWide, Heights(left, h - Head, box => box.Bytes));
            if (left.Count == 0)
            {
                var area = new Rect(Turned(0, leftWide), Head + NameHigh, leftWide, h - Head - NameHigh);
                if (Hint.Length > 0) dc.DrawRoundedRectangle(null, new Pen(Theme.Live("BorderBrush"), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) }, area, 4, 4);
                // (nothing to say while the list is gone through for the first time)
                var hint = Reading.Drawn(Hint, Reading.Plain, 12.5, Theme.Live("Text2"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                hint.TextAlignment = TextAlignment.Center;
                hint.MaxTextWidth = Math.Max(40, leftWide - 32);
                dc.Write(hint, new Point(area.X + 16, area.Y + (area.Height - hint.Height) / 2));
                starts = new[] { area };
            }
            double x0 = leftWide + 3, x1 = rightAt - 2;
            if (Drive != null && !Sorted)
            {
                DrawDrive(dc, left, starts, x0, x1, rightWide, rightHigh);
                return;
            }
            var quiet = Theme.Live("Elevated");
            if (Right.Count > 0 && Right[0].Used >= 0)
            {
                // nothing goes anywhere yet: each drive could take it
                var drives = FitDrives(Right, rightHigh, out double high);
                var places = Side(dc, drives, rightAt, rightWide, drives.Select(box => box.More != null ? 0 : high).ToArray()).Where((area, i) => drives[i].More == null).ToArray();
                double each = starts.Sum(area => area.Height) / places.Length, top = starts[0].Y;
                for (int i = 0; i < places.Length; i++, top += each) Band(dc, x0, top, each - 2, x1, places[i].Y, places[i].Height, quiet, 0.5);
                return;
            }
            if (Drive != null)
            {
                rightHigh -= MeterHigh + Gap;
                DrawMeter(dc, x1 + 2, rightHigh + Gap, rightWide);
            }
            var right = Fit(Right, rightHigh, out _);
            var ends = Side(dc, right, rightAt, rightWide, Heights(right, rightHigh - Head, box => box.Bytes));
            if (Blocked) return;
            var went = new double[left.Count];
            var came = new double[right.Count];
            foreach (var (a, b, bytes) in Bands)
            {
                int i = Math.Min(a, left.Count - 1), j = Math.Min(b, right.Count - 1);
                if (left[i].Unknown || left[i].Bytes == 0)
                {
                    Band(dc, x0, starts[i].Y, starts[i].Height, x1, ends[j].Y + came[j], 0, Theme.Live("Muted"), 0.6);
                    continue;
                }
                double high = starts[i].Height * bytes / Math.Max(1, left[i].Bytes), low = ends[j].Height * bytes / Math.Max(1, right[j].Bytes);
                // what arrives is seen in the box it goes into, in its own colour
                if (low >= 0.5) dc.DrawRectangle(Ink(left[i]), new Pen(Theme.Live("Bg"), 0.5), new Rect(ends[j].X, ends[j].Y + came[j], ends[j].Width, low));
                Band(dc, x0, starts[i].Y + went[i], high, x1, ends[j].Y + came[j], low, Ink(left[i]), left[i].Dim ? 0.1 : 0.55);
                went[i] += high;
                came[j] += low;
            }
        }

        /// <summary>One side: each box under its name.  Gives the areas of the boxes.</summary>
        Rect[] Side(DrawingContext dc, IReadOnlyList<Box> boxes, double x, double wide, double[] heights)
        {
            var areas = new Rect[boxes.Count];
            double y = Head;
            for (int i = 0; i < boxes.Count; i++)
            {
                var box = boxes[i];
                if (box.More != null)
                {
                    var ink = Theme.Live(_over?.More != null ? "Text" : "Text2");
                    double end = x + Write(dc, box.Name, x + 1, y, wide - 20, Reading.Plain, 12.5, ink);
                    var arrow = Visuals.Icon("IcChevronDown");
                    dc.PushTransform(new MatrixTransform(8 / arrow.Bounds.Width, 0, 0, 8 / arrow.Bounds.Width, Turned(end + 8, 8) - arrow.Bounds.X * 8 / arrow.Bounds.Width,
                        y + 5.5 - arrow.Bounds.Y * 8 / arrow.Bounds.Width));
                    dc.DrawGeometry(ink, null, arrow);
                    dc.Pop();
                    _areas.Add((new Rect(Turned(x, wide), y, wide, NameHigh), box));
                    continue;
                }
                Label(dc, box.Name, box.Note, x, y, wide, box.Dim);
                var area = areas[i] = new Rect(Turned(x, wide), y + NameHigh, wide, heights[i]);
                if (box.Used >= 0) Room(dc, area, box.Used, box.Path == _over?.Path);
                else if (box.Unknown) dc.DrawRectangle(Theme.Live("RowBarFolder"), null, area);
                else Fill(dc, area, box);
                if (box.Path != null && box.Path == _over?.Path)
                    dc.DrawRectangle(null, new Pen(Theme.Live("Text"), 1), new Rect(area.X + 0.5, area.Y + 0.5, area.Width - 1, Math.Max(1, area.Height - 1)));
                _areas.Add((new Rect(area.X, y, wide, NameHigh + heights[i]), box));
                y += NameHigh + heights[i] + Gap;
            }
            return areas;
        }

        /// <summary>
        /// A color of which only a share is seen, in the color itself: without a graphics card every PushOpacity takes milliseconds,
        /// however small what it is for, and there are a hundred parts in here.
        /// </summary>
        static Color Share(Brush ink, double share)
        {
            var color = ((SolidColorBrush)ink).Color;
            return Color.FromArgb((byte)Math.Round(color.A * ink.Opacity * share), color.R, color.G, color.B);
        }

        static Brush Shared(Brush ink, double share)
        {
            var brush = new SolidColorBrush(Share(ink, share));
            brush.Freeze();
            return brush;
        }

        static void Fill(DrawingContext dc, Rect area, Box box)
        {
            Brush ink = Ink(box);
            double strength = box.Dim ? 0.25 : 1;
            if (box.Parts == null || box.Parts.Length < 2 || area.Height < 12) dc.DrawRectangle(box.Dim ? Shared(ink, strength) : ink, null, area);
            else
            {
                double all = box.Parts.Sum(part => (double)part);
                var rects = new Rect[box.Parts.Length];
                TreemapChart.Squarify(box.Parts.Select(part => part / all * area.Width * area.Height).ToList(), area, rects);
                var line = new Pen(Theme.Live("Bg"), 1);
                for (int i = 0; i < rects.Length; i++)
                {
                    if (rects[i].Width < 1 || rects[i].Height < 1) continue;
                    // (the smaller, the darker: the parts can be told apart without a second colour)
                    dc.DrawRectangle(Shared(ink, strength * (1 - 0.5 * i / rects.Length)), line, rects[i]);
                }
            }
        }

        /// <summary>A drive: what is in use of it, and what is free under that; beside it where the row is low.</summary>
        static void Room(DrawingContext dc, Rect area, double used, bool chosen)
        {
            dc.DrawRectangle(Theme.Live("CardBg"), new Pen(Theme.Live("BorderBrush"), 1), area);
            bool low = area.Height < 28;
            double wide = low ? area.Width * used : area.Width;
            dc.DrawRectangle(Theme.Live(chosen ? "CopyDrive" : "RowBarFolder"), null,
                new Rect(Reading.FromRight ? area.Right - wide : area.X, area.Y, wide, low ? area.Height : area.Height * used));
        }

        /// <summary>The drive under the folders on it: how full it is, and what comes.</summary>
        void DrawMeter(DrawingContext dc, double x, double y, double wide)
        {
            double total = Math.Max(1, Drive.TotalBytes);
            long after = Drive.FreeBytes - Added;
            Label(dc, Drive.DisplayName, after < 0 ? string.Format(Words.Get("{0} more room needed"), Format.Bytes(-after)) :
                string.Format(Words.Get(Added == 0 || AtLeast ? "{0} free" : "{0} free after"), Format.Bytes(AtLeast ? Drive.FreeBytes : after)), x + 1, y, wide, false, after < 0 ? "DangerText" : "Text2");
            var area = new Rect(Turned(x, wide), y + NameHigh, wide, LeastDrive);
            if (after < 0)
            {
                // (more than the drive: all of it has the width, in use, what fits and what does not)
                double all = Drive.UsedBytes + (double)Added, taken = Math.Round(wide * Drive.UsedBytes / all), fits = Math.Round(wide * Drive.FreeBytes / all), missing = Math.Max(3, wide - taken - fits);
                Rect Part(double from, double width) => new Rect(Reading.FromRight ? area.Right - from - width : area.X + from, area.Y, width, area.Height);
                dc.DrawRectangle(Theme.Live("CopyDrive"), null, Part(0, taken));
                if (fits > 1) dc.DrawRectangle(Theme.Live("Text2"), null, Part(taken + 1, fits - 1));
                FigurePicture.DrawHatched(dc, Part(wide - missing + 1, missing - 1), 4);
                return;
            }
            Room(dc, area, Drive.UsedBytes / total, true);
            if (Added <= 0) return;
            double used = wide * Drive.UsedBytes / total, more = Math.Min(wide, Math.Max(3, wide * Added / total));
            used = Math.Min(used, wide - more);
            dc.DrawRectangle(Theme.Live("Text2"), null, new Rect(Reading.FromRight ? area.Right - used - more : area.X + used, area.Y, more, area.Height));
        }

        void DrawDrive(DrawingContext dc, IReadOnlyList<Box> left, Rect[] starts, double x0, double x1, double wide, double h)
        {
            double total = Math.Max(1, Drive.TotalBytes), used = Drive.UsedBytes, high = h - Head - NameHigh, top = Head + NameHigh;
            double at = Turned(x1 + 2, wide), scale = high / total;
            if (!Blocked && Added > Drive.FreeBytes)
            {
                DrawTooFull(dc, left, starts, x0, x1, wide, top, high);
                return;
            }
            var area = new Rect(at, top, wide, high);
            Room(dc, area, used / total, true);
            Label(dc, Drive.DisplayName, string.Format(Words.Get("{0} free"), Format.Bytes(Drive.FreeBytes)), x1 + 1, Head, wide, false);
            // (what is written over the part in use has the ink that goes with its color)
            bool Over(double at) => at + 9 < top + used * scale;
            Write(dc, string.Format(Words.Get("{0} used now"), Format.Bytes(Drive.UsedBytes)), x1 + 11, top + 6, wide - 18, Reading.Plain, 12.5, Theme.Live(Over(top + 6) ? "CopyDriveSoft" : "Text2"));
            if (Blocked) return;
            // What comes is drawn where the drive's free part begins, and never so thin that it cannot be seen. What only changes
            // its folder on the drive is in the used part already.
            double sum = left.Where(box => !box.Dim).Sum(box => (double)box.Bytes), done = 0;
            double added = sum == 0 ? 0 : Math.Min(Added > 0 ? high : used * scale, Math.Max(3, (Added > 0 ? Added : sum) * scale));
            double y = Added > 0 ? Math.Min(top + high - added, top + used * scale) : top + used * scale - added;
            long after = Drive.FreeBytes - Added;
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i].Dim) continue;
                if (left[i].Unknown || left[i].Bytes == 0)
                {
                    Band(dc, x0, starts[i].Y, starts[i].Height, x1, y + done, 0, Theme.Live("Muted"), 0.6);
                    continue;
                }
                double part = added * left[i].Bytes / sum;
                dc.DrawRectangle(Ink(left[i]), null, new Rect(at, y + done, wide, Math.Max(0.5, part)));
                Band(dc, x0, starts[i].Y, starts[i].Height, x1, y + done, part, Ink(left[i]), 0.55);
                done += part;
            }
            if (Added == 0) return;
            string plus = AtLeast ? string.Format(Words.Get("{0} and more"), Format.Bytes(Added)) : Format.Bytes(Added);
            if (y - top > 48) Label(dc, "+" + plus, AddedNote, x1 + 11, y - 22, wide - 18, false, Over(y - 22) ? "CopyDriveSoft" : "Text2", Over(y - 22) ? "CopyDriveText" : "Text");
            if (AtLeast && after >= 0) return;
            double under = y + added + 6, line = under + 18 < h ? under : top + 26;
            Write(dc, string.Format(Words.Get("{0} free after"), Format.Bytes(after)), x1 + 11, line, wide - 18, Reading.Plain, 12.5, Theme.Live(Over(line) ? "CopyDriveSoft" : "Text2"), under + 34 < h ? 2 : 1);
        }

        /// <summary>
        /// More comes than the drive has room for: what is in use has one half of the height, and what comes the other, the part that
        /// fits and the part that does not by their sizes, each high enough to be read.
        /// </summary>
        void DrawTooFull(DrawingContext dc, IReadOnlyList<Box> left, Rect[] starts, double x0, double x1, double wide, double top, double high)
        {
            const double least = 24, apart = 2;
            double at = Turned(x1 + 2, wide), come = Math.Round(high / 2), y = top + high - come;
            Label(dc, Drive.DisplayName, string.Format(Words.Get("{0} free"), Format.Bytes(Drive.FreeBytes)), x1 + 1, Head, wide, false);
            dc.DrawRectangle(Theme.Live("CopyDrive"), null, new Rect(at, top, wide, y - apart - top));
            if (y - top >= least) Write(dc, string.Format(Words.Get("{0} used now"), Format.Bytes(Drive.UsedBytes)), x1 + 11, top + 6, wide - 18, Reading.Plain, 12.5, Theme.Live("CopyDriveSoft"));

            // the bands arrive where both of them are
            double sum = left.Where(box => !box.Dim).Sum(box => (double)box.Bytes), done = 0;
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i].Dim) continue;
                double part = left[i].Unknown || sum == 0 ? 0 : come * left[i].Bytes / sum;
                if (part == 0) Band(dc, x0, starts[i].Y, starts[i].Height, x1, y + done, 0, Theme.Live("Muted"), 0.6);
                else Band(dc, x0, starts[i].Y, starts[i].Height, x1, y + done, part, Ink(left[i]), 0.55);
                done += part;
            }

            double fits = 0;
            if (Drive.FreeBytes > 0)
            {
                fits = Math.Round(Math.Max(Math.Min(least, come / 2), Math.Min(come - Math.Min(least, come / 2), come * Drive.FreeBytes / Added)));
                dc.DrawRectangle(Theme.Live("Text2"), null, new Rect(at, y, wide, fits - apart));
                if (fits - apart >= 18)
                    Write(dc, string.Format(Words.Get("{0} fits"), Format.Bytes(Drive.FreeBytes)), x1 + 11, y + (fits - apart) / 2 - 9, wide - 18, Reading.Strong, 12.5, Theme.LettersOn(Theme.Look.Text2));
            }
            var over = new Rect(at, y + fits, wide, come - fits);
            FigurePicture.DrawHatched(dc, over, 7);
            if (over.Height < 20) return;
            string says = string.Format(Words.Get("{0} does not fit"), Format.Bytes(Added - Drive.FreeBytes));
            double said = Math.Min(wide - 12, Wide(says, Reading.Strong, 12.5) + 12), line = over.Y + (over.Height - 20) / 2;
            var plate = new Rect(Turned(x1 + 7, said), line, said, 20);
            dc.DrawRectangle(Theme.Live("CardBg"), null, plate);
            dc.DrawRectangle(Theme.Live("DangerSoft"), null, plate);
            Write(dc, says, x1 + 11, line + 1, said - 6, Reading.Strong, 12.5, Theme.Live("Text"));
        }

        /// <summary>A band that leaves one side at its full height and arrives at the other at its own.</summary>
        void Band(DrawingContext dc, double x0, double y0, double h0, double x1, double y1, double h1, Brush ink, double strength)
        {
            if (h0 <= 0 || h1 < 0) return;
            double a = Reading.FromRight ? ActualWidth - x0 : x0, b = Reading.FromRight ? ActualWidth - x1 : x1, middle = (a + b) / 2;
            h1 = Math.Max(0.6, h1);
            var shape = new StreamGeometry();
            using (var to = shape.Open())
            {
                to.BeginFigure(new Point(a, y0), true, true);
                to.BezierTo(new Point(middle, y0), new Point(middle, y1), new Point(b, y1), true, false);
                to.LineTo(new Point(b, y1 + h1), true, false);
                to.BezierTo(new Point(middle, y1 + h1), new Point(middle, y0 + h0), new Point(a, y0 + h0), true, false);
            }
            shape.Freeze();
            if (strength > 0.5) _stream.Children.Add(shape);
            // it grows stronger on its way
            var (begins, ends) = (Share(ink, strength * 70 / 255), Share(ink, strength));
            var fade = Reading.FromRight ? new LinearGradientBrush(ends, begins, 0) : new LinearGradientBrush(begins, ends, 0);
            fade.Freeze();
            dc.DrawGeometry(fade, null, shape);
        }

        Box At(Point point) => _areas.FirstOrDefault(area => area.Area.Contains(point)).Box;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var box = At(e.GetPosition(this));
            Over(box);
            Cursor = box?.Path != null ? Cursors.Hand : null;
            string tip = box == null || box.Name.Length == 0 ? null : (box.Name + "\n" + box.Note).TrimEnd();
            if (!Equals(ToolTip, tip)) ToolTip = tip;
        }

        void Over(Box box)
        {
            if (box?.Path == _over?.Path) return;
            _over = box;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e) => Over(null);

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (At(e.GetPosition(this)) is Box { Path: not null } box) MenuWanted?.Invoke(box);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (At(e.GetPosition(this)) is Box { Path: not null } box) Picked?.Invoke(box);
        }
    }
}
