using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        void AddCharts(Panel page)
        {
            page.Children.Add(Section("Explore charts",
                Row("Classic treemap", "A shaded treemap below the list, with a color for each file extension.",
                    V.Button(Words.Get("Use classic treemap"), (s, e) =>
                    {
                        _main.GetView<ExploreView>("explore").UseClassicTreemap();
                        _editingChart = ChartKind.Treemap;
                        Build();
                    })),
                Row("Chart shortcuts", "The four charts that are one click away in Explore.",
                    V.Button(Words.Get("Arrange chart shortcuts…"), (s, e) =>
                    {
                        if (_main.GetView<ExploreView>("explore").ArrangeChartShortcuts(_main)) Build();
                    }))));
            page.Children.Add(Section("Customize a chart", ChartEditor()));
        }

        /// <summary>The chart being edited, beside its settings.</summary>
        ChartPreview _besideChart;

        FrameworkElement ShowChart(bool small)
        {
            var info = Charts.Of(_shownEditor);
            _besideChart = new ChartPreview(_shownEditor) { Height = small ? double.NaN : 360 };
            var scene = Scene(info.Name, _besideChart);
            if (small) return scene;
            var about = V.Text(info.About, "Caption");
            about.TextWrapping = TextWrapping.Wrap;
            return new StackPanel { Children = { scene, about } };
        }

        internal void EditChart(ChartKind kind)
        {
            _editingChart = kind;
            ShowCategory("charts");
        }

        ChartKind? _editingChart;
        ChartKind _shownEditor;
        Action _refreshChartEditor;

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
            bool spaced = Words.Code is not ("zh" or "ja" or "th" or "ko");
            int longest = 0;
            foreach (var info in Charts.All)
            {
                string name = info.Name;
                if (name.Length <= longest || !Mentions(name, spaced)) continue;
                longest = name.Length;
                fallback = info.Kind;
            }
            if (longest == 0)
                foreach (string word in TreemapTerms)
                    if (Mentions(word)) return ChartKind.Treemap;
            return fallback;
        }

        FrameworkElement[] ChartEditor()
        {
            var kind = _shownEditor = EditorKind();
            var info = Charts.Of(kind);
            var picker = Picker.Of("", "settings-edit-chart", kind, value =>
            {
                _editingChart = value;
                // An explicit choice takes precedence over a chart name in the search box.
                if (_searched && EditorKind() != value) _search.Text = Charts.Of(value).Name;
                else Build();
            }, S.ChartOrder.Select(k => (Charts.Of(k).Name, k)).ToArray());
            var rows = new List<FrameworkElement>
            {
                Row("Chart to customize", null, picker),
            };
            AddPaletteRows(kind, rows);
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
            else if (kind != ChartKind.Treemap)
            {
                var option = DetailOptions(kind);
                var appearance = S.Appearance(kind);
                rows.Add(Row(string.Format(Words.Get("{0} " + option.Name), info.Name), option.Description,
                    Choice("chart-detail", appearance.Detail, value =>
                    {
                        appearance.Detail = value;
                        _main.GetView<ExploreView>("explore").ChartAppearanceChanged(kind);
                    }, (Words.Get(option.Low), 0), (Words.Get(option.Normal), 1), (Words.Get(option.High), 2))));
            }
            return rows.ToArray();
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
