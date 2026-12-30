using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.UI.Views;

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
        readonly int _turn;                     // quarters to the right that the camera asks for
        readonly string _bold, _rest;

        internal PartPhoto((BitmapSource Source, int Turn) picture, double top, bool small = false)
        {
            (_picture, _turn, _top) = (picture.Source, picture.Turn, top);
            FlowDirection = FlowDirection.LeftToRight;
            if (top < 1 && !small && _turn == 0) (_bold, _rest) = (string.Format(Words.Get("The bottom {0} is missing"), Format.Percent(1 - top, 0)), Words.Get("It stays gray in the saved picture."));
            System.Windows.Automation.AutomationProperties.SetName(this, _bold ?? Words.Get("Picture of what can be recovered"));
        }

        static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>Unpacks a picture (on any thread); null: Windows cannot show it.</summary>
        internal static (BitmapSource Source, int Turn)? Read(byte[] bytes) => Read(new MemoryStream(bytes), Widest);

        internal static (BitmapSource Source, int Turn)? Read(Stream from, int widest)
        {
            try
            {
                var frame = BitmapFrame.Create(from, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                int turn = TurnOf(frame);
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (frame.PixelWidth >= frame.PixelHeight && frame.PixelWidth > widest) picture.DecodePixelWidth = widest;
                else if (frame.PixelHeight > widest) picture.DecodePixelHeight = widest;
                from.Position = 0;
                picture.StreamSource = from;
                picture.EndInit();
                picture.Freeze();
                return (picture, turn);
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is IOException || ex is FormatException || ex is ArgumentException || ex is InvalidOperationException || ex is OverflowException || ex is OutOfMemoryException || ex is System.Runtime.InteropServices.COMException) { return null; }
        }

        /// <summary>A phone held upright writes its picture lying down, with a note which way is up.</summary>
        static int TurnOf(BitmapFrame frame)
        {
            try
            {
                return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") switch { (ushort)3 => 2, (ushort)6 => 1, (ushort)8 => 3, _ => 0 };
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is IOException || ex is FormatException || ex is ArgumentException || ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException) { return 0; }
        }

        protected override Size MeasureOverride(Size room) =>
            new Size(double.IsInfinity(room.Width) ? Least : room.Width, double.IsInfinity(room.Height) ? Least : room.Height);

        protected override void OnRender(DrawingContext dc)
        {
            if (_turn != 0)
            {
                DrawTurned(dc);
                return;
            }
            double wide = _picture.PixelWidth, high = _picture.PixelHeight, scale = Math.Min(RenderSize.Width / wide, RenderSize.Height / high);
            var box = new Rect(Math.Round((RenderSize.Width - wide * scale) / 2), 0, Math.Round(wide * scale), Math.Round(high * scale));
            dc.DrawImage(_picture, box);
            if (_top >= 1) return;
            double at = Math.Round(box.Height * _top);
            dc.DrawRectangle(Gone, null, new Rect(box.X, at, box.Width, box.Height - at));
            dc.DrawRectangle(Theme.Live("Warning"), null, new Rect(box.X, at - 1, box.Width, 2));
            if (_bold == null || box.Height - at < 30) return;
            FormattedText Says(string words, int lines)
            {
                var made = new FormattedText(words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    System.Windows.Documents.TextElement.GetFontSize(this), OnGone, null, Reading.Letters, VisualTreeHelper.GetDpi(this).PixelsPerDip)
                { MaxTextWidth = Math.Max(40, box.Width - 24), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis };
                made.SetFontWeight(FontWeights.SemiBold, 0, _bold.Length);
                return made;
            }
            // on one line, or the second sentence on a line of its own, or without it: never cut off
            var text = Says(_bold + "  " + _rest, 9);
            if (text.Height > 1.5 * Says(_bold, 1).Height) text = Says(_bold + "\n" + _rest, 9);
            if (text.Height > box.Height - at - 6) text = Says(_bold, 1);
            dc.DrawText(text, new Point(box.X + 12, Math.Round(at + (box.Height - at - text.Height) / 2)));
        }

        /// <summary>The same turned the way it was taken: what is gone then lies at its side, or at its top.</summary>
        void DrawTurned(DrawingContext dc)
        {
            bool upright = _turn != 2;
            double wide = upright ? _picture.PixelHeight : _picture.PixelWidth, high = upright ? _picture.PixelWidth : _picture.PixelHeight;
            double scale = Math.Min(RenderSize.Width / wide, RenderSize.Height / high);
            wide = Math.Round(wide * scale);
            high = Math.Round(high * scale);
            var middle = new Point(Math.Round((RenderSize.Width - wide) / 2) + wide / 2, high / 2);
            var box = upright ? new Rect(middle.X - high / 2, middle.Y - wide / 2, high, wide) : new Rect(middle.X - wide / 2, 0, wide, high);
            dc.PushTransform(new RotateTransform(_turn * 90, middle.X, middle.Y));
            dc.DrawImage(_picture, box);
            if (_top < 1)
            {
                double at = Math.Round(box.Height * _top);
                dc.DrawRectangle(Gone, null, new Rect(box.X, box.Y + at, box.Width, box.Height - at));
                dc.DrawRectangle(Theme.Live("Warning"), null, new Rect(box.X, box.Y + at - 1, box.Width, 2));
            }
            dc.Pop();
        }
    }

    /// <summary>A file that came back: what it looks like, its name, and how much of it is there. Its place is there before the look is.</summary>
    sealed class CameBackTile : DockPanel
    {
        readonly Border _place = new Border { Background = V.Res("Elevated") };
        readonly TextBlock _name = V.Text(""), _share = V.Text("", weight: FontWeights.SemiBold);
        readonly StateSign _sign = new StateSign { Margin = V.Space(left: 12, right: 7), Visibility = Visibility.Collapsed };

        internal CameBackTile(double height, string meanwhile = null)
        {
            _name.FlowDirection = FlowDirection.LeftToRight;
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            var end = new StackPanel { Orientation = Orientation.Horizontal, Children = { _sign, _share } };
            SetDock(end, Dock.Right);
            var line = new DockPanel { Margin = V.Space(top: 7), Children = { end, _name } };
            SetDock(line, Dock.Bottom);
            Children.Add(line);
            _place.Height = height;
            if (meanwhile != null) _place.Child = new TextBlock { Text = meanwhile, Foreground = V.Res("Text2"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Children.Add(_place);
        }

        internal bool Filled { get; private set; }

        internal void Says(string name, SignMark mark, string ink, string share)
        {
            _name.Text = name;
            _name.ToolTip = name;
            _sign.Mark = mark;
            _sign.SetResourceReference(StateSign.InkProperty, ink);
            _sign.Visibility = Visibility.Visible;
            _share.Text = share;
        }

        /// <summary>Null: Windows cannot show it, and its place goes.</summary>
        internal void Shows(FrameworkElement look)
        {
            if (look == null)
            {
                _place.Visibility = Visibility.Collapsed;
                return;
            }
            Filled = true;
            _place.Background = null;
            _place.Child = look;
            Visuals.Arrives(look);
        }
    }

    /// <summary>The entries of an archive, each as large as its file, by the archive's own folders; what is missing is an empty frame.
    /// Of a document it is the parts, each with its name in it where there is room.</summary>
    sealed class ArchiveMap : FrameworkElement
    {
        const double Head = 21, Between = 6, Least = 170;

        sealed class Part
        {
            internal string Name;
            internal int[] Entries;
            internal double Bytes;
        }

        internal (string Name, long Bytes, bool Missing)[] Entries => _entries;
        readonly (string Name, long Bytes, bool Missing)[] _entries;
        readonly bool _document;
        readonly PartTip _tip;

        readonly List<Part> _parts;
        readonly bool _heads;
        readonly List<(Rect At, int Entry)> _cells = new List<(Rect, int)>();

        /// <param name="wordsIn">The first words in an entry, for its tip.</param>
        internal ArchiveMap((string Name, long Bytes, bool Missing)[] entries, bool document = false, Func<int, string> wordsIn = null)
        {
            FlowDirection = FlowDirection.LeftToRight;
            (_entries, _document) = (entries, document);
            double Weight(int i) => Math.Max(1, entries[i].Bytes);
            _parts = Enumerable.Range(0, entries.Length).GroupBy(i => entries[i].Name.IndexOf('/') is int slash && slash > 0 ? entries[i].Name.Substring(0, slash) : "").Select(group => new Part
            {
                Name = group.Key.Length == 0 ? Words.Get("(top level)") : group.Key,
                Entries = group.OrderByDescending(Weight).ToArray(), Bytes = group.Sum(Weight),
            }).OrderByDescending(part => part.Bytes).ToList();
            _tip = new PartTip(this, i =>
            {
                var (name, bytes, missing) = entries[i];
                string words = missing ? null : wordsIn?.Invoke(i);
                return (document ? name.Substring(name.LastIndexOf('/') + 1) : name.Replace('/', '\\')) + "\n" + Format.Bytes(bytes) + (missing ? ", " + Words.Get("missing") : "") + (words == null ? "" : "\n\n" + words);
            });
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
            // (the pictures of a document take most of it: its slides and sheets are to be seen beside them)
            Divide(_parts.Select(part => _document ? Math.Sqrt(part.Bytes) : part.Bytes), new Rect(0, 0, RenderSize.Width + Between, RenderSize.Height + Between), boxes);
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
                Divide(entries.Select(i => (double)Math.Max(1, _entries[i].Bytes)), box, cells);
                for (int i = 0; i < cells.Length; i++)
                {
                    var cell = cells[i];
                    if (cell.Width < 0.5 || cell.Height < 0.5) continue;
                    double gap = Math.Min(cell.Width, cell.Height) > 4 ? 1 : 0;
                    var inner = new Rect(cell.X, cell.Y, Math.Max(0.5, cell.Width - gap), Math.Max(0.5, cell.Height - gap));
                    _cells.Add((cell, entries[i]));
                    var (name, _, missing) = _entries[entries[i]];
                    if (missing) continue;
                    var ink = Shade(KindOf(name), i / (double)cells.Length);
                    dc.DrawRectangle(ink, null, inner);
                    Name(name, inner, Letters(((SolidColorBrush)ink).Color));
                }
                // over the others, so that none of them hides a frame
                for (int i = 0; i < cells.Length; i++)
                    if (_entries[entries[i]] is (string name, _, true) && cells[i].Width >= 0.5 && cells[i].Height >= 0.5)
                    {
                        dc.DrawRectangle(line, frame, new Rect(cells[i].X + 0.75, cells[i].Y + 0.75, Math.Max(3, cells[i].Width - 2.5), Math.Max(3, cells[i].Height - 2.5)));
                        Name(name, cells[i], Theme.Live("Text"));
                    }
            }

            void Name(string name, Rect cell, Brush ink)
            {
                // (a sheet or a slide is known by its number, a picture in it not by a name like image3)
                if (!_document || name.IndexOf('.') >= 0 || cell.Height < 24 || cell.Width < 30) return;
                name = name.Substring(name.LastIndexOf('/') + 1);
                var text = Heading(name, 0, cell.Width, dpi);
                if (text.WidthIncludingTrailingWhitespace > cell.Width - 14) return;
                text.SetForegroundBrush(ink);
                dc.DrawText(text, new Point(cell.X + 7, cell.Y + 4));
            }
        }

        static Brush Letters(Color on) => Theme.LettersOn(0xFF000000 | (uint)on.R << 16 | (uint)on.G << 8 | on.B);

        internal FileCategory KindOf(string name) => !_document || name.IndexOf('.') >= 0 ? FileTypes.OfName(name) : FileCategory.Documents;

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
            int cell = _cells.FindIndex(c => c.At.Contains(at));
            _tip.PointAt(cell < 0 ? -1 : _cells[cell].Entry);
        }
    }
}
