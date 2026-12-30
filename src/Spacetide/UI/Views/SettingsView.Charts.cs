using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        void AddCharts(Panel page)
        {
            var (colors, light, shows) = ChartEditor();
            page.Children.Add(Section("Customize a chart", colors));
            if (light.Count > 0) page.Children.Add(Section("Shading and light", light));
            if (shows.Count > 0) page.Children.Add(Section("What it shows", shows));
            // (beside the charts of another page they would only be in the way)
            if (!_searched && _shownEditor < 0) return;
            page.Children.Add(Section("Charts in Disk usage",
                Row("Chart shortcuts", "The four charts that are one click away in Disk usage.",
                    V.Button(Words.Get("Arrange chart shortcuts…"), (s, e) =>
                    {
                        if (_main.GetView<ExploreView>("explore").ArrangeChartShortcuts(_main)) Build();
                    }))));
        }

        internal void EditChart(ChartKind kind)
        {
            _editingChart = kind;
            ShowCategory("charts");
        }

        ChartKind? _editingChart;
        ChartKind _shownEditor;
        Action _refreshChartEditor;

        /// <summary>The one on the page now, or the one that what is searched for is about.</summary>
        ChartKind EditorKind() => EditorFor(_search.Text, _editingChart ?? S.Chart);

        static readonly string[] TreemapTerms = { "gradient", "light", "bright", "cushion", "tile height", "grid", "outline" };

        internal static ChartKind EditorFor(string query, ChartKind fallback)
        {
            if (string.IsNullOrWhiteSpace(query)) return fallback;
            // A word can continue ("brightness"), but "copies" is not Pie and "highlight" is not light.
            bool Mentions(string word, bool atWordStart = true)
            {
                for (int at = 0; (at = query.IndexOf(word, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
                    if (!atWordStart || at == 0 || !char.IsLetterOrDigit(query[at - 1])) return true;
                return false;
            }
            // The longer name wins where one includes another, for instance 3D pie.
            bool spaced = Words.Code is not ("zh" or "zh-Hant" or "ja" or "th" or "ko");
            T Longest<T>(IEnumerable<T> all, Func<T, string> name) => all.Where(one => Mentions(name(one), spaced)).OrderByDescending(one => name(one).Length).FirstOrDefault();
            // a chart of Disk usage; a page with charts of its own, and then which one; or one of these by its name alone
            string page = Longest(PageCharts.Pages, PageCharts.NameOfPage);
            if (page != null && !Charts.All.Any(chart => string.Equals(chart.Name, PageCharts.NameOfPage(page), StringComparison.OrdinalIgnoreCase)))
            {
                var on = PageCharts.On(page);
                var kind = Longest(on.Select(one => (ChartKind?)one), one => PageCharts.NameOf(one.Value));
                return kind ?? (on.Contains(fallback) ? fallback : page == "explore" ? S.Chart : on[0]);
            }
            if (Longest(Charts.All, chart => chart.Name) is { } info) return info.Kind;
            if (Longest(PageCharts.All.Where(chart => !chart.Map && chart.Name != null), chart => Words.Get(chart.Name)) is { } other) return other.Kind;
            if (TreemapTerms.Any(word => Mentions(word)) && PageCharts.Of(fallback)?.Map != true) return ChartKind.Treemap;
            return fallback;
        }

        /// <summary>The rows of the chart being edited: its colors, how it is lit, and what else can be chosen for it.</summary>
        (List<FrameworkElement> Colors, List<FrameworkElement> Light, List<FrameworkElement> Shows) ChartEditor()
        {
            var kind = _shownEditor = EditorKind();
            string name = PageCharts.NameOf(kind), on = PageCharts.PageOf(kind);
            void Edit(ChartKind value, string selector)
            {
                _editingChart = value;
                // An explicit choice takes precedence over a chart name in the search box.
                if (_searched && EditorKind() != value) _search.Text = PageCharts.NameOf(value);
                else SetSearchMode();

                // The open picker was replaced. Give the keyboard to the new one after the popup closes.
                ShowAllGroups();
                var title = Words.Get(selector);
                var control = RowWith(row => row.TitleText == title)?.Control;
                int build = _builds;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (build != _builds || !IsVisible) return;
                    if (control?.IsVisible == true) FirstFocusable(control)?.Focus();
                    else if (_searched) _search.Focus();
                }));
            }
            // every page that draws something, and its charts where it has several
            var charts = PageCharts.On(on);
            var colors = new List<FrameworkElement>
            {
                Row("Page", null, Picker.Of("", "settings-chart-page", on, page => Edit(page == "explore" ? S.Chart : PageCharts.On(page)[0], "Page"),
                    PageCharts.Pages.Select(page => (PageCharts.NameOfPage(page), page)).ToArray())),
                charts.Length < 2 ? null : Row("Chart to customize", null, Picker.Of("", "settings-edit-chart", kind, value => Edit(value, "Chart to customize"), charts.Select(k => (PageCharts.NameOf(k), k)).ToArray())),
            };
            // A search for colors must still show which page and chart the palette changes.
            foreach (var selector in colors.OfType<SettingRow>()) selector.Keys += " colors " + Words.Get("Colors");
            var (light, rows) = (new List<FrameworkElement>(), new List<FrameworkElement>());
            AddPaletteRows(kind, colors, light, rows);
            if (kind == ChartKind.FolderMap)
            {
                rows.Add(Row("Folder map levels", "How deep into your folders the map goes.",
                    Choice("folder-map-levels", S.FolderMapLevels, v =>
                    {
                        S.FolderMapLevels = v;
                        _main.GetView<ExploreView>("explore").FolderMapAppearanceChanged();
                    }, Enumerable.Range(1, FolderMapChart.LevelCount).Select(n => (n.ToString(CultureInfo.InvariantCulture), n)).ToArray())));
                rows.Add(Row("Folder map free space", "Shows how much room is left when you look at a whole drive.",
                    Toggle(S.FolderMapFreeSpace, v =>
                    {
                        S.FolderMapFreeSpace = v;
                        _main.GetView<ExploreView>("explore").FolderMapAppearanceChanged();
                    })));
            }
            else if (kind > ChartKind.Treemap || kind >= 0 && kind != ChartKind.Treemap)
            {
                var option = DetailOptions(kind);
                var appearance = S.Appearance(kind);
                rows.Add(Row(string.Format(Words.Get("{0} " + option.Name), name), option.Description,
                    Choice("chart-detail", appearance.Detail, value =>
                    {
                        appearance.Detail = value;
                        _main.GetView<ExploreView>("explore").ChartAppearanceChanged(kind);
                    }, (Words.Get(option.Low), 0), (Words.Get(option.Normal), 1), (Words.Get(option.High), 2))));
            }
            return (colors, light, rows);
        }

        static (string Name, string Description, string Low, string Normal, string High) DetailOptions(ChartKind kind)
        {
            switch (kind)
            {
                case ChartKind.Pie3D:
                case ChartKind.Pie: return ("center", null, "Solid", "Small opening", "Large opening");
                case ChartKind.Sunburst: return ("rings", "How deep into your folders the rings go.", "3", "5", "8");
                case ChartKind.Icicle: return ("columns", "How deep into your folders the columns go.", "2", "Auto", "7");
                case ChartKind.Flow: return ("levels", "How deep into your folders the bands go.", "2", "Auto", "5");
                case ChartKind.Bubbles: return ("nesting", "How deep into your folders the circles go.", "1", "3", "4");
                case ChartKind.Bars: return ("row spacing", null, "Compact", "Standard", "Roomy");
                case ChartKind.Cloud: return ("text size", null, "Small", "Standard", "Large");
                case ChartKind.Scatter: return ("dot size", null, "Small", "Standard", "Large");
                case ChartKind.Squares: return ("square size", "Smaller squares show more detail.", "Small", "Standard", "Large");
                default: return ("column width", null, "Narrow", "Standard", "Wide");
            }
        }
    }
}
