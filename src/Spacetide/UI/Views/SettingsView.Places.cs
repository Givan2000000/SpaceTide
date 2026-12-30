using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The schedule's own list: every drive, group and added folder, each with a box and when it is scanned next.
    public sealed partial class SettingsView
    {
        readonly List<string> _offered = new List<string>();   // folders whose box was cleared: they stay to be picked again while the page is open

        internal static bool SelectScheduledDrive(Dictionary<char, string> volumes, char letter, string id, bool selected)
        {
            if (string.IsNullOrEmpty(id)) return false;
            // The unavailable drive and its replacement can both have a box until the list is made again.
            if (selected) volumes[letter] = id;
            else if (volumes.TryGetValue(letter, out string current) && string.Equals(current, id, StringComparison.OrdinalIgnoreCase))
                volumes.Remove(letter);
            else return false;
            return true;
        }

        /// <param name="changed">Told after each change of what is chosen.</param>
        FrameworkElement ScheduledPlaces(Action changed)
        {
            var rows = new StackPanel();
            var nexts = new List<(string Target, CheckBox Box, TextBlock Next)>();
            var settings = S;
            (char Letter, string Name, string Id, bool Waits)[] found = null;
            DriveWatch watch = null;   // while the page is open

            void Add(string icon, string name, string detail, string tip, string target, bool chosen, bool can, Func<bool, Task> choose, Button more)
            {
                var sign = V.Icon(icon, 14, V.Res("Text2"));
                sign.Margin = V.Space(right: 8);
                var label = new DockPanel { Background = System.Windows.Media.Brushes.Transparent, Children = { sign, MainWindow.Named(name, detail) } };
                var box = new CheckBox { Content = label, IsChecked = chosen, IsEnabled = can, ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetName(box, name);
                var next = V.Text("", "Caption");
                next.VerticalAlignment = VerticalAlignment.Center;
                next.Margin = V.Space(left: 12);
                box.Click += async (s, e) =>
                {
                    if (settings != S) return;
                    await choose(box.IsChecked == true);
                    if (settings == S) changed();
                };
                // (the same room at the end of each, so that the times stand under each other)
                var end = new Border { Width = 34, Child = more };
                DockPanel.SetDock(end, Dock.Right);
                DockPanel.SetDock(next, Dock.Right);
                rows.Children.Add(new DockPanel { MinHeight = 32, Children = { end, next, box } });
                nexts.Add((target, box, next));
            }

            Button Small(string icon, string tip, Action<Button> click)
            {
                var button = new Button { Style = V.StyleOf("IconButton"), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
                button.Content = V.SignOn(button, icon, icon == "IcClose" ? 10 : 14);
                button.Click += (s, e) => click(button);
                return button;
            }

            async void Choose()
            {
                string picked = await ScanSetDialog.AskAsync(Window.GetWindow(this), null, LocationUse.Group);
                if (string.IsNullOrEmpty(picked) || settings != S) return;
                foreach (string part in ScanSet.Parts(ScanSet.Canonical(picked))) await Settings.PutOnSchedule(part);
                Changed();
            }

            async void NewGroup()
            {
                if (await GroupNameDialog.Create(Window.GetWindow(this)) is not { } made || settings != S) return;
                await Settings.PutOnSchedule(made);
                Changed();
            }

            void Changed()
            {
                changed();
                Show();
            }

            void Show()
            {
                rows.Children.Clear();
                nexts.Clear();
                // (the disk that is shown, not one that takes its letter meanwhile)
                Func<bool, Task> Drive(char letter, string id, bool again) => on =>
                {
                    SelectScheduledDrive(settings.ScheduleVolumes, letter, id, on);
                    if (again) Dispatcher.BeginInvoke(new Action(Show));   // (its letter was another disk's)
                    return Task.CompletedTask;
                };
                var gone = settings.ScheduleVolumes.Where(old => !found.Any(disk => disk.Letter == old.Key && string.Equals(disk.Id, old.Value, StringComparison.OrdinalIgnoreCase))).ToList();
                foreach (var disk in found)
                    Add("IcDrive", disk.Name, disk.Waits ? Words.Get("Reading the drive…") : null, null, disk.Letter + @":\", settings.ScheduleVolumes.TryGetValue(disk.Letter, out string id) &&
                        string.Equals(id, disk.Id, StringComparison.OrdinalIgnoreCase), disk.Id != null, Drive(disk.Letter, disk.Id, gone.Any(old => old.Key == disk.Letter)), null);
                foreach (var old in gone)
                    Add("IcDrive", old.Key + ":", Words.Alone(Words.Get("not connected")), null, old.Key + @":\", true, true, Drive(old.Key, old.Value, false), null);
                Func<bool, Task> Place(string target) => on =>
                {
                    if (on) return Settings.PutOnSchedule(target);
                    if (!ScanSet.IsSet(target)) _offered.Add(target);
                    settings.TakeOffSchedule(target);
                    return Task.CompletedTask;
                };
                var groups = settings.ScanSets.Concat(settings.SchedulePlaces.Select(place => place.Target).Where(ScanSet.IsSet))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Where(set => !Wsl.Touches(set)).OrderBy(set => settings.GroupName(set) == null).ToList();
                foreach (string group in groups)
                    Add("IcFiles", LocationButton.Label(group), PartCount(group), string.Join("\n", ScanSet.Parts(group)), group, OnList(group), true, Place(group),
                        Small("IcMore", Words.Get("Change this group"), button => ButtonMenu.Toggle(button, () => GroupMenu(group))));
                var folders = settings.SchedulePlaces.Select(place => place.Target).Where(target => !ScanSet.IsSet(target)).Concat(_offered)
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(folder => folder, StringComparer.CurrentCultureIgnoreCase).ToList();
                foreach (string folder in folders)
                    Add(ScanSet.IsDriveRoot(folder) ? "IcDrive" : "IcFolder", ScanSet.ShortName(folder), FileTree.FolderOf(folder), folder, folder, OnList(folder), true, Place(folder), Small("IcClose", Words.Get("Remove from list"), button =>
                    {
                        _offered.RemoveAll(one => string.Equals(one, folder, StringComparison.OrdinalIgnoreCase));
                        settings.TakeOffSchedule(folder);
                        Changed();
                    }));
                var add = new WrapPanel { Margin = V.Space(top: 8) };
                foreach (var (text, act, icon) in new[] { ("Choose drives and folders…", (Action)Choose, "IcFolderOpen"), ("New group…", NewGroup, "IcFiles") })
                {
                    var button = V.Button(Words.Get(text), (s, e) => act(), null, icon);
                    button.Margin = V.Space(right: 8, bottom: 4);
                    add.Children.Add(button);
                }
                rows.Children.Add(add);
                Tell();
            }

            bool OnList(string target) => settings.SchedulePlaces.Any(place => place.Is(target));

            ContextMenu GroupMenu(string group)
            {
                var menu = new ContextMenu();
                var m = new PageMenu(menu.Items);
                m.Add(Words.Get("Rename"), () => { GroupNameDialog.Ask(Window.GetWindow(this), group); Show(); RefreshPreview(); }, "IcText");
                m.Add(Words.Get("Edit…"), async () => { if (await GroupNameDialog.Change(Window.GetWindow(this), group) != null && settings == S) Changed(); }, "IcFolderOpen");
                m.Line();
                m.Add(Words.Get("Remove"), () =>
                {
                    settings.TakeOffSchedule(group);
                    settings.ForgetSet(group);
                    settings.NameGroup(group, null);
                    Changed();
                }, "IcClose");
                return menu;
            }

            async void Tell()
            {
                var plan = await BackgroundTasks.Plan();
                foreach (var (target, box, next) in nexts)
                {
                    var one = box.IsChecked == true ? BackgroundTasks.Covering(plan, target) : null;
                    next.Text = one?.Said ?? "";
                    next.ToolTip = one?.Why;
                }
            }

            rows.Loaded += async (s, e) =>
            {
                BackgroundTasks.PlanChanged += Tell;
                if (found != null) Tell();
                // A slow or sleeping device must not block Settings. Only probe when the picker is open.
                var here = watch = new DriveWatch();
                try { await here.Began; }
                catch (Exception ex) { App.WriteCrash("reading drives for scheduled scans", ex); }
                if (watch != here) return;
                here.Changed += ListDrives;
                ListDrives();
            };
            rows.Unloaded += (s, e) =>
            {
                BackgroundTasks.PlanChanged -= Tell;
                watch?.Close();
                watch = null;
            };
            return rows;

            async void ListDrives()
            {
                var (here, drives) = (watch, watch.All);
                Func<char, string> id = VolumeInfo.VolumeName;
#if TESTS
                if (HomeView.FakeDrives != null) id = letter => "sample-" + letter;
#endif
                var listed = await Task.Run(() => drives.ConvertAll(d => (d.Letter, d.DisplayNameIn(Words.Get), id(d.Letter), d.Waits)).ToArray());
                if (watch != here || settings != S || found?.SequenceEqual(listed) == true) return;
                found = listed;
                Show();
            }
        }

        /// <summary>"2 drives, 1 folder"</summary>
        static string PartCount(string group)
        {
            var parts = ScanSet.Parts(group);
            int drives = parts.Count(ScanSet.IsDriveRoot), folders = parts.Length - drives;
            return folders == 0 ? ToolList.Count(drives, "drive", "drives") : drives == 0 ? ToolList.Count(folders, "folder", "folders")
                : ToolList.Count(drives, "drive", "drives") + ", " + ToolList.Count(folders, "folder", "folders");
        }
    }
}
