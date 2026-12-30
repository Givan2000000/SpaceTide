#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>A drive of the made-up PC for the card, with so many GB free.</summary>
        static SpaceAlert.Item FullDrive(string root, long freeGB, string name = null)
        {
            var item = BackgroundTasks.Known(root);
            (item.Free, item.Name) = (freeGB << 30, name ?? item.Name);
            return item;
        }

        /// <summary>--dialog space-alert: the card for a drive that is almost full, with --dialog-steps several, many, grew (almost full, and it grew), growth (only that),
        /// set (what is scanned together grew), long (a long name), quiet (its box is ticked) and example.  It is drawn over the corner of the page.</summary>
        async Task PictureSpaceAlert(string steps)
        {
            Settings.Current.AlertsBegan = true;
            var since = TimeSpan.FromHours(6);
            string Grew(string name, long gb) => BackgroundSchedule.Grew(name, 100L << 30, 100 + gb << 30, 1, since, Words.Get);
            var items = new List<SpaceAlert.Item> { FullDrive(@"D:\", 43) };
            if (steps == "several") items.Add(FullDrive(@"C:\", 31));
            if (steps == "many")
                items.AddRange(new[] { FullDrive(@"C:\", 31), FullDrive(@"E:\", 9), new SpaceAlert.Item { Root = @"\\server\media\", Id = @"\\server\media\", Name = @"\\server\media", Disk = true, Free = 210L << 30, Total = 8L << 40 } });
            if (steps == "long") items[0].Name = "Photos and films from the family holidays 2011 to 2026 (D:)";
            if (steps is "grew" or "many") (items[0].Grew, items[0].Scan) = (Grew(items[0].Name, 38), items[0].Root);
            if (steps == "growth") (items[0].Free, items[0].Grew, items[0].Scan) = (items[0].Total / 2, Grew(items[0].Name, 38), items[0].Root);
            if (steps == "set") items = new List<SpaceAlert.Item> { new SpaceAlert.Item { Id = "set", Grew = Grew(Words.Label(ScanSet.Canonical(new[] { @"C:\", @"D:\" })), 64), Scan = "set" } };
            foreach (var item in items)
                if (item.Root != null && steps != "growth") Settings.Current.AlertsTold[item.Id] = 1;
            if (steps == "quiet") Settings.Current.WatchSpaceOf(items[0].Id, items[0].Disk, false, items[0].Name);
            if (steps == "example") SpaceAlert.ShowExample();
            else SpaceAlert.Show(items);
            for (int i = 0; i < 100 && SpaceAlert.Shown == null; i++) await Task.Delay(20);
            var window = SpaceAlert.Shown;
            window.UpdateLayout();
            var card = (FrameworkElement)window.Content;
            window.Content = null;
            window.Hide();
            (card.LayoutTransform, card.HorizontalAlignment, card.VerticalAlignment) = (null, HorizontalAlignment.Right, VerticalAlignment.Bottom);
            Grid.SetRowSpan(card, RootGrid.RowDefinitions.Count);
            Grid.SetColumnSpan(card, 2);
            Panel.SetZIndex(card, 1000);
            RootGrid.Children.Add(card);
        }

        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);

        /// <summary>--view home --action space-alert-check: disk space alerts from a drive that gets full to the card, with made-up figures.
        /// Writes <c>&lt;output&gt;.alerts.txt</c>, which ends with ALERTS PASSED.</summary>
        async Task<bool> CheckSpaceAlerts(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            var free = new Dictionary<char, long> { ['C'] = 200, ['D'] = 300, ['E'] = 400 };   // GB of 1000
            int looks = 0;
            HomeView.FakeDrives = free.Keys.Select(letter => new VolumeInfo
            {
                Root = letter + @":\", Letter = letter, Label = "Disk " + letter, FileSystem = "NTFS", Kind = letter == 'E' ? DriveKind.Removable : DriveKind.Fixed, TotalBytes = 1000L << 30, FreeBytes = 500L << 30, IsReady = true,
            }).ToList();
            // (E: is a stick: watched only where it was chosen)
            BackgroundTasks.SpaceForTest = watched =>
            {
                looks++;
                return free.Select(drive => new SpaceWatch.Drive { Letter = drive.Key, Id = "sample-" + drive.Key, Disk = drive.Key != 'E' }).Select(drive => watched(drive.Id, drive.Disk)
                    ? new SpaceWatch.Drive { Letter = drive.Letter, Id = drive.Id, Disk = drive.Disk, Free = free[drive.Letter] << 30, Total = 1000L << 30 } : drive).ToList();
            };
            var went = new List<string>();
            SpaceAlert.WentForTest = went.Add;
            var settings = Settings.Current;
            Window card() => SpaceAlert.Shown;
            async Task Look()
            {
                await BackgroundTasks.LookAtSpace();
                await Settle();
            }
            async Task Settle()
            {
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                card()?.UpdateLayout();
            }
            string Plain(string text) => text.Replace("\u200E", "").Replace("\u200F", "").Replace("\u2068", "").Replace("\u2069", "");
            string Said() => card() == null ? "" : string.Join(" / ", Descendants<TextBlock>((DependencyObject)card().Content).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => Plain(text.Text)));
            bool Says(string words, params object[] values) => ("/ " + Said() + " /").Contains("/ " + Plain(string.Format(Words.Get(words), values)) + " /");
            Button Of(string words, params object[] values) => Descendants<Button>((DependencyObject)card().Content).Single(b => Plain(b.Content as string ?? "") == Plain(string.Format(Words.Get(words), values)));
            void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            CheckBox Box() => Descendants<CheckBox>((DependencyObject)card().Content).Single();
            void Tick(CheckBox box) { box.IsChecked = box.IsChecked != true; Press(box); }
            void Cross() => Press(Descendants<Button>((DependencyObject)card().Content).Single(b => b.Style == V.StyleOf("CloseButton")));
            string Room(long gb) => string.Format(Words.Get("{0} free of {1}"), Format.Bytes(gb << 30), Format.Bytes(1000L << 30));
            string about = Words.Get("Don’t show again for {0}");

            // the first look, and a drive that gets full
            free['C'] = 60;
            await Look();
            Check(looks == 1 && card() == null && settings.AlertsBegan && settings.AlertsTold.Count == 1, "the first look ever is quiet: C: has been almost full for who knows how long");
            await Look();
            free['D'] = 100;
            await Look();
            Check(card() == null, "not at the limit, nor again and again");
            var focus = Keyboard.FocusedElement;
            free['D'] = 99;
            await Look();
            Check(card() != null && card().IsVisible && Says("{0} is almost full", "Disk D (D:)") && Said().Contains(Plain(Room(99))) && !Said().Contains("(C:)"), "D: falls below the limit: the card is there with the next look: " + Said());
            Check(!card().IsActive && !card().ShowActivated && !card().ShowInTaskbar && Keyboard.FocusedElement == focus && Application.Current.MainWindow == this, "it leaves the keyboard where it is, and the main window the main one");
            var window = card();
            free['D'] = 97;
            await Look();
            Check(card() == window && Said().Contains(Plain(Room(97))), "its figures are those of the last look");

            // not again
            var box = Box();
            var foot = (FrameworkElement)Descendants<Border>((DependencyObject)card().Content).Single(b => b.Style == V.StyleOf("PopFoot"));
            Point at = box.TranslatePoint(new Point(), foot);
            Check(Says(about, "D:") && at.X < 24 && at.X >= 0 && foot.TranslatePoint(new Point(0, foot.ActualHeight), (UIElement)foot.Parent).Y >= ((FrameworkElement)foot.Parent).ActualHeight - 0.6, $"at the bottom left: {about} ({at.X:0.#})");
            Tick(box);
            await Look();
            Check(card() == window && !settings.WatchedSpace()("sample-D", true) && settings.AlertDrives.Count == 1 && Box().IsChecked == true, "ticked: D: is not watched any more, and the card stays so that it can be taken back");
            Tick(Box());
            await Look();
            Check(settings.WatchedSpace()("sample-D", true) && settings.AlertDrives.Count == 0 && Said().Contains(Plain(Room(97))), "... which it can");
            Tick(Box());
            Cross();
            free['D'] = 5;
            await Look();
            Check(card() == null, "closed with the box ticked: nothing more of D:, however full it gets");
            settings.WatchSpaceOf("sample-D", true, true, "Disk D (D:)");
            free['D'] = 97;
            await Look();
            Check(card() == null, "watched again: what was said of it is not said again");
            free['D'] = 24;
            await Look();
            Check(card() != null && Said().Contains(Plain(Room(24))), "less than a quarter of the limit is left: once more");
            card().RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(card()), 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
            Check(card() == null, "Esc closes it");
            free['D'] = 400;
            await Look();
            free['D'] = 90;
            await Look();
            Check(card() != null, "it had room again and is almost full again: told of again");
            free['D'] = 130;
            await Look();
            Check(card() == null, "room was made: the card goes by itself");

            // several
            free['C'] = 300;
            await Look();
            (free['C'], free['D']) = (80, 70);
            await Look();
            Check(Says("Low space warning") && Said().Contains(Plain(Room(80))) && Said().Contains(Plain(Room(70))) && Says(about, "C:, D:") && Descendants<Button>((DependencyObject)card().Content).Count(b => Equals(b.Content, Words.Get("Show"))) == 2, "two at once: one card with a row for each: " + Said());
            free['C'] = 500;
            await Look();
            Check(Says("{0} is almost full", "Disk D (D:)") && Says(about, "D:"), "one has room again: the card is about the other");
            free.Remove('D');
            await Look();
            Check(card() == null, "the other was taken out: no card");
            free['D'] = 70;
            await Look();
            Check(card() == null, "... and none because it was plugged in again");

            // where its buttons lead
            free['E'] = 20;
            await Look();
            Check(card() == null, "a stick is not watched of itself");
            settings.WatchSpaceOf("sample-E", false, true, "Disk E (E:)");
            await Look();
            Check(Says("{0} is almost full", "Disk E (E:)"), "... but where its box is ticked");
            Press(Of("See what fills {0}", "E:"));
            Check(card() == null && went.Count == 1 && went[0].Contains("E:"), "its first button shows what fills the drive, and the card is gone: " + string.Join(", ", went));
            settings.AlertsTold.Clear();
            await Look();
            Press(Of("Free up space"));
            Check(card() == null && went.Count == 2, "the second leads to Cleanup");
            settings.AlertsTold.Clear();
            await Look();
            Press(Of("Settings"));
            Check(card() == null && went.Count == 3, "and Settings at the bottom right to Settings");

            // growth, after a scheduled scan
            var tree = @"C:\";
            void Scanned(long before, long now) => SpaceAlert.Show(BackgroundTasks.News(settings, new List<SpaceAlert.Item> { FullDrive(tree, 1000 - now) }, tree, null, before << 30, now << 30, TimeSpan.FromHours(6)));
            Scanned(496, 500);
            Check(card() == null, "4 GB more since the last scan: nothing");
            Scanned(480, 500);
            await Settle();
            Check(Said().Contains(Plain(Format.Naming(Words.Get("{0} grew by {1} in {2}."), "Disk C (C:)", Format.Bytes(20L << 30), string.Format(Words.Get("{0} hours"), 6)))) && Says("What changed") && Says("Don’t show again"), "20 GB more: " + Said());
            await Look();
            Check(card() != null, "it stays: growth is told of until the card is closed");
            Tick(Box());
            bool off = settings.AlertGB == 0;
            Tick(Box());
            Check(off && settings.AlertGB == 5, "its box turns off what is told of growth, and on again as it was");
            Press(Of("What changed"));
            Check(card() == null && went.Count == 4, "its first button shows what changed");

            // a question of the main window takes the others out of use, not this card
            free['C'] = 60;
            await Look();
            var question = new Window { Owner = this, Left = Left, Top = Top, Width = 200, Height = 100, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            bool usable = false, mainWaits = false;
            question.Loaded += async (s, e) =>
            {
                await Task.Delay(200);
                usable = IsWindowEnabled(new WindowInteropHelper(card()).Handle);
                mainWaits = !IsWindowEnabled(new WindowInteropHelper(this).Handle);
                question.Close();
            };
            question.ShowDialog();
            Check(usable && mainWaits, "while SpaceTide asks something the card can still be used");

            // off
            settings.SpaceAlerts = false;
            BackgroundTasks.WatchSpace(soon: true);
            Check(card() == null, "alerts turned off: the card is gone");
            looks = 0;
            await Task.Delay(1300);
            Check(looks == 0, "... and no drive is looked at");
            settings.SpaceAlerts = true;
            BackgroundTasks.WatchSpace(soon: true);
            await Task.Delay(1500);
            Check(looks == 1, "turned on: they are looked at at once");
            SpaceAlert.Close();

            // the example, and Settings
            SpaceAlert.WentForTest = null;
            HomeView.FakeDrives = null;
            SpaceAlert.ShowExample();
            for (int i = 0; i < 100 && card() == null; i++) await Task.Delay(20);
            await Settle();
            Check(Says("Example") && Said().Contains("C:"), "the example says what it is, and is about the drive with Windows: " + Said());
            await Look();
            Check(card() != null, "a look at the drives leaves it as it is");
            Press(Of("Settings"));
            for (int i = 0; i < 100 && _current != "settings"; i++) await Task.Delay(20);
            await Settle();
            Check(_current == "settings" && card() == null, "Settings on the card opens the page");

            BackgroundTasks.SpaceForTest = null;
            BackgroundTasks.WatchSpace();
            bool passed = report.All(line => line.StartsWith("PASS"));
            report.Add(passed ? "ALERTS PASSED" : "ALERTS FAILED");
            System.IO.File.WriteAllLines(output + ".alerts.txt", report);
            return passed;
        }
    }
}
#endif
