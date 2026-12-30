using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--pins &lt;n&gt;: the picture has this many folders of the scan pinned, and one on a drive that is not there.</summary>
        static void PinForPicture(int count)
        {
            var tree = AppState.I.Tree;
            var folders = Enumerable.Range(0, tree.Count).Where(n => tree.IsDir(n) && n != tree.Root && tree.IsAlive(n)).OrderByDescending(n => tree.Alloc[n]);
            Settings.Current.Pinned.Clear();
            Settings.Current.Pinned.AddRange(folders.Take(count).Select(tree.GetPath));
            if (count > 1) Settings.Current.Pinned[count - 1] = @"Q:\Holiday pictures\2026";
        }

        // The row is the first in sight, or the list is at its end.
        static bool AtTop(ListBox list, int node, out string where)
        {
            var row = list.Items.Cast<TreeRow>().FirstOrDefault(r => r.Node == node);
            var made = row == null ? null : list.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement;
            var scroll = GridColumns.ScrollOf(list);
            var room = made == null ? null : V.Above<ScrollContentPresenter>(made);
            double top = room == null ? double.NaN : made.TranslatePoint(new Point(), room).Y;
            bool end = scroll.VerticalOffset >= scroll.ScrollableHeight - 0.5;
            where = $"{top:0.#} below the top, scrolled to {scroll.VerticalOffset:0.#} of {scroll.ScrollableHeight:0.#}";
            return Math.Abs(top) <= 1 || end && top > 0 && top < room.ActualHeight;
        }

        /// <summary>--view explore --action pins-check: pinning, the list over the folders, its keys, its order, Undo, and what the settings keep.</summary>
        async Task<bool> CheckPins(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + what); }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // the pin that Ctrl and this digit open
            string At(int digit) => Pins.All.ElementAtOrDefault(digit - 1) is { } path && KeyTable.Find("Ctrl+" + digit).Command?.Name.Contains(Pins.NameOf(path)) == true ? path : null;
            var settings = Settings.Current;
            var before = settings.Pinned.ToArray();
            bool open = settings.PinsOpen, visible = settings.PinsShown;
            try
            {
                var explore = GetView<ExploreView>("explore");
                var tree = AppState.I.Tree;
                settings.Pinned.Clear();
                settings.PinsOpen = settings.PinsShown = true;
                var folders = Enumerable.Range(0, tree.Count).Where(n => tree.IsDir(n) && n != tree.Root && tree.IsAlive(n) && tree.Files[n] > 0)
                    .OrderByDescending(n => tree.Alloc[n]).Take(Pins.Most + 1).Select(tree.GetPath).ToArray();
                string[] Listed() => ((System.Collections.IEnumerable)explore.Pinned.List.ItemsSource)?.Cast<object>().Select(p => (string)p.GetType().GetProperty("Path").GetValue(p)).ToArray() ?? Array.Empty<string>();

                explore.Pinned.Refresh();
                Pins.Toggle(this, folders[0]);
                await Idle();
                Check(explore.Pinned.IsVisible && Listed().SequenceEqual(new[] { folders[0] }) && Pins.Has(folders[0].ToLowerInvariant()), "Pin folder: the list appears with it");
                Pins.Toggle(this, folders[0]);
                await Idle();
                Check(!explore.Pinned.IsVisible && settings.Pinned.Count == 0, "Unpin folder: with none left, the list takes no room");

                foreach (string folder in folders.Take(3)) Pins.Toggle(this, folder);
                await Idle();
                Check(Listed().SequenceEqual(folders.Take(3)) && At(1) == folders[0] && At(3) == folders[2] && At(4) == null,
                    "Ctrl+1 to Ctrl+3 are the three pins in their order");
                Pins.Move(folders[2], -1);
                Pins.Move(folders[0], -1);   // (the first cannot go up)
                await Idle();
                Check(Listed().SequenceEqual(new[] { folders[0], folders[2], folders[1] }) && At(2) == folders[2], "Move up: the order and the keys follow");

                Pins.Open(this, folders[1]);
                await Idle();
                int shown = ExploreScope.I.Selected >= 0 ? ExploreScope.I.Selected : ExploreScope.I.Folder;
                Check(CurrentPage == "explore" && shown >= 0 && string.Equals(tree.GetPath(shown), folders[1], StringComparison.OrdinalIgnoreCase), "a pin inside the open scan is shown there: " + (shown < 0 ? "nothing" : tree.GetPath(shown)));
                foreach (int place in new[] { 1, 4, 2, 5 }.Where(place => place < folders.Length))
                {
                    int node = Enumerable.Range(0, tree.Count).First(n => tree.IsAlive(n) && tree.GetPath(n) == folders[place]);
                    if (place % 2 == 1) Pins.Open(this, folders[place]);
                    else Actions.ShowInExplore(node);
                    await Idle();
                    Check(AtTop(explore.TreeList, node, out string where), "a jump to a folder puts it at the top of the list: " + where);
                }

                Pins.Toggle(this, folders[2]);
                await Idle();
                var undo = UndoNote == null ? null : Descendants<Button>(UndoNote).FirstOrDefault(b => Equals(b.Content, "Undo"));
                undo?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Idle();
                Check(undo != null && Listed().SequenceEqual(new[] { folders[0], folders[2], folders[1] }), "Undo puts an unpinned folder back in its place");

                var pinnedRow = explore.TreeList.Items.OfType<TreeRow>().Single(r => r.Node == shown);
                Check(pinnedRow.IsExpanded && ExploreScope.I.ExploreRoot == tree.Root, "A pin expands the folder without changing the root");
                var pin = Descendants<Button>(explore.Pinned.List).First(b => b.DataContext == explore.Pinned.List.Items[0]);
                var pinMenu = SelectionMenu(pin);
                Check(pinMenu != null && ItemMenu.All(pinMenu).Any(i => Equals(i.Header, "Show only this folder") && i.IsEnabled),
                    "A pinned folder offers the same explicit root change as the tree and chart");
                Pick(pinMenu, "Show only this folder");
                await Idle();
                var first = explore.TreeList.Items.OfType<TreeRow>().First();
                Check(first.Node == tree.FindByPath(folders[0]) && first.IsExpanded && ExploreScope.I.ExploreRoot == first.Node &&
                    explore.Locations.Target == folders[0], "The pin menu opens the pinned folder as the expanded root and location");
                AppState.I.Open(tree.Root);
                Pins.Open(this, folders[1]);
                await Idle();
                Check(ExploreScope.I.ExploreRoot == tree.Root && ExploreScope.I.Selected == shown, "Opening a pin again leaves the restored root alone");

                // the mouse on a pin, as the window tells of it: how many presses in a row, then the button let go
                void Click(int place, int presses)
                {
                    var button = Descendants<Button>(explore.Pinned.List).First(b => b.DataContext == explore.Pinned.List.Items[place]);
                    var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = PreviewMouseLeftButtonDownEvent };
                    typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(press, new object[] { presses });
                    button.RaiseEvent(press);
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                Click(0, 1);
                await Idle();
                int pinned = tree.FindByPath(folders[0]);
                Check(ExploreScope.I.ExploreRoot == tree.Root && ExploreScope.I.Selected == pinned, "One click on a pin leaves the root alone");
                Click(0, 2);
                await Idle();
                var top = explore.TreeList.Items.OfType<TreeRow>().First();
                Check(ExploreScope.I.ExploreRoot == pinned && top.Node == pinned && top.IsExpanded && explore.Locations.Target == folders[0],
                    "A double click on a pin shows only it, as its menu does");
                Click(0, 3);
                await Idle();
                Check(ExploreScope.I.ExploreRoot == pinned, "One click more changes nothing");
                AppState.I.Open(tree.Root);
                await Idle();
                Click(0, 1);
                Click(0, 2);
                await Idle();
                Check(ExploreScope.I.ExploreRoot == pinned && explore.TreeList.Items.OfType<TreeRow>().First().Node == pinned, "Both clicks at once end there too");
                AppState.I.Open(tree.Root);
                Pins.Open(this, folders[1]);
                await Idle();

                int chosen = ExploreScope.I.Selected;
                string its = folders[3];
                void PressPin()
                {
                    var menu = explore.MenuOf(tree.FindByPath(its), keys: true);
                    var item = ItemMenu.All(menu).Single(i => Equals(i.Header, Pins.Offer(its)));
                    Check(item.IsEnabled && item.InputGestureText == "Ctrl+D", "The folder menu also names the pin shortcut");
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                PressPin();
                await Idle();
                Check(Pins.Has(its) && ExploreScope.I.Selected == chosen, "The folder menu pins without choosing the row");
                PressPin();
                await Idle();
                Check(!Pins.Has(its), "The same menu unpins");

                explore.Pinned.Show(false);
                await Idle();
                var view = new ContextMenu();
                explore.FillMenu(new PageMenu(view.Items));
                var back = view.Items.OfType<MenuItem>().SingleOrDefault(i => Equals(i.Header, "Pinned folders"));
                bool hidden = !explore.Pinned.IsVisible && At(1) == folders[0] && back?.IsChecked == false;
                back?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle();
                Check(hidden && explore.Pinned.IsVisible, "the list can be hidden, its keys still work, and the Options bring it back");

                settings.Pinned.Clear();
                foreach (string folder in folders.Take(Pins.Most)) Pins.Toggle(this, folder);
                Pins.Toggle(this, folders[Pins.Most]);
                await Idle();
                explore.UpdateLayout();
                Check(settings.Pinned.Count == Pins.Most && !Pins.Has(folders[Pins.Most]), $"{Pins.Most} at most: one more is refused");
                Check(explore.Pinned.ActualHeight < explore.FolderPane.ActualHeight * .5, $"{Pins.Most} pins leave the folders their room: {explore.Pinned.ActualHeight:N0} of {explore.FolderPane.ActualHeight:N0}, the rest scrolls");

                string file = Path.Combine(Path.GetTempPath(), "spacetide-pins-" + Guid.NewGuid().ToString("N") + ".ini");
                try
                {
                    File.WriteAllLines(file, settings.Entries().Select(kv => kv.Key + "=" + kv.Value));
                    var read = Settings.Read(file);
                    Check(read.Pinned.SequenceEqual(settings.Pinned) && read.PinsOpen, "the settings file keeps them in order");
                }
                finally { File.Delete(file); }
                Check(!Pins.Connected(@"Q:\Somewhere") || Directory.GetLogicalDrives().Contains(@"Q:\"), "a drive that is not there is told without asking for it");
                await CheckPinBar(Check, Idle);
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                settings.Pinned.Clear();
                settings.Pinned.AddRange(before);
                settings.PinsOpen = open;
                settings.PinsShown = visible;
            }
            return FinishCheck(Path.ChangeExtension(output, ".pins.txt"), report, "PINS CHECK", ok);
        }
    }
}
