using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>
    /// A chart or picture of a page that is none of those of Disk usage.  Its colors are the theme's until it is given others in
    /// Settings, where it is edited as every other chart is: so it has a <see cref="ChartKind"/> too, one below zero.
    /// </summary>
    internal sealed class PageChart
    {
        internal ChartKind Kind;
        /// <summary>The page it is on, and what its settings are kept under.</summary>
        internal string Page, Key;
        /// <summary>What it is called where a page has several; null: as its page.</summary>
        internal string Name;
        /// <summary>A treemap: it can be shaded and lit, and its colors can stand for several things.</summary>
        internal bool Map;
        /// <summary>What its colors are for where each has a part of its own (<see cref="ChartColoring.Change"/>).</summary>
        internal string[] Parts;
        /// <summary>How many colors it has where these are only told apart.</summary>
        internal Func<int> Count;
        /// <summary>Its colors in the theme on show; null, or nothing for a coloring: those every chart has.</summary>
        internal Func<ChartColoring, uint[]> Usual;
        /// <summary>What a set of colors becomes in it, where some of its colors are no kind of file.</summary>
        internal Func<uint[], uint[]> Fit;

        /// <summary>The color of one of its parts that was chosen for it; 0 while it is the theme's.</summary>
        internal uint Own(int part)
        {
            if (Settings.Current.ChosenFor(Kind) is not { } look || Usual(look.Coloring) is not { } usual) return 0;
            uint color = look.Colours[part];
            return color == usual[part] ? 0 : color;
        }

        internal uint Color(int part) => Own(part) is var own && own != 0 ? own : Usual(ChartColoring.Change)[part];

        /// <summary>What this color is for; null where it only is one of several.</summary>
        internal string PartName(ChartColoring coloring, int part) =>
            Kind == PageCharts.Route && part is PageCharts.CopySpeed or PageCharts.CopyDrive ? Words.Get(part == PageCharts.CopySpeed ? "Speed" : "Destination") :
            coloring == ChartColoring.Change && part < Parts?.Length ? string.Format(Words.Get(Parts[part]), part) : null;

        internal int ColorsIn(ChartColoring coloring) => coloring != ChartColoring.Change ? 12 : Parts?.Length ?? Count();
    }

    internal static class PageCharts
    {
        // (in the order of their list, the first one being -1)
        internal const ChartKind Added = (ChartKind)(-1), Layers = (ChartKind)(-2), Line = (ChartKind)(-3), Changed = (ChartKind)(-4), Names = (ChartKind)(-5), Route = (ChartKind)(-6),
            Cleanup = (ChartKind)(-7), Recovered = (ChartKind)(-8), Speeds = (ChartKind)(-9), Compared = (ChartKind)(-10);

        /// <summary>The places of the colors that are no kind of file in the picture of a copy.</summary>
        internal const int CopySpeed = 6, CopyDrive = 7;
        /// <summary>The parts of a name that a pattern found have so many colors, then again.</summary>
        internal const int Marks = 4;

        /// <summary>What the boxes of a map of changes can stand for, as they are counted there.</summary>
        internal static readonly string[] Changes = { "New", "Grew", "Shrank", "Deleted", "Changed" };

        internal const int Count = 17;
        // (made when it is first asked for: a start with the theme's colors everywhere does without it)
        internal static readonly PageChart[] All = Numbered(new[]
        {
            new PageChart { Page = "changes", Key = "added", Name = "Bars", Parts = new[] { "Added", "Freed" },
                Usual = coloring => coloring == ChartColoring.Change ? Filled(Theme.Look.DangerText, Theme.Look.Success) : null },
            new PageChart { Page = "changes", Key = "layers", Name = "Layers" },
            new PageChart { Page = "changes", Key = "line", Name = "Line", Parts = new[] { "Line", "Area" },
                Usual = coloring => coloring == ChartColoring.Change ? Filled(Theme.Look.Text, Theme.Look.PrimaryB) : null },
            // (what is new or gone has all of its color, what only grew or shrank less, as in the list)
            new PageChart { Page = "changes", Key = "changes", Name = "Treemap", Map = true, Parts = Changes, Usual = coloring => coloring != ChartColoring.Change ? null :
                Filled(Theme.Look.Danger, Theme.Mix(Theme.Look.Danger, Theme.BucketArgb, 0.5), Theme.Mix(Theme.Look.Success, Theme.BucketArgb, 0.5), Theme.Look.Success, Theme.Look.PrimaryA) },
            new PageChart { Page = "rename", Key = "rename", Parts = new[] { "New text", "Group {0}", "Group {0}", "Group {0}", "Group {0}" },
                Usual = _ => Filled(new[] { Theme.SuccessFill(Theme.Look) }.Concat(Theme.MarkColours(Theme.Look).Lines).ToArray()) },
            new PageChart { Page = "copy", Key = "copy", Usual = _ => OfCopy(), Fit = OfSet },
            new PageChart { Page = "clean", Key = "clean", Count = () => Hues.Boxes(Theme.Look).Length, Usual = _ => Filled(Hues.Boxes(Theme.Look)) },
            new PageChart { Page = "recover", Key = "recover", Parts = new[] { "Complete", "Missing", "Restored" },
                Usual = _ => Filled(Theme.SuccessFill(Theme.Look), Theme.Look.Warning, Theme.Look.PrimaryA) },
            new PageChart { Page = "drives", Key = "drives", Parts = new[] { "Read", "Write" }, Usual = _ => Filled(Hues.Boxes(Theme.Look)) },
            new PageChart { Page = "dupes", Key = "compare", Name = "Compare 2 folders", Parts = new[] { "Same", "Changed", "Only in one" },
                Usual = _ => Filled(Theme.Look.Of(FileCategory.Images), Theme.Look.Of(FileCategory.Code), Theme.Look.Of(FileCategory.System)) },
            Map("home"), Map("files"), Map("types"), Map("delete"), Map("dupes"), Map("apps"), Map("commander"),
        });

        static PageChart Map(string page) => new PageChart { Page = page, Key = page, Name = "Treemap", Map = true };

        static PageChart[] Numbered(PageChart[] charts)
        {
            for (int i = 0; i < charts.Length; i++) charts[i].Kind = (ChartKind)(-1 - i);
            return charts;
        }

        /// <summary>The pages that draw something, in the order of their tabs.</summary>
        internal static readonly string[] Pages = { "home", "explore", "commander", "files", "types", "changes", "rename", "copy", "delete", "clean", "dupes", "apps", "recover", "drives" };
        static readonly string[] PageNames = { "Overview", "Disk usage", "File manager", "Largest files", "File types", "Disk changes", "Rename", "Copy / Move", "Delete", "Cleanup", "Duplicates", "Apps & games", "Recover", "Drive health" };

        /// <summary>The chart of this kind; null for those of Disk usage.</summary>
        internal static PageChart Of(ChartKind kind) => kind < 0 ? All[-1 - (int)kind] : null;
        internal static ChartKind Of(TideShape shape) => shape == TideShape.Changes ? Added : shape == TideShape.Layers ? Layers : Line;
        internal static TideShape? ShapeOf(ChartKind kind) => kind == Added ? TideShape.Changes : kind == Layers ? TideShape.Layers : kind == Line ? TideShape.Line : null;
        internal static ChartKind MapOf(string page) => Array.Find(All, chart => chart.Map && chart.Page == page)?.Kind ?? ChartKind.Treemap;

        internal static string PageOf(ChartKind kind) => Of(kind)?.Page ?? "explore";
        internal static string NameOfPage(string page) => Words.Get(PageNames[Array.IndexOf(Pages, page)]);
        /// <summary>The charts of a page, its map first.</summary>
        internal static ChartKind[] On(string page) => page == "explore" ? Settings.Current.ChartOrder :
            All.Where(chart => chart.Page == page).OrderBy(chart => page == "dupes" && !chart.Map).Select(chart => chart.Kind).ToArray();

        /// <summary>The name of any chart; one that is alone on its page has that of the page.</summary>
        internal static string NameOf(ChartKind kind) => Of(kind) is not { } chart ? Charts.Of(kind).Name : chart.Name == null ? NameOfPage(chart.Page) : Words.Get(chart.Name);

        /// <summary>A set has twelve colors: those after the ones it needs are the theme's for folders.</summary>
        static uint[] Filled(params uint[] first)
        {
            var colors = (uint[])Theme.Branches.Clone();
            Array.Copy(first, colors, Math.Min(first.Length, colors.Length));
            return colors;
        }

        static uint[] OfCopy()
        {
            var colors = (uint[])Theme.Look.Kinds.Clone();
            foreach (var kind in FileTypes.All) colors[ChartAppearance.Slot(kind)] = Theme.Look.Of(kind);
            (colors[CopySpeed], colors[CopyDrive]) = (Theme.Look.Accent, Theme.Look.Selection);
            return colors;
        }

        /// <summary>The drive is by far the largest area: the first color of a set, deep enough to lie under all the others.</summary>
        static uint[] OfSet(uint[] set)
        {
            var colors = (uint[])set.Clone();
            (colors[CopySpeed], colors[CopyDrive]) = (set[0], Hues.Deep(set[0]));
            return colors;
        }

        /// <summary>The color of what goes from one place to another: by its kind, or by its place among the others; null: the theme's.</summary>
        internal static uint? InCopy(FileCategory kind, int place)
        {
            if (Settings.Current.ChosenFor(Route) is not { } look) return null;
            return kind is not (FileCategory.Folder or FileCategory.Other) ? ChartAppearance.CategoryColour(look.Colours, kind) :
                place < 0 || look.ByHand ? null : Visuals.PaletteColor(look.Colours, place);
        }

        /// <summary>The boxes of Cleanup, and the rows that go with them.</summary>
        internal static uint[] Boxes(Theme.Palette look)
        {
            var usual = Hues.Boxes(look);
            return Settings.Current.ChosenFor(Cleanup) is { } chosen ? chosen.Colours.Take(usual.Length).ToArray() : usual;
        }

        /// <summary>Another text whenever a picture that is painted with the theme's brushes, or drawn again with them, gets other colors.</summary>
        internal static string Painted
        {
            get
            {
                string all = null;
                for (var kind = Names; kind >= Compared; kind--)
                    if (Settings.Current.ChosenFor(kind) is { } look) all += (int)kind + look.ColoursNow;
                return all;
            }
        }
    }

    public sealed partial class Settings
    {
        // (one is only made when it is looked at in Settings, drawn as a map or has something kept)
        readonly ChartAppearance[] _pageCharts = new ChartAppearance[PageCharts.Count];

        ChartAppearance PageAppearance(ChartKind kind) => _pageCharts[-1 - (int)kind] ??= NewAppearance(PageCharts.Of(kind));

        ChartAppearance NewAppearance(PageChart chart)
        {
            var look = new ChartAppearance(chart.Map ? ChartKind.Treemap : ChartKind.Bars, Treemap, chart.Usual, chart.Fit);
            look.Mode = chart.Map && chart.Kind != PageCharts.Changed || chart.Kind is PageCharts.Added or PageCharts.Layers or PageCharts.Route ? ColorMode.Type : ColorMode.Folder;
            if (look.Mode == ColorMode.Folder) look.Items = ChartColoring.Change;
            return look;
        }

        /// <summary>How a chart of a page is colored where other colors than the theme's were chosen for it; otherwise null.</summary>
        internal ChartAppearance ChosenFor(ChartKind kind) => _pageCharts[-1 - (int)kind] is { Chosen: true } look ? look : null;

        /// <summary>The pages whose charts have other colors than the theme's, by the first of these charts.</summary>
        internal IEnumerable<ChartKind> PagesWithOwnColors => PageCharts.Pages.Select(page => PageCharts.On(page).Where(kind =>
            kind < 0 ? ChosenFor(kind) != null : ChartsWithOwnColors.Contains(kind)).Select(kind => (ChartKind?)kind).FirstOrDefault()).OfType<ChartKind>();

        const string PageChartKey = "PageChart.", PageChartsKept = "PageCharts";
        static readonly string[] ColorFields = { "Theme", "Colours", "Preset", "Coloring" }, MapFields = { "Gradient", "Strength", "Headings", "FreeSpace", "OtherSpace" };

        /// <summary>What can be kept of the charts of the pages, for the settings that go along to another PC.</summary>
        static IEnumerable<string> PageChartKeys()
        {
            yield return PageChartsKept;
            var fields = ColorFields.Concat(Enum.GetNames(typeof(ChartColoring)).Select(coloring => "Colours." + coloring)).ToArray();
            foreach (var chart in PageCharts.All)
                foreach (string field in chart.Map ? fields.Concat(MapFields).Concat(TreemapLighting.Keys) : fields) yield return KeyOf(chart) + field;
            foreach (var (_, shape) in TideLook.Shapes)
                foreach (var option in new TideLook().Options(shape)) yield return TideKey + shape + "." + option.Key;
        }

        static string KeyOf(PageChart chart) => PageChartKey + chart.Key + ".";

        void ReadPageCharts(Dictionary<string, string> map)
        {
            // Until these had settings of their own, every map had the look of the one in Disk usage: it keeps it.
            if (!map.ContainsKey(PageChartsKept) && Treemap.LookNow != new ChartAppearance().LookNow) LikeDiskUsage();
            foreach (string key in map.Keys)
                if (key.StartsWith(PageChartKey, StringComparison.OrdinalIgnoreCase))
                {
                    ReadChosen(map);
                    return;
                }
        }

        void LikeDiskUsage()
        {
            foreach (var chart in PageCharts.All.Where(chart => chart.Map))
            {
                var look = NewAppearance(chart);
                string plain = look.LookNow;
                look.TakeLook(Treemap, byMode: chart.Kind == PageCharts.Changed);
                if (look.LookNow != plain) _pageCharts[-1 - (int)chart.Kind] = look;
            }
        }

        void ReadChosen(Dictionary<string, string> map)
        {
            var kept = map.Keys.Where(key => key.StartsWith(PageChartKey, StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var chart in PageCharts.All)
            {
                string at = KeyOf(chart);
                if (!Array.Exists(kept, key => key.StartsWith(at, StringComparison.OrdinalIgnoreCase))) continue;
                var look = PageAppearance(chart.Kind);
                string Get(string field) => map.TryGetValue(at + field, out string value) ? value : null;
                var coloring = Choice(map, at + "Coloring", look.Coloring);
                if (ColoringsOf(chart.Kind).Any(one => one.Value == coloring)) SetChartColoring(chart.Kind, coloring);
                if (Get("Theme") != null)
                {
                    look.Theme = Choice(map, at + "Theme", look.Theme);
                    if (Get("Colours") is { } colors) look.ReadColours(colors);
                    if (look.Theme == ChartTheme.Custom && Get("Preset") is { } name) look.SelectPreset(name);
                }
                look.ReadOwnColours(Get);
                if (!chart.Map) continue;
                look.Gradient = Choice(map, at + "Gradient", look.Gradient);
                look.Strength = Choice(map, at + "Strength", look.Strength);
                look.Headings = Bool(map, at + "Headings", look.Headings);
                look.FreeSpace = Bool(map, at + "FreeSpace", look.FreeSpace);
                look.OtherSpace = Bool(map, at + "OtherSpace", look.OtherSpace);
                look.Light.Read(Get);
            }
        }

        void WritePageCharts(Action<string, object> write)
        {
            write(PageChartsKept, 1);
            for (int i = 0; i < _pageCharts.Length; i++)
            {
                if (_pageCharts[i] is not { } look) continue;
                var chart = PageCharts.All[i];
                var usual = NewAppearance(chart);
                void Write(string field, object value, object before)
                {
                    if (!Equals(value, before)) write(KeyOf(chart) + field, value);
                }
                foreach (var own in look.OwnColours) Write(own.Key, own.Value, null);
                if (look.SavedTheme != usual.SavedTheme)
                {
                    Write("Theme", look.SavedTheme, null);
                    Write("Colours", look.SavedColours, "");
                    Write("Preset", look.SavedPreset, null);
                }
                Write("Coloring", look.Coloring, usual.Coloring);
                if (!chart.Map) continue;
                Write("Gradient", look.Gradient, usual.Gradient);
                Write("Strength", look.Strength, usual.Strength);
                Write("Headings", look.Headings, usual.Headings);
                Write("FreeSpace", look.FreeSpace, usual.FreeSpace);
                Write("OtherSpace", look.OtherSpace, usual.OtherSpace);
                look.Light.Write((field, value) => Write(field, value, null));
            }
        }
    }
}
