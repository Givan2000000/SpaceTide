#if TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--sample-data --view home --action drive-lists-check: a drive that is slow to wake has its row in every list with this PC's drives, the row
        /// fills in when the drive answers, and one that is plugged in or taken out comes and goes while the list is open.  Writes
        /// <c>&lt;output&gt;.drives.txt</c>, which ends with DRIVE LISTS PASSED.</summary>
        async Task<bool> CheckDriveLists(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            VolumeInfo Usb(char letter, string name) => new VolumeInfo
            {
                Root = letter + @":\", Letter = letter, Label = name, FileSystem = "NTFS", Kind = DriveKind.Removable, BusType = "USB", TotalBytes = 900L << 30, FreeBytes = 300L << 30, IsReady = true,
            };
            string waits = Words.Get("Reading the drive…");
            var made = HomeView.FakeDrives;
            var linux = HomeView.FakeDistros;
            void CheckLinux(FrameworkElement button, string last)
            {
                var items = button.ContextMenu.Items.Cast<object>().ToList();
                int at = items.FindIndex(item => item is MenuItem m && Equals(m.Header, Words.Get("Linux (WSL)")));
                string Label(int index) => items[index] is MenuItem { Header: Panel row } ? row.Children.OfType<TextBlock>().FirstOrDefault()?.Text : null;
                Check(at > 0 && at + 3 < items.Count && items[at - 1] is Separator &&
                    Label(at + 1) == "Test-Linux" && Label(at + 2) == "Test-Second" && items[at + 3] is Separator &&
                    items.Last() is MenuItem tail && Equals(tail.Header, Words.Get(last)),
                    "Linux places stay together below their heading and the last command stays last in " + last);
            }
            var settings = Settings.Current;
            var before = (settings.Schedule, settings.ScheduleAllDrives, settings.ScheduleSelected);

            // Windows says that a drive came or went (the word a volume is known by stands where a RECT has its Top)
            void Told()
            {
                var volume = new RECT { Top = 2 };
                SendMessage(new WindowInteropHelper(this).Handle, 0x0219 /* WM_DEVICECHANGE */, (IntPtr)0x8000, ref volume);
                Pins.DriveAnswered();   // (Files goes by the letters Windows has, and these are made up)
            }

            async Task Follow(string list, Action open, Func<IEnumerable<string>> rows, bool says = true)
            {
                async Task Until(string what, Func<List<string>, bool> right)
                {
                    var now = new List<string>();
                    bool ok = false;
                    for (int i = 0; i < 150 && !ok; i++)
                    {
                        await Task.Delay(20);
                        await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
                        now = rows().ToList();
                        ok = right(now);
                    }
                    Check(ok, list + ": " + what + (ok ? "" : ": " + string.Join(" | ", now)));
                }
                var later = new TaskCompletionSource<VolumeInfo>();
                var stick = Usb('T', "Stick");
                HomeView.FakeDrives = made.ToList();
                DriveWatch.SlowForTest = new Dictionary<string, TaskCompletionSource<VolumeInfo>> { [stick.Root] = later };
                open();
                await Until("a drive that is still to answer has its row", all => all.Count(row => row.Contains("T:") && (!says || row.Contains(waits))) == 1 && all.Exists(row => row.Contains("(C:)")));
                HomeView.FakeDrives.Add(stick);
                DriveWatch.SlowForTest = null;
                later.SetResult(stick);
                Pins.DriveAnswered();
                await Until("the row fills in when it answers", all => all.Count(row => row.Contains("T:")) == 1 && all.Exists(row => row.Contains("Stick (T:)")) && !all.Exists(row => row.Contains(waits)));
                HomeView.FakeDrives.Add(Usb('U', "Card"));
                Told();
                await Until("one that is plugged in comes", all => all.Exists(row => row.Contains("Card (U:)")) && all.Exists(row => row.Contains("Stick (T:)")));
                HomeView.FakeDrives.Remove(stick);
                Told();
                await Until("one that is taken out goes", all => all.Exists(row => row.Contains("Card (U:)")) && !all.Exists(row => row.Contains("T:")));
            }

            // the same in a window of its own, which is open until it was looked at
            async Task FollowIn(string list, Action open)
            {
                Window Over() => OwnedWindows.Cast<Window>().FirstOrDefault(window => window.IsVisible);
                await Follow(list, () => Dispatcher.BeginInvoke(open), () => Over() is Window window ? Descendants<ListViewItem>(window).Select(Said) : new string[0]);
                Over()?.Close();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }

            static string Said(DependencyObject row) => string.Join(" ", Descendants<TextBlock>(row).Where(text => text.IsVisible).Select(text => new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text));
            static IEnumerable<string> Offered(FrameworkElement button) => button.ContextMenu?.IsOpen != true ? new string[0] :
                button.ContextMenu.Items.OfType<MenuItem>().Where(item => item.Tag is string).Select(item => string.Join(" ", ((Panel)item.Header).Children.OfType<TextBlock>().Select(text => text.Text)));

            try
            {
                ShowView("explore");
                HomeView.FakeDistros = new List<WslDistro>
                {
                    new WslDistro { Name = "Test-Linux", Version = 2 }, new WslDistro { Name = "Test-Second", Version = 2 }
                };
                var places = GetView<ExploreView>("explore").Locations;
                await Follow("the menu of locations", () => OfferLocations(places, "explore"), () => Offered(places));
                CheckLinux(places, "Choose drives and folders…");
                places.ContextMenu.IsOpen = false;

                ShowView("commander");
                var page = GetView<CommanderView>("commander");
                var panel = page.PanelsForTest[0];
                await page.Settled();
                await Follow("the menu of locations in File manager", panel.ChoosePlace, () => Offered(panel.Place));
                CheckLinux(panel.Place, "Enter a path…");
                panel.Place.ContextMenu.IsOpen = false;
                HomeView.FakeDistros = linux;
                panel.TreeOpen = true;
                await Follow("This PC in File manager", () => panel.ShowPlace(null), () => panel.Files.Items.Cast<PanelRow>().Select(row => row.Name + " " + row.Size));
                Check(LocationButton.DriveName(@"U:\") == "Card (U:)", "its name is known everywhere then");
                bool narrow = panel.ActualWidth < 300;
                if (narrow)
                {
                    Check(panel.TreeOpen && panel.TreeForTest?.IsVisible != true, "the list has priority until there is room for the tree");
                    page.Lay("v1(1,1)");
                    await page.Settled();
                }
                var tree = panel.TreeForTest;
                Check(tree != null, "the folder tree is there");
                if (tree != null) await Follow("the folder tree in File manager", Pins.DriveAnswered, () => tree.ListForTest.Items.OfType<FolderTree.Branch>().Select(branch => branch.Name), says: false);
                panel.TreeOpen = false;
                if (narrow) page.Lay("h1(1,1)");

                ShowView("copy");
                var route = GetView<CopyView>("copy").Route;
                await Follow("the drives to copy to", () => { ShowView("home"); ShowView("copy"); }, () => route.Right.Select(box => box.Name + " " + box.Note));

                (settings.Schedule, settings.ScheduleAllDrives, settings.ScheduleSelected) = (ScanSchedule.Parse("every 1"), false, true);
                BackgroundTasks.PlanForPictures = () => BackgroundTasks.SamplePlan(null);
                await Follow("the locations of scheduled scans", () => { ShowView("home"); OpenSettings("schedule"); }, () => Descendants<CheckBox>((DependencyObject)ViewHost.Content).Where(box => box.IsVisible && box.Content is DockPanel).Select(Said));
                ShowView("home");

                await FollowIn("the window to choose locations", () => ScanSetDialog.Ask(this, null, LocationUse.Scan, HomeView.FakeDrives));
                await FollowIn("the window to add files", () => ScanSetDialog.AddItems(this, null, new string[0], deleting: false, copying: true).Show());
                await FollowIn("the window to restore to", () => RestoreToDialog.Ask(this, new RestoreToDialog.Order { Files = 3, Bytes = 5 << 20, From = new[] { @"D:\" }, IsFrom = _ => false }));
            }
            finally
            {
                (settings.Schedule, settings.ScheduleAllDrives, settings.ScheduleSelected) = before;
                BackgroundTasks.PlanForPictures = null;
                DriveWatch.SlowForTest = null;
                HomeView.FakeDrives = made;
                HomeView.FakeDistros = linux;
            }

            // with the drives of this PC: Windows' own is made to take its time
            string slow = Path.GetPathRoot(Environment.SystemDirectory);
            int asked = 0, told = 0;
            void Tell() => told++;
            // (another drive of this PC may take its time at that moment, too: the lists are told of it as well, once)
            var answered = DriveWatch.HeardForTest = new List<string>();
            int Heard() => told - answered.Count(root => root != slow);
            string Others() => answered.Exists(root => root != slow) ? $" (and {answered.Count(root => root != slow)} from other drives that were slow)" : "";
            using var answer = new ManualResetEventSlim(false);
            HomeView.FakeDrives = null;
            VolumeInfo.BeforeAnswer = root =>
            {
                if (root != slow) return;
                Interlocked.Increment(ref asked);
                answer.Wait();
            };
            Pins.Changed += Tell;
            try
            {
                VolumeInfo.ForgetForTest(slow);
                var clock = Stopwatch.StartNew();
                var listed = await Task.Run(DriveWatch.List);
                Check(listed.Find(drive => drive.Root == slow) is { Waits: true } && clock.ElapsedMilliseconds < 1200, $"a drive that was never heard from is listed as one that is still to answer: {clock.ElapsedMilliseconds} ms");
                await Task.Run(DriveWatch.List);
                Check(asked == 1 && Heard() == 0, $"it is asked once, however often the list is read: {asked}, {Heard()}{Others()}");
                answer.Set();
                for (int i = 0; i < 150 && Heard() == 0; i++) await Task.Delay(20);
                Check(Heard() == 1 && answered.Contains(slow), $"the lists are read again when it answers: {Heard()}{Others()}");

                // always slower than a list waits: as it was last seen, and that is the end of it
                VolumeInfo.BeforeAnswer = root => { if (root == slow) Thread.Sleep(500); };
                listed = await Task.Run(DriveWatch.List);
                Check(listed.Find(drive => drive.Root == slow) is { Waits: false, TotalBytes: > 0 }, "one that always takes its time is listed as it was last seen");
                await Task.Delay(1200);
                Check(Heard() == 1 && answered.Distinct().Count() == answered.Count, $"and the lists are not read again and again for it: {Heard()}{Others()}");
                var watch = new DriveWatch();
                int changes = 0;
                watch.Changed += () => changes++;
                await watch.Began;
                Check(watch.Slow.Count == 0 && watch.Ready.Exists(drive => drive.Root == slow), "a list on screen has it too");
                for (int i = 0; i < 100 && !watch.Late.Contains(slow); i++) await Task.Delay(20);
                Check(watch.Late.Contains(slow) && changes == 1 + watch.Late.Count, $"and is told when it answers: {changes}, with {watch.Late.Count} slow");
                watch.Close();
            }
            finally
            {
                answer.Set();
                Pins.Changed -= Tell;
                DriveWatch.HeardForTest = null;
                VolumeInfo.BeforeAnswer = null;
                HomeView.FakeDrives = made;
            }
            return FinishCheck(output + ".drives.txt", report, "DRIVE LISTS", !report.Exists(line => line.StartsWith("FAIL")));
        }
    }
}
#endif
