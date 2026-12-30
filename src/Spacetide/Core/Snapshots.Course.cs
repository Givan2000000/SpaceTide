using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core
{
    // Snapshots, a few folders followed through all of them: what a chart of the history is drawn from.  A scan holds what
    // changed since the one before it, so this reads no more than that, and puts no scan together.
    public static partial class Snapshots
    {
        internal sealed class Course
        {
            /// <summary>What each folder came to: by scan, then by folder; null for a scan that cannot be read.</summary>
            internal long[][] Sizes;
        }

        /// <param name="scans">Scans of one location, the oldest first.</param>
        internal static Course Follow(IReadOnlyList<Info> scans, string[] folders, CancellationToken stop)
        {
            var course = new Course { Sizes = new long[scans.Count][] };
            if (scans.Count == 0) return course;
            var place = new Dictionary<string, int>(folders.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < folders.Length; i++) place[folders[i]] = i;
            var idx = IndexOf(Path.GetDirectoryName(Path.GetFullPath(scans[0].File)));
            var known = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < scans.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                try
                {
                    var steps = new Stack<Info>();
                    var at = scans[i];
                    // The list can outlive its index. A delta still needs its base headers.
                    if (i == 0 && idx.Get(at.Name) == null) Refresh(idx);
                    lock (idx.Sync)
                        while (!known.ContainsKey(at.Name))
                        {
                            steps.Push(at);
                            if (at.IsKeyframe) break;
                            if (steps.Count > 100000 || !idx.ByName.TryGetValue(at.Base, out at)) throw new StaleException("A scan before " + scans[i].Name + " is missing.");
                        }
                    while (steps.Count > 0)
                    {
                        var step = steps.Pop();
                        if (step.IsKeyframe) known[step.Name] = SizesIn(ReadKeyframe(step), place);
                        else known[step.Name] = After(known[step.Base], ReadChanges(step), place);
                    }
                    course.Sizes[i] = known[scans[i].Name];
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { }   // the chart goes on without it
            }
            return course;
        }

        /// <summary>
        /// How large a location was at each scan from the last one that is at least so many days old up to now; none without one
        /// that old.  It is the used space of its drive where every scan knows that, else what was found in the scans.
        /// </summary>
        internal static (DateTime From, long[] Sizes) SizesSince(string target, DateTime now, int days, long used, long found)
        {
            List<Info> scans;
            try { scans = List(target).Where(s => s.Taken < now).OrderBy(s => s.Taken).ToList(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return default; }
            int first = scans.FindLastIndex(s => s.Taken <= now.AddDays(-days));
            if (first < 0) return default;
            bool drive = used > 0 && scans.TrueForAll(s => s.UsedBytes > 0);
            return (scans[first].Taken, scans.Skip(first).Select(s => drive ? s.UsedBytes : s.TotalAlloc).Append(drive ? used : found).ToArray());
        }

        /// <summary>How a location came to the size it has now, as far as earlier scans know.</summary>
        internal sealed class Trend
        {
            internal DateTime From;
            internal int Days;
            /// <summary>At each scan from then on, and now.</summary>
            internal long[] Sizes;
            /// <summary>Until its drive is full at the pace of all its scans; infinity where it does not grow, or is no drive.</summary>
            internal double WeeksLeft = double.PositiveInfinity;
            internal long Change => Sizes[Sizes.Length - 1] - Sizes[0];
        }

        /// <summary>
        /// A whole scan from the last one that is at least so many days older, or else the first there is; null without one from
        /// two days before.  The sizes and the pace are those Disk changes has.
        /// </summary>
        internal static Trend TrendOf(FileTree t, int days, CancellationToken stop)
        {
            var (total, free) = t.Capacity(t.Root);
            long used = total - free;
            var moments = MomentsOf(t.FullIndex, t.Root, t.Target, stop);
            if (moments.Count == 0) return null;
            var from = moments[Math.Max(0, moments.FindLastIndex(moment => moment.Time <= t.ScannedAt.AddDays(-days)))];
            var trend = new Trend { From = from.Time, Days = (int)Math.Round((t.ScannedAt - from.Time).TotalDays) };
            if (trend.Days < 2) return null;
            bool drive = used > 0 && moments.TrueForAll(moment => moment.Used > 0);
            long Size(Moment moment) => drive ? moment.Used : moment.Alloc;
            long now = drive ? used : t.FullIndex.Alloc[t.Root];
            trend.Sizes = moments.Where(moment => moment.Time >= from.Time).Select(Size).Append(now).ToArray();
            double perWeek = (now - Size(moments[0])) / ((t.ScannedAt - moments[0].Time).TotalDays / 7);
            if (ScanSet.IsDriveRoot(t.Target) && total > 0 && perWeek > 0) trend.WeeksLeft = free / perWeek;
            return trend;
        }

        static long[] SizesIn(State s, Dictionary<string, int> place)
        {
            var sizes = new long[place.Count];
            for (int i = 0; i < s.Count; i++)
                if (place.TryGetValue(s.Paths[i], out int at)) sizes[at] = s.Alloc[i];
            return sizes;
        }

        static Body ReadChanges(Info info)
        {
            ReadFile(info, out var header, out var raw);
            if (header == null || header.IsKeyframe) throw new StaleException(info.Name + " changed");
            return Body.Decode(raw, checkOrder: false);
        }

        static long[] After(long[] before, Body body, Dictionary<string, int> place)
        {
            var sizes = (long[])before.Clone();
            foreach (string gone in body.Removed)
                if (place.TryGetValue(gone, out int at)) sizes[at] = 0;
            for (int i = 0; i < body.Changed.Length; i++)
                if (place.TryGetValue(body.Changed[i], out int at)) sizes[at] += body.DA[i];
            return sizes;
        }
    }
}
