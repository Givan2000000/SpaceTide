using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Spacetide.Core.Drives
{
    /// <summary>
    /// What drives counted earlier, so a count that grows is noticed: 8 replaced sectors that have been 8 for years are no trouble,
    /// 8 that were 5 last month are.  In drive-health.txt in the data folder, one line a drive and day on which a count was new
    /// (tab-separated: the day, the drive's key, then name=count).  Drives are only asked what the page asks them anyway.
    /// </summary>
    internal static class HealthRecord
    {
        /// <summary>How far back a change is told, and how long lines are kept.</summary>
        const int Days = 365, KeepDays = 3 * Days, KeepPerDrive = 400;

        /// <summary>Test and screenshot runs leave the real record alone.</summary>
        internal static bool Disabled;

        static string FilePath => AppData.Sub("drive-health.txt");

        internal sealed class Entry
        {
            internal DateTime Day;
            internal string Drive;
            internal Dictionary<string, long> Counts = new Dictionary<string, long>();
        }

        /// <summary>What is kept: only counts that never go down on a drive that is well.</summary>
        internal static Dictionary<string, long> CountsOf(DriveHealth d)
        {
            var counts = new Dictionary<string, long>();
            void Add(string name, long? count) { if (count is long there) counts[name] = there; }
            Add(DataErrors, d.MediaErrors);
            Add(Replaced, d.Reallocated);
            Add(Waiting, d.Pending);
            Add(Unreadable, d.Uncorrectable);
            Add(Uncorrected, d.ReportedUncorrectable);
            Add(Cable, d.CrcErrors);
            Add(PowerLost, d.UnsafeShutdowns);
            return counts;
        }

        internal const string DataErrors = "data-errors", Replaced = "replaced", Waiting = "waiting", Unreadable = "unreadable", Uncorrected = "uncorrected", Cable = "cable", PowerLost = "power-lost";

        internal static List<Entry> Load(string file = null)
        {
            try { return Read(file ?? FilePath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return new List<Entry>(); }
        }

        static List<Entry> Read(string path)
        {
            var list = new List<Entry>();
            if (!File.Exists(path)) return list;
            foreach (string line in File.ReadAllLines(path))
                if (Parse(line) is Entry entry) list.Add(entry);
            return list;
        }

        /// <summary>Notes what the drives say now, and gives the record as it was before; the file is written only when a count is new.</summary>
        internal static List<Entry> Note(IEnumerable<DriveHealth> drives, DateTime now, string file = null)
        {
            List<Entry> before;
            try { before = Read(file ?? FilePath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return new List<Entry>(); }   // (it is not written over)
            if (Disabled && file == null || file == null && AppData.WritesHeld) return before;
            var all = new List<Entry>(before);
            bool fresh = false;
            foreach (var d in drives)
            {
                var counts = CountsOf(d);
                if (d.Asleep || d.Silent || counts.Count == 0) continue;
                var last = all.LastOrDefault(entry => entry.Drive == d.Key);
                if (last != null && Same(last.Counts, counts)) continue;
                // (the first reading of a day says since when; one more on that day takes its place only if there was one before)
                if (last != null && last.Day == now.Date && all.Any(entry => entry != last && entry.Drive == d.Key)) all.Remove(last);
                all.Add(new Entry { Day = now.Date, Drive = d.Key, Counts = counts });
                fresh = true;
            }
            if (!fresh) return before;
            try
            {
                string path = file ?? FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var kept = all.Where(entry => (now - entry.Day).TotalDays <= KeepDays || entry == all.Last(last => last.Drive == entry.Drive))
                    .GroupBy(entry => entry.Drive).SelectMany(one => one.Skip(Math.Max(0, one.Count() - KeepPerDrive))).OrderBy(entry => entry.Day);
                string tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(string.Concat(kept.Select(entry => Line(entry) + Environment.NewLine)));
                    fs.Write(bytes, 0, bytes.Length);
                }
                Snapshots.ReplaceWith(tmp, path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return before;
        }

        /// <summary>How many more there are than at the earliest reading of the last year, and when that was; null when there are none.</summary>
        internal static (long More, DateTime Since)? Grown(List<Entry> record, DriveHealth d, string name, DateTime now)
        {
            if (record == null || !CountsOf(d).TryGetValue(name, out long count)) return null;
            // the one line that held a year ago, then those since
            var own = record.Where(entry => entry.Drive == d.Key && entry.Counts.ContainsKey(name)).ToList();
            var first = own.LastOrDefault(entry => (now - entry.Day).TotalDays > Days) ?? own.FirstOrDefault();
            if (first == null || count <= first.Counts[name]) return null;
            // since the last day it still was that few, so far as a reading tells
            return (count - first.Counts[name], own.TakeWhile(entry => entry.Counts[name] == first.Counts[name]).LastOrDefault()?.Day ?? first.Day);
        }

        static bool Same(Dictionary<string, long> a, Dictionary<string, long> b) => a.Count == b.Count && a.All(count => b.TryGetValue(count.Key, out long other) && other == count.Value);

        internal static string Line(Entry entry) => entry.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t" + entry.Drive.Replace('\t', ' ') + "\t" +
            string.Join(" ", entry.Counts.Select(count => count.Key + "=" + count.Value.ToString(CultureInfo.InvariantCulture)));

        internal static Entry Parse(string line)
        {
            var parts = line.Split('\t');
            if (parts.Length != 3 || !DateTime.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
            var entry = new Entry { Day = day, Drive = parts[1] };
            foreach (string one in parts[2].Split(' '))
            {
                int at = one.IndexOf('=');
                if (at <= 0 || !long.TryParse(one.Substring(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long count)) return null;
                entry.Counts[one.Substring(0, at)] = count;
            }
            return entry;
        }

        /// <summary>Forgets it (Settings, "Stored on this PC").</summary>
        internal static void Clear()
        {
            if (Disabled) return;
            try { File.Delete(FilePath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
