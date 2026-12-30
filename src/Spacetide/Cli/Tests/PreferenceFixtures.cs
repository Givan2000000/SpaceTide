using System;
using System.IO;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI;
using Spacetide.UI.Controls;

namespace Spacetide.Cli
{
    static class PreferenceFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            string original = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            bool disabled = Settings.Disabled;
            string local = Path.Combine(dir, "settings.ini"), file = Path.Combine(dir, "preferences.ini");
            string legacy = Path.Combine(dir, "previous.ini"), invalid = Path.Combine(dir, "invalid.ini");
            bool Refused(Action work)
            {
                try { work(); return false; }
                catch (IOException) { return true; }
                catch (InvalidDataException) { return true; }
            }

            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            Settings.Disabled = false;
            try
            {
                var source = new Settings
                {
                    DisplayLanguage = "es", Theme = ThemeMode.Light, ThemeChosen = true, Chart = ChartKind.Sunburst,
                    Simple = true, DecimalPlaces = 2, DecimalUnits = true, FileDates = FileDateStyle.Time,
                    PasteTheme = TransferTheme.Dark, PasteBar = TransferBar.Chomper, ExploreSort = "changed", ExploreDefaultSort = "files", ExploreKeepSort = true,
                    AlwaysAdmin = true, StartInTray = true, FollowChanges = true, ScheduleAllDrives = true, WinLeft = 123,
                    CopyThreads = 32, PasteReplaceOlder = true, VerifyMoves = false, SkipMoveFlush = true, KeepMoveUndo = false,
                    KeepHistory = false, HistoryKeepDays = 7, RememberSearches = false, LastScan = @"X:\not-portable",
                    Exclusions = new IgnoredPaths(new[] { @"X:\not-portable" })
                };
                source.RecentSearches.Add("not-portable");
                source.RecentFolders.Add(@"X:\not-portable");
                source.SectionLayouts["search"] = "not-portable";
                source.BoldFolderPercent = 25;
                source.DividerWidths["explore"] = 16;
                source.ColumnWidths["files.columns"] = "name:100,size:101";
                source.ColumnWidths["types.list"] = "extensions:100";
                source.ColumnWidths["panes"] = "home:1650,clean.below:1300,changes.shape:101";
                source.Treemap.SetColour(0, 0xFF339977);
                source.Treemap.SavePreset("My colours");
                const string themeName = "L'été | 夜_青 = 2";
                source.OwnShape = (int)ButtonShape.Frame;
                source.OwnCorner = 9;
                source.ColorBlind = true;
                source.OwnAccent = 0xFF112233;
                source.OwnPick = 0xFF224466;
                source.OwnShallow = 0xFF99DDFF;
                source.OwnDeep = 0xFF114488;
                source.AddedColors["ShallowColor"] = new[] { source.OwnShallow };
                source.AddedColors["DeepColor"] = new[] { source.OwnDeep };
                source.AddedColors["AccentColor"] = new[] { 0xFF000000, source.OwnAccent };
                source.AddedColors["SelectionColor"] = new[] { source.OwnPick, 0xFFFFFFFF };
                check(source.SaveThemePreset("  " + themeName + " ") == null && source.SaveThemePreset(themeName.ToUpperInvariant()) != null &&
                    source.SaveThemePreset(" ") != null && source.SaveThemePreset(new string('x', 61)) != null &&
                    source.SaveThemePreset("bad\nname") != null && source.ThemePresets.Count == 1, "theme preset names trim and reject invalid or duplicate entries");
                var snapshot = source.ThemePresets[themeName];
                bool Invalid(string key, string value) => ThemePreset.Read(new System.Collections.Generic.KeyValuePair<string, string>(key, value)) == null;
                check(Invalid(snapshot.Key, snapshot.Value.Replace("FF99DDFF", "0099DDFF")) &&
                    Invalid(snapshot.Key, snapshot.Value.Replace("FF114488", "invalid")), "invalid wave colors cannot enter saved themes");
                check(Invalid(snapshot.Key, "broken") && Invalid(snapshot.Key, snapshot.Value.Replace("FF112233", "AE112233")) &&
                    Invalid(snapshot.Key, snapshot.Value.Replace("Light|", "999|")) && Invalid(snapshot.Key + "1", snapshot.Value),
                    "malformed, translucent and mismatched theme presets cannot override a saved theme");
                source.Appearance(ChartKind.Icicle).SetColour(2, 0xFF339977);
                var rule = new RenamePreset("Numbered photos", new[] { new Rule(RuleKind.Number) { Digits = 3 } });
                var privateRule = new RenamePreset("Local text", new[] { new Rule(RuleKind.Replace) { Text = @"X:\not-portable" } });
                source.RenamePresets.Add(rule.Name, rule);
                source.RenamePresets.Add(privateRule.Name, privateRule);
                source.ChartDisplays[0] = new ChartDisplay[Charts.All.Length];
                source.ChartDisplays[0][(int)ChartKind.Sunburst] = new ChartDisplay { Labels = false };
                source.Tide(TideShape.Changes).Folders = 10;
                source.Tide(TideShape.Changes).Bars = TideBars.Week;
                source.Appearance(PageCharts.Added).SetColour(1, 0xFF448866);
                source.NameGroup(@"X:\not-portable|Z:\", "not-portable");
                var groups = new Settings();
                string pair = ScanSet.Canonical(new[] { @"X:\", @"Z:\" });
                groups.ScanSets.Add(pair);
                groups.NameGroup(pair, "Games");
                bool listed = groups.HasGroupName("games", null) && !groups.HasGroupName("Games", pair);
                groups.ScanSets.Clear();
                check(listed && !groups.HasGroupName("Games", null), "the name of a group that was removed can be given to another one");
                source.ScanSign = false;
                source.ExportPreferences(file);
                var exported = Settings.OnDisk(file);
                check(exported["SizeOverTime.Changes.Folders"] == "10" && exported["SizeOverTime.Changes.Bars"] == ((int)TideBars.Week).ToString() &&
                    exported.Any(one => one.Key.StartsWith("PageChart.added.Colours") && one.Value.Contains("448866")) && !exported.Keys.Any(key => key.StartsWith("GroupName") || key.StartsWith("SchedulePlace")),
                    "how the chart of Disk changes looks and its colors travel, the names of groups and what is scanned stay");
                check(exported[rule.Key] == rule.Value && !exported.ContainsKey(privateRule.Key),
                    "reusable rename rules travel but a rule with a literal drive path stays local");
                check(exported["DisplayLanguage"] == "es" && exported["BoldFolderPercent"] == "25" &&
                    exported["ChartPane.0.Sunburst.Labels"] == "False" && exported.ContainsKey("TreemapPreset.0") && exported["Appearance.Icicle.Colours.Items"].Contains("339977") &&
                    !File.ReadAllText(file).Contains("not-portable") &&
                    !new[] { "StartAsAdmin", "StartInTray", "ScheduleAllDrives", "FollowChanges", "WinLeft", "CopyThreads",
                        "PasteReplaceOlder", "VerifyMoves", "SkipMoveFlush", "KeepMoveUndo", "KeepHistory", "HistoryKeepDays",
                        "RememberSearches", "LastScan", "IgnoredPaths", "Search.0", "RecentFolder.0" }.Any(exported.ContainsKey),
                    "preference exports contain appearance, chart palettes and row emphasis without personal data or machine behavior");

                var here = new Settings { LastScan = @"Y:\local", WinLeft = 360, HistoryKeepDays = 84, CopyThreads = 4,
                    PasteVerify = true, ExploreChartVisible = false, Exclusions = new IgnoredPaths(new[] { @"Y:\local" }) };
                here.Treemap.SavePreset("Local colours");
                here.SaveThemePreset("Local theme");
                here.FolderMapLevels = 4;
                check(here.TrySave(), "the initial local preference file is saved");
                here.RememberFolders(new[] { @"Y:\local", @"Y:\", @"Y:\Original" });
                here.RememberFolders(new[] { @"Y:\original", @"Y:\another" });
                here.ImportPreferences(file);
                var saved = Settings.Read(local);
                check(saved.SelectedThemePreset == themeName && saved.ThemePresets.Count == 2 && saved.ThemePresets.ContainsKey("Local theme") &&
                    saved.OwnShallow == source.OwnShallow && saved.OwnDeep == source.OwnDeep &&
                    saved.ThemePresets[themeName].Value == snapshot.Value && Settings.ColorRows.All(key => saved.AddedColors[key].SequenceEqual(source.AddedColors[key])),
                    "all color lists and the active theme survive export, import and restart alongside local themes");
                check(saved.RecentFolders.SequenceEqual(new[] { @"Y:\original", @"Y:\another", @"Y:\local" }),
                    "confirmed folders stay local across imports, newest first, without drive roots or duplicates");
                check(here.DisplayLanguage == "" && !here.Simple && saved.DisplayLanguage == "es" && saved.Simple &&
                    saved.Theme == ThemeMode.Light && saved.Chart == ChartKind.Sunburst && saved.DecimalPlaces == 2 &&
                    saved.DecimalUnits && saved.FileDates == FileDateStyle.Time && saved.PasteTheme == TransferTheme.Dark &&
                    saved.PasteBar == TransferBar.Chomper && saved.ExploreSort == "changed" && saved.ExploreDefaultSort == "files" && saved.ExploreKeepSort && saved.ExploreChartVisible &&
                    saved.ChartDisplays[0]?[(int)ChartKind.Sunburst].Labels == false && saved.DividerWidths["explore"] == 16 &&
                    saved.ColumnWidths["files.columns"] == "name:100,size:101" && saved.ColumnWidths["types.list"] == "extensions:100" &&
                    saved.ColumnWidths["panes"] == source.ColumnWidths["panes"] &&
                    saved.BoldFolderPercent == 25 && saved.FolderMapLevels == new Settings().FolderMapLevels &&
                    saved.Treemap.SelectedPreset == "My colours" && saved.Treemap.PresetNames.Contains("Local colours") &&
                    saved.Treemap.Colours[0] == 0xFF339977,
                    "import applies on the next load, including optional defaults, and keeps existing palette names");
                File.AppendAllText(local, "PasteReport=True\r\n");
                here.WinTop = 87;
                bool writes = here.TrySave() && here.TrySave();
                saved = Settings.Read(local);
                check(writes && saved.DisplayLanguage == "es" && saved.BoldFolderPercent == 25 &&
                    saved.FolderMapLevels == new Settings().FolderMapLevels && saved.ExploreChartVisible &&
                    saved.Treemap.PresetNames.Count() == 2 && saved.LastScan == here.LastScan && saved.Exclusions.Hides(here.LastScan) &&
                    saved.WinLeft == 360 && saved.WinTop == 87 && saved.CopyThreads == 4 && saved.PasteReport && saved.PasteVerify &&
                    saved.HistoryKeepDays == 84 && saved.VerifyMoves && saved.KeepMoveUndo && !saved.SkipMoveFlush && !saved.FollowChanges,
                    "successive saves retain imported preferences, local choices and the native helper's newer report setting");

                File.WriteAllLines(legacy, new[] { "DisplayLanguage=fr", "BoldFolderPercent=50", "StartAsAdmin=True",
                    "ScheduleAllDrives=True", "CopyThreads=32", "VerifyMoves=False", "SkipMoveFlush=True", "PasteReplaceOlder=True",
                    @"LastScan=X:\not-portable", @"IgnoredPaths=X:\not-portable", @"Appearance.Sunburst.Unrecognized=X:\not-portable",
                    @"TreemapPreset.no=X:\not-portable", "Divider.future=16", "PageSize.Search=12" });
                here.ImportPreferences(legacy);
                saved = Settings.Read(local);
                check(saved.DisplayLanguage == "fr" && saved.BoldFolderPercent == 50 && saved.Chart == ChartKind.Sunburst &&
                    saved.VerifyMoves && !saved.PasteReplaceOlder && saved.CopyThreads == 4 && !saved.AlwaysAdmin && !saved.ScheduleAllDrives &&
                    !File.ReadAllText(local).Contains("not-portable") && !Settings.OnDisk(local).ContainsKey("Divider.future") &&
                    !Settings.OnDisk(local).ContainsKey("PageSize.Search"),
                    "partial settings.ini imports only known presentation options and never imports machine settings");

                string prior = File.ReadAllText(local);
                File.WriteAllText(invalid, "StartAsAdmin=True\r\nPasteVerify=False");
                bool unsupported = Refused(() => here.ImportPreferences(invalid));
                File.WriteAllText(invalid, "SpaceTidePreferences=999\r\nSimple=True");
                check(unsupported && Refused(() => here.ImportPreferences(invalid)) && Refused(() => here.ExportPreferences(local)) &&
                    File.ReadAllText(local) == prior, "unsupported inputs and exporting over the live settings leave local preferences intact");
                string held = Path.Combine(dir, "held.ini");
                using (AppData.HoldWrites(new[] { Path.GetPathRoot(Path.GetFullPath(dir)) }))
                    check(Refused(() => here.ExportPreferences(held)) && Refused(() => here.ImportPreferences(file)) &&
                        !File.Exists(held) && File.ReadAllText(local) == prior, "a recovery hold prevents preference exports and imports");
                check(File.ReadAllText(local) == prior, "a refused import is not queued for after recovery");

                var folder = Directory.CreateDirectory(Path.Combine(dir, "portable")).FullName;
                File.WriteAllText(Path.Combine(folder, AppData.PortableMarker), "");
                string beside = AppData.PreferencesPath(folder);
                check(beside == Path.Combine(folder, AppData.PreferencesFile) && AppData.PortablePreferences == null,
                    "portable.txt enables adjacent preferences but an isolated run does not touch them");
                var first = Settings.ReadProfile(local, beside);
                check(first.PortablePresetProblem("Day / Night") != null && first.PortablePresetProblem(@"X:\Private") != null &&
                    first.PortablePresetProblem("Work: Blue") != null && first.PortablePresetProblem(themeName) == null &&
                    here.PortablePresetProblem("Day / Night") == null, "portable theme and palette names warn before a path separator can be lost");
                first.RenamePresets.Add(privateRule.Name, privateRule);
                first.DisplayLanguage = "es";
                first.RegionalFormat = "es-MX";
                first.Chart = ChartKind.Bars;
                first.PortableNoticeSeen = true;
                first.ColumnWidths["search"] = "name:122,size:80";
                first.SectionLayouts["rename.Order"] = "1,0";
                first.LastScan = @"Z:\here";
                first.PasteReplaceOlder = true;
                first.StartInTray = true;
                first.VerifyMoves = false;
                first.CopyThreads = 16;
                check(first.TrySave() && File.Exists(beside) && Settings.Read(local).DisplayLanguage == "fr" &&
                    Settings.Read(local).LastScan == first.LastScan && Settings.Read(local).CopyThreads == 16 &&
                    !File.ReadAllText(beside).Contains(@"Z:\") && !Settings.OnDisk(beside).ContainsKey("PortableNoticeSeen") &&
                    !Settings.OnDisk(beside).ContainsKey("StartInTray") && !Settings.OnDisk(beside).ContainsKey("CopyThreads") &&
                    Settings.ReadProfile(local, beside).PortableNoticeSeen, "automatic save separates portable display from the installed profile");
                File.Delete(Path.Combine(folder, AppData.PortableMarker));
                File.AppendAllText(beside, "StartAsAdmin=True\r\nPortableNoticeSeen=True\r\nStartInTray=True\r\n" +
                    "VerifyMoves=False\r\nSkipMoveFlush=True\r\nPasteReplaceOlder=True\r\nIgnoredPaths=X:\\secret\r\n");
                var second = Directory.CreateDirectory(Path.Combine(dir, "other-pc")).FullName;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", second);
                string other = Path.Combine(second, "settings.ini");
                var moved = Settings.ReadProfile(other, AppData.PreferencesPath(folder));
                check(moved.ThemePresets.ContainsKey(themeName) && moved.ThemePresets.ContainsKey("Local theme") && moved.SelectedThemePreset == themeName &&
                    moved.OwnShape == (int)ButtonShape.Frame && moved.OwnCorner == 9 && moved.ColorBlind, "portable themes keep their colors, shapes and selection");
                check(moved.RenamePresets.Count == 1 && moved.RenamePresets[rule.Name].Value == rule.Value &&
                    Settings.ReadProfile(local, beside).RenamePresets[privateRule.Name].Value == privateRule.Value,
                    "a manually imported preset survives later saves and follows the portable copy without local rule text");
                check(moved.LoadedPortable && moved.DisplayLanguage == "es" && moved.RegionalFormat == "es-MX" && moved.Chart == ChartKind.Bars &&
                    moved.ColumnWidths["search"] == "name:122,size:80" && moved.SectionLayouts["rename.Order"] == "1,0" &&
                    moved.PasteTheme == TransferTheme.Dark && !moved.Exclusions.Active && !moved.PortableNoticeSeen &&
                    !moved.AlwaysAdmin && !moved.StartInTray && !moved.PasteReplaceOlder && moved.VerifyMoves && !moved.SkipMoveFlush &&
                    string.IsNullOrEmpty(moved.LastScan) && !File.Exists(other),
                    "copying the preferences without the marker to a fresh PC carries layout but no Windows choices, exclusions or safety options");
                var transfer = new Settings();
                transfer.ReadTransferOptions(TransferSettingsFile.ForTransfer(other, beside));
                check(transfer.PasteTheme == TransferTheme.Dark && transfer.DisplayLanguage == "es" && transfer.RegionalFormat == "es-MX" && !transfer.Exclusions.Active &&
                    transfer.VerifyMoves && !transfer.PasteReplaceOlder && !transfer.SkipMoveFlush,
                    "the Explorer helper uses portable appearance only, even with forged safety options");
                moved.PasteVerify = true;
                moved.PasteTheme = TransferTheme.App;   // (the default, so its key goes)
                moved.LastScan = @"Y:\this-pc";
                moved.DisplayLanguage = "de";
                check(moved.TrySave() && Settings.Read(other).PasteVerify && Settings.Read(other).LastScan == moved.LastScan &&
                    !Settings.OnDisk(other).ContainsKey("DisplayLanguage") && !Settings.OnDisk(beside).ContainsKey("PasteTheme") &&
                    Settings.ReadProfile(local, beside).DisplayLanguage == "de" && Settings.Read(local).LastScan == first.LastScan,
                    "a second machine can change portable values and clear optional keys without changing the first machine's profile");
                File.AppendAllText(other, "PasteReport=True\r\n");
                moved.ImportPreferences(file);
                check(moved.TrySave() && Settings.ReadProfile(other, beside).Chart == ChartKind.Sunburst &&
                    Settings.Read(other).PasteReport && Settings.Read(other).PasteVerify && !Settings.OnDisk(other).ContainsKey("Chart"),
                    "manual import in the portable edition updates the portable file and respects a simultaneous local helper choice");
                // A check box of File Explorer's copy window, clicked while the app is open: the app shows it, and its own next
                // save neither loses it nor brings the old choice back.
                var edit = Settings.ReadProfile(other, beside);
                var concurrent = Settings.ReadProfile(other, beside);
                edit.ThemePresets.Remove(themeName);
                edit.AddedColors.Remove("AccentColor");
                concurrent.SaveThemePreset("Another window");
                check(edit.TrySave() && concurrent.TrySave(), "two windows can save independent theme edits");
                var open = Settings.ReadProfile(other, beside);
                check(!open.ThemePresets.ContainsKey(themeName) && open.ThemePresets.ContainsKey("Another window") && !open.AddedColors.ContainsKey("AccentColor") &&
                    open.AddedColors["SelectionColor"].Length == 2 && open.OwnAccent == 0xFF112233 && Settings.Read(local).ThemePresets.ContainsKey(themeName),
                    "deleting a portable theme and one color list survives a concurrent save without changing the other list or installed profile");
                bool auto = open.PasteVerify, kept = open.PasteReport;
                void InWindow(bool on) => File.WriteAllText(other, File.ReadAllText(other).Replace("PasteVerify=" + !on, "PasteVerify=" + on));
                InWindow(!auto);
                open.CopyThreads = 4;
                check(open.TrySave() && Settings.Read(other).PasteVerify == !auto && Settings.Read(other).CopyThreads == 4 &&
                    open.TakePasteChoices(Settings.OnDisk(other)) && open.PasteVerify == !auto && open.PasteReport == kept &&
                    !open.TakePasteChoices(Settings.OnDisk(other)) && open.TrySave() && Settings.Read(other).PasteVerify == !auto,
                    "Auto verify, turned on or off in File Explorer's copy window, reaches the open app and survives its saves");
                InWindow(auto);
                bool taken = open.TakePasteChoices(Settings.OnDisk(other));
                open.PasteVerify = !auto;
                check(taken && open.TrySave() && Settings.Read(other).PasteVerify == !auto, "and turned back in the app right after, it is so in the file");
                open.PasteVerify = true;
                check(open.TrySave() && Settings.Read(other).PasteVerify, "and on again");
                var a = Settings.ReadProfile(other, beside);
                var b = Settings.ReadProfile(other, beside);
                a.DecimalPlaces = 3;
                b.ShowMemory = false;
                check(a.TrySave() && b.TrySave() && Settings.ReadProfile(other, beside).DecimalPlaces == 3 &&
                    !Settings.ReadProfile(other, beside).ShowMemory && Refused(() => b.ExportPreferences(local)) &&
                    Settings.Read(local).LastScan == first.LastScan,
                    "each window keeps changes from the other and export cannot overwrite a second PC's settings.ini");
                string good = File.ReadAllText(beside);
                File.SetAttributes(beside, FileAttributes.ReadOnly);
                try
                {
                    var locked = Settings.ReadProfile(other, beside);
                    locked.LastScan = @"Y:\read-only";
                    locked.Chart = ChartKind.Bubbles;
                    check(locked.PortableUnavailable && locked.TrySave() && Settings.Read(other).LastScan == locked.LastScan &&
                        File.ReadAllText(beside) == good, "a read-only portable file is reported and never blocks PC-specific saves");
                }
                finally { File.SetAttributes(beside, FileAttributes.Normal); }
                File.WriteAllText(beside, "SpaceTidePreferences=2\r\nTheme=Light");
                var future = Settings.ReadProfile(other, beside);
                check(future.PortableUnavailable && future.TrySave() && File.ReadAllText(beside) == "SpaceTidePreferences=2\r\nTheme=Light",
                    "a newer or incomplete preferences file survives launch and exit intact");

                // "Restore defaults" keeps what its page says it keeps
                Settings.Disabled = true;
                var own = Settings.Current;
                var before = new Settings();
                void Use(Settings one) => typeof(Settings).GetProperty(nameof(Settings.Current)).GetSetMethod(true).Invoke(null, new object[] { one });
                try
                {
                    const string group = @"D:\Photos|E:\Photos";
                    var rules = new RenamePreset("Kept rules", new[] { new Rule(RuleKind.Number) { Digits = 3 } });
                    before.ScanSets.Add(group);
                    before.NameGroup(group, "Kept group");
                    before.Exclusions = new IgnoredPaths(new[] { @"X:\kept" });
                    before.RecentSearches.Add("kept search");
                    before.RecentFolders.Add(@"X:\kept");
                    before.Pinned.Add(@"X:\kept");
                    before.CommanderSets = "kept panels";
                    before.LastScan = @"X:\kept";
                    before.PasteCopyKept = "kept copy";
                    before.AlertsTold["kept drive"] = 2;
                    before.AddedColors["AccentColor"] = new[] { 0xFF112233 };
                    before.SaveThemePreset("Kept theme");
                    before.Treemap.SavePreset("Kept colors");
                    before.RenamePresets[rules.Name] = rules;
                    (before.DecimalPlaces, before.DecimalUnits, before.Simple) = (2, true, true);
                    Use(before);
                    Settings.Reset();
                    var now = Settings.Current;
                    check(now != before && !now.DecimalUnits && !now.Simple && now.DecimalPlaces == new Settings().DecimalPlaces, "Restore defaults puts the settings back");
                    check(now.ScanSets.Contains(group) && now.GroupName(group) == "Kept group" && now.Exclusions == before.Exclusions && now.LastScan == before.LastScan &&
                        now.RecentSearches.Contains("kept search") && now.RecentFolders.Contains(@"X:\kept") && now.Pinned.Contains(@"X:\kept") &&
                        now.CommanderSets == "kept panels" && now.PasteCopyKept == "kept copy" && now.AlertsTold.ContainsKey("kept drive"),
                        "and keeps saved places with their names, the ignore list, searches, pins, panel layouts and which drives were reported");
                    check(now.AddedColors.ContainsKey("AccentColor") && now.ThemePresets.ContainsKey("Kept theme") && now.RenamePresets.ContainsKey(rules.Name) &&
                        now.Treemap.SavedPresets.Any(preset => preset.EndsWith("|Kept colors")), "and the colors, themes, chart colors and Rename rules someone made");
                }
                finally { Use(own); }
            }
            finally
            {
                Settings.Disabled = disabled;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", original);
                Settings.Current.Apply();
            }
        }
    }
}
