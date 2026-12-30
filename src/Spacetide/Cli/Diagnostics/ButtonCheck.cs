#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// On every page and in every section of the settings, in each shape of the buttons: what can be pressed on one line is equally
        /// high, nothing on it touches the next button, box or word (two commands without plates may stand close: each has room of its own), none stands closer to the end of its bar than the bar's own
        /// margin, and every plate begins on a whole pixel.  Each stands where it does in the first shape, as wide: a theme moves nothing.  What a dropdown says is read as well while its menu is open.  Writes <c>&lt;output&gt;.buttons.txt</c>, which ends with BUTTONS PASSED.
        /// </summary>
        async Task<bool> CheckButtons(string output)
        {
            const double Least = 6, Edge = 6;
            var report = new List<string>();
            var first = new Dictionary<string, Rect>();   // (where everything is in the first shape)
            bool passed = true;
            bool whole = VisualTreeHelper.GetDpi(this).PixelsPerDip == 1;

            string Named(FrameworkElement part)
            {
                string text = part is TextBlock block ? block.Text : part is ContentControl { Content: string content } ? content : part.Name;
                return $"{part.GetType().Name} \"{(text.Length > 0 ? text : string.Join(" < ", Ancestry(part).Where(a => a.Name.Length > 0).Take(2).Select(a => a.Name)))}\"";
            }
            // a frame round several parts is one thing to look at
            bool Frame(FrameworkElement part) => part is Border border && border.Style == V.StyleOf("SegmentHost");
            bool Pressed(FrameworkElement part) => part is Picker or TextBoxBase or Button or ToggleButton && part is not (RadioButton or CheckBox or RepeatButton or GridViewColumnHeader);
            bool Inside(FrameworkElement part) => Ancestry(part).Skip(1).Any(a => a is ButtonBase or Picker or TextBoxBase or ListViewItem or ScrollBar or GridViewColumnHeader or Expander || Frame(a));

            // a sign without a plate of its own: the empty room in it is the gap
            bool Sign(FrameworkElement part) => part is ButtonBase { Content: not string } && part.ActualWidth <= 48;
            Rect At(FrameworkElement part)
            {
                var box = new Rect(part.RenderSize);
                if (part is TextBlock text && Visuals.WidthOf(text, text.Text) is double said && said < box.Width)
                    box = new Rect(text.TextAlignment == TextAlignment.Center ? (box.Width - said) / 2 : text.TextAlignment == TextAlignment.Right ? box.Width - said : 0, 0, said, box.Height);
                return part.TransformToAncestor(RootGrid).TransformBounds(box);
            }
            bool Seen(FrameworkElement part, Rect box) => new Rect(RootGrid.RenderSize).Contains(box) &&
                Ancestry(part).OfType<ScrollContentPresenter>().All(view => At(view).Contains(box));

            bool Arrow(Path path) => path.Data != null && (path.Data == FindResource("IcChevronDown") || path.Data == FindResource("IcChevronUp"));

            void Look(ButtonShape shape, string place, FrameworkElement page)
            {
                string where = $"{shape}, {place}";
                var wrong = new List<string>();
                var all = Descendants<FrameworkElement>(page).Where(part => part.IsVisible && part.ActualWidth > 1 && part.ActualHeight > 1 && part.Opacity > 0)
                    .Where(part => (Pressed(part) || Frame(part) || part is TextBlock { Text: { Length: > 0 } }) && !Inside(part))
                    .Select(part => (Part: part, Box: At(part))).Where(p => Seen(p.Part, p.Box))
                    .Select(p => (p.Part, p.Box, Text: p.Part is TextBlock)).ToList();
                var times = new Dictionary<string, int>();
                foreach (var a in all.Where(p => !Ancestry(p.Part).Any(up => up is MemoryReadout)))   // (its figure changes by itself)
                {
                    string name = place + " " + Named(a.Part);
                    times.TryGetValue(name, out int time);
                    times[name] = time + 1;
                    name += " " + time;
                    if (shape == ButtonShape.Plain) first[name] = a.Box;
                    else if (first.TryGetValue(name, out var was) && (Math.Abs(was.Left - a.Box.Left) > .6 || Math.Abs(was.Top - a.Box.Top) > .6 || Math.Abs(was.Width - a.Box.Width) > .6))
                        wrong.Add($"{Named(a.Part)} is at {a.Box.Left:0.#}, {a.Box.Top:0.#}, {a.Box.Width:0.#} wide; it was at {was.Left:0.#}, {was.Top:0.#}, {was.Width:0.#} wide");
                }
                foreach (var a in all.Where(p => !p.Text))
                {
                    if (whole && a.Part is ButtonBase && (Math.Abs(a.Box.Left - Math.Round(a.Box.Left)) > .05 || Math.Abs(a.Box.Top - Math.Round(a.Box.Top)) > .05))
                        wrong.Add($"{Named(a.Part)} begins between pixels, at {a.Box.Left:0.##}, {a.Box.Top:0.##}");
                    var bar = Ancestry(a.Part).Skip(1).FirstOrDefault(up => up is ListTop || up is Border border && (border.Style == V.StyleOf("PaneHead") || border.Style == V.StyleOf("PageStrip")));
                    if (bar != null)
                    {
                        var round = At(bar);
                        double near = Math.Min(a.Box.Left - round.Left, round.Right - a.Box.Right);
                        if (near < Edge) wrong.Add($"{Named(a.Part)} is {near:0.#} from the end of its bar");
                    }
                    // the next one on the same line, seen the way it is read
                    var next = all.Where(b => b.Part != a.Part && b.Box.Left >= a.Box.Left + 1 && Math.Min(a.Box.Bottom, b.Box.Bottom) - Math.Max(a.Box.Top, b.Box.Top) > Math.Min(a.Box.Height, b.Box.Height) * .6)
                        .OrderBy(b => b.Box.Left).FirstOrDefault();
                    if (next.Part != null)
                    {
                        double gap = next.Box.Left - a.Box.Right;
                        bool flat = OneLine.IsCommand(a.Part) && OneLine.IsCommand(next.Part);
                        if (gap < (flat ? 2 : Least) && gap > -4 && !(Sign(a.Part) && Sign(next.Part))) wrong.Add($"{Named(a.Part)} and {Named(next.Part)} are {gap:0.#} apart");
                        if (!next.Text && gap < 60 && Math.Abs(a.Box.Height - next.Box.Height) > .6)
                            wrong.Add($"{Named(a.Part)} is {a.Box.Height:0.#} high beside {Named(next.Part)} of {next.Box.Height:0.#}");
                    }
                    var before = all.Where(b => b.Text && b.Box.Right <= a.Box.Left + 4 && Math.Min(a.Box.Bottom, b.Box.Bottom) - Math.Max(a.Box.Top, b.Box.Top) > b.Box.Height * .6)
                        .OrderByDescending(b => b.Box.Right).FirstOrDefault();
                    if (before.Part != null && a.Box.Left - before.Box.Right < Least) wrong.Add($"{Named(before.Part)} and {Named(a.Part)} are {a.Box.Left - before.Box.Right:0.#} apart");
                }
                // the choices of a switch: the one that is on and the one pointed at never touch, and the last one ends where its frame does
                foreach (var row in Descendants<Panel>(page).Where(panel => panel.IsVisible))
                {
                    var choices = row.Children.OfType<ToggleButton>().Where(b => b.IsVisible && Choice(b.Style)).Select(b => (Part: b, Box: At(b))).OrderBy(b => b.Box.Left).ToArray();
                    for (int i = 1; i < choices.Length; i++)
                        if (Math.Abs(choices[i].Box.Top - choices[i - 1].Box.Top) < 1 && choices[i].Box.Left - choices[i - 1].Box.Right < 1.9)
                            wrong.Add($"{Named(choices[i - 1].Part)} and {Named(choices[i].Part)} of a switch are {choices[i].Box.Left - choices[i - 1].Box.Right:0.#} apart");
                    if (choices.Length > 1 && VisualTreeHelper.GetParent(row) is Border host && host.Style == V.StyleOf("SegmentHost") &&
                        At(host) is Rect frame && Math.Abs(choices[0].Box.Left - frame.Left - (frame.Right - choices.Last().Box.Right)) > .6)
                        wrong.Add($"{Named(choices[0].Part)} begins {choices[0].Box.Left - frame.Left:0.#} into its switch, {Named(choices.Last().Part)} ends {frame.Right - choices.Last().Box.Right:0.#} before its end");
                }
                bool Choice(Style style) => style != null && (style == V.StyleOf("Segment") || Choice(style.BasedOn));
                uint Of(Brush brush) => brush is SolidColorBrush { Color: var c } ? (uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B) : 0;
                uint lit = Of(V.Res("SegmentOn"));
                if (Settings.Current.OwnShape == (int)ButtonShape.Plain)
                    foreach (var button in Descendants<Button>(page).Where(b => b.IsVisible && Descendants<Path>(b).Any(Arrow)).ToArray())
                    {
                        bool open = ButtonMenu.GetIsOpen(button);
                        ButtonMenu.SetIsOpen(button, true);
                        foreach (var text in Descendants<TextBlock>(button).Where(t => t.IsVisible && t.Text.Length > 0))
                            if (Theme.Contrast(Theme.Mix(lit, Of(text.Foreground), text.Opacity), lit) is var ratio && ratio < 4.5)
                                wrong.Add($"{Named(button)}: \"{text.Text}\" is hard to read while its menu is open ({ratio:0.0})");
                        ButtonMenu.SetIsOpen(button, open);
                    }
                passed &= wrong.Count == 0;
                report.Add($"{(wrong.Count == 0 ? "PASS" : "FAIL")} {where}: {all.Count(p => !p.Text)} buttons and boxes" + string.Concat(wrong.Distinct().Select(w => "\r\n     " + w)));
            }

            foreach (ButtonShape shape in Enum.GetValues(typeof(ButtonShape)).Cast<ButtonShape>().Prepend(ButtonShape.Plain))   // (the first round opens the pages)
            {
                Settings.Current.OwnShape = (int)shape;
                if (Theme.Apply(Settings.Current.Theme)) Recolor();
                foreach (string key in _navMap.Keys.ToArray())
                {
                    ShowView(key);
                    await Task.Delay(shape == ButtonShape.Plain ? 400 : 60);
                    foreach (string section in key == "settings" ? GetView<SettingsView>(key).CategoryKeys.ToArray() : new string[] { null })
                    {
                        if (section != null) GetView<SettingsView>(key).ShowCategory(section);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        UpdateLayout();
                        Look(shape, $"{key} {section}", _sheet == null ? RootGrid : SheetRoom);
                    }
                }
            }
            return FinishCheck(output + ".buttons.txt", report, "BUTTONS", passed);
        }
    }
}
#endif
