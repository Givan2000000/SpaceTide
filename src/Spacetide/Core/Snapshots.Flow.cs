using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core
{
    // Snapshots, what came and went over time: every folder's change from each time to the next.  It is read once for a location,
    // from what each scan holds of the changes since the one before, and is small enough to stay in memory: the folders that
    // changed most in any stretch of it, and their sizes at every time, are then only added up.
    public static partial class Snapshots
    {
        internal sealed class Flow
        {
            readonly string[] _parts;                    // the location, or each member of a set
            readonly Dictionary<string, int> _place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            readonly List<string> _paths = new List<string>();
            readonly List<int> _part = new List<int>();  // whose folder it is, by folder
            readonly List<long> _first = new List<long>(), _now = new List<long>();   // its size at the first time, and at the last one read
            readonly int[][] _which;                     // the folders that changed, by time, and by how much
            readonly long[][] _by;
            readonly object[] _source;                   // where each member was last read from

            internal Flow(string target, int times)
            {
                _parts = Array.ConvertAll(ScanSet.Parts(target), part => part.TrimEnd('\\'));
                _source = new object[_parts.Length];
                _which = new int[times][];
                _by = new long[times][];
            }

            internal int Times => _which.Length;

            /// <summary>The number of a folder; -1 for one outside the location.</summary>
            internal int Place(string path)
            {
                if (_place.TryGetValue(path, out int at)) return at;
                int part = path == SetTop ? -1 : Array.FindIndex(_parts, own => ScanSet.Contains(own, path));
                if (part < 0) return -1;
                _place.Add(path, at = _paths.Count);
                _paths.Add(path);
                _part.Add(part);
                _first.Add(0);
                _now.Add(0);
                return at;
            }

            internal int Folders => _paths.Count;

            /// <summary>Takes in how a scan had the folders.</summary>
            /// <param name="touched">Those that can differ from the time before, where it was read from the same source; null for any.</param>
            internal void Add(int time, object source, string[] scanned, List<int> touched, Func<int, long> size)
            {
                var which = new List<int>(_which[time] ?? Array.Empty<int>());
                var by = new List<long>(_by[time] ?? Array.Empty<long>());
                var covered = Array.ConvertAll(_parts, part => Array.Exists(scanned, place => ScanSet.Contains(place, part)));
                var whole = _source.Select((last, part) => covered[part] && (touched == null || last != source)).ToArray();
                void Look(int folder)
                {
                    long now = size(folder), change = now - _now[folder];
                    if (change == 0) return;
                    _now[folder] = now;
                    if (_source[_part[folder]] == null)
                    {
                        _first[folder] = now;
                        return;
                    }
                    which.Add(folder);
                    by.Add(change);
                }
                if (touched != null)
                    foreach (int folder in touched)
                        if (covered[_part[folder]] && !whole[_part[folder]]) Look(folder);
                if (whole.Contains(true))
                    for (int folder = 0; folder < _paths.Count; folder++)
                        if (whole[_part[folder]]) Look(folder);
                for (int part = 0; part < _parts.Length; part++) if (covered[part]) _source[part] = source;
                (_which[time], _by[time]) = (which.ToArray(), by.ToArray());
            }

            /// <summary>How large a folder was at every time.</summary>
            internal long[] SizesOf(string path)
            {
                var sizes = new long[Times];
                if (!_place.TryGetValue(path.TrimEnd('\\'), out int folder)) return sizes;
                long size = _first[folder];
                for (int time = 0; time < sizes.Length; time++)
                {
                    int at = _which[time] == null ? -1 : Array.IndexOf(_which[time], folder);
                    if (at >= 0) size += _by[time][at];
                    sizes[time] = size;
                }
                return sizes;
            }

            /// <summary>
            /// The folders in which most came and went between two times, the busiest first, none inside another: down to the
            /// one where it really happened, and for a folder with a large part of everything, or while there is room for more, those in it.
            /// </summary>
            internal List<string> Busiest(int from, int to, int most)
            {
                var moved = new long[_paths.Count];
                for (int time = from + 1; time <= Math.Min(to, Times - 1); time++)
                    for (int k = 0; k < (_which[time]?.Length ?? 0); k++) moved[_which[time][k]] += Math.Abs(_by[time][k]);
                var inside = new Dictionary<int, List<int>>();
                for (int folder = 0; folder < moved.Length; folder++)
                {
                    if (moved[folder] == 0) continue;
                    int cut = _paths[folder].LastIndexOf('\\');
                    if (cut <= 0 || !_place.TryGetValue(_paths[folder].Substring(0, cut), out int above)) continue;
                    if (!inside.TryGetValue(above, out var list)) inside[above] = list = new List<int>();
                    list.Add(folder);
                }
                var chosen = new List<int>();
                foreach (string part in _parts)
                    if (_place.TryGetValue(part, out int top))
                        if (_parts.Length > 1) chosen.Add(top);
                        else if (inside.TryGetValue(top, out var first)) chosen.AddRange(first);
                long total = chosen.Sum(folder => moved[folder]), least = Math.Max(MinFolderBytes, total / 500);
                chosen.RemoveAll(folder => moved[folder] < least);
                var done = new HashSet<int>();
                while (true)
                {
                    int at = -1;
                    for (int j = 0; j < chosen.Count; j++)
                        if (!done.Contains(chosen[j]) && (at < 0 || moved[chosen[j]] > moved[chosen[at]])) at = j;
                    // (what is left is smaller than those already found)
                    if (at < 0 || done.Count(folder => moved[folder] >= moved[chosen[at]]) >= most) break;
                    int large = chosen[at];
                    long own = moved[large], all = 0, best = -1;
                    var within = inside.TryGetValue(large, out var found) ? found : new List<int>();
                    int main = -1;
                    foreach (int folder in within)
                    {
                        all += moved[folder];
                        if (moved[folder] > best) (main, best) = (folder, moved[folder]);
                    }
                    var parts = within.FindAll(folder => moved[folder] >= Math.Max(least, own / 10));
                    if (main >= 0 && best >= own * 0.8 && all - best <= own * 0.2) chosen[at] = main;
                    else if (parts.Count > 1 && parts.Sum(folder => moved[folder]) >= own * 0.8 && (own > total * 0.4 || chosen.Count - 1 + parts.Count <= most))
                    {
                        chosen.RemoveAt(at);
                        chosen.AddRange(parts);
                    }
                    else done.Add(large);
                }
                return chosen.OrderByDescending(folder => moved[folder]).Take(most).Select(folder => _paths[folder]).ToList();
            }

            /// <summary>The folder that accounts for most of what changed since the time before, and by how much; null where nothing did:
            /// from the one that changed most down to the one inside it that still accounts for most of that.</summary>
            internal string MoverAt(int time, out long moved)
            {
                const double most = 0.6;
                var (which, by) = (_which[time], _by[time]);
                int best = -1;
                string under = null;
                for (int next; ; best = next)
                {
                    next = -1;
                    for (int i = 0; i < (which?.Length ?? 0); i++)
                    {
                        string path = _paths[which[i]];
                        if (best >= 0 && (by[i] / (double)by[best] < most || !path.StartsWith(under, StringComparison.OrdinalIgnoreCase))) continue;
                        long more = next < 0 ? 1 : Math.Abs(by[i]) - Math.Abs(by[next]);
                        if (more > 0 || more == 0 && path.Length < _paths[which[next]].Length) next = i;
                    }
                    if (next < 0) break;
                    under = _paths[which[next]] + "\\";
                }
                moved = best < 0 ? 0 : by[best];
                return best < 0 ? null : _paths[which[best]];
            }
        }

        /// <summary>One location's own scans, gone through in their order: the folders as they were at the last one asked for.</summary>
        sealed class Walk
        {
            readonly Flow _flow;
            readonly DirIndex _idx;
            string _at;                    // the scan the sizes are those of
            long[] _sizes = new long[1024];
            List<int> _touched = new List<int>();
            bool _any = true;              // everything can be different

            internal Walk(Flow flow, DirIndex idx) => (_flow, _idx) = (flow, idx);

            internal long Size(int folder) => folder < _sizes.Length ? _sizes[folder] : 0;

            /// <summary>Goes to a scan.  Returns the folders that can have changed since the one before, null for any.</summary>
            internal List<int> To(Info scan)
            {
                var steps = new Stack<Info>();
                // The list can outlive its index. A delta still needs its base headers.
                if (_idx.Get(scan.Name) == null) Refresh(_idx);
                lock (_idx.Sync)
                    for (var at = scan; at.Name != _at;)
                    {
                        steps.Push(at);
                        if (at.IsKeyframe) break;
                        if (steps.Count > 100000 || !_idx.ByName.TryGetValue(at.Base, out at)) throw new StaleException("A scan before " + scan.Name + " is missing.");
                    }
                while (steps.Count > 0)
                {
                    var step = steps.Pop();
                    if (step.IsKeyframe)
                    {
                        var state = ReadKeyframe(step);
                        Array.Clear(_sizes, 0, _sizes.Length);
                        for (int i = 0; i < state.Count; i++) Set(state.Paths[i], state.Alloc[i], add: false);
                        _any = true;
                    }
                    else
                    {
                        var body = ReadChanges(step);
                        foreach (string gone in body.Removed) Set(gone, 0, add: false);
                        for (int i = 0; i < body.Changed.Length; i++) Set(body.Changed[i], body.DA[i], add: true);
                    }
                    _at = step.Name;
                }
                var touched = _any ? null : _touched;
                (_touched, _any) = (new List<int>(), false);
                return touched;
            }

            void Set(string path, long size, bool add)
            {
                int folder = _flow.Place(path);
                if (folder < 0) return;
                if (folder >= _sizes.Length) Array.Resize(ref _sizes, Math.Max(folder + 1, _sizes.Length * 2));
                _sizes[folder] = add ? _sizes[folder] + size : size;
                if (!_any) _touched.Add(folder);
            }
        }

        /// <summary>What came and went in a location, at each of its <see cref="MomentsOf">times</see> and up to the scan on screen.</summary>
        /// <param name="current">The scan on screen, if it is recorded: else it is read off <paramref name="t"/>.</param>
        internal static Flow FlowOf(FileTree t, int scope, string target, IReadOnlyList<Moment> moments, Info current, CancellationToken stop)
        {
            var flow = new Flow(target, moments.Count + 1);
            var walks = new Dictionary<string, Walk>(StringComparer.OrdinalIgnoreCase);
            bool Read(int time, Info scan)
            {
                stop.ThrowIfCancellationRequested();
                string dir = Path.GetDirectoryName(Path.GetFullPath(scan.File));
                if (!walks.TryGetValue(dir, out var walk)) walks[dir] = walk = new Walk(flow, IndexOf(dir));
                try
                {
                    var touched = walk.To(scan);
                    flow.Add(time, walk, ScanSet.Parts(scan.RootPath), touched, walk.Size);
                    return true;
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { return false; }   // the chart goes on without it
            }
            for (int time = 0; time < moments.Count; time++)
                foreach (var scan in moments[time].Known) Read(time, scan);
            if (current != null && Read(moments.Count, current)) return flow;
            stop.ThrowIfCancellationRequested();
            var now = FromTree(t.FullIndex, scope);
            var sizes = new Dictionary<int, long>(now.Count);
            for (int i = 0; i < now.Count; i++)
                if (flow.Place(now.Paths[i]) is int folder && folder >= 0) sizes[folder] = now.Alloc[i];
            // (a drive that was not there for this scan was not emptied)
            var there = Array.FindAll(ScanSet.Parts(target), part => !t.MissingParts.Any(missing => SameRoot(missing, part)));
            flow.Add(moments.Count, now, there, null, folder => sizes.TryGetValue(folder, out long size) ? size : 0);
            return flow;
        }
    }
}
