using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>Colour and icon helpers shared by the charts and lists.</summary>
    public static class Visuals
    {
        /// <summary>The theme's color of a text or an icon by its name: a picked row has some of them in a color of its own.</summary>
        public static readonly DependencyProperty InkProperty = DependencyProperty.RegisterAttached("Ink", typeof(string), typeof(Visuals),
            new PropertyMetadata(null, (d, e) =>
            {
                string ink = (string)e.NewValue ?? "Text";
                if (d is Shape or Controls.StateSign) ((FrameworkElement)d).SetResourceReference(d is Shape ? Shape.FillProperty : Controls.StateSign.InkProperty, ink);
                else if (d is FrameworkContentElement run) run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, OfWords(ink));
                else ((FrameworkElement)d).SetResourceReference(TextBlock.ForegroundProperty, OfWords(ink));
            }));

        /// <summary>The color of words that go with a sign: a warning's yellow is for its sign and its bar, never for letters.</summary>
        internal static string OfWords(string ink) => ink == "Warning" ? "Text" : ink;

        public static string GetInk(DependencyObject element) => (string)element.GetValue(InkProperty);
        public static void SetInk(DependencyObject element, string value) => element.SetValue(InkProperty, value);

        /// <summary>What lies over a button while the pointer is on it (ButtonBase in Theme.xaml).</summary>
        public static readonly DependencyProperty VeilProperty = DependencyProperty.RegisterAttached("Veil", typeof(System.Windows.Media.Brush), typeof(Visuals));

        public static System.Windows.Media.Brush GetVeil(DependencyObject element) => (System.Windows.Media.Brush)element.GetValue(VeilProperty);
        public static void SetVeil(DependencyObject element, System.Windows.Media.Brush value) => element.SetValue(VeilProperty, value);

        /// <summary>How far inside a choice of a switch its mark stands: clear of the frame round the switch (SegmentHost in Theme.xaml).</summary>
        public static readonly DependencyProperty MarkInsetProperty = DependencyProperty.RegisterAttached("MarkInset", typeof(Thickness), typeof(Visuals),
            new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.Inherits));

        public static Thickness GetMarkInset(DependencyObject element) => (Thickness)element.GetValue(MarkInsetProperty);
        public static void SetMarkInset(DependencyObject element, Thickness value) => element.SetValue(MarkInsetProperty, value);

        /// <summary>A text in several wordings, the longest one first and a '|' between them: it says the first one there is room for.</summary>
        public static readonly DependencyProperty WordingsProperty = DependencyProperty.RegisterAttached("Wordings", typeof(string), typeof(Visuals),
            new PropertyMetadata(null, (d, e) =>
            {
                var block = (TextBlock)d;
                block.SizeChanged -= ChooseWording;
                block.SizeChanged += ChooseWording;
                ChooseWording(block, null);
            }));

        public static string GetWordings(TextBlock block) => (string)block.GetValue(WordingsProperty);
        public static void SetWordings(TextBlock block, string value) => block.SetValue(WordingsProperty, value);

        static void ChooseWording(object sender, SizeChangedEventArgs e)
        {
            var block = (TextBlock)sender;
            var wordings = (GetWordings(block) ?? "").Split('|');
            double room = block.ActualWidth - block.Padding.Left - block.Padding.Right;
            block.Text = room <= 0 || wordings.Length == 1 ? wordings[0] : wordings.FirstOrDefault(text => WidthOf(block, text) <= room) ?? wordings.Last();
            // (one word that fits says more than a sentence cut in the middle)
            if (block.TemplatedParent is Controls.SearchBox { InList: true } && room > 0 && WidthOf(block, block.Text) > room) block.Text = Words.Get("Filter");
        }

        /// <summary>Something that had to be read first comes in softly instead of all at once.</summary>
        internal static void Arrives(UIElement part)
        {
            int time = Settings.Current.Moves(160);
            if (time > 0) part.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(time)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        }

        /// <summary>How wide a text is in the letters of this block.</summary>
        internal static double WidthOf(TextBlock block, string text) => string.IsNullOrEmpty(text) ? 0 :
            Reading.Drawn(text, new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, null,
                VisualTreeHelper.GetDpi(block).PixelsPerDip, TextOptions.GetTextFormattingMode(block)).Width;

        public static Color FromArgb(uint argb) =>
            Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

        public static uint PaletteColor(int index)
        {
            return PaletteColor(Theme.Branches, index);
        }

        internal static uint PaletteColor(uint[] colors, int index)
        {
            int slot = index % colors.Length;
            return colors[slot < 0 ? slot + colors.Length : slot];
        }

        /// <summary>Mixes a colour towards white (amount &gt; 0) or black (amount &lt; 0).</summary>
        public static uint Shade(uint argb, double amount)
        {
            double r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
            if (amount >= 0)
            {
                r += (255 - r) * amount;
                g += (255 - g) * amount;
                b += (255 - b) * amount;
            }
            else
            {
                r *= 1 + amount;
                g *= 1 + amount;
                b *= 1 + amount;
            }
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }

        public static uint Desaturate(uint argb, double amount)
        {
            double r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
            double l = 0.3 * r + 0.59 * g + 0.11 * b;
            r += (l - r) * amount;
            g += (l - g) * amount;
            b += (l - b) * amount;
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        }

        /// <summary>How much darker a folder is than files of its kind, and than files of its age.</summary>
        internal const double KindOfFolder = -0.18, AgeOfFolder = -0.15;

        /// <summary>Colour of a node for the given mode.  <paramref name="branch"/> is the index of its top-level ancestor;
        /// <paramref name="largest"/> and <paramref name="changed"/> say which file gives a folder its kind and which time its age,
        /// where not all that is in it counts.</summary>
        public static uint NodeColor(FileTree t, int id, ColorMode mode, int branch, int depth, long now, uint[] palette = null, int largest = -1, long changed = 0)
        {
            switch (mode)
            {
                case ColorMode.Type:
                {
                    int leaf = largest >= 0 ? largest : t.IsDir(id) ? t.LargestLeaf(id) : id;
                    var cat = FileTypes.Of(t, leaf);
                    if (cat == FileCategory.Folder) cat = FileCategory.Other;
                    uint c = ChartAppearance.CategoryColour(palette, cat);
                    return t.IsDir(id) ? Shade(c, KindOfFolder) : c;
                }
                case ColorMode.Age:
                {
                    int age = FileTypes.AgeBucket(changed != 0 ? changed : t.Modified[id], now);
                    uint c = palette == null ? Theme.Look.Ages[age] : palette[age];
                    return t.IsDir(id) ? Shade(c, AgeOfFolder) : c;
                }
                default:
                {
                    uint c = PaletteColor(palette ?? Theme.Branches, branch);
                    // deeper rings get lighter; on the light theme less so, or they would fade into the white card
                    c = depth == 0 ? c : Theme.IsLight ? Shade(c, Math.Min(0.22, depth * 0.055)) : Shade(c, Math.Min(0.32, depth * 0.075));
                    if (!t.IsDir(id)) c = Desaturate(Shade(c, -0.12), 0.30);
                    return c;
                }
            }
        }

        static Brush Frozen(uint argb)
        {
            var b = new SolidColorBrush(FromArgb(argb));
            b.Freeze();
            return b;
        }

        // the theme's own brushes: kept by icons on pages and in lists, they change colour with the theme
        public static Brush FolderBrush => Theme.Live("FolderIcon");
        public static Brush FileBrush => Theme.Live("FileIcon");
        public static Brush MetaBrush => Theme.Live("MetaIcon");

        /// <summary>There is nothing in the folder.  One of empty files or folders is not empty, and of one that cannot be read, or that
        /// a running scan has yet to read, nobody knows.</summary>
        internal static bool IsEmpty(FileTree tree, int folder) =>
            folder >= 0 && tree.ChildCount[folder] == 0 && tree.LiveSession == null && (tree.Flags[folder] & (NodeFlags.Denied | NodeFlags.Junction)) == 0;

        /// <summary>What a chart says where nothing takes any space.</summary>
        internal static string Nothing(FileTree tree, int folder) => Words.Get(IsEmpty(tree, folder) ? "Empty folder" : "Nothing to show here");

        static readonly Brush[] CategoryBrushes = new Brush[(int)FileCategory.Folder + 1];
        public static Brush CategoryBrush(FileCategory c) => CategoryBrushes[(int)c] ??= Frozen(Theme.Look.Of(c));
        internal static void ThemeChanged() => Array.Clear(CategoryBrushes, 0, CategoryBrushes.Length);

        public static Geometry Icon(string key) => IconThemes.Live(key);
    }
}
