using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>How wide a text will be, added up from the widths of its letters.  A list finds with it what of a long path or
    /// name fits its column: laying out every try took longer than all the rest of a row.</summary>
    internal sealed class LetterWidths
    {
        static readonly Dictionary<(FontFamily, double, FontWeight, TextFormattingMode, double), LetterWidths> Known =
            new Dictionary<(FontFamily, double, FontWeight, TextFormattingMode, double), LetterWidths>();

        readonly Dictionary<char, double> _widths = new Dictionary<char, double>();
        readonly Typeface _face;
        readonly double _size, _dip;
        readonly TextFormattingMode _mode;
        readonly GlyphTypeface _font;   // says it at once, where letters keep the width the font gives them

        LetterWidths(Typeface face, double size, TextFormattingMode mode, double dip)
        {
            (_face, _size, _mode, _dip) = (face, size, mode, dip);
            if (mode == TextFormattingMode.Ideal) face.TryGetGlyphTypeface(out _font);
        }

        /// <summary>For the letters as this text has them, or in another weight.</summary>
        internal static LetterWidths Of(TextBlock text, FontWeight? weight = null)
        {
            var key = (text.FontFamily, text.FontSize, weight ?? text.FontWeight, TextOptions.GetTextFormattingMode(text), VisualTreeHelper.GetDpi(text).PixelsPerDip);
            if (!Known.TryGetValue(key, out var widths))
                Known.Add(key, widths = new LetterWidths(new Typeface(key.FontFamily, FontStyles.Normal, key.Item3, FontStretches.Normal), key.FontSize, key.Item4, key.PixelsPerDip));
            return widths;
        }

        /// <summary>For a text drawn by a control (<see cref="Reading.Drawn"/>).</summary>
        internal static LetterWidths Of(Typeface face, double size, double dip)
        {
            var key = (face.FontFamily, size, face.Weight, Reading.Letters, dip);
            if (!Known.TryGetValue(key, out var widths)) Known.Add(key, widths = new LetterWidths(face, size, Reading.Letters, dip));
            return widths;
        }

        /// <summary>Exact where each letter stands for itself; where letters join or move closer together, a little more than it will be.</summary>
        internal double this[string text]
        {
            get
            {
                double width = 0;
                foreach (char letter in text) width += this[letter];
                return width;
            }
        }

        internal double this[char letter]
        {
            get
            {
                if (!_widths.TryGetValue(letter, out double width))
                    _widths.Add(letter, width = char.IsSurrogate(letter) ? _size * 0.65
                        : _font != null && _font.CharacterToGlyphMap.TryGetValue(letter, out ushort glyph) ? _font.AdvanceWidths[glyph] * _size : new FormattedText(letter.ToString(), CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, _face, _size, Brushes.Black, null, _mode, _dip).WidthIncludingTrailingWhitespace);
                return width;
            }
        }
    }
}
