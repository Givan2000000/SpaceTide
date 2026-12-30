using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;

namespace Spacetide.UI
{
    // Disk space alerts: the free space is looked at once a minute as long as SpaceTide runs, and a scheduled scan tells what grew.
    public static partial class BackgroundTasks
    {
        static DispatcherTimer _space;
        static bool _looking;

#if TESTS
        /// <summary>What a look finds in a check.  Without it a developer copy that works with real settings looks at nothing: its card would come
        /// up on the screen of whoever is at the PC.</summary>
        internal static Func<Func<string, bool, bool>, List<SpaceWatch.Drive>> SpaceForTest;
#endif

        static bool TellsOfSpace => Settings.Current.SpaceAlerts && !Exiting && App.OneMore == null && (
#if TESTS
            SpaceForTest != null || !SkipStartupRegistration &&
#endif
            !Settings.Disabled);

        /// <summary>Begins or ends the look at the free space, as Settings has it.</summary>
        /// <param name="soon">something about the alerts was changed: at once, not with the next look</param>
        internal static void WatchSpace(bool soon = false)
        {
            if (!TellsOfSpace)
            {
                _space?.Stop();
                SpaceAlert.Close();
                return;
            }
            if (_space == null)
            {
                _space = new DispatcherTimer(DispatcherPriority.Background);
                _space.Tick += (s, e) =>
                {
                    _space.Interval = TimeSpan.FromMinutes(1);
                    _ = LookAtSpace();
                };
            }
            else if (_space.IsEnabled && !soon) return;
            _space.Interval = TimeSpan.FromSeconds(soon ? 1 : 20);   // (the start is over by then)
            _space.Start();
        }

        internal static async Task LookAtSpace()
        {
            if (_looking) return;   // (a drive takes its time)
            _looking = true;
            try
            {
                var settings = Settings.Current;
                var watched = settings.WatchedSpace();
                var drives = await Task.Run(() =>
#if TESTS
                    SpaceForTest?.Invoke(watched) ??
#endif
                    SpaceWatch.Look(watched));
                if (settings != Settings.Current || !TellsOfSpace) return;
                var full = drives.FindAll(drive => drive.Total > 0 && settings.TellsOf(drive.Id, drive.Free, drive.Total));
                SpaceAlert.Follow(drives);
                if (!settings.AlertsBegan)
                {
                    settings.AlertsBegan = true;
                    settings.Save();
                    return;
                }
                if (full.Count == 0) return;
                var items = await Task.Run(() => full.ConvertAll(drive => Known(drive.Root, drive.Free, drive.Total)));
                if (settings == Settings.Current && TellsOfSpace) SpaceAlert.Show(items);
            }
            catch (Exception ex) { App.WriteCrash("free space", ex); }
            finally { _looking = false; }
        }

        /// <summary>A drive for the card, with its free space as it was found or as it is now.  (It is asked for its name: not on the thread of the window.)</summary>
        internal static SpaceAlert.Item Known(string root, long free = 0, long total = 0)
        {
            char letter = VolumeInfo.IsLetterRoot(root) ? char.ToUpperInvariant(root[0]) : '\0';
            string volume = VolumeInfo.VolumeName(letter);
            VolumeInfo drive = null;
#if TESTS
            if ((drive = Views.HomeView.FakeDrives?.Find(sample => sample.Root == root)) != null) volume = "sample-" + letter;
#endif
            drive ??= VolumeInfo.Query(root, null, device: false);
            if (total == 0) (free, total) = (drive.FreeBytes, drive.TotalBytes);
            return new SpaceAlert.Item { Root = root, Id = volume ?? root, Name = drive.DisplayNameIn(Words.Get), Disk = volume == null || SpaceWatch.IsDisk(letter), Free = free, Total = total };
        }

        /// <summary>After a scheduled scan.</summary>
        /// <param name="usedNow">a scan of one place has the used space of the drive it is on, a set what was scanned</param>
        /// <param name="drives">those of a set</param>
        static async void Report(string target, bool set, long usedBefore, long usedNow, long total, TimeSpan since, List<(string Drive, long Before, long Now, long Total)> drives)
        {
            if (!TellsOfSpace) return;
            try
            {
                var settings = Settings.Current;
                var places = await Task.Run(() => set ? drives?.ConvertAll(one => Known(one.Drive, one.Total - one.Now, one.Total)) ?? new List<SpaceAlert.Item>()
                    : new List<SpaceAlert.Item> { Known(VolumeInfo.ForPath(target).Root, total - usedNow, total) });
                if (settings == Settings.Current && TellsOfSpace) SpaceAlert.Show(News(settings, places, target, set ? Words.Label(target) : null, usedBefore, usedNow, since));
            }
            catch (Exception ex) { App.WriteCrash("disk space alert", ex); }
        }

        /// <summary>
        /// What of a scheduled scan is worth a word: that a drive, or what was scanned together, grew by as much as is to be told of, and which
        /// of its drives got almost full.  (The look at the free space does not see a network drive, or one that is mounted in a folder.)
        /// </summary>
        /// <param name="together">the name of drives and folders scanned together; what each of them grew by is not said</param>
        internal static List<SpaceAlert.Item> News(Settings settings, List<SpaceAlert.Item> places, string target, string together, long usedBefore, long usedNow, TimeSpan since)
        {
            string Grew(string name) => BackgroundSchedule.Grew(name, usedBefore, usedNow, (long)settings.AlertGB << 30, since, Words.Get);
            var news = new List<SpaceAlert.Item>();
            foreach (var place in places)
            {
                if (place.Total <= 0 || settings.AlertDrives.TryGetValue(place.Id, out var chosen) && !chosen.On) continue;
                bool full = settings.WatchedSpace()(place.Id, place.Disk) && settings.TellsOf(place.Id, place.Free, place.Total) && settings.AlertsBegan;
                (place.Grew, place.Scan) = (together == null ? Grew(place.Name) : null, target);
                if (full || place.Grew != null) news.Add(place);
            }
            if (together != null && Grew(together) is string grew) news.Add(new SpaceAlert.Item { Id = target, Grew = grew, Scan = target });
            return news;
        }
    }
}
