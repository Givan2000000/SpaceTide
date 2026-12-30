using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        /// <summary>
        /// <c>--render x.png --sample-data --view settings --action page-charts-check</c>: every chart of every page in Settings ›
        /// Charts.  Whatever is changed is seen at once in the picture beside it, only that chart changes, and "Same as theme"
        /// brings the picture back as it was.  Writes <c>x.png.page-charts.txt</c>, ending PAGE CHARTS PASSED or PAGE CHARTS FAILED.
        /// </summary>
        internal async Task<bool> CheckPageCharts(string output)
        {
            var log = new List<string>();
            bool all = true;
            void Check(bool ok, string what)
            {
                all &= ok;
                log.Add((ok ? "PASS  " : "FAIL  ") + what);
            }
            async Task Idle()
            {
                for (int i = 0; i < 3; i++) await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            IEnumerable<T> Parts<T>(DependencyObject of) where T : DependencyObject
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(of); i++)
                {
                    var child = VisualTreeHelper.GetChild(of, i);
                    if (child is T found) yield return found;
                    foreach (var nested in Parts<T>(child)) yield return nested;
                }
            }
            FrameworkElement Preview() => (FrameworkElement)(_besideSlot.Child ?? _above.Child);
            byte[] Picture()
            {
                var shown = Preview();
                shown.UpdateLayout();
                int width = (int)Math.Ceiling(shown.ActualWidth), height = (int)Math.Ceiling(shown.ActualHeight);
                var drawing = new DrawingVisual();
                using (var dc = drawing.RenderOpen()) dc.DrawRectangle(new VisualBrush(shown) { Stretch = Stretch.None }, null, new Rect(0, 0, width, height));
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(drawing);
                var pixels = new byte[width * height * 4];
                bitmap.CopyPixels(pixels, width * 4, 0);
                return pixels;
            }
            SettingRow RowOf(string title) => Parts<SettingRow>(this).FirstOrDefault(row => row.IsVisible && row.TitleText == Words.Get(title));
            RadioButton Tile(string name) => Parts<RadioButton>(RowOf("Colors")).Single(tile => Equals(tile.Tag, Words.Get(name)));
            string Source() => Parts<TextBlock>(RowOf("Colors")).Skip(1).First().Text;
            async Task Pick(ToggleButton button)
            {
                button.IsChecked = true;
                await Idle();
            }

            foreach (string page in PageCharts.Pages)
                foreach (var kind in page == "explore" ? new[] { ChartKind.Treemap, ChartKind.Sunburst, ChartKind.FolderMap } : PageCharts.On(page))
                {
                    string what = page + ", " + PageCharts.NameOf(kind);
                    EditChart(kind);
                    await Idle();
                    var pages = ((Picker)RowOf("Page").Control).Choices;
                    var charts = (RowOf("Chart to customize")?.Control as Picker)?.Choices;
                    Check(pages.Count == PageCharts.Pages.Length && Equals(pages.Single(choice => choice.IsChecked == true).Content, PageCharts.NameOfPage(page)) &&
                        (PageCharts.On(page).Length == 1 ? charts == null : charts.Count == PageCharts.On(page).Length && Equals(charts.Single(choice => choice.IsChecked == true).Content, PageCharts.NameOf(kind))),
                        what + ": the page and the chart are chosen, the chart only where there are several");
                    var appearance = S.Appearance(kind);
                    var before = Picture();
                    int parts = PageCharts.Of(kind)?.ColorsIn(appearance.Coloring) ?? (kind == ChartKind.FolderMap ? FolderMapChart.LevelCount : 12);
                    int chips = Parts<Button>(RowOf("Single colors")).Count();
                    Check(before.Any(value => value != 0) && chips == parts && Parts<Button>(RowOf("Single colors")).All(chip => AutomationProperties.GetName(chip).Length > 9), $"{what}: a picture of it, and {parts} colors with names ({chips})");

                    var others = PageCharts.All.Where(other => other.Kind != kind).ToDictionary(other => other.Kind, other => S.Appearance(other.Kind).ColoursNow);
                    string first = kind == ChartKind.FolderMap ? "Default" : "Same as theme", said = Source();
                    await Pick(Tile("Vivid"));
                    var vivid = Picture();
                    Check(appearance.Chosen && !vivid.SequenceEqual(before) && Source() == string.Format(Words.Get("Uses {0} instead of your theme’s colors."), Words.Get("Vivid")) && Tile("Vivid").IsChecked == true, what + ": other colors are in the picture at once, and it says so");
                    Check(others.All(other => S.Appearance(other.Key).ColoursNow == other.Value), what + ": the other charts keep theirs");
                    await Pick(Tile(first));
                    Check(!appearance.Chosen && Picture().SequenceEqual(before) && Source() == said, what + ": “" + first + "” brings the picture back as it was");

                    // a color changed by hand: every one of them is somewhere in the picture where each has a part of its own
                    int seen = 0;
                    for (int i = 0; i < parts; i++)
                    {
                        appearance.SetColour(i, i % 2 == 0 ? 0xFFFF00FF : 0xFF00FFAA);
                        ChartChanged(kind);
                        _refreshChartEditor();
                        await Idle();
                        if (!Picture().SequenceEqual(before)) seen++;
                        await Pick(Tile(first));
                    }
                    bool each = PageCharts.Of(kind) is { } chart && (chart.Parts != null && appearance.Coloring == ChartColoring.Change || kind == PageCharts.Cleanup);
                    Check(each ? seen == parts : seen >= 3, $"{what}: single colors are seen in the picture ({seen} of {parts})");

                    var by = RowOf("Color by");
                    Check((by != null) == (Settings.ColoringsOf(kind).Count() > 1), what + ": a color mode only where there are several");
                    if (by != null)
                    {
                        var modes = Parts<RadioButton>(by).ToArray();
                        var pictures = new List<byte[]>();
                        foreach (var mode in modes)
                        {
                            await Pick(mode);
                            pictures.Add(Picture());
                        }
                        Check(modes.Length == Settings.ColoringsOf(kind).Count() && pictures.Skip(1).All(picture => !picture.SequenceEqual(pictures[0])), what + ": each color mode is seen in the picture");
                        await Pick(modes.First(mode => mode.IsChecked != null && Equals(mode.Content, Settings.ColoringsOf(kind).First().Name)));
                        S.SetChartColoring(kind, new Settings().Appearance(kind).Coloring);
                        ChartChanged(kind);
                        Build();
                        await Idle();
                    }

                    bool map = PageCharts.Of(kind)?.Map ?? kind == ChartKind.Treemap;
                    Check((RowOf("Treemap gradient") != null) == map && (RowOf("Treemap brightness") != null) == map, what + ": shading and light only for a treemap");
                    if (map)
                    {
                        before = Picture();
                        var flat = Parts<RadioButton>(RowOf("Treemap gradient")).ToArray();
                        await Pick(flat.Last());
                        bool shaded = !Picture().SequenceEqual(before);
                        await Pick(flat.First());
                        var headings = Parts<CheckBox>(RowOf("Treemap folder names")).Single();
                        headings.IsChecked = false;
                        await Idle();
                        bool named = !Picture().SequenceEqual(before) && !appearance.Headings;
                        headings.IsChecked = true;
                        await Idle();
                        Check(shaded && named && Picture().SequenceEqual(before), what + ": its shading and its folder names are seen in the picture, and go back");
                    }
                }

            // the theme's own colors, put without a look at the charts, are the ones these say they have
            bool Has(string brush, ChartKind kind, int part) => ((SolidColorBrush)Theme.Live(brush)).Color == Visuals.FromArgb(PageCharts.Of(kind).Color(part));
            Check(PageCharts.Painted == null && Has("NewNames", PageCharts.Names, 0) && Has("CopySpeed", PageCharts.Route, PageCharts.CopySpeed) && Has("CopyDrive", PageCharts.Route, PageCharts.CopyDrive) &&
                Has("RecoverIntact", PageCharts.Recovered, 0) && Has("RecoverLost", PageCharts.Recovered, 1) && Has("RecoverDone", PageCharts.Recovered, 2), "the brushes of a theme have the colors its charts say they have");

            // the way there from the pages that hold no colors themselves
            foreach (var (section, kind) in new[] { ("changes", PageCharts.Of(TideLook.Shape)), ("explore", S.Chart) })
            {
                ShowCategory(section);
                await Idle();
                bool picture = Preview() != null;
                RowOf("Chart colors").Control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Idle();
                Check(picture && Shown.Key == "charts" && _shownEditor == kind, section + ": “Chart colors” leads to the chart it has now, with a picture on both pages");
            }
            S.Appearance(PageCharts.Route).SelectTheme(ChartTheme.Lagoon);
            if (Theme.Apply(S.Theme)) _main.Recolor();
            ShowCategory("theme");
            await Idle();
            var uses = RowOf("Charts");
            Check(uses?.AboutText == string.Format(Words.Get("Other colors: {0}"), PageCharts.NameOfPage("copy")), "the theme's page names the page whose charts have other colors");
            uses?.Control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Idle();
            Check(Shown.Key == "charts" && _shownEditor == PageCharts.Route, "and leads there");
            S.Appearance(PageCharts.Route).SelectTheme(ChartTheme.Original);
            if (Theme.Apply(S.Theme)) _main.Recolor();

            log.Add(all ? "PAGE CHARTS PASSED" : "PAGE CHARTS FAILED");
            File.WriteAllLines(output + ".page-charts.txt", log);
            return all;
        }
    }
}
