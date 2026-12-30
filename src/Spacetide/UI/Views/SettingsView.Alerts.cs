using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Disk space alerts: from when on, for which drives, and what one looks like.
    public sealed partial class SettingsView
    {
        Action _listWatched;   // the drives to watch once more, by what is chosen now
        List<(VolumeInfo Drive, string Id, bool Disk)> _toWatch;   // as listed last: a page built anew has them from the start

#if TESTS
        /// <summary>The volumes that have a box now.</summary>
        internal IEnumerable<string> Watchable => _toWatch?.Select(one => one.Id) ?? Enumerable.Empty<string>();
#endif

        /// <summary>They were changed on the card of an alert.</summary>
        internal void ShowAlerts() => Rebuild();

        void AddAlerts(Panel page)
        {
            var low = Picker.Of("", "settings-low-space", S.LowSpaceGB > 0 ? -S.LowSpaceGB : S.LowSpacePercent, limit =>
            {
                S.LowSpaceGB = Math.Max(0, -limit);
                if (limit > 0) S.LowSpacePercent = limit;
                BackgroundTasks.WatchSpace(soon: true);
                _listWatched?.Invoke();
                Changed();
            }, new[] { 5, 10, 15, 20 }.Select(Share).Concat(Settings.LowSpaceSizes.Select(size => (size + " GB", -size))).ToArray());   // (a size below 0)
            var growth = Picker.Of("", "settings-growth", S.AlertGB, size =>
            {
                S.AlertGB = size;
                Changed();
            }, (Words.Get("Off"), 0), ("1 GB", 1), ("5 GB", 5), ("20 GB", 20), ("50 GB", 50), ("100 GB", 100));
            low.Fits = growth.Fits = low.Choices.Concat(growth.Choices).Select(choice => (string)choice.Content).ToArray();
            page.Children.Add(Section("Disk space alerts",
                Row("Show alerts", "A card by the clock tells you when a drive is almost full, as long as SpaceTide runs.",
                    Toggle(S.SpaceAlerts, on =>
                    {
                        S.SpaceAlerts = on;
                        if (on)
                        {
                            // (switched on by hand: a drive that is almost full already is news)
                            S.AlertsTold.Clear();
                            S.AlertsBegan = true;
                        }
                        BackgroundTasks.WatchSpace(soon: true);
                        Dispatcher.BeginInvoke(new Action(Rebuild));
                    })),
                !S.SpaceAlerts ? null : Row("Low space warning", "Warns you when a drive has less free space than this.", low),
                !S.SpaceAlerts ? null : Row("When a drive fills up quickly", "After a scheduled scan, if it grew by this much.", growth),
                !S.SpaceAlerts ? null : Wide("Drives to watch", WatchedDrives()),
                !S.SpaceAlerts ? null : Row("Example", null, V.Button(Words.Get("Show"), (s, e) => SpaceAlert.ShowExample()))));
        }

        /// <summary>The drives of this PC with their free space, each with a box.  One whose box was changed is there without being connected, too.</summary>
        FrameworkElement WatchedDrives()
        {
            var rows = new StackPanel();
            var settings = S;
            DriveWatch watch = null;   // while the page is open

            void Add(string id, bool disk, string name, string says, bool low)
            {
                var sign = V.Icon("IcDrive", 14, V.Res("Text2"));
                sign.Margin = V.Space(top: 1, right: 8, bottom: -1);
                var box = new CheckBox
                {
                    Content = new DockPanel { Background = System.Windows.Media.Brushes.Transparent, Children = { sign, MainWindow.Named(name, null) },
                        Margin = V.Space(top: -1, bottom: 1) },   // (the letters level with the box: see V.Icon)
                    IsChecked = settings.WatchedSpace()(id, disk), HorizontalAlignment = HorizontalAlignment.Left,
                };
                AutomationProperties.SetName(box, name);
                box.Click += (s, e) =>
                {
                    if (settings != S) return;
                    bool on = box.IsChecked == true;
                    settings.WatchSpaceOf(id, disk, on, name);
                    if (on) settings.AlertsTold.Remove(id);   // (told of at once where it is almost full)
                    BackgroundTasks.WatchSpace(soon: true);
                    Changed();
                };
                var free = V.Text(says, "Caption");
                free.VerticalAlignment = VerticalAlignment.Center;
                free.Margin = V.Space(left: 12);
                if (low) free.Foreground = V.Res("Warning");
                DockPanel.SetDock(free, Dock.Right);
                rows.Children.Add(new DockPanel { MinHeight = 32, Children = { free, box } });
            }

            void Show()
            {
                rows.Children.Clear();
                foreach (var (drive, id, disk) in _toWatch)
                    if (id != null)   // (a folder that was given a letter: the drive it is on is in the list)
                        Add(id, disk, drive.DisplayNameIn(Words.Get), drive.Waits ? Words.Get("Reading the drive…") :
                            string.Format(Words.Get("{0} free of {1}"), Format.Bytes(drive.FreeBytes), Format.Bytes(drive.TotalBytes)), !drive.Waits && drive.FreeBytes < S.LowSpaceOf(drive.TotalBytes));
                // (kept only where it differs from what the drive has of itself: so that is known of one that is not there)
                foreach (var gone in settings.AlertDrives.Where(one => !_toWatch.Exists(drive => string.Equals(drive.Id, one.Key, StringComparison.OrdinalIgnoreCase))))
                    Add(gone.Key, !gone.Value.On, gone.Value.Name, gone.Key.StartsWith(@"\\?\", StringComparison.Ordinal) ? Words.Alone(Words.Get("not connected")) : null, false);
            }

            async void List()
            {
                if (watch == null) return;
                var (here, drives) = (watch, watch.All);
                var listed = await Task.Run(() => drives.ConvertAll(drive => (Drive: drive, Id:
#if TESTS
                    HomeView.FakeDrives != null ? "sample-" + drive.Letter :
#endif
                    VolumeInfo.VolumeName(drive.Letter), Disk: SpaceWatch.IsDisk(drive.Letter))));
                if (watch != here || settings != S) return;
                _toWatch = listed;
                Show();
            }

            if (_toWatch != null) Show();
            rows.Loaded += async (s, e) =>
            {
                var here = watch = new DriveWatch();
                try { await here.Began; }
                catch (Exception ex) { App.WriteCrash("reading drives for disk space alerts", ex); }
                if (watch != here) return;
                here.Changed += List;
                _listWatched = List;
                List();
            };
            rows.Unloaded += (s, e) =>
            {
                watch?.Close();
                watch = null;
            };
            return rows;
        }
    }
}
