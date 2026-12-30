using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>
    /// The direction the display language is read in.  In Arabic, Persian and Urdu a page is laid out from right to left, and so
    /// are its dialogs and menus.  Each text on it runs the way it is written: names, paths and sizes from left to right,
    /// also in the middle of a sentence (<see cref="TextRuns"/>).  Icons stay as they are but for those that point along the
    /// line, and a chart keeps its direction.  In every other language nothing here is used.
    /// </summary>
    public static class Reading
    {
        /// <summary>Pages are laid out from right to left.</summary>
        internal static bool FromRight => Region.TextsFromRight;

        /// <summary>Between a thing and what becomes of it, in a line put together from runs: the arrow points along the line.</summary>
        internal static string To => FromRight ? " \u2190 " : " \u2192 ";

        public static FlowDirection Flow => FromRight ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        static readonly string[] Pointing =
        {
            "IcArrowLeft", "IcArrowRight", "IcChevronRight", "IcHideSidebar", "IcShowSidebar", "IcUndo", "IcOpenExternal", "IcLabel"
        };

        static Style _texts, _shapes;

        /// <summary>What every style for a text is based on: nothing where pages run from left to right.</summary>
        public static Style Texts
        {
            get
            {
                if (!FromRight || _texts != null) return FromRight ? _texts : null;
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextProperty, new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self, Mode = BindingMode.OneWay }));
                return _texts = style;
            }
        }

        /// <summary>The same for icons: they are not turned over with the page.</summary>
        public static Style Shapes
        {
            get
            {
                if (!FromRight || _shapes != null) return FromRight ? _shapes : null;
                var style = new Style(typeof(Path));
                style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight));
                return _shapes = style;
            }
        }

        /// <summary>Before the first window, once the language is known.</summary>
        internal static void Apply(ResourceDictionary resources)
        {
            if (!FromRight) return;
            resources[typeof(Path)] = Shapes;
            foreach (string key in Pointing) resources[key] = Mirrored((Geometry)resources[key]);
            EventManager.RegisterClassHandler(typeof(TextBox), TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, e) =>
            {
                var box = (TextBox)sender;
                if (FromRight && !(box.AcceptsReturn && box.FlowDirection == FlowDirection.LeftToRight))   // (many lines that run from the left begin there)
                    Turn(box, TextBox.TextAlignmentProperty, TextRuns.TypedFromLeft(box.Text));
            }));
        }

        /// <summary>The icon points along the line of reading, and the other way on a page from right to left.</summary>
        internal static bool Points(string icon) => FromRight && Array.IndexOf(Pointing, icon) >= 0;

        /// <summary>A shape as a mirror shows it, in the same place.</summary>
        internal static Geometry Mirrored(Geometry shape)
        {
            var box = shape.Bounds;
            var mirrored = new GeometryGroup
            {
                FillRule = shape is PathGeometry path ? path.FillRule : shape is StreamGeometry stream ? stream.FillRule : FillRule.EvenOdd,
                Transform = new ScaleTransform(-1, 1, box.X + box.Width / 2, 0)
            };
            mirrored.Children.Add(shape);
            mirrored.Freeze();
            return mirrored;
        }

        // ------------------------------------------------------------------ texts on a page

        /// <summary>The text of a block as it was set, to turn it the way it is written.</summary>
        static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Reading),
            new PropertyMetadata(null, (block, e) => Show((TextBlock)block, (string)e.NewValue)));

        static readonly DependencyProperty TurnedProperty = DependencyProperty.RegisterAttached("Turned", typeof(bool), typeof(Reading),
            new PropertyMetadata(false));

        [ThreadStatic] static TextBlock _filled;

        // The switch WPF has for itself while it fills in the text of a block.  Without it, it takes a change of the block's
        // pieces for a new text, and lets go of the binding the text came from.
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly MethodInfo Switch = typeof(TextBlock).GetMethod("SetFlags", Own), Look = typeof(TextBlock).GetMethod("CheckFlags", Own);
        static readonly object Filling = Switch == null || Look == null ? null : Enum.Parse(Switch.GetParameters()[1].ParameterType, "TextContentChanging");

        static void Show(TextBlock block, string text)
        {
            if (text == null || _filled == block) return;
            bool? left = TextRuns.FromLeft(text);
            Turn(block, TextBlock.TextAlignmentProperty, left);
            if (block.FlowDirection == FlowDirection.LeftToRight ? TextRuns.Steps(text) != text
                : left == false && (TextRuns.Pieces(text) != null || text.LastIndexOf('\u2192') > 0)) Fill(block, text);
        }

        /// <summary>
        /// Writes a sentence from right to left with its names and figures in pieces of their own, or a path with its folders in
        /// their order.  The block's Text stays as it
        /// was set, but for a mark at its end that is not seen: the same text set once more is then a change as well, and
        /// comes back here.
        /// </summary>
        static void Fill(TextBlock block, string text)
        {
            // (a block put together from runs already has them as they should be)
            if (Filling == null || (bool)Look.Invoke(block, new[] { Filling })) return;
            _filled = block;
            try
            {
                block.SetCurrentValue(TextBlock.TextProperty, text + "\u200E");
                Switch.Invoke(block, new[] { true, Filling });
                block.Inlines.Clear();
                if (block.FlowDirection == FlowDirection.LeftToRight) block.Inlines.Add(new Run(TextRuns.Steps(text)));
                else block.Inlines.AddRange(Runs(text));
            }
            finally
            {
                Switch.Invoke(block, new[] { false, Filling });
                _filled = null;
            }
        }

        /// <summary>A text as runs, for a block that puts several together: one run where pages run from left to right.</summary>
        internal static IEnumerable<Run> Runs(string text)
        {
            bool? left = FromRight ? TextRuns.FromLeft(text) : null;
            if (left == true)
            {
                yield return new Run(TextRuns.Steps(text)) { FlowDirection = FlowDirection.LeftToRight };
                yield break;
            }
            var pieces = left == false ? TextRuns.Pieces(text) : null;
            int at = 0;
            if (pieces != null)
                foreach (var piece in pieces)
                {
                    yield return new Run(Between(text, at, piece.At) + "\u200F");
                    yield return new Run(TextRuns.Steps(text.Substring(piece.At, piece.Length))) { FlowDirection = FlowDirection.LeftToRight };
                    at = piece.At + piece.Length;
                }
            yield return new Run(Between(text, at, text.Length));
        }

        // The words between two pieces, from right to left up to the pieces themselves: without the marks a bracket or comma
        // between two names would go with the names.  An arrow from one thing to the next points along the line.
        static string Between(string text, int from, int to)
        {
            string words = text.Substring(from, to - from);
            if (!FromRight) return words;
            return from > 0 ? "\u200F" + words.Replace('\u2192', '\u2190') : TextRuns.Arrows(words);
        }

        /// <summary>Puts a text into a part of a block, such as what follows a page's title.</summary>
        internal static void Set(Span part, string text)
        {
            part.Inlines.Clear();
            part.Inlines.AddRange(Runs(text));
        }

        /// <summary>The same with some of its letters on a colour of their own (<paramref name="marks"/>, in their order).</summary>
        internal static IEnumerable<Run> Runs(string text, List<(int Start, int Length)> marks, Brush colour)
        {
            var pieces = !FromRight ? null : TextRuns.FromLeft(text) == true ? new List<(int At, int Length)> { (0, text.Length) } : TextRuns.Pieces(text);
            int at = 0, piece = 0;
            foreach (var (start, length) in marks)
            {
                foreach (var run in Stretch(start)) yield return run;
                foreach (var run in Stretch(start + length))
                {
                    run.Background = colour;
                    yield return run;
                }
            }
            foreach (var run in Stretch(text.Length)) yield return run;

            // from here up to there, divided where one of its pieces begins or ends
            IEnumerable<Run> Stretch(int to)
            {
                while (at < to)
                {
                    while (piece < pieces?.Count && pieces[piece].At + pieces[piece].Length <= at) piece++;
                    bool more = piece < pieces?.Count, inside = more && pieces[piece].At <= at;
                    int end = Math.Min(to, !more ? to : inside ? pieces[piece].At + pieces[piece].Length : pieces[piece].At);
                    var run = new Run(text.Substring(at, end - at));
                    if (pieces != null) run.FlowDirection = inside ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
                    yield return run;
                    at = end;
                }
            }
        }

        /// <summary>
        /// Lets a text on a page from right to left run from left to right, from right to left, or (null) as the page does.  It
        /// stays at the side of its cell it was at: left and right change places in a text that runs from left to right.
        /// </summary>
        static void Turn(FrameworkElement text, DependencyProperty alignment, bool? left)
        {
            bool turned = (bool)text.GetValue(TurnedProperty);
            // (a text that always runs from left to right, such as a path in a list, says so where it is made)
            if (!turned && text.FlowDirection == FlowDirection.LeftToRight &&
                DependencyPropertyHelper.GetValueSource(text, FrameworkElement.FlowDirectionProperty).BaseValueSource > BaseValueSource.Inherited) left = true;
            if (left == null) text.ClearValue(FrameworkElement.FlowDirectionProperty);
            else text.FlowDirection = left == true ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
            if (left == true == turned) return;
            text.SetValue(TurnedProperty, left == true);
            var side = (TextAlignment)text.GetValue(alignment);
            if (side == TextAlignment.Left || side == TextAlignment.Right)
            {
                side = side == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
                if (text is TextBox) text.SetValue(alignment, side);   // (a box takes no notice of a current value)
                else text.SetCurrentValue(alignment, side);
            }
            if (text is TextBlock block && block.Padding is Thickness room && room.Left != room.Right)
                block.SetCurrentValue(TextBlock.PaddingProperty, new Thickness(room.Right, room.Top, room.Left, room.Bottom));
        }

        // ------------------------------------------------------------------ left and right

        /// <summary>An arrow key as the page means it: left and right change places on a page from right to left.</summary>
        internal static Key Along(Key key) =>
            !FromRight ? key : key == Key.Left ? Key.Right : key == Key.Right ? Key.Left : key;

        /// <summary>The side of the screen that a side of the page is on, and the side of the page at one of the screen.</summary>
        internal static ChartPosition Side(ChartPosition side) =>
            !FromRight ? side : side == ChartPosition.Left ? ChartPosition.Right : side == ChartPosition.Right ? ChartPosition.Left : side;

        internal const string UsualFont = "Segoe UI";

        /// <summary>The fonts to choose from in Settings, which every Windows has and which are easy to read when small; empty: the usual one.</summary>
        internal static readonly string[] Fonts = { "", "Arial", "Calibri", "Tahoma", "Verdana" };

        /// <summary>The font of the window (also the resource "UiFont"), and its two weights for what a control draws itself.</summary>
        internal static FontFamily Font { get; private set; } = new FontFamily(UsualFont);
        internal static Typeface Plain { get; private set; } = Face(FontWeights.Normal);
        internal static Typeface Strong { get; private set; } = Face(FontWeights.SemiBold);
        static Typeface Face(FontWeight weight) => new Typeface(Font, FontStyles.Normal, weight, FontStretches.Normal);

        /// <summary>Another font from now on, the usual one for the letters it does not have; empty: the usual one.</summary>
        internal static void SetFont(string name)
        {
            string source = string.IsNullOrEmpty(name) ? UsualFont : name + ", " + UsualFont;
            if (source == Font.Source) return;
            Font = new FontFamily(source);
            Plain = Face(FontWeights.Normal);
            Strong = Face(FontWeights.SemiBold);
            Application.Current.Resources["UiFont"] = Font;
        }

        /// <summary>How letters are set (also the resource "Letters").  At 100 % each one starts on a whole pixel, which is
        /// the sharpest there.  At any other size that rounding pushes some together and others apart, so it is left out there
        /// unless someone wants it (<see cref="Settings.LetterEdges"/>).</summary>
        internal static TextFormattingMode Letters { get; private set; } = TextFormattingMode.Display;

        internal static void SetLetters(FrameworkElement window, double scale)
        {
            var edges = Settings.Current.LetterEdges;
            Application.Current.Resources["Edges"] = edges == LetterEdges.Sharp ? TextRenderingMode.ClearType : edges == LetterEdges.Smooth ? TextRenderingMode.Grayscale : TextRenderingMode.Auto;
            var letters = edges == LetterEdges.Sharp || edges == LetterEdges.Automatic && Math.Abs(scale - 1) < 0.001 ? TextFormattingMode.Display : TextFormattingMode.Ideal;
            if (letters == Letters) return;
            Letters = letters;
            Application.Current.Resources["Letters"] = letters;
            Level.Watch(window);
        }

        // ------------------------------------------------------------------ texts drawn by a control

        /// <summary>The way a name or a text runs that stands by itself.</summary>
        internal static FlowDirection Of(string text) =>
            FromRight && TextRuns.FromLeft(text) == false ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        /// <summary>A text to draw (<see cref="Write"/>): it runs the way it is written, its names and figures in one piece each.
        /// <paramref name="path"/>: folders behind each other, from left to right also without a drive before them.
        /// <paramref name="mode"/>: <see cref="Letters"/>, but for what is turned or drawn at another size.</summary>
        internal static FormattedText Drawn(string text, Typeface face, double size, Brush ink, double pixelsPerDip,
            TextFormattingMode? mode = null, bool path = false)
        {
            bool right = FromRight && !path && TextRuns.FromLeft(text) == false;
            return new FormattedText(right ? TextRuns.Marked(TextRuns.Arrows(text)) : FromRight ? TextRuns.Steps(text) : text, CultureInfo.CurrentUICulture,
                right ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, face, size, ink, null, mode ?? Letters, pixelsPerDip);
        }

        /// <summary>Draws a text with its upper left corner here, whichever way it runs: WPF puts one from right to left at the
        /// right end of its greatest width (none: at the left of the point).</summary>
        internal static void Write(this DrawingContext dc, FormattedText text, Point at)
        {
            if (Letters == TextFormattingMode.Display) at = new Point(Math.Round(at.X), Math.Round(at.Y));   // (sharp letters stand on whole pixels)
            if (text.FlowDirection == FlowDirection.RightToLeft && text.TextAlignment != TextAlignment.Center)
            {
                double beside = text.Width - text.MaxTextWidth;
                at.X += text.TextAlignment == TextAlignment.Right ? -beside : beside;
            }
            dc.DrawText(text, at);
        }
    }
}
