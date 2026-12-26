using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        void AddScanning(Panel page)
        {
            page.Children.Add(Section("Speed",
                Row("How drives are scanned", "Automatic takes the fastest way that works on each drive.",
                    Choice("scanwith", S.ScanWith, v => S.ScanWith = v,
                        (Words.Get("Automatic"), ScanMethod.Auto), (Words.Get("Fast scan"), ScanMethod.Mft), (Words.Get("Standard scan"), ScanMethod.Enumerate))),
                Row("Scan priority", "Lower keeps your PC responsive while a scan runs.",
                    Choice("scan-priority", S.ScanPriority, v => S.ScanPriority = v,
                        (Words.Get("Normal"), ScanPriority.Normal), (Words.Get("Lower"), ScanPriority.Low))),
                Row("Folders read at once", WorkersText(),
                    Choice("threads", S.ScanThreads, v => S.ScanThreads = v,
                        (Words.Get("Automatic"), 0), ("4", 4), ("8", 8), ("16", 16), ("32", 32)))));

            page.Children.Add(Section("Refreshing results",
                Row("Refresh changed folders", "F5 always runs a full scan. Use the change journal for background updates.",
                    Toggle(S.JournalRefresh, v => S.JournalRefresh = v)),
                Row("Track changes while SpaceTide is closed",
                    "Refreshing is faster after a break. A small helper starts with Windows.",
                    Toggle(!Settings.Disabled && JournalFollower.Enabled, v =>
                    {
                        if (Settings.Disabled) return;
                        string problem = JournalFollower.SetEnabled(v);
                        if (problem == null) S.FollowChanges = v;
                        else { _main.Toast(Words.Get(problem), kind: NoteKind.Problem); Dispatcher.BeginInvoke(new Action(Rebuild)); }
                    }))));

            page.Children.Add(Section("Advanced scan options",
                Row("Faster duplicate search",
                    "Works when SpaceTide runs as administrator.",
                    Toggle(S.DuplicatesFromDrive, v => S.DuplicatesFromDrive = v)),
                Row("Names in permission reports", "Turn this off if reports are slow on a company network.",
                    Toggle(S.ResolvePermissionAccounts, v => S.ResolvePermissionAccounts = v))));
        }

        int _workersShown;

        static int ScanWorkers()
        {
            var t = AppState.I.Tree;
            return t != null && t.ScanThreads > 0 && Format.ScanName(t.ScanMethod) == "Standard scan" ? t.ScanThreads : 0;
        }

        string WorkersText()
        {
            string text = Words.Get("Automatic suits most drives.");
            _workersShown = ScanWorkers();
            if (_workersShown > 0) text += " " + string.Format(Words.Get("The current scan used {0}."), _workersShown);
            return text;
        }

        /// <summary>Scheduled scans: every so many hours, or at a time of day, on days of the week or of the month.
        /// A change is the schedule's new start: a time chosen today is first due after now.</summary>
        void AddSchedule(Panel page)
        {
            var scheduled = new List<FrameworkElement>();
            void ScheduleChanged(bool rebuild = true)
            {
                S.ScheduleSince = DateTime.Now;
                S.Save();
                BackgroundTasks.Apply();
                if (rebuild) Dispatcher.BeginInvoke(new Action(Rebuild));   // the rows that depend on it, and when the next one is
                else RefreshPreview();   // when the next one is: the page stays, with what is being clicked on it
            }
            var schedule = S.Schedule;
            scheduled.Add(Row("Frequency",
                    "Scans run while SpaceTide is open or waiting by the clock.",
                    Choice("schedule", schedule.Kind, v =>
                    {
                        S.Schedule = new ScanSchedule { Kind = v, Hours = schedule.Hours, Minute = schedule.Minute, Days = schedule.Days, Day = schedule.Day };
                        ScheduleChanged();
                    }, (Words.Get("Off"), ScheduleKind.Off), (Words.Get("Interval"), ScheduleKind.Every), (Words.Get("Daily"), ScheduleKind.Daily), (Words.Get("Weekly"), ScheduleKind.Weekly), (Words.Get("Monthly"), ScheduleKind.Monthly))));
            // the time of day, typed: 02:00, 14.30, 730
            TextBox TimeBox()
            {
                var box = new TextBox { Text = Region.Unmarked(schedule.Clock), MinWidth = 96, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = string.Format(Words.Get("Use local time, for example {0}. Press Enter to save."), Format.Clock(DateTime.Today.AddHours(14.5))) };
                System.Windows.Automation.AutomationProperties.SetName(box, Words.Get("Scan time"));
                void Take()
                {
                    int minute = ScanSchedule.ParseTime(box.Text);
                    if (minute >= 0 && minute != schedule.Minute)
                    {
                        schedule.Minute = minute;
                        ScheduleChanged(rebuild: false);
                    }
                    box.Text = Region.Unmarked(schedule.Clock);   // as it is kept, or - not a time - what it was
                }
                box.LostFocus += (s, e) => Take();
                box.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Take(); };
                return box;
            }
            WrapPanel Line(params UIElement[] parts)
            {
                var line = new WrapPanel();
                foreach (var p in parts) line.Children.Add(p);
                return line;
            }
            TextBlock Word(string text) => new TextBlock { Text = Words.Get(text), VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(left: 8, right: 8), Foreground = V.Res("Text2") };
            if (schedule.Kind == ScheduleKind.Every)
                scheduled.Add(Row("Time between checks", null,
                    Choice("scheduleevery", schedule.Hours, v =>
                    {
                        schedule.Hours = v;
                        ScheduleChanged();
                    }, (Words.Get("1 hour"), 1), (Words.Get("6 hours"), 6), (Words.Get("12 hours"), 12), (Words.Get("24 hours"), 24))));
            else if (schedule.Kind == ScheduleKind.Daily)
                scheduled.Add(Row("Scan time", null, TimeBox()));
            else if (schedule.Kind == ScheduleKind.Weekly)
            {
                var days = new WrapPanel();
                foreach (int i in ScanSchedule.Week)
                {
                    int bit = 1 << i;
                    var day = new CheckBox { Content = Words.Get(ScanSchedule.DayNames[i]), IsChecked = (schedule.Days & bit) != 0, Margin = new Thickness(days.Children.Count == 0 ? 0 : 10, 5, 0, 5), VerticalAlignment = VerticalAlignment.Center };
                    day.Click += (s, e) =>
                    {
                        int before = schedule.Days;
                        schedule.Days = day.IsChecked == true ? schedule.Days | bit : schedule.Days & ~bit;
                        ScheduleChanged(rebuild: before == 0 || schedule.Days == 0);   // (what is said under it)
                    };
                    days.Children.Add(day);
                }
                days.VerticalAlignment = VerticalAlignment.Center;
                scheduled.Add(Row("Days and time", schedule.Days == 0 ? "Choose at least one day." : null, Line(days, Line(Word("at"), TimeBox()))));
            }
            else if (schedule.Kind == ScheduleKind.Monthly)
            {
                var dayBox = new TextBox { Text = schedule.Day.ToString(), Width = 66, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, ToolTip = Words.Get("Enter a day from 1 to 31. Press Enter to save.") };
                System.Windows.Automation.AutomationProperties.SetName(dayBox, Words.Get("Day of the month"));
                void TakeDay()
                {
                    if (int.TryParse(dayBox.Text.Trim(), out int d) && d >= 1 && d <= 31 && d != schedule.Day)
                    {
                        schedule.Day = d;
                        ScheduleChanged(rebuild: false);
                    }
                    dayBox.Text = schedule.Day.ToString();
                }
                dayBox.LostFocus += (s, e) => TakeDay();
                dayBox.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) TakeDay(); };
                scheduled.Add(Row("Day and time", "Shorter months use their last day.", Line(Word("Day"), dayBox, Word("at"), TimeBox())));
            }
            if (!schedule.IsOff)
            {
                scheduled.Add(Row("Locations to check", S.ScheduleSelected ? "Selected drives" :
                    null,
                    Choice("scheduleall", S.ScheduleSelected ? 2 : S.ScheduleAllDrives ? 1 : 0, v =>
                    {
                        S.ScheduleAllDrives = v == 1;
                        S.ScheduleSelected = v == 2;
                        ScheduleChanged();
                    }, (Words.Get("Saved locations"), 0), (Words.Get("Include all drives"), 1), (Words.Get("Selected drives"), 2))));
                if (S.ScheduleSelected)
                    scheduled.Add(Wide("Selected drives", DriveChoices(ScheduleChanged)));
            }
            scheduled.Add(Row("Scheduled scans so far", null, V.Button(Words.Get("Scan history"),
                (s, e) => _main.ShowLog("scans", ScanSource.ScheduledKind), null, "IcHistory")));
            scheduled.Add(Row("System tray and alerts", S.TrayMode
                ? "Scans run even with the window closed."
                : "Closing the window stops the scans. Let SpaceTide stay by the clock to keep them going.",
                V.Button(Words.Get("Tray settings"), (s, e) => ShowCard("general", "Background work"))));
            page.Children.Add(Section("Scan schedule", scheduled));
        }

        internal static bool SelectScheduledDrive(Dictionary<char, string> volumes, char letter, string id, bool selected)
        {
            if (string.IsNullOrEmpty(id)) return false;
            // The unavailable drive and its replacement can both have a box until the panel rebuilds.
            if (selected) volumes[letter] = id;
            else if (volumes.TryGetValue(letter, out string current) && string.Equals(current, id, StringComparison.OrdinalIgnoreCase))
                volumes.Remove(letter);
            else return false;
            return true;
        }

        /// <param name="changed">Told whether the boxes have to be made again: another drive took the letter of one that was chosen.</param>
        FrameworkElement DriveChoices(Action<bool> changed)
        {
            var drives = new WrapPanel();
            var settings = S;
            drives.Loaded += async (s, e) =>
            {
                if (drives.Children.Count > 0) return;
                // A slow or sleeping device must not block Settings. Only probe when the picker is open.
                (char Letter, string DisplayName, string Id)[] found;
                try
                {
#if TESTS
                    if (HomeView.FakeDrives != null)
                        found = HomeView.FakeDrives.Select(d => (d.Letter, d.DisplayNameIn(Words.Get), "sample-" + d.Letter)).ToArray();
                    else
#endif
                        found = await Task.Run(() => ScanSet.LocalDrives().Select(d =>
                            (d.Letter, d.DisplayNameIn(Words.Get), VolumeInfo.VolumeName(d.Letter))).ToArray());
                }
                catch (Exception ex)
                {
                    App.WriteCrash("reading drives for scheduled scans", ex);
                    drives.Children.Add(V.Text(Words.Get("Unavailable"), "Caption"));
                    return;
                }
                if (!drives.IsLoaded || settings != S || drives.Children.Count > 0) return;
                void Add(char letter, string label, string id, bool selected)
                {
                    var box = new CheckBox { Content = label.Replace("_", "__"), IsChecked = selected, IsEnabled = id != null,
                        Margin = V.Space(top: 4, right: 18, bottom: 6) };
                    box.Click += (sender, args) =>
                    {
                        bool replaces = settings.ScheduleVolumes.TryGetValue(letter, out string was) && !string.Equals(was, id, StringComparison.OrdinalIgnoreCase);
                        if (settings == S && SelectScheduledDrive(settings.ScheduleVolumes, letter, id, box.IsChecked == true))
                            changed(replaces);
                    };
                    drives.Children.Add(box);
                }
                if (found.Length == 0 && settings.ScheduleVolumes.Count == 0)
                    drives.Children.Add(V.Text(Words.Get("Unavailable"), "Caption"));
                foreach (var disk in found)
                    Add(disk.Letter, disk.DisplayName, disk.Id, settings.ScheduleVolumes.TryGetValue(disk.Letter, out string id) &&
                        string.Equals(id, disk.Id, StringComparison.OrdinalIgnoreCase));
                foreach (var old in settings.ScheduleVolumes)
                    if (!found.Any(d => d.Letter == old.Key && string.Equals(d.Id, old.Value, StringComparison.OrdinalIgnoreCase)))
                        Add(old.Key, old.Key + ": (" + Words.Get("Unavailable") + ")", old.Value, true);
            };
            return drives;
        }
    }
}
