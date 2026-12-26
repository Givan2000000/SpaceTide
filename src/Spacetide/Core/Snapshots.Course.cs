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
            /// <summary>The folder that accounts for most of what changed since the scan before, and by how much; null where that is not kept.</summary>
            internal string[] Movers;
            internal long[] Moved;
        }

        /// <param name="scans">Scans of one location, the oldest first.</param>
        internal static Course Follow(IReadOnlyList<Info> scans, string[] folders, CancellationToken stop)
        {
            var course = new Course { Sizes = new long[scans.Count][], Movers = new string[scans.Count], Moved = new long[scans.Count] };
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
                        else
                        {
                            var body = ReadChanges(step);
                            known[step.Name] = After(known[step.Base], body, place);
                            if (i > 0 && steps.Count == 0 && step.Base == scans[i - 1].Name) course.Movers[i] = Mover(body, out course.Moved[i]);
                        }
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

        /// <summary>From the folder that changed most down to the one inside it that still accounts for most of that.</summary>
        static string Mover(Body body, out long moved)
        {
            const double most = 0.6;
            int best = -1;
            string under = null;
            for (int next; ; best = next)
            {
                next = -1;
                for (int i = 0; i < body.Changed.Length; i++)
                {
                    string path = body.Changed[i];
                    long change = body.DA[i];
                    if (change == 0 || path == SetTop || best >= 0 && (change / (double)body.DA[best] < most || !path.StartsWith(under, StringComparison.OrdinalIgnoreCase))) continue;
                    long more = next < 0 ? 1 : Math.Abs(change) - Math.Abs(body.DA[next]);
                    if (more > 0 || more == 0 && path.Length < body.Changed[next].Length) next = i;
                }
                if (next < 0) break;
                under = body.Changed[next] + "\\";
            }
            moved = best < 0 ? 0 : body.DA[best];
            if (best < 0) return null;
            // a folder that is gone is only named: where one went from here, it is the one
            string gone = null;
            if (moved < 0)
                foreach (string path in body.Removed)
                    if (path.StartsWith(under, StringComparison.OrdinalIgnoreCase) && path.IndexOf('\\', under.Length) < 0)
                    {
                        if (gone != null) return body.Changed[best];
                        gone = path;
                    }
            return gone ?? body.Changed[best];
        }
    }
}
