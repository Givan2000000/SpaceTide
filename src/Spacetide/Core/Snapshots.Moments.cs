using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core
{
    // Snapshots, any two times compared.  A folder is known at every scan that had it: its own, and those of the drive or a
    // folder around it.  A set is known whenever one of its members was scanned.  What the files did between two of these
    // times is put together from the steps that lead from one to the other (Snapshots.Files.cs).
    public static partial class Snapshots
    {
        /// <summary>A time a location can be looked back at.</summary>
        internal sealed class Moment
        {
            internal DateTime Time;
            internal long Alloc, Used;
            /// <summary>The recorded scan of just this location; null: known from others.</summary>
            internal Info Scan;
            /// <summary>The recorded scans it is known from: its own, one of a place around it, or the last one of each member of a set.</summary>
            internal Info[] Known = Array.Empty<Info>();
        }

        internal sealed class Comparison
        {
            /// <summary>Files and folders, the largest change first.  A folder is left out where one thing in it accounts for most of its change.</summary>
            internal List<Change> Changes = new List<Change>();
            /// <summary>What the whole location had on disk.</summary>
            internal long Then, Now;
            /// <summary>Files are known only from this scan on (before it only folders were recorded); null: for all of the time.</summary>
            internal DateTime? FilesSince;
            internal int Omitted;
        }

        /// <summary>The folder and all it is in, up to the drive.</summary>
        static List<string> AndAbove(string path)
        {
            var paths = new List<string>();
            for (string at = path; at != null; at = FileTree.Above(at.TrimEnd('\\'))) paths.Add(at);
            return paths;
        }

        // ================================================================== the times

        /// <summary>Every earlier time the location is known at, oldest first.</summary>
        internal static List<Moment> MomentsOf(FileTree t, int scope, string target, CancellationToken stop)
        {
            var now = t.ScannedAt;
            var moments = List(target).Where(scan => scan.Taken < now)
                .Select(scan => new Moment { Time = scan.Taken, Alloc = scan.TotalAlloc, Used = scan.UsedBytes, Scan = scan, Known = new[] { scan } }).ToList();
            var known = new HashSet<DateTime>(moments.Select(moment => moment.Time)) { now };
            var parts = ScanSet.Parts(target);
            if (parts.Length > 1) moments.AddRange(OfMembers(target, parts, known, now));
            else moments.AddRange(OfPlacesAbove(t, scope, target, known, now, stop));
            moments.Sort((a, b) => a.Time.CompareTo(b.Time));
            return moments;
        }

        /// <summary>
        /// The time of the newest recorded scan that the one on screen does not know yet: of the location, of one of its members or
        /// of a place around it, as the schedule makes them while something else is on screen.  Null: there is none.
        /// </summary>
        internal static DateTime? NewerThan(FileTree t, string target)
        {
            var full = t.FullIndex;
            DateTime? newest = null;
            foreach (string part in ScanSet.Parts(target))
            {
                if (t.MissingParts.Any(missing => SameRoot(missing, part))) continue;
                var known = full.HistoryTime(part);
                // (checked again and found as it was: its parts were as well)
                if (full.PartTimes == null && t.ScannedAt > known) known = t.ScannedAt;
                foreach (string place in AndAbove(part))
                    if (List(place).FirstOrDefault() is Info last && last.Taken > known && !(last.Taken <= newest)) newest = last.Taken;
            }
            return newest;
        }

        /// <summary>A set, when only some of its members were scanned: the others are as they were last seen.</summary>
        static IEnumerable<Moment> OfMembers(string target, string[] parts, HashSet<DateTime> known, DateTime now)
        {
            var scans = Array.ConvertAll(parts, part => Enumerable.Reverse(List(part)).ToList());
            // Several members at the very same time were scanned as a set.  If no other set has that scan it was one of this
            // set, and was deleted from its history: it does not come back through its members.
            var together = new HashSet<DateTime>(scans.SelectMany(list => list).GroupBy(scan => scan.Taken).Where(times => times.Count() > 1).Select(times => times.Key));
            if (together.Count > 0)
                foreach (var other in Drives().Where(location => ScanSet.IsSet(location.RootPath) && !SameRoot(location.RootPath, target)))
                    together.ExceptWith(List(other.RootPath).Select(scan => scan.Taken));
            bool drives = Array.TrueForAll(parts, ScanSet.IsDriveRoot);
            // The history of one member can have lost a scan that this set still has (each is thinned out by itself).  A later time would
            // then have that member as it was before the set's scan, so that it goes back in time there: such a time is left out.
            var own = List(target).Select(scan => scan.Taken).OrderBy(time => time).ToArray();
            var stepTimes = new HashSet<DateTime>[parts.Length];
            bool Lost(int part, DateTime seen, DateTime time)
            {
                int k = Array.BinarySearch(own, seen);
                for (k = k < 0 ? ~k : k + 1; k < own.Length && own[k] <= time; k++)
                    if ((stepTimes[part] ??= new HashSet<DateTime>(StepsOf(parts[part]).SelectMany(step => new[] { step.From, step.To }))).Contains(own[k])) return true;
                return false;
            }
            var at = new int[parts.Length];
            foreach (var time in scans.SelectMany(list => list).Select(scan => scan.Taken).Where(time => time < now).Distinct().OrderBy(time => time).ToList())
            {
                var last = new Info[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    while (at[i] < scans[i].Count && scans[i][at[i]].Taken <= time) at[i]++;
                    if (at[i] > 0) last[i] = scans[i][at[i] - 1];
                }
                if (last.Contains(null) || together.Contains(time) || Enumerable.Range(0, parts.Length).Any(i => Lost(i, last[i].Taken, time)) || !known.Add(time)) continue;
                yield return new Moment
                {
                    Time = time, Alloc = last.Sum(scan => scan.TotalAlloc), Known = last,
                    Used = drives && Array.TrueForAll(last, scan => scan.UsedBytes > 0) ? last.Sum(scan => scan.UsedBytes) : 0,
                };
            }
        }

        static IEnumerable<Moment> OfPlacesAbove(FileTree t, int scope, string target, HashSet<DateTime> known, DateTime now, CancellationToken stop)
        {
            var found = new List<Moment>();
            var unknown = new List<Info>();
            string key = target.TrimEnd('\\');
            foreach (string place in AndAbove(target).Skip(1))
            {
                var scans = Enumerable.Reverse(List(place)).Where(scan => scan.Taken < now && !known.Contains(scan.Taken)).ToList();
                if (scans.Count == 0) continue;
                var course = Follow(scans, new[] { key }, stop);
                for (int i = 0; i < scans.Count; i++)
                {
                    long size = course.Sizes[i]?[0] ?? 0;
                    if (size == 0) unknown.Add(scans[i]);
                    else if (known.Add(scans[i].Taken)) found.Add(new Moment { Time = scans[i].Taken, Alloc = size, Known = new[] { scans[i] } });
                }
            }
            if (unknown.Count == 0) return found;
            // Too small to be recorded with those scans, or not there yet: the steps tell.
            var sizes = SizesAlong(target, t, scope, stop);
            foreach (var scan in unknown)
                if (sizes.TryGetValue(scan.Taken, out long size) && size >= 0 && known.Add(scan.Taken)) found.Add(new Moment { Time = scan.Taken, Alloc = size, Known = new[] { scan } });
            return found;
        }

        /// <summary>How large a folder was at every time that steps lead to from now; -1 where it was not there.</summary>
        static Dictionary<DateTime, long> SizesAlong(string folder, FileTree t, int scope, CancellationToken stop)
        {
            var full = t.FullIndex;
            var sizes = new Dictionary<DateTime, long> { [full.HistoryTime(folder)] = new Side(full, asScanned: true).Alloc(scope) };
            var ways = Ways(AndAbove(folder).SelectMany(StepsOf));
            var next = new Queue<DateTime>(sizes.Keys);
            while (next.Count > 0)
            {
                stop.ThrowIfCancellationRequested();
                var time = next.Dequeue();
                if (!ways.TryGetValue(time, out var from)) continue;
                foreach (var (step, forward) in from)
                {
                    var other = forward ? step.To : step.From;
                    if (sizes.ContainsKey(other)) continue;
                    long size = sizes[time];
                    try
                    {
                        foreach (var item in Read(step).Items)
                            if (SameRoot(item.Path, folder))
                            {
                                size = (item.Was & (forward ? Was.After : Was.Before)) == 0 ? -1 : forward ? item.Now : item.Then;
                                break;
                            }
                    }
                    catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { continue; }
                    sizes[other] = size;
                    next.Enqueue(other);
                }
            }
            return sizes;
        }

        // ================================================================== from one time to another

        /// <summary>Where each time leads: a step can be gone in both directions.</summary>
        static Dictionary<DateTime, List<(Step Step, bool Forward)>> Ways(IEnumerable<Step> steps)
        {
            var ways = new Dictionary<DateTime, List<(Step, bool)>>();
            void Add(DateTime time, Step step, bool forward)
            {
                if (!ways.TryGetValue(time, out var list)) ways[time] = list = new List<(Step, bool)>();
                list.Add((step, forward));
            }
            foreach (var step in steps)
            {
                Add(step.From, step, true);
                Add(step.To, step, false);
            }
            return ways;
        }

        /// <summary>
        /// The steps that lead to <paramref name="to"/>, in their order: from <paramref name="from"/>, or where none lead there,
        /// from the first time after it that they do reach (<paramref name="since"/>).
        /// </summary>
        static List<(Step Step, bool Forward)> Route(IEnumerable<Step> steps, DateTime from, DateTime to, out DateTime since)
        {
            var ways = Ways(steps);
            // from the end, so that the shortest way back to every time is found at once
            var on = new Dictionary<DateTime, (Step Step, bool Forward)> { [to] = default };
            var next = new Queue<DateTime>(new[] { to });
            while (next.Count > 0 && !on.ContainsKey(from))
                if (ways.TryGetValue(next.Dequeue(), out var list))
                    foreach (var (step, forward) in list)
                    {
                        var other = forward ? step.To : step.From;
                        if (on.ContainsKey(other)) continue;
                        on.Add(other, (step, !forward));
                        next.Enqueue(other);
                    }
            since = on.ContainsKey(from) ? from : on.Keys.Where(time => time > from && time <= to).Min();
            var route = new List<(Step, bool)>();
            for (var at = since; at != to;)
            {
                var way = on[at];
                route.Add(way);
                at = way.Forward ? way.Step.To : way.Step.From;
            }
            return route;
        }

        /// <summary>
        /// What changed in a location between two of its <see cref="MomentsOf">times</see>, file by file as far as that is
        /// recorded.  Members of a set that <paramref name="t"/> did not find are left out: nothing says they were emptied.
        /// </summary>
        /// <param name="t">The scan on screen, with what is ignored.</param>
        /// <param name="to">null: up to the scan on screen, with what was deleted in SpaceTide since.</param>
        internal static Comparison Between(FileTree t, int scope, string target, DateTime from, DateTime? to, IgnoredPaths ignored, CancellationToken stop)
        {
            var result = new Comparison();
            var rows = new List<Change>();
            bool set = t.IsSet && scope == t.Root;
            var own = set ? List(target) : new List<Info>();
            foreach (string part in set ? ScanSet.Parts(target) : new[] { target })
            {
                stop.ThrowIfCancellationRequested();
                int node = set ? t.FindByPath(part) : scope;
                if (node < 0 || t.MissingParts.Any(missing => SameRoot(missing, part))) continue;
                AddPart(result, rows, t, node, part, set ? target : null, own, from, to, stop);
            }
            if (ignored != null && ignored.Active) LeaveOut(result, rows, to == null ? t : null, ignored);
            result.Changes = Telling(rows, stop);
            return result;
        }

        static void AddPart(Comparison result, List<Change> rows, FileTree t, int node, string part, string set, List<Info> own, DateTime from, DateTime? to, CancellationToken stop)
        {
            var places = AndAbove(part);
            var steps = places.SelectMany(StepsOf).ToList();
            var scans = places.ConvertAll(List);
            bool Steps(DateTime time) => steps.Any(step => step.From == time || step.To == time);
            // A set can be looked at when only some of its members were scanned: the others are as they were last seen.  Its
            // own scans can be there longer than those of its members.
            DateTime? Last(DateTime time)
            {
                bool scanned = own.Any(scan => scan.Taken == time);
                if (scanned && Steps(time)) return time;
                var last = scans.SelectMany(list => list).Select(scan => scan.Taken).Where(taken => taken <= time).Select(taken => (DateTime?)taken).DefaultIfEmpty(null).Max();
                return scanned && !(last is DateTime seen && Steps(seen)) ? time : last;
            }
            if (!(Last(from) is DateTime start)) return;
            var end = to == null ? t.HistoryTime(part) : Last(to.Value) ?? start;
            if (start > end) start = end;   // (scanned by itself since the scan on screen, which still has it as it was before)
            if (set != null)
            {
                places.Add(set);
                scans.Add(own);
            }
            if (to == null && t.Edits.Length > 0)
            {
                var now = new Step { Root = part, From = end, To = end = new[] { t.ScannedAt, end }.Max().AddTicks(1) };
                now.Items = Differences(t, node, t, node, out now.Omitted);
                for (int i = 0; i < now.Items.Length; i++) now.Items[i].When = now.To;
                steps.Add(now);
            }
            var route = Route(steps, start, end, out var since);
            var sum = AddUp(route, part, stop);
            result.Omitted += sum.Omitted;
            if (since == start)
            {
                bool whole = false;
                foreach (var item in sum.TakeItems(stop))
                {
                    if (SameRoot(item.Path, part))
                    {
                        (result.Then, result.Now, whole) = (result.Then + item.Then, result.Now + item.Now, true);
                        continue;
                    }
                    rows.Add(new Change
                    {
                        Path = item.Path, Then = item.Then, Now = item.Now, ThenSize = item.ThenSize, NowSize = item.NowSize, When = item.When, Exact = true,
                        Folder = (item.Was & Was.Folder) != 0, Before = (item.Was & Was.Before) != 0, After = (item.Was & Was.After) != 0,
                    });
                }
                if (whole) return;
                // one time, or nothing happened (and a folder too small to be recorded with a scan is as the steps say)
                long size = to == null ? t.Alloc[node] : StateAt(scans, places, part, end)?.Alloc[0] ??
                    (SizesAlong(part, t, node, stop).TryGetValue(end, out long along) ? Math.Max(0, along) : 0);
                (result.Then, result.Now) = (result.Then + size, result.Now + size);
                return;
            }
            // Before files were recorded: the folders of both scans, and the files as far back as they go.
            result.FilesSince = result.FilesSince is DateTime other && other > since ? other : since;
            foreach (var item in sum.TakeItems(stop))
                if ((item.Was & Was.Folder) == 0)
                    rows.Add(new Change
                    {
                        Path = item.Path, Then = item.Then, Now = item.Now, ThenSize = item.ThenSize, NowSize = item.NowSize, When = item.When, Exact = true,
                        Before = (item.Was & Was.Before) != 0, After = (item.Was & Was.After) != 0,
                    });
            var then = StateAt(scans, places, part, start);
            if (then == null) return;
            void Add(string path, int at, long before, long after)
            {
                if (SameRoot(path, part)) return;
                rows.Add(new Change { Path = path, Node = at, Then = before, Now = after, Folder = true });
            }
            result.Then += SizeIn(then, part);
            if (to == null)
            {
                Compare(t, node, then, PlacesOf(then), 1, Add, null);
                result.Now += t.Alloc[node];
            }
            else if (StateAt(scans, places, part, end) is State later)
            {
                Compare(then, PlacesOf(then), later, 1, Add, null);
                result.Now += SizeIn(later, part);
            }
        }

        static long SizeIn(State state, string path)
        {
            for (int i = 0; i < state.Count; i++)
                if (SameRoot(state.Paths[i], path)) return state.Alloc[i];
            return 0;
        }

        /// <summary>The folders of a location at one time, from its own scan or that of a place around it.</summary>
        static State StateAt(List<List<Info>> scans, List<string> places, string part, DateTime time)
        {
            for (int i = 0; i < places.Count; i++)
                foreach (var scan in scans[i])
                {
                    if (scan.Taken != time) continue;
                    var state = ReadState(scan.File, out _);
                    if (i == 0) return state;
                    var rows = Enumerable.Range(0, state.Count).Where(k => ScanSet.Contains(part, state.Paths[k])).ToArray();
                    if (rows.Length == 0) continue;
                    return State.Build(rows.Select(k => state.Paths[k]).ToList(), rows.Select(k => state.Alloc[k]).ToList(),
                        rows.Select(k => state.Size[k]).ToList(), rows.Select(k => state.Files[k]).ToList());
                }
            return null;
        }

        /// <summary>Takes ignored paths out: they are no rows, and the folders above them are what they are without them.</summary>
        static void LeaveOut(Comparison result, List<Change> rows, FileTree now, IgnoredPaths ignored)
        {
            var places = new Dictionary<string, Change>(rows.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows) if (row.Folder) places[row.Path] = row;
            foreach (string top in ignored.Tops)
            {
                string path = top.TrimEnd('\\');
                var own = rows.Find(row => string.Equals(row.Path, path, StringComparison.OrdinalIgnoreCase));
                int node = own == null && now != null ? now.FindByPath(path) : -1;
                // (one that did not change is taken off both, as far as its size is known)
                long before = own?.Then ?? (node >= 0 ? now.Alloc[node] : 0), after = own?.Now ?? before;
                if (before == 0 && after == 0) continue;
                (result.Then, result.Now) = (Math.Max(0, result.Then - before), Math.Max(0, result.Now - after));
                for (int cut = path.LastIndexOf('\\'); cut > 0; cut = path.LastIndexOf('\\', cut - 1))
                    if (places.TryGetValue(path.Substring(0, cut), out var folder))
                        (folder.Then, folder.Now) = (Math.Max(0, folder.Then - before), Math.Max(0, folder.Now - after));
            }
            rows.RemoveAll(row => ignored.Hides(row.Path) || row.Folder && row.Delta == 0 && !row.IsNew && !row.IsGone);
        }

        /// <summary>The rows worth reading, the largest change first: a folder whose change one thing in it accounts for says nothing more.</summary>
        static List<Change> Telling(List<Change> rows, CancellationToken stop)
        {
            var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rows.Count; i++) if (rows[i].Folder) folders[rows[i].Path] = i;
            var explained = new bool[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
                var row = rows[i];
                int cut = row.Path.LastIndexOf('\\');
                if (cut <= 0 || !folders.TryGetValue(row.Path.Substring(0, cut), out int above)) continue;
                long whole = rows[above].Delta, part = row.Delta;
                if (whole > 0 && part >= whole * 0.8 || whole < 0 && part <= whole * 0.8) explained[above] = true;
            }
            stop.ThrowIfCancellationRequested();
            var order = Enumerable.Range(0, rows.Count).Where(i => !explained[i]).ToArray();
            ParallelSort.Sort(order, (x, y) =>
            {
                Change a = rows[x], b = rows[y];
                int by = Math.Abs(b.Delta).CompareTo(Math.Abs(a.Delta));
                if (by == 0) by = Math.Abs(b.NowSize - b.ThenSize).CompareTo(Math.Abs(a.NowSize - a.ThenSize));
                if (by == 0) by = string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
                return by != 0 ? by : x.CompareTo(y);
            });
            var result = new List<Change>(order.Length);
            foreach (int i in order) result.Add(rows[i]);
            return result;
        }
    }
}
