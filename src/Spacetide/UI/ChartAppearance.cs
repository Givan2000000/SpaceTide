using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    internal enum ChartTheme { Prism, Lagoon, Ember, Custom, Original, Classic, Tide, Rainbow, Pastel, Sandstone, Meadow, Aurora, Slate, Autumn, Vivid, Contrast }
    internal enum ChartColoring { Items, FileTypes, Activity, Extensions, Folders, Files, Change }
    /// <summary>Fade: a tile is one tone, bright at the top left of its folder and deep at the bottom right.</summary>
    internal enum TileGradient { Glow, Cushion, Flat, Fade }
    internal enum GradientStrength { Soft, Medium, Strong }

    internal sealed class ChartAppearance
    {
        // The kinds of files in the theme's colors, as every list and icon shows them; the last color is for what has none.
        static uint[] Tide => UI.Theme.Look.Kinds;
        static readonly uint[] Prism = {
            0xFF00D8E8, 0xFFFF197F, 0xFFFFAE0A, 0xFF883EFF, 0xFF13DE68, 0xFF128EFF,
            0xFFFB5737, 0xFFC5EC25, 0xFFED15F5, 0xFF738BAA, 0xFFFFD939, 0xFF77748F };
        static readonly uint[] Lagoon = {
            0xFF00CFB5, 0xFF347BFF, 0xFF99E847, 0xFF675BEB, 0xFF20C9FF, 0xFF00AA73,
            0xFF94D6FF, 0xFF1888AD, 0xFF60E2A0, 0xFF4077B6, 0xFFCBEB8B, 0xFF4E9CBB };
        static readonly uint[] Ember = {
            0xFFFF6235, 0xFFFFC025, 0xFFDB397E, 0xFFB958FC, 0xFFFF9461, 0xFFE14C37,
            0xFFFFDE72, 0xFF9F45B1, 0xFFF17B9A, 0xFFFF9228, 0xFFD86B48, 0xFFBD4171 };
        // Any two colors of a set below are told apart, also by color-blind eyes (the fixtures measure it).
        static readonly uint[] Rainbow = {
            0xFF008AE6, 0xFFDC3206, 0xFFF0D14D, 0xFF7840C8, 0xFFEB8502, 0xFF19B95D,
            0xFF43C2CE, 0xFFCE4DB5, 0xFF18866F, 0xFF7B848F, 0xFFE9F3AD, 0xFF4C546C };
        static readonly uint[] Pastel = {
            0xFF879EE0, 0xFFDB8F76, 0xFFDEC98E, 0xFFBFB0F0, 0xFFFBCBEE, 0xFF98E7B9,
            0xFF7DCED0, 0xFFB66391, 0xFF60B6A0, 0xFF8A949F, 0xFFFFE8D7, 0xFF666376 };
        static readonly uint[] Sandstone = {
            0xFF4B6C9F, 0xFFD98E40, 0xFF8AC8DD, 0xFF80493A, 0xFFE1BD7F, 0xFF9EB575,
            0xFF135171, 0xFFB2523A, 0xFF4A8F91, 0xFF9E978A, 0xFFF1E2BE, 0xFF3D322B };
        static readonly uint[] Meadow = {
            0xFF12718B, 0xFFE8823D, 0xFFECE16B, 0xFF1C5F3A, 0xFFE68EBD, 0xFF8DCB4D,
            0xFF319F90, 0xFFAA5830, 0xFF83D4B7, 0xFF788270, 0xFFEDF4C6, 0xFF2D4035 };
        static readonly uint[] Aurora = {
            0xFF2051AF, 0xFFE955A6, 0xFF54ECC4, 0xFF8349D1, 0xFFEBAFF0, 0xFF07CCCC,
            0xFF1883CA, 0xFF843378, 0xFF04BB85, 0xFF808AA3, 0xFFBEF8F0, 0xFF383052 };
        static readonly uint[] Slate = {
            0xFF244E6D, 0xFF9D6254, 0xFFA7D4EF, 0xFF5F5580, 0xFFD0AAC8, 0xFFBDC692,
            0xFF5A9299, 0xFF6A354B, 0xFF86B49C, 0xFF6B7176, 0xFFE9E4C6, 0xFF283039 };
        static readonly uint[] Autumn = {
            0xFF277189, 0xFFD14241, 0xFFE8CE39, 0xFF842E47, 0xFFF9A760, 0xFFA2942E,
            0xFF419491, 0xFFA14C72, 0xFFB2D39E, 0xFF8D7B6D, 0xFFF4E3AF, 0xFF4D3629 };
        static readonly uint[] Vivid = {
            0xFF0061D9, 0xFFE44300, 0xFFFFD11F, 0xFF8003BD, 0xFFFE8A1A, 0xFF0DCD7E,
            0xFF7ADBFF, 0xFFF01FAE, 0xFF0C946E, 0xFF999999, 0xFFE1F584, 0xFF454545 };
        // Eleven ranked extension colors and a neutral slot for files without an extension.
        static readonly uint[] Classic = {
            0xFF6565FF, 0xFFFF6565, 0xFF65FF65, 0xFFE5E500, 0xFF00E5E5, 0xFFE500E5,
            0xFFFFC10A, 0xFF2C9EFF, 0xFFFF2C9E, 0xFF9EFF2C, 0xFFC10AFF, 0xFF999999 };
        internal const uint ClassicFree = 0xFF656565, ClassicOther = 0xFFFFFF99;

        readonly ChartKind _kind;
        public ChartAppearance()
        {
            _kind = ChartKind.Treemap;
            LikeTreemap();
            _presets = new SortedDictionary<string, uint[]>(StringComparer.OrdinalIgnoreCase);
        }

        /// <param name="usual">Its colors in the theme on show, where they are others than those every chart has.</param>
        /// <param name="fit">What becomes of a set of colors in it.</param>
        public ChartAppearance(ChartKind kind, ChartAppearance library, Func<ChartColoring, uint[]> usual = null, Func<uint[], uint[]> fit = null)
        {
            _kind = kind;
            (_usual, _fit) = (usual, fit);
            Detail = DefaultDetail;
            _presets = library._presets;
            if (kind == ChartKind.Treemap) LikeTreemap();
            else Theme = ChartTheme.Original;
        }

        void LikeTreemap()
        {
            Theme = ChartTheme.Tide;
            Gradient = TileGradient.Fade;
            Mode = ColorMode.Type;
            Light = new TreemapLighting();
        }

        readonly Func<ChartColoring, uint[]> _usual;
        readonly Func<uint[], uint[]> _fit;

        /// <summary>Of a treemap: how its tiles are lit, and whether the folders' names stand in lines of their own and the rest of the drive is on it.</summary>
        internal TreemapLighting Light { get; private set; }
        internal bool Headings = true, FreeSpace, OtherSpace;

        /// <summary>Another text whenever a treemap is to be drawn another way.</summary>
        internal string LookNow => string.Join("|", Coloring, ColoursNow, Gradient, Strength, Light.Pad(Gradient), Light.Brightness, Light.Height, Light.Falloff,
            Light.Grid, Light.GridColour, Light.SelectionColour, Headings, FreeSpace, OtherSpace);

        /// <summary>The colors, the shading and the parts of another treemap; what the colors stand for stays.</summary>
        /// <param name="byMode">It has a coloring the other does not have, which keeps the colors of the theme.</param>
        internal void TakeLook(ChartAppearance other, bool byMode)
        {
            if (!byMode) (_theme, _preset, _custom) = (other._theme, other._preset, (uint[])other._custom?.Clone());
            for (int i = 0; i < _own.Length; i++)
                _own[i] = (uint[])(byMode && other.ThemeFor((ChartColoring)i) != other.DefaultTheme ? i == (int)ChartColoring.Change ? null : other.ColoursFor((ChartColoring)i) : other._own[i])?.Clone();
            (Gradient, Strength, Light) = (other.Gradient, other.Strength, other.Light.Copy());
            (Headings, FreeSpace, OtherSpace) = (other.Headings, other.FreeSpace, other.OtherSpace);
        }

        internal int DefaultDetail => _kind is ChartKind.Pie or ChartKind.Pie3D ? 0 : 1;
        public int Detail = 1;
        /// <summary>How many rings a sunburst has at this detail.</summary>
        internal int Rings => Detail == 0 ? 3 : Detail == 2 ? SunburstChart.LevelCount : 5;
        public ColorMode Mode;
        /// <summary>What the colors stand for in the folder mode: each item, or what else the chart offers there.</summary>
        internal ChartColoring Items;
        internal ChartColoring Coloring => Mode == ColorMode.Type ? ChartColoring.FileTypes : Mode == ColorMode.Age ? ChartColoring.Activity : Items;
        /// <summary>The theme as it shows in the chosen color mode.  Choosing one is for the whole chart, except the modes with colors of their own.</summary>
        public ChartTheme Theme
        {
            get => ThemeFor(Coloring);
            set
            {
                _theme = value;
                _own[(int)Coloring] = null;
            }
        }
        internal ChartTheme ThemeFor(ChartColoring coloring) => _own[(int)coloring] != null ? ChartTheme.Custom : _theme;
        ChartTheme DefaultTheme => _kind == ChartKind.Treemap ? ChartTheme.Tide : ChartTheme.Original;
        ChartTheme _theme;
        public TileGradient Gradient;
        public GradientStrength Strength = GradientStrength.Strong;
        uint[] _custom;   // the colors of the chosen preset
        // The same twelve colors are folders in one mode and kinds of files or ages in another: those changed by hand stay with their mode.
        readonly uint[][] _own = new uint[Enum.GetValues(typeof(ChartColoring)).Length][];
        readonly SortedDictionary<string, uint[]> _presets;
        public IEnumerable<string> PresetNames => _presets.Keys;
        string _preset;
        public string SelectedPreset => _own[(int)Coloring] == null ? _preset : null;
        public const int PresetNameLimit = 60;
        public uint[] Colours => ColoursFor(Coloring);
        internal uint[] ColoursFor(ChartColoring coloring) => _own[(int)coloring] ?? ColoursOf(_theme, coloring);
        /// <summary>Its colors were changed one by one.</summary>
        internal bool ByHand => _own[(int)Coloring] != null;

        internal uint[] ColoursOf(ChartTheme theme) => ColoursOf(theme, Coloring);
        uint[] ColoursOf(ChartTheme theme, ChartColoring coloring) => theme == DefaultTheme && _usual?.Invoke(coloring) is { } usual ? usual :
            _fit == null || theme == ChartTheme.Custom ? SetOf(theme, ModeFor(coloring)) : _fit(SetOf(theme, ModeFor(coloring)));

        uint[] SetOf(ChartTheme theme, ColorMode mode) => theme switch
        {
            ChartTheme.Original => OriginalColours(mode),
            ChartTheme.Tide => Tide,
            ChartTheme.Lagoon => Lagoon,
            ChartTheme.Ember => Ember,
            ChartTheme.Classic => Classic,
            ChartTheme.Rainbow => Rainbow,
            ChartTheme.Pastel => Pastel,
            ChartTheme.Sandstone => Sandstone,
            ChartTheme.Meadow => Meadow,
            ChartTheme.Aurora => Aurora,
            ChartTheme.Slate => Slate,
            ChartTheme.Contrast => Hues.Safe,
            ChartTheme.Autumn => Autumn,
            ChartTheme.Vivid => Vivid,
            ChartTheme.Custom when _custom != null => _custom,
            _ => Prism,
        };

        // The first sets give their own colors to the ages too; with the others a treemap shows them from red for today to deep blue.
        bool AgesOfLook => _kind == ChartKind.Treemap && !(ThemeFor(ChartColoring.Activity) is ChartTheme.Lagoon or ChartTheme.Ember or ChartTheme.Classic or ChartTheme.Custom);

        /// <summary>The colors are those of the app's theme, and change with it.</summary>
        internal bool OfLook => Theme == ChartTheme.Tide || Theme == ChartTheme.Original && _kind != ChartKind.FolderMap;

        /// <summary>Other colors than it comes with were chosen for it.</summary>
        internal bool Chosen => !OfLook && Theme != DefaultTheme;

        public uint[] EditorColours => Mode == ColorMode.Age && AgesOfLook ? PrismAge : Colours;

        static uint[] PrismAge => AgeColours((uint[])Prism.Clone());
        static uint[] AgeColours(uint[] colors)
        {
            for (int i = 0; i < FileTypes.AgeBucketNames.Length; i++) colors[i] = UI.Theme.Look.Ages[i];
            return colors;
        }
        public uint AgeColour(int bucket) => AgesOfLook ? UI.Theme.Look.Ages[bucket] : ColoursFor(ChartColoring.Activity)[bucket];

        // Indexed by FileCategory. The first palette keeps the established file-type hues in the chart key.
        static readonly int[] FileSlots = { 11, 1, 2, 4, 5, 3, 0, 10, 8, 9, 11 };
        internal static int Slot(FileCategory category) => FileSlots[(int)category];
        public uint TypeColour(FileCategory category) => ColoursFor(ChartColoring.FileTypes)[Slot(category)];

        // Only the editor needs a twelve-slot snapshot of the native colors. Renderers keep their
        // original color mapping while Original is selected, including changes of app theme.
        uint[] OriginalColours(ColorMode mode)
        {
            var colors = (uint[])UI.Theme.Branches.Clone();
            if (_kind == ChartKind.FolderMap)
                for (int i = 0; i < FolderMapChart.LevelCount; i++) colors[i] = FolderMapChart.LevelColor(i);
            else if (mode == ColorMode.Type)
                foreach (var category in FileTypes.All) colors[Slot(category)] = UI.Theme.Look.Of(category);
            else if (mode == ColorMode.Age) return AgeColours(colors);
            return colors;
        }

        public uint[] RenderPalette => RenderPaletteFor(Coloring);
        internal uint[] RenderPaletteFor(ChartColoring coloring) => ThemeFor(coloring) == ChartTheme.Original ? null : ColoursFor(coloring);
        public static uint CategoryColour(uint[] palette, FileCategory category) =>
            palette == null ? UI.Theme.Look.Of(category) : palette[Slot(category)];

        public static string SlotName(int slot, Func<string, string> say)
        {
            int category = Array.IndexOf(FileSlots, slot);
            return string.Format(say("Palette color {0}"), slot + 1) + (category < 0 ? "" : " / " + say(FileTypes.ShortName((FileCategory)category)));
        }

        public void SelectTheme(ChartTheme value)
        {
            if (value == ChartTheme.Custom)
            {
                _own[(int)Coloring] ??= (uint[])EditorColours.Clone();
                return;
            }
            Theme = value;
            _custom = null;
            _preset = null;
        }

        public void SetColour(int slot, uint argb)
        {
            SelectTheme(ChartTheme.Custom);
            _own[(int)Coloring][slot] = argb;
        }

        internal static ColorMode ModeFor(ChartColoring coloring) => coloring == ChartColoring.FileTypes ? ColorMode.Type :
            coloring == ChartColoring.Activity ? ColorMode.Age : ColorMode.Folder;

        internal void ApplyTo(IFolderChart chart, ChartDisplay display = default)
        {
            var coloring = display.Coloring ?? Coloring;
            chart.Mode = ModeFor(coloring);
            if (display.Labels is bool labels) chart.ShowNames = labels;
            if (chart is SunburstChart rings)
            {
                rings.Palette = RenderPaletteFor(coloring);
                bool pie = _kind is ChartKind.Pie or ChartKind.Pie3D;
                rings.Raised = _kind == ChartKind.Pie3D;
                rings.PieOpening = pie ? Detail == 0 ? 0 : Detail == 1 ? 0.32 : 0.6 : (double?)null;
                rings.MaxDepth = pie ? 1 : display.Levels > 0 ? display.Levels : Rings;
                rings.GroupingOverride = pie ? SunburstGrouping.Items : display.Coloring switch
                {
                    ChartColoring.Folders => SunburstGrouping.Folders,
                    ChartColoring.Files => SunburstGrouping.Files,
                    null => (SunburstGrouping?)null,
                    _ => SunburstGrouping.Items,
                };
            }
            else if (chart is TreemapChart map)
            {
                map.MaxDepth = display.Levels > 0 ? display.Levels - 1 : TreemapChart.DefaultDepth;
                map.ExtensionsOverride = display.Coloring.HasValue ? display.Coloring == ChartColoring.Extensions : map.Chart == ChartKind.Treemap ? null : false;
                map.FreeSpaceOverride = display.FreeSpace;
                map.OtherSpaceOverride = display.OtherSpace;
            }
            else if (chart is CellChart cells)
            {
                cells.Palette = RenderPaletteFor(coloring);
                cells.Detail = Detail;
                if (cells is IcicleChart icicle) icicle.LevelsOverride = display.Levels;
                if (cells is FolderMapChart folders)
                {
                    folders.LevelsOverride = display.Levels;
                    folders.FreeSpaceOverride = display.FreeSpace;
                    folders.ClassicSpace = ThemeFor(coloring) == ChartTheme.Classic;
                }
            }
            chart.Refresh();
        }

        internal static bool ValidPresetName(string name) =>
            name.Length > 0 && name.Length <= PresetNameLimit && !name.Any(char.IsControl);

        public string SavePreset(string name)
        {
            name = name.Trim();
            if (!ValidPresetName(name)) return string.Format(Words.Get("Enter a preset name of 1 to {0} characters."), PresetNameLimit);
            if (_presets.ContainsKey(name)) return Words.Get("A preset with that name already exists.");
            _presets.Add(name, (uint[])EditorColours.Clone());
            SelectPreset(name);
            return null;
        }

        public void SelectPreset(string name)
        {
            if (!_presets.TryGetValue(name, out var colours)) return;
            _custom = (uint[])colours.Clone();
            Theme = ChartTheme.Custom;
            _preset = name;
        }

        internal bool RemovePreset(string name) => _presets.Remove(name);

        internal bool ResetDeletedPreset(string name)
        {
            if (!string.Equals(_preset, name, StringComparison.OrdinalIgnoreCase)) return false;
            _theme = DefaultTheme;
            _custom = null;
            _preset = null;
            return true;
        }

        public void ImportPreviousCustom()
        {
            // Older versions kept one edited palette even when a built-in theme was selected.
            if (_presets.Count == 0 && _custom != null && !_custom.SequenceEqual(Prism) && !_custom.SequenceEqual(Lagoon) && !_custom.SequenceEqual(Ember))
                _presets.Add("Previous Custom", (uint[])_custom.Clone());
        }

        public void KeepPresetsFrom(ChartAppearance old)
        {
            foreach (var preset in old._presets) _presets.Add(preset.Key, preset.Value);
        }

        public IEnumerable<string> SavedPresets => _presets.Select(p => FormatColours(p.Value) + "|" + p.Key);

        public void ReadPreset(string text)
        {
            int separator = text.IndexOf('|');
            if (separator < 0) return;
            string name = text.Substring(separator + 1).Trim();
            if (!ValidPresetName(name) || _presets.ContainsKey(name)) return;
            var colours = ParseColours(text.Substring(0, separator));
            if (colours != null) _presets.Add(name, colours);
        }

        static string FormatColours(uint[] colours) =>
            string.Join(",", colours.Select(c => (c & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture)));

        static string Saved(uint[] colours) => colours == null ? "" : FormatColours(colours);
        public string SavedColours => Saved(_own[(int)Coloring] ?? _custom);
        public void ReadColours(string text) => _custom = ParseColours(text);
        internal ChartTheme SavedTheme => _theme;
        internal string SavedPreset => _preset;

        /// <summary>The colors changed by hand, with the mode they belong to.</summary>
        internal IEnumerable<KeyValuePair<string, string>> OwnColours
        {
            get
            {
                for (int i = 0; i < _own.Length; i++)
                    if (_own[i] != null) yield return new KeyValuePair<string, string>("Colours." + (ChartColoring)i, FormatColours(_own[i]));
            }
        }

        internal void ReadOwnColours(Func<string, string> get)
        {
            // Earlier versions had one palette for all modes: it stays with the mode it was last seen in.
            if (_theme == ChartTheme.Custom && _preset == null)
            {
                _own[(int)Coloring] = _custom;
                _theme = DefaultTheme;
                _custom = null;
            }
            for (int i = 0; i < _own.Length; i++)
                if (get("Colours." + (ChartColoring)i) is string text && ParseColours(text) is uint[] colours) _own[i] = colours;
        }

        /// <summary>Another text whenever the colors change in any mode.</summary>
        internal string ColoursNow => _theme + "|" + Saved(_custom) + "|" + string.Join("|", _own.Select(Saved));

        static uint[] ParseColours(string text)
        {
            var parts = text.Split(',');
            if (parts.Length != Prism.Length) return null;
            var colours = new uint[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length != 6 || !uint.TryParse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb)) return null;
                colours[i] = 0xFF000000 | rgb;
            }
            return colours;
        }
    }
}
