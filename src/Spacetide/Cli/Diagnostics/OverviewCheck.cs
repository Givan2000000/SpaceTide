using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    public partial class HomeView
    {
        // No real hardware. Show the first answer while another volume is silent,
        // then replace the first volume without changing the words on its card.
        internal async Task CheckEjectCards(Action<bool, string> check)
        {
            var saved = _drives;
            VolumeInfo Media(char letter) => new VolumeInfo
            {
                Root = letter + @":\", Letter = letter, Label = "USB", Kind = DriveKind.Removable, IsReady = true,
                TotalBytes = 8192, FreeBytes = 4096, BusType = "USB", FileSystem = "exFAT"
            };
            var first = Media('P');
            var second = Media('Q');
            var one = new TaskCompletionSource<string>();
            var two = new TaskCompletionSource<string>();
            FrameworkElement Card() => (First.Visibility == Visibility.Visible ? Tiles.Children.Cast<FrameworkElement>() :
                Places.Items.Cast<FrameworkElement>()).First(card => (card.Tag as Place)?.Drive?.Letter == first.Letter);
            try
            {
                _drives = new List<VolumeInfo> { first, second };
                RefreshDriveCards();
                int Buttons() => ((Place)Card().Tag).Buttons.Count;
                int before = Buttons();
                var pending = DriveReader.EjectTargets(_drives, 0, 'C', Task.FromResult(new Dictionary<int, string>()),
                    letter => Task.FromResult(new List<int> { letter }), letter => letter == 'P' ? one.Task : two.Task, OfferEject);
                one.SetResult("first");
                for (int i = 0; i < 200 && Buttons() == before; i++) await Task.Delay(10);
                bool offered = pending != null && !pending.IsCompleted && first.Eject?.VolumeName == "first" &&
                    second.Eject == null && Buttons() == before + 1;
                two.SetResult("second");
                if (pending != null) await pending;
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var original = Card();
                var replacement = Media('P');
                replacement.Eject = new DriveReader.EjectTarget("replacement", null, 'P');
                _drives[0] = replacement;
                RefreshDriveCards();
                bool rebound = !ReferenceEquals(original, Card()) && Buttons() == before + 1;
                check(offered, "a late volume gets Eject while another is still waiting");
                check(rebound, "the Eject button belongs to the replacement volume even with the same label and capacity");
            }
            finally
            {
                one.TrySetResult(null);
                two.TrySetResult(null);
                _drives = saved;
                RefreshDriveCards();
            }
        }

        /// <summary>What each card shows, from the first to the last: its name and its figure, a group's too.</summary>
        internal List<string> CardsForTest()
        {
            bool first = First.Visibility == Visibility.Visible;
            return (first ? Tiles.Children.Cast<FrameworkElement>().Concat(FirstGroups.Children.Cast<FrameworkElement>()) : Places.Items.Cast<FrameworkElement>())
                .Select(card => card.Tag as Place).Where(place => place != null).Select(place => place.Name + " " + place.Figure).ToList();
        }

        /// <summary>The drives before their first scan whose tank is drawn in another size than it has.</summary>
        internal List<string> WrongTanksForTest() => Tiles.Children.Cast<Border>().Where(tile => First.Visibility == Visibility.Visible &&
            Math.Abs(VisualTreeHelper.GetDrawing(((WaterTile)tile.Child).GaugeForTest).Bounds.Width - ((WaterTile)tile.Child).TankForTest.Width) > 1).Select(tile => ((Place)tile.Tag).Name).ToList();
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // Remove from the end of a long list, then again with more rows below the button.
        async Task CheckRemoveGroup(HomeView home, Action<bool, string> check)
        {
            var groups = Settings.Current.ScanSets;
            var saved = groups.ToArray();
            string withResults = null;
            bool tiles = home.First.IsVisible;
            var scroll = tiles ? home.First : Find<ScrollViewer>(home.Places, _ => true);
            var height = scroll.MaxHeight;
            async Task Settle()
            {
                UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            try
            {
                scroll.MaxHeight = 460;
                groups.Clear();
                for (int i = 0; i < 12; i++) groups.Add(ScanSet.Canonical(new[] { @"D:\Photos" + i, @"E:\Photos" + i }));
                withResults = groups.Last();
                AppState.I.Trees.Add(withResults, AppState.I.Tree);
                home.Refresh();
                await Settle();
                var drive = home.Places.SelectedItem;
                foreach (int fromEnd in new[] { 1, 9 })
                {
                    var item = tiles ? (FrameworkElement)home.FirstGroups.Children[home.FirstGroups.Children.Count - fromEnd]
                        : (ListBoxItem)home.Places.Items[home.Places.Items.Count - fromEnd];
                    string target = groups[groups.Count - fromEnd];
                    item.BringIntoView();
                    await Settle();
                    var remove = Find<Button>(item, b => b.Content as string == Words.Get("Remove"));
                    if (target == withResults)
                    {
                        var actions = Descendants<Button>(item).Where(b => b.IsVisible && b.Content is string).ToArray();
                        var bounds = actions.Select(b => b.TransformToAncestor(item).TransformBounds(new Rect(b.RenderSize))).ToArray();
                        check(actions.Length >= 5 && bounds.All(box => box.Width > 0 && box.Left >= -1 && box.Right <= item.ActualWidth + 1) &&
                            bounds.SelectMany((box, i) => bounds.Skip(i + 1).Select(other => Rect.Intersect(box, other)))
                                .All(overlap => overlap.IsEmpty || overlap.Width < 1 || overlap.Height < 1),
                            "The five saved group actions fit without overlapping in " + (tiles ? "Tiles" : "Details"));
                    }
                    check(remove != null && remove.Focus(), "the Remove button takes focus");
                    await Settle();
                    double offset = scroll.VerticalOffset;
                    remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Settle();
                    check(!groups.Contains(target) && home.Places.SelectedItem == drive, "Remove forgets only the requested group and keeps the drive selected");
                    check(offset > 0 && Math.Abs(scroll.VerticalOffset - Math.Min(offset, scroll.ScrollableHeight)) < 1,
                        "Remove keeps the list in place (" + offset + " to " + scroll.VerticalOffset + ", limit " + scroll.ScrollableHeight + ")");
                }
            }
            finally
            {
                if (withResults != null) AppState.I.Trees.Remove(withResults);
                groups.Clear();
                groups.AddRange(saved);
                home.Refresh();
                scroll.MaxHeight = height;
                scroll.ScrollToTop();
                await Settle();
            }
        }

        // --view home --fake-drives --action overview-check, with --sample-data too for the page after a scan.
        async Task CheckOverview(string image)
        {
            string report = image + ".overview.txt";
            void Check(bool ok, string message)
            {
                File.AppendAllText(report, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
                if (!ok) throw new InvalidOperationException(message);
            }
            var home = GetView<HomeView>("home");
            var drives = HomeView.FakeDrives;
            async Task<List<string>> ComeBack()
            {
                ShowView("rename");
                await Task.Delay(60);
                ShowView("home");
                await Task.Delay(400);
                UpdateLayout();
                return home.CardsForTest();
            }
            var before = await ComeBack();
            Check(before.Count >= drives.Count, "a card for each of the " + drives.Count + " drives");
            if (Arg("--sample-data") != null)
            {
                var part = Find<Border>(home.Places, b => b.ToolTip is string && b.ContextMenu != null);
                Check(part != null, "a drive usage segment has a tooltip and a context menu");
                home.Places.UnselectAll();
                foreach (var mouse in new[] { Mouse.MouseDownEvent, Mouse.MouseUpEvent })
                    part.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = mouse });
                Check(_current == "home" && home.Location == drives[0].Root, "clicking a usage segment selects the drive and stays on Overview");
                Check(part.Cursor != Cursors.Hand, "the usage segment has no link cursor");
            }
            for (int i = 0; i < drives.Count; i++) drives[i].FreeBytes -= (7L + i) << 30;
            var changed = await ComeBack();
            Check(changed.Count == before.Count && changed.Zip(before, (now, then) => now != then).Count(other => other) == drives.Count, "after changes on every drive each card has its new figure");
            Check(changed.SequenceEqual(await ComeBack()), "coming back once more changes nothing");
            drives[0].FreeBytes -= 9L << 30;   // (its card is made anew into a row that is as high as before)
            changed = await ComeBack();
            var wrong = home.WrongTanksForTest();
            Check(wrong.Count == 0, "after a change on one drive each tank is drawn as large as it is" + string.Concat(wrong.Select(name => ", not " + name)));
            Recolor();
            Check(changed.SequenceEqual(await ComeBack()), "and other colors only the colors");
            var last = drives[drives.Count - 1];
            drives.RemoveAt(drives.Count - 1);
            var fewer = await ComeBack();
            Check(fewer.Count == before.Count - 1 && !fewer.Any(card => card.Contains("(" + last.Letter + ":)")), "a drive that was taken out leaves");
            drives.Insert(0, last);
            var again = await ComeBack();
            Check(again.Count == before.Count && again[0].Contains("(" + last.Letter + ":)"), "and comes back in its place");
            string group = ScanSet.Canonical(new[] { @"D:\Photos", @"E:\Photos" });
            Settings.Current.ScanSets.Insert(0, group);
            Check((await ComeBack()).Count == before.Count + 1, "a group of locations gets a card");
            Settings.Current.ScanSets.Remove(group);
            Check((await ComeBack()).Count == before.Count, "which goes with the group");
            await home.CheckEjectCards(Check);
            if (Arg("--sample-data") != null)
            {
                await CheckRemoveGroup(home, Check);
                var tree = AppState.I.Tree;
                var layout = home.Bar.Start;
                var tiles = Find<RadioButton>(layout, b => b.Content as string == Words.Get("Tiles"));
                var details = Find<RadioButton>(layout, b => b.Content as string == Words.Get("Details"));
                Check(layout.IsVisible && details.IsChecked == true && tiles != null, "Overview offers both layouts after a scan");
                var selected = home.Location;
                tiles.IsChecked = true;
                await ComeBack();
                Check(home.First.IsVisible && !home.Panes.IsVisible && ColumnFit.Load("panes").ContainsKey("home.tiles") &&
                    home.Tiles.Children.Count >= drives.Count && home.WrongTanksForTest().Count == 0, "the full drive tiles stay visible on return");
                await Capture(image + ".tiles.png");
                await CheckRemoveGroup(home, Check);
                details.IsChecked = true;
                await ComeBack();
                Check(home.Panes.IsVisible && !home.First.IsVisible && !ColumnFit.Load("panes").ContainsKey("home.tiles") &&
                    home.Location == selected && tree == AppState.I.Tree, "Details returns to the same drive and scan");
                var gauges = Descendants<WaterGauge>(home.Places).Where(g => g.IsVisible).ToList();
                Check(gauges.Count == drives.Count && gauges.All(g => g.ActualWidth > 0 &&
                    Math.Abs(VisualTreeHelper.GetDrawing(g).Bounds.Width - g.ActualWidth) <= 1), "every listed drive also shows its water level");
            }
            else Check(!home.Bar.Start.IsVisible, "only tiles before a scan");
        }
    }
}
