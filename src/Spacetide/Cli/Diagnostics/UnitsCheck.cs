#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// View, Units: the page on screen takes them at once. Its sizes and its maps are the same as after leaving the page
        /// and coming back to it. In bytes, the longest way to write them, none is cut. Writes <c>&lt;output&gt;.units.txt</c>, which ends with UNITS PASSED.
        /// </summary>
        async Task<bool> CheckUnits(string output)
        {
            var report = new List<string>();
            bool passed = true;
            var units = new Regex(@"\d\S* (KB|MB|GB|TB)\b(?!/s)");
            async Task Settle()
            {
                await Task.Delay(700);   // a map fades in
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            List<string> Sizes(DependencyObject page) => Descendants<TextBlock>(page).Where(t => t.IsVisible && units.IsMatch(t.Text)).Select(t => t.Text).OrderBy(t => t, StringComparer.Ordinal).ToList();
            List<(string Name, byte[] Points)> Maps(DependencyObject page) => Descendants<FrameworkElement>(page)
                .Where(e => e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0 && (e is IFolderChart || e is SquareMap || e is Views.CleanMap || e is RoutePicture)).Select(e =>
                {
                    var picture = new RenderTargetBitmap((int)Math.Ceiling(e.ActualWidth), (int)Math.Ceiling(e.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    picture.Render(e);
                    return (e.GetType().Name, Pixels(picture));
                }).ToList();

            foreach (var (key, action) in new[] { ("dupes", "copies"), ("delete", "chosen"), ("copy", "chosen"), ("clean", "build"), ("recover", "demo"), ("commander", "view:" + (int)PanelView.Details) })
            {
                ShowView(key);
                await Settle();
                (GetView(key) as IRenderPrep)?.PrepareForRender(action);
                await Task.Delay(1500);
            }
            var s = Settings.Current;
            bool dec = s.DecimalUnits, logical = s.LogicalSize;
            int maps = 0;
            foreach (string key in new[] { "home", "explore", "files", "types", "changes", "dupes", "delete", "copy", "commander", "clean", "apps", "recover", "drives" })
                foreach (var (what, change) in new (string, Action)[] { ("1 GB = 1,000 MB", () => s.DecimalUnits = !dec), ("the size of the files", () => s.LogicalSize = !logical), ("both back", () => { s.DecimalUnits = dec; s.LogicalSize = logical; }) })
                {
                    ShowView(key);
                    await Settle();
                    var page = GetView(key);
                    var before = Sizes(page);
                    SetUnits(change);
                    await Settle();
                    var now = Sizes(page);
                    var drawn = Maps(page);
                    ShowView("about");
                    await Settle();
                    ShowView(key);
                    await Settle();
                    var again = Sizes(page);
                    var redrawn = Maps(page);
                    var stale = now.Except(again).ToList();
                    var old = drawn.Count != redrawn.Count ? new[] { "maps: " + drawn.Count + " and " + redrawn.Count }
                        : drawn.Zip(redrawn, (a, b) => a.Points.SequenceEqual(b.Points) ? null : a.Name).Where(name => name != null).ToArray();
                    bool followed = what != "1 GB = 1,000 MB" || !before.SequenceEqual(now);   // (many items have one size both ways: only this one changes every page)
                    bool ok = followed && stale.Count == 0 && old.Length == 0 && now.Count > 0 && now.Count == again.Count;
                    passed &= ok;
                    maps += drawn.Count;
                    report.Add($"{(ok ? "PASS" : "FAIL")} {key}, {what}: {now.Count} sizes and {drawn.Count} maps on the page{(followed ? "" : ", none of them written the new way")}{(ok ? "" : $"; {again.Count} on coming back; not the same then: {string.Join(" | ", stale.Take(4).Concat(old))}")}");
                }
            // the same rows with longer sizes: their columns have room for them
            var whole = new Regex(@"^\W?\d[\d\W]* B$");
            int unit = s.DisplayUnit, written = 0;
            foreach (string key in new[] { "home", "explore", "files", "types", "changes", "dupes", "delete", "copy", "commander", "clean", "apps", "recover", "drives", "log" })
            {
                ShowView(key);
                await Settle();
                SetUnits(() => s.DisplayUnit = 1);
                await Settle();
                var texts = Descendants<TextBlock>(GetView(key)).Where(t => t.IsVisible && whole.IsMatch(t.Text)).ToList();
                var cut = texts.Where(t => System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(t) != null).Select(t => t.Text).ToList();
                written += texts.Count;
                passed &= cut.Count == 0;
                report.Add($"{(cut.Count == 0 ? "PASS" : "FAIL")} {key}, bytes: {texts.Count} sizes on the page, {cut.Count} of them cut {string.Join(" | ", cut.Take(4))}");
                SetUnits(() => s.DisplayUnit = unit);
            }
            if (written < 100) { passed = false; report.Add($"FAIL only {written} sizes in bytes were there to look at"); }
            // and so has what a search found, whose column gives the room back
            ShowView("explore");
            GetView<Views.ExploreView>("explore").Find.Text = "size:>1mb";
            var search = GetView<Views.ExploreView>("explore").Results;
            await Settle();
            await search.GatheringForTest;
            double narrow = search.SizeColumn.Width;
            SetUnits(() => s.DisplayUnit = 1);
            await Settle();
            double wide = search.SizeColumn.Width;
            SetUnits(() => s.DisplayUnit = unit);
            await Settle();
            bool fits = search.TotalForTest > 0 && wide > narrow && search.SizeColumn.Width == narrow;
            passed &= fits;
            report.Add($"{(fits ? "PASS" : "FAIL")} search, bytes: {search.TotalForTest} rows, their sizes {narrow}, then {wide}, then {search.SizeColumn.Width} wide");
            if (maps < 24) { passed = false; report.Add($"FAIL only {maps} maps were there to look at"); }
            return FinishCheck(output + ".units.txt", report, "UNITS", passed);
        }
    }
}
#endif
