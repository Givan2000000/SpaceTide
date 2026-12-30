using System;
using System.Collections.Generic;
using System.Windows;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    internal struct ChartDisplay
    {
        internal bool? Labels, FreeSpace, OtherSpace, Legend;
        internal int Levels;   // zero uses the chart's default (adaptive for Icicle)
        internal ChartColoring? Coloring;

        internal static int MaxLevels(ChartKind kind) => kind switch
        {
            ChartKind.FolderMap => FolderMapChart.LevelCount,
            ChartKind.Sunburst => SunburstChart.LevelCount,
            ChartKind.Icicle => IcicleChart.LevelCount,
            ChartKind.Treemap => TreemapChart.DefaultDepth + 1,
            _ => 0,
        };
    }

    internal enum BarComparison { Both, Location, Parent }

    /// <summary>Folder icons use the leading type by space or file count, or one color for all folders.</summary>
    internal enum FolderColoring { Contents, One, Count }

    /// <summary>How the scan's threads share the processor with other programs: as any program does, or giving way to
    /// them (games and video stay smooth; a scan may take longer while they are busy).</summary>
    public enum ScanPriority { Normal, Low }

    /// <summary>The settings of Explore's filters and share bars, the treemap's light, and the scan's priority.</summary>
    public sealed partial class Settings
    {
        /// <summary>What Explore leaves out of its view of a scan (every other page sees all of it).</summary>
        internal readonly ItemFilter ExploreFilter = new ItemFilter();
        internal TreemapLighting TreemapLight => Treemap.Light;
        internal BarColoring Bars = BarColoring.Kinds;
        internal FolderColoring FolderColors;
        internal readonly uint[] FolderInks = new uint[(int)FileCategory.Folder + 1];
        internal uint FolderInk => FolderInks[(int)FileCategory.Folder];
        internal string ExploreSort = "size";
        internal bool ExploreDescending = true;
        /// <summary>The column every location opens sorted by, one of <see cref="DefaultSorts"/>: that column is always in the list.</summary>
        internal string ExploreDefaultSort = "size";
        internal static readonly string[] DefaultSorts = { "size", "name", "files", "changed" };
        /// <summary>The order last chosen goes along to the next location, and to the next start.</summary>
        internal bool ExploreKeepSort;
        internal BarComparison CompareBars = BarComparison.Location;
        internal FolderLevels FolderLevels;
        internal int BoldFolderPercent;

        internal FontWeight FolderWeight(double fraction) =>
            BoldFolderPercent > 0 && fraction >= BoldFolderPercent / 100.0 ? FontWeights.Bold : FontWeights.Normal;
        internal bool ExploreChartVisible = true;
        /// <summary>The folder list beside the charts; hidden, the charts have the whole page.</summary>
        internal bool ExploreTreeVisible = true;
        internal readonly ChartDisplay[][] ChartDisplays = new ChartDisplay[Charts.MostPanels + 1][];
        internal readonly uint[] BarLevels = new uint[ShareBars.LevelCount];   // 0: the theme's
        public ScanPriority ScanPriority;

        internal ChartColoring ChartColoringFor(ChartKind kind) => Appearance(kind).Coloring;

        /// <summary>What the colors of a chart can stand for, in the order they are offered everywhere: how it comes first.</summary>
        internal static IEnumerable<(string Name, ChartColoring Value)> ColoringsOf(ChartKind kind)
        {
            if (kind == ChartKind.FolderMap) yield break;   // (its colors are the levels of the folders)
            var types = (Words.Get("File types"), ChartColoring.FileTypes);
            if (PageCharts.Of(kind) is { } chart)
            {
                if (kind == PageCharts.Changed) yield return (Words.Get("Change"), ChartColoring.Change);
                if (chart.Map) yield return types;
                if (chart.Map) yield return (Words.Get("Folders"), ChartColoring.Items);
                if (chart.Map && kind != PageCharts.Changed) yield return (Words.Get("Activity"), ChartColoring.Activity);
                if (kind != PageCharts.Added) yield break;
                yield return (Words.Get("Folders"), ChartColoring.FileTypes);
                yield return (Words.Get("Change"), ChartColoring.Change);
                yield break;
            }
            if (kind == ChartKind.Treemap)
            {
                yield return types;
                yield return (Words.Get("Extensions"), ChartColoring.Extensions);
            }
            yield return (Words.Get("Items"), ChartColoring.Items);
            if (kind == ChartKind.Sunburst)
            {
                yield return (Words.Get("Folders"), ChartColoring.Folders);
                yield return (Words.Get("Files"), ChartColoring.Files);
            }
            if (kind != ChartKind.Treemap) yield return types;
            yield return (Words.Get("Activity"), ChartColoring.Activity);
        }

        internal void SetChartColoring(ChartKind kind, ChartColoring coloring)
        {
            var appearance = Appearance(kind);
            appearance.Mode = ChartAppearance.ModeFor(coloring);
            if (appearance.Mode == ColorMode.Folder) appearance.Items = coloring;
        }

        void ReadExplore(Dictionary<string, string> map)
        {
            string Get(string key) => map.TryGetValue(key, out string value) ? value : null;
            ExploreFilter.Read(Get);
            TreemapLight.Read(Get);
            // Earlier versions had the bars in a column, by level or in the accent: what was their usual look becomes today's,
            // colours someone picked stay.
            bool own = Get("BarLevelColours") != null;
            Bars = map.ContainsKey("RowBars") || own ? Choice(map, "BarColoring", BarColoring.Kinds) : BarColoring.Kinds;
            ReadLook(map);
            FolderColors = Choice(map, "FolderColors", FolderColoring.Contents);
            var inks = Get("FolderIconColors")?.Split(',');
            if (inks?.Length == FolderInks.Length)
                for (int i = 0; i < inks.Length; i++) FolderInks[i] = TreemapLighting.Colour(inks[i]);
            ExploreTreeVisible = Bool(map, "ExploreTreeVisible", true);
            ExploreSort = Get("ExploreSort") ?? "size";
            ExploreDescending = Bool(map, "ExploreDescending", true);
            ExploreDefaultSort = Array.Find(DefaultSorts, key => key == Get("ExploreDefaultSort")) ?? "size";
            ExploreKeepSort = Bool(map, "ExploreKeepSort", false);
            CompareBars = Choice(map, "BarComparison", BarComparison.Location);
            FolderLevels = Choice(map, "FolderLevels", FolderLevels.Lines);
            int percent = Int(map, "BoldFolderPercent", 0);
            BoldFolderPercent = percent is 5 or 10 or 25 or 50 ? percent : 0;
            ExploreChartVisible = Bool(map, "ExploreChartVisible", true);
            Array.Copy(ShareBars.Read(Get("BarLevelColours")), BarLevels, ShareBars.LevelCount);
            ScanPriority = Choice(map, "ScanPriority", ScanPriority.Normal);
            for (int pane = 0; pane <= ExtraCharts.Length; pane++)
                foreach (var chart in Charts.All)
                {
                    string key = $"ChartPane.{pane}.{chart.Kind}.";
                    var options = new ChartDisplay
                    {
                        Labels = TryBool(key + "Labels"),
                        Levels = Math.Max(0, Math.Min(ChartDisplay.MaxLevels(chart.Kind), Int(map, key + "Levels", 0))),
                        FreeSpace = TryBool(key + "FreeSpace"),
                        OtherSpace = TryBool(key + "OtherSpace"),
                        Legend = TryBool(key + "Legend"),
                    };
                    if (Enum.TryParse(Get(key + "Coloring"), out ChartColoring coloring) && Enum.IsDefined(typeof(ChartColoring), coloring))
                        options.Coloring = coloring;
                    if (options.Labels.HasValue || options.Levels > 0 || options.Coloring.HasValue || options.FreeSpace.HasValue ||
                        options.OtherSpace.HasValue || options.Legend.HasValue)
                        (ChartDisplays[pane] ??= new ChartDisplay[Charts.All.Length])[(int)chart.Kind] = options;
                }

            bool? TryBool(string key) => bool.TryParse(Get(key), out bool value) ? value : (bool?)null;
        }

        void WriteExplore(Action<string, object> w)
        {
            ExploreFilter.Write(w);
            TreemapLight.Write(w);
            w("BarColoring", Bars);
            WriteLook(w);
            if (FolderColors != FolderColoring.Contents) w("FolderColors", FolderColors);
            if (Array.Exists(FolderInks, c => c != 0))
                w("FolderIconColors", string.Join(",", Array.ConvertAll(FolderInks, c => c == 0 ? "" : (c & 0xFFFFFF).ToString("X6"))));
            if (!ExploreTreeVisible) w("ExploreTreeVisible", false);
            if (ExploreSort != "size") w("ExploreSort", ExploreSort);
            if (!ExploreDescending) w("ExploreDescending", false);
            if (ExploreDefaultSort != "size") w("ExploreDefaultSort", ExploreDefaultSort);
            if (ExploreKeepSort) w("ExploreKeepSort", true);
            if (CompareBars != BarComparison.Location) w("BarComparison", CompareBars);
            if (FolderLevels != FolderLevels.Lines) w("FolderLevels", FolderLevels);
            if (BoldFolderPercent != 0) w("BoldFolderPercent", BoldFolderPercent);
            if (!ExploreChartVisible) w("ExploreChartVisible", false);
            string levels = ShareBars.Save(BarLevels);
            if (levels != null) w("BarLevelColours", levels);
            if (ScanPriority != ScanPriority.Normal) w("ScanPriority", ScanPriority);
            for (int pane = 0; pane <= ExtraCharts.Length; pane++)
            {
                var displays = ChartDisplays[pane];
                if (displays == null) continue;
                foreach (var chart in Charts.All)
                {
                    var options = displays[(int)chart.Kind];
                    string key = $"ChartPane.{pane}.{chart.Kind}.";
                    if (options.Labels.HasValue) w(key + "Labels", options.Labels.Value);
                    if (options.Levels != 0) w(key + "Levels", options.Levels);
                    if (options.Coloring.HasValue) w(key + "Coloring", options.Coloring.Value);
                    if (options.FreeSpace.HasValue) w(key + "FreeSpace", options.FreeSpace.Value);
                    if (options.OtherSpace.HasValue) w(key + "OtherSpace", options.OtherSpace.Value);
                    if (options.Legend.HasValue) w(key + "Legend", options.Legend.Value);
                }
            }
        }
    }
}
