using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spacetide.Core;
using Spacetide.UI;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>The colors of the charts and pictures of each page: the theme's, until a chart is given its own.</summary>
    static class PageChartFixtures
    {
        const uint Mine = 0xFF0AF128;

        internal static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "page-charts.ini"), old = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                Dictionary<string, string> Kept(Settings of) => of.Entries().Where(e => e.Key.StartsWith("PageChart", StringComparison.Ordinal)).ToDictionary(e => e.Key, e => e.Value);
                Settings Again(Settings from)
                {
                    File.WriteAllLines(file, from.Entries().Select(e => e.Key + "=" + e.Value));
                    return Settings.Read(file);
                }

                bool named = PageCharts.All.Length == PageCharts.Count && PageCharts.All.All(chart => PageCharts.Of(chart.Kind) == chart && PageCharts.On(chart.Page).Contains(chart.Kind) && PageCharts.NameOf(chart.Kind).Length > 0) &&
                    PageCharts.Pages.All(page => PageCharts.On(page).Length > 0 && PageCharts.NameOfPage(page).Length > 0) && PageCharts.All.Select(chart => chart.Key).Distinct().Count() == PageCharts.All.Length &&
                    new[] { PageCharts.Added, PageCharts.Layers, PageCharts.Line, PageCharts.Changed, PageCharts.Names, PageCharts.Route, PageCharts.Cleanup, PageCharts.Recovered, PageCharts.Speeds, PageCharts.Compared }
                        .Select(kind => PageCharts.Of(kind).Key).SequenceEqual(new[] { "added", "layers", "line", "changes", "rename", "copy", "clean", "recover", "drives", "compare" });
                check(named, "every page that draws something has its charts, each under a name of its own");
                check(PageCharts.MapOf("commander") < 0 && PageCharts.NameOfPage("commander") == Words.Get("File manager") &&
                    PageCharts.Pages[Array.IndexOf(PageCharts.Pages, "explore") + 1] == "commander", "File manager has its own treemap immediately after Disk usage");

                // nothing is made or kept before something is changed
                File.WriteAllText(file, "Simple=True\r\n");
                var fresh = Settings.Read(file);
                check(PageCharts.All.All(chart => fresh.ChosenFor(chart.Kind) == null) && !fresh.PagesWithOwnColors.Any() && Kept(fresh).Count == 1, "without a choice every chart has the theme's colors and nothing is kept of it");
                foreach (var chart in PageCharts.All) fresh.Appearance(chart.Kind);
                check(Kept(fresh).Count == 1, "a chart that was only looked at is not kept either");

                // the maps beside the lists had the look of the one in Disk usage: they keep it, and go their own way from then on
                File.WriteAllText(file, "TreemapTheme=Lagoon\r\nTreemapGradient=Cushion\r\nTreemapStrength=Soft\r\nTreemapBrightness=120\r\nTreemapHeadings=False\r\nTreemapGrid=True\r\n");
                var before = Settings.Read(file);
                double bright = before.Treemap.Light.Brightness;
                var lagoon = (uint[])before.Treemap.ColoursFor(ChartColoring.FileTypes).Clone();
                var maps = PageCharts.All.Where(chart => chart.Map).ToArray();
                bool Alike(Settings of) => maps.All(chart =>
                {
                    var look = of.Appearance(chart.Kind);
                    return look.Gradient == TileGradient.Cushion && look.Strength == GradientStrength.Soft && look.Light.Brightness == bright && look.Light.Grid && !look.Headings &&
                        look.ColoursFor(ChartColoring.FileTypes).SequenceEqual(lagoon);
                });
                check(before.Treemap.Theme == ChartTheme.Lagoon && Alike(before) && Alike(Again(before)), "a treemap changed in an earlier version looks the same on every page, also after a restart");
                check(before.Appearance(PageCharts.Changed).ColoursFor(ChartColoring.Change).SequenceEqual(new Settings().Appearance(PageCharts.Changed).ColoursFor(ChartColoring.Change)), "what is new and what is gone keep the theme's colors");
                before.Treemap.SelectTheme(ChartTheme.Ember);
                before.Treemap.Headings = true;
                check(Alike(before) && Alike(Again(before)), "the treemap of Disk usage changes alone");

                foreach (var chart in PageCharts.All)
                {
                    var prefs = new Settings();
                    var look = prefs.Appearance(chart.Kind);
                    var modes = Settings.ColoringsOf(chart.Kind).Select(m => m.Value).DefaultIfEmpty(look.Coloring).ToArray();
                    var usual = (uint[])look.Colours.Clone();
                    int last = chart.ColorsIn(look.Coloring) - 1;
                    look.SetColour(last, Mine);
                    bool Only(Settings of) => PageCharts.All.All(other => (of.ChosenFor(other.Kind) != null) == (other == chart)) && !of.ChartsWithOwnColors.Any() &&
                        of.PagesWithOwnColors.SequenceEqual(new[] { chart.Kind }) && of.Appearance(chart.Kind).Colours[last] == Mine && of.Appearance(chart.Kind).Colours.Take(last).SequenceEqual(usual.Take(last));
                    var again = Again(prefs);
                    check(Only(prefs) && Only(again), chart.Key + ": a color of its own is only for this chart, and stays after a restart");
                    look = again.Appearance(chart.Kind);
                    foreach (var mode in modes)
                    {
                        again.SetChartColoring(chart.Kind, mode);
                        if (modes.Length > 1 && mode != modes[0]) check(look.ThemeFor(mode) != ChartTheme.Custom || mode == prefs.Appearance(chart.Kind).Coloring, chart.Key + ": the color belongs to its color mode");
                    }
                    if (modes.Length > 1) check(Again(again).Appearance(chart.Kind).Coloring == modes.Last(), chart.Key + ": what its colors stand for stays after a restart");

                    // one library of presets for all charts, those of Disk usage as well
                    prefs = new Settings();
                    look = prefs.Appearance(chart.Kind);
                    look.SetColour(0, Mine);
                    bool shared = look.SavePreset("Shared") == null && prefs.Treemap.PresetNames.Contains("Shared") && prefs.Appearance(ChartKind.Sunburst).PresetNames.Contains("Shared");
                    prefs.Appearance(ChartKind.Sunburst).SelectPreset("Shared");
                    prefs = Again(prefs);
                    shared &= prefs.Appearance(chart.Kind).SelectedPreset == "Shared" && prefs.Appearance(chart.Kind).Colours[0] == Mine && prefs.Appearance(ChartKind.Sunburst).Colours[0] == Mine;
                    check(shared, chart.Key + ": a preset saved here is there for every chart, and stays chosen after a restart");
                    check(prefs.DeleteChartPreset("Shared").OrderBy(kind => kind).SequenceEqual(new[] { chart.Kind, ChartKind.Sunburst }.OrderBy(kind => kind)) &&
                        prefs.ChosenFor(chart.Kind) == null && Again(prefs).ChosenFor(chart.Kind) == null, chart.Key + ": without the preset it has the theme's colors again");

                    // another set of colors, and back
                    look.SelectTheme(ChartTheme.Vivid);
                    bool there = look.Chosen && !look.Colours.SequenceEqual(usual);
                    look.SelectTheme(chart.Map ? ChartTheme.Tide : ChartTheme.Original);
                    check(there && !look.Chosen && look.Colours.SequenceEqual(usual), chart.Key + ": “Same as theme” brings the theme's colors back");
                }

                // what is painted with the theme's brushes is painted again only for those that are
                string plain = Painted(null);
                check(plain == null && Painted(PageCharts.Added) == null && Painted(PageCharts.Changed) == null &&
                    new[] { PageCharts.Names, PageCharts.Route, PageCharts.Cleanup, PageCharts.Recovered, PageCharts.Speeds, PageCharts.Compared }.All(kind => Painted(kind) != null), "the theme's brushes are made again when one of their pictures has other colors");

                ChartKind Editor(string query, ChartKind now = ChartKind.Sunburst) => SettingsView.EditorFor(query, now);
                check(PageCharts.All.All(chart => Editor(PageCharts.NameOfPage(chart.Page) + " " + PageCharts.NameOf(chart.Kind)) == chart.Kind) && Editor("rename") == PageCharts.Names && Editor("layers") == PageCharts.Layers &&
                    Editor("treemap", PageCharts.Names) == ChartKind.Treemap && Editor("brightness", PageCharts.MapOf("home")) == PageCharts.MapOf("home") && Editor("brightness", PageCharts.Names) == ChartKind.Treemap,
                    "the search of Settings finds the charts of each page by the page's name and their own");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", old); }

            string Painted(ChartKind? kind)
            {
                if (kind is not { } changed) return PageCharts.Painted;
                var look = Settings.Current.Appearance(changed);
                look.SetColour(0, Mine);
                string all = PageCharts.Painted;
                look.SelectTheme(PageCharts.Of(changed).Map ? ChartTheme.Tide : ChartTheme.Original);
                return all;
            }
        }
    }
}
