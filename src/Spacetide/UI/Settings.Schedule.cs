using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// A folder or a group of drives and folders on the schedule, with the disk behind each drive letter: what is put in place of
    /// a disk that was taken away is never scanned in its stead.  Whole drives are in <see cref="Settings.ScheduleVolumes"/>.
    /// </summary>
    internal sealed class SchedulePlace
    {
        internal readonly string Target;
        readonly Dictionary<char, string> _volumes;

        SchedulePlace(string target, Dictionary<char, string> volumes) { Target = target; _volumes = volumes; }

        /// <summary>(It asks each drive for its name: not on the window's thread.)</summary>
        internal static SchedulePlace Of(string target)
        {
            var volumes = new Dictionary<char, string>();
            foreach (char letter in Letters(target)) volumes[letter] = VolumeInfo.VolumeName(letter) ?? "";
            return new SchedulePlace(target, volumes);
        }

        static IEnumerable<char> Letters(string target) =>
            ScanSet.Parts(target).Where(part => part.Length > 1 && part[1] == ':').Select(part => char.ToUpperInvariant(part[0])).Distinct();

        /// <summary>"C=\\?\Volume{…},D=…>C:\Users|D:\Work"; null for anything else.</summary>
        internal static SchedulePlace Parse(string text)
        {
            int cut = text?.IndexOf('>') ?? -1;
            if (cut < 0) return null;
            string target = ScanSet.Canonical(text.Substring(cut + 1));
            if (target.Length == 0) return null;
            var volumes = new Dictionary<char, string>();
            foreach (string pair in text.Substring(0, cut).Split(','))
                if (pair.Length > 1 && pair[1] == '=') volumes[char.ToUpperInvariant(pair[0])] = pair.Substring(2);
            return Letters(target).All(volumes.ContainsKey) ? new SchedulePlace(target, volumes) : null;
        }

        public override string ToString() => string.Join(",", _volumes.Select(volume => volume.Key + "=" + volume.Value)) + ">" + Target;

        internal bool Is(string target) => string.Equals(Target.TrimEnd('\\'), (target ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>It, or one of the drives and folders of a group.</summary>
        internal bool Has(string target) => Is(target) || ScanSet.IsSet(Target) && ScanSet.Parts(Target).Any(part => string.Equals(part.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

        /// <summary>One of its disks is here, and none of them was replaced by another.</summary>
        internal bool Connected()
        {
            bool any = ScanSet.Parts(Target).Any(part => part.StartsWith(@"\\", StringComparison.Ordinal));
            foreach (var volume in _volumes)
            {
                string now = VolumeInfo.VolumeName(volume.Key) ?? "";
                if (now.Length == 0 && volume.Value.Length > 0) continue;   // (not connected: the others of the group are scanned)
                if (!string.Equals(now, volume.Value, StringComparison.OrdinalIgnoreCase)) return false;
                any = true;
            }
            return any;
        }
    }

    // Groups of drives and folders: the names they were given, and their place on the schedule.
    public sealed partial class Settings
    {
        /// <summary>Replaced as a whole: a check reads it on another thread.</summary>
        internal SchedulePlace[] SchedulePlaces = Array.Empty<SchedulePlace>();
        const int MostPlaces = 60, MostNamed = 60;
        internal const int LongestName = 60;

        Dictionary<string, string> _groupNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The name a group was given; null without one.</summary>
        internal string GroupName(string target) => target != null && _groupNames.TryGetValue(target, out string name) ? name : null;

        /// <summary>A group that is in no list any more has no use for its name.</summary>
        bool Lists(string group) => ScanSets.Contains(group, StringComparer.OrdinalIgnoreCase) || SchedulePlaces.Any(place => place.Is(group));

        /// <summary>Another group goes by this name.</summary>
        internal bool HasGroupName(string name, string but) =>
            _groupNames.Any(one => Lists(one.Key) && !string.Equals(one.Key, but, StringComparison.OrdinalIgnoreCase) && string.Equals(one.Value, Tidy(name), StringComparison.CurrentCultureIgnoreCase));

        /// <summary>Gives a group a name, or with an empty one takes it away.</summary>
        internal void NameGroup(string target, string name)
        {
            name = Tidy(name);
            if (!ScanSet.IsSet(target) || (GroupName(target) ?? "") == name) return;
            var names = new Dictionary<string, string>(_groupNames, StringComparer.OrdinalIgnoreCase);
            if (name.Length == 0) names.Remove(target);
            else names[target] = name;
            _groupNames = names;
        }

        static string Tidy(string name)
        {
            name = string.Join(" ", (name ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return name.Length > LongestName ? name.Substring(0, Controls.NameText.Whole(name, LongestName, -1)).TrimEnd() : name;
        }

        /// <summary>A group has other drives and folders now: its name goes with it, and it takes the old one's place on Overview and on the schedule.</summary>
        internal void ReplaceGroup(string old, string changed, SchedulePlace place)
        {
            if (string.Equals(old, changed, StringComparison.OrdinalIgnoreCase)) return;
            string name = GroupName(old);
            NameGroup(old, null);
            if (name != null && ScanSet.IsSet(changed)) NameGroup(changed, name);
            int at = ScanSets.FindIndex(set => string.Equals(set, old, StringComparison.OrdinalIgnoreCase));
            ScanSets.RemoveAll(set => string.Equals(set, old, StringComparison.OrdinalIgnoreCase) || string.Equals(set, changed, StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && ScanSet.IsSet(changed)) ScanSets.Insert(Math.Min(at, ScanSets.Count), changed);
            if (SchedulePlaces.Any(one => one.Is(old)) && place != null)
                SchedulePlaces = SchedulePlaces.Where(one => !one.Is(changed) || one.Is(old)).Select(one => one.Is(old) ? place : one).ToArray();
        }

        /// <summary>Those without a name make room for new ones; one that was given a name stays until it is removed.</summary>
        void KeepSets()
        {
            while (ScanSets.Count(set => GroupName(set) == null) > MaxSets) ScanSets.RemoveAt(ScanSets.FindLastIndex(set => GroupName(set) == null));
        }

        /// <summary>Whether a location is still on the schedule and on the disk it was chosen on.</summary>
        internal bool WatchesPlace(string target)
        {
            if (!ScheduleSelected || Schedule.IsOff) return true;
            if (ScanSet.IsDriveRoot(target) && WatchesDrive(char.ToUpperInvariant(target[0]))) return true;
            return SchedulePlaces.Any(place => place.Has(target) && place.Connected());
        }

        /// <summary>Puts a drive, a folder or a group on the schedule's own list.</summary>
        internal static async Task PutOnSchedule(string target)
        {
            var settings = Current;
            if (ScanSet.IsDriveRoot(target))
            {
                char letter = char.ToUpperInvariant(target[0]);
                string id = await Task.Run(() => VolumeInfo.VolumeName(letter));
                if (settings != Current) return;
                if (!string.IsNullOrEmpty(id)) { settings.ScheduleVolumes[letter] = id; return; }
            }
            var place = await Task.Run(() => SchedulePlace.Of(target));
            if (settings == Current) settings.SchedulePlaces = settings.SchedulePlaces.Where(one => !one.Is(target)).Append(place).ToArray();
        }

        internal void TakeOffSchedule(string target)
        {
            if (ScanSet.IsDriveRoot(target)) ScheduleVolumes.Remove(char.ToUpperInvariant(target[0]));
            SchedulePlaces = SchedulePlaces.Where(one => !one.Is(target)).ToArray();
        }

        internal bool SchedulesNothing => ScheduleSelected && ScheduleVolumes.Count == 0 && SchedulePlaces.Length == 0;

        void ReadGroups(Dictionary<string, string> map)
        {
            for (int i = 0; i < MostNamed; i++)
                if (map.TryGetValue("GroupName." + i, out string text) && text.IndexOf('>') is int cut and > 0 && ScanSet.IsSet(text.Substring(0, cut)))
                    NameGroup(text.Substring(0, cut), text.Substring(cut + 1));
            var places = new List<SchedulePlace>();
            for (int i = 0; i < MostPlaces; i++)
                if (map.TryGetValue("SchedulePlace." + i, out string text) && SchedulePlace.Parse(text) is { } place && !places.Any(one => one.Is(place.Target))) places.Add(place);
            SchedulePlaces = places.ToArray();
        }

        void WriteGroups(Action<string, object> write)
        {
            int i = 0;
            foreach (var name in _groupNames.Where(name => Lists(name.Key)).Take(MostNamed)) write("GroupName." + i++, name.Key + ">" + name.Value);
            i = 0;
            foreach (var place in SchedulePlaces.Take(MostPlaces)) write("SchedulePlace." + i++, place);
        }
    }
}
