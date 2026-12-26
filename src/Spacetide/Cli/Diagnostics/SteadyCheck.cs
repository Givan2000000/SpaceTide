#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// A click on a choice of the settings changes that setting and moves nothing: every choice of every section is clicked, and
        /// what stands over it and on its own row must stay to the pixel, as must the way the page is scrolled.  What stands under
        /// it may only make room for rows that came or went.  Writes <c>&lt;output&gt;.steady.txt</c>, which ends with STEADY PASSED.
        /// </summary>
        async Task CheckSteady(string output)
        {
            // these write for Windows itself, start a helper or ask first: settings-check looks after them
            var left = new HashSet<string>(new[] { "Keep running in the system tray", "Start in the tray at sign-in", "Track changes while SpaceTide is closed",
                "Copy and move in File Explorer", "Verify moves between drives", "Skip write confirmation for moves" }.Select(Words.Get)
                .Concat(new[] { "settings-thin/", "settings-keep/", "settings-transfer-limit/", "settings-undo-history/" }));
            var report = new List<string>();
            bool passed = true;
            int clicks = 0;
            var settings = GetView<SettingsView>("settings");

            static string Said(FrameworkElement part) => System.Windows.Automation.AutomationProperties.GetName(part) is { Length: > 0 } name ? name
                : (System.Windows.Automation.AutomationProperties.GetLabeledBy(part) as TextBlock)?.Text;

            async Task Settle()
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                UpdateLayout();
            }
            // what the page shows, each under a name that stays when the section is built anew
            List<(string Name, FrameworkElement Part, Rect Box)> Now()
            {
                var content = (FrameworkElement)settings.Scroller.Content;
                var seen = new Dictionary<string, int>();
                var all = new List<(string, FrameworkElement, Rect)>();
                foreach (var part in Descendants<FrameworkElement>(content).Where(p => p.IsVisible && p is RadioButton or CheckBox or TextBlock or Button && p.ActualWidth > 0))
                {
                    if (part is TextBlock && Ancestry(part).Skip(1).Any(a => a is System.Windows.Controls.Primitives.ButtonBase)) continue;
                    string name = part.GetType().Name + " " + (part is TextBlock text ? text.Text : (part as RadioButton)?.GroupName + "/" + (Said(part) is { Length: > 0 } said ? said
                        : (part as ContentControl)?.Content as string));
                    if (part is RadioButton && part.Style == V.StyleOf("Swatch")) name += " " + ((Control)part).Background;   // (the theme's own is another one in each theme)
                    seen.TryGetValue(name, out int count);
                    seen[name] = count + 1;
                    all.Add((name + (count > 0 ? " #" + count : ""), part, part.TransformToAncestor(content).TransformBounds(new Rect(part.RenderSize))));
                }
                return all;
            }

            // (--sections theme,text: only these, so that several copies can share the work)
            string[] asked = Arg("--sections")?.Split(',') ?? settings.CategoryKeys.ToArray();
            foreach (string section in asked)
            {
                File.WriteAllLines(output + ".steady.txt", report.Append("at work on " + section));
                settings.ShowCategory(section);
                await Settle();
                foreach (string name in Now().Where(p => p.Part is RadioButton or CheckBox && p.Part.IsEnabled).Select(p => p.Name).ToList())
                {
                    var before = Now();
                    var one = before.FirstOrDefault(p => p.Name == name);
                    if (one.Part == null || !one.Part.IsEnabled || left.Any(name.Contains)) continue;
                    var back = one.Part is RadioButton radio ? before.FirstOrDefault(p => p.Part is RadioButton r && r.GroupName == radio.GroupName && r.IsChecked == true).Name : name;
                    if (one.Part is RadioButton && back == name) continue;   // (chosen already: it is clicked on the way back from another)
                    settings.Scroller.ScrollToVerticalOffset(Math.Max(0, Math.Min(settings.Scroller.ScrollableHeight, one.Box.Top - 200)));   // (further than it goes, it would follow as soon as there is room)
                    await Settle();
                    double scrolled = settings.Scroller.VerticalOffset;
                    foreach (string click in new[] { name, back })
                    {
                        var was = Now();
                        var box = (System.Windows.Controls.Primitives.ToggleButton)was.FirstOrDefault(p => p.Name == click).Part;
                        if (box == null) break;
                        double bottom = was.First(p => p.Name == click).Box.Bottom;
                        bool classic = Settings.Current.UseClassicLayout;
                        var shape = Theme.Look.Shape;
                        bool edged = Theme.Look.Edged;
                        box.IsChecked = box is RadioButton || box.IsChecked != true;
                        clicks++;
                        await Settle();
                        var now = Now().GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First().Box);
                        bool other = new[] { "uiscale", "font", "letters", "pages" }.Any(all => click.StartsWith("RadioButton settings-" + all + "/")) || classic != Settings.Current.UseClassicLayout;   // (another size of everything)
                        bool look = click.StartsWith("RadioButton settings-look") || click.StartsWith("RadioButton settings-theme/");   // (its own color comes last in the rows of colors, and the + after it makes room)
                        var moved = other ? new List<string>() : was.Where(p => !(look && p.Name.StartsWith("Button /" + Words.Get("Choose any color…"))) && !(p.Part is Button && shape != Theme.Look.Shape) && now.TryGetValue(p.Name, out var at) && !InFrame(p.Part, p.Box, at) && (Math.Abs(at.Left - p.Box.Left) > .6 || p.Part is not TextBlock && Math.Abs(at.Width - p.Box.Width) > .6
                            || p.Box.Top <= bottom && Math.Abs(at.Top - p.Box.Top) > .6)).Select(p => $"{p.Name}: {p.Box.X:0.#},{p.Box.Y:0.#} {p.Box.Width:0.#} wide -> {now[p.Name].X:0.#},{now[p.Name].Y:0.#} {now[p.Name].Width:0.#} wide").ToList();
                        // (the shapes with outlines put one round the choices of a row, which stand that much further in)
                        bool InFrame(FrameworkElement part, Rect before, Rect after) => part is RadioButton && edged != Theme.Look.Edged && Math.Abs(after.Width - before.Width) < .6 &&
                            Math.Abs(after.Left - before.Left) <= 3 && Math.Abs(after.Top + after.Height / 2 - before.Top - before.Height / 2) < .6;
                        double under = other ? 0 : was.Where(p => p.Box.Top > bottom && now.TryGetValue(p.Name, out var at) && !InFrame(p.Part, p.Box, at)).Select(p => now[p.Name].Top - p.Box.Top).DefaultIfEmpty().Max(Math.Abs);
                        int came = now.Keys.Except(was.Select(p => p.Name)).Count(), went = was.Select(p => p.Name).Except(now.Keys).Count();
                        if (under > .6 && came + went == 0) moved.Add($"what stands under it moves by {under:0.#} though no row came or went");
                        if (!other && Math.Abs(settings.Scroller.VerticalOffset - scrolled) > .6 && settings.Scroller.VerticalOffset < settings.Scroller.ScrollableHeight - 1)
                            moved.Add($"the page scrolls from {scrolled:0.#} to {settings.Scroller.VerticalOffset:0.#}");
                        scrolled = settings.Scroller.VerticalOffset;
                        if (moved.Count > 0)
                        {
                            passed = false;
                            report.Add($"FAIL {section}, {click} ({came} came, {went} went)" + string.Concat(moved.Take(6).Select(m => "\r\n     " + m)) + (moved.Count > 6 ? $"\r\n     and {moved.Count - 6} more" : ""));
                        }
                        else if (under > .6) report.Add($"rows {section}, {click}: {came} came, {went} went, what is under it moves by {under:0.#}");
                    }
                }
                report.Add($"looked through {section}");
            }
            report.Add($"{clicks} clicks");
            report.Add(passed && clicks > 3 * asked.Length ? "STEADY PASSED" : "STEADY FAILED");
            File.WriteAllLines(output + ".steady.txt", report);
        }
    }
}
#endif
