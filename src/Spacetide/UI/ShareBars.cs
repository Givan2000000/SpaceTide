using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>How the bars that show an item's share of the space are coloured: in the theme's accent, by how deep
    /// the item is in the folder tree, a colour for each level (as other disk viewers do), by what it is: the kind of the
    /// file, or the kind that fills the folder, by its size, or by when it last changed.</summary>
    public enum BarColoring { Accent, Levels, Kinds, Size, Age }

    /// <summary>
    /// The fills of the share bars: Explore's folder tree (each row by its level), Apps &amp; games and the Cleanup
    /// preview (both by the first level).  The part of a bar that is the share of the parent folder is the same colour,
    /// fainter.
    /// </summary>
    internal static class ShareBars
    {
        public const int LevelCount = 8;

        // (the levels of earlier versions, saved with the ones that were picked: not picked, and now the theme's)
        static readonly uint[] EarlierLevels =
            { 0xFF00D8E8, 0xFFFF197F, 0xFFFFAE0A, 0xFF883EFF, 0xFF13DE68, 0xFF128EFF, 0xFFFB5737, 0xFFC5EC25 };

        static readonly Brush[] ClassicLevels = new uint[]
            { 0xFF6463AD, 0xFFA35D60, 0xFF528F54, 0xFF448996, 0xFFA48144, 0xFF83649E, 0xFF4A739C, 0xFF658453 }
            .Select(color => Frozen(Visuals.FromArgb(color))).ToArray();

        static uint[] _madeFrom;
        static Theme.Palette _madeOf;
        static Brush[] _fills, _shares;

        public static BarColoring Coloring => Settings.Current.Bars;

        /// <summary>The bars stand in the rows themselves; otherwise they have a column of their own.</summary>
        internal static bool BehindRows => Settings.Current.RowBars != RowBars.Column && !Settings.Current.UseClassicLayout;

        /// <summary>The colour of a bar behind a row: quiet enough for the row's words to be read on it.  A line under the row
        /// has no words on it and takes the full colour.</summary>
        /// <param name="changed">When the item last changed; 0 where that is not known.</param>
        internal static Brush Row(int depth, FileCategory kind, long changed = 0)
        {
            if (Settings.Current.RowBars == RowBars.Line) return Fill(depth, kind, changed);
            if (Coloring == BarColoring.Size) return BySize;
            if (Coloring == BarColoring.Age) return changed > 0 ? Tone(AgeTone(changed), full: false) : Theme.Live("RowBar" + FileCategory.Folder);
            if (Coloring == BarColoring.Accent) return Theme.Live("RowBar");
            if (Coloring == BarColoring.Kinds) return Theme.Live("RowBar" + kind);
            Make();
            return _shares[Level(depth)];
        }

        /// <summary>The same for a row whose item has a box in a map: in the color of the box, by its place among them, and gray where
        /// that is gray (below zero).  Bars by size, by age or in the one color stay that.</summary>
        internal static Brush Box(int place, long changed) => Coloring is not (BarColoring.Kinds or BarColoring.Levels) ? Row(0, FileCategory.Folder, changed) :
            place >= 0 ? Tint("ItemInkBox" + place) : Theme.Live(Settings.Current.RowBars == RowBars.Line ? "Muted" : "RowBar" + FileCategory.Folder);

        /// <summary>The same for a row whose item has a color of its own on the chart beside the list.</summary>
        internal static Brush RowIn(uint color) => Settings.Current.RowBars == RowBars.Line ? FillIn(color) : In(color).Quiet;

        internal static Brush FillIn(uint color) => In(color).Full;

        static (Brush Quiet, Brush Full) In(uint color)
        {
            var look = Theme.Look;
            if (!ReferenceEquals(_inOf, look)) _in.Clear();
            _inOf = look;
            return _in.TryGetValue(color, out var known) ? known : _in[color] =
                (Theme.Solid(Theme.Ground(look, color, look.Light ? 0.26 : 0.34, look.Text2)), Theme.Solid(Theme.OnCard(color)));
        }
        static Theme.Palette _inOf;
        static readonly Dictionary<uint, (Brush, Brush)> _in = new Dictionary<uint, (Brush, Brush)>();

        /// <summary>The same for a row that is coloured by something of its own, by the name of its ink: "DangerBrush", "ItemInkAudio".</summary>
        internal static Brush Tint(string ink) => Theme.Live(Settings.Current.RowBars == RowBars.Line ? ink
            : ink.StartsWith("ItemInk", StringComparison.Ordinal) ? "RowBar" + ink.Substring(7) : ink.Replace("Brush", "") + "Soft");

        // ---- by size, from a quiet grey to a strong colour, and by age, in the colours the charts have for it

        const int Sizes = 5;
        static readonly double[] Larger = { 0.03, 0.08, 0.17, 0.3 };   // the shares at which a bar takes the next tone
        /// <summary>Stands for the tone that goes with the length of a bar, which only the bar itself knows (<see cref="Toned"/>).</summary>
        static readonly Brush BySize = Frozen(Colors.Gray);
        static Theme.Palette _tonesOf;
        static Brush[] _quiet, _full;

        /// <summary>When the made-up items of a preview last changed: the first one today, each further one longer ago.</summary>
        internal static long Example(int item) => DateTime.Now.AddDays(-Math.Pow(8, item)).ToFileTime();

        /// <summary>The ink of a bar of this length.</summary>
        internal static Brush Toned(Brush ink, double share, bool full) => ReferenceEquals(ink, BySize) ? Tone(Larger.Count(least => share >= least), full) : ink;

        /// <summary>From the smallest to the largest, then from the newest to the oldest: quiet behind the words of a row.</summary>
        internal static uint[] Tones(Theme.Palette look, bool full)
        {
            uint large = Hues.Large(look);
            var colours = Enumerable.Range(0, Sizes).Select(i => Theme.Mix(look.Muted, large, i / (Sizes - 1.0))).Concat(look.Ages);
            if (full) return colours.ToArray();
            double Strength(int tone) => tone >= Sizes ? look.Light ? 0.26 : 0.34 : look.Light ? 0.1 + 0.06 * tone : 0.12 + 0.1 * tone;
            return colours.Select((colour, tone) => Theme.BarGround(look, colour, Strength(tone))).ToArray();
        }

        /// <summary>The colour that says how long ago an item changed.</summary>
        internal static Brush Age(long changed) => Tone(AgeTone(changed), full: true);

        static int AgeTone(long changed) => Sizes + FileTypes.AgeBucket(changed, DateTime.Now.ToFileTime());

        static Brush Tone(int tone, bool full)
        {
            var look = Theme.Look;
            if (!ReferenceEquals(_tonesOf, look))
            {
                _tonesOf = look;
                _full = Tones(look, full: true).Select(tone => Frozen(Visuals.FromArgb(tone))).ToArray();
                _quiet = Tones(look, full: false).Select(tone => Frozen(Visuals.FromArgb(tone))).ToArray();
            }
            return (full ? _full : _quiet)[tone];
        }

        /// <summary>The colour of a level as it is now: the one the user picked, or the theme's for the branches of a chart.</summary>
        public static uint LevelColour(int level) => Settings.Current.BarLevels[level] is var own && own != 0 ? own : Theme.Branches[level];
        public static string LevelName(int level) =>
            string.Format(Words.Get(level == 0 ? "Level {0} (the top row)" : level == LevelCount - 1 ? "Level {0} and deeper" : "Level {0}"), level + 1);

        public static void SetLevel(int level, uint argb)
        {
            if (level >= 0 && level < LevelCount) Settings.Current.BarLevels[level] = 0xFF000000 | argb;
        }

        public static void ResetLevels() => Array.Clear(Settings.Current.BarLevels, 0, LevelCount);

        /// <summary>The bar's own share: of the location (Explore), of the largest app, of the folder.</summary>
        internal static Brush Fill(int depth, FileCategory kind = FileCategory.Folder, long changed = 0)
        {
            if (Coloring == BarColoring.Size) return BySize;
            if (Coloring == BarColoring.Age) return changed > 0 ? Tone(AgeTone(changed), full: true) : Theme.Live("Muted");
            if (Coloring == BarColoring.Kinds) return kind == FileCategory.Folder ? Theme.Live("Muted") : Theme.Live("ItemInk" + kind);
            if (Coloring == BarColoring.Accent)
                return Settings.Current.WindowsTheme ? ClassicLevels[Level(depth)] : Theme.Live("AccentGradientH");
            Make();
            return _fills[Level(depth)];
        }

        internal static Brush OfLevel(int depth)
        {
            Make();
            return _fills[Level(depth)];
        }

        /// <summary>The part that is the share of the parent folder, under the fill.</summary>
        public static Brush Share(int depth, FileCategory kind = FileCategory.Folder)
        {
            if (Coloring == BarColoring.Kinds) return Theme.Live("RowBar" + kind);
            if (Coloring is BarColoring.Size or BarColoring.Age) return Theme.Live("RowBar" + FileCategory.Folder);
            if (Coloring == BarColoring.Accent) return Theme.Live("SelectionBg");
            Make();
            return _shares[Level(depth)];
        }

        /// <summary>How the bars are coloured now, as one string: a page compares it to see whether to draw them again.</summary>
        public static string Key => Coloring == BarColoring.Levels ? string.Join(",", Enumerable.Range(0, LevelCount).Select(LevelColour)) : Coloring.ToString();

        static int Level(int depth) => Math.Max(0, Math.Min(LevelCount - 1, depth));

        static void Make()
        {
            var look = Theme.Look;
            bool same = _fills != null && ReferenceEquals(_madeOf, look);
            for (int i = 0; i < LevelCount && same; i++) same = _madeFrom[i] == LevelColour(i);
            if (same) return;
            var fills = new Brush[LevelCount];
            var shares = new Brush[LevelCount];
            _madeFrom = new uint[LevelCount];
            _madeOf = look;
            for (int i = 0; i < LevelCount; i++)
            {
                var colour = Visuals.FromArgb(_madeFrom[i] = LevelColour(i));
                fills[i] = Frozen(colour);
                shares[i] = Frozen(Color.FromArgb((byte)(255 * Theme.BarShare(look, _madeFrom[i], 1 / 3.0)), colour.R, colour.G, colour.B));
            }
            _fills = fills;
            _shares = shares;
        }

        static Brush Frozen(Color colour)
        {
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            return brush;
        }

        /// <summary>Draws again the bars and the marks of files that are on screen under <paramref name="root"/> (their colours changed).</summary>
        public static void Repaint(DependencyObject root)
        {
            if (root == null) return;
            if (root is FolderShareBar || root is RowBar || root is ItemIcon)
            {
                foreach (var asked in root is RowBar ? new[] { RowBar.InkProperty, RowBar.ShareProperty, RowBar.WithinProperty } : Array.Empty<DependencyProperty>())
                    BindingOperations.GetBindingExpression(root, asked)?.UpdateTarget();   // its row works these out from the settings
                ((UIElement)root).InvalidateMeasure();
                ((UIElement)root).InvalidateVisual();
                return;
            }
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) Repaint(VisualTreeHelper.GetChild(root, i));
        }

        // ---- settings.ini

        // (one that was not picked is 0)
        internal static string Save(uint[] levels) => Array.TrueForAll(levels, c => c == 0) ? null :
            string.Join(",", levels.Select(c => (c & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture)));

        internal static uint[] Read(string text)
        {
            var levels = new uint[LevelCount];
            var parts = (text ?? "").Split(',');
            if (parts.Length != LevelCount) return levels;
            for (int i = 0; i < LevelCount; i++)
                if (parts[i] != "000000" && TreemapLighting.Colour(parts[i]) is var colour && colour != EarlierLevels[i]) levels[i] = colour;
            return levels;
        }
    }
}
