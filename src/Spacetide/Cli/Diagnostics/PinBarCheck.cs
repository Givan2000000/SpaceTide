using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DefineDosDeviceW(uint flags, string letter, string path);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr change, IntPtr data);

        /// <summary>A pinned drive that is pulled out and plugged in again.  A letter that stands for a folder for this long is the drive: Windows
        /// lists it, answers at it, and does not any more.  It tells nobody of it, so this window is told here, as with a real one.</summary>
        async Task CheckPinnedDrive(Action<bool, string> check, Func<Task> settled, CommanderView page, PinBar bar, FilePanel panel, string root, Func<string> said, Func<string, string> away)
        {
            const uint Remove = 2, Exactly = 4, Quietly = 8;
            var taken = Directory.GetLogicalDrives();
            char free = Enumerable.Range('M', 14).Select(c => (char)c).LastOrDefault(c => c != 'Q' && !taken.Contains(c + @":\"));
            if (free == 0) { check(false, "Files: no letter is free to try a drive that is pulled out"); return; }
            string letter = free + ":", drive = letter + "\\", photos = drive + "Photos", stick = Path.Combine(root, "Stick"), nothing = Path.Combine(root, "Nothing"), behind = null;
            Directory.CreateDirectory(Path.Combine(stick, "Photos", "Summer"));
            void Leave()
            {
                if (behind != null) DefineDosDeviceW(Remove | Exactly | Quietly, letter, behind);
                behind = null;
            }
            void Stand(string folder)
            {
                Leave();
                if (!DefineDosDeviceW(Quietly, letter, folder)) throw new System.ComponentModel.Win32Exception();
                behind = folder;
            }
            async Task Tell(bool came)
            {
                var data = Marshal.AllocHGlobal(20);
                try
                {
                    foreach (var (at, value) in new[] { (0, 20), (4, 2), (8, 0), (12, 1 << free - 'A'), (16, 0) }) Marshal.WriteInt32(data, at, value);
                    SendMessageW(new System.Windows.Interop.WindowInteropHelper(this).Handle, 0x219, (IntPtr)(came ? 0x8000 : 0x8004), data);
                }
                finally { Marshal.FreeHGlobal(data); }
                await settled();
                await Task.Delay(300);
                await settled();
            }
            // (by its name, where that is known: "Backup (L:)")
            string Named() => LocationButton.DriveName(drive).TrimEnd('\\') is var name && name.Contains(letter) ? name : "a name without " + letter;
            bool Bright(int place) => ((StackPanel)bar.PinsForTest[place].Content).Children[0].Opacity == 1;
            async Task Click(int place)
            {
                bar.PinsForTest[place].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await settled();
                await Task.Delay(100);
                await settled();
            }
            var pinned = Settings.Current.Pinned.ToArray();
            string before = panel.Folder;
            try
            {
                Stand(stick);
                Settings.Current.Pinned.Clear();
                Settings.Current.Pinned.AddRange(new[] { drive, photos });
                await Tell(true);
                check(Bright(0) && Bright(1), "Files: the pins of a drive that is plugged in are bright");
                await Click(1);
                check(panel.Folder == photos && said() == "nothing" && panel.Has("Summer"), "Files: a pin on it opens: " + panel.Folder + ", " + said());

                // pulled out, and Windows has not told: the click finds it out
                Leave();
                await Click(1);
                check(panel.Folder == photos && said() == away(Named()), "Files: its pin, clicked when it was pulled out, says that the drive is not connected: " + panel.Folder + ", " + said());
                check(!Bright(0) && !Bright(1), "Files: and both its pins are faint from then on");
                await Click(0);
                check(panel.Folder == drive && said() == away(Named()), "Files: the pin of the drive itself says the same: " + panel.Folder + ", " + said());

                Stand(stick);
                await Tell(true);
                check(panel.Folder == drive && said() == "nothing" && panel.Has("Photos") && Bright(0) && Bright(1), "Files: plugged in again it opens by itself: " + panel.Folder + ", " + said());

                Leave();
                await Tell(false);
                check(panel.Folder == drive && said() == away(Named()) && !Bright(0), "Files: pulled out while it is on show, the panel says so by itself: " + panel.Folder + ", " + said());
                panel.Back();
                await settled();
                check(panel.Folder == photos && said() == away(Named()), "Files: so does the folder before it, on the same drive: " + said());

                // Windows keeps the letter for a while, with nothing behind it
                Stand(stick);
                await Tell(true);
                Stand(nothing);
                check(Directory.GetLogicalDrives().Contains(drive) && !Directory.Exists(drive), "the letter is there and its drive is not");
                await Click(1);
                check(said() == away(Named()) && !Bright(0) && !Bright(1), "Files: a letter that is still listed without its drive is told as not connected: " + said());

                // elsewhere a note says it, and the page stays
                string note = string.Format(Words.Get("{0} is not connected."), Named()) + "\n" + Words.Get("The drive was unplugged, ejected or turned off.");
                foreach (bool listed in new[] { true, false })
                {
                    if (!listed) Leave();
                    ToastSaid = null;
                    Pins.Open(this, photos);
                    for (int wait = 0; wait < 50 && ToastSaid == null; wait++) await Task.Delay(20);
                    check(ToastSaid == note && ToastAction.Visibility != Visibility.Visible && _current == "commander", "a pin opened from elsewhere says it in a note, the letter still listed: " + listed + ": " + ToastSaid);
                }
                Stand(stick);
                await Tell(true);
                check(said() == "nothing" && panel.Folder == photos && Bright(1), "Files: and it opens again: " + said());
                Directory.Delete(Path.Combine(stick, "Photos"), true);
                ToastSaid = null;
                Pins.Open(this, photos);
                for (int wait = 0; wait < 50 && ToastSaid == null; wait++) await Task.Delay(20);
                check(ToastSaid == string.Format(Words.Get("{0} no longer exists."), photos) + "\n" + Words.Get("The folder was moved, renamed or deleted.") && ToastAction.Visibility == Visibility.Visible && Equals(ToastAction.Content, Words.Get("Unpin")),
                    "a pin whose folder is gone from a drive that is there says that, and can be taken off: " + ToastSaid);
            }
            finally
            {
                Leave();
                Pins.DrivesChanged();
                Settings.Current.Pinned.Clear();
                Settings.Current.Pinned.AddRange(pinned);
                panel.Open(before);
                bar.Fill();
                await settled();
            }
        }

        /// <summary>The line of pins over the panels of File manager, a part of pins-check: none, one, several and as many as there can be.</summary>
        async Task CheckPinBar(Action<bool, string> check, Func<Task> idle)
        {
            var settings = Settings.Current;
            bool shown = settings.CommanderPins;
            string layout = settings.CommanderLayout, tabs = settings.CommanderTabs;
            string root = Path.Combine(Path.GetTempPath(), "spacetide-pin-bar-" + Guid.NewGuid().ToString("N"));
            string one = Path.Combine(root, "One"), two = Path.Combine(root, "Two"), alike = Path.Combine(two, "One"), gone = Path.Combine(root, "Gone");
            const string away = @"Q:\Holiday pictures\2026";
            try
            {
                foreach (string folder in new[] { one, alike, gone }) Directory.CreateDirectory(folder);
                settings.Pinned.Clear();
                settings.CommanderPins = true;
                ShowView("commander");
                var page = GetView<CommanderView>("commander");
                var bar = page.Pinned;
                page.Lay("h1(1,1)");
                var (left, right) = (page.PanelsForTest[0], page.PanelsForTest[1]);
                async Task Settled()
                {
                    await idle();
                    await page.Settled();
                    await idle();
                }
                string[] Listed() => bar.PinsForTest.Select(pin => ((string)pin.ToolTip).Split('\n')[0].Split(new[] { " (Ctrl+" }, StringSplitOptions.None)[0]).ToArray();
                bool Lit(int place) => bar.PinsForTest[place].ReadLocalValue(BackgroundProperty) != DependencyProperty.UnsetValue;
                void Click(int place) => bar.PinsForTest[place].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                ContextMenu Options()
                {
                    var menu = new ContextMenu();
                    page.FillMenu(new PageMenu(menu.Items));
                    return menu;
                }
                MenuItem Switch() => Options().Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, Words.Get("Pinned folders")));

                left.Open(root);
                right.Open(two);
                page.PressPanel(left);
                await Settled();
                double without = page.Room.ActualHeight;
                check(!bar.IsVisible && Switch() == null, "Files: with nothing pinned there is no line of pins, and no switch for it");

                Pins.Toggle(this, one);
                await Settled();
                double height = without - page.Room.ActualHeight;
                check(bar.IsVisible && Listed().SequenceEqual(new[] { one }) && height > 20 && height < 40, $"Files: the first pin brings the line, {height:0.#} high");
                Pins.Toggle(this, two);
                Pins.Toggle(this, alike);
                await Settled();
                check(Listed().SequenceEqual(new[] { one, two, alike }) && V.All<TextBlock>(bar.PinsForTest[0]).Count() == 2 && V.All<TextBlock>(bar.PinsForTest[1]).Count() == 1,
                    "Files: pins are listed in their order, and two of one name say which folder they are in");
                check(!Lit(0) && !Lit(1) && !Lit(2), "Files: no pin is lit while the panel in use shows another folder");

                Click(0);
                await Settled();
                check(left.Folder == one && right.Folder == two && left.Active && Lit(0) && !Lit(1), "Files: a click opens the pin in the panel in use alone, and lights it");
                page.PressPanel(right);
                await Settled();
                check(!Lit(0) && Lit(1), "Files: with the other panel in use its folder is the one lit");
                Click(2);
                await Settled();
                check(right.Folder == alike && left.Folder == one && Lit(2), "Files: the next click goes to that panel");
                right.Back();
                await Settled();
                check(right.Folder == two && Lit(1), "Files: Back returns from a pin");

                int open = right.Tabs.Count;
                bar.PinsForTest[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Middle) { RoutedEvent = MouseDownEvent });
                await Settled();
                check(right.Folder == two && right.Tabs.Count == open + 1 && right.Tabs[right.Current + 1].Path == one, "Files: the middle button opens a pin in a tab behind, as in the lists");
                right.Close(right.Current + 1);

                var second = KeyTable.Find("Ctrl+3").Command;
                second.Do();
                await Settled();
                check(right.Folder == alike, "Files: Ctrl+3 opens the third pin");

                // The window accepts file drops, even over More. Only actual pins handle our order drag.
                bar.DropForTest(2, bar.RestForTest, false);
                check(Listed().SequenceEqual(new[] { one, two, alike }) && bar.PinsForTest.All(b => b.AllowDrop), "Files: More does not move a pin");
                check(bar.DropForTest(0, bar.PinsForTest[2], true), "Files: the final pin accepts a drop after it");
                await Settled();
                check(Listed().SequenceEqual(new[] { two, alike, one }) && Lit(1) && right.Folder == alike && left.Folder == one && right.Tabs.Count == open,
                    "Files: dragging the first pin to the end keeps the same folders, tab count and highlight");
                check(bar.DropForTest(1, bar.PinsForTest[1], true), "Files: a pin recognizes a drop beside itself");
                check(Listed().SequenceEqual(new[] { two, alike, one }), "Files: dropping beside the same pin keeps the order");
                KeyTable.Find("Ctrl+1").Command.Do();
                await Settled();
                check(right.Folder == two && Lit(0), "Files: Ctrl+1 opens the new first pin");
                check(bar.DropForTest(2, bar.PinsForTest[0], false), "Files: the first pin accepts a drop before it");
                await Settled();
                check(Listed().SequenceEqual(new[] { one, two, alike }) && Lit(1), "Files: dragging back across two pins restores their order");

                var menu = bar.MenuForTest(one);
                bool Can(string name) => ItemMenu.All(menu).Single(item => Equals(item.Header, Words.Get(name))).IsEnabled;
                check(!Can(Reading.FromRight ? "Move right" : "Move left") && Can(Reading.FromRight ? "Move left" : "Move right") && Can("Open in new tab") && Can("Unpin folder"), "Files: the menu of a pin moves it, opens it elsewhere and takes it off");
                Pick(menu, Reading.FromRight ? "Move left" : "Move right");
                await Settled();
                check(Listed().SequenceEqual(new[] { two, one, alike }), "Files: Move right changes the order");
                Pick(bar.MenuForTest(two), "Unpin folder");
                await Settled();
                check(Listed().SequenceEqual(new[] { one, alike }), "Files: Unpin takes it off the line");
                var undo = UndoNote == null ? null : Descendants<Button>(UndoNote).FirstOrDefault(b => Equals(b.Content, Words.Get("Undo")));
                undo?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Settled();
                check(Listed().SequenceEqual(new[] { two, one, alike }), "Files: Undo puts it back in its place");

                // a folder that is gone, and one on a drive that is not there
                settings.Pinned.Clear();
                settings.Pinned.AddRange(new[] { gone, away });
                Directory.Delete(gone);
                bar.Fill();
                await Settled();
                Click(0);
                await Settled();
                var none = right.NoneForTest;
                Button Way() => Descendants<Button>(none).SingleOrDefault(button => button.IsVisible);
                string Said() => none.IsVisible ? none.Heading + " " + none.Text : "nothing";
                string Away(string drive) => string.Format(Words.Get("{0} is not connected."), drive) + " " + Words.Get("The drive was unplugged, ejected or turned off. Connect it and this location opens here automatically.");
                string lost = string.Format(Words.Get("{0} no longer exists."), "Gone") + " " + Words.Get("The folder was moved, renamed or deleted.");
                check(right.Folder == gone && Said() == lost && Equals(Way()?.Content, Words.Get("Unpin folder")), "Files: a pin whose folder is gone says so in the panel, and can be taken off there: " + Said());
                Way()?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Settled();
                check(!Pins.Has(gone) && Said() == lost && Way() == null, "Files: taken off, the panel still says what happened, without the button: " + Said());
                settings.Pinned.Insert(0, gone);
                bar.Fill();
                right.Back();
                await Settled();
                check(right.Folder != gone && !Said().Contains("Gone") && !Said().Contains(Words.Get("The folder was moved, renamed or deleted.")), "Files: back in a folder that is there nothing of it is left: " + Said());
                if (!Pins.Connected(away))
                {
                    var faint = bar.PinsForTest[1];
                    var its = bar.MenuForTest(away).Items.OfType<MenuItem>().Select(item => (string)item.Header).ToArray();
                    check(((StackPanel)faint.Content).Children[0].Opacity < 1 && Theme.ColorOf(faint.Foreground) == Theme.ColorOf(V.Res("Muted")) && ((string)faint.ToolTip).EndsWith("\n" + Words.Alone(Words.Get("not connected")), StringComparison.Ordinal) && its.SequenceEqual(new[] { "Move left", "Move right", "Unpin folder" }.Select(Words.Get)),
                        "Files: a pin on a drive that is not connected is faint, says so, and can only be moved or taken off");
                }

                await CheckPinnedDrive(check, Settled, page, bar, right, root, Said, Away);

                // as many as there can be: one line still, the rest in the menu
                settings.Pinned.Clear();
                var many = Enumerable.Range(1, Pins.Most).Select(n => Path.Combine(root, "Folder " + n)).ToArray();
                foreach (string folder in many) Directory.CreateDirectory(folder);
                // (what the line adds to opening the page, in turns)
                var opens = new[] { 0, 4, Pins.Most }.ToDictionary(count => count, count => new List<double>());
                var clock = new System.Diagnostics.Stopwatch();
                for (int turn = 0; turn < 5; turn++)
                    foreach (var (count, times) in opens.Select(o => (o.Key, o.Value)))
                    {
                        ShowView("home");
                        await idle();
                        settings.Pinned.Clear();
                        settings.Pinned.AddRange(many.Take(count));
                        clock.Restart();
                        ShowView("commander");
                        await Settled();
                        times.Add(clock.Elapsed.TotalMilliseconds);
                    }
                check(page.Current == right, "Files: the second panel is still the one in use after another page was open");
                ShowView("home");
                await idle();
                ShowInCommander(left.Folder);
                await Settled();
                check(page.Current == left && left.Tabs.Count == 1, "Files: a folder chosen on another page is shown in the panel that has it");
                right.ToList();
                await Settled();
                check(page.Current == right, "Files: a panel that gets the keyboard is the one in use");
                string opening = string.Join(", ", opens.Select(o => $"{o.Value.OrderBy(ms => ms).ElementAt(2):0.0} ms with {o.Key}"));
                clock.Restart();
                bar.Fill();
                UpdateLayout();
                double took = clock.Elapsed.TotalMilliseconds;
                await Settled();
                var hidden = bar.LeftOutForTest;
                var rest = bar.MoreForTest.Items.OfType<MenuItem>().ToArray();
                check(Math.Abs(without - page.Room.ActualHeight - height) < 0.5 && hidden.Length > 0 && hidden.SequenceEqual(many.Skip(Pins.Most - hidden.Length)) && rest.Select(item => (string)item.ToolTip).SequenceEqual(hidden),
                    $"Files: {Pins.Most} pins take one line too, {Pins.Most - hidden.Length} on it and the other {hidden.Length} in the menu at its end (filled in {took:0.0} ms; the page opens in {opening})");
                rest.Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settled();
                check(right.Folder == many.Last(), "Files: a pin in that menu opens as those on the line do");

                bar.HideForTest.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Settled();
                string file = Path.Combine(root, "kept.ini");
                File.WriteAllLines(file, settings.Entries().Select(kv => kv.Key + "=" + kv.Value));
                check(!bar.IsVisible && Math.Abs(page.Room.ActualHeight - without) < 0.5 && !Settings.Read(file).CommanderPins && KeyTable.Find("Ctrl+1").Command != null, "Files: the cross hides the line, the settings keep that, and the keys still work");
                check(settings.PinsShown, "Files: the list in Disk usage stays as it is");
                var back = Switch();
                back?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Settled();
                check(back?.IsChecked == false && bar.IsVisible, "Files: Options brings the line back");
                left.Open(null);
                right.Open(null);
                await Settled();
            }
            finally
            {
                settings.CommanderPins = shown;
                (settings.CommanderLayout, settings.CommanderTabs) = (layout, tabs);
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }
    }
}
