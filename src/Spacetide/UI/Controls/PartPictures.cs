using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>A photo as far as it can be read: below a line, what is gone.  As large as there is room for.</summary>
    sealed class PartPhoto : FrameworkElement
    {
        const int Widest = 1400;                // pixels it is unpacked to
        const double Least = 150;

        static readonly Brush Gone = Frozen(Color.FromRgb(0x80, 0x80, 0x80)), OnGone = Frozen(Color.FromRgb(0x14, 0x14, 0x14));

        readonly BitmapSource _picture;
        readonly double _top;
        readonly string _bold, _rest;

        internal PartPhoto(BitmapSource picture, double top, bool small = false)
        {
            (_picture, _top) = (picture, top);
            FlowDirection = FlowDirection.LeftToRight;
            if (top < 1 && !small) (_bold, _rest) = (string.Format(Words.Get("The bottom {0} is gone"), Format.Percent(1 - top, 0)), Words.Get("It stays gray in the saved picture."));
            System.Windows.Automation.AutomationProperties.SetName(this, _bold ?? Words.Get("Picture of what can be recovered"));
        }

        static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>Unpacks a picture (on any thread); null: Windows cannot show it.</summary>
        internal static BitmapSource Read(byte[] bytes)
        {
            try
            {
                var frame = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (frame.PixelWidth >= frame.PixelHeight && frame.PixelWidth > Widest) picture.DecodePixelWidth = Widest;
                else if (frame.PixelHeight > Widest) picture.DecodePixelHeight = Widest;
                picture.StreamSource = new MemoryStream(bytes);
                picture.EndInit();
                picture.Freeze();
                return picture;
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is IOException || ex is ArgumentException || ex is InvalidOperationException || ex is OverflowException || ex is System.Runtime.InteropServices.COMException) { return null; }
        }

        protected override Size MeasureOverride(Size room) =>
            new Size(double.IsInfinity(room.Width) ? Least : room.Width, double.IsInfinity(room.Height) ? Least : room.Height);

        protected override void OnRender(DrawingContext dc)
        {
            double wide = _picture.PixelWidth, high = _picture.PixelHeight, scale = Math.Min(RenderSize.Width / wide, RenderSize.Height / high);
            var box = new Rect(Math.Round((RenderSize.Width - wide * scale) / 2), 0, Math.Round(wide * scale), Math.Round(high * scale));
            dc.DrawImage(_picture, box);
            if (_top >= 1) return;
            double at = Math.Round(box.Height * _top);
            dc.DrawRectangle(Gone, null, new Rect(box.X, at, box.Width, box.Height - at));
            dc.DrawRectangle(Theme.Live("Warning"), null, new Rect(box.X, at - 1, box.Width, 2));
            if (_bold == null || box.Height - at < 30) return;
            var text = new FormattedText(_bold + "  " + _rest, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                System.Windows.Documents.TextElement.GetFontSize(this), OnGone, null, Reading.Letters, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth = Math.Max(40, box.Width - 24), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            text.SetFontWeight(FontWeights.SemiBold, 0, _bold.Length);
            dc.DrawText(text, new Point(box.X + 12, Math.Round(at + (box.Height - at - text.Height) / 2)));
        }
    }

    /// <summary>The entries of an archive, each as large as its file, by the archive's own folders; what is missing is an empty frame.</summary>
    sealed class ArchiveMap : FrameworkElement
    {
        const double Head = 21, Between = 6, Least = 170;

        sealed class Part
        {
            internal string Name;
            internal (string Name, long Bytes, bool Missing)[] Entries;
            internal double Bytes;
        }

        readonly List<Part> _parts;
        readonly bool _heads;
        readonly List<(Rect At, string Name, long Bytes, bool Missing)> _cells = new List<(Rect, string, long, bool)>();
        string _pointed;

        internal ArchiveMap((string Name, long Bytes, bool Missing)[] entries)
        {
            FlowDirection = FlowDirection.LeftToRight;
            _parts = entries.GroupBy(entry => entry.Name.IndexOf('/') is int slash && slash > 0 ? entry.Name.Substring(0, slash) : "").Select(group => new Part
            {
                Name = group.Key.Length == 0 ? Words.Get("(top level)") : group.Key,
                Entries = group.OrderByDescending(entry => entry.Bytes).ToArray(), Bytes = group.Sum(entry => (double)Math.Max(1, entry.Bytes)),
            }).OrderByDescending(part => part.Bytes).ToList();
            _heads = _parts.Count > 1;
            System.Windows.Automation.AutomationProperties.SetName(this, Words.Get("What can be recovered"));
        }

        protected override Size MeasureOverride(Size room) =>
            new Size(double.IsInfinity(room.Width) ? Least : room.Width, double.IsInfinity(room.Height) ? Least : room.Height);

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            _cells.Clear();
            var boxes = new Rect[_parts.Count];
            Divide(_parts.Select(part => part.Bytes), new Rect(0, 0, RenderSize.Width + Between, RenderSize.Height + Between), boxes);
            var frame = new Pen(Theme.Live("Warning"), 1.5);
            var line = Theme.Live("Bg");
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int p = 0; p < boxes.Length; p++)
            {
                var box = boxes[p];
                if (box.Width <= Between + 2 || box.Height <= Between + 2) continue;
                box = new Rect(Math.Round(box.X), Math.Round(box.Y), Math.Round(box.Width - Between), Math.Round(box.Height - Between));
                if (_heads && box.Height > Head * 2 && box.Width > 34)
                {
                    string name = _parts[p].Name, size = "  " + Format.Bytes((long)_parts[p].Bytes);
                    var text = Heading(name + size, name.Length, box.Width, dpi);
                    if (text.WidthIncludingTrailingWhitespace > box.Width) text = Heading(name, name.Length, box.Width, dpi);
                    dc.DrawText(text, new Point(box.X, box.Y));
                    box = new Rect(box.X, box.Y + Head, box.Width, box.Height - Head);
                }
                var entries = _parts[p].Entries;
                var cells = new Rect[entries.Length];
                Divide(entries.Select(entry => (double)Math.Max(1, entry.Bytes)), box, cells);
                for (int i = 0; i < cells.Length; i++)
                {
                    var cell = cells[i];
                    if (cell.Width < 0.5 || cell.Height < 0.5) continue;
                    double gap = Math.Min(cell.Width, cell.Height) > 4 ? 1 : 0;
                    var inner = new Rect(cell.X, cell.Y, Math.Max(0.5, cell.Width - gap), Math.Max(0.5, cell.Height - gap));
                    _cells.Add((cell, entries[i].Name, entries[i].Bytes, entries[i].Missing));
                    if (!entries[i].Missing) dc.DrawRectangle(Shade(FileTypes.OfName(entries[i].Name), i / (double)cells.Length), null, inner);
                }
                // over the others, so that none of them hides a frame
                for (int i = 0; i < cells.Length; i++)
                    if (entries[i].Missing && cells[i].Width >= 0.5 && cells[i].Height >= 0.5)
                        dc.DrawRectangle(line, frame, new Rect(cells[i].X + 0.75, cells[i].Y + 0.75, Math.Max(3, cells[i].Width - 2.5), Math.Max(3, cells[i].Height - 2.5)));
            }
        }

        /// <summary>The colour of a kind, deeper the smaller the file: neighbours stay apart, and the large ones lead.</summary>
        Brush Shade(FileCategory kind, double at)
        {
            int step = (int)(at * Shades);
            ref var brush = ref _shades[(int)kind * Shades + step];
            if (brush == null)
            {
                brush = new SolidColorBrush(Visuals.FromArgb(Visuals.Shade(Theme.Look.Of(kind), Theme.IsLight ? 0.45 * step / Shades : -0.08 - 0.47 * step / Shades)));
                brush.Freeze();
            }
            return brush;
        }

        const int Shades = 24;
        readonly Brush[] _shades = new Brush[((int)FileCategory.Folder + 1) * Shades];

        static void Divide(IEnumerable<double> weights, Rect room, Rect[] into)
        {
            var areas = weights.ToList();
            double scale = room.Width * room.Height / Math.Max(1, areas.Sum());
            for (int i = 0; i < areas.Count; i++) areas[i] *= scale;
            TreemapChart.Squarify(areas, room, into);
        }

        FormattedText Heading(string text, int bold, double room, double dpi)
        {
            var words = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                System.Windows.Documents.TextElement.GetFontSize(this), Theme.Live("Text2"), null, Reading.Letters, dpi) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            words.SetFontWeight(FontWeights.SemiBold, 0, bold);
            words.SetForegroundBrush(Theme.Live("Text"), 0, bold);
            if (words.WidthIncludingTrailingWhitespace > room && bold == text.Length) words.MaxTextWidth = room;
            return words;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var at = e.GetPosition(this);
            var cell = _cells.FirstOrDefault(c => c.At.Contains(at));
            if (cell.Name == _pointed) return;
            _pointed = cell.Name;
            ToolTip = _pointed == null ? null : _pointed.Replace('/', '\\') + "\n" + Format.Bytes(cell.Bytes) + (cell.Missing ? ", " + Words.Get("missing") : "");
        }
    }
}
