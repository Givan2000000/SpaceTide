using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view commander --action commander-clicks</c>: folders open in a panel with a double click as Windows has it, or with one
    /// click where that is chosen, by window messages as the mouse sends them.  Writes <c>x.png.clicks.txt</c>, ending CLICKS PASSED or CLICKS FAILED.
    /// </summary>
    internal static class CommanderClickCheck
    {
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern int GetDoubleClickTime();
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern int GetDlgCtrlID(IntPtr control);

        // Use the dialog's own keyboard handling. Neither question starts a transfer.
        static void PasteKeys(IntPtr owner, Action<bool, string> check)
        {
            foreach (bool no in new[] { false, true })
            {
                int first = 0, next = 0, tick = 0;
                PasteConflict.ShownForTests = window =>
                {
                    IntPtr focus = GetFocus();
                    if (++tick == 1) first = GetDlgCtrlID(focus);
                    else if (tick == 2) next = GetDlgCtrlID(focus);
                    else return true;
                    PostMessageW(focus, 0x100, (IntPtr)(tick == 1 ? 9 : 13), (IntPtr)1);   // Tab, then Enter
                    return false;
                };
                try
                {
                    bool yes = PasteConflict.Ask(owner, "Paste", @"C:\Folder", null, "Copy", no);
                    check(tick == 2 && first == (no ? 2 : 7) && next == (no ? 7 : 2) && yes == no,
                        $"Tab then Enter chooses the focused answer (first {first}, next {next}, accepted {yes})");
                }
                finally { PasteConflict.ShownForTests = null; }
            }

            int presses = 0, focused = -1;
            PasteConflict.ShownForTests = window =>
            {
                if (++presses > 1) return true;
                focused = GetDlgCtrlID(GetFocus());
                // A background conflict has no focused control until the user selects one.
                PostMessageW(window, 0x100, (IntPtr)13, (IntPtr)1);
                return false;
            };
            try
            {
                var item = new CopyConflict { Source = @"C:\From\a.txt", Destination = @"C:\To\a.txt", Remaining = 1 };
                var answer = PasteConflict.Show(owner, item, false, default);
                check(answer == ConflictChoice.Skip && presses == 1,
                    $"Enter alone leaves the existing file alone (focus {focused}, answer {answer}, ticks {presses})");
            }
            finally { PasteConflict.ShownForTests = null; }
        }

        static async Task RunningPaste(MainWindow main, CommanderView page, string output, Action<bool, string> check)
        {
            var panel = page.Current;
            var at = panel.Arrivals;
            var pause = new WorkPause();
            bool stopped = false;
            const string title = "Move to Pictures: Summer trip";
            using var card = main.ShowBusy("commander", "Moving", () => stopped = true, holdsResults: false, pause: pause, row: title, minimized: true);
            using var paste = main.Arriving(panel.Folder, card, title);
            card.Update("Moving", .45, "9 of 20 files\nBeach.png", "12 MB/s");
            await main.Capture(output + ".moving.png");
            var strip = at.Children.OfType<WorkStrip>().Single();
            var hold = V.All<ToggleButton>(strip).Single();
            var stop = V.All<Button>(strip).Single();
            check(V.All<ProgressBar>(strip).Single().Value == .45 && hold.IsVisible && stop.IsVisible && card.Minimized,
                "the progress bar and both controls follow the transfer while its card stays in Tasks");
            try
            {
                panel.Width = 220;
                panel.Height = 150;
                hold.IsChecked = true;
                hold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await main.Capture(output + ".paused.png", panel);
                var bounds = new Rect(panel.RenderSize);
                check(pause.Paused && bounds.Contains(MainWindow.Area(hold, panel)) && bounds.Contains(MainWindow.Area(stop, panel)) &&
                    V.All<TextBlock>(strip).Any(t => t.Text == title && t.ActualWidth > 20),
                    $"a small panel keeps the name, Pause and Stop ({at.ActualWidth} by {at.ActualHeight}, Stop at {MainWindow.Area(stop, panel)})");
                stop.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                check(stopped && !pause.Paused && !hold.IsEnabled && !stop.IsEnabled && card.Stopping,
                    "Stop on a paused transfer releases it to stop and disables both controls");
            }
            finally
            {
                panel.ClearValue(FrameworkElement.WidthProperty);
                panel.ClearValue(FrameworkElement.HeightProperty);
            }
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            const int move = 0x200, press = 0x201, release = 0x202, keyDown = 0x100, keyUp = 0x101, ctrl = 0x11;
            bool all = true;
            File.Delete(output + ".clicks.txt");
            void Say(string line) => File.AppendAllText(output + ".clicks.txt", line + Environment.NewLine);
            void Check(bool ok, string what)
            {
                all &= ok;
                Say((ok ? "PASS " : "FAIL ") + what);
            }
            var settings = Settings.Current;
            string root = Path.Combine(Path.GetTempPath(), "spacetide-clicks-" + Guid.NewGuid().ToString("N")), outer = Path.Combine(root, "Outer"), inner = Path.Combine(outer, "Inner");
            int drags = 0;
            var since = Stopwatch.StartNew();   // the last click
            try
            {
                Directory.CreateDirectory(Path.Combine(inner, "Innermost"));
                File.WriteAllText(Path.Combine(root, "words.txt"), "x");
                AppState.I.SetTree(null);
                settings.CommanderHidden = settings.CommanderTyping = false;
                main.ShowView("commander");
                var page = main.GetView<CommanderView>("commander");
                page.Lay("h1(1,1)");
                await page.Settled();
                var panel = page.PanelsForTest[0];
                var list = panel.Files;
                IntPtr window = new WindowInteropHelper(main).Handle;
                Walk.PointerOfMessages();
                Walk.KeysOfMessages();
                FileDrag.Dragged = (files, movable) => drags++;

                async Task Idle()
                {
                    await Task.Delay(30);
                    await main.Dispatcher.InvokeAsync(main.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    await page.Settled();
                }
                void Send(int message, Point at, bool held)
                {
                    var spot = PresentationSource.FromVisual(main).CompositionTarget.TransformToDevice.Transform(at);
                    Walk.Now(main.PointToScreen(at), held);
                    PostMessageW(window, message, (IntPtr)(held ? 1 : 0), (IntPtr)(((int)Math.Round(spot.Y) << 16) | ((int)Math.Round(spot.X) & 0xFFFF)));
                }
                async Task Click(Point at)
                {
                    Send(move, at, false);
                    await Idle();
                    Send(press, at, true);
                    await Task.Delay(40);
                    Send(release, at, false);
                    since.Restart();
                }
                // (what comes next is no double click with what was done before)
                Task Apart() => Task.Delay((int)Math.Max(1, GetDoubleClickTime() + 60 - since.ElapsedMilliseconds));
                // Both clicks are posted before the first is read: a folder that opens in between does not make them slower.
                void Twice(Point at)
                {
                    foreach (int message in new[] { press, release, press, release }) Send(message, at, message == press);
                    since.Restart();
                }
                ListViewItem Row(string name) => (ListViewItem)list.ItemContainerGenerator.ContainerFromIndex(Array.IndexOf(panel.NamesForTest, name));
                Point Name(string name)
                {
                    var row = Row(name);
                    var icon = V.All<ItemIcon>(row).First(part => part.IsVisible);
                    return icon.TranslatePoint(new Point(Reading.FromRight ? -12 : icon.ActualWidth + 12, icon.ActualHeight / 2), main);
                }
                Point Beside(string name) => Row(name) is var row ? row.TranslatePoint(new Point(row.ActualWidth - 30, row.ActualHeight / 2), main) : default;
                async Task Try(string what, string opens, string picked, Func<Task> act, string at = null)
                {
                    panel.Open(at ?? root);
                    await page.Settled();
                    panel.PickForTest("0");
                    await Apart();
                    drags = 0;
                    await Idle();
                    await act();
                    await Idle();
                    Check(panel.Folder == opens && (picked == null || panel.One?.Name == picked) && drags == 0, $"{(settings.CommanderOneClick ? "single" : "double")}: {what} (open {panel.Folder}, picked {panel.One?.Name ?? "nothing"}, drags {drags})");
                }

                foreach (var view in new[] { PanelView.Details, PanelView.List })
                {
                    panel.Open(root);
                    await page.Settled();
                    panel.View = view;
                    Say(view + ":");
                    settings.CommanderOneClick = false;
                    await Try("a click selects a folder", root, "Outer", () => Click(Name("Outer")));
                    await Try("two clicks further apart than Windows' double click only select it", root, "Outer", async () =>
                    {
                        await Click(Name("Outer"));
                        await Apart();
                        await Click(Name("Outer"));
                    });
                    await Try("two quick clicks open it", outer, null, () => { Twice(Name("Outer")); return Task.CompletedTask; });

                    settings.CommanderOneClick = true;
                    await Try("a click on the name opens a folder", outer, null, () => Click(Name("Outer")));
                    await Try("a double click out of habit opens only that folder", outer, null, () => { Twice(Name("Outer")); return Task.CompletedTask; });
                    await Try("the next click opens the folder in it", inner, null, async () =>
                    {
                        await Click(Name("Outer"));
                        await Idle();
                        await Task.Delay(320);
                        await Click(Name("Inner"));
                    });
                    if (view == PanelView.Details) await Try("a click beside the name selects it", root, "Outer", () => Click(Beside("Outer")));
                    await Try("a click with Ctrl selects it", root, "Outer", async () =>
                    {
                        var at = Name("Outer");
                        PostMessageW(window, keyDown, (IntPtr)ctrl, (IntPtr)0x1D0001);
                        await Idle();
                        await Click(at);
                        await Idle();
                        PostMessageW(window, keyUp, (IntPtr)ctrl, unchecked((IntPtr)(int)0xC01D0001));
                    });
                    await Try("a click on a file selects it", root, "words.txt", () => Click(Name("words.txt")));
                    panel.Open(root);
                    await page.Settled();
                    panel.PickForTest("0");
                    await Apart();
                    drags = 0;
                    await Idle();
                    var from = Name("Outer");
                    Send(move, from, false);
                    await Idle();
                    Send(press, from, true);
                    for (int i = 1; i <= 12; i++)
                    {
                        await Task.Delay(40);
                        Send(move, from + new Vector(4 * i, 3 * i), true);
                    }
                    Send(release, from + new Vector(48, 36), false);
                    await Idle();
                    Check(panel.Folder == root && drags == 1, $"single: a folder pulled by its name is dragged and stays closed (open {panel.Folder}, drags {drags})");
                }

                Say("Tiles:");
                panel.Open(null);
                panel.View = PanelView.Tiles;
                await page.Settled();
                await Apart();
                await Idle();
                string first = panel.NamesForTest[0];
                var tile = Row(first);
                await Click(tile.TranslatePoint(new Point(tile.ActualWidth - 12, tile.ActualHeight / 2), main));
                await Idle();
                Check(panel.Folder != null, $"single: a click anywhere on the tile of a drive opens it ({first}: {panel.Folder ?? "This PC"})");

                Say("Several panels:");
                settings.CommanderOneClick = false;
                page.Lay("h1(1,1,1)");
                await page.Settled();
                var three = page.PanelsForTest;
                var (one, two, last) = (three[0], three[1], three[2]);
                one.View = PanelView.Details;
                one.Open(outer);
                two.Open(root);
                last.Open(null);
                page.PressPanel(last);
                await page.Settled();
                await Idle();
                Point OnTab(FilePanel at) => at.Strip[0].TranslatePoint(new Point(at.Strip[0].ActualWidth / 2, at.Strip[0].ActualHeight / 2), main);
                // (where the head is free: past its tabs, before its buttons)
                Point BesideTabs(FilePanel at) => Enumerable.Range(1, 59).Select(i => new Point(at.Head.ActualWidth * i / 60, at.Head.ActualHeight / 2)).Where(spot => at.Head.InputHitTest(spot) is DependencyObject part &&
                    at.Strip.TabAt(part) < 0 && !Buttoned(part)).Select(spot => at.Head.TranslatePoint(spot, main)).DefaultIfEmpty(new Point(-1, -1)).Last();
                bool Buttoned(DependencyObject part)
                {
                    for (; part != null; part = FileDrag.Above(part)) if (part is Button) return true;
                    return false;
                }
                string Chosen() => string.Join("", three.Select(at => at.Marked ? "x" : "-")) + (page.SeveralForTest.Swap.IsEnabled ? " Swap" : "") + (page.SeveralForTest.Same.IsEnabled ? " Same" : "") +
                                   (page.SeveralForTest.Compare.IsEnabled ? " Compare" : "") + ", in use " + (Array.IndexOf(three, page.Current) + 1);
                async Task Choose(Point at)
                {
                    await Apart();
                    PostMessageW(window, keyDown, (IntPtr)ctrl, (IntPtr)0x1D0001);
                    await Idle();
                    if (three.Length > 2) Check(page.PanelCountForTest.IsVisible, "holding Ctrl shows the panel count before the click");
                    await Click(at);
                    await Idle();
                    PostMessageW(window, keyUp, (IntPtr)ctrl, unchecked((IntPtr)(int)0xC01D0001));
                    await Idle();
                }
                bool OneOutline() => three.Count(at => at.Outline.IsVisible) == 1 && page.Current.Outline.IsVisible &&
                    three.All(at => at.Head.Background == one.Head.Background && Equals(at.Strip[at.Current].Background, one.Strip[one.Current].Background));
                Check(three.All(at => at.PanelChoice.IsVisible) && OneOutline(), "three panel checkboxes, neutral headers and a single active outline");
                async Task Tick(FilePanel at)
                {
                    await Apart();
                    var box = at.PanelChoice;
                    await Click(box.TranslatePoint(new Point(box.ActualWidth / 2, box.ActualHeight / 2), main));
                    await Idle();
                }
                await Tick(one);
                await Tick(two);
                Check(Chosen() == "xx- Swap Same Compare, in use 3" && OneOutline() && page.PanelCountForTest.Content.ToString().Contains("2 / 3"),
                    "the two boxes choose the pair without moving the active panel: " + Chosen());
                PostMessageW(window, keyDown, (IntPtr)27, (IntPtr)0x10001);
                PostMessageW(window, keyUp, (IntPtr)27, unchecked((IntPtr)(int)0xC0010001));
                await Idle();
                Check(Chosen() == "---, in use 3" && !page.PanelCountForTest.IsVisible, "Escape clears the pair and the count: " + Chosen());
                await Choose(OnTab(one));
                Check(Chosen() == "x--, in use 3" && OneOutline() && one.PanelChoice.IsChecked == true, "Ctrl and a click on the tab of a panel chooses it: " + Chosen());
                var free = BesideTabs(two);
                await Choose(free);
                Check(free.X >= 0 && Chosen() == "xx- Swap Same Compare, in use 3", $"and the next one beside its tabs, so that two are chosen: {Chosen()} ({free.X:0} of {two.Head.TranslatePoint(new Point(), main).X:0} to {two.Head.TranslatePoint(new Point(two.Head.ActualWidth, 0), main).X:0}, on {(two.Head.InputHitTest(main.TranslatePoint(free, two.Head)) as FrameworkElement)?.GetType().Name})");
                await Choose(OnTab(last));
                Check(Chosen() == "xxx Same, in use 3", "and a third: " + Chosen());
                await Choose(OnTab(two));
                Check(Chosen() == "x-x Swap Same, in use 3", "once more lets that one go alone: " + Chosen());
                await Choose(OnTab(last));
                await Choose(OnTab(two));
                var swap = page.SeveralForTest.Swap;
                await Apart();
                await Click(swap.TranslatePoint(new Point(swap.ActualWidth / 2, swap.ActualHeight / 2), main));
                await Idle();
                await page.Settled();
                Check(page.PanelsForTest.SequenceEqual(new[] { two, one, last }) && Chosen() == "---, in use 3", "Swap has the two change places, and they are let go: " + Chosen());
                await Choose(OnTab(one));
                await Choose(OnTab(two));
                await Apart();
                await Click(last.Files.TranslatePoint(new Point(last.Files.ActualWidth / 2, last.Files.ActualHeight - 12), main));
                await Idle();
                Check(Chosen() == "---, in use 3", "a click in a panel that is not chosen lets them go: " + Chosen());
                page.PressPanel(last);
                page.Lay("h1(1,1)");
                await page.Settled();
                await Idle();
                three = page.PanelsForTest;
                var before = three.First(at => at != page.Current);
                await Choose(OnTab(before));
                Check(page.Current == before && !three.Any(at => at.Marked || at.PanelChoice.IsVisible) && OneOutline(), "of two panels there is nothing to choose: Ctrl and a click uses that one");
                await RunningPaste(main, page, output, Check);
                PasteKeys(window, Check);
            }
            catch (Exception e) { Check(false, e.ToString()); }
            finally
            {
                settings.CommanderOneClick = false;
                FileDrag.Dragged = null;
                try { Directory.Delete(root, true); }
                catch (IOException) { }
            }
            Say(all ? "CLICKS PASSED" : "CLICKS FAILED");
            return all;
        }
    }
}
