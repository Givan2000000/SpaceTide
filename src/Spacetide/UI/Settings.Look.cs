using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>How the size of an item is shown in its row: a bar behind the whole row, a line under it, stripes, a bar in a
    /// column of its own, or not at all.</summary>
    internal enum RowBars { Behind, Line, Stripes, Column, None }

    /// <summary>What stands before the name of a file or a folder.</summary>
    internal enum ItemMarks { Icons, Badges, Tiles, Dots, Diamonds, None }

    /// <summary>How much room the rows of a list have.</summary>
    internal enum RowRoom { Standard, Compact, Roomy }

    /// <summary>How letters are drawn: as Windows does and the size of the window asks for, on whole pixels with colored edges,
    /// or in their exact shapes with gray edges.</summary>
    internal enum LetterEdges { Automatic, Sharp, Smooth }

    // A preset is a snapshot. Removing a swatch or changing the active colors never edits a saved theme.
    internal sealed class ThemePreset
    {
        internal const string Prefix = "ThemePreset.";
        internal readonly string Name, Key, Value;
        readonly ThemeMode _mode;
        readonly string _dark, _light;
        readonly uint _accent, _pick, _shallow, _deep;
        readonly int _shape, _corner;
        readonly bool _colorBlind;

        internal ThemePreset(string name, Settings s) : this(name, s.Theme, Theme.Find(false, s.DarkTheme).Name,
            Theme.Find(true, s.LightTheme).Name, s.OwnAccent, s.OwnPick, s.OwnShallow, s.OwnDeep, s.OwnShape, s.OwnCorner, s.ColorBlind) { }

        ThemePreset(string name, ThemeMode mode, string dark, string light, uint accent, uint pick, uint shallow, uint deep, int shape, int corner, bool colorBlind)
        {
            Name = name;
            _mode = mode;
            _dark = dark;
            _light = light;
            _accent = accent;
            _pick = pick;
            _shallow = shallow;
            _deep = deep;
            _shape = shape;
            _corner = corner;
            _colorBlind = colorBlind;
            // A stable key lets two windows save different names independently, as for Rename presets.
            Key = Prefix + BitConverter.ToString(Encoding.UTF8.GetBytes(name.ToUpperInvariant()));
            Value = FormattableString.Invariant($"{mode}|{dark}|{light}|{accent:X8}|{pick:X8}|{shape}|{corner}|{colorBlind}|{name}");
            // Keep the original format for unmodified waves. Names can themselves contain the separator.
            if (shallow != 0 || deep != 0) Value = $"v2|{shallow:X8}|{deep:X8}|" + Value;
        }

        internal static ThemePreset Read(KeyValuePair<string, string> pair)
        {
            if (!pair.Key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || pair.Value.Length > 512) return null;

            bool Color(string text, out uint value) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) &&
                (value == 0 || value >> 24 == 255);
            uint shallow = 0, deep = 0;
            string value = pair.Value;
            if (value.StartsWith("v2|", StringComparison.Ordinal))
            {
                var fields = value.Split(new[] { '|' }, 4);
                if (fields.Length != 4 || !Color(fields[1], out shallow) || !Color(fields[2], out deep)) return null;
                value = fields[3];
            }
            string[] p = value.Split(new[] { '|' }, 9);
            if (p.Length != 9 || !ChartAppearance.ValidPresetName(p[8]) || p[8] != p[8].Trim() ||
                !Enum.TryParse(p[0], out ThemeMode mode) || !Enum.IsDefined(typeof(ThemeMode), mode) ||
                Theme.Find(false, p[1]).Name != p[1] || Theme.Find(true, p[2]).Name != p[2] ||
                !Color(p[3], out uint accent) || !Color(p[4], out uint pick) ||
                !int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int shape) ||
                shape != -1 && !Enum.IsDefined(typeof(ButtonShape), shape) ||
                !int.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int corner) || corner < -1 || corner > 14 ||
                !bool.TryParse(p[7], out bool colorBlind)) return null;
            var preset = new ThemePreset(p[8], mode, p[1], p[2], accent, pick, shallow, deep, shape, corner, colorBlind);
            return pair.Key.Equals(preset.Key, StringComparison.OrdinalIgnoreCase) && pair.Value == preset.Value ? preset : null;
        }

        internal bool Matches(Settings s) => s.Theme == _mode && s.OwnAccent == _accent && s.OwnPick == _pick &&
            s.OwnShallow == _shallow && s.OwnDeep == _deep &&
            s.OwnShape == _shape && s.OwnCorner == _corner && s.ColorBlind == _colorBlind &&
            Theme.Find(false, s.DarkTheme).Name == _dark && Theme.Find(true, s.LightTheme).Name == _light;

        internal void Apply(Settings s)
        {
            s.Theme = _mode;
            s.ThemeChosen = true;
            s.DarkTheme = _dark;
            s.LightTheme = _light;
            s.OwnAccent = _accent;
            s.OwnPick = _pick;
            s.OwnShallow = _shallow;
            s.OwnDeep = _deep;
            s.OwnShape = _shape;
            s.OwnCorner = _corner;
            s.ColorBlind = _colorBlind;
        }
    }

    /// <summary>What someone changed about the theme in use, whichever it is.</summary>
    public sealed partial class Settings
    {
        /// <summary>0: the color the theme has.</summary>
        internal uint OwnAccent, OwnPick, OwnShallow, OwnDeep;
        /// <summary>The colors somebody added to the ones offered for each, by the name of the setting; the newest last.</summary>
        internal readonly Dictionary<string, uint[]> AddedColors = new Dictionary<string, uint[]>();
        /// <summary>Less than 0: as the theme has it.</summary>
        internal int OwnShape = -1, OwnCorner = -1;
        /// <summary>Files, charts and signs in colors that every eye tells apart.</summary>
        internal bool ColorBlind;
        internal bool OwnLook => OwnAccent != 0 || OwnPick != 0 || OwnShallow != 0 || OwnDeep != 0 || OwnShape >= 0 || OwnCorner >= 0;

        /// <summary>The font of the window; empty: the usual one.</summary>
        internal string Font = "";
        internal LetterEdges LetterEdges;
        /// <summary>One color for the words of the window, and one for those on the boxes of charts; 0: the theme's, and black or
        /// white by the color of each box.</summary>
        internal uint OwnText, OwnChartText;

        internal RowBars RowBars;
        internal ItemMarks ItemMarks;
        internal RowRoom RowRoom;
        /// <summary>The charts of a page move while something works.</summary>
        internal bool MovingCharts = true;
        /// <summary>What Cleanup deletes is washed away in its card.</summary>
        internal bool WashAway = true;

        internal readonly SortedDictionary<string, ThemePreset> ThemePresets = new SortedDictionary<string, ThemePreset>(StringComparer.OrdinalIgnoreCase);
        string _chosenTheme;
        internal string SelectedThemePreset => _chosenTheme != null && ThemePresets.TryGetValue(_chosenTheme, out var preset) && preset.Matches(this)
            ? preset.Name : null;

        internal string SaveThemePreset(string name)
        {
            name = name.Trim();
            if (!ChartAppearance.ValidPresetName(name)) return string.Format(Words.Get("Enter a preset name of 1 to {0} characters."), ChartAppearance.PresetNameLimit);
            if (ThemePresets.ContainsKey(name)) return Words.Get("A preset with that name already exists.");
            ThemePresets.Add(name, new ThemePreset(name, this));
            _chosenTheme = name;
            return null;
        }

        internal void SelectThemePreset(string name)
        {
            if (!ThemePresets.TryGetValue(name, out var preset)) return;
            preset.Apply(this);
            _chosenTheme = preset.Name;
        }

        internal const int MostAdded = 8;
        internal static readonly string[] ColorRows = { "AccentColor", "SelectionColor", "ShallowColor", "DeepColor" };

        void ReadLook(Dictionary<string, string> map)
        {
            uint Color(string key) => map.TryGetValue(key, out string text) ? TreemapLighting.Colour(text) : 0;
            int Number(string key, int most) => Int(map, key, -1) is int n && n >= 0 && n <= most ? n : -1;
            map.TryGetValue("ThemePreset", out _chosenTheme);
            OwnAccent = Color("AccentColor");
            OwnPick = Color("SelectionColor");
            OwnShallow = Color("ShallowColor");
            OwnDeep = Color("DeepColor");
            foreach (string key in ColorRows)
                if (map.TryGetValue(key + "s", out string added))
                    AddedColors[key] = added.Split(',').Select(TreemapLighting.Colour).Where(c => c != 0)
                        .Reverse().Distinct().Take(MostAdded).Reverse().ToArray();
            OwnShape = Number("ButtonShape", Enum.GetValues(typeof(ButtonShape)).Length - 1);
            OwnCorner = Number("Corners", 14);
            ColorBlind = Bool(map, "ColorBlind", false);
            Font = map.TryGetValue("Font", out string font) && Array.IndexOf(Reading.Fonts, font) >= 0 ? font : "";
            LetterEdges = Choice(map, "LetterEdges", LetterEdges.Automatic);
            OwnText = Color("TextColor");
            OwnChartText = Color("ChartTextColor");
            RowBars = Choice(map, "RowBars", RowBars.Behind);
            ItemMarks = Choice(map, "ItemMarks", ItemMarks.Icons);
            RowRoom = Choice(map, "RowRoom", RowRoom.Standard);
            MovingCharts = Bool(map, "MovingCharts", true);
            WashAway = Bool(map, "WashAway", true);
        }

        void WriteLook(Action<string, object> w)
        {
            void Color(string key, uint argb)
            {
                if (argb != 0) w(key, (argb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture));
            }
            foreach (var preset in ThemePresets.Values) w(preset.Key, preset.Value);
            if (SelectedThemePreset is string name) w("ThemePreset", name);
            Color("AccentColor", OwnAccent);
            Color("SelectionColor", OwnPick);
            Color("ShallowColor", OwnShallow);
            Color("DeepColor", OwnDeep);
            foreach (var row in AddedColors)
                if (row.Value.Length > 0) w(row.Key + "s", string.Join(",", Array.ConvertAll(row.Value, color => (color & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture))));
            if (OwnShape >= 0) w("ButtonShape", OwnShape);
            if (OwnCorner >= 0) w("Corners", OwnCorner);
            if (ColorBlind) w("ColorBlind", true);
            if (Font.Length > 0) w("Font", Font);
            if (LetterEdges != LetterEdges.Automatic) w("LetterEdges", LetterEdges);
            Color("TextColor", OwnText);
            Color("ChartTextColor", OwnChartText);
            w("RowBars", RowBars);
            if (ItemMarks != ItemMarks.Icons) w("ItemMarks", ItemMarks);
            if (RowRoom != RowRoom.Standard) w("RowRoom", RowRoom);
            if (!MovingCharts) w("MovingCharts", false);
            if (!WashAway) w("WashAway", false);
        }
    }
}
