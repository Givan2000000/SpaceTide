using System;
using System.Linq;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// The colors of files and charts: one set, chosen so that none is taken for another, also by eyes that do not tell
    /// red from green or blue from yellow.  Every theme turns it a little towards its own color and makes it as vivid as
    /// the theme is; the fixtures measure how far apart the colors stay.  (Worked out in OKLCH: lightness, chroma, hue.)
    /// </summary>
    internal static class Hues
    {
        // in the order of a chart palette's twelve places (ChartAppearance.FileSlots: which kind of file has which)
        static readonly uint[] Set = {
            0xFF2D72C1, 0xFFDB6C44, 0xFF9CE2FE, 0xFFA890F8, 0xFFFC97BE, 0xFFC0C746,
            0xFF1F8E97, 0xFFC24A78, 0xFF49B987, 0xFF7E8690, 0xFFFFD6AA, 0xFF4A5562 };
        // the folders of the first level: the same colors, each beside one that is far from it
        static readonly int[] Order = { 0, 1, 2, -1, 3, 10, 6, 5, 7, 4, -2, 8 };
        static readonly uint[] More = { 0xFFAF8230, 0xFF6A63C8 };
        // from red for today through foam to the deep for what is years old
        static readonly uint[] Age = { 0xFFE5484F, 0xFFEE8B50, 0xFFFFD78D, 0xFF8FC7A7, 0xFF6DA1D0, 0xFF2878B3, 0xFF633CA2 };

        // The color-blind mode: as far apart as twelve colors get for every kind of eye, twice and more what the others reach, as
        // they are in every theme (on a light page without the palest); the folders in the order that sets the most different
        // beside each other; ages from orange to blue.
        internal static readonly uint[] Safe = {
            0xFF4433DC, 0xFFD73B04, 0xFFE6DA05, 0xFF85419C, 0xFFFF8B0F, 0xFF4CC278,
            0xFF2CD7FF, 0xFFFEA3C0, 0xFF05845B, 0xFF909198, 0xFFEBF4E3, 0xFF4F4F54 };
        static readonly uint[] SafeLight = {
            0xFF1E06A5, 0xFFAF4D05, 0xFFEDBE02, 0xFF9228CB, 0xFFFF6C05, 0xFF7CAB77,
            0xFF15BAFF, 0xFFF67CC9, 0xFF028163, 0xFF574F67, 0xFFCBCDC9, 0xFF332E16 };
        static readonly int[] SafeOrder = { 7, 1, 0, 9, 10, 5, 11, 4, 6, 8, 2, 3 };
        static readonly uint[] SafeAge = { 0xFFC24A00, 0xFFF08A24, 0xFFFFCB7A, 0xFFF3EBD3, 0xFF94C2E8, 0xFF3F83C9, 0xFF2B3F99 };
        static readonly uint[] SafeAgeLight = { 0xFF9E3500, 0xFFDB6A08, 0xFFF0AE38, 0xFFD0D3D3, 0xFF82B0E2, 0xFF3A78C2, 0xFF2A3690 };

        // Large boxes with white words on them: deep and full, each beside one that is far from it.  No yellow and no orange: those turn
        // to olive and brown before white can be read on them.
        static readonly uint[] Rich = { 0xFF1666B9, 0xFFB32A68, 0xFF098283, 0xFF6740C0, 0xFF028758, 0xFF90349E, 0xFF027BB1, 0xFF3A49B5 };
        // Labels are called by their colors: red, orange, yellow, green, blue, purple, gray in every theme.
        internal static readonly uint[] Labels = { 0xFFE5484F, 0xFFF08A24, 0xFFF4D03F, 0xFF3FB36F, 0xFF3D8BEB, 0xFFA06BE0, 0xFF9098A1 };
        internal static uint[] Boxes(Theme.Palette look) => look.Safe ? look.Branches : Rich;

        internal static uint[] Kinds(Theme.Palette look) => look.Safe ? look.Light ? SafeLight : Safe : Fit(Set, look);
        internal static uint[] Ages(Theme.Palette look) => look.Safe ? look.Light ? SafeAgeLight : SafeAge : Fit(Age, look);
        internal static uint[] Branches(Theme.Palette look) => look.Safe ? Array.ConvertAll(SafeOrder, i => Kinds(look)[i]) :
            Fit(Array.ConvertAll(Order, i => i < 0 ? More[~i] : Set[i]), look);

        /// <summary>The colors turned towards the theme's own by half of what lies between them, but no more than 8 degrees.  A gray
        /// takes the theme's tint; on a light page what is pale gets deeper.</summary>
        static uint[] Fit(uint[] colors, Theme.Palette look)
        {
            double own = Split(look.Key != 0 ? look.Key : look.Accent).Hue;
            return Array.ConvertAll(colors, color =>
            {
                var (l, c, h) = Split(color);
                double way = Way(h, own);
                h += c < 0.03 ? way : Math.Sign(way) * Math.Min(Math.Abs(way) / 2, 8);
                return Join(look.Light ? l - 0.22 * Math.Max(0, l - 0.45) : l, c * look.Vivid, h);
            });
        }

        /// <summary>The colour for what is large: violet or blue, whichever is further from the colour of a chosen row, so that a
        /// long bar is not taken for one.</summary>
        internal static uint Large(Theme.Palette look)
        {
            double chosen = Split(look.Selection).Hue;
            return new[] { look.Of(FileCategory.Archives), look.Of(FileCategory.Apps) }.OrderByDescending(color => Math.Abs(Way(chosen, Split(color).Hue))).First();
        }

        /// <summary>What a color becomes in deep water: a folder's smallest files.</summary>
        internal static uint Deep(uint color)
        {
            var (l, c, h) = Split(color);
            double way = Way(h, 265);
            return Join(0.27 + l * 0.14, c * 0.8, h + Math.Sign(way) * Math.Min(Math.Abs(way) / 2, 20));
        }

        /// <summary>The shorter way round from one hue to another, in degrees.</summary>
        static double Way(double from, double to) => (to - from + 540) % 360 - 180;

        static (double Light, double Chroma, double Hue) Split(uint color)
        {
            var (r, g, b) = (Linear(color, 16), Linear(color, 8), Linear(color, 0));
            var (light, x, y) = Lab(r, g, b);
            return (light, Math.Sqrt(x * x + y * y), Math.Atan2(y, x) * 180 / Math.PI);
        }

        /// <summary>What reaches eyes that do not tell red from green (two ways) or blue from yellow (Machado and others, 2009; three rows of three each).</summary>
        internal static readonly double[][] Eyes = {
            new[] { 0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998 },
            new[] { 0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881 },
            new[] { 1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900 } };

        /// <summary>How different two colors look (OKLab, times 100: 2 is just seen side by side), to most eyes or to some.</summary>
        internal static double Apart(uint a, uint b, double[] eyes = null)
        {
            (double, double, double) Seen(uint c)
            {
                double red = Linear(c, 16), green = Linear(c, 8), blue = Linear(c, 0);
                double Part(int row) => Math.Max(0, Math.Min(1, eyes[row] * red + eyes[row + 1] * green + eyes[row + 2] * blue));
                return eyes == null ? Lab(red, green, blue) : Lab(Part(0), Part(3), Part(6));
            }
            var (l, x, y) = Seen(a);
            var (l2, x2, y2) = Seen(b);
            return 100 * Math.Sqrt((l - l2) * (l - l2) + (x - x2) * (x - x2) + (y - y2) * (y - y2));
        }

        /// <summary>Whether a surface is plainly of another color than the one it lies on, to every eye.</summary>
        internal static bool Plain(uint surface, uint under) => Apart(surface, under) >= 12 && Eyes.All(eyes => Apart(surface, under, eyes) >= 10);

        /// <summary>The strength of one of a color's three lights, 0 to 1.</summary>
        internal static double Linear(uint color, int shift)
        {
            double v = ((color >> shift) & 255) / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        /// <summary>Lightness, green to red and blue to yellow (OKLab): equal steps look equally large.</summary>
        internal static (double, double, double) Lab(double r, double g, double b)
        {
            double l = Math.Pow(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b, 1 / 3.0),
                   m = Math.Pow(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b, 1 / 3.0),
                   s = Math.Pow(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b, 1 / 3.0);
            return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        }

        static uint Join(double light, double chroma, double hue)
        {
            double x = Math.Cos(hue * Math.PI / 180), y = Math.Sin(hue * Math.PI / 180);
            for (; ; chroma -= 0.002)   // (as vivid as a screen can show it)
            {
                double l = Math.Pow(light + chroma * (0.3963377774 * x + 0.2158037573 * y), 3),
                       m = Math.Pow(light - chroma * (0.1055613458 * x + 0.0638541728 * y), 3),
                       s = Math.Pow(light - chroma * (0.0894841775 * x + 1.2914855480 * y), 3);
                double[] parts = { 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
                    -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s };
                if (chroma > 0 && parts.Any(v => v < -0.0001 || v > 1.0001)) continue;
                uint color = 0xFF;
                foreach (double part in parts)
                {
                    double v = Math.Max(0, Math.Min(1, part));
                    color = color << 8 | (uint)Math.Round(255 * (v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055));
                }
                return color;
            }
        }
    }
}
