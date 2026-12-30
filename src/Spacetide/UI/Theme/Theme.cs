using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Spacetide.Core;

namespace Spacetide.UI
{
    public enum ThemeMode { System, Dark, Light, Classic, ClassicDark }

    /// <summary>What a button looks like in a look.  Plain: words, a raised plate only for a page's own actions.
    /// Solid: a plate round everything that can be pressed.  Pill: the same with round ends.  Bevel: a light and a dark
    /// edge.  Frame: a thin line and no fill.</summary>
    public enum ButtonShape { Plain, Solid, Pill, Bevel, Frame }

    /// <summary>
    /// The looks of the app: several dark ones and several light ones, chosen separately in Settings (the dark one is
    /// used while the app is dark, the light one while it is light).  The first of each list is the default, and it
    /// is the one that is easiest to read: every text colour of "Graphite" and of "Mist" - the small grey captions
    /// too - stands at 7 to 1 or more against what it is written on (the fixtures measure it for every look).  The
    /// others are a matter of taste: "Deep tide" and "Sand and foam" are the looks the app began with.
    ///
    /// Every colour the app uses lives here, once per look.  <see cref="Apply"/> writes them into the application's
    /// resources (where the XAML styles pick them up through DynamicResource) and into the static brushes below
    /// (which the charts draw with, without a resource lookup per shape).  Code-built pages take a copy of a brush
    /// when they are built, so the main window builds its pages again after a switch.
    /// </summary>
    public static class Theme
    {
        public static bool IsLight { get; private set; }
        public static ThemeMode Mode { get; private set; } = ThemeMode.System;
        /// <summary>Raised after the colours changed (pages are built again by the main window).</summary>
        public static event Action Changed;

        // ---- for code that draws (charts, lists built in code)
        public static Brush Surface, Elevated, Track, Bucket, Line, Text, Text2, Muted, Accent, Warning, Folder, File, Meta;
        public static Brush TipBack, TipText, FlatHover;
        /// <summary>What the mouse is over in a chart: a see-through brightening, so the name on it stays readable.</summary>
        public static Brush HoverTint;
        public static Pen HoverPen, HoverStrong, SelectPen, SelectEdge, MapZoomPen;
        /// <summary>What a chart writes over its parts: names, their sizes, and both on what is chosen.</summary>
        public static Brush ChartText, ChartSoft, ChartFaint, ChartPick, ChartOnPick;
        /// <summary>The box round a folder in a map: each one inside another is a step lighter (in a light look darker).</summary>
        internal static uint MapBox(int level) => _mapBoxes[Math.Min(level, _mapBoxes.Length - 1)];
        static readonly uint[] _mapBoxes = new uint[3];
        public static uint SurfaceArgb, GroundArgb, TrackArgb, ElevatedArgb, BucketArgb, LineArgb, AccentArgb, TreeHeadArgb, TreeFrameArgb;
        public static Color AccentColor, SurfaceColor, WaterColor;

        /// <summary>Hues for the top-level folders in the charts (ordered so neighbours differ).</summary>
        public static uint[] Branches => Look.Branches;

        /// <summary>One look: its name as Settings shows it, a few words about it, and every colour.</summary>
        internal sealed class Palette
        {
            public string Name = "", About = "";
            public bool Light;
            public uint Bg, Panel, Card, CardHover, Elevated, Border, Line, Text, Text2, Muted;
            public uint Accent, AccentHover, Accent2, AccentSoft, Selection, PrimaryA, PrimaryB, PrimaryInk;
            // the main button of a page: a calm, deeper tone of the accent, and the letters on it (white, at 4.5 to 1
            // or more against the fill)
            public uint ButtonFill, ButtonInk;
            public uint Success, SuccessSoft, Warning, WarningSoft, Danger, DangerSoft, DangerText, DangerBorder;
            public uint HeroA, HeroB, HeroBorder, Track, Bucket, Scrim, ScrimStrong;
            /// <summary>What lies over a thing the pointer is on, and over one that is pressed (0: worked out from the look's colors).</summary>
            public uint OwnHover;
            (uint Over, uint Pressed) _hover;
            public uint Hover => (_hover.Over != 0 ? _hover : _hover = Pointed(this)).Over;
            public uint Press => Hover == 0 ? 0 : _hover.Pressed;
            public uint AppBadge, Folder, File, Meta;
            public uint TipBack, ChartHover, SegHost, SegOn;
            // what has to be found before it can be used, worked out for every look the same way (WithControls): the
            // thumb of a scroll bar, the outline of a box to type in, the edge of a segmented choice's chosen part, the
            // edge of a button in a light look
            public uint Thumb, ThumbHover, ThumbDrag, FieldLine, SegOnLine, ButtonLine, FloatLine;
            // the hard line where one section of the window ends and the next begins
            public uint SectionLine;
            // the treemap's folder headings and the frame around a folder, where they are not tinted by the folder's hue
            public uint TreeHead, TreeFrame;
            // Rename's preview: what goes from a name (struck through) and what comes
            public uint DiffGone, DiffGoneText, DiffAdd, DiffAddText;
            // the rows of commands (under the title, under a list), what is typed into, and a raised plate
            public uint Bar, Well, Raised;
            // the fine line round the window
            public uint Edge;
            // what is chosen (Selection is its ground): its letters, the quieter ones, the line round a chosen part of a
            // picture, the ground of everything else that belongs to it, and the size bar behind a chosen row
            public uint OnPick, OnPickSoft, PickLine, PickTint, PickBar, PickShare;
            // the colors of files and charts: turned towards Key (0: the accent) and this vivid (Hues)
            public uint Key;
            public double Vivid = 1;
            /// <summary>In the colors of the color-blind mode.</summary>
            public bool Safe;
            uint[] _kinds, _ages, _branches;
            internal uint[] Kinds => _kinds ??= Hues.Kinds(this);
            internal uint[] Ages => _ages ??= Hues.Ages(this);
            internal uint[] Branches => _branches ??= Hues.Branches(this);
            /// <summary>The color of a kind of file.</summary>
            internal uint Of(FileCategory kind) => kind == FileCategory.Folder ? 0xFF4A5462 : Kinds[ChartAppearance.Slot(kind)];
            // the shape of its buttons, and the largest corner anything in it has
            public ButtonShape Shape;
            /// <summary>Its buttons are drawn with an edge; those of the others are flat.</summary>
            internal bool Edged => Shape == ButtonShape.Frame || Shape == ButtonShape.Bevel;
            public double Corner = 5;

            internal Palette Copy()
            {
                var copy = (Palette)MemberwiseClone();
                copy._hover = default;
                copy._kinds = copy._ages = copy._branches = null;
                return copy;
            }
        }

        // The two looks the app began with, every colour picked by hand.  The other looks take from them what does
        // not depend on a look's own colours: the colours that say good, careful and danger (each a shade deeper
        // where a look's surfaces need it: WithControls), and Rename's red and green.
        static readonly Palette DeepTide = WithControls(Sea(new Palette
        {
            Name = "Deep tide", About = "Night-sea navy with ocean blue",
            Bg = 0xFF0A141F, Panel = 0xFF16293C, Card = 0xFF16293C, CardHover = 0xFF1D3348, Elevated = 0xFF1D3348,
            Border = 0xFF3B5269, Line = 0xFF34495E, Bar = 0xFF16293C, Well = 0xFF0A141F, OwnHover = 0x18E6EFF7, Text = 0xFFE6EFF7, Text2 = 0xFF9BB0C4, Muted = 0xFF7790A6,
            Accent = 0xFF6FB0E6, AccentHover = 0xFF9AC8EE, Accent2 = 0xFF8FC4F0, AccentSoft = 0x226FB0E6, Selection = 0xFF1D4A76,
            // (red and green are told apart by how bright they are too)
            Success = 0xFF8AD7B7, SuccessSoft = 0x228AD7B7, Warning = 0xFFF6B55A, WarningSoft = 0x22F6B55A,
            Danger = 0xFFF0666F, DangerSoft = 0x24F0666F, DangerText = 0xFFFB7E88, DangerBorder = 0x55F0666F,
            HeroA = 0xFF0E2A3A, HeroB = 0xFF101D3A, HeroBorder = 0xFF1F3B55,
            Track = 0xFF0A141F, Bucket = 0xFF2A3E55, Scrim = 0xB30A141F, ScrimStrong = 0xE60A141F,
            AppBadge = 0xFF9AC8EE,
            Folder = 0xFFF6C45A, File = 0xFF8EA3B8, Meta = 0xFF7790A6, TipBack = 0xF01D3348, ChartHover = 0xFFFFFFFF,
            SegHost = 0xFF0A141F, SegOn = 0xFF1D4A76, TreeHead = 0xFF22364D, TreeFrame = 0xFF14212F, Shape = ButtonShape.Solid, Corner = 7,
            // the light theme's red and green, turned for a dark card: deep fills, pale letters
            DiffGone = 0xFF552028, DiffGoneText = 0xFFF5C6CB, DiffAdd = 0xFF1C4A2A, DiffAddText = 0xFFC9F2CE,
        }));

        static readonly Palette SandAndFoam = WithControls(new Palette
        {
            Name = "Sand and foam", About = "Cool foam grays and a deep sea-teal", Light = true,
            Bg = 0xFFEDF2F5, Panel = 0xFFF7FAFB, Card = 0xFFFFFFFF, CardHover = 0xFFF3F7F9, Elevated = 0xFFE5EDF2,
            Border = 0xFFD3DEE6, Line = 0xFFE2E9EE, Text = 0xFF0C1E2C, Text2 = 0xFF475B6C, Muted = 0xFF5A6D7E,
            Accent = 0xFF0B7C91, AccentHover = 0xFF0A6F82, Accent2 = 0xFF1D6FB8, AccentSoft = 0x1A0B7C91,
            PrimaryA = 0xFF0E7490, PrimaryB = 0xFF1D5FA8, PrimaryInk = 0xFFFFFFFF, ButtonFill = 0xFF0B7C91, ButtonInk = 0xFFFFFFFF,
            Success = 0xFF046D5F, SuccessSoft = 0x1A046D5F, Warning = 0xFFA85C08, WarningSoft = 0x26E0A040,
            Danger = 0xFFC4301C, DangerSoft = 0x1AC4301C, DangerText = 0xFFB3271B, DangerBorder = 0x55C4301C,
            HeroA = 0xFFDDF1F2, HeroB = 0xFFE3EAF8, HeroBorder = 0xFFCFE0E6,
            Track = 0xFFE3EAEF, Bucket = 0xFFC9D6E0, Scrim = 0xB3EDF2F5, ScrimStrong = 0xE6EDF2F5,
            AppBadge = 0xFF0A6F82,
            Folder = 0xFFE0A63A, File = 0xFF6F8496, Meta = 0xFF5A6D7E, TipBack = 0xF00C1E2C, ChartHover = 0xFF0C1E2C,
            SegHost = 0xFFE6EDF2, SegOn = 0xFFFFFFFF, TreeHead = 0xFFDCE5EC, TreeFrame = 0xFFC3D0DA,
            // the red and green of Simplest File Renamer's comparison (github.com/whyboris/Simplest-File-Renamer)
            DiffGone = 0xFFE8CCCC, DiffGoneText = 0xFF370000, DiffAdd = 0xFFCCE8CC, DiffAddText = 0xFF003700,
        });

        internal static uint Mix(uint a, uint b, double t)
        {
            uint Part(int shift) => (uint)Math.Round(((a >> shift) & 255) + (((b >> shift) & 255) - (double)((a >> shift) & 255)) * t) << shift;
            return 0xFF000000u | Part(16) | Part(8) | Part(0);
        }

        static uint Alpha(uint colour, uint alpha) => (colour & 0x00FFFFFFu) | (alpha << 24);

        static double Luminance(uint c)
        {
            double Part(int shift)
            {
                double v = ((c >> shift) & 255) / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Part(16) + 0.7152 * Part(8) + 0.0722 * Part(0);
        }

        static double Ratio(double x, double y) => (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);

        /// <summary>Contrast from 1 (the same colour) to 21 (black on white).</summary>
        internal static double Contrast(uint a, uint b) => Ratio(Luminance(a), Luminance(b));

        /// <summary>The green of a painted area, such as the bar of a finished copy: as deep as the blue it had until then
        /// (PasteWindow.cpp has the same one).</summary>
        internal static uint SuccessFill(Palette p) => p.Light ? p.Success : 0xFF2A8367;

        /// <summary>True when a name on this chart colour takes the dark ink: white would stand at less than 3 to 1 on it.</summary>
        internal static bool DarkInkOn(uint colour) => Contrast(colour, 0xFFFFFFFF) < 3;

        internal static bool DarkInkOn(Color colour) => DarkInkOn(Opaque(colour));

        internal static uint Opaque(Color colour) => 0xFF000000 | (uint)colour.R << 16 | (uint)colour.G << 8 | colour.B;

        /// <summary>The letters on this colour, the same in every chart and map: the one chosen for them wherever it can be read,
        /// black or white elsewhere.</summary>
        internal static Brush LettersOn(uint colour)
        {
            uint own = Settings.Current.OwnChartText;
            if (own == 0 || Contrast(own, colour) < 3) return DarkInkOn(colour) ? Brushes.Black : Brushes.White;
            if (own != _chartText.Item1) _chartText = (own, B(own));
            return _chartText.Item2;
        }
        static (uint, Brush) _chartText;

        // Chart colours are bright on dark surfaces. Keep small file silhouettes legible on light lists too.
        internal static uint ItemInk(Palette p, FileCategory category) => category == FileCategory.Other ? p.Text2 :
            OnCard(p, p.Of(category));
        internal static uint OnCard(uint color) => OnCard(Look, color);
        internal static uint OnPicked(uint color) => OnPicked(Look, color);
        static uint OnCard(Palette p, uint color) => Clear(color, p.Text, 3, p.Card, p.Panel, p.PickTint);

        /// <summary>The same icon in a chosen row.</summary>
        internal static uint PickedItemInk(Palette p, FileCategory category) => category == FileCategory.Other ? p.OnPickSoft :
            OnPicked(p, p.Of(category));
        static uint OnPicked(Palette p, uint color) => Clear(color, p.OnPick, 3, p.Selection, p.Selection, p.PickBar);

        /// <summary>The first colour on the way from one to another that stands at <paramref name="ratio"/> to 1 or
        /// more against every surface it is drawn on.</summary>
        static uint Clear(uint from, uint to, double ratio, uint first, uint second, uint third, uint? fourth = null)
        {
            double a = Luminance(first), b = Luminance(second), d = Luminance(third), e = fourth.HasValue ? Luminance(fourth.Value) : 0;
            for (int step = 0; step < 40; step++)
            {
                uint c = Mix(from, to, step / 40.0);
                double candidate = Luminance(c);
                if (Ratio(candidate, a) >= ratio && Ratio(candidate, b) >= ratio && Ratio(candidate, d) >= ratio &&
                    (!fourth.HasValue || Ratio(candidate, e) >= ratio)) return c;
            }
            return to;
        }

        /// <summary>
        /// What must be found before it can be used, the same way in every look: the thumb of a scroll bar and the
        /// outline of a box to type in are the look's own line colour taken towards its text until they stand at 3 to
        /// 1 against what is behind them - the guidelines' measure for the parts of a control (a card's line may be
        /// fainter: nothing is lost when it is not seen). The selected segment gets an accent outline at 3 to 1
        /// or more against its fill and the surrounding background.
        ///
        /// The words that say good, careful and danger stand on the page, the side panel and a card, and on their own
        /// soft tint over each (the title bar's Fast scan pill, a scan's badge, a drive's health): each is taken
        /// towards the text until it stands at 4.5 to 1 on all of them, so a look whose surfaces already allow that
        /// keeps the colour as it is.
        /// </summary>
        static Palette WithControls(Palette p)
        {
            // A section is told from the ground of the window, which is also that of maps and charts, by its shade alone.
            if (p.Light) p.Bg = Clear(p.Bg, p.Text, 1.1, p.Card, p.Card, p.Card);
            else if (p.Elevated != p.Bg && Luminance(p.Card) >= Luminance(p.Bg))
            {
                bool one = p.Panel == p.Card;
                p.Card = Clear(p.Card, p.Elevated, 1.2, p.Bg, p.Bg, p.Bg);
                if (one) p.Panel = p.Card;
                p.Elevated = Clear(p.Elevated, p.Text, 1.12, p.Card, p.Card, p.Card);
            }
            if (p.Bar == 0) p.Bar = p.Light ? Mix(p.Bg, p.Card, 0.5) : Mix(p.Panel, p.Elevated, 0.5);
            if (p.Well == 0) p.Well = p.Light ? p.Card : Mix(p.Bg, 0xFF000000, 0.2);
            if (p.Edge == 0) p.Edge = p.Light ? Mix(p.Border, p.Text, 0.08) : p.Border;   // (told from what lies behind it, and no brighter)
            if (p.Raised == 0) p.Raised = p.Light ? p.Card : Mix(p.Elevated, p.Text, 0.06);
            // What is chosen is a deep tone of the look's own colour, solid, with bright letters: found at a glance, and not
            // to be taken for something ticked (white) or at work (the accent).  Deep enough for its letters to stand at 9 to 1.
            if (p.Selection == 0)
            {
                uint hue = p.Light ? p.Accent : Mix(p.Accent, p.Accent2, 0.5);
                p.Selection = Clear(hue, 0xFF000000, 9.05, 0xFFFFFFFF, 0xFFFFFFFF, 0xFFFFFFFF);
            }
            if (p.OnPick == 0) p.OnPick = Contrast(p.Text, p.Selection) >= 9 && p.Light ? p.Text :
                Contrast(0xFFFFFFFF, p.Selection) >= 4.5 ? 0xFFFFFFFF : 0xFF0A1116;
            p.PickLine = Luminance(p.Selection) > 0.4 ? Mix(p.Selection, p.Accent, 0.6) : Mix(p.Selection, Mix(p.Accent, 0xFFFFFFFF, 0.5), p.Light ? 0.2 : 0.62);
            p.PickBar = Mix(p.Selection, Luminance(p.Selection) > 0.4 ? p.Accent : 0xFFB4D6F5, 0.16);
            p.PickShare = Mix(p.Selection, p.PickBar, 0.55);   // (a bar in the chosen row: still one row)
            p.OnPickSoft = Clear(Mix(p.OnPick, p.Selection, 0.27), p.OnPick, 4.5, p.Selection, p.PickBar, p.PickBar);
            // the small words and the accent's are read on the raised parts of the window too
            p.Muted = Clear(Clear(p.Muted, p.Text2, 4.5, p.Card, p.Bar, p.Elevated), p.Text2, 5.9, p.Card, p.Bar, p.Card);   // (with room for the pointer's veil under them)
            if (p.Light) p.Accent = Clear(p.Accent, p.Text, 4.5, p.Bg, Mix(p.Bar, p.Text, 0.14), p.Elevated);   // (on the plate of a button in the status line too)
            p.PickTint = Ground(p, p.Selection, p.Light ? 0.12 : 0.34, p.Muted);
            p.Thumb = Clear(p.Border == p.Text ? Mix(p.Bg, p.Text, 0.6) : p.Border, p.Text, 3, p.Bg, p.Panel, p.Card);
            p.ThumbHover = Mix(p.Thumb, p.Text, 0.25);
            p.ThumbDrag = Mix(p.Thumb, p.Text, 0.5);
            p.FieldLine = Clear(p.Border, p.Text, 3, p.Panel, p.SegHost, p.Card);
            // (the chosen part of a segmented choice: in a light look a deep fill is seen by itself)
            p.SegOn = p.Selection;
            // (a line round it only where buttons have one, or where its fill alone would not be found)
            p.SegOnLine = p.Edged || !Hues.Plain(p.SegOn, p.Card) || !Hues.Plain(p.SegOn, p.SegHost) ? Clear(p.PickLine, p.OnPick, 3, p.SegHost, p.SegOn, p.Card) : p.SegOn;
            // In flat dark looks the other choices have plates lighter than the bar behind them.
            if (!p.Light && !p.Edged)
            {
                uint card = PlateOn(p, p.Card), bar = PlateOn(p, p.Bar);
                if (p.SegOnLine != p.SegOn || !Hues.Plain(p.SegOn, card) || !Hues.Plain(p.SegOn, bar))
                    p.SegOnLine = Clear(p.PickLine, p.OnPick, 3, card, bar, p.SegOn);
            }
            p.ButtonLine = Clear(p.Border, p.Text, 3, p.Bg, p.Panel, p.Card);
            // (round what floats over a page, a menu or a card: told from its own ground too)
            p.FloatLine = Clear(p.Border, p.Text, 2.2, p.Elevated, p.Card, p.Bar);
            // between two parts of a page
            p.Line = Clear(p.Line, p.Text, p.Light ? 1.35 : 1.5, p.Bg, p.Panel, p.Card);
            // and where one section ends and the next begins: nearly black in a dark look, unless its sections are as dark
            uint gap = Mix(p.Bg, 0xFF000000, 0.6);
            p.SectionLine = !p.Light && Contrast(gap, p.Card) >= 1.22 && Luminance(p.Card) >= Luminance(p.Bg) ? gap : Clear(p.Border, p.Text, p.Light ? 1.7 : 1.6, p.Bg, p.Card, p.Bar);
            uint Readable(uint colour, uint soft) => Clear(colour, p.Text, 4.5, Over(soft, p.Bg), Over(soft, p.Panel), Over(soft, p.Card), Over(soft, p.Bar));
            p.Success = Readable(p.Success, p.SuccessSoft);
            p.Warning = Readable(p.Warning, p.WarningSoft);
            p.DangerText = Readable(p.DangerText, p.DangerSoft);
            // (on gray plates both of them get so dark that only the light in them still tells them apart)
            for (int step = 0; p.Safe && p.Light && step < 8 && Array.Exists(Hues.Eyes, e => Hues.Apart(p.DangerText, p.Warning, e) < 10); step++)
                p.DangerText = Mix(p.DangerText, 0xFF000000, 0.12);
            return p;
        }

        /// <summary>
        /// What the pointer is on: a breath of the look's own colour over it, told at once from the page, from the gray of a bar
        /// and from what is chosen, and no stronger than the small words on it allow.
        /// </summary>
        static (uint, uint) Pointed(Palette p)
        {
            if (p.OwnHover != 0) return (p.OwnHover, Alpha(p.OwnHover, (p.OwnHover >> 24) * 8 / 5));
            uint found = 0, tone = 0;
            double best = -1;
            foreach (double pale in new[] { 0.3, 0, 0.6, 0.9 })
                for (uint strong = 0x14; strong <= 0x40; strong += 2)
                {
                    uint sea = Mix(p.Accent, p.Light ? p.Text : 0xFFFFFFFF, pale), veil = Alpha(sea, strong), row = Over(veil, p.Card);
                    if (Math.Min(Contrast(p.Muted, row), Contrast(p.Muted, Over(veil, p.Bar))) < 4.5) continue;
                    if (!p.Light && Contrast(row, p.Card) > 0.93 * Contrast(p.Selection, p.Card)) continue;   // (what is chosen stands out more)
                    double seen = Math.Min(Math.Min(Hues.Apart(row, p.Card) / 10, Hues.Apart(row, p.Track) / 2.5), Hues.Apart(row, p.Selection) / 6);
                    if (seen > 1) seen = 1 + (seen - 1) / 100;   // (enough is enough: then the first there is)
                    if (seen > best + 0.02) (best, found, tone) = (seen, veil, sea);
                }
            return (found, Alpha(Mix(tone, p.Text, 0.4), (found >> 24) * 8 / 5));
        }

        /// <summary>A card with a share of a colour in it, or with as much of it as leaves words in this ink readable.</summary>
        internal static uint Ground(Palette p, uint colour, double share, uint ink)
        {
            while (share > 0.04 && Contrast(ink, Mix(p.Card, colour, share)) < 4.5) share -= 0.02;
            return Mix(p.Card, colour, share);
        }

        /// <summary>How strongly a bar behind a row takes its color: weaker where it would be taken for the row that is chosen.</summary>
        internal static double BarShare(Palette p, uint colour, double share)
        {
            while (share > 0.12 && Hues.Apart(Mix(p.Card, colour, share), p.Selection) < 10) share -= 0.02;
            return share;
        }

        internal static uint BarGround(Palette p, uint colour, double share) => Ground(p, colour, BarShare(p, colour, share), p.Text2);

        /// <summary>The row that says where one is: a shade of the open tab's own color, clearly another one than the heads of the
        /// lists under it.</summary>
        internal static uint PathGround(Palette p)
        {
            if (!p.Light) return Mix(p.Bg, p.Selection, Luminance(p.Selection) > 0.4 ? 0.12 : 0.25);
            double part = 0.15;
            while (part < 0.8 && Contrast(Mix(p.Bar, p.Selection, part), p.Bar) < 1.3) part += 0.05;
            return Mix(p.Bar, p.Selection, part);
        }

        /// <summary>A colour seen through (its alpha) on an opaque one: what the eye gets.</summary>
        static uint Over(uint colour, uint under) => Mix(under, colour, (colour >> 24) / 255.0);

        /// <summary>
        /// The marks of what a pattern found - Search's matches, and the groups of a regular expression in Search and
        /// in Rename's preview.  Tints [0] the match, the look's own accent seen through, and [1] to [4] the groups,
        /// in four hues that differ from that accent, from each other and from Rename's red and green (of blue,
        /// violet, rose, amber and cyan, the one nearest the accent is left out).  Seen through, so a row's own colour
        /// - picked, pointed at - still shows; the letters on them are the look's own text colour, at 7 to 1 and more
        /// (the fixtures measure it).  Tints alone are too alike to tell four groups apart, so each group is also
        /// underlined in its hue at full strength: Lines [0] to [3].
        /// </summary>
        internal static (uint[] Tints, uint[] Lines) MarkColours(Palette p)
        {
            // the amber a shade deep enough for its line to stand at 3 to 1 on Mist's card, which is not white
            uint[] hues = p.Light ? new uint[] { 0xFF2F6FE0, 0xFF7B4FD6, 0xFFD6408A, 0xFFBA790D, 0xFF0E8FA6 }
                                  : new uint[] { 0xFF6EA8FF, 0xFFB38CFF, 0xFFFF7AB8, 0xFFF2B45A, 0xFF4FD8E8 };
            int nearest = 0, best = int.MaxValue;
            for (int i = 0; i < hues.Length; i++)
            {
                int distance = 0;
                for (int shift = 0; shift <= 16; shift += 8)
                {
                    int delta = (int)((hues[i] >> shift) & 255) - (int)((p.Accent >> shift) & 255);
                    distance += delta * delta;
                }
                if (distance < best) { best = distance; nearest = i; }
            }
            uint through = 0x45;
            while (through > 0x20 && hues.Append(p.Accent).Min(hue => Contrast(p.Text, Over(Alpha(hue, through), p.Card))) < 7) through--;
            var tints = new uint[hues.Length];
            var lines = new uint[hues.Length - 1];
            tints[0] = Alpha(p.Accent, through);
            for (int i = 0, j = 0; i < hues.Length; i++)
            {
                if (i == nearest) continue;
                lines[j] = hues[i];
                tints[++j] = Alpha(hues[i], through);
            }
            return (tints, lines);
        }

        /// <summary>
        /// A look from the colours that make it one - its surfaces from the window's own to a raised one, its two
        /// lines, its three text colours, its accent and its link colour, and the fill of its main button.  The other
        /// forty follow from these the same way in every look (a hover is the card a step towards the raised surface,
        /// a soft accent is the accent seen through, a scrim is the window's colour seen through...).
        /// </summary>
        static Palette Make(string name, string about, bool light, uint bg, uint panel, uint card, uint elevated, uint border, uint line,
                            uint text, uint text2, uint muted, uint accent, uint accent2, uint button, uint second = 0, double vivid = 1, uint key = 0)
        {
            var from = light ? SandAndFoam : DeepTide;
            const uint white = 0xFFFFFFFF, black = 0xFF000000;
            uint hover = light ? Mix(accent, black, 0.12) : Mix(accent, white, 0.3);
            return WithControls(new Palette
            {
                Name = name, About = about, Light = light, Key = key, Vivid = vivid,
                Success = from.Success, SuccessSoft = from.SuccessSoft, Warning = from.Warning, WarningSoft = from.WarningSoft,   // (the same everywhere)
                Danger = from.Danger, DangerSoft = from.DangerSoft, DangerText = from.DangerText, DangerBorder = from.DangerBorder,
                Bg = bg, Panel = panel, Card = card, CardHover = Mix(card, elevated, 0.5), Elevated = elevated, Border = border, Line = line,
                Text = text, Text2 = text2, Muted = muted,
                Accent = accent, AccentHover = hover, Accent2 = accent2,
                AccentSoft = Alpha(accent, light ? 0x1Au : 0x22u),
                PrimaryA = accent, PrimaryB = second != 0 ? second : accent2, PrimaryInk = light ? white : Mix(accent, black, 0.86),
                ButtonFill = button, ButtonInk = white,
                HeroA = Mix(light ? bg : card, accent, light ? 0.10 : 0.09), HeroB = Mix(light ? bg : card, accent2, light ? 0.08 : 0.07),
                HeroBorder = Mix(border, accent, 0.18),
                Track = !light && Contrast(bg, card) >= 1.12 ? bg : Mix(card, text, light ? 0.09 : 0.08), Bucket = Mix(card, text, light ? 0.20 : 0.17),
                Scrim = Alpha(bg, 0xB3), ScrimStrong = Alpha(bg, 0xE6),
                AppBadge = hover, Folder = from.Folder, File = Mix(muted, text2, 0.5), Meta = muted,
                TipBack = Alpha(light ? text : elevated, 0xF0), ChartHover = light ? text : white,
                SegHost = light ? elevated : panel, SegOn = light ? card : Mix(elevated, text, 0.07),
                TreeHead = Mix(elevated, text, 0.05), TreeFrame = light ? Mix(border, text, 0.08) : card,
                DiffGone = from.DiffGone, DiffGoneText = from.DiffGoneText, DiffAdd = from.DiffAdd, DiffAddText = from.DiffAddText,
                Shape = ButtonShape.Solid, Corner = 7,
            });
        }

        // Classic is a complete theme. Choosing it leaves both saved palettes alone.
        internal static readonly Palette Classic = WindowsClassic();

        static Palette WindowsClassic()
        {
            var p = Make("Classic", "White lists, pale toolbars and thin dividers", true,
                0xFFF5F6F7, 0xFFFAFAFA, 0xFFFFFFFF, 0xFFF3F3F3, 0xFFB6BCC2, 0xFFDFE2E5,
                0xFF141414, 0xFF31363B, 0xFF505860, 0xFF0067B8, 0xFF005CA4, 0xFF0067B8, 0xFF0067B8);
            p.HeroA = p.HeroB = p.SegHost = p.Card;
            p.HeroBorder = p.Border;
            p.Selection = 0xFFC1E3FF;
            p.OnPick = 0;   // (worked out again for the pale ground)
            p.Bar = p.Panel;
            p.Raised = 0xFFF0F0F0;
            p.SegOn = p.AccentSoft = 0xFFE0EFFB;
            p.OwnHover = 0x220078D7;
            p.Folder = 0xFFDA9410;
            return WithControls(p);
        }

        internal static readonly Palette ClassicDark = Make("Classic dark", "Charcoal lists and thin dividers", false,
            0xFF1B1B1B, 0xFF202020, 0xFF212121, 0xFF2D2D2D, 0xFF505050, 0xFF383838,
            0xFFF5F5F5, 0xFFDDDDDD, 0xFFAAAAAA, 0xFF65BAFF, 0xFF65BAFF, 0xFF0067AE);

        /// <summary>A look with a character of its own: also the shape of its buttons and its largest corner, its rows of commands,
        /// what is typed into and a raised plate, what is chosen, and the line round its window.</summary>
        static Palette Skin(string name, string about, bool light, ButtonShape shape, double corner, uint ground, uint panel, uint bar, uint line, uint well,
                            uint raised, uint text, uint text2, uint muted, uint accent, uint accent2, uint onAccent, uint pick, uint onPick, uint edge, double vivid = 1, uint key = 0)
        {
            var p = Make(name, about, light, ground, panel, panel, bar, Mix(line, text, 0.12), line, text, text2, muted, accent, accent2, accent, vivid: vivid, key: key);
            p.Shape = shape;
            p.Corner = corner;
            p.Bar = bar;
            p.Well = well;
            p.Raised = raised;
            p.PrimaryB = p.PrimaryA;
            p.ButtonInk = p.PrimaryInk = onAccent;
            p.HeroA = p.HeroB = panel;
            p.HeroBorder = line;
            p.Selection = pick;
            p.OnPick = onPick;
            p.Edge = edge;
            return WithControls(p);
        }

        /// <summary>The dark looks, the easiest to read first: it is the one the app starts with.</summary>
        static readonly Palette[] Darks =
        {
            Calm(),
            Sea(Skin("Solid", "Every button a plate, on slate gray", false, ButtonShape.Solid, 5,
                0xFF11151B, 0xFF161C23, 0xFF1E2630, 0xFF303B47, 0xFF0D1116, 0xFF2B3643, 0xFFF4F7FA, 0xFFAEBAC7, 0xFF8E9CAA, 0xFF6FB0E6, 0xFF8FC4F0, 0xFFFFFFFF, 0xFF1D4A76, 0xFFFFFFFF, 0xFF47535F)),
            DeepTide,
            Skin("Harbor", "Dusk violet with lamps of amber", false, ButtonShape.Solid, 7,
                0xFF12131F, 0xFF171828, 0xFF20223A, 0xFF34365A, 0xFF0D0E18, 0xFF2C2E4E, 0xFFF2F1FA, 0xFFB3B2CC, 0xFF9493B2, 0xFFFFB27A, 0xFFB9A5FF, 0xFF2E1503, 0xFF4A3A6E, 0xFFFFFFFF, 0xFF47466E),
            Skin("Deck", "Metal plates and a green display, as media players had", false, ButtonShape.Bevel, 2,
                0xFF1C1E26, 0xFF0C0F0E, 0xFF2B2E3A, 0xFF40455A, 0xFF050706, 0xFF3A3F50, 0xFFEEF1F8, 0xFFB4BACB, 0xFF949BAF, 0xFF4CF07A, 0xFF8FB4FF, 0xFF04240F, 0xFF1B3BAA, 0xFFFFFFFF, 0xFF4D536B, vivid: 1.15),
            Skin("Terminal", "Green letters on black, framed", false, ButtonShape.Frame, 0,
                0xFF040704, 0xFF070B07, 0xFF0B120C, 0xFF1F3D26, 0xFF020402, 0xFF102014, 0xFFC2F8CC, 0xFF74C486, 0xFF5CA86F, 0xFFFFB627, 0xFF7DF292, 0xFF1C1200, 0xFF124A25, 0xFFF0FFF3, 0xFF2B5736, vivid: 0.9, key: 0xFF7DF292),
            Skin("Blueprint", "White lines on blue paper", false, ButtonShape.Frame, 2,
                0xFF0A204B, 0xFF0C2D61, 0xFF0F316B, 0xFF3A66AB, 0xFF081F45, 0xFF15458A, 0xFFF1F6FF, 0xFFB6CDEF, 0xFF9AB8E2, 0xFF86E1FF, 0xFFA9D0FF, 0xFF06254A, 0xFFF1F6FF, 0xFF0A2550, 0xFF4A77BC, vivid: 0.9),
            Skin("High contrast", "Black, white and yellow", false, ButtonShape.Frame, 3,
                0xFF000000, 0xFF000000, 0xFF000000, 0xFFFFFFFF, 0xFF000000, 0xFF000000, 0xFFFFFFFF, 0xFFF2F2F2, 0xFFD6D6D6, 0xFFFFE600, 0xFF9AD8FF, 0xFF000000, 0xFFFFE600, 0xFF000000, 0xFFFFFFFF, vivid: 1.2),
            Make("Studio", "Charcoal editor panels with a clear blue accent", false,
                0xFF1E1E1E, 0xFF252526, 0xFF29292B, 0xFF353538, 0xFF515155, 0xFF414145, 0xFFF3F3F3, 0xFFD4D4D4, 0xFFB4B4B4, 0xFF65BAFF, 0xFF4EC9B0, 0xFF0067AE),
            Make("Nord", "Cool slate with ice blue and sea green", false,
                0xFF1A1F28, 0xFF1F2530, 0xFF242A35, 0xFF313946, 0xFF58657D, 0xFF434C5E, 0xFFF8FAFC, 0xFFE5E9F0, 0xFFA5B4C6, 0xFF88C0D0, 0xFF8FBCBB, 0xFF36677C, vivid: 0.75),
            Make("Dracula", "Indigo editor panels with violet and pink", false,
                0xFF1E1E29, 0xFF23242F, 0xFF282A36, 0xFF36394B, 0xFF565C78, 0xFF44475A, 0xFFF8F8F2, 0xFFE2DEEF, 0xFFB6AFC8, 0xFFBD93F9, 0xFFFF79C6, 0xFF7442B1),
            Make("Midnight", "Black, with the most contrast", false,
                0xFF000000, 0xFF07090B, 0xFF0D1014, 0xFF191E24, 0xFF3C4651, 0xFF252C34, 0xFFFFFFFF, 0xFFD5DCE4, 0xFFAEB8C3, 0xFF7CBDF2, 0xFF9CCDF5, 0xFF2468A6),
            Make("Ember", "Warm charcoal and amber", false,
                0xFF15110E, 0xFF1A1512, 0xFF201A16, 0xFF2D2520, 0xFF4A3E35, 0xFF352C26, 0xFFF6F1EB, 0xFFD2C7BB, 0xFFAFA294, 0xFFF2B45A, 0xFFF5A26B, 0xFFA85A1C, vivid: 0.95),
            Skin("Forest", "Deep green with the light of young leaves", false, ButtonShape.Solid, 6,
                0xFF0E1511, 0xFF131C17, 0xFF1B2720, 0xFF2E4036, 0xFF0A100C, 0xFF2A3B31, 0xFFEFF6F0, 0xFFB4C6BA, 0xFF92A89A, 0xFFA9D977, 0xFFE0CB7C, 0xFF14250A, 0xFF1F4B34, 0xFFFFFFFF, 0xFF3F584A, vivid: 0.95),
            Skin("Velvet", "Dark wine and rose, with round buttons", false, ButtonShape.Pill, 10,
                0xFF1A1015, 0xFF20141B, 0xFF2C1C26, 0xFF49323F, 0xFF130B10, 0xFF432C3A, 0xFFF9F0F4, 0xFFD0B7C4, 0xFFB096A3, 0xFFF58FB0, 0xFFF3B78F, 0xFF3A0A1C, 0xFF6E2747, 0xFFFFFFFF, 0xFF5F434F),
            Skin("Graphite", "Neutral gray with orange", false, ButtonShape.Solid, 3,
                0xFF181818, 0xFF1E1E1E, 0xFF292929, 0xFF424242, 0xFF121212, 0xFF3A3A3A, 0xFFF4F4F4, 0xFFC4C4C4, 0xFFA3A3A3, 0xFFFF9A4D, 0xFFFFC08A, 0xFF2B1200, 0xFF6B3410, 0xFFFFFFFF, 0xFF545454),
        };

        // The water of the app's own looks: deep, under white letters, where it is a button; nearer the light where it is a
        // bar.  Flat, no gradients.  (What is read in the accent's color is the pale crest: Accent.)
        static Palette Sea(Palette p)
        {
            p.ButtonFill = 0xFF2468A6;
            p.PrimaryA = p.PrimaryB = 0xFF2B79B9;
            p.ButtonInk = p.PrimaryInk = 0xFFFFFFFF;
            return p;
        }

        // The look SpaceTide starts with: quiet surfaces close to each other, so that the colours on the page are those of the files.
        static Palette Calm()
        {
            var p = Make("Calm", "Quiet charcoal, with color kept for your files", false,
                0xFF0B0F13, 0xFF1B232C, 0xFF1B232C, 0xFF25303B, 0xFF44515F, 0xFF36424F, 0xFFF1F5F9, 0xFFC5CFDA, 0xFFA9B5C1, 0xFF6FB0E6, 0xFF8FC4F0, 0xFF2468A6);
            p.HeroA = p.HeroB = p.Panel;
            p.HeroBorder = p.Line;
            p.Bar = p.Card;
            p.Well = p.Track = p.SegHost = p.Bg;
            p.Raised = 0xFF33404D;
            p.Selection = 0xFF1D4A76;
            p.OwnHover = 0x18F1F5F9;
            p.OnPick = 0;
            return WithControls(Sea(p));
        }

        /// <summary>The light looks, the easiest to read first.</summary>
        static readonly Palette[] Lights =
        {
            // no surface white: the side panel, title bar and status bar a sea-grey, the page a step lighter and the
            // cards a step lighter again - nothing glares, and the text still stands at 7 to 1 and more everywhere
            Make("Mist", "Soft sea-gray and ink: the easiest to read", true,
                0xFFE8EDF0, 0xFFE1E7EB, 0xFFF3F6F7, 0xFFD9E0E5, 0xFFB9C5CE, 0xFFD0D8DE, 0xFF13202A, 0xFF2F3C48, 0xFF3A4652, 0xFF0F5C96, 0xFF155EB0, 0xFF0F5C96),
            Make("Paper", "Bright white and ink", true,
                0xFFF2F4F7, 0xFFFAFBFC, 0xFFFFFFFF, 0xFFE8ECF0, 0xFFC4CDD6, 0xFFDDE2E8, 0xFF101820, 0xFF36424F, 0xFF455260, 0xFF0F5C96, 0xFF155EB0, 0xFF0F5C96),
            SandAndFoam,
            Skin("Daylight", "White lists on cool gray, with teal", true, ButtonShape.Plain, 5,
                0xFFE8ECF0, 0xFFFFFFFF, 0xFFF3F6F8, 0xFFD3DBE2, 0xFFFFFFFF, 0xFFFFFFFF, 0xFF14202B, 0xFF495865, 0xFF5B6976, 0xFF0A7480, 0xFF1A62B0, 0xFFFFFFFF, 0xFF16323F, 0xFFFFFFFF, 0xFFA6B1BA),
            Skin("Retro", "Gray plates and navy, as in the nineties", true, ButtonShape.Bevel, 0,
                0xFFC0C0C0, 0xFFFFFFFF, 0xFFC0C0C0, 0xFF9A9A9A, 0xFFFFFFFF, 0xFFC0C0C0, 0xFF000000, 0xFF2E2E2E, 0xFF474747, 0xFF000080, 0xFF0000A8, 0xFFFFFFFF, 0xFF000080, 0xFFFFFFFF, 0xFF303030, vivid: 1.15),
            Make("Studio light", "White editor panels and blue controls", true,
                0xFFF3F3F3, 0xFFECECEC, 0xFFFFFFFF, 0xFFE4E4E4, 0xFFBCBCBC, 0xFFD5D5D5, 0xFF1E1E1E, 0xFF333333, 0xFF525252, 0xFF005A9E, 0xFF00685B, 0xFF0067AE),
            Make("Solarized", "Warm ivory with teal and blue", true,
                0xFFFDF6E3, 0xFFEEE8D5, 0xFFFFFBEF, 0xFFE9E2CD, 0xFFB8B19D, 0xFFDAD5C2, 0xFF002B36, 0xFF073642, 0xFF405A61, 0xFF006C68, 0xFF17659B, 0xFF066662, vivid: 0.9),
            Make("Sepia", "Warm paper, gentle in the evening", true,
                0xFFF3ECDD, 0xFFF8F2E6, 0xFFFCF8EF, 0xFFEAE0CC, 0xFFCDBFA5, 0xFFE0D5BF, 0xFF2B2118, 0xFF4E4133, 0xFF5F5244, 0xFF8A4B12, 0xFF1D6385, 0xFF8A4B12, 0xFF5F3411, vivid: 0.85),
            Make("Frost", "Cool blue-gray and a clear blue", true,
                0xFFE9EEF5, 0xFFF3F6FA, 0xFFFFFFFF, 0xFFDEE6F0, 0xFFBECBDB, 0xFFD5DEE9, 0xFF0E1A2B, 0xFF33445A, 0xFF4A5B71, 0xFF2F5FD0, 0xFF1A56C4, 0xFF2F5FD0),
            Skin("Sage", "Pale green, easy on the eyes", true, ButtonShape.Plain, 6,
                0xFFE6ECE4, 0xFFF8FAF6, 0xFFEEF3EB, 0xFFCAD5C7, 0xFFFFFFFF, 0xFFFFFFFF, 0xFF16211A, 0xFF3E4E43, 0xFF506056, 0xFF2C6B43, 0xFF1F5F8A, 0xFFFFFFFF, 0xFF1F5032, 0xFFFFFFFF, 0xFFA9BAA8, vivid: 0.95),
            Skin("Blossom", "Pale pink and berry, with round buttons", true, ButtonShape.Pill, 10,
                0xFFF7E9EE, 0xFFFFFAFB, 0xFFF9EFF3, 0xFFE3CAD3, 0xFFFFFFFF, 0xFFFFFFFF, 0xFF2A1520, 0xFF5C4350, 0xFF6B5360, 0xFFA8305F, 0xFF6E47B0, 0xFFFFFFFF, 0xFF7E1F46, 0xFFFFFFFF, 0xFFCDA9B7),
            Skin("Lavender", "Pale violet and ink", true, ButtonShape.Solid, 7,
                0xFFEDEBF6, 0xFFFBFAFE, 0xFFF3F1FA, 0xFFD0CBE4, 0xFFFFFFFF, 0xFFFFFFFF, 0xFF1B1730, 0xFF4A4560, 0xFF5C5771, 0xFF5A48B8, 0xFF1B66A8, 0xFFFFFFFF, 0xFF3D2F8C, 0xFFFFFFFF, 0xFFB5AED2),
        };

        /// <summary>The dark look and the light look chosen in Settings, by name.  A name that is none of them - or
        /// none at all, as before anybody chose - is the first of its list.</summary>
        public static string DarkName = "", LightName = "";

        /// <summary>The looks to choose from, the default first.</summary>
        internal static IReadOnlyList<Palette> Looks(bool light) => light ? Lights : Darks;

        internal static Palette Find(bool light, string name)
        {
            foreach (var p in Looks(light))
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return Looks(light)[0];
        }

        /// <summary>A look with what someone changed about it in Settings.</summary>
        internal static Palette WithOwn(Palette look, Settings own)
        {
            if (!own.OwnLook && own.OwnText == 0 && !own.ColorBlind) return look;
            var p = look.Copy();
            if (own.ColorBlind)
            {
                p.Safe = true;
                (p.Success, p.Warning, p.Danger, p.DangerText) = p.Light ? (0xFF006B8F, 0xFF856400, 0xFF7A0F1E, 0xFF7A0F1E) : (0xFF3CC9A0, 0xFFF7E15A, 0xFFF2722B, 0xFFFF9450);
                (p.SuccessSoft, p.WarningSoft, p.DangerSoft, p.DangerBorder) = (Alpha(p.Success, 0x22), Alpha(p.Warning, 0x22), Alpha(p.Danger, 0x24), Alpha(p.Danger, 0x55));
                (p.DiffGone, p.DiffGoneText, p.DiffAdd, p.DiffAddText) = p.Light ? (0xFFFFD399, 0xFF4A1F00, 0xFFADE4FF, 0xFF00294D) : (0xFF5E3210, 0xFFFFDCC2, 0xFF174470, 0xFFD2E8FF);
            }
            if (own.OwnText != 0)
            {
                p.Text = Clear(own.OwnText, look.Text, 7, p.Bg, p.Card, p.Elevated);
                p.Text2 = Fainter(p.Text, look.Text2, p.Card);
                p.Muted = Fainter(p.Text, look.Muted, p.Card);
            }
            if (own.OwnShape >= 0) p.Shape = (ButtonShape)own.OwnShape;
            if (own.OwnCorner >= 0) p.Corner = own.OwnCorner;
            if (own.OwnAccent != 0)
            {
                const uint white = 0xFFFFFFFF, black = 0xFF000000;
                p.Key = 0;   // (files and charts follow it)
                p.Accent = p.PrimaryA = p.PrimaryB = p.ButtonFill = Clear(own.OwnAccent, p.Text, 4.5, p.Bg, p.Panel, p.Card);
                p.AccentHover = p.AppBadge = p.Light ? Mix(p.Accent, black, 0.12) : Mix(p.Accent, white, 0.3);
                p.AccentSoft = Alpha(p.Accent, p.Light ? 0x1Au : 0x22u);
                uint deep = Mix(p.Accent, black, 0.86);
                p.ButtonInk = p.PrimaryInk = Contrast(white, p.Accent) >= 4.5 && Contrast(white, p.Accent) > Contrast(deep, p.Accent) ? white : deep;
            }
            if (own.OwnPick != 0)
            {
                p.Selection = own.OwnPick;
                p.OnPick = 0;
            }
            return WithControls(p);
        }

        /// <summary>A color taken towards the surface under it until it is as faint there as another one is.</summary>
        static uint Fainter(uint color, uint like, uint under)
        {
            double goal = Contrast(like, under);
            int step = 0;
            while (step < 40 && Contrast(Mix(color, under, (step + 1) / 40.0), under) >= goal) step++;
            return Mix(color, under, step / 40.0);
        }

        internal static uint Shallow => Mix(Look.PrimaryA, 0xFFFFFFFF, 0.42);
        internal static uint Deep => Mix(Look.PrimaryA, 0xFF000000, 0.30);

        /// <summary>The water deepens as the drive fills. The number must stay readable on any chosen color.</summary>
        internal static (Brush Water, Brush Wave, Pen Crest, Brush Ink) DriveWater(double used)
        {
            var s = Settings.Current;
            // Keep the theme's full color halfway up. Custom endpoints blend directly into each other.
            uint fill = s.OwnShallow != 0 || s.OwnDeep != 0
                ? Mix(s.OwnShallow == 0 ? Shallow : s.OwnShallow, s.OwnDeep == 0 ? Deep : s.OwnDeep, used)
                : used < 0.5 ? Mix(Shallow, Look.PrimaryA, 2 * used) : Mix(Look.PrimaryA, Deep, 2 * used - 1);
            bool white = Contrast(fill, 0xFFFFFFFF) >= 4.5;
            uint crest = Mix(fill, white ? 0xFFFFFFFF : 0xFF000000, 0.45);
            uint ink = white ? 0xFFFFFFFF : 0xFF000000;
            if (VolumeInfo.IsFull(used)) ink = Clear(Look.Warning, ink, 4.5, fill, fill, fill);
            return (B(fill), B(Mix(fill, Look.Bg, 0.43)), new Pen(B(crest), 1.5), B(ink));
        }

        static (Palette Look, uint, uint, uint, uint, uint, int, int, bool, string, uint) _appliedAs;
        /// <summary>The look in use without what someone changed about it.</summary>
        internal static Palette PlainLook => _appliedAs.Look ?? Look;

        /// <summary>True when Windows is set to show apps in light mode (Settings > Personalisation > Colours).</summary>
        public static bool WindowsPrefersLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v && v != 0;
            }
            catch { return false; }
        }

        static bool _watching;

        /// <summary>Puts the colours of <paramref name="mode"/> in place: the dark look or the light look chosen
        /// (<see cref="DarkName"/>, <see cref="LightName"/>).  Returns true when the colours changed.</summary>
        public static bool Apply(ThemeMode mode)
        {
            Mode = mode;
            bool light = mode == ThemeMode.Classic || mode == ThemeMode.Light || (mode == ThemeMode.System && WindowsPrefersLight());
            var look = mode == ThemeMode.Classic ? Classic : mode == ThemeMode.ClassicDark ? ClassicDark : Find(light, light ? LightName : DarkName);
            var own = Settings.Current;
            var now = (look, own.OwnAccent, own.OwnPick, own.OwnShallow, own.OwnDeep, own.OwnText, own.OwnShape, own.OwnCorner, own.ColorBlind, PageCharts.Painted, own.FolderInk);
            bool changed = !now.Equals(_appliedAs);
            _appliedAs = now;
            var p = WithOwn(look, own);
            IsLight = light;
            if (mode == ThemeMode.System && !_watching)
            {
                _watching = true;
                // follow Windows when the user switches between light and dark there
                SystemEvents.UserPreferenceChanged += (s, e) =>
                {
                    if (e.Category != UserPreferenceCategory.General || Mode != ThemeMode.System) return;
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (Mode == ThemeMode.System && WindowsPrefersLight() != IsLight && Apply(ThemeMode.System)) Changed?.Invoke();
                    }));
                };
            }
            if (!changed) return false;
            Visuals.ThemeChanged();
            var res = Application.Current?.Resources;
            // XAML refers to these by name (DynamicResource) and so follows a new brush by itself; pages built in code
            // hold Live copies, which are recoloured at the end
            void Put(string key, uint argb)
            {
                if (res != null) res[key] = B(argb);
            }
            Brush Share(string key, uint argb)
            {
                var brush = B(argb);
                if (res != null) res[key] = brush;
                return brush;
            }
            void PutGradient(string key, uint a, uint b, Point start, Point end)
            {
                if (res != null) res[key] = Gradient(a, b, start, end);
            }
            bool classic = look == Classic || look == ClassicDark;
            Look = p;
            Boxes = PageCharts.Boxes(p);
            if (res != null)
            {
                res["HeadingSize"] = 20d;
                res["HeadingLinkMargin"] = new Thickness(16, 0, 0, 2);   // a link on the heading's own line
                res["SettingsInset"] = new Thickness(16, 12, 0, 0);
                res["PickedRow"] = PickedRow(p);
                LayoutMetrics.Apply();   // (its corners and spacing are partly the look's own)
            }
            Put("TitleFill", classic ? p.Card : p.Bg);
            Put("BarBg", p.Bar);
            Put("PathBg", PathGround(p));
            Put("WindowEdge", p.Edge);
            Put("Well", p.Well);
            Put("Bg", p.Bg);
            Put("Panel", p.Panel);
            uint field = p.Light ? Mix(p.Card, p.Text, 0.08) : p.Well;
            Put("FieldBackground", field);
            // (a box to type in is found by its fill; its outline comes with the pointer or the keyboard)
            Put("FieldRest", p.Edged || classic ? p.FieldLine : Contrast(field, p.Card) < 1.14 ? Clear(p.Border, p.Text, 1.7, p.Card, p.Card, p.Card) : 0);
            Put("SectionLine", p.SectionLine);
            Surface = Share("CardBg", p.Card);
            Put("CardHover", p.CardHover);
            Elevated = Share("Elevated", p.Elevated);
            Put("BorderBrush", p.Border);
            // a card's edge: in a dark look the line a little nearer the card, so the cards sit together without a
            // drawn frame round each; a light look keeps its line, which is already faint against the page
            Put("CardLine", p.Line);
            Line = Share("Line", p.Line);
            Text = Share("Text", p.Text);
            Text2 = Share("Text2", p.Text2);
            Muted = Share("Muted", p.Muted);
            Accent = Share("Accent", p.Accent);
            Put("Accent2", p.Accent2);
            Put("AccentHover", p.AccentHover);
            Put("AccentSoft", p.AccentSoft);
            Put("Water", p.PrimaryA);   // what is painted in the accent's color: bars, boxes, the area of a chart
            Put("FocusOutline", look == Classic ? p.Accent : p.Light ? 0xFF0B5C99 : 0xFF9CCDF5);
            Put("SelectionBg", p.Selection);
            // Notifications use the location bar in dark themes and the selected row with its own ink in light themes.
            if (res != null)
            {
                res["ToastBack"] = res[light ? "SelectionBg" : "PathBg"];
                res["ToastContent"] = light ? res["PickedRow"] : new Style(typeof(FrameworkElement));
            }
            Put("OnPick", p.OnPick);
            Put("OnPickSoft", p.OnPickSoft);
            Put("OnPickWarning", Clear(p.Warning, p.OnPick, 4.5, p.Selection, p.Selection, p.Selection));
            Put("PickEdge", p.PickLine);
            Put("PickTint", p.PickTint);
            Put("PickBar", p.PickBar);
            Put("PickShare", p.PickShare);
            Put("PrimaryInk", p.PrimaryInk);
            Put("ButtonFill", p.ButtonFill);
            Put("ButtonInk", p.ButtonInk);
            void Unusable(string fill, string ink, uint colour)
            {
                uint off = Mix(p.Panel, colour, 0.38);
                Put(fill, off);
                Put(ink, Clear(Mix(off, p.Text, 0.4), p.Text, 3.2, off, off, off));
            }
            Unusable("ButtonFillOff", "ButtonInkOff", p.ButtonFill);
            // a deep red under white words in every look (the pale red that is read on a dark page looks playful as a button)
            uint grave = p.Light ? p.Danger : 0xFFBF384E;
            Put("DangerFill", grave);
            Put("DangerInk", Clear(0xFFFFFFFF, p.Text, 4.5, grave, grave, grave));
            Unusable("DangerFillOff", "DangerInkOff", grave);
            Put("Success", p.Success);
            Put("SuccessFill", SuccessFill(p));
            Put("SuccessSoft", p.SuccessSoft);
            Warning = Share("Warning", p.Warning);
            Put("WarningSoft", p.WarningSoft);
            Put("DangerBrush", p.Danger);
            Put("DangerSoft", p.DangerSoft);
            Put("DangerText", p.DangerText);
            Put("DangerBorder", p.Edged ? p.DangerBorder : 0);
            Put("ActionBack", Alpha(p.Text, p.Light ? 0x12u : 0x14u));
            Put("ActionOver", Alpha(p.Text, p.Light ? 0x22u : 0x26u));
            Put("HoverOverlay", p.Hover);
            Put("PressOverlay", p.Press);
            Put("HoverEdge", Alpha(p.Hover, 0x90));
            // over a button of a strong color, which that breath would not be seen on: a shade darker or lighter, whichever leaves its words readable
            uint veil = 0x2EFFFFFF;
            if (p.Light || Contrast(p.ButtonInk, Over(veil, p.ButtonFill)) < 4.5 || Contrast(0xFFFFFFFF, Over(veil, grave)) < 4.5) veil = 0x38000000;
            Put("FillHover", veil);
            Put("HeroBorder", p.HeroBorder);
            Track = Share("Track", p.Track);
            Put("Scrim", p.Scrim);
            Put("ScrimStrong", p.ScrimStrong);
            Put("ScrollThumbBrush", p.Thumb);
            Put("ScrollThumbHover", p.ThumbHover);
            Put("ScrollThumbDrag", p.ThumbDrag);
            Put("AppBadgeText", p.AppBadge);
            Put("SegmentHostBg", p.SegHost);
            Put("SegmentOn", p.SegOn);
            Put("SegmentOnLine", p.SegOnLine);
            Put("FieldLine", p.FieldLine);
            Put("FloatLine", p.FloatLine);
            void Plate(string back, string line, ButtonShape shape)
            {
                if (res != null) (res[back], res[line]) = PlateOf(p, shape, classic);
            }
            // an action is a plate; a word with an arrow or a sign gets one under the pointer, except in the looks that draw an edge round it
            Plate("ButtonBack", "ButtonLine", p.Shape == ButtonShape.Plain ? ButtonShape.Solid : p.Shape);
            Plate("ChipBack", "ChipLine", p.Shape);
            Plate("CommandBack", "CommandLine", p.Edged ? p.Shape : ButtonShape.Plain);
            // (each choice of a switch, unless the look draws an edge round all of them)
            Plate("ChoiceBack", "ChoiceLine", p.Edged ? ButtonShape.Plain : ButtonShape.Solid);
            Folder = Share("FolderIcon", own.FolderInk == 0 ? p.Folder : OnCard(p, own.FolderInk));
            File = Share("FileIcon", p.File);
            Meta = Share("MetaIcon", p.Meta);
            foreach (var category in FileTypes.All)
            {
                Put("ItemInk" + category, ItemInk(p, category));
                Put("NameInk" + category, Clear(p.Of(category), p.Text, 4.5, p.Card, p.Panel, p.PickTint));   // (words need more than a picture)
                Put("RowBar" + category, BarGround(p, p.Of(category), p.Light ? 0.26 : 0.34));
            }
            for (int i = 0; i < Hues.Labels.Length; i++) Put("Label" + (i + 1), Clear(Hues.Labels[i], 0xFF000000, 1.7, p.Card, p.Panel, p.Panel));
            Put("ItemInkOwn", 0);
            var boxes = Boxes;
            for (int i = 0; i < boxes.Length; i++)   // the row of what has a box in a map, in the box's color
            {
                Put("ItemInkBox" + i, OnCard(p, boxes[i]));
                Put("RowBarBox" + i, Ground(p, boxes[i], p.Light ? 0.3 : 0.56, p.Text2));
            }
            Put("RowBar" + FileCategory.Folder, Ground(p, p.Muted, p.Light ? 0.2 : 0.24, p.Text2));   // a folder of many kinds
            Put("RowBar", BarGround(p, p.Accent, p.Light ? 0.22 : 0.26));
            Put("DiffGone", p.DiffGone);
            Put("DiffGoneText", p.DiffGoneText);
            var (tints, lines) = MarkColours(p);
            // the pictures of the pages: the theme's colors, or those chosen for them
            if (now.Item10 != null) PutChosen();
            else
            {
                Put("NewNames", SuccessFill(p));
                Put("DiffAdd", p.DiffAdd);
                Put("DiffAddText", p.DiffAddText);
                Put("CopySpeed", p.Accent);
                Put("CopyDrive", p.Selection);
                Put("CopyDriveText", p.OnPick);
                Put("CopyDriveSoft", p.OnPickSoft);
                Put("RecoverIntact", SuccessFill(p));
                Put("RecoverLost", p.Warning);
                Put("RecoverDone", p.PrimaryA);
            }
            void PutChosen()
            {
                var names = PageCharts.Of(PageCharts.Names);
                uint added = names.Own(0);
                Put("NewNames", names.Color(0));
                Put("DiffAdd", added == 0 ? p.DiffAdd : Ground(p, added, p.Light ? 0.3 : 0.45, p.Text));
                Put("DiffAddText", added == 0 ? p.DiffAddText : p.Text);
                for (int i = 0; i < PageCharts.Marks; i++)
                {
                    uint mark = names.Own(i + 1);
                    if (mark == 0) continue;
                    lines[i] = Clear(mark, p.Text, 3, p.Card, p.Panel, p.PickTint);
                    tints[i + 1] = Ground(p, mark, p.Light ? 0.3 : 0.34, p.Text);
                }
                var copy = PageCharts.Of(PageCharts.Route);
                uint drive = copy.Own(PageCharts.CopyDrive), onDrive = DarkInkOn(copy.Color(PageCharts.CopyDrive)) ? 0xFF000000 : 0xFFFFFFFF;
                Put("CopySpeed", copy.Color(PageCharts.CopySpeed));
                Put("CopyDrive", copy.Color(PageCharts.CopyDrive));
                Put("CopyDriveText", drive == 0 ? p.OnPick : onDrive);
                Put("CopyDriveSoft", drive == 0 ? p.OnPickSoft : Mix(onDrive, drive, 0.12));
                var recover = PageCharts.Of(PageCharts.Recovered);
                Put("RecoverIntact", recover.Color(0));
                Put("RecoverLost", recover.Color(1));
                Put("RecoverDone", recover.Color(2));
            }
            Put("MatchMark", tints[0]);
            for (int i = 1; i < tints.Length; i++) Put("GroupMark" + i, tints[i]);
            for (int i = 0; i < lines.Length; i++) Put("GroupLine" + (i + 1), lines[i]);
            PutGradient("AccentGradient", p.PrimaryA, p.PrimaryB, new Point(0, 0), new Point(1, 1));
            PutGradient("AccentGradientH", p.PrimaryA, p.PrimaryB, new Point(0, 0), new Point(1, 0));
            PutGradient("HeroGradient", p.HeroA, p.HeroB, new Point(0, 0), new Point(1, 1));

            Bucket = B(p.Bucket);
            TipBack = B(p.TipBack);
            TipText = B(0xFFF2F7FA);
            FlatHover = B(p.Hover);
            HoverTint = B(light ? 0x4CFFFFFFu : 0x3DFFFFFFu);
            HoverPen = Pen(B(p.ChartHover), 1.5);
            HoverStrong = Pen(B(p.ChartHover), 3);
            SelectPen = Pen(B(p.PickLine), 2);
            SelectEdge = Pen(B(p.Bg), 4);   // under it, where it goes over colors: it is told from any of them
            ChartText = B(p.Text);
            ChartSoft = B(p.Text2);
            ChartFaint = B(p.Muted);
            ChartPick = B(p.Selection);
            ChartOnPick = B(p.OnPick);
            MapZoomPen = Pen(Share("MapZoom", p.PickLine), 2);
            SurfaceArgb = p.Card;
            GroundArgb = p.Bg;
            for (int level = 0; level < _mapBoxes.Length; level++) _mapBoxes[level] = Mix(p.Bg, p.Text2, light ? 0.09 + 0.06 * level : 0.12 + 0.08 * level);
            TrackArgb = p.Light ? Mix(p.Bg, p.Text, 0.11) : Mix(p.Bg, p.Raised, 0.55);
            Put("MapPale", TrackArgb);
            ElevatedArgb = p.Elevated;
            BucketArgb = p.Bucket;
            LineArgb = p.Line;
            AccentArgb = p.Accent;
            TreeHeadArgb = p.TreeHead;
            TreeFrameArgb = p.TreeFrame;
            AccentColor = Visuals.FromArgb(p.Accent);
            SurfaceColor = Visuals.FromArgb(p.Card);
            WaterColor = Visuals.FromArgb(p.PrimaryB);
            RecolorLive();
            return true;
        }

        /// <summary>The colours of the look in use, for the parts that work out one of their own.</summary>
        internal static Palette Look { get; private set; } = Darks[0];
        /// <summary>The colors of the boxes in Cleanup, and of the rows that go with them.</summary>
        internal static uint[] Boxes { get; private set; } = Hues.Boxes(Darks[0]);

        /// <summary>The face and the edge of a button of this shape.</summary>
        internal static (Brush Back, Brush Line) PlateOf(Palette p, ButtonShape shape, bool classic = false)
        {
            if (shape == ButtonShape.Plain) return (Brushes.Transparent, Brushes.Transparent);
            // the light falls from above: a plate a little lighter at its top, its edge light above and dark below
            Brush Fall(double light, double dark) => Gradient(Mix(p.Raised, 0xFFFFFFFF, light), Mix(p.Raised, 0xFF000000, dark), new Point(0, 0), new Point(0, 1));
            if (shape == ButtonShape.Bevel) return (Fall(0.08, 0.12), Fall(0.42, 0.6));
            if (shape == ButtonShape.Frame) return (Brushes.Transparent, B(p.ButtonLine));
            if (classic) return p.Light ? (B(p.Raised), B(p.Border)) : (Fall(0.05, 0.03), B(Clear(p.Border, p.Text, 2.2, p.Bar, p.Panel, p.Card)));
            // flat: a veil of its letters' color, so it stands out alike from every ground, in the tone of that ground
            return (B(PlateVeil(p)), Brushes.Transparent);
        }

        static uint PlateVeil(Palette p) => Alpha(p.Text, p.Light ? 0x18u : 0x1C);

        /// <summary>The colour a flat button's plate has on this ground.</summary>
        internal static uint PlateOn(Palette p, uint ground) => Over(PlateVeil(p), ground);

        /// <summary>
        /// Everything inside a chosen row takes the letters made for its ground: the row's part of the page is given this
        /// style, whose resources answer to the names the texts and icons in it ask for ("Text", "Muted", ...).
        /// </summary>
        static Style PickedRow(Palette p)
        {
            var style = new Style(typeof(FrameworkElement));
            void Ink(string key, uint argb) => style.Resources[key] = B(argb);
            Ink("Text", p.OnPick);
            Ink("Text2", p.OnPickSoft);
            Ink("Muted", p.OnPickSoft);
            Ink("Accent", Clear(p.Accent, p.OnPick, 4.5, p.Selection, p.PickBar, p.Selection));
            Ink("Accent2", p.OnPick);
            Ink("Success", Clear(p.Success, p.OnPick, 4.5, p.Selection, p.PickBar, p.PickBar));
            Ink("Warning", Clear(p.Warning, p.OnPick, 4.5, p.Selection, p.PickBar, p.PickBar));
            Ink("DangerText", Clear(p.DangerText, p.OnPick, 4.5, p.Selection, p.PickBar, p.PickBar));
            Ink("ChipBack", Alpha(p.OnPick, 0x14));
            uint veil = 0x34;   // (the pointer on it, or on a button in it)
            while (veil > 0x18 && Contrast(p.OnPickSoft, Over(Alpha(p.OnPick, veil), p.Selection)) < 4.5) veil--;
            Ink("HoverOverlay", Alpha(p.OnPick, veil));
            Ink("PressOverlay", Alpha(p.OnPick, veil * 3 / 2));
            Ink("ChipLine", p.Edged ? Alpha(p.OnPick, 0x58) : 0);
            Ink("Panel", p.Selection);   // (the check in a box that is filled with "Text")
            foreach (var category in FileTypes.All)
            {
                Ink("ItemInk" + category, PickedItemInk(p, category));
                Ink("NameInk" + category, Clear(p.Of(category), p.OnPick, 4.5, p.Selection, p.PickBar, p.PickBar));
            }
            if (Settings.Current.FolderInk != 0) Ink("FolderIcon", OnPicked(p, Settings.Current.FolderInk));
            Ink("ItemInkOwn", p.OnPick);
            for (int i = 0; i < Boxes.Length; i++) Ink("ItemInkBox" + i, OnPicked(p, Boxes[i]));
            for (int i = 0; i < Hues.Labels.Length; i++) Ink("Label" + (i + 1), Clear(Hues.Labels[i], p.OnPick, 2, p.Selection, p.Selection, p.PickBar));
            style.Seal();
            return style;
        }

        static Brush Gradient(uint a, uint b, Point start, Point end)
        {
            var g = new LinearGradientBrush(Visuals.FromArgb(a), Visuals.FromArgb(b), start, end);
            g.Freeze();
            return g;
        }

        internal static Brush Solid(uint argb) => B(argb);

        static Brush B(uint argb)
        {
            var b = new SolidColorBrush(Visuals.FromArgb(argb));
            b.Freeze();
            return b;
        }

        // ------------------------------------------------------------------ brushes for pages built in code

        static readonly Dictionary<string, Brush> LiveBrushes = new Dictionary<string, Brush>();
        static readonly List<Pen> LiveBrushHolders = new List<Pen>();

        /// <summary>
        /// The theme's brush of this name ("Text", "CardBg", "FolderIcon", ...) for a page built in code: it changes
        /// colour with the theme, so whatever is drawn with it follows a theme switch without being built again.
        /// (The brushes in the app's resources cannot do that: WPF freezes them as soon as they are used, so a switch
        /// puts new ones there - which XAML, referring to them by name, follows, but a page built in code would not.)
        /// One copy per name, kept here and recoloured by <see cref="Apply"/>; for use on the window's thread.
        /// </summary>
        public static Brush Live(string key)
        {
            if (LiveBrushes.TryGetValue(key, out var b)) return b;
            if (!(Application.Current?.TryFindResource(key) is Brush current)) return null;
            b = current.CloneCurrentValue();   // a copy of its own, not frozen
            // A brush that is not frozen knows what uses it, to tell it of a change.  WPF keeps several users weakly
            // but a single one strongly - and these brushes live as long as the app does, so the one page drawing
            // with a colour (the sunburst, with the file icon's) stayed in memory with its scan after the window had
            // gone to the notification area.  A first user that is never let go of - a pen nothing draws with - makes
            // every real user one of several.
            LiveBrushHolders.Add(new Pen(b, 1));
            LiveBrushes[key] = b;
            return b;
        }

#if TESTS
        internal static readonly SortedSet<string> FrozenForTest = new SortedSet<string>();
#endif

        static void RecolorLive()
        {
            foreach (var kv in LiveBrushes.ToArray())   // (what draws itself again may ask for a color nothing had used yet)
            {
                if (!(Application.Current?.TryFindResource(kv.Key) is Brush now)) continue;
                if (kv.Value.IsFrozen)   // (frozen with a drawing it was used in: what is drawn from now on gets a new one)
                {
                    LiveBrushes.Remove(kv.Key);
#if TESTS
                    FrozenForTest.Add(kv.Key);
#endif
                    continue;
                }
                if (kv.Value is SolidColorBrush s) s.Color = ColorOf(now);
                else if (kv.Value is GradientBrush g)
                    for (int i = 0; i < g.GradientStops.Count; i++) g.GradientStops[i].Color = ColorOf(now, i);
            }
        }

        /// <summary>The colour of a brush, or of one step of it: what is one colour in this look can be a gradient in another.</summary>
        internal static Color ColorOf(Brush brush, int stop = 0) => brush is GradientBrush g ? g.GradientStops[Math.Min(stop, g.GradientStops.Count - 1)].Color
            : (brush as SolidColorBrush)?.Color ?? Colors.Transparent;

        static Pen Pen(Brush b, double thickness)
        {
            var p = new Pen(b, thickness);
            p.Freeze();
            return p;
        }
    }
}
