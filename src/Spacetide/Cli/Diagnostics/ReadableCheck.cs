#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        static readonly string[] EveryPage = { "home", "explore", "search", "rename", "files", "types", "apps", "dupes", "delete", "copy", "commander", "clean", "recover", "changes", "drives", "about", "settings", "log", "scans", "errors", "notifications" };

        /// <summary>Puts something into the lists that are empty at first.</summary>
        async Task FillPages()
        {
            foreach (var (key, action) in new[] { ("rename", AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') + "|replace:SpaceTide=Tide|number|picks:1-2"), ("delete", "chosen"), ("copy", "chosen"),
                                                  ("dupes", "copies"), ("clean", "marked"), ("types", "Video"), ("changes", "oldest"), ("recover", "demo"), ("log", "") })
            {
                ShowView(key);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                (GetView(key) as IRenderPrep)?.PrepareForRender(action);
                await Task.Delay(1500);
            }
        }

        /// <summary>
        /// Every text and sign can be read on what is really drawn behind it: on every page, with a row chosen in each list and
        /// with several charts, in every look (or in the ones named, "readable-check|Mist|Dark", and on the pages named, "readable-check|commander").  The page is drawn without its
        /// words, and each word's color is held against the pixels in its place.  Writes <c>&lt;output&gt;.readable.txt</c>,
        /// which ends with READABLE PASSED, and a picture of each page with its lists filled.
        /// </summary>
        async Task<bool> CheckReadable(string output, string[] only)
        {
            var pages = EveryPage.Any(only.Contains) ? EveryPage.Where(only.Contains).ToArray() : EveryPage;
            only = only.Except(EveryPage).ToArray();
            const double Words = 4.5, Signs = 3, Off = 2.2;   // (Off: a control that cannot be used now)
            var faint = new Dictionary<string, (double Least, string Ink, List<string> Looks)>();
            var notes = new List<string>();   // (what the program said meanwhile: a note lies over the page for some seconds)
            int measured = 0, looks = 0;
            Task Idle() => Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

            void Measure(string look, string page)
            {
                RootGrid.UpdateLayout();
                var parts = Descendants<FrameworkElement>(RootGrid).Where(p => p.IsVisible && p.ActualWidth > 0 &&
                    (p is TextBlock || p is System.Windows.Shapes.Path && p.ActualWidth is > 7 and < 41)).ToList();
                var hidden = parts.Where(p => p.ReadLocalValue(OpacityProperty) == DependencyProperty.UnsetValue).ToList();
                var strengths = parts.ToDictionary(p => p, p => Ancestry(p).Aggregate(1.0, (all, at) => all * at.Opacity));
                foreach (var part in hidden) part.Opacity = 0;
                int width = (int)RootGrid.ActualWidth, height = (int)RootGrid.ActualHeight;
                double zoom = RootGrid.LayoutTransform?.Value.M11 ?? 1;   // (a larger window is drawn larger, and measured below as if it were not)
                var picture = new RenderTargetBitmap(width, height, 96 / zoom, 96 / zoom, PixelFormats.Pbgra32);
                picture.Render(RootGrid);
                foreach (var part in hidden) part.ClearValue(OpacityProperty);
                var pixels = new uint[width * height];
                picture.CopyPixels(pixels, width * 4, 0);
                uint window = Theme.Look.Bg;   // what shows where the page draws nothing

                var open = Descendants<SearchStart>(RootGrid).FirstOrDefault(p => p.IsVisible);
                var covered = open?.TransformToAncestor(RootGrid).TransformBounds(new Rect(open.RenderSize)) ?? Rect.Empty;
                if (open != null) covered.Inflate(30, 30);   // (with its shadow)
                var noted = ToastHost.IsVisible ? ToastHost.TransformToAncestor(RootGrid).TransformBounds(new Rect(ToastHost.RenderSize)) : Rect.Empty;
                if (!noted.IsEmpty)
                {
                    noted.Inflate(12, 12);
                    if (!notes.Contains(ToastSaid)) notes.Add(ToastSaid);
                }
                foreach (var part in hidden)
                {
                    var toRoot = part.TransformToAncestor(RootGrid);
                    var shown = new Rect(0, 0, width, height);
                    var shapes = new List<(Geometry Shape, GeneralTransform Into)>();   // (letters cut along a wave are looked at only on their side of it)
                    for (DependencyObject at = part; at is Visual visual && at != RootGrid; at = VisualTreeHelper.GetParent(at))
                        if (VisualTreeHelper.GetClip(visual) is Geometry clip)
                        {
                            shown.Intersect(visual.TransformToAncestor(RootGrid).TransformBounds(clip.Bounds));
                            if (clip is not RectangleGeometry) shapes.Add((clip, RootGrid.TransformToDescendant(visual)));
                        }
                    // what stands under the open panel of the search box or a note, or dimmed behind an open sheet, is not on show
                    if (open != null && !part.IsDescendantOf(open) && toRoot.TransformBounds(new Rect(part.RenderSize)).IntersectsWith(covered)) continue;
                    if (!noted.IsEmpty && !part.IsDescendantOf(ToastHost) && toRoot.TransformBounds(new Rect(part.RenderSize)).IntersectsWith(noted)) continue;
                    if (_sheet != null && !part.IsDescendantOf(SheetRoom) && toRoot.TransformBounds(new Rect(part.RenderSize)).IntersectsWith(SheetRoom.TransformToAncestor(RootGrid).TransformBounds(new Rect(SheetRoom.RenderSize)))) continue;
                    if (part is System.Windows.Shapes.Path sign)
                    {
                        // (a folder's amber is the picture of a folder, as in File Explorer, with its name beside it)
                        if (Theme.ColorOf(sign.Fill) != Theme.ColorOf(Theme.Folder)) Hold(sign.Fill, new Rect(part.RenderSize), part.ToolTip as string ?? "a sign", Signs);
                    }
                    else if (part is TextBlock block)
                    {
                        var runs = LogicalTreeHelper.GetChildren(block).OfType<Inline>().SelectMany(Runs).Where(r => !string.IsNullOrWhiteSpace(r.Text)).ToList();
                        if (runs.Count == 0 && !string.IsNullOrWhiteSpace(block.Text)) Hold(block.Foreground, new Rect(part.RenderSize), block.Text, block.Text.Length == 1 ? Signs : Words);   // (a letter in a tile is a sign)
                        foreach (var run in runs)
                        {
                            var place = run.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                            place.Union(run.ContentEnd.GetCharacterRect(LogicalDirection.Backward));
                            Hold(run.Foreground, place, run.Text, Words, run.Background as SolidColorBrush);   // (a mark behind it goes with the word)
                        }
                    }

                    void Hold(Brush brush, Rect place, string words, double least, SolidColorBrush mark = null)
                    {
                        if (!(brush is SolidColorBrush solid) || solid.Color.A == 0 || place.IsEmpty) return;
                        var seen = toRoot.TransformBounds(place);
                        seen.Intersect(shown);
                        if (seen.IsEmpty || seen.Width < 3 || seen.Height < 5) return;
                        double strength = strengths[part] * solid.Opacity * solid.Color.A / 255;
                        if (strength < 0.05) return;   // (not there for now)
                        var held = new List<(double, uint, uint)>();
                        for (int row = 1; row < 6; row++)
                            for (int column = 0; column < 12; column++)
                            {
                                int x = Math.Min(width - 1, (int)(seen.Left + (column + 0.5) * seen.Width / 12)), y = Math.Min(height - 1, (int)(seen.Top + row * seen.Height / 6));
                                if (shapes.Any(s => !s.Shape.FillContains(s.Into.Transform(new Point(x + 0.5, y + 0.5))))) continue;
                                uint behind = pixels[y * width + x] >> 24 < 128 ? window : pixels[y * width + x];
                                if (mark != null) behind = Laid(mark.Color, mark.Color.A / 255.0 * mark.Opacity, behind);
                                uint ink = Laid(solid.Color, strength, behind);
                                held.Add((Theme.Contrast(ink, behind), ink, behind));
                            }
                        if (held.Count == 0) return;
                        held.Sort((a, b) => a.Item1.CompareTo(b.Item1));
                        var (contrast, inkSeen, under1) = held[held.Count / 8];   // an eighth of the word may lie on the end of a bar
                        measured++;
                        if (contrast >= (part.IsEnabled ? least : Off) - 0.05) return;
                        string named = string.Join(" < ", Ancestry(part).Where(n => !string.IsNullOrEmpty(n.Name)).Take(3).Select(n => n.Name));
                        string key = $"{page}: \"{(words.Length > 40 ? words.Substring(0, 40) + "…" : words)}\" in {named}{(part.IsEnabled ? "" : ", off")}";
                        if (!faint.TryGetValue(key, out var known)) known = (99, null, new List<string>());
                        if (!known.Looks.Contains(look)) known.Looks.Add(look);
                        faint[key] = contrast < known.Least ? (contrast, $"#{inkSeen & 0xFFFFFF:X6} on #{under1 & 0xFFFFFF:X6}", known.Looks) : known;
                    }
                }
            }
            uint Laid(Color color, double strength, uint under) => Theme.Mix(under, (uint)(color.R << 16 | color.G << 8 | color.B), strength);
            IEnumerable<Run> Runs(Inline inline) => inline is Run run ? new[] { run } : inline is Span span ? span.Inlines.SelectMany(Runs) : new Run[0];

            Settings.Current.ExtraCharts = new[] { ChartKind.Bars, ChartKind.Squares, ChartKind.Sunburst };
            ShowView("explore");
            GetView<ExploreView>("explore").RestorePanelsForTest();
            var picked = new HashSet<Selector>();
            foreach (bool filled in new[] { false, true })   // the pages as they are at first, and with something in their lists
            {
                if (filled) await FillPages();
                bool first = true;
                foreach (bool light in new[] { false, true })
                    foreach (var look in Theme.Looks(light).Append(light ? Theme.Classic : Theme.ClassicDark))
                    {
                        if (only.Length > 0 && !only.Contains(look.Name, StringComparer.OrdinalIgnoreCase)) continue;
                        if (look == Theme.Classic || look == Theme.ClassicDark) Theme.Apply(light ? ThemeMode.Classic : ThemeMode.ClassicDark);
                        else
                        {
                            if (light) Theme.LightName = look.Name; else Theme.DarkName = look.Name;
                            Theme.Apply(light ? ThemeMode.Light : ThemeMode.Dark);
                        }
                        Recolor();
                        looks++;
                        // (the names in a map are drawn with it, on the boxes of the folders)
                        for (int level = 0; level < 3; level++)
                            foreach (var (what, ink) in new[] { ("name", Theme.Look.Text), ("size", Theme.Look.Text2) })
                                if (Theme.Contrast(ink, Theme.MapBox(level)) is double seen && seen < Words)
                                    faint[$"a map: the {what} of a folder in box {level + 1} ({look.Name})"] =
                                        (seen, $"#{ink & 0xFFFFFF:X6} on #{Theme.MapBox(level) & 0xFFFFFF:X6}", new List<string> { look.Name });
                        foreach (string key in pages)
                        {
                            ShowView(key);
                            if (first) await Task.Delay(400);
                            await Idle();
                            if (key != "settings")
                                foreach (var list in Descendants<Selector>((DependencyObject)GetView(key)).Where(l => l.IsVisible && !(l is ComboBox) && l.Items.Count > 0 && picked.Add(l)).ToList())
                                    if (list.SelectedIndex < 0) list.SelectedIndex = Math.Min(1, list.Items.Count - 1);
                            // (with filters set their buttons are lit, and one page is being arranged)
                            foreach (var menu in Descendants<FilterMenu>((DependencyObject)GetView(key))) menu.On = filled ? 2 : 0;
                            foreach (var group in Descendants<OverflowGroup>((DependencyObject)GetView(key))) FilterMenu.Light(group.More, filled);
                            ArrangeBar.Visibility = filled && key == "types" ? Visibility.Visible : Visibility.Collapsed;
                            foreach (string section in key == "settings" ? GetView<SettingsView>(key).CategoryKeys.ToArray() : new string[] { null })
                            {
                                if (section != null) GetView<SettingsView>(key).ShowCategory(section);
                                await Idle();
                                Measure(look.Name, (section == null ? key : key + ", " + section) + (filled ? " (filled)" : ""));
                            }
                            if (first && filled) await Capture(output + "." + key + ".png");
                        }
                        first = false;
                    }
            }
            var report = faint.OrderBy(f => f.Value.Least).Select(f => $"FAIL {f.Value.Least:0.00} {f.Key}, {f.Value.Ink}; in {f.Value.Looks.Count}: {string.Join(", ", f.Value.Looks.Take(4))}").ToList();
            if (Theme.FrozenForTest.Count > 0) report.Add("FAIL a page froze colors that follow the look: " + string.Join(", ", Theme.FrozenForTest));
            report.AddRange(notes.Select(said => "(a note was on show for a while: " + said + ")"));
            report.Add($"{measured:N0} words and signs held against what is behind them, in {looks / 2} looks, on empty and on filled pages");
            return FinishCheck(output + ".readable.txt", report, "READABLE",
                faint.Count == 0 && Theme.FrozenForTest.Count == 0 && measured > 1000 * looks * pages.Length / EveryPage.Length);
        }
    }
}
#endif
