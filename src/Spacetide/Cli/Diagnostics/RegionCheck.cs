#if TESTS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Settings, Regional format: the list of every region opens at the chosen one with the keyboard in its search
        /// field, finds a region by its own name, by its English one and by its code, and is worked with the keyboard
        /// alone; the choice is kept, used at once by the page, and undone by "Use Windows regional format".  The window
        /// has to be active for the keyboard, so this is run where nobody works.  Writes <c>&lt;output&gt;.region.txt</c>, which
        /// ends with REGION PASSED, and pictures of the open list.
        /// </summary>
        async Task CheckRegion(string output)
        {
            var report = new List<string>();
            bool passed = true;
            void Expect(bool ok, string what)
            {
                passed &= ok;
                report.Add((ok ? "PASS " : "FAIL ") + what);
            }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            void Press(Key key)
            {
                var target = Keyboard.FocusedElement as UIElement;
                if (target == null) return;
                foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                {
                    var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key) { RoutedEvent = routed };
                    target.RaiseEvent(e);
                    if (e.Handled) return;
                }
            }
            void Picture(FrameworkElement card, string name)
            {
                var scale = VisualTreeHelper.GetDpi(RootBorder);
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * scale.DpiScaleX), (int)Math.Ceiling(card.ActualHeight * scale.DpiScaleY),
                    96 * scale.DpiScaleX, 96 * scale.DpiScaleY, PixelFormats.Pbgra32);
                bitmap.Render(card);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = File.Create(output + "." + name + ".png");
                png.Save(stream);
            }

            Activate();
            var settings = (SettingsView)GetView("settings");
            settings.ShowCategory("general");
            await Idle();
            Picker Region() => Descendants<Picker>(settings.Scroller).Single(p => p.IsVisible && p.IsLong);
            // (the button in the row, and the picture of what it changes)
            HashSet<string> Says() => new HashSet<string>(Descendants<TextBlock>(settings.Scroller).Concat(Descendants<TextBlock>(settings.ShownPreview)).Where(t => t.IsVisible).Select(t => t.Text));
            string Chosen(ListBox lines) => (lines.SelectedItem as Picker.Entry)?.Value;
            bool OnLine(ListBox lines, int index) => Keyboard.FocusedElement is ListBoxItem line && lines.ItemContainerGenerator.IndexFromContainer(line) == index;
            string start = Settings.Current.RegionalFormat;
            string startName = CultureInfo.CurrentCulture.Name;
            Expect(IsActive, "the window has the keyboard");
            Expect(Says().Any(t => Core.Region.Unmarked(t) == CultureInfo.CurrentCulture.NativeName) && Says().Contains(Format.FullDay(DateTime.Now)), "the preview names the region and shows today its way");

            var language = Descendants<Picker>(settings.Scroller).First(p => p.IsVisible && !p.IsLong);
            Expect(Math.Abs(language.ActualWidth - Region().ActualWidth) < 0.01, $"as wide as the language's: {Region().ActualWidth:0.##} and {language.ActualWidth:0.##}");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            language.PickForTest(language.Chosen);
            double simple = clock.Elapsed.TotalMilliseconds;
            await Idle();
            clock.Restart();
            var (card, search, lines) = Region().OpenForTest();
            double opened = clock.Elapsed.TotalMilliseconds;
            await Idle();
            int all = lines.Items.Count;
            Expect(all > 300 && Chosen(lines) == start, $"{all} choices, opened at the chosen one ({Chosen(lines)}) in {opened:0} ms (the language's few: {simple:0} ms)");
            Expect(search.IsKeyboardFocused, "the keyboard is in the search field");
            Expect(lines.SelectedItem != null && lines.ItemContainerGenerator.ContainerFromItem(lines.SelectedItem) is ListBoxItem shown && shown.IsVisible, "the chosen one is on screen");
            Picture(card, "open");
            Press(Key.Down);
            Expect(OnLine(lines, lines.SelectedIndex), "Down goes to the chosen line");

            Press(Key.D);
            Expect(search.IsKeyboardFocused, "a letter goes on in the search field");
            var found = new List<string>();
            foreach (var (words, first) in new[] { ("deutschland", "de-DE"), ("german germany", "de-DE"), ("de-at", "de-AT"), ("日本", "ja-JP"), ("TURKIYE türkçe", "tr-TR"), ("português brasil", "pt-BR") })
            {
                clock.Restart();
                search.Text = words;
                await Idle();
                found.Add($"{words}: {lines.Items.Count}, {(lines.Items.Count > 0 ? ((Picker.Entry)lines.Items[0]).Label : "none")}, {clock.Elapsed.TotalMilliseconds:0} ms");
                Expect(lines.Items.Count is > 0 and < 40 && Chosen(lines) == first, "found by " + found.Last());
            }
            search.Text = "zzzz";
            await Idle();
            Expect(lines.Items.Count == 0 && Descendants<TextBlock>(card).Any(t => t.IsVisible && t.Text == Words.Get("No matching items.")), "nothing found is said");
            Press(Key.Enter);
            Expect(Region().IsOpenForTest && Settings.Current.RegionalFormat == start, "Enter with nothing found changes nothing");

            search.Text = "germany";
            await Idle();
            Picture(card, "found");
            Press(Key.Down);
            Expect(OnLine(lines, 0), "Down goes to the first line found");
            Press(Key.Up);
            Expect(search.IsKeyboardFocused, "Up from it goes back to the search field");
            search.Text = "deutschland";
            await Idle();
            Press(Key.Enter);
            await Idle();
            Expect(!Region().IsOpenForTest && CultureInfo.CurrentCulture.Name == "de-DE" && Settings.Current.RegionalFormat == "de-DE", "Enter chooses it: " + CultureInfo.CurrentCulture.Name);
            Expect(await Task.Run(() => CultureInfo.CurrentCulture.Name) == "de-DE", "other threads use it too");
            Expect(Says().Contains("Deutsch (Deutschland)") && Says().Contains(Format.FullDay(DateTime.Now)) && Says().Any(t => t.Contains("1.234,56")), "the page says it at once");
            Expect(Descendants<Button>(Region()).Any(b => b.IsKeyboardFocused), "the keyboard is back on the button");

            clock.Restart();
            (card, search, lines) = Region().OpenForTest();
            report.Add($"     (opened on the page made anew in {clock.Elapsed.TotalMilliseconds:0} ms)");
            await Idle();
            Expect(Chosen(lines) == "de-DE" && lines.ItemContainerGenerator.ContainerFromItem(lines.SelectedItem) is ListBoxItem again && again.IsVisible &&
                again.FontWeight == FontWeights.SemiBold, "opened again, it is at the chosen one, which has its mark");
            Picture(card, "chosen");
            Press(Key.Escape);
            await Idle();
            Expect(!Region().IsOpenForTest && Descendants<Button>(Region()).Any(b => b.IsKeyboardFocused) && Core.Region.Chosen == "de-DE", "Esc closes it and changes nothing");

            clock.Restart();
            (card, search, lines) = Region().OpenForTest();
            report.Add($"     (opened again in {clock.Elapsed.TotalMilliseconds:0} ms)");
            await Idle();
            Expect(((Picker.Entry)lines.Items[0]).Value == "", "Windows' own is the first");
            search.Text = Words.Get("Use Windows regional format");
            await Idle();
            Press(Key.Enter);
            await Idle();
            Expect(Core.Region.Chosen == "" && Settings.Current.RegionalFormat == "" && CultureInfo.CurrentCulture.Name == Core.Region.OfWindows().Name,
                "and is used again: " + CultureInfo.CurrentCulture.Name);
            Core.Region.Use(startName);
            FormatsChanged();

            report.Add(passed ? "REGION PASSED" : "REGION FAILED");
            File.WriteAllLines(output + ".region.txt", report);
            if (!passed) throw new InvalidOperationException("The regional format check failed. See " + output + ".region.txt.");
        }
    }
}
#endif
