using System;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>Another name for a drive: the one it has, how long it may be and what Windows says to the new one.</summary>
    internal static class DriveNameDialog
    {
        /// <summary>The entry in the menu of a drive; nothing where the drive's name is not this PC's to change.</summary>
        internal static void AddItem(PageMenu menu, Window owner, string root, bool key = false)
        {
            if (DriveLabel.CanChange(root)) menu.Add(Words.Get("Rename drive…"), () => Ask(owner, root), "IcLabel", keys: key ? "F2" : null);
        }

        internal static void Ask(Window owner, string root)
        {
            string letter = root.Substring(0, 2);
            VolumeInfo drive = null;
            bool busy = false;
            NameBox box = null;
            var restart = V.Button(Words.Get("Restart as administrator"), (s, e) =>
            {
                box.Window.Close();
                (Application.Current.MainWindow as MainWindow)?.RestartAsAdmin();
            });
            restart.Visibility = Visibility.Collapsed;

            // How long the name may be, or why this one can't be.
            void Look()
            {
                if (drive == null || busy) return;
                string to = box.Name.Text.Trim();
                int most = DriveLabel.Most(drive.FileSystem);
                var unfit = DriveLabel.Unfit(to, drive.FileSystem);
                if (to.Length > most) box.Say(string.Format(Words.Get("{0} of {1} characters. Shorten the name."), to.Length, most), true);
                else if (unfit is char c) box.Say(c < ' ' ? Words.Get("The name holds a character that can’t be seen. Type it again.")
                    : string.Format(Words.Get("A drive with {0} can’t have {1} in its name."), drive.FileSystemName, c), true);
                else if (to.Length == 0) box.Say(string.Format(Words.Get("Without a name it is called “{0}”."), new VolumeInfo { Kind = drive.Kind }.DisplayLabelIn(Words.Get)));
                else box.Say(string.Format(Words.Get("{0} of {1} characters"), to.Length, most));
                box.Rename.IsEnabled = to.Length <= most && unfit == null && to != drive.Label;
            }

            box = new NameBox(owner, string.Format(Words.Get("Rename drive {0}"), letter), Words.Get("Drive name"), Look, async (s, e) =>
            {
                string to = box.Name.Text.Trim();
                busy = true;
                box.Name.IsEnabled = box.Rename.IsEnabled = false;
                restart.Visibility = Visibility.Collapsed;
                box.Say(string.Format(Words.Get("Renaming {0}…"), letter));
                int error = await Task.Run(() =>
                {
                    int answer = DriveLabel.Set(root, to);
#if TESTS
                    if (DriveLabel.InsteadForTest != null) return answer;
#endif
                    if (answer == 0) to = VolumeInfo.Query(root).Label;   // (FAT turns small letters into capitals)
                    return answer;
                });
                busy = false;
                if (error == 0) DriveLabel.Tell(root.Substring(0, 1).ToUpperInvariant() + @":\", to);   // (also when the window was closed meanwhile)
                if (!box.Window.IsLoaded) return;
                if (error == 0)
                {
                    box.Window.Close();
                    return;
                }
                box.Name.IsEnabled = true;
                Look();
                bool rights = error == DriveLabel.AccessDenied && !Elevation.IsAdministrator;
                box.Say(rights ? Words.Get("Windows lets only an administrator rename this drive. Restart SpaceTide as administrator and rename it again.")
                    : string.Format(Words.Get("Windows did not rename the drive: {0}"), DriveLabel.Reason(error)), true);
                restart.Visibility = rights ? Visibility.Visible : Visibility.Collapsed;
                box.Name.Focus();
            });
            box.Name.IsEnabled = false;
            box.Say(Words.Get("Reading the drive…"));

            box.Window.Loaded += async (s, e) =>
            {
                // (a drive at rest takes seconds to answer: the window is there and says so)
                var read = await Task.Run(() =>
                {
#if TESTS
                    if (HomeView.FakeDrives?.Find(fake => string.Equals(fake.Root, root, StringComparison.OrdinalIgnoreCase)) is VolumeInfo sample) return sample;
#endif
                    return VolumeInfo.Query(root);
                });
                if (!box.Window.IsLoaded) return;
                if (!read.IsReady)
                {
                    box.Say(string.Format(Words.Get("{0} is not ready."), letter), true);
                    return;
                }
                drive = read;
                box.Name.Text = drive.Label;
                box.Name.IsEnabled = true;
                Look();
                box.Name.Focus();
                box.Name.SelectAll();
            };
            box.Show(restart);
        }
    }
}
