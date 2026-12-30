using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Spacetide.Core;

namespace Spacetide.UI
{
    public sealed partial class Settings
    {
        const string PreferenceFormat = TransferSettingsFile.PreferenceFormat;
        const string PresetPrefix = "TreemapPreset.";
        static readonly Lazy<HashSet<string>> PortableKeys = new Lazy<HashSet<string>>(PreferenceKeys);

        // Newly added settings stay local until deliberately included here. Even the variable keys are
        // limited to known chart, list and divider identifiers, never an arbitrary prefix from an .ini.
        static HashSet<string> PreferenceKeys()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "DisplayLanguage", "RegionalFormat", "StartPage", "PageOrder", "Keys", "KeyBar", "Simple", "Theme", "ThemeChosen", "DarkTheme", "LightTheme", "ThemePreset", "ColorBlind", "IconTheme",
                "SidebarIcons", "PagesAtSide", "KeepTasksOpen", "TasksHeight", "QueueRows", "SidebarWidth", "ClassicLayout", "UiScale", "Zoom", "ShowMemory", "MemoryAsShare", "PageIcons", "Movement", "Animations",
                "TaskAnimation", "ProgressStyle", "PasteTheme", "PasteBar", "PasteLookDark", "PasteLookLight", "LogicalSize", "DecimalUnits",
                "DisplayUnit", "DecimalPlaces", "FileDates", "PathsOnHover", "HideEmptyFolders", "TreeFreeSpace", "TreeUnaccounted",
                "TreeHardLinks", "ExploreMeasure", "ExploreColumns", "ExploreSort", "ExploreDescending", "ExploreDefaultSort", "ExploreKeepSort",
                "BarColoring", "WashAway", "RowBars", "FolderColors", "FolderIconColors", "AccentColor", "AccentColors", "SelectionColor", "SelectionColors", "ShallowColor", "ShallowColors", "DeepColor", "DeepColors", "Font", "LetterEdges", "TextColor", "ChartTextColor", "ButtonShape", "Corners", "ItemMarks", "RowRoom", "MovingCharts", "ShowNotes", "SearchSuggestions", "ExploreTreeVisible", "BarComparison", "FolderLevels", "BoldFolderPercent", "BarLevelColours",
                "Chart", "ChartOrder", "ExtraCharts", "ChartNames", "SunburstColorGrouping", "ExploreChartVisible",
                "ExploreChartPosition", "ExploreTreeWidth", "FolderMapLevels", "FolderMapFreeSpace",
                "Defaults", "TreemapTheme", "TreemapExtensions", "TreemapHeadings", "TreemapFreeSpace", "TreemapOtherSpace", "TreemapLegend",
                "TreemapHeightPercent", "TreemapGradient", "TreemapStrength", "TreemapColours", "TreemapPreset",
                "TreemapGlowLight", "TreemapCushionLight", "TreemapBrightness", "TreemapCushionHeight",
                "TreemapCushionFalloff", "TreemapGrid", "TreemapGridColour", "TreemapSelectionColour",
            };
            keys.UnionWith(PageChartKeys());
            keys.Add("Cols.panes");
            keys.Add("Cols.types.list");   // (which of its two lists)
            foreach (string list in new[] { "search", "log", "scans", "errors", "notifications" })   // (lists without a divider of their own)
            {
                keys.Add("Cols." + list);
                keys.Add("Cols." + list + ".columns");
            }
            foreach (var section in DividerSizes.Sections)
            {
                keys.Add("Divider." + section.Key);
                keys.Add("Cols." + section.Key);
                keys.Add("Cols." + section.Key + ".columns");   // (which it shows, in their order)
                keys.Add("PaneLayout." + section.Key + ".Order");
                keys.Add("PaneLayout." + section.Key + ".Sizes");
                keys.Add("PaneLayout.panes." + section.Key + ".Order");
            }
            for (int count = 1; count <= Charts.MostPanels + 1; count++)
            {
                keys.Add($"PaneLayout.Charts.{count}.Order");
                foreach (string grid in new[] { $"1x{count}", $"{count}x1", "2x2" })
                    keys.Add($"PaneLayout.Charts.{count}." + grid);
            }
            foreach (var chart in Charts.All)
            {
                foreach (string field in new[] { "ColorMode", "Theme", "Detail", "Colours", "Preset" })
                    keys.Add("Appearance." + chart.Kind + "." + field);
                foreach (ChartColoring coloring in Enum.GetValues(typeof(ChartColoring))) keys.Add("Appearance." + chart.Kind + ".Colours." + coloring);
                for (int pane = 0; pane <= Charts.MostPanels; pane++)
                    foreach (string field in new[] { "Labels", "Levels", "Coloring", "FreeSpace", "OtherSpace", "Legend" })
                        keys.Add($"ChartPane.{pane}.{chart.Kind}.{field}");
            }
            return keys;
        }

        static bool PaletteKey(string key) => key.StartsWith(PresetPrefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(key.Substring(PresetPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _);

        static bool PortableRule(KeyValuePair<string, string> pair) =>
            pair.Key.StartsWith(RenamePreset.Prefix, StringComparison.OrdinalIgnoreCase) &&
            RenamePreset.Read(pair.Value) is RenamePreset preset && !preset.LocalOnly &&
            preset.Key.Equals(pair.Key, StringComparison.OrdinalIgnoreCase) && preset.Value == pair.Value;

        // The portable file excludes path-like text. Keep the naming dialog open instead of
        // accepting a theme or chart preset that would disappear on the next launch.
        internal string PortablePresetProblem(string name) =>
            _portable != null && (name.Contains(":") || name.Contains("/") || name.Contains("\\"))
                ? Words.Get("Portable preferences") + " · " + Words.Get("Not allowed") + "   /   \\   :" : null;

        static Dictionary<string, string> Preferences(IEnumerable<KeyValuePair<string, string>> values, HashSet<string> keys)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] columns = { "name", "bar", "size", "disk", "logical", "totalPercent", "ofFolder", "files", "folders",
                "changed", "recent", "type", "app", "share", "totalShare", "parentShare" };
            foreach (var item in values)
            {
                string key = item.Key, value = item.Value;
                if (PortableRule(item)) { result[key] = value; continue; }
                if (!keys.Contains(key) && !PaletteKey(key) && ThemePreset.Read(item) == null) continue;
                // Chart palettes and themes have user-supplied names. Never carry a path or another settings line.
                if (value.Length > 4096 || value.Any(c => char.IsControl(c) || c == '\\' || c == '/')) continue;
                if (key.StartsWith("Cols.", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.Split(',').Any(part =>
                    {
                        int colon = part.IndexOf(':');
                        return colon < 1 || !part.Take(colon).All(c => char.IsLetterOrDigit(c) || c == '-' || c == '.') ||
                            !int.TryParse(part.Substring(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
                            width < ColumnFit.MinimumWidth || width > ColumnFit.MaximumWidth;
                    })) continue;
                }
                else if (value.Contains(":")) continue;
                if (key.StartsWith("PaneLayout.", StringComparison.OrdinalIgnoreCase) &&
                    value.Any(c => !char.IsDigit(c) && c != ',')) continue;
                if (key.Equals("DarkTheme", StringComparison.OrdinalIgnoreCase) || key.Equals("LightTheme", StringComparison.OrdinalIgnoreCase))
                {
                    bool light = key.Equals("LightTheme", StringComparison.OrdinalIgnoreCase);
                    if (value.Length > 0 && !UI.Theme.Looks(light).Any(p => p.Name.Equals(value, StringComparison.OrdinalIgnoreCase))) continue;
                }
                if (key.Equals("ExploreSort", StringComparison.OrdinalIgnoreCase) && !columns.Contains(value)) continue;
                if (key.Equals("ExploreColumns", StringComparison.OrdinalIgnoreCase) && value.Split(',').Any(c => !columns.Contains(c))) continue;
                result[key] = value;
            }
            return result;
        }

        string _portable;
        internal bool LoadedPortable { get; private set; }
        internal bool PortableUnavailable { get; private set; }
        internal bool PortableNoticeSeen;
        /// <summary>The pairs of SpaceTide copies (this one and the one File Explorer pastes with) for which the user
        /// answered "Keep the other copy": the question at the start is not asked again for them.</summary>
        internal string PasteCopyKept = "";
        /// <summary>The copy this newer one took Paste from just before it restarted as administrator: the window
        /// that follows says so once.</summary>
        internal string PasteTookOverFrom = "";
        internal static event Action PortableWriteFailed;

        static bool Travels(KeyValuePair<string, string> pair) =>
            PortableKeys.Value.Contains(pair.Key) || PaletteKey(pair.Key) || PortableRule(pair) || ThemePreset.Read(pair) != null;

        static Dictionary<string, string> ProfileValues(Dictionary<string, string> local, Dictionary<string, string> display)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (local != null)
                foreach (var pair in local)
                    if (display == null || !Travels(pair)) values[pair.Key] = pair.Value;
            if (display != null)
                foreach (var pair in display) values[pair.Key] = pair.Value;
            return values;
        }

        Dictionary<string, string> ReadPortable()
        {
            if (_portable == null) return null;
            var input = TransferSettingsFile.ReadPreferences(_portable);
            if (input == null)
            {
                if (LoadedPortable) throw new IOException(); // removed media or a file moved during this session
                return null;
            }
            var display = Preferences(input, PortableKeys.Value);
            if (!display.ContainsKey("Theme") || !display.ContainsKey("Chart") ||
                !display.ContainsKey("DisplayLanguage") || !display.ContainsKey("Simple")) throw new InvalidDataException();
            return display;
        }

        internal static Settings ReadProfile(string file, string portable)
        {
            var settings = Read(file);
            if (portable != null)
            {
                settings._portable = portable;
                try
                {
                    var display = settings.ReadPortable();
                    if (display != null)
                    {
                        var combined = ReadOnce(null, ProfileValues(settings._seenOnDisk, display));
                        if (!Enum.IsDefined(typeof(ThemeMode), combined.Theme) || !Enum.IsDefined(typeof(UiScaleMode), combined.UiScale) ||
                            double.IsNaN(combined.Zoom)) throw new InvalidDataException();
                        combined._portable = portable;
                        combined.LoadedPortable = true;
                        combined.PortableUnavailable = new FileInfo(portable).IsReadOnly;
                        settings = combined;
                    }
                }
                catch
                {
                    // Never replace an unsupported, unreadable or damaged preferences file with defaults.
                    settings.PortableUnavailable = true;
                }
            }
            settings._baseline = settings.Entries();
            return settings;
        }

        void WritePortable(Dictionary<string, string> display)
        {
            if (AppData.IsHeld(_portable) || PortableUnavailable) throw new IOException();
            display[PreferenceFormat] = "1";
            WriteValues(_portable, display);
            LoadedPortable = true;
        }

        // Letters of another encoding, as an editor may leave them, must not keep every later change from being saved.
        // The file as it was stays beside the new one.
        static Dictionary<string, string> ForMerge(string file)
        {
            try { return OnDisk(file); }
            catch (System.Text.DecoderFallbackException)
            {
                File.Copy(file, file + ".unreadable", true);
                return Lines(file);
            }
        }

        // Called inside the same lock as the helper's local update. Merge against the effective
        // profile, then put back the installed edition's own display choices unchanged.
        void SaveProfile(List<KeyValuePair<string, string>> ours)
        {
            var local = ForMerge(FilePath);
            Dictionary<string, string> display = null;
            if (_portable != null && !PortableUnavailable)
            {
                try { display = ReadPortable(); }
                catch { WarnPortable(); }
            }
            var latest = display == null ? local : ProfileValues(local, display);
            var merged = _baseline == null ? ours : Merge(ours, _baseline, _seenOnDisk, latest);
            if (_portable == null) WriteValues(FilePath, merged);
            else
            {
                var machine = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in merged)
                    if (!Travels(pair)) machine[pair.Key] = pair.Value;
                if (local != null)
                    foreach (var pair in local)
                    {
                        // A new portable preset can have the same name as a private rule on this PC.
                        // Keep the private version too. Never let a path-bearing edit replace an
                        // installed preset under the same key without the user seeing that preset.
                        if (Travels(pair))
                        {
                            if (machine.ContainsKey(pair.Key)) throw new IOException();
                            machine[pair.Key] = pair.Value;
                        }
                        else if (pair.Key.StartsWith(RenamePreset.Prefix, StringComparison.OrdinalIgnoreCase) &&
                            display != null && display.ContainsKey(pair.Key) && !machine.ContainsKey(pair.Key))
                            machine[pair.Key] = pair.Value;
                    }
                if (!PortableUnavailable)
                {
                    var changes = Preferences(merged, PortableKeys.Value);
                    if (display == null || display.Count != changes.Count ||
                        changes.Any(p => !display.TryGetValue(p.Key, out string v) || p.Value != v))
                    {
                        try { WritePortable(changes); }
                        catch { WarnPortable(); }
                    }
                }
                WriteValues(FilePath, machine);
            }
            _baseline = ours;
            _seenOnDisk = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in merged) _seenOnDisk[kv.Key] = kv.Value.Trim();

            void WarnPortable()
            {
                PortableUnavailable = true;
                if (this == Current) PortableWriteFailed?.Invoke();
            }
        }

        // A running window still uses its original language, resources and controls. Keep the imported values
        // on disk through later saves (including exit), unless the user changes a preference here after importing.
        Dictionary<string, (string Before, string After)> _imported;

        List<KeyValuePair<string, string>> EntriesForSave()
        {
            var ours = Entries();
            if (_imported == null) return ours;
            var values = ours.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
            foreach (var item in _imported.ToArray())
            {
                values.TryGetValue(item.Key, out var current);
                if (current != item.Value.Before) { _imported.Remove(item.Key); continue; }
                if (item.Value.After == null) values.Remove(item.Key);
                else values[item.Key] = item.Value.After;
            }
            return values.ToList();
        }

        internal void ExportPreferences(string file)
        {
            file = Path.GetFullPath(file);
            if (AppData.WritesHeld || AppData.IsHeld(file)) throw new IOException();
            // Never replace a full profile with the much smaller set of travelling preferences.
            if (file.Equals(FilePath, StringComparison.OrdinalIgnoreCase) ||
                (File.Exists(file) && (Path.GetFileName(file).Equals("settings.ini", StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0))) throw new InvalidDataException();
            var values = Preferences(EntriesForSave(), PortableKeys.Value);
            values[PreferenceFormat] = "1";
            WriteValues(file, values);
        }

        internal void ImportPreferences(string file)
        {
            if (Disabled || AppData.WritesHeld) throw new IOException();
            WaitForSave();
            var input = TransferSettingsFile.ReadPreferences(file, legacy: true);
            var keys = PortableKeys.Value;
            var accepted = Preferences(input, keys);
            bool complete = input.ContainsKey(PreferenceFormat);
            if (complete && (!accepted.ContainsKey("Theme") || !accepted.ContainsKey("Chart") ||
                !accepted.ContainsKey("DisplayLanguage") || !accepted.ContainsKey("Simple"))) throw new InvalidDataException();

            // Parse only the eligible entries, with the same validation and limits as a normal launch.
            if (accepted.Count == 0) throw new InvalidDataException();
            var imported = ReadOnce(null, accepted);
            if (!Enum.IsDefined(typeof(ThemeMode), imported.Theme) || !Enum.IsDefined(typeof(UiScaleMode), imported.UiScale) ||
                double.IsNaN(imported.Zoom)) throw new InvalidDataException();
            var normalized = Preferences(imported.Entries(), keys);
            if (!accepted.Any(p => normalized.TryGetValue(p.Key, out string v) &&
                v.Equals(p.Value, StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException();

            WriteLocked(() =>
            {
                var local = ProfileValues(ForMerge(FilePath), ReadPortable());
                var live = Entries().ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                var pending = _imported == null ? new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, (string, string)>(_imported, StringComparer.OrdinalIgnoreCase);

                void Stage(string key, string value)
                {
                    live.TryGetValue(key, out var before);
                    if (before == value) pending.Remove(key);
                    else pending[key] = (before, value);
                    if (value == null) local.Remove(key);
                    else local[key] = value;
                }

                // Exports represent all supported preferences, including defaults omitted by Entries.
                // A legacy settings.ini changes only options it actually contains.
                foreach (string key in keys)
                {
                    if (!complete && !accepted.ContainsKey(key)) continue;
                    normalized.TryGetValue(key, out string value);
                    Stage(key, value);
                }
                // Never overwrite a user's own named rule or theme with one from another PC.
                foreach (var pair in normalized)
                    if ((pair.Key.StartsWith(RenamePreset.Prefix, StringComparison.OrdinalIgnoreCase) || ThemePreset.Read(pair) != null) &&
                        !local.ContainsKey(pair.Key)) Stage(pair.Key, pair.Value);
                if (accepted.Keys.Any(PaletteKey))
                {
                    // Keep named palettes from this PC too. A matching name uses the imported colors.
                    foreach (string key in local.Keys.Where(PaletteKey).ToArray())
                    {
                        imported.Treemap.ReadPreset(local[key]);
                        Stage(key, null);
                    }
                    int index = 0;
                    foreach (string preset in imported.Treemap.SavedPresets) Stage(PresetPrefix + index++, preset);
                }
                if (_portable == null) WriteValues(FilePath, local);
                else
                {
                    // A partial legacy import must still produce a complete portable file.
                    var values = Preferences(ReadOnce(null, local).Entries(), keys);
                    WritePortable(values);
                }
                _imported = pending;
            });
        }
    }
}
