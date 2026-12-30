using System;
using System.Collections.Generic;
using System.Linq;
using Spacetide.Core;

namespace Spacetide.UI
{
    // The icon by the clock, and the disk space alerts: which drives are watched, and what was said of each.
    public sealed partial class Settings
    {
        /// <summary>The icon is there as long as SpaceTide runs, not only while its window is closed (<see cref="TrayMode"/>).</summary>
        internal bool ShowTrayIcon = true;
        internal bool SpaceAlerts = true;
        /// <summary>The free space below which a drive is almost full, as a size; 0: <see cref="LowSpacePercent"/> counts.</summary>
        internal int LowSpaceGB;
        internal static readonly int[] LowSpaceSizes = { 10, 20, 50, 100 };

        /// <summary>The drives whose box was ticked or cleared, by volume, with the name each had then: one that is not connected is
        /// in the list by it.  Replaced as a whole: a look at the drives reads it on another thread.</summary>
        internal Dictionary<string, (bool On, string Name)> AlertDrives = new Dictionary<string, (bool On, string Name)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>What was last said of a drive (<see cref="SpaceWatch.Tells"/>), by volume.</summary>
        internal Dictionary<string, int> AlertsTold = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The drives were looked at before.  The first look only remembers: a drive that has been full for years is no news.</summary>
        internal bool AlertsBegan;

        /// <summary>The free space below which a drive of this size is almost full.</summary>
        internal long LowSpaceOf(long total) => SpaceWatch.Limit(total, LowSpacePercent, LowSpaceGB);

        /// <summary>Whether a drive is watched, by its volume and whether it is a disk, for a look on another thread.</summary>
        internal Func<string, bool, bool> WatchedSpace()
        {
            var (chosen, usually) = (AlertDrives, WatchedUnasked());
            return (id, disk) => chosen.TryGetValue(id, out var drive) ? drive.On : usually(id, disk);
        }

        /// <summary>Without a choice: the disks in and at this PC, and what is on the schedule.</summary>
        Func<string, bool, bool> WatchedUnasked()
        {
            bool all = !Schedule.IsOff && !ScheduleSelected && ScheduleAllDrives;
            var scheduled = new HashSet<string>(Schedule.IsOff || !ScheduleSelected ? Enumerable.Empty<string>() : ScheduleVolumes.Values, StringComparer.OrdinalIgnoreCase);
            return (id, disk) => disk || all || scheduled.Contains(id);
        }

        /// <summary>Ticks or clears the box of a drive.  It is kept only where it changes something: a drive never touched goes with the schedule.</summary>
        internal void WatchSpaceOf(string id, bool disk, bool on, string name)
        {
            var chosen = new Dictionary<string, (bool On, string Name)>(AlertDrives, StringComparer.OrdinalIgnoreCase);
            if (WatchedUnasked()(id, disk) == on) chosen.Remove(id);
            else chosen[id] = (on, name);
            AlertDrives = chosen;
        }

        /// <summary>Whether it is news that a drive has this much free space (<see cref="SpaceWatch.Tells"/>).  What was said of it is
        /// kept: SpaceTide does not begin anew with every start.</summary>
        internal bool TellsOf(string id, long free, long total)
        {
            AlertsTold.TryGetValue(id, out int told);
            int before = told;
            bool tells = SpaceWatch.Tells(free, LowSpaceOf(total), ref told);
            if (told == before) return false;
            if (told == 0) AlertsTold.Remove(id);
            else AlertsTold[id] = told;
            if (this == Current) Save();
            return tells;
        }

        void ReadAlerts(Dictionary<string, string> map)
        {
            ShowTrayIcon = Bool(map, "ShowTrayIcon", true);
            SpaceAlerts = Bool(map, "SpaceAlerts", true);
            int size = Int(map, "LowSpaceGB", 0);
            LowSpaceGB = LowSpaceSizes.Contains(size) ? size : 0;
            AlertsBegan = Bool(map, "AlertsBegan", false);
            for (int i = 0; i < MostPlaces; i++)
            {
                // "+\\?\Volume{…}>Data (D:)"
                if (map.TryGetValue("AlertDrive." + i, out string text) && text.IndexOf('>') is int cut and > 1 && text[0] is '+' or '-')
                    AlertDrives[text.Substring(1, cut - 1)] = (text[0] == '+', text.Substring(cut + 1));
                // "1\\?\Volume{…}"
                if (map.TryGetValue("AlertTold." + i, out text) && text.Length > 1 && text[0] is '1' or '2')
                    AlertsTold[text.Substring(1)] = text[0] - '0';
            }
        }

        void WriteAlerts(Action<string, object> write)
        {
            if (!ShowTrayIcon) write("ShowTrayIcon", false);
            if (!SpaceAlerts) write("SpaceAlerts", false);
            if (LowSpaceGB != 0) write("LowSpaceGB", LowSpaceGB);
            if (AlertsBegan) write("AlertsBegan", true);
            int i = 0;
            foreach (var drive in AlertDrives.Take(MostPlaces)) write("AlertDrive." + i++, (drive.Value.On ? "+" : "-") + drive.Key + ">" + drive.Value.Name);
            i = 0;
            foreach (var drive in AlertsTold.Take(MostPlaces)) write("AlertTold." + i++, drive.Value + drive.Key);
        }
    }
}
