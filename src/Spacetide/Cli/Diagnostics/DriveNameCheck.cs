using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    internal sealed partial class FindFilesDialog
    {
        internal bool DriveContentsForTest(string path) =>
            Picked.Items.Count == 1 && Picked.Items[0] is Entry entry && entry.IsDrive && entry.Path == path &&
            (UseOf(entry) & (FolderUse.Files | FolderUse.Self)) == FolderUse.Files;
    }

    public partial class HomeView
    {
        /// <summary>The menu of a drive as a right click on it fills it.</summary>
        internal ContextMenu MenuForTest(char letter)
        {
            var menu = new ContextMenu();
            FillMenu(menu, DrivePlace(_drives.Find(drive => drive.Letter == letter)));
            return menu;
        }

        internal string NameForTest(char letter) => DrivePlace(_drives.Find(drive => drive.Letter == letter)).Name;
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --demo --view home --action drive-name-check. A drive gets another name from its menu: what the window says for each
        // name, what Windows can answer (made up here: no drive of this PC is asked for anything), and that every page has it at once.
        async Task CheckDriveNames(string image)
        {
            string report = image + ".drive-names.txt";
            void Check(bool ok, string message)
            {
                File.AppendAllText(report, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
                if (!ok) throw new InvalidOperationException(message);
            }
            static IEnumerable<T> All<T>(DependencyObject parent) where T : DependencyObject
            {
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                    if (child is T found) yield return found;
                    foreach (var below in All<T>(child)) yield return below;
                }
            }
            static string Said(string text, params object[] of) => of.Length == 0 ? Words.Get(text) : string.Format(Words.Get(text), of);
            var asked = new List<string>();
            int answer = 0;
            DriveLabel.InsteadForTest = (root, label) => { asked.Add(root + label); return answer; };
            MenuItem Entry(ItemsControl menu) => menu.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, Said("Rename drive…")));
            async Task Open(MenuItem entry, Func<Window, TextBox, Button, Func<string>, Task> use)
            {
                var done = Dispatcher.InvokeAsync(async () =>
                {
                    Window window = null;
                    for (int i = 0; i < 150 && window == null; i++, await Task.Delay(20))
                        window = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsVisible && Said("Rename drive {0}").Replace("{0}", "|").Split('|').All(part => w.Title.Contains(part)));
                    Check(window != null, "the entry opens a window for the new name");
                    try
                    {
                        window.UpdateLayout();
                        var box = All<TextBox>(window).Single();
                        for (int i = 0; i < 150 && !box.IsEnabled; i++) await Task.Delay(20);
                        await use(window, box, All<Button>(window).Single(b => Equals(b.Content, Said("Rename"))),
                            () => string.Join("|", All<TextBlock>(window).Where(t => t.IsVisible && System.Windows.Automation.AutomationProperties.GetLiveSetting(t) == System.Windows.Automation.AutomationLiveSetting.Polite).Select(t => t.Text)));
                    }
                    finally { if (window.IsVisible) window.Close(); }
                }, DispatcherPriority.ApplicationIdle).Task.Unwrap();
                entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await done;
            }
            ShowView("home");
            var home = GetView<HomeView>("home");
            await Task.Delay(300);
            var ofData = Entry(home.MenuForTest('D'));
            Check(ofData != null, "Overview: the menu of a drive has Rename drive…");
            await Open(ofData, async (window, box, rename, says) =>
            {
                Check(window.Title == Said("Rename drive {0}", "D:") && box.Text == "Data" && box.SelectedText == "Data" && !rename.IsEnabled && says() == Said("{0} of {1} characters", 4, 32),
                    "it opens with the present name chosen, how long a name may be, and nothing to do yet");
                box.Text = new string('x', 33);
                Check(!rename.IsEnabled && says() == Said("{0} of {1} characters. Shorten the name.", 33, 32), "a name that is too long is said, not cut");
                box.Text = "";
                Check(rename.IsEnabled && says().Contains(Said("Local disk")), "no name is a choice too, and it says what the drive is called then");
                box.Text = "Archive";
                Check(rename.IsEnabled && says() == Said("{0} of {1} characters", 7, 32), "a name that fits can be given");
                await Shot(window, image + ".dialog.png");
                answer = DriveLabel.AccessDenied;
                rename.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                for (int i = 0; i < 150 && !box.IsEnabled; i++) await Task.Delay(20);
                bool offer = All<Button>(window).Any(b => b.IsVisible && Equals(b.Content, Said("Restart as administrator")));
                Check(window.IsVisible && box.Text == "Archive" && offer == !Elevation.IsAdministrator && (Elevation.IsAdministrator || says() == Said("Windows lets only an administrator rename this drive. Restart SpaceTide as administrator and rename it again.")) &&
                    home.NameForTest('D') == "Data (D:)", "refused for want of rights: the window stays with what was typed, says why and offers the restart; the name is as it was");
                await Shot(window, image + ".refused.png");
                answer = 19;
                rename.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                for (int i = 0; i < 150 && !box.IsEnabled; i++) await Task.Delay(20);
                Check(window.IsVisible && says().StartsWith(Said("Windows did not rename the drive: {0}", "")) && !All<Button>(window).Any(b => b.IsVisible && Equals(b.Content, Said("Restart as administrator"))),
                    "refused for another reason: it says what Windows said");
                answer = 0;
                rename.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                for (int i = 0; i < 150 && window.IsVisible; i++) await Task.Delay(20);
                Check(!window.IsVisible && asked.Count == 3 && asked.TrueForAll(one => one == @"D:\Archive"), "taken: the window closes, and Windows was asked once for each click");
            });
            Check(home.NameForTest('D') == "Archive (D:)" && LocationButton.DriveName(@"D:\") == "Archive (D:)", "Overview and the header have the new name at once");
            await Open(Entry(home.MenuForTest('E')), (window, box, rename, says) =>
            {
                Check(says() == Said("{0} of {1} characters", 6, 11), "exFAT takes 11 characters");
                box.Text = "Twelve chars";
                Check(!rename.IsEnabled && says() == Said("{0} of {1} characters. Shorten the name.", 12, 11), "and not 12");
                return Task.CompletedTask;
            });
            var stick = HomeView.FakeDrives.Find(drive => drive.Letter == 'E');
            stick.FileSystem = "FAT32";
            await Open(Entry(home.MenuForTest('E')), (window, box, rename, says) =>
            {
                box.Text = "a+b";
                Check(!rename.IsEnabled && says() == Said("A drive with {0} can’t have {1} in its name.", "FAT32", "+"), "a character FAT forbids is named");
                return Task.CompletedTask;
            });
            stick.FileSystem = "exFAT";
            Check(asked.Count == 3, "nothing was asked of Windows without a click on Rename");
            var tree = AppState.I.Tree;
            int driveNode = tree.IsSet ? tree.Children(tree.Root).First() : tree.Root;
            var ofScan = ItemMenu.For(this, tree, new[] { driveNode });
            var sub = ofScan.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Said("Tools")));
            Check(Entry(ofScan)?.InputGestureText == "F2" && !sub.Items.OfType<MenuItem>().Any(item => Equals(item.Header, Said("Add to Rename…"))) && !ofScan.Items.OfType<MenuItem>().Any(item => Equals(item.Header, Said("Rename") + "…")), "Explore: the menu of a drive has Rename drive… and no renaming of the folder");
            await Open(Entry(ofScan), async (window, box, rename, says) =>
            {
                Check(box.Text == "Windows", "and it is the same window");
                box.Text = "System";
                rename.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                for (int i = 0; i < 150 && window.IsVisible; i++) await Task.Delay(20);
            });
            Check(home.NameForTest('C') == "System (C:)" && asked.Last() == @"C:\System", "a name given in Explore is on Overview too");

            var addFiles = sub.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Said("Add files to Rename…")));
            Check(addFiles.Icon != null && string.IsNullOrEmpty(addFiles.InputGestureText), "The drive contents command leaves F2 for the label");
            var picker = Dispatcher.InvokeAsync(() =>
            {
                var window = OwnedWindows.OfType<Window>().Single(w => w.IsVisible && w.Title == Said("Add items to Rename"));
                try
                {
                    window.UpdateLayout();
                    Check(All<FindFilesDialog>(window).Single().DriveContentsForTest(tree.GetPath(driveNode)),
                        "The drive opens in Rename with its files selected and the drive itself excluded");
                }
                finally { window.Close(); }
            }, DispatcherPriority.ApplicationIdle);
            addFiles.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await picker;
            Check(GetView<RenameView>("rename").List.Items.Count == 0 && asked.Count == 4, "Cancel leaves the list and drive name alone");

            async Task Shot(Window window, string file)
            {
                window.UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Cli.DeleteFilesPageCheck.CapturePicker(All<System.Windows.Controls.Border>(window).First(border => border.Child is DockPanel), window, file);
            }
        }
    }
}
