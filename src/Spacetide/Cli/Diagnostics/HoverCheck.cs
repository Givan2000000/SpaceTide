#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// What can be clicked shows at a glance that the pointer is on it: on every page one of each kind of button, row and
        /// heading is pointed at, in a dark and in a light look (or in the ones named, "hover-check|Mist"), and the pixels
        /// before and after are compared.  Writes <c>&lt;output&gt;.hover.txt</c>, which ends with HOVER PASSED, and a
        /// picture of each page with all of them pointed at.
        /// </summary>
        async Task CheckHover(string output, string[] only)
        {
            const double Seen = 3.5, Share = 0.3;   // (how far apart the colors are, and over how much of the thing)
            var report = new List<string>();
            int tried = 0, weak = 0;
            var over = (DependencyPropertyKey)typeof(UIElement).GetField("IsMouseOverPropertyKey", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Task Idle() => Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

            void Point(FrameworkElement part, bool on)
            {
                foreach (var at in Descendants<UIElement>(part).Prepend(part).Where(p => p == part || p is Border || p is Panel))
                    if (on) at.SetValue(over, true); else at.ClearValue(over);
                part.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = on ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent });
                // (a list that lights several rows at once follows the pointer itself)
                if (on) part.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent });
                else ItemsControl.ItemsControlFromItemContainer(part)?.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
            }
            uint[] Pixels()
            {
                RootGrid.UpdateLayout();
                int width = (int)RootGrid.ActualWidth, height = (int)RootGrid.ActualHeight;
                var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                picture.Render(RootGrid);
                var pixels = new uint[width * height];
                picture.CopyPixels(pixels, width * 4, 0);
                return pixels;
            }

            await FillPages();
            foreach (var look in Theme.Looks(false).Append(Theme.ClassicDark).Concat(Theme.Looks(true)).Append(Theme.Classic)
                .Where(l => only.Length == 0 ? l == Theme.Looks(l.Light)[0] : only.Contains(l.Name, StringComparer.OrdinalIgnoreCase)))
            {
                if (look.Light) Theme.LightName = look.Name; else Theme.DarkName = look.Name;
                Theme.Apply(look == Theme.Classic ? ThemeMode.Classic : look == Theme.ClassicDark ? ThemeMode.ClassicDark : look.Light ? ThemeMode.Light : ThemeMode.Dark);
                Recolor();
                foreach (string key in EveryPage)
                {
                    ShowView(key);
                    await Task.Delay(500);
                    await Idle();
                    int width = (int)RootGrid.ActualWidth, height = (int)RootGrid.ActualHeight;
                    DependencyObject Hit(Point at)
                    {
                        var hit = RootGrid.InputHitTest(at) as DependencyObject;
                        while (hit is ContentElement words) hit = LogicalTreeHelper.GetParent(words);   // (a part of a text)
                        return hit;
                    }
                    bool Chosen(FrameworkElement p) => p is ListBoxItem row && row.IsSelected || (bool)p.GetValue(RangeItem.IsPickedProperty) || p is RadioButton choice && choice.IsChecked == true;
                    var parts = Descendants<FrameworkElement>(RootGrid)
                        .Where(p => (p is ButtonBase || p is ListBoxItem || p is Expander) && !(p is RepeatButton) && p.IsVisible && p.IsEnabled && p.IsHitTestVisible && !Chosen(p) && p.ActualWidth > 8 && p.ActualHeight > 8)
                        .Where(p => new Rect(0, 0, width, height).Contains(p.TransformToAncestor(RootGrid).TransformBounds(new Rect(p.RenderSize))))
                        .Where(p => Hit(p.TranslatePoint(new Point(p.ActualWidth / 2, p.ActualHeight / 2), RootGrid)) is { } hit && (hit == p || p.IsAncestorOf(hit)))   // (nothing lies over it)
                        .GroupBy(p => (p.GetType(), (p as Control).Template, p is ButtonBase && !(p is GridViewColumnHeader) ? p.Name : "")).Select(g => g.First()).ToList();
                    // (the rows first, and then the buttons that may stand in them)
                    foreach (bool rows in new[] { true, false })
                    {
                        var these = parts.Where(p => rows == p is ListBoxItem).ToList();
                        if (these.Count == 0) continue;
                        var before = Pixels();
                        foreach (var part in these) Point(part, true);
                        await Task.Delay(200);   // (a button's veil comes in slowly)
                        await Idle();
                        var after = Pixels();
                        await Capture($"{output}.{look.Name}.{key}.{(rows ? "rows" : "buttons")}.png");
                        foreach (var part in these) Point(part, false);
                        await Task.Delay(300);
                        foreach (var part in these) Hold(part, before, after);
                    }

                    void Hold(FrameworkElement part, uint[] before, uint[] after)
                    {
                        string named = part.Name.Length > 0 ? part.Name : string.Join(" < ", Ancestry(part).Where(n => !string.IsNullOrEmpty(n.Name)).Take(2).Select(n => n.Name));
                        named = $"{part.GetType().Name} {named} \"{System.Windows.Automation.AutomationProperties.GetName(part)}\"";
                        double least = part.Style == V.StyleOf("LinkButton") ? 0.08 : Share;   // (a link is its letters)
                        if (part is CheckBox tick && tick.Template.FindName("Box", tick) is FrameworkElement mark) part = mark;
                        var box = part.TransformToAncestor(RootGrid).TransformBounds(new Rect(part.RenderSize));
                        int all = 0, seen = 0;
                        double sum = 0;
                        for (int y = (int)box.Top + 1; y < (int)box.Bottom - 1; y++)
                            for (int x = (int)box.Left + 1; x < (int)box.Right - 1; x++)
                            {
                                all++;
                                uint was = before[y * width + x], now = after[y * width + x];
                                if (was == now) continue;
                                double apart = Hues.Apart(was, now);
                                if (apart >= Seen) seen++;
                                sum += apart;
                            }
                        tried++;
                        double share = seen / (double)Math.Max(1, all);
                        bool good = share >= least;
                        if (!good) weak++;
                        report.Add($"{(good ? "PASS" : "FAIL")} {look.Name}, {key}: {named} {share:P0} of it, {sum / Math.Max(1, all):0.0} apart");
                    }
                }
            }
            report.Sort();
            report.Add($"{tried} kinds of things pointed at, {weak} of them hard to see");
            report.Add(tried > 100 && weak == 0 ? "HOVER PASSED" : "HOVER FAILED");
            File.WriteAllLines(output + ".hover.txt", report);
        }
    }
}
#endif
