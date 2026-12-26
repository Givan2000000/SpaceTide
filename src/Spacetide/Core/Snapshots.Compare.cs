using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    // Snapshots, which folders changed between two scans.  The file format and how the parts fit together: Snapshots.cs.
    public static partial class Snapshots
    {
        // ================================================================== comparing

        /// <summary>
        /// Folders whose size changed the most since a saved scan.  A folder is only reported when no single child
        /// explains most (80%) of its change, so the list points at the folders that are actually growing.
        /// </summary>
        /// <param name="t">The whole scan, with what is ignored.</param>
        /// <param name="gone">Folders of a set that this scan did not find: they are not reported, and not in <paramref name="found"/>.</param>
        /// <param name="earlier">The saved scan.</param>
        /// <param name="found">How much it had found.</param>
        /// <param name="each">Told every folder that changed by as much, also one whose change a folder inside it accounts for: path, entry of
        /// the tree or -1, size then and now.</param>
        /// <param name="ignored">Paths left out: what they came to is in no folder above them either.</param>
        internal static List<Change> Compare(FileTree t, int scope, string file, IReadOnlyList<string> gone, long minDelta, out Info earlier, out long found,
            Action<string, int, long, long> each = null, IgnoredPaths ignored = null)
        {
            var from = ReadState(file, out earlier);
            var places = PlacesOf(from);
            var changes = Compare(t, scope, from, places, minDelta, each, ignored);
            found = earlier.TotalAlloc;
            foreach (string part in gone)
            {
                changes.RemoveAll(change => ScanSet.Contains(part, change.Path));
                if (places.TryGetValue(part.TrimEnd('\\'), out int row)) found -= from.Alloc[row];
            }
            return changes;
        }

        /// <summary>Where each folder is in a state; case aside, the last of two that are the same.</summary>
        static Dictionary<string, int> PlacesOf(State s)
        {
            var places = new Dictionary<string, int>(s.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < s.Count; i++) places[s.Paths[i]] = i;
            return places;
        }

        struct Folder
        {
            public string Path;
            public int Node, Parent;   // entry of the tree or -1; row of the folder it is in, -1 for none
            public int Before;         // its place in the earlier scan, or -1
            public long Then, Now;
        }

        static List<Change> Compare(FileTree t, int scope, State from, Dictionary<string, int> places, long minDelta, Action<string, int, long, long> each, IgnoredPaths ignored)
        {
            var delta = new FolderChanges(from, places, from.Count, minDelta);
            Folder Of(string path, int node, int parent)
            {
                if (!places.TryGetValue(path, out int before)) before = -1;
                return new Folder { Path = path, Node = node, Parent = parent, Before = before, Then = before >= 0 ? from.Alloc[before] : 0, Now = node >= 0 ? t.Alloc[node] : 0 };
            }
            bool largestFirst = t.Metric == SizeMetric.OnDisk;
            // Folder by folder the tree is ten million entries far apart in memory: one level after another, all cores on each.
            var level = new[] { Of(KeyOf(t, scope), scope, -1) };
            while (level.Length > 0)
            {
                int first = delta.Count;
                var rows = Array.ConvertAll(level, delta.Record);
                level = Spread<Folder>(level.Length, 64, (i, into) =>
                {
                    int v = level[i].Node, start = t.ChildStart[v], end = start + t.ChildCount[v];
                    bool all = t.IsSet && v == t.Root;   // a set's folders are recorded whatever their size
                    for (int k = start; k < end; k++)
                    {
                        int child = t.ChildList[k];
                        bool small = t.Alloc[child] < MinDirBytes && !all;
                        if (small && largestFirst) break;   // (one that was larger is looked up below)
                        if (!t.IsDir(child) || t.Has(child, NodeFlags.Virtual)) continue;
                        var folder = Of(ChildKey(t, v, level[i].Path, child), child, rows[i]);
                        if (folder.Before >= 0 || !small) into.Add(folder);
                    }
                });
            }
            // A recorded folder can be below the current threshold, gone, or replaced by a file.
            var others = Enumerable.Range(0, from.Count).Where(i => !delta.HasSeen(i)).ToArray();
            foreach (var folder in Spread<Folder>(others.Length, 256, (i, into) => into.Add(Of(from.Paths[others[i]], t.FindByPath(from.Paths[others[i]]), FolderChanges.ParentFromPath))))
                delta.Record(folder);
            foreach (string path in ignored?.Tops ?? Array.Empty<string>())
            {
                int node = t.FindByPath(path);
                long now = node >= 0 ? t.Alloc[node] : 0;
                // Only folders are recorded: a file is taken to have been there as it is.
                delta.LeaveOut(path, places.TryGetValue(path.TrimEnd('\\'), out int before) ? from.Alloc[before] : node >= 0 && !t.IsDir(node) ? now : 0, now);
            }
            return delta.Unexplained(each);
        }

        /// <summary>What each of so many items adds, in their order, with all cores where they are many.</summary>
        static T[] Spread<T>(int count, int share, Action<int, List<T>> add)
        {
            var parts = new List<T>[(count + share - 1) / share];
            void Part(int part)
            {
                var into = parts[part] = new List<T>();
                for (int i = part * share; i < Math.Min(count, (part + 1) * share); i++) add(i, into);
            }
            if (parts.Length < 2) for (int part = 0; part < parts.Length; part++) Part(part);
            else Parallel.For(0, parts.Length, Part);
            var all = new T[parts.Sum(part => part.Count)];
            int at = 0;
            foreach (var part in parts)
            {
                part.CopyTo(all, at);
                at += part.Count;
            }
            return all;
        }

        /// <summary>Compares two saved scans.  A folder that shrank below the recording threshold shows as gone.</summary>
        internal static List<Change> CompareSaved(string fromFile, string toFile, long minDelta, out Info earlier, out Info later, Action<string, int, long, long> each = null,
            IgnoredPaths ignored = null)
        {
            var from = ReadState(fromFile, out earlier);
            // The earlier state is already in the history cache if the later scan builds on it.
            // Its case-insensitive lookup can be prepared while the later state is being reconstructed.
            var places = Task.Run(() => PlacesOf(from));
            State now;
            try { now = ReadState(toFile, out later); }
            finally { places.Wait(); }
            return Compare(from, places.Result, now, minDelta, each, ignored);
        }

        static List<Change> Compare(State from, Dictionary<string, int> places, State now, long minDelta, Action<string, int, long, long> each, IgnoredPaths ignored)
        {
            var delta = new FolderChanges(from, places, now.Count, minDelta);
            for (int i = 0; i < now.Count; i++)
            {
                if (!places.TryGetValue(now.Paths[i], out int before)) before = -1;
                delta.Record(new Folder { Path = now.Paths[i], Node = -1, Parent = FolderChanges.ParentFromPath, Before = before, Then = before >= 0 ? from.Alloc[before] : 0, Now = now.Alloc[i] });
            }
            foreach (var place in places)
                if (!delta.HasSeen(place.Value))
                    delta.Record(new Folder { Path = place.Key, Node = -1, Parent = FolderChanges.ParentFromPath, Before = place.Value, Then = from.Alloc[place.Value] });
            foreach (string path in ignored?.Tops ?? Array.Empty<string>())
            {
                var (before, after) = delta.At(path.TrimEnd('\\'));
                delta.LeaveOut(path, before, after);
            }
            return delta.Unexplained(each);
        }

#if TESTS   // the developer copy only: tests compare scans that were made up
        internal static List<Change> Compare(FileTree t, Data then, long minDelta)
        {
            var from = FromData(then);
            return Compare(t, t.Root, from, PlacesOf(from), minDelta, null, null);
        }

        internal static List<Change> Compare(Data then, Data now, long minDelta)
        {
            var from = FromData(then);
            return Compare(from, PlacesOf(from), FromData(now), minDelta, null, null);
        }
#endif

        sealed class FolderChanges
        {
            public const int ParentFromPath = -2;
            readonly Dictionary<string, int> _places, _new = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            readonly long _minimum;
            readonly int[] _seen;   // row of each folder of the earlier scan, plus 1
            Folder[] _rows;

            public int Count { get; private set; }

            public FolderChanges(State from, Dictionary<string, int> places, int capacity, long minimum)
            {
                _places = places;
                _minimum = minimum;
                _seen = new int[from.Count];
                _rows = new Folder[Math.Max(16, capacity + Math.Min(capacity / 16, 8192))];
            }

            public bool HasSeen(int before) => _seen[before] != 0;

            public int Record(Folder folder)
            {
                int row = folder.Before >= 0 ? _seen[folder.Before] - 1 : _new.TryGetValue(folder.Path, out int known) ? known : -1;
                if (row < 0)
                {
                    if (Count == _rows.Length) Array.Resize(ref _rows, Count + Count / 2);
                    row = Count++;
                    if (folder.Before >= 0) _seen[folder.Before] = row + 1;
                    else _new.Add(folder.Path, row);
                }
                else folder.Path = _rows[row].Path;   // (two of one name, case aside: as the first is written)
                _rows[row] = folder;
                return row;
            }

            int Find(string path) => _places.TryGetValue(path, out int before) ? _seen[before] - 1 : _new.TryGetValue(path, out int row) ? row : -1;

            public (long Then, long Now) At(string path) => Find(path) is int i && i >= 0 ? (_rows[i].Then, _rows[i].Now) : default;

            /// <summary>Takes an ignored path out of the comparison: it is no row, and the folders above it are what they are without it.</summary>
            public void LeaveOut(string path, long then, long now)
            {
                path = path.TrimEnd('\\');
                void Less(int row, long before, long after)
                {
                    if (row < 0) return;
                    _rows[row].Then = Math.Max(0, _rows[row].Then - before);
                    _rows[row].Now = Math.Max(0, _rows[row].Now - after);
                }
                Less(Find(path), long.MaxValue, long.MaxValue);
                for (int cut = path.LastIndexOf('\\'); cut > 0; cut = path.LastIndexOf('\\', cut - 1)) Less(Find(path.Substring(0, cut)), then, now);
                Less(Find(SetTop), then, now);
            }

            public List<Change> Unexplained(Action<string, int, long, long> each = null)
            {
                // One pass marks the immediate parent when this child explains 80% of its change.
                // Live children carry the actual parent row, including at the top of a set.
                var explained = new bool[Count];
                double smallestChild = _minimum * 0.8;
                for (int i = 0; i < Count; i++)
                {
                    var row = _rows[i];
                    long child = row.Now - row.Then;
                    if (child == 0 || Math.Abs(child) < smallestChild) continue;
                    int parent = row.Parent;
                    if (parent == ParentFromPath)
                    {
                        int cut = row.Path.LastIndexOf('\\');
                        if (cut <= 0) continue;
                        parent = Find(row.Path.Substring(0, cut));
                    }
                    if (parent < 0) continue;
                    long d = _rows[parent].Now - _rows[parent].Then;
                    if ((d > 0 && child >= d * 0.8) || (d < 0 && child <= d * 0.8)) explained[parent] = true;
                }
                var result = new List<Change>();
                for (int i = 0; i < Count; i++)
                {
                    var row = _rows[i];
                    if (row.Path.Length == 0 || Math.Abs(row.Now - row.Then) < _minimum) continue;
                    each?.Invoke(row.Path, row.Node, row.Then, row.Now);
                    if (!explained[i]) result.Add(new Change { Path = row.Path, Node = row.Node, Now = row.Now, Then = row.Then });
                }
                result.Sort((a, b) => Math.Abs(b.Delta).CompareTo(Math.Abs(a.Delta)));
                return result;
            }
        }
    }
}
