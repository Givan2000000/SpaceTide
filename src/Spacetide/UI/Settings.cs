using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    public enum UiScaleMode { Auto, Compact, Normal, Large }
    public enum IconTheme { SpaceTide, Outline, Thin, Bold, Square, Pixel }
    public enum SidebarColors { Neutral, Accent, Multicolor }
    internal enum FileDateStyle { Relative, Date, Time, Seconds }
    internal enum PathsOnHover { Full, FromFolder }
    public enum TaskAnimation { Spinner, Chomper, Pulse, Still, Tide, Orbit, Bars }
    public enum Movement { Windows, Off, Short, Normal }
    public enum BarMotion { Automatic, Sweep, Blocks, Chomper, Still, Tide, Segments, Comet, Line }

    /// <summary>What happens to the last scan when the app starts: brought up to date behind the page, brought up to
    /// date with the scan's own progress card (as F5), or shown as it was.</summary>
    public enum StartUpdate { Background, Visible, Off }
    /// <summary>What the results of a speed test are shown in.</summary>
    internal enum SpeedUnit { Megabytes, Gigabytes, Requests, Time }

    /// <summary>The pictures the Explore page can show of a folder.  New ones go at the end: the settings keep the
    /// choice by name, and the page keeps its charts in this order.</summary>
    public enum TreeMeasure { Bytes, Files, Percentage, Share }

    internal enum ChartPosition { Right, Bottom, Left, Top }

    public enum ChartKind { Sunburst, Treemap, Icicle, Bars, Bubbles, Flow, Squares, Scatter, Cloud, Timeline, Sizes, Kinds, FolderMap, Pie, Pie3D }

    /// <summary>What each chart is called, its icon, and what it is good for - one line, as the chart menu says it.</summary>
    public static class Charts
    {
        public sealed class Info
        {
            public ChartKind Kind;
            public string Icon = "";
            internal string Title, Description;
            public string Name => Words.Get(Title);
            public string About => Words.Get(Description);
        }

        static Info C(ChartKind kind, string name, string icon, string about) => new Info { Kind = kind, Title = name, Icon = icon, Description = about };

        /// <summary>In the order of <see cref="ChartKind"/>.</summary>
        public static readonly Info[] All =
        {
            C(ChartKind.Sunburst, "Sunburst", "IcPie", "One ring per folder level. Larger slices use more space."),
            C(ChartKind.Treemap, "Treemap", "IcTreemap", "Larger tiles show files that use more space."),
            C(ChartKind.Icicle, "Icicle", "IcIcicle", "Compare folder sizes in columns, one per level."),
            C(ChartKind.Bars, "Bars", "IcBars", "The largest items in order, with each bar showing its contents."),
            C(ChartKind.Bubbles, "Bubbles", "IcBubbles", "Each folder is a circle containing its files and subfolders."),
            C(ChartKind.Flow, "Flow", "IcFlow", "Bands connect folders to their contents. Wider bands use more space."),
            C(ChartKind.Squares, "Squares", "IcSquares", "Each square represents the same amount of space."),
            C(ChartKind.Scatter, "Scatter", "IcScatter", "Compare file size with the date last changed."),
            C(ChartKind.Cloud, "Name cloud", "IcCloud", "Larger names show items that use more space."),
            C(ChartKind.Timeline, "Timeline", "IcTimeline", "Space used by month or year of last change."),
            C(ChartKind.Sizes, "File sizes", "IcSizes", "Space used by files in each size range."),
            C(ChartKind.Kinds, "Kinds", "IcKinds", "Space used by each file type."),
            C(ChartKind.FolderMap, "Folder map", "IcFolderMap", "Nested folders by size, with a color for each level"),
            C(ChartKind.Pie, "Pie", "IcSlice", "Compare files and folders at one level by their share of space."),
            C(ChartKind.Pie3D, "3D pie", "IcPie3D", "See each item’s share of the folder as a slice of a raised pie."),
        };

        public static Info Of(ChartKind kind) => All[(int)kind];

        internal const int ShortcutCount = 4;
        /// <summary>How many charts Explore can add beside its own: four at once in all.</summary>
        internal const int MostPanels = 3;
        static readonly ChartKind[] Shortcuts = { ChartKind.Sunburst, ChartKind.Treemap, ChartKind.FolderMap, ChartKind.Bars };
        static readonly string[] Names = Enum.GetNames(typeof(ChartKind));

        // Match saved names only. Enum.TryParse also accepts numbers and combinations.
        static bool TryKind(string token, out ChartKind kind)
        {
            string name = token.Trim();
            for (int i = 0; i < Names.Length; i++)
                if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    kind = (ChartKind)i;
                    return true;
                }
            kind = default;
            return false;
        }

        static readonly ChartKind[] DefaultOrder = BuildOrder(null);

        internal static ChartKind[] ReadOrder(string saved) =>
            string.IsNullOrEmpty(saved) ? (ChartKind[])DefaultOrder.Clone() : BuildOrder(saved);

        // Settings creates this list even for a standalone transfer. Keep the first
        // occurrence of each chart and append any missing charts in default order.
        static ChartKind[] BuildOrder(string saved)
        {
            var order = new ChartKind[All.Length];
            int count = 0;
            void Add(ChartKind kind)
            {
                for (int i = 0; i < count; i++) if (order[i] == kind) return;
                order[count++] = kind;
            }
            if (!string.IsNullOrEmpty(saved))
                foreach (string token in saved.Split(','))
                    if (TryKind(token, out var kind)) Add(kind);
            foreach (var shortcut in Shortcuts) Add(shortcut);
            foreach (var chart in All) Add(chart.Kind);
            return order;
        }

        /// <summary>The charts added beside Explore's own, as saved: known names only, in their order, at most MostPanels.</summary>
        internal static ChartKind[] ReadPanels(string saved)
        {
            var panels = new List<ChartKind>(MostPanels);
            foreach (string token in saved.Split(','))
            {
                if (TryKind(token, out var kind)) panels.Add(kind);
                if (panels.Count == MostPanels) break;
            }
            return panels.ToArray();
        }

        // The position is a gap in the order before removal. Adjacent gaps leave the chart in place.
        internal static bool Move(ChartKind[] order, ChartKind kind, int gap)
        {
            int from = Array.IndexOf(order, kind);
            if (from < 0 || gap < 0 || gap > order.Length) return false;
            int to = gap > from ? gap - 1 : gap;
            if (to == from) return false;
            if (from < to) Array.Copy(order, from + 1, order, from, to - from);
            else Array.Copy(order, to, order, to + 1, from - to);
            order[to] = kind;
            return true;
        }
    }

    /// <summary>
    /// PC settings live in %LOCALAPPDATA%\SpaceTide\settings.ini. A portable copy keeps
    /// presentation preferences beside the program (see Settings.Preferences.cs).
    /// Test and screenshot modes never read or write it (<see cref="Disabled"/>).
    /// </summary>
    public sealed partial class Settings
    {
        public static Settings Current { get; private set; } = new Settings();
        public static bool Disabled;

        /// <summary>
        /// What this SpaceTide last read from the file or wrote to it, as it writes it.  Two copies can run at once (the
        /// tray copy and one Explorer's "Scan with SpaceTide" started); each saves only what it changed itself and
        /// keeps what the other saved since, instead of the last one to save putting back everything it read at start.
        /// Null for settings not read from the file (Reset), which are saved whole.
        /// </summary>
        List<KeyValuePair<string, string>> _baseline;

        /// <summary>The file as this SpaceTide last read or wrote it: what is different there now another copy saved.</summary>
        Dictionary<string, string> _seenOnDisk;

        /// <summary>A save that waited while SpaceTide's data drive was searched for deleted files (AppData.HoldWrites).</summary>
        volatile bool _savePending;

        // (a field and no static constructor: with one, only the window's thread may compile this class, see WarmUp.Free)
        static readonly Action SaveAfterHold = FollowHold();

        static Action FollowHold()
        {
            Action save = () =>
            {
                var current = Current;
                if (current._savePending && !AppData.WritesHeld) current.Save();
            };
            AppData.HoldEnded += save;
            return save;
        }

#if TESTS   // the developer copy only: a test that saved through Current leaves it as a command finds it, read from no file
        internal void ForgetFile() { WaitForSave(); _baseline = null; _seenOnDisk = null; _savePending = false; _imported = null; }
#endif

        // ---- start-up
        public KeySet Keys;                     // whose keys the program has: Windows' own, those of file managers with two panes, or Vim's
        public bool KeyBar;                     // the function keys and what they do, in a row at the bottom of the window
        public string StartPage = "home";    // the page it opens on (MainWindow.StartPages), or "last"
        public string LastPage = "";
        public string PageOrder = "";        // the pages in the order given to their tabs, apart by commas; empty as they come
        public bool ReopenLastScan = true;      // show the saved scan when the app starts
        public StartUpdate UpdateAtStart = StartUpdate.Off;   // F5 refreshes the saved results unless the user opts in
        public bool AlwaysAdmin;                // "Always start as administrator": ask Windows for those rights at every start (off unless switched on)
        public bool HideAdminNotice;            // "Show reminder at startup" is off
        public bool AskToScan = true;           // a card offers a scan of a drive that has none (MainWindow.ScanOffer)
        public bool FollowChanges;              // background follower keeps the change record going while the app is closed

        // ---- scanning
        public ScanMethod ScanWith = ScanMethod.Auto;
        public int ScanThreads;                 // 0 = automatic
        public bool JournalRefresh = true;      // use the journal for background checks
        public string DuplicatesLeast = ""; // Duplicates: the smallest file it compares, as SizePicker.Saved writes it; nothing, its usual one
        internal bool DuplicatesSamples;   // Duplicates: a search ends with the samples; a copy is compared whole before it is removed either way
        internal int SpeedRuns = 1;             // Drive health: how often each part of a speed test runs, and how large its file is
        internal long SpeedBytes = Core.Drives.SpeedTest.DefaultBytes;
        internal SpeedUnit SpeedIn;             // what its results are shown in
        public bool DuplicatesFromDrive = true; // Duplicates, as an administrator: read plain files straight from the drive (RawFiles)

        // ---- appearance
        // Simple view keeps just Overview, Explore and Rename with compact chart controls.
        public bool Simple;
        public ThemeMode Theme = ThemeMode.Dark;    // dark unless the user picks another
        /// <summary>The look while the app is dark, and the look while it is light, by name (UI.Theme.Looks).  Empty:
        /// the first of each, which is the easiest to read.</summary>
        public string DarkTheme = "", LightTheme = "";
        public IconTheme Icons = IconTheme.SpaceTide;
        public SidebarColors SidebarIcons = SidebarColors.Neutral;
        public bool ThemeChosen;                    // the user picked the theme (earlier versions saved their default, Follow Windows)
        public bool ClassicLayout;
        internal bool WindowsTheme => Theme == ThemeMode.Classic || Theme == ThemeMode.ClassicDark;
        internal bool UseClassicLayout => ClassicLayout || WindowsTheme;
        public UiScaleMode UiScale = UiScaleMode.Auto;
        public double Zoom = 1.0;               // Ctrl and + / -: on top of UiScale, 0.7 to 1.6
        public bool ShowMemory = true;          // the memory SpaceTide uses, in the status line
        public bool MemoryAsShare;              // as a share of the PC's memory, not in MB
        public bool TabIcons = true;            // the icons of the pages beside their names in the title row
        public Movement Movement;               // pages fade in and notifications slide into view
        /// <summary>How long a movement takes, in milliseconds; 0: things change at once.</summary>
        internal int MovementTime => Movement == Movement.Off || Movement == Movement.Windows && !SystemParameters.ClientAreaAnimation ? 0
            : Movement == Movement.Short ? 120 : 220;
        internal bool Animations => MovementTime > 0;
        /// <summary>How long a card takes up from the status line, or down again.  It shows where the card went, so it stays where Windows
        /// itself moves nothing; only Off ends it.</summary>
        internal int GlideTime => Movement == Movement.Off || App.Unattended ? 0 : Movement == Movement.Short ? 120 : 170;
        /// <summary>How long a movement takes that normally takes this long, in milliseconds.</summary>
        internal int Moves(int usual) => usual * MovementTime / 220;
        public ChartKind Chart = ChartKind.Treemap;
        internal ChartKind[] ChartOrder = Charts.ReadOrder(null);
        internal ChartKind[] ExtraCharts = new ChartKind[0];   // the charts added beside Explore's own, in their order
        public bool ChartNames = true;          // names drawn on the charts
        internal SunburstGrouping SunburstColorGrouping
        {
            get => Appearance(ChartKind.Sunburst).Items == ChartColoring.Folders ? SunburstGrouping.Folders :
                Appearance(ChartKind.Sunburst).Items == ChartColoring.Files ? SunburstGrouping.Files : SunburstGrouping.Items;
            set => Appearance(ChartKind.Sunburst).Items = value == SunburstGrouping.Folders ? ChartColoring.Folders :
                value == SunburstGrouping.Files ? ChartColoring.Files : ChartColoring.Items;
        }
        internal readonly ChartAppearance Treemap = new ChartAppearance();
        readonly ChartAppearance[] _appearances = new ChartAppearance[Charts.All.Length];
        internal ChartAppearance Appearance(ChartKind kind) => kind == ChartKind.Treemap ? Treemap : kind < 0 ? PageAppearance(kind) :
            _appearances[(int)kind] ??= new ChartAppearance(kind, Treemap);

        /// <summary>The charts of Disk usage that have other colors than the theme's.</summary>
        internal IEnumerable<ChartKind> ChartsWithOwnColors =>
            ChartOrder.Where(kind => (kind == ChartKind.Treemap ? Treemap : _appearances[(int)kind])?.Chosen == true);

        internal readonly SortedDictionary<string, RenamePreset> RenamePresets = new SortedDictionary<string, RenamePreset>(StringComparer.OrdinalIgnoreCase);

        internal List<ChartKind> DeleteChartPreset(string name)
        {
            var changed = new List<ChartKind>();
            if (!Treemap.RemovePreset(name)) return changed;
            foreach (var chart in Charts.All)
            {
                var appearance = chart.Kind == ChartKind.Treemap ? Treemap : _appearances[(int)chart.Kind];
                if (appearance?.ResetDeletedPreset(name) == true) changed.Add(chart.Kind);
            }
            changed.AddRange(PageCharts.All.Where(chart => _pageCharts[-1 - (int)chart.Kind]?.ResetDeletedPreset(name) == true).Select(chart => chart.Kind));
            return changed;
        }

        internal bool TreemapExtensions
        {
            get => Treemap.Items == ChartColoring.Extensions;
            set => Treemap.Items = value ? ChartColoring.Extensions : ChartColoring.Items;
        }
        /// <summary>The names of the folders stand over their files in lines of their own; else on top of the files.</summary>
        internal bool TreemapHeadings { get => Treemap.Headings; set => Treemap.Headings = value; }
        internal bool TreemapFreeSpace { get => Treemap.FreeSpace; set => Treemap.FreeSpace = value; }
        internal bool TreemapOtherSpace { get => Treemap.OtherSpace; set => Treemap.OtherSpace = value; }
        internal bool TreemapLegend = true;
        internal int FolderMapLevels = 7;
        internal bool FolderMapFreeSpace = true;
        internal int TreemapHeightPercent = 50;
        internal const ChartPosition DefaultChartPosition = ChartPosition.Right;
        internal ChartPosition ExploreChartPosition = DefaultChartPosition;
        internal bool ChartStacked => ExploreChartPosition == ChartPosition.Top || ExploreChartPosition == ChartPosition.Bottom;
        internal const int DefaultTreeWidth = 40;
        internal int ExploreTreeWidth = DefaultTreeWidth;
        /// <summary>The folder tree's columns in their order ("name,bar,size,..."); empty for the usual ones.</summary>
        internal string ExploreColumns = "";
        /// <summary>The list of pages and tools beside every page, in design units (the divider at its edge).</summary>
        internal int SidebarWidth = MainWindow.SidebarStandard;
        /// <summary>The names of the pages in a list at the side instead of in the title row (Ctrl+B).</summary>
        internal bool PagesAtSide;
        /// <summary>The list of tasks has a place of its own under the page, and how high it is.</summary>
        internal bool KeepTasksOpen;
        internal int TasksHeight;                // 0: as high as what is in it
        internal int QueueRows;                  // so many waiting tasks in view; 0: all there is room for
        internal readonly Dictionary<string, int> DividerWidths = new Dictionary<string, int>();
        internal readonly Dictionary<string, string> SectionLayouts = new Dictionary<string, string>();
        public bool LogicalSize;
        public bool HideEmptyFolders;
        public bool TreeFreeSpace, TreeUnaccounted, TreeHardLinks;
        public bool ResolvePermissionAccounts = true;
        public TreeMeasure ExploreMeasure;
        internal FileDateStyle FileDates;
        internal PathsOnHover PathsOnHover;

        // Only the Last change columns use this preference, in the region's own form. Filters and exports do not follow it.
        /// <summary>Another value whenever sizes or the last changes are written another way: what a page keeps written it makes again.</summary>
        internal (int, FileDateStyle) Written => (Format.SizeFormatKey, FileDates);

        internal string LastChange(long fileTime)
        {
            if (!Core.Organize.Organizer.HasFileDate(fileTime)) return "";
            if (FileDates == FileDateStyle.Relative) return Words.Alone(Words.Age(fileTime));
            var date = Format.FromFileTime(fileTime);
            return FileDates == FileDateStyle.Date ? Format.Day(date) : Format.Moment(date, seconds: FileDates != FileDateStyle.Time);
        }

        // ---- history (growth log)
        public bool KeepHistory = true;
        public int HistoryKeepDays;             // 0 = keep every scan for ever (the default)
        public bool HistoryThin;                // keep fewer of the older scans (one a day after a day, one a week after a month)
        public int HistoryMinFolderMB = 1;      // smallest folder recorded
        public int RecentDays = 30;

        // ---- in the background (all off unless the user switches them on)
        public bool TrayMode;                   // closing the window leaves SpaceTide running in the notification area
        internal int TasksAtOnce;                // 0: all that do not get in each other's way
        const int MostTasks = 4;
        internal static (string Label, int Value)[] TasksChoices =>
            Enumerable.Range(0, MostTasks + 1).Select(n => (n == 0 ? Words.Get("Auto") : n.ToString(), n)).ToArray();
        public TaskAnimation Animation = TaskAnimation.Spinner;
        public BarMotion ProgressStyle = BarMotion.Automatic;
        /// <summary>When scans are made by themselves: every so many hours, or daily, weekly or monthly at a time.</summary>
        public ScanSchedule Schedule = new ScanSchedule();
        /// <summary>When that was last chosen: a time of day set today is first due after now, and a drive never
        /// scanned waits for its first scheduled time instead of being scanned the minute the setting is made.</summary>
        public DateTime ScheduleSince;
        /// <summary>The scheduled scans are of every drive of this PC, not only of what was scanned last.</summary>
        public bool ScheduleAllDrives;
        // Selected drives are an exclusive scope. Keep both the letter and volume identity:
        // an unplugged disk's replacement must never be scanned under its old schedule.
        public bool ScheduleSelected;
        public readonly Dictionary<char, string> ScheduleVolumes = new Dictionary<char, string>();
        internal bool WatchesDrive(char letter)
        {
            return ScheduleVolumes.TryGetValue(letter, out string id) && !string.IsNullOrEmpty(id) &&
                string.Equals(id, VolumeInfo.VolumeName(letter), StringComparison.OrdinalIgnoreCase);
        }
        /// <summary>The schedule of earlier versions - every 1, 6 or 24 hours, 0 = never - as part of the one above.</summary>
        public int CheckEveryHours
        {
            get => Schedule.Kind == ScheduleKind.Every ? Schedule.Hours : 0;
            set => Schedule = value > 0 ? new ScanSchedule { Kind = ScheduleKind.Every, Hours = value } : new ScanSchedule();
        }
        internal int LowSpacePercent = 10;
        public int AlertGB = 5;                 // an alert when used space grows by this much between checks (0 = never)
        internal bool ScanSign = true;          // a dot on the icon while a scan runs
        public bool StartInTray;                // start with Windows, in the notification area
        public bool TrayHintShown;              // the one-time "still running here" notification was shown
        public bool TrayAsked;                  // asked at the first close whether to close or wait in the notification area

        // ---- drives and folders scanned together (scan targets joined with '|'), the last one first
        public readonly List<string> ScanSets = new List<string>();
        const int MaxSets = 12;
        /// <summary>What was on screen last (a scan target): the scan the app opens with and always keeps up to date -
        /// not simply the newest saved scan, which a check of another scan in the background may have saved since.</summary>
        public string LastScan = "";

        // ---- searches made on the Search page, the last one first (offered again while the box is empty)
        public readonly List<string> RecentSearches = new List<string>();
        /// <summary>The folders and drives pinned to be a click away, in their order (Pins).</summary>
        internal readonly List<string> Pinned = new List<string>();
        internal bool PinsShown = true, PinsOpen = true;
        public bool RememberSearches = true;    // off: new searches are not kept (the ones kept stay until cleared)
        public const int MaxSearches = 12;

        // Folders accepted in the location picker, whether or not they ever get scanned.
        internal readonly List<string> RecentFolders = new List<string>();
        const int MaxRecentFolders = 12;

        internal void RememberFolders(IEnumerable<string> paths)
        {
            var recent = paths.Where(path => !ScanSet.IsDriveRoot(path)).Concat(RecentFolders)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecentFolders).ToList();
            if (RecentFolders.SequenceEqual(recent, StringComparer.OrdinalIgnoreCase)) return;
            RecentFolders.Clear();
            RecentFolders.AddRange(recent);
            Save();
        }

        // ---- lists: column widths the user set by dragging, per list ("apps" -> "version:120,installed:96")
        public readonly Dictionary<string, string> ColumnWidths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The messages over a page's list (NoteBar).</summary>
        internal bool ShowNotes = true;
        /// <summary>The panel under an empty search box (SearchStart), and whether its cross has had an answer to its question.</summary>
        internal bool SearchSuggestions = true, SearchSuggestionsAsked;

        // ---- what Cleanup and Duplicates last came to (LastFound), by their names
        internal readonly Dictionary<string, string> LastFound = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // ---- window
        public double WinLeft = double.NaN, WinTop = double.NaN, WinWidth = double.NaN, WinHeight = double.NaN;
        public double WinDpi = double.NaN;      // the scale of the screen it was on, which these are counted in
        public bool WinMaximized;
        public int WinLayout;                   // 2 = saved by a version that starts at half the screen (older sizes are not restored)

#if TESTS
        /// <summary>--settings "RowBars=Column;BarColoring=Size": a picture of the program as someone has it who chose these.</summary>
        internal static void Pretend(string choices) =>
            Current = ReadOnce(null, choices.Split(';').Select(choice => choice.Split(new[] { '=' }, 2)).ToDictionary(choice => choice[0], choice => choice[1], StringComparer.OrdinalIgnoreCase));

#endif
        public static void Load()
        {
            if (Disabled)
            {
                Current.Simple = false;   // test and screenshot runs show every tool
                return;
            }
            Current = ReadProfile(FilePath, AppData.PortablePreferences);
            Current.Apply();
            Snapshots.ReadRetention = ReadRetention;
        }

        /// <summary>
        /// The history's retention as the file says now: another SpaceTide (the tray copy and a window, say) may have
        /// changed it since this one read it, and old scans are deleted by it.  This copy's own when the file cannot be read.
        /// </summary>
        static (int KeepDays, bool ThinOut) ReadRetention()
        {
            var current = Current;
            current.WaitForSave();
            var map = OnDisk();
            if (map == null) return (current.HistoryKeepDays, current.HistoryThin);
            return (Math.Max(0, Int(map, "HistoryKeepDays", 0)), Bool(map, "HistoryThin", false));
        }

        /// <summary>The settings a file holds; the defaults where there is none yet, or it cannot be read.  A file that
        /// cannot be read (another SpaceTide saving it at that moment) is tried again; one that still cannot be read is
        /// copied to settings.ini.unreadable first, so the defaults saved later do not take the only copy.</summary>
        internal static Settings Read(string file)
        {
            Current.WaitForSave();
            for (int attempt = 1; ; attempt++)
            {
                try { return ReadOnce(file); }
                catch when (attempt < 3) { System.Threading.Thread.Sleep(150); }
                catch
                {
                    try { if (!AppData.IsHeld(file)) File.Copy(file, file + ".unreadable", true); } catch { }
                    return new Settings();
                }
            }
        }

        /// <summary>The lines of a settings file, whatever its letters are.</summary>
        static Dictionary<string, string> Lines(string file)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(file))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return map;
        }

        static Settings ReadOnce(string file, Dictionary<string, string> map = null)
        {
            var s = new Settings();
            {
                if (map != null || File.Exists(file))
                {
                    map ??= Lines(file);
                    s.ReadTransferOptions(map);
                    s._seenOnDisk = new Dictionary<string, string>(map, StringComparer.OrdinalIgnoreCase);
                    // Files written before said AlwaysAdmin=True, the default then, whether anybody chose it or not.  The
                    // switch has a new name, so that only a choice made in Settings asks for administrator rights at every start.
                    s.AlwaysAdmin = Bool(map, "StartAsAdmin", false);
                    s.HideAdminNotice = Bool(map, "HideAdminNotice", false);
                    s.AskToScan = Bool(map, "AskToScan", true);
                    if (map.TryGetValue("StartPage", out var start)) s.StartPage = start;
                    if (map.TryGetValue("PageOrder", out var pages)) s.PageOrder = pages;
                    if (map.TryGetValue("Keys", out var keys) && Enum.TryParse(keys, out KeySet whose) && Enum.IsDefined(typeof(KeySet), whose)) s.Keys = whose;
                    s.KeyBar = Bool(map, "KeyBar", false);
                    s.LastPage = map.TryGetValue("LastPage", out var page) ? page : "";
                    s.ReopenLastScan = Bool(map, "ReopenLastScan", true);
                    // Older releases wrote Background (and RefreshOnStart=True) even when nobody chose it.
                    // Visible was always an explicit choice. Background now needs an opt-in from the updated app.
                    if (map.TryGetValue("UpdateAtStart", out var ua) && Enum.TryParse(ua, out StartUpdate mode) &&
                        (mode == StartUpdate.Visible || (mode == StartUpdate.Background && Bool(map, "StartupRefreshChosen", false))))
                        s.UpdateAtStart = mode;
                    s.FollowChanges = Bool(map, "FollowChanges", false);
                    s.PortableNoticeSeen = Bool(map, "PortableNoticeSeen", false);
                    if (map.TryGetValue("PasteCopyKept", out var pasteKept) && pasteKept.Length <= 8 * 17 &&
                        pasteKept.All(c => c == ';' || Uri.IsHexDigit(c))) s.PasteCopyKept = pasteKept;
                    if (map.TryGetValue("PasteTookOverFrom", out var pasteFrom) && pasteFrom.Length <= 520) s.PasteTookOverFrom = pasteFrom;
                    s.ScanWith = Choice(map, "ScanWith", ScanMethod.Auto);
                    s.ScanThreads = Int(map, "ScanThreads", 0);
                    if (s.ScanThreads < 0 || s.ScanThreads > 64) s.ScanThreads = 0;
                    s.JournalRefresh = Bool(map, "JournalRefresh", true);
                    s.DuplicatesFromDrive = Bool(map, "DuplicatesFromDrive", true);
                    s.DuplicatesSamples = Bool(map, "DuplicatesSamples", false);
                    if (map.TryGetValue("DuplicatesLeast", out var least) && least.Length <= 40) s.DuplicatesLeast = least;
                    s.SpeedRuns = Array.IndexOf(Core.Drives.SpeedPlan.RunCounts, Int(map, "SpeedRuns", 1)) >= 0 ? Int(map, "SpeedRuns", 1) : 1;
                    s.SpeedBytes = Array.Find(Core.Drives.SpeedPlan.Sizes, size => size >> 20 == Int(map, "SpeedMegabytes", 0)) is long bytes && bytes > 0 ? bytes : Core.Drives.SpeedTest.DefaultBytes;
                    s.SpeedIn = Choice(map, "SpeedIn", SpeedUnit.Megabytes);
                    s.Simple = Bool(map, "Simple", false);   // settings from before the simple view: every tool, as it was
                    s.SidebarIcons = Choice(map, "SidebarIcons", SidebarColors.Neutral);
                    s.UiScale = Choice(map, "UiScale", UiScaleMode.Auto);
                    if (Dbl(map, "Zoom") is var z && !double.IsNaN(z)) s.Zoom = ClampZoom(z);
                    s.ShowMemory = Bool(map, "ShowMemory", true);
                    s.MemoryAsShare = Bool(map, "MemoryAsShare", false);
                    s.TabIcons = Bool(map, "PageIcons", true);
                    if (map.TryGetValue("Movement", out var movement) && Enum.TryParse(movement, out Movement moves) && Enum.IsDefined(typeof(Movement), moves)) s.Movement = moves;
                    else if (!Bool(map, "Animations", true)) s.Movement = Movement.Off;   // as versions up to 1.5 kept it
                    // "Treemap=True" is how versions with only two charts stored the choice
                    if (map.TryGetValue("Chart", out var ck) && Enum.TryParse(ck, out ChartKind kind) && Enum.IsDefined(typeof(ChartKind), kind)) s.Chart = kind;
                    else if (!Bool(map, "Treemap", true)) s.Chart = ChartKind.Sunburst;
                    s.ChartNames = Bool(map, "ChartNames", true);
                    if (map.TryGetValue("ChartOrder", out var order)) s.ChartOrder = Charts.ReadOrder(order);
                    if (map.TryGetValue("ExtraCharts", out var extra)) s.ExtraCharts = Charts.ReadPanels(extra);
                    // A treemap that was left as earlier versions drew it becomes today's; one that someone set up stays.
                    // Colors nobody chose become today's also where something else about it was set, such as its light.
                    // (before Defaults was written, a file could hold an earlier map's colors and the usual width as if they were chosen)
                    bool before = Int(map, "Defaults", 0) < 2;
                    bool ownColors = !before || Bool(map, "TreemapHeadings", false) || !usual("TreemapTheme", "Prism") || !usual("TreemapExtensions", "True") ||
                        !usual("Appearance.Treemap.ColorMode", "Folder") || !usual("ColorMode", "Folder");
                    bool ownMap = ownColors || !usual("TreemapGradient", "Glow") || !usual("TreemapStrength", "Strong") || !usual("TreemapFreeSpace", "True");
                    bool usual(string key, string value) => !map.TryGetValue(key, out var kept) || kept == value;
                    s.Treemap.Theme = !ownColors ? ChartTheme.Tide : Choice(map, "TreemapTheme", ChartTheme.Prism);
                    s.TreemapExtensions = ownColors && Bool(map, "TreemapExtensions", true);
                    s.TreemapHeadings = !ownColors || Bool(map, "TreemapHeadings", false);
                    // Older versions chose a position per chart family. Keep the layout the user last saw.
                    bool wasMap = s.Chart == ChartKind.Treemap || s.Chart == ChartKind.FolderMap;
                    bool wasBelow = wasMap ? Bool(map, "TreemapBelow", true) : Bool(map, "OtherChartsBelow", false);
                    s.ExploreChartPosition = Choice(map, "ExploreChartPosition", wasBelow ? ChartPosition.Bottom : ChartPosition.Right);
                    s.ExploreTreeWidth = Math.Max(1, Math.Min(99, Int(map, "ExploreTreeWidth", DefaultTreeWidth)));
                    if (before && s.ExploreTreeWidth == 36) s.ExploreTreeWidth = DefaultTreeWidth;
                    // Before the bars stood behind the rows the charts were under the list and the list was wide. Where that was
                    // left as it came, it becomes today's usual layout; a layout someone set stays.
                    if (!map.ContainsKey("RowBars") && Int(map, "TreemapHeightPercent", 50) == 50)
                    {
                        if (s.ExploreChartPosition == ChartPosition.Bottom) s.ExploreChartPosition = DefaultChartPosition;
                        if (s.ExploreTreeWidth == 55) s.ExploreTreeWidth = DefaultTreeWidth;
                    }
                    if (map.TryGetValue("ExploreColumns", out var columns)) s.ExploreColumns = columns;
                    s.SidebarWidth = MainWindow.ClampSidebar(Int(map, "SidebarWidth", MainWindow.SidebarStandard));
                    s.PagesAtSide = Bool(map, "PagesAtSide", false);
                    s.KeepTasksOpen = Bool(map, "KeepTasksOpen", false);
                    s.TasksHeight = Math.Max(0, Math.Min(1200, Int(map, "TasksHeight", 0)));
                    s.QueueRows = Math.Max(0, Math.Min(100, Int(map, "QueueRows", 0)));
                    foreach (var entry in map)
                        if (entry.Key.StartsWith("PaneLayout.", StringComparison.Ordinal) && entry.Value.Length <= 512)
                            s.SectionLayouts[entry.Key.Substring("PaneLayout.".Length)] = entry.Value;
                    foreach (var section in DividerSizes.Sections)
                    {
                        int width = Int(map, "Divider." + section.Key, 0);
                        if (Array.Exists(DividerSizes.Sizes, size => size.Width == width)) s.DividerWidths[section.Key] = width;
                    }
                    s.FolderMapLevels = Math.Max(1, Math.Min(7, Int(map, "FolderMapLevels", 7)));
                    s.FolderMapFreeSpace = Bool(map, "FolderMapFreeSpace", true);
                    s.TreemapFreeSpace = ownMap && Bool(map, "TreemapFreeSpace", true);
                    s.TreemapOtherSpace = Bool(map, "TreemapOtherSpace", false);
                    s.TreemapLegend = Bool(map, "TreemapLegend", true);
                    s.TreemapHeightPercent = Math.Max(1, Math.Min(99, Int(map, "TreemapHeightPercent", 50)));
                    s.Treemap.Gradient = !ownMap ? TileGradient.Fade : Choice(map, "TreemapGradient", TileGradient.Glow);
                    s.Treemap.Strength = Choice(map, "TreemapStrength", GradientStrength.Strong);
                    if (map.TryGetValue("TreemapColours", out var colours)) s.Treemap.ReadColours(colours);
                    s.LogicalSize = Bool(map, "LogicalSize", false);
                    s.FileDates = Choice(map, "FileDates", FileDateStyle.Relative);
                    s.PathsOnHover = Choice(map, "PathsOnHover", PathsOnHover.Full);
                    s.HideEmptyFolders = Bool(map, "HideEmptyFolders", false);
                    s.TreeFreeSpace = Bool(map, "TreeFreeSpace", false);
                    s.TreeUnaccounted = Bool(map, "TreeUnaccounted", false);
                    s.TreeHardLinks = Bool(map, "TreeHardLinks", false);
                    s.ResolvePermissionAccounts = Bool(map, "ResolvePermissionAccounts", true);
                    s.ExploreMeasure = (TreeMeasure)Math.Max(0, Math.Min(3, Int(map, "ExploreMeasure", 0)));
                    if (map.TryGetValue("SunburstColorGrouping", out var grouping) &&
                        Enum.TryParse(grouping, out SunburstGrouping parsedGrouping) && Enum.IsDefined(typeof(SunburstGrouping), parsedGrouping))
                        s.SunburstColorGrouping = parsedGrouping;
                    s.KeepHistory = Bool(map, "KeepHistory", true);
                    // "HistoryDays" (365 by default) was the limit of versions that thinned the history out by themselves;
                    // it is not carried over: every scan is now kept unless the user sets a limit here.
                    s.HistoryKeepDays = Int(map, "HistoryKeepDays", 0);
                    if (s.HistoryKeepDays < 0) s.HistoryKeepDays = 0;
                    s.HistoryThin = Bool(map, "HistoryThin", false);
                    s.HistoryMinFolderMB = Int(map, "HistoryMinFolderMB", 1);
                    if (s.HistoryMinFolderMB < 1 || s.HistoryMinFolderMB > 1024) s.HistoryMinFolderMB = 1;
                    s.TrayMode = Bool(map, "TrayMode", false);
                    s.CheckEveryHours = Int(map, "CheckEveryHours", 0);
                    if (s.CheckEveryHours != 1 && s.CheckEveryHours != 6 && s.CheckEveryHours != 24) s.CheckEveryHours = 0;
                    // the schedule of this version, where there is one (else the hours above, as earlier versions saved them)
                    if (map.TryGetValue("Schedule", out var schedule)) s.Schedule = ScanSchedule.Parse(schedule);
                    s.TasksAtOnce = Math.Max(0, Math.Min(MostTasks, Int(map, "TasksAtOnce", Bool(map, "OneJobAtATime", false) ? 1 : 0)));   // (the older name knew only one or all)
                    s.ProgressStyle = Choice(map, "ProgressStyle", BarMotion.Automatic);
                    if (map.TryGetValue("TaskAnimation", out var animation) && Enum.TryParse(animation, out TaskAnimation style) &&
                        Enum.IsDefined(typeof(TaskAnimation), style)) s.Animation = style;
                    s.ScheduleAllDrives = Bool(map, "ScheduleAllDrives", false);
                    s.ScheduleSelected = Bool(map, "ScheduleSelected", false);
                    for (char drive = 'A'; drive <= 'Z'; drive++)
                        if (map.TryGetValue("ScheduleVolume." + drive, out var id) && id.Length > 0)
                            s.ScheduleVolumes[drive] = id;
                    if (map.TryGetValue("ScheduleSince", out var since) && long.TryParse(since, NumberStyles.Integer, CultureInfo.InvariantCulture, out long sinceTicks) &&
                        sinceTicks > 0 && sinceTicks < DateTime.MaxValue.Ticks) s.ScheduleSince = new DateTime(sinceTicks);
                    int low = Int(map, "LowSpacePercent", 10);
                    s.LowSpacePercent = low is 5 or 10 or 15 or 20 ? low : 10;
                    s.AlertGB = Int(map, "AlertGB", 5);
                    if (s.AlertGB < 0 || s.AlertGB > 10000) s.AlertGB = 5;
                    s.ScanSign = Bool(map, "ScanSign", true);
                    s.StartInTray = Bool(map, "StartInTray", false);
                    s.TrayHintShown = Bool(map, "TrayHintShown", false);
                    s.TrayAsked = Bool(map, "TrayAsked", false);
                    s.RecentDays = Int(map, "RecentDays", 30);
                    if (s.RecentDays < 1 || s.RecentDays > 3650) s.RecentDays = 30;
                    s.WinLeft = Dbl(map, "WinLeft");
                    s.WinTop = Dbl(map, "WinTop");
                    s.WinDpi = Dbl(map, "WinDpi");
                    s.WinWidth = Dbl(map, "WinWidth");
                    s.WinHeight = Dbl(map, "WinHeight");
                    s.WinMaximized = Bool(map, "WinMaximized", false);
                    s.WinLayout = Int(map, "WinLayout", 0);
                    s.ShowNotes = Bool(map, "ShowNotes", true);
                    s.SearchSuggestions = Bool(map, "SearchSuggestions", true);
                    s.SearchSuggestionsAsked = Bool(map, "SearchSuggestionsAsked", false);
                    foreach (var kv in map)
                    {
                        if (kv.Key.StartsWith("Cols.", StringComparison.OrdinalIgnoreCase) && kv.Key.Length > 5) s.ColumnWidths[kv.Key.Substring(5)] = kv.Value;
                        else if (kv.Key.StartsWith("Found.", StringComparison.OrdinalIgnoreCase)) s.LastFound[kv.Key.Substring(6)] = kv.Value;
                        else if (kv.Key.StartsWith(RenamePreset.Prefix, StringComparison.OrdinalIgnoreCase) &&
                            RenamePreset.Read(kv.Value) is RenamePreset rules && string.Equals(kv.Key, rules.Key, StringComparison.OrdinalIgnoreCase))
                            s.RenamePresets[rules.Name] = rules;
                        else if (ThemePreset.Read(kv) is ThemePreset themePreset) s.ThemePresets[themePreset.Name] = themePreset;
                        else if (kv.Key.StartsWith("TreemapPreset.", StringComparison.OrdinalIgnoreCase)) s.Treemap.ReadPreset(kv.Value);
                    }
                    if (map.TryGetValue("TreemapPreset", out var preset))
                    {
                        if (s.Treemap.Theme == ChartTheme.Custom && preset.Length != 0) s.Treemap.SelectPreset(preset);
                    }
                    else s.Treemap.ImportPreviousCustom();
                    if (s.Treemap.Theme == ChartTheme.Original) s.Treemap.Theme = ChartTheme.Tide;
                    // The old shared choice seeded every chart until each one could save its own.
                    var legacyColorMode = Choice(map, "ColorMode", ColorMode.Folder);
                    foreach (var chart in Charts.All)
                    {
                        string key = "Appearance." + chart.Kind + ".";
                        var appearance = s.Appearance(chart.Kind);
                        if (chart.Kind != ChartKind.FolderMap)
                            appearance.Mode = chart.Kind == ChartKind.Treemap && !ownColors ? ColorMode.Type : Choice(map, key + "ColorMode", legacyColorMode);
                        if (chart.Kind != ChartKind.Treemap && map.ContainsKey(key + "Theme"))
                        {
                            appearance.Theme = Choice(map, key + "Theme", ChartTheme.Original);
                            appearance.Detail = Math.Max(0, Math.Min(2, Int(map, key + "Detail", appearance.DefaultDetail)));
                            if (map.TryGetValue(key + "Colours", out var custom)) appearance.ReadColours(custom);
                            if (appearance.Theme == ChartTheme.Custom && map.TryGetValue(key + "Preset", out var name))
                                appearance.SelectPreset(name);
                        }
                        appearance.ReadOwnColours(field => map.TryGetValue(key + field, out string value) ? value : null);
                    }
                    s.ReadTide(map);
                    s.ReadExplore(map);
                    s.ReadPageCharts(map);
                    s.ReadCommander(map);
                    s.ReadUpdates(map);
                    s.ReadAlerts(map);
                    s.ReadCleanup(map);
                    s.LastScan = map.TryGetValue("LastScan", out var last) ? last : "";
                    for (int i = 0; i < MaxSets + MostNamed; i++)
                        if (map.TryGetValue("Set." + i, out var set) && ScanSet.IsSet(set) && !s.ScanSets.Contains(set, StringComparer.OrdinalIgnoreCase)) s.ScanSets.Add(set);
                    s.ReadGroups(map);
                    for (int i = 0; i < MaxSearches; i++)
                        if (map.TryGetValue("Search." + i, out var q) && q.Length > 0 && !s.RecentSearches.Contains(q, StringComparer.OrdinalIgnoreCase)) s.RecentSearches.Add(q);
                    s.RememberSearches = Bool(map, "RememberSearches", true);
                    for (int i = 0; i < MaxRecentFolders; i++)
                        if (map.TryGetValue("RecentFolder." + i, out var folder) && folder.Length > 0 && !s.RecentFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) s.RecentFolders.Add(folder);
                    for (int i = 0; i < Pins.Most; i++)
                        if (map.TryGetValue("Pin." + i, out var pin) && pin.Length > 0 && !s.Pinned.Contains(pin, StringComparer.OrdinalIgnoreCase)) s.Pinned.Add(pin);
                    s.PinsShown = Bool(map, "PinsShown", true);
                    s.PinsOpen = Bool(map, "PinsOpen", true);
                }
            }
            return s;
        }

        // Settings can retain a section's controls until another page saves a preference.
        int _revision;
        internal int Revision => System.Threading.Volatile.Read(ref _revision);

        // The file is written beside the window: a busy disk can take seconds over it, and a click must not.  What changes
        // meanwhile is written after it, once.
        readonly object _saving = new object();
        List<KeyValuePair<string, string>> _next;
        System.Threading.Tasks.Task _writer;

        public void Save()
        {
            if (!Take()) return;
            if (this != Current) { Write(EntriesForSave()); return; }
            lock (_saving)
            {
                _next = EntriesForSave();
                _writer ??= System.Threading.Tasks.Task.Run(WriteNext);
            }
        }

        void WriteNext()
        {
            for (; ; )
            {
                List<KeyValuePair<string, string>> entries;
                lock (_saving)
                {
                    entries = _next;
                    _next = null;
                    if (entries == null) { _writer = null; return; }
                }
                if (Write(entries) is string reason && !FailureTold) SaveFailed?.Invoke(reason);
            }
        }

        /// <summary>Returns once everything saved so far is in the file: before it is read, before another program that reads it
        /// is started, and before this one ends.</summary>
        internal void WaitForSave()
        {
            System.Threading.Tasks.Task writer;
            lock (_saving) writer = _writer;
            writer?.Wait();
        }

        /// <summary>A change could not be saved, and why: raised until someone was told, and anew once a save has worked again.</summary>
        internal static event Action<string> SaveFailed;
        internal volatile bool FailureTold;

        /// <summary>Saves at once, for who has to know whether it worked.</summary>
        internal bool TrySave()
        {
            if (!Take()) return true;
            WaitForSave();
            return Write(EntriesForSave()) == null;
        }

        // Puts a change in place; false when nothing is to be written now.
        bool Take()
        {
            System.Threading.Interlocked.Increment(ref _revision);
            Apply();
            if (Disabled) return false;
            // nothing of SpaceTide's own goes on a drive while its deleted files are looked for: saved when that ends
            _savePending = AppData.WritesHeld || (_portable != null && AppData.IsHeld(_portable));
            return !_savePending;
        }

        // Null when it is written, or why it is not.
        string Write(List<KeyValuePair<string, string>> entries)
        {
            try
            {
                WriteLocked(() => SaveProfile(entries));
                FailureTold = false;
            }
            catch (Exception ex)
            {
                if (!AppData.WritesHeld) return (ex.InnerException ?? ex).Message.Trim();
                _savePending = true;   // (the search for deleted files began meanwhile)
            }
            return null;
        }

        // Publish a complete, flushed file in one step. A failed save leaves the previous file intact.
        static void WriteValues(string file, IEnumerable<KeyValuePair<string, string>> values)
        {
            var sb = new StringBuilder();
            foreach (var kv in values) sb.Append(kv.Key).Append('=').Append(kv.Value).AppendLine();
            string tmp = Path.Combine(Path.GetDirectoryName(file), Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    byte[] bytes = new UTF8Encoding(false).GetBytes(sb.ToString());
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                Snapshots.ReplaceWith(tmp, file);
                created = false;
            }
            finally { if (created) try { File.Delete(tmp); } catch { } }
        }

        /// <summary>
        /// What to write: this copy's value of everything it changed since <paramref name="baseline"/>, and for the rest
        /// what the file holds now (another copy may have changed it since <paramref name="seen"/>).  A key this copy does
        /// not write (a list made shorter, a size put back to its default, a name older versions used) goes, as it always
        /// did, unless another copy wrote it since.
        /// </summary>
        internal static List<KeyValuePair<string, string>> Merge(List<KeyValuePair<string, string>> ours,
            List<KeyValuePair<string, string>> baseline, Dictionary<string, string> seen, Dictionary<string, string> onDisk)
        {
            if (onDisk == null) return ours;
            var before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in baseline) before[kv.Key] = kv.Value.Trim();
            var result = new List<KeyValuePair<string, string>>();
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in ours)
            {
                bool changedHere = !before.TryGetValue(kv.Key, out string was) || was != kv.Value.Trim();
                // taken out there since (a list made shorter by the other copy): stays out
                if (!changedHere && !onDisk.ContainsKey(kv.Key) && seen != null && seen.ContainsKey(kv.Key)) continue;
                string value = !changedHere && onDisk.TryGetValue(kv.Key, out string theirs) ? theirs : kv.Value;
                if (written.Add(kv.Key)) result.Add(new KeyValuePair<string, string>(kv.Key, value));
            }
            foreach (var kv in onDisk)
            {
                if (written.Contains(kv.Key)) continue;
                bool newThere = seen == null || !seen.TryGetValue(kv.Key, out string saw) || saw != kv.Value;
                if (newThere && written.Add(kv.Key)) result.Add(kv);
            }
            return result;
        }

        /// <summary>Every setting as it is written to the file, in order.</summary>
        internal List<KeyValuePair<string, string>> Entries()
        {
            var entries = new List<KeyValuePair<string, string>>();
            {
                void W(string k, object v) => entries.Add(new KeyValuePair<string, string>(k, Convert.ToString(v, CultureInfo.InvariantCulture)));
                W("DisplayLanguage", DisplayLanguage);
                W("RegionalFormat", RegionalFormat);
                W("StartAsAdmin", AlwaysAdmin);
                W("HideAdminNotice", HideAdminNotice);
                W("AskToScan", AskToScan);
                W("StartPage", StartPage);
                W("PageOrder", PageOrder);
                W("Keys", Keys);
                W("KeyBar", KeyBar);
                W("LastPage", LastPage);
                W("ReopenLastScan", ReopenLastScan);
                W("UpdateAtStart", UpdateAtStart);
                W("StartupRefreshChosen", UpdateAtStart != StartUpdate.Off);
                W("RefreshOnStart", UpdateAtStart != StartUpdate.Off);   // read by earlier versions
                W("FollowChanges", FollowChanges);
                if (PortableNoticeSeen) W("PortableNoticeSeen", true);
                if (PasteCopyKept.Length > 0) W("PasteCopyKept", PasteCopyKept);
                if (PasteTookOverFrom.Length > 0) W("PasteTookOverFrom", PasteTookOverFrom);
                W("ScanWith", ScanWith);
                W("ScanThreads", ScanThreads);
                if (Exclusions.Active) W("IgnoredPaths", string.Join("|", Exclusions.Paths));
                W("JournalRefresh", JournalRefresh);
                W("DuplicatesFromDrive", DuplicatesFromDrive);
                if (DuplicatesSamples) W("DuplicatesSamples", true);
                if (DuplicatesLeast.Length > 0) W("DuplicatesLeast", DuplicatesLeast);
                if (SpeedRuns != 1) W("SpeedRuns", SpeedRuns);
                if (SpeedBytes != Core.Drives.SpeedTest.DefaultBytes) W("SpeedMegabytes", SpeedBytes >> 20);
                if (SpeedIn != SpeedUnit.Megabytes) W("SpeedIn", SpeedIn);
                W("Simple", Simple);
                W("Theme", Theme);
                W("ThemeChosen", ThemeChosen);
                W("DarkTheme", DarkTheme);
                W("LightTheme", LightTheme);
                W("IconTheme", Icons);
                W("SidebarIcons", SidebarIcons);
                W("ClassicLayout", ClassicLayout);
                W("UiScale", UiScale);
                W("Zoom", Zoom.ToString("0.0", CultureInfo.InvariantCulture));
                W("ShowMemory", ShowMemory);
                W("MemoryAsShare", MemoryAsShare);
                W("PageIcons", TabIcons);
                W("Movement", Movement);
                W("Chart", Chart);
                W("ChartOrder", string.Join(",", ChartOrder));
                W("ExtraCharts", string.Join(",", ExtraCharts));
                W("SunburstColorGrouping", SunburstColorGrouping);
                W("ChartNames", ChartNames);
                foreach (var chart in Charts.All)
                {
                    var appearance = chart.Kind == ChartKind.Treemap ? Treemap : _appearances[(int)chart.Kind];
                    if (appearance == null) continue;
                    string key = "Appearance." + chart.Kind + ".";
                    if (appearance.Mode != ColorMode.Folder || chart.Kind == ChartKind.Treemap) W(key + "ColorMode", appearance.Mode);
                    foreach (var own in appearance.OwnColours) W(key + own.Key, own.Value);
                    if (chart.Kind == ChartKind.Treemap || (appearance.SavedTheme == ChartTheme.Original && appearance.Detail == appearance.DefaultDetail)) continue;
                    W(key + "Theme", appearance.SavedTheme);
                    W(key + "Detail", appearance.Detail);
                    W(key + "Colours", appearance.SavedColours);
                    W(key + "Preset", appearance.SavedPreset);
                }
                W("Defaults", 2);   // what stands here from now on was chosen, or is today's default
                W("TreemapTheme", Treemap.SavedTheme);
                W("TreemapExtensions", TreemapExtensions);
                W("TreemapHeadings", TreemapHeadings);
                W("ExploreChartPosition", ExploreChartPosition);
                W("OtherChartsBelow", ChartStacked);
                W("ExploreTreeWidth", ExploreTreeWidth);
                if (ExploreColumns.Length > 0) W("ExploreColumns", ExploreColumns);
                W("SidebarWidth", SidebarWidth);
                W("PagesAtSide", PagesAtSide);
                W("KeepTasksOpen", KeepTasksOpen);
                W("TasksHeight", TasksHeight);
                W("QueueRows", QueueRows);
                foreach (var divider in DividerWidths) W("Divider." + divider.Key, divider.Value);
                foreach (var layout in SectionLayouts) W("PaneLayout." + layout.Key, layout.Value);
                W("FolderMapLevels", FolderMapLevels);
                W("FolderMapFreeSpace", FolderMapFreeSpace);
                W("TreemapBelow", ChartStacked);
                W("TreemapFreeSpace", TreemapFreeSpace);
                W("TreemapOtherSpace", TreemapOtherSpace);
                W("TreemapLegend", TreemapLegend);
                W("TreemapHeightPercent", TreemapHeightPercent);
                W("TreemapGradient", Treemap.Gradient);
                W("TreemapStrength", Treemap.Strength);
                W("TreemapColours", Treemap.SavedColours);
                W("TreemapPreset", Treemap.SavedPreset);
                int presetIndex = 0;
                foreach (var preset in RenamePresets.Values) W(preset.Key, preset.Value);
                foreach (var preset in Treemap.SavedPresets) W("TreemapPreset." + presetIndex++, preset);
                W("LogicalSize", LogicalSize);
                W("DecimalUnits", DecimalUnits);
                W("HideEmptyFolders", HideEmptyFolders);
                W("TreeFreeSpace", TreeFreeSpace);
                W("TreeUnaccounted", TreeUnaccounted);
                W("TreeHardLinks", TreeHardLinks);
                W("ResolvePermissionAccounts", ResolvePermissionAccounts);
                W("ExploreMeasure", (int)ExploreMeasure);
                W("DisplayUnit", DisplayUnit);
                W("DecimalPlaces", DecimalPlaces);
                if (FileDates != FileDateStyle.Relative) W("FileDates", FileDates);
                if (PathsOnHover != PathsOnHover.Full) W("PathsOnHover", PathsOnHover);
                W("KeepHistory", KeepHistory);
                W("HistoryKeepDays", HistoryKeepDays);
                W("UndoHistoryLimit", AsText(UndoHistoryLimit));
                W("TransferHistoryLimit", AsText(TransferHistoryLimit));
                if (PasteJobs != 0) W("PasteJobs", PasteJobs);
                if (CopyThreads != 0) W("CopyThreads", CopyThreads);
                if (HashAlgorithm != Core.Duplicates.HashChoice.Auto) W("HashAlgorithm", HashAlgorithm.ToString());
                if (CopyWaitForDrive) W("CopyWaitForDrive", true);
                if (!VerifyMoves) W("VerifyMoves", false);
                if (!KeepMoveUndo) W("KeepMoveUndo", false);
                if (!VerifyMoves && SkipMoveFlush) W("SkipMoveFlush", true);
                if (PasteTheme != TransferTheme.App) W("PasteTheme", PasteTheme);
                if (PasteBar != TransferBar.App) W("PasteBar", PasteBar);
                // (the colours of the app's dark and light look, for a paste window that shows them: Settings.Transfer.cs)
                W("PasteLookDark", AppLookText(true));
                W("PasteLookLight", AppLookText(false));
                if (PasteAsks) W("PasteAsks", PasteAsks);
                W("PasteVerify", PasteVerify);   // (always, as the next one: Paste's check boxes change them in the file, see Merge)
                W("PasteReport", PasteReport);
                if (PasteNameAtOnce) W("PasteNameAtOnce", PasteNameAtOnce);
                if (PasteReplaceOlder) W("PasteReplaceOlder", PasteReplaceOlder);
                if (PasteInWindow) W("PasteInWindow", PasteInWindow);
                W("PasteShowFiles", PasteShowFiles);   // (always, as PasteReport: Paste's Show files changes it in the file)
                W("HistoryThin", HistoryThin);
                W("HistoryMinFolderMB", HistoryMinFolderMB);
                W("TrayMode", TrayMode);
                W("CheckEveryHours", CheckEveryHours);   // read by earlier versions
                W("TasksAtOnce", TasksAtOnce);
                W("TaskAnimation", Animation);
                W("ProgressStyle", ProgressStyle);
                W("Schedule", Schedule);
                W("ScheduleAllDrives", ScheduleAllDrives);
                W("ScheduleSelected", ScheduleSelected);
                foreach (var drive in ScheduleVolumes) W("ScheduleVolume." + drive.Key, drive.Value);
                W("ScheduleSince", ScheduleSince.Ticks);
                W("AlertGB", AlertGB);
                if (LowSpacePercent != 10) W("LowSpacePercent", LowSpacePercent);
                if (!ScanSign) W("ScanSign", false);
                W("StartInTray", StartInTray);
                W("TrayHintShown", TrayHintShown);
                W("TrayAsked", TrayAsked);
                W("RecentDays", RecentDays);
                W("WinLeft", WinLeft);
                W("WinTop", WinTop);
                W("WinDpi", WinDpi);
                W("WinWidth", WinWidth);
                W("WinHeight", WinHeight);
                W("WinMaximized", WinMaximized);
                W("WinLayout", WinLayout);
                if (!ShowNotes) W("ShowNotes", false);
                if (!SearchSuggestions) W("SearchSuggestions", false);
                if (SearchSuggestionsAsked) W("SearchSuggestionsAsked", true);
                foreach (var kv in ColumnWidths) W("Cols." + kv.Key, kv.Value);
                foreach (var kv in LastFound) W("Found." + kv.Key, kv.Value);
                for (int i = 0; i < ScanSets.Count && i < MaxSets + MostNamed; i++) W("Set." + i, ScanSets[i]);
                WriteGroups(W);
                for (int i = 0; i < RecentSearches.Count && i < MaxSearches; i++) W("Search." + i, RecentSearches[i]);
                W("RememberSearches", RememberSearches);
                for (int i = 0; i < RecentFolders.Count; i++) W("RecentFolder." + i, RecentFolders[i]);
                for (int i = 0; i < Pinned.Count; i++) W("Pin." + i, Pinned[i]);
                if (!PinsShown) W("PinsShown", false);
                if (!PinsOpen) W("PinsOpen", false);
                WriteExplore(W);
                WriteTide(W);
                WritePageCharts(W);
                WriteCommander(W);
                WriteUpdates(W);
                WriteAlerts(W);
                WriteCleanup(W);
                W("LastScan", LastScan ?? "");
            }
            return entries;
        }

        /// <summary>Pushes the preferences that the core (which knows nothing about the UI) needs.</summary>
        public void Apply()
        {
            ApplyTransferOptions();
            Snapshots.Enabled = KeepHistory && !Disabled;
            Snapshots.KeepDays = HistoryKeepDays;
            Snapshots.ThinOut = HistoryThin;
            // The level of detail is fixed (folders of 1 MB and more): snapshots taken at different levels cannot be
            // compared without showing folders as "new" that were merely too small to be recorded before.
            Snapshots.MinFolderBytes = 1L << 20;
        }

        /// <summary>Reset preferences while keeping saved and pinned locations, searches, palettes and the window position.</summary>
        public static void Reset()
        {
            var old = Current;
            old.WaitForSave();
            Current = new Settings { LastScan = old.LastScan, WinLeft = old.WinLeft, WinTop = old.WinTop, WinDpi = old.WinDpi, WinWidth = old.WinWidth, WinHeight = old.WinHeight, WinMaximized = old.WinMaximized, WinLayout = old.WinLayout };
            Current.Exclusions = old.Exclusions;
            Current._portable = old._portable;
            Current.LoadedPortable = old.LoadedPortable;
            Current.PortableUnavailable = old.PortableUnavailable;
            Current.PortableNoticeSeen = old.PortableNoticeSeen;
            Current.PasteCopyKept = old.PasteCopyKept;
            Current.ScanSets.AddRange(old.ScanSets);
            Current._groupNames = old._groupNames;
            (Current.AlertsTold, Current.AlertsBegan) = (old.AlertsTold, old.AlertsBegan);
            Current.RecentSearches.AddRange(old.RecentSearches);
            Current.Pinned.AddRange(old.Pinned);
            Current.RecentFolders.AddRange(old.RecentFolders);
            Current.CommanderSets = old.CommanderSets;
            Current.PinsShown = old.PinsShown;
            Current.PinsOpen = old.PinsOpen;
            Current.Treemap.KeepPresetsFrom(old.Treemap);
            foreach (var preset in old.ThemePresets) Current.ThemePresets.Add(preset.Key, preset.Value);
            foreach (var row in old.AddedColors) Current.AddedColors.Add(row.Key, row.Value);
            foreach (var preset in old.RenamePresets) Current.RenamePresets.Add(preset.Key, preset.Value);
            Current.Save();
            DividerSizes.Apply();
        }

        /// <summary>A set of drives and folders was scanned: it goes to the top of the list on the Overview page.</summary>
        public void RememberSet(string target)
        {
            if (!ScanSet.IsSet(target)) return;
            ScanSets.RemoveAll(x => string.Equals(x, target, StringComparison.OrdinalIgnoreCase));
            ScanSets.Insert(0, target);
            KeepSets();
            Save();
        }

        /// <summary>A scan is on screen: it is the one to open with next time (saved only when that changed).</summary>
        public void NoteShown(string target)
        {
            if (string.IsNullOrEmpty(target) || string.Equals(target, LastScan, StringComparison.OrdinalIgnoreCase)) return;
            LastScan = target;
            Save();
        }

        public void ForgetSet(string target)
        {
            if (ScanSets.RemoveAll(x => string.Equals(x, target, StringComparison.OrdinalIgnoreCase)) == 0) return;
            if (!SchedulePlaces.Any(place => place.Is(target))) NameGroup(target, null);
            Save();
        }

        /// <summary>Scan options as the user set them.</summary>
        public ScanOptions ScanOptionsFor(string path, ScanMethod? method = null) => new ScanOptions
        {
            Path = path,
            HistoryName = ScanHistory.Asked,
            // "always the fast index" needs administrator rights; without them the automatic choice applies
            Method = method ?? (ScanWith == ScanMethod.Mft && !Elevation.IsAdministrator ? ScanMethod.Auto : ScanWith),
            Threads = ScanThreads,
            Background = ScanPriority == ScanPriority.Low,
            Metric = LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk,
            RecentDays = RecentDays,
            KeepRefreshState = JournalRefresh,
            Say = Words.Get,
        };

        /// <summary>
        /// The factor everything on screen is scaled by.  "Auto" makes the app a little smaller on screens with little
        /// room - a 1920x1080 display at Windows' usual 125% text size has only 1536x824 units to work with.
        /// </summary>
        public double ScaleFactor => SizeFactor * ClampZoom(Zoom);

        public static double ClampZoom(double z) => Math.Max(0.7, Math.Min(1.6, Math.Round(z * 10) / 10));

        double SizeFactor
        {
            get
            {
                switch (UiScale)
                {
                    case UiScaleMode.Compact: return 0.88;
                    case UiScaleMode.Normal: return 1.0;
                    case UiScaleMode.Large: return 1.15;
                    default:
                        var work = SystemParameters.WorkArea;
                        if (work.Height < 760 || work.Width < 1300) return 0.8;
                        if (work.Height < 900 || work.Width < 1560) return 0.88;
                        return 1.0;
                }
            }
        }

        static T Choice<T>(Dictionary<string, string> map, string key, T fallback) where T : struct, Enum =>
            map.TryGetValue(key, out string text) && Enum.TryParse(text, true, out T value) && Enum.IsDefined(typeof(T), value) ? value : fallback;

        static double Dbl(Dictionary<string, string> m, string k) =>
            m.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !double.IsInfinity(d) ? d : double.NaN;
    }
}
