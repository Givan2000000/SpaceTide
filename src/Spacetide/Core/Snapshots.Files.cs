using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Spacetide.Core
{
    // Snapshots, the files.  A recorded scan holds folders only.  Beside it goes what changed since the scan before, down to
    // the last file: found by going through both scans side by side while they are at hand.  Such a step belongs to one drive
    // or folder (a set has those of its members) and leads from one time to another; it can be gone back as well.  Any two
    // times that steps join can be compared file by file, whichever scan each time comes from: Snapshots.Moments.cs.
    public static unsafe partial class Snapshots
    {
        [Flags]
        internal enum Was : byte { Folder = 1, Before = 2, After = 4, Edited = 8 }

        /// <summary>A file or folder that is not as it was: sizes on disk and in bytes, zero where it is not there.</summary>
        internal struct Item
        {
            public string Path;
            public Was Was;
            public long Then, Now, ThenSize, NowSize;
            /// <summary>The scan that found it so.</summary>
            public DateTime When;
        }

        internal sealed class Step
        {
            internal string Root, File;
            internal DateTime From, To;
            /// <summary>By path.  The location itself is always one of them.</summary>
            internal Item[] Items;
            /// <summary>How many of the smallest changes were left out of a very long list.</summary>
            internal int Omitted;
        }

        static readonly byte[] StepMagic = { (byte)'S', (byte)'C', (byte)'S', (byte)'T', (byte)'E', (byte)'P', (byte)'1', 0 };
        const string StepEnding = ".changes", StepTime = "yyyyMMdd-HHmmssfffffff";

        /// <summary>A time in a file's name: in UTC, as a PC can go to another time zone and has other times for its scans then.</summary>
        static string Stamp(DateTime time) => time.ToUniversalTime().ToString(StepTime, CultureInfo.InvariantCulture);
        /// <summary>More than this says no more to anyone, and would make a history of many scans large.</summary>
        internal static int MostItems = 200_000;

        // ================================================================== two scans side by side

        /// <summary>One of the two scans, with what SpaceTide itself took off it put back.</summary>
        sealed class Side
        {
            internal readonly FileTree Tree;
            readonly Dictionary<int, (long Size, long Alloc)> _more;
            readonly Dictionary<int, List<int>> _removed;

            internal Side(FileTree tree, bool asScanned)
            {
                Tree = tree;
                if (!asScanned) return;
                var edits = tree.Edits;
                if (edits.Length == 0) return;
                _more = new Dictionary<int, (long, long)>();
                _removed = new Dictionary<int, List<int>>();
                foreach (var edit in edits)
                {
                    bool removed = edit.Id >= 0;
                    int id = removed ? edit.Id : ~edit.Id, at = removed ? tree.Parent[id] : id, sign = removed ? 1 : -1;
                    if (removed)
                    {
                        if (!_removed.TryGetValue(at, out var list)) _removed[at] = list = new List<int>();
                        list.Add(id);
                    }
                    for (; at >= 0; at = tree.Parent[at])
                    {
                        _more.TryGetValue(at, out var sum);
                        _more[at] = (sum.Size + sign * edit.Size, sum.Alloc + sign * edit.Alloc);
                        if (at == tree.Root) break;
                    }
                }
            }

            internal long Alloc(int id) => id < 0 ? 0 : _more != null && _more.TryGetValue(id, out var sum) ? Tree.Alloc[id] + sum.Alloc : Tree.Alloc[id];
            internal long Size(int id) => id < 0 ? 0 : _more != null && _more.TryGetValue(id, out var sum) ? Tree.Size[id] + sum.Size : Tree.Size[id];

            internal int Children(int id, ref int[] into)
            {
                if (id < 0) return 0;
                int count = Tree.ChildCount[id];
                List<int> removed = null;
                _removed?.TryGetValue(id, out removed);
                int all = count + (removed?.Count ?? 0);
                if (into.Length < all) into = new int[Math.Max(all, into.Length * 2)];
                int* from = Tree.ChildList.Ptr + Tree.ChildStart[id];
                for (int i = 0; i < count; i++) into[i] = from[i];
                removed?.CopyTo(into, count);
                return all;
            }
        }

        struct Pair
        {
            internal int Older, Newer;            // -1: not there
            internal int OlderParent, NewerParent;
            internal bool Folder, Changed;
        }

        struct Row
        {
            internal int Older, Newer;
            internal Was Was;
            internal long Then, Now, ThenSize, NowSize;
            internal long Weight => Math.Max(Math.Abs(Now - Then), Math.Abs(NowSize - ThenSize));
        }

        /// <summary>What two scans say about one drive or folder.</summary>
        sealed class Differ
        {
            readonly Side _old, _new;
            readonly FileTree _older, _newer;
            readonly bool _otherMethod;
            [ThreadStatic] static int[] _left, _right;
            [ThreadStatic] static ulong[] _leftKeys, _rightKeys;
            const int Kept = 1024;   // the lists of larger folders are let go again: every thread would hold on to its largest

            static void LetGo()
            {
                if (_left?.Length > Kept) _left = null;
                if (_right?.Length > Kept) _right = null;
                if (_leftKeys?.Length > Kept) _leftKeys = null;
                if (_rightKeys?.Length > Kept) _rightKeys = null;
            }

            internal Differ(Side older, Side newer)
            {
                (_old, _new, _older, _newer) = (older, newer, older.Tree, newer.Tree);
                _otherMethod = older.Tree.ScanMethod != newer.Tree.ScanMethod;
            }

            internal Item[] Find(int older, int newer, out int omitted)
            {
                var changed = new List<Pair>();
                var level = new[] { new Pair { Older = older, Newer = newer, OlderParent = -1, NewerParent = -1, Folder = true } };
                while (level.Length > 0)
                {
                    foreach (var pair in level)
                        if (pair.Changed) changed.Add(pair);
                    level = Spread<Pair>(level.Length, 64, (i, into) => { if (level[i].Folder) { Inside(level[i], into); LetGo(); } });
                }
                return Named(Rows(changed, newer), newer, out omitted);
            }

            void Inside(Pair folder, List<Pair> into)
            {
                int[] left = _left ??= new int[256], right = _right ??= new int[256];
                int m = _old.Children(folder.Older, ref left), n = _new.Children(folder.Newer, ref right);
                (_left, _right) = (left, right);
                void Both(int a, int b)
                {
                    if (Skip(_older, a) || Skip(_newer, b)) return;
                    bool folderA = _older.IsDir(a), folderB = _newer.IsDir(b);
                    var pair = new Pair { Older = a, Newer = b, OlderParent = folder.Older, NewerParent = folder.Newer };
                    if (folderA && folderB)
                    {
                        // one of the scans was not let in: that tells nothing of what is in there
                        if (_older.Has(a, NodeFlags.Denied) != _newer.Has(b, NodeFlags.Denied)) return;
                        pair.Folder = true;
                        into.Add(pair);
                        return;
                    }
                    if (folderA == folderB)
                    {
                        // a file of several names counts at one of them, and which one is up to the scan
                        if (_older.Has(a, NodeFlags.LinkDuplicate) != _newer.Has(b, NodeFlags.LinkDuplicate)) return;
                        bool sameTime = _older.Modified[a] == _newer.Modified[b], sameSize = _old.Size(a) == _new.Size(b);
                        if (sameTime && sameSize && (_otherMethod || _old.Alloc(a) == _new.Alloc(b))) return;
                    }
                    pair.Changed = true;
                    into.Add(pair);
                }
                void One(int a, int b)
                {
                    var tree = b < 0 ? _older : _newer;
                    int id = b < 0 ? a : b;
                    if (Skip(tree, id) || tree.Has(id, NodeFlags.Metadata)) return;   // (only a Fast scan sees those)
                    into.Add(new Pair { Older = a, Newer = b, OlderParent = folder.Older, NewerParent = folder.Newer, Folder = tree.IsDir(id), Changed = true });
                }

                // Both lists are by size, so nearly always they run alike.
                int first = 0;
                while (first < m && first < n && Same(left[first], right[first])) { Both(left[first], right[first]); first++; }
                while (m > first && n > first && Same(left[m - 1], right[n - 1])) { m--; n--; Both(left[m], right[n]); }
                if (first == m) { for (int i = first; i < n; i++) One(-1, right[i]); return; }
                if (first == n) { for (int i = first; i < m; i++) One(left[i], -1); return; }
                m -= first;
                n -= first;
                Array.Copy(left, first, left, 0, m);
                Array.Copy(right, first, right, 0, n);
                ByName(_older, left, ref _leftKeys, m);
                ByName(_newer, right, ref _rightKeys, n);
                ulong[] leftKeys = _leftKeys, rightKeys = _rightKeys;
                for (int i = 0, k = 0; i < m || k < n;)
                {
                    if (k == n || i < m && leftKeys[i] < rightKeys[k]) { One(left[i++], -1); continue; }
                    if (i == m || rightKeys[k] < leftKeys[i]) { One(-1, right[k++]); continue; }
                    // one name, or on some drives two that differ only in capitals
                    int endI = i, endK = k;
                    while (endI < m && leftKeys[endI] == leftKeys[i]) endI++;
                    while (endK < n && rightKeys[endK] == rightKeys[k]) endK++;
                    if (endI - i == 1 && endK - k == 1) Both(left[i], right[k]);
                    else
                    {
                        foreach (bool exact in new[] { true, false })
                            for (int a = i; a < endI; a++)
                                for (int b = k; left[a] >= 0 && b < endK; b++)
                                    if (right[b] >= 0 && (!exact || Same(left[a], right[b])))
                                    {
                                        Both(left[a], right[b]);
                                        left[a] = right[b] = -1;
                                    }
                        for (int a = i; a < endI; a++) if (left[a] >= 0) One(left[a], -1);
                        for (int b = k; b < endK; b++) if (right[b] >= 0) One(-1, right[b]);
                    }
                    (i, k) = (endI, endK);
                }
            }

            static bool Skip(FileTree tree, int id) => tree.Has(id, NodeFlags.Virtual);

            bool Same(int a, int b)
            {
                int length = _older.NameLen[a], x = _older.NameStart[a], y = _newer.NameStart[b];
                if (length != _newer.NameLen[b]) return false;
                if (x < 0 || y < 0) return _older.SameName(a, _newer, b);
                byte* p = _older.Names.Ptr + x, q = _newer.Names.Ptr + y;
                if (p == q) return true;
                for (; length >= 8; length -= 8, p += 8, q += 8)
                    if (*(ulong*)p != *(ulong*)q) return false;
                for (; length > 0; length--)
                    if (*p++ != *q++) return false;
                return true;
            }

            static void ByName(FileTree tree, int[] ids, ref ulong[] keys, int count)
            {
                if (keys == null || keys.Length < count) keys = new ulong[Math.Max(count, 256)];
                for (int i = 0; i < count; i++)
                {
                    ulong hash = 14695981039346656037UL;
                    int start = tree.NameStart[ids[i]], length = tree.NameLen[ids[i]];
                    for (int k = 0; k < length; k++) hash = unchecked((hash ^ Rename.NameComparer.Fold(tree.LetterAt(start, k))) * 1099511628211UL);
                    keys[i] = hash;
                }
                Array.Sort(keys, ids, 0, count);
            }

            /// <summary>The files, and every folder they are in: a folder changed by what changed in it.</summary>
            List<Row> Rows(List<Pair> changed, int top)
            {
                static int Key(int older, int newer) => newer >= 0 ? newer : ~older;
                var rows = new List<Row>(changed.Count + changed.Count / 4 + 1);
                var above = new Dictionary<int, int>();     // of a folder that is gone, the one it was in
                var fresh = new HashSet<int>();
                var direct = new Dictionary<int, (long Alloc, long Size)>();
                foreach (var pair in changed)
                {
                    var row = new Row
                    {
                        Older = pair.Older, Newer = pair.Newer,
                        Then = _old.Alloc(pair.Older), ThenSize = _old.Size(pair.Older), Now = _new.Alloc(pair.Newer), NowSize = _new.Size(pair.Newer),
                        Was = (pair.Older >= 0 ? Was.Before : 0) | (pair.Newer >= 0 ? Was.After : 0) |
                              (pair.Folder || pair.Newer >= 0 && _newer.IsDir(pair.Newer) ? Was.Folder : 0),
                    };
                    if (pair.Older >= 0 && pair.Newer >= 0 && row.Weight == 0) row.Was |= Was.Edited;
                    rows.Add(row);
                    int parent = Key(pair.OlderParent, pair.NewerParent);
                    if (pair.Folder)
                    {
                        if (pair.Newer < 0) above[~pair.Older] = parent;
                        else fresh.Add(pair.Newer);
                        continue;
                    }
                    direct.TryGetValue(parent, out var sum);
                    direct[parent] = (sum.Alloc + row.Now - row.Then, sum.Size + row.NowSize - row.ThenSize);
                }
                var totals = new Dictionary<int, (long Alloc, long Size)> { [top] = default };
                foreach (var folder in direct)
                    for (int at = folder.Key; ; at = at >= 0 ? _newer.Parent[at] : above[at])
                    {
                        totals.TryGetValue(at, out var sum);
                        totals[at] = (sum.Alloc + folder.Value.Alloc, sum.Size + folder.Value.Size);
                        if (at == top) break;
                    }
                foreach (var folder in totals)
                {
                    int id = folder.Key;
                    var (alloc, size) = folder.Value;
                    if (id < 0 || fresh.Contains(id) || alloc == 0 && size == 0 && id != top) continue;
                    long now = _new.Alloc(id), nowSize = _new.Size(id);
                    rows.Add(new Row { Older = -1, Newer = id, Was = Was.Folder | Was.Before | Was.After, Now = now, NowSize = nowSize, Then = now - alloc, ThenSize = nowSize - size });
                }
                return rows;
            }

            Item[] Named(List<Row> rows, int top, out int omitted)
            {
                omitted = Math.Max(0, rows.Count - MostItems);
                if (omitted > 0)
                {
                    var order = new int[rows.Count];
                    for (int i = 0; i < order.Length; i++) order[i] = i;
                    ParallelSort.Sort(order, (x, y) =>
                    {
                        int by = (rows[y].Newer == top).CompareTo(rows[x].Newer == top);
                        if (by == 0) by = rows[y].Weight.CompareTo(rows[x].Weight);
                        return by != 0 ? by : x.CompareTo(y);
                    });
                    rows = order.Take(MostItems).Select(i => rows[i]).ToList();
                }
                var items = Spread<Item>(rows.Count, 1024, (i, into) =>
                {
                    var row = rows[i];
                    into.Add(new Item
                    {
                        Path = row.Newer >= 0 ? KeyOf(_newer, row.Newer) : KeyOf(_older, row.Older), Was = row.Was,
                        Then = row.Then, Now = row.Now, ThenSize = row.ThenSize, NowSize = row.NowSize,
                    });
                });
                return ByPath(items);
            }
        }

        static Item[] ByPath(Item[] items)
        {
            var order = new int[items.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            ParallelSort.Sort(order, (x, y) => string.CompareOrdinal(items[x].Path, items[y].Path) is int by && by != 0 ? by : x.CompareTo(y));
            return Array.ConvertAll(order, i => items[i]);
        }

        /// <summary>
        /// What is different in <paramref name="newer"/>, as it was scanned.  Given one scan twice (a check of the drive found
        /// nothing new), it is what SpaceTide itself changed there in the meantime.
        /// </summary>
        static Item[] Differences(FileTree older, int olderTop, FileTree newer, int newerTop, out int omitted)
        {
            for (int attempt = 0; ; attempt++)
            {
                int before = Volatile.Read(ref older.Version), after = Volatile.Read(ref newer.Version);
                var left = new Side(older, asScanned: true);
                var right = new Side(newer, asScanned: older != newer);
                var items = new Differ(left, right).Find(olderTop, newerTop, out omitted);
                // (somebody deletes files in SpaceTide while this looks at them)
                if (attempt == 3 || before == Volatile.Read(ref older.Version) && after == Volatile.Read(ref newer.Version)) return items;
            }
        }

        // ================================================================== which scan came before

        /// <summary>The scans a new one can be compared with: those in memory, and those saved to be opened again.  Used by one
        /// save after another, never by two at once.</summary>
        internal sealed class Earlier
        {
            readonly List<FileTree> _scans;
            readonly HashSet<string> _opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            internal Earlier(IEnumerable<FileTree> scans) => _scans = scans.Where(scan => scan != null).Select(scan => scan.FullIndex).Distinct().ToList();

            internal void Add(FileTree scan)
            {
                if (!_scans.Contains(scan)) _scans.Add(scan);
            }

            /// <summary>The last recorded one before <paramref name="taken"/> that has the folder.</summary>
            internal FileTree Before(string path, DateTime taken, out int node)
            {
                if (InMemory(path, taken, out node) is FileTree held) return held;
                foreach (var saved in ScanCache.List(removeObsolete: false))
                {
                    if (saved.ScannedAt >= taken || !ScanSet.Parts(saved.Target).Any(part => ScanSet.Contains(part, path)) ||
                        !RoomToOpen(saved.Bytes, Copy.CopyReadAhead.FreeMemory()) || !_opened.Add(saved.File)) continue;
                    try { Add(ScanCache.Load(saved.File, 0).FullIndex); }
                    catch (Exception ex) when (ScanCache.UnreadableCache(ex)) { continue; }
                    if (InMemory(path, taken, out node) is FileTree opened) return opened;
                }
                return null;
            }

            /// <summary>A second scan of millions of files is opened only where there is room for it: about three times its file.  A PC
            /// that is well filled is no reason to leave it out, for then the history would not know the files.</summary>
            internal static bool RoomToOpen(long file, long free) => file <= 16L << 20 || file * 3 <= free / 2;

            FileTree InMemory(string path, DateTime taken, out int node)
            {
                FileTree best = null;
                node = -1;
                foreach (var tree in _scans)
                {
                    if (tree.LiveSession != null || tree.StoppedParts != null && tree.PartTimes == null) continue;
                    var time = tree.RecordedOf(path);
                    if (time == default || time >= taken || best != null && time <= best.RecordedOf(path)) continue;
                    int at = tree.FindByPath(path);
                    if (at < 0 || !tree.IsDir(at) || tree.Has(at, NodeFlags.Deleted | NodeFlags.Denied) || at == tree.Root && tree.IsSet) continue;
                    (best, node) = (tree, at);
                }
                return best;
            }
        }

        /// <summary>Records what changed in one drive or folder of a scan since the one before.  The scan itself is recorded already.</summary>
        static void SaveStep(FileTree tree, int node, string path, DateTime taken, Earlier earlier)
        {
            var older = earlier.Before(path, taken, out int top);
            if (older == null || AppData.WritesHeld) return;
            try
            {
                var step = new Step { Root = path, From = older.RecordedOf(path), To = taken };
                step.Items = Differences(older, top, tree, node, out step.Omitted);
                string dir = DirFor(path);
                using (new RootLock(dir))
                    if (Directory.Exists(dir))
                    {
                        GoOn(ref step, tree);
                        Write(dir, step);
                        // (the scan before can have been thinned out while this one was saved)
                        if (!List(path).Any(scan => scan.Taken == step.From) && StepsOf(path).Any(before => before.To == step.From)) Forget(path, new[] { step.From });
                    }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is TimeoutException) { }   // the scan is recorded without it
        }

        /// <summary>
        /// The saved scan is not written again at every check (<see cref="ScanCache"/>), so a new scan can have been compared with an
        /// older one than the last that is recorded.  What the steps between those two tell is taken off, and what is left goes on from
        /// the last one: else each change would be told again with every check, and as if it had just been found.
        /// </summary>
        static void GoOn(ref Step step, FileTree tree)
        {
            var steps = StepsOf(step.Root);
            var (from, to) = (step.From, step.To);
            var last = steps.Select(known => known.To).Where(time => time > from && time < to).DefaultIfEmpty().Max();
            if (last == default) return;
            var route = new List<(Step Step, bool Forward)> { (step, true) };
            for (var at = from; at != last;)
            {
                var next = steps.Where(known => known.From == at && known.To <= last).OrderByDescending(known => known.To).FirstOrDefault();
                if (next == null) return;   // (they do not lead there: it stays as it is, and can be gone from the older one)
                route.Insert(0, (next, false));
                at = next.To;
            }
            try
            {
                for (int i = 0; i < route.Count - 1; i++) route[i] = (Read(route[i].Step), false);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException) { return; }   // (one is damaged: the checks after this one go on from here)
            if (route.Any(part => part.Step.Omitted > 0)) return;
            long since = last.ToFileTimeUtc();
            // (as large as it was: written to since then, or before and told already)
            bool Written(Item item) => tree.FindByPath(item.Path) is int id && id >= 0 && tree.Modified[id] > since;
            var items = AddUp(route, step.Root, CancellationToken.None).TakeItems();
            items.RemoveAll(item => (item.Was & Was.Edited) != 0 && (item.Was & Was.Folder) == 0 && !Written(item));
            step = new Step { Root = step.Root, From = last, To = to, Items = ByPath(items.ToArray()) };
        }

        // ================================================================== the files of them

        static string RootMark(string path)
        {
            ulong hash = PathHash(path.TrimEnd('\\').ToUpperInvariant());
            return ((uint)(hash ^ hash >> 32)).ToString("x8", CultureInfo.InvariantCulture);
        }

        static void Write(string dir, Step step)
        {
            var w = new Writer(64 + step.Items.Length * 24);
            WritePaths(w, Array.ConvertAll(step.Items, item => item.Path));
            foreach (var item in step.Items) w.VarU((ulong)item.Was);
            unchecked
            {
                foreach (var item in step.Items) w.VarS(item.Then);
                foreach (var item in step.Items) w.VarS(item.Now - item.Then);
                foreach (var item in step.Items) w.VarS(item.ThenSize - item.Then);
                foreach (var item in step.Items) w.VarS(item.NowSize - item.Now - (item.ThenSize - item.Then));
            }
            var body = w.Compress(out int raw);
            string file = Path.Combine(dir, Stamp(step.To) + "_" + Stamp(step.From) + "_" + RootMark(step.Root) + StepEnding), tmp = file + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096))
            {
                using (var head = new BinaryWriter(fs, Encoding.UTF8, true))
                {
                    head.Write(StepMagic);
                    head.Write(step.Root);
                    head.Write(step.Items.Length);
                    head.Write(step.Omitted);
                    head.Write(raw);
                }
                fs.Write(body, 0, body.Length);
                fs.Flush(true);
            }
            ReplaceWith(tmp, file);
            step.File = file;
        }

        /// <summary>The steps recorded for one drive or folder, by their files' names: nothing is opened.</summary>
        internal static List<Step> StepsOf(string path)
        {
            var steps = new List<Step>();
            string dir = DirFor(path);
            if (!Directory.Exists(dir)) return steps;
            foreach (string file in Directory.EnumerateFiles(dir, "*_" + RootMark(path) + StepEnding))
                if (Named(file) is Step step)
                {
                    step.Root = path;
                    steps.Add(step);
                }
            return steps;
        }

        static long StepBytes(string dir, string root) =>
            new DirectoryInfo(dir).EnumerateFiles("*_" + RootMark(root) + StepEnding).Sum(file => file.Length);

        static Step Named(string file)
        {
            string name = Path.GetFileName(file);
            const int length = 22;   // (of a time)
            bool Time(int at, out DateTime time)
            {
                time = default;
                return name.Length >= at + length &&
                    DateTime.TryParseExact(name.Substring(at, length), StepTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out time);
            }
            return Time(0, out var to) && Time(length + 1, out var from) ? new Step { File = file, From = from, To = to } : null;
        }

        static Step Read(Step step)
        {
            var bytes = File.ReadAllBytes(step.File);
            using var r = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
            if (!r.ReadBytes(StepMagic.Length).SequenceEqual(StepMagic)) throw new InvalidDataException("Not a list of changes.");
            var read = new Step { File = step.File, From = step.From, To = step.To, Root = r.ReadString() };
            int count = r.ReadInt32();
            read.Omitted = r.ReadInt32();
            int length = r.ReadInt32();
            if (length < 0 || length > 1 << 30) throw new InvalidDataException("damaged header");
            var raw = new byte[length];
            using (var z = new DeflateStream(r.BaseStream, CompressionMode.Decompress))
                if (ReadFully(z, raw, 0, raw.Length) != raw.Length) throw new InvalidDataException("damaged body");
            if (count < 0 || count > raw.Length) throw new InvalidDataException("damaged header");
            var items = read.Items = new Item[count];
            var letters = new char[256];
            fixed (byte* start = raw)
            {
                var body = new Reader(raw, start, raw.Length);
                var paths = ReadPaths(ref body, count, ref letters, checkOrder: false);
                for (int i = 0; i < count; i++) (items[i].Path, items[i].When) = (paths[i], step.To);
                for (int i = 0; i < count; i++) items[i].Was = (Was)body.VarU();
                unchecked
                {
                    for (int i = 0; i < count; i++) items[i].Then = body.VarS();
                    for (int i = 0; i < count; i++) items[i].Now = items[i].Then + body.VarS();
                    for (int i = 0; i < count; i++) items[i].ThenSize = items[i].Then + body.VarS();
                    for (int i = 0; i < count; i++) items[i].NowSize = items[i].Now + (items[i].ThenSize - items[i].Then) + body.VarS();
                }
                if (!body.AtEnd) throw new InvalidDataException("damaged body");
            }
            return read;
        }

        // ================================================================== several steps in one

        /// <summary>What a row of steps comes to: how each item was before the first and is after the last.</summary>
        sealed class Sum
        {
            readonly Dictionary<string, int> _place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            readonly string _within;
            readonly List<Item> _items = new List<Item>();
            internal int Omitted;

            /// <param name="within">Only this folder and what is in it.</param>
            internal Sum(string within) => _within = within;

            internal void Add(Step step, bool forward)
            {
                Omitted += step.Omitted;
                foreach (var read in step.Items)
                {
                    var item = read;
                    if (!ScanSet.Contains(_within, item.Path)) continue;
                    if (!forward)
                    {
                        (item.Then, item.Now, item.ThenSize, item.NowSize) = (item.Now, item.Then, item.NowSize, item.ThenSize);
                        item.Was = item.Was & (Was.Folder | Was.Edited) | ((item.Was & Was.Before) != 0 ? Was.After : 0) | ((item.Was & Was.After) != 0 ? Was.Before : 0);
                    }
                    if (!_place.TryGetValue(item.Path, out int at))
                    {
                        _place.Add(item.Path, _items.Count);
                        _items.Add(item);
                        continue;
                    }
                    var first = _items[at];
                    bool here = (item.Was & Was.After) != 0, came = (first.Was & Was.Before) == 0 && (first.Was & Was.After) != 0;
                    (item.Then, item.ThenSize) = (first.Then, first.ThenSize);
                    item.Was = first.Was & Was.Before | item.Was & Was.After | (here ? item.Was : first.Was) & Was.Folder | Was.Edited;
                    if (came && here) item.When = first.When;   // (when it came, not when it last changed)
                    _items[at] = item;
                }
            }

            // Final pass. No more steps will use the path index, so compact in
            // place instead of copying a second list for a long comparison.
            internal List<Item> TakeItems(CancellationToken stop = default)
            {
                int count = 0;
                for (int i = 0; i < _items.Count; i++)
                {
                    if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
                    var item = _items[i];
                    if ((item.Was & (Was.Before | Was.After)) == 0) continue;   // came and went
                    bool same = (item.Was & (Was.Before | Was.After)) == (Was.Before | Was.After) && item.Then == item.Now && item.ThenSize == item.NowSize;
                    if (!same) item.Was &= ~Was.Edited;
                    else if ((item.Was & Was.Folder) != 0 && !SameRoot(_within, item.Path)) continue;
                    _items[count++] = item;
                }
                _items.RemoveRange(count, _items.Count - count);
                return _items;
            }
        }

        /// <summary>Reads and adds up steps one after another, a few of them read at a time.</summary>
        static Sum AddUp(IReadOnlyList<(Step Step, bool Forward)> route, string within, CancellationToken stop)
        {
            var sum = new Sum(within);
            int share = Math.Max(1, Math.Min(8, Environment.ProcessorCount));
            for (int first = 0; first < route.Count; first += share)
            {
                stop.ThrowIfCancellationRequested();
                int at = first;
                foreach (var step in Spread<Step>(Math.Min(share, route.Count - first), 1, (i, into) => into.Add(route[at + i].Step is { Items: { } } known ? known : Read(route[at + i].Step))))
                    sum.Add(step, route[at++].Forward);
            }
            return sum;
        }

        // ================================================================== when scans are deleted

        /// <summary>Scans of a location are gone.  Its steps, or those of each member of a set, then lead past them, except where
        /// another history still has the same scan: a set that was scanned with this location, or the location itself.</summary>
        static void Forget(string target, IEnumerable<DateTime> gone)
        {
            var sets = Drives().Select(location => location.RootPath).Where(ScanSet.IsSet).ToList();
            foreach (string part in ScanSet.Parts(target))
            {
                var times = new HashSet<DateTime>(gone);
                foreach (string place in sets.Where(set => ScanSet.Parts(set).Any(member => ScanSet.Contains(member, part))).Append(part))
                    times.ExceptWith(List(place).Select(scan => scan.Taken));
                string dir = DirFor(part);
                if (times.Count == 0 || !Directory.Exists(dir)) continue;
                using (new RootLock(dir))
                {
                    JoinSteps(part, times);
                    // (a drive whose own scans were deleted before kept its folder for the set alone)
                    if (!SameRoot(part, target) && !Directory.EnumerateFiles(dir, "*.snap").Any()) RemoveDir(IndexOf(dir));
                }
            }
        }

        /// <summary>Joins the steps to and from scans that are gone, so that what is left can still be compared.</summary>
        static void JoinSteps(string root, ICollection<DateTime> gone)
        {
            var steps = StepsOf(root);
            if (steps.Count == 0) return;
            JoinWithin(root, steps, gone);
            // (the next scan is compared with the saved one: what leads on from there stays as it is, see GoOn)
            var saved = ScanCache.Find(root)?.ScannedAt;
            var last = steps.Max(step => step.To);
            var ways = steps.ConvertAll(step => (step.From, step.To, Steps: new List<Step> { step }));
            foreach (var time in gone.Where(time => time != saved).OrderBy(t => t))
            {
                var into = ways.Where(way => way.To == time).OrderByDescending(way => way.From).ToList();
                var from = ways.Where(way => way.From == time).ToList();
                ways.RemoveAll(way => way.To == time || way.From == time);
                if (into.Count == 0) continue;
                if (from.Count == 0 && time == last) ways.Add(into[0]);   // (the next one starts from it, see SaveStep)
                foreach (var way in from) ways.Add((into[0].From, way.To, into[0].Steps.Concat(way.Steps).ToList()));
            }
            var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var way in ways)
            {
                if (way.Steps.Count == 1) { kept.Add(way.Steps[0].File); continue; }
                try
                {
                    var sum = AddUp(way.Steps.ConvertAll(step => (step, true)), root, CancellationToken.None);
                    var joined = new Step { Root = root, From = way.From, To = way.To, Items = ByPath(sum.TakeItems().ToArray()), Omitted = sum.Omitted };
                    Write(Path.GetDirectoryName(way.Steps[0].File), joined);
                    kept.Add(joined.File);
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is AggregateException)
                {
                    foreach (var step in way.Steps) kept.Add(step.File);   // (the drive is full, or one cannot be read: what is there still tells)
                }
            }
            foreach (var step in steps)
                if (!kept.Contains(step.File))
                    try { File.Delete(step.File); } catch { }
        }

        /// <summary>A scan of a folder can have been compared with one of the drive around it.  Before that one goes, the folder's
        /// own history takes over what led there.</summary>
        static void JoinWithin(string root, List<Step> steps, ICollection<DateTime> gone)
        {
            foreach (string dir in HistoryDirs())
                foreach (var time in gone)
                    foreach (string file in Directory.GetFiles(dir, "*_" + Stamp(time) + "_*" + StepEnding))
                        try
                        {
                            if (!(Named(file) is Step named) || named.From != time || steps.Any(own => string.Equals(own.File, file, StringComparison.OrdinalIgnoreCase))) continue;
                            var step = Read(named);
                            if (SameRoot(root, step.Root) || !ScanSet.Contains(root, step.Root)) continue;
                            var route = new List<(Step, bool)> { (step, true) };
                            var from = time;
                            while (gone.Contains(from) && steps.Where(before => before.To == from).OrderByDescending(before => before.From).FirstOrDefault() is Step into)
                            {
                                route.Insert(0, (into, true));
                                from = into.From;
                            }
                            if (gone.Contains(from)) continue;   // (nothing was recorded before it)
                            var sum = AddUp(route, step.Root, CancellationToken.None);
                            using (new RootLock(dir))
                            {
                                Write(dir, new Step { Root = step.Root, From = from, To = step.To, Items = ByPath(sum.TakeItems().ToArray()), Omitted = sum.Omitted });
                                File.Delete(file);
                            }
                        }
                        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is TimeoutException) { }   // it is known from this scan on
        }
    }
}
