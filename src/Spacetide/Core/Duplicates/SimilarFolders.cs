using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Rename;

namespace Spacetide.Core.Duplicates
{
    /// <summary>
    /// Folders that hold the same files, worked out from a finished search for duplicates: no file is read for it.  Files the
    /// search found equal are equal here; those it left out for their size count as equal when name, size and last change are.
    /// A further name of a file (hard link) is that file, wherever its size is counted.
    /// </summary>
    public sealed class SimilarFolders
    {
        /// <summary>A file with copies in more folders than this says little about any two of them, and its pairs grow with the square.</summary>
        const int MostFolders = 32;
#if TESTS
        internal static int MostPairs = 1 << 22;
#else
        const int MostPairs = 1 << 22;
#endif
        /// <summary>What two folders have in common at least, to be worth a line.</summary>
        internal const long LeastShared = 1L << 20;
        /// <summary>The least alike that can be asked for, in percent.</summary>
        internal const int Lowest = 50;
        /// <summary>The sums over whole folders miss files that were moved or changed: a pair this close is compared file by file.</summary>
        const double Near = 0.85;

        /// <summary>Folders that belong together: as many pairs as link them all, the one with the most in common first.</summary>
        public sealed class Set
        {
            public readonly List<FolderMatch> Pairs = new List<FolderMatch>();
            public IEnumerable<int> Folders => Pairs.SelectMany(pair => new[] { pair.Left, pair.Right }).Distinct();
            /// <summary>All folders known to be alike with these, those too that are listed inside others.</summary>
            internal readonly List<int> Linked = new List<int>();
            /// <summary>What it gives back when the same files stay in one of the folders only.</summary>
            public long Frees => Pairs.Sum(pair => pair.SameOnDisk);
        }

        internal readonly FileTree Tree;
        internal readonly LinkedNames Links;
        readonly long _least;      // the size from which on the search compared contents
        readonly int[] _content;   // for every entry: files with the same number are equal; 0 for one that is like no other
        readonly int _compared;    // numbers up to this stand for contents that were compared
        readonly HashSet<int> _roots;
        readonly HashSet<int> _outside = new HashSet<int>();                       // files that have a name in the locations, and their size at one elsewhere
        readonly Dictionary<int, long> _linked = new Dictionary<int, long>();      // what the names without a size add to a folder
        readonly Dictionary<ulong, FolderMatch> _matches = new Dictionary<ulong, FolderMatch>();

        // two folders with something in common, the most first
        ulong[] _pairs = Array.Empty<ulong>();
        double[] _alike = Array.Empty<double>();
        long[] _shared = Array.Empty<long>();

        /// <param name="roots">The locations searched, in <paramref name="tree"/>.</param>
        /// <param name="least">The smallest file the search looked at.</param>
        public SimilarFolders(FileTree tree, int[] roots, List<DuplicateGroup> groups, long least, CancellationToken stop)
        {
            Tree = tree;
            _least = least;
            _compared = groups.Count;
            _roots = new HashSet<int>(roots);
            _content = new int[tree.Count];
            for (int g = 0; g < groups.Count; g++)
            {
                foreach (var file in groups[g].Files) _content[file.Node] = g + 1;
                if (groups[g].Again != null) foreach (int node in groups[g].Again) _content[node] = g + 1;
            }
            var unread = new List<int>();
            var names = new List<int>();
            Each(roots, stop, node =>
            {
                if (tree.Has(node, NodeFlags.LinkDuplicate)) names.Add(node);
                else if (tree.Size[node] > 0 && NotRead(node)) unread.Add(node);
            });
            Links = new LinkedNames(tree, names);
            AddNames(names, unread, roots, stop);
            var sums = new Sums();
            var nodes = new List<int>();
            for (int g = 0; g < groups.Count; g++)
            {
                nodes.Clear();
                foreach (var file in groups[g].Files) nodes.Add(file.Node);
                if (groups[g].Again != null) nodes.AddRange(groups[g].Again);
                int files = nodes.Count;
                if (names.Count > 0) for (int i = 0; i < files; i++) nodes.AddRange(Links.Others(nodes[i]));
                Share(sums, nodes.ToArray(), 0, nodes.Count, files, groups[g].Size);
            }
            stop.ThrowIfCancellationRequested();
            ShareUnread(sums, unread, stop);
            sums.Merge();
            Climb(sums, stop);
            sums.Merge();
            stop.ThrowIfCancellationRequested();
            Rank(sums);
        }

        internal bool Compared(int file) => ContentOf(file) is int content && content > 0 && content <= _compared;

        /// <summary>The same number for files that are equal, a number of its own for a file with several names, and 0 for any other.</summary>
        internal int ContentOf(int file)
        {
            int first = Links.First(file), content = _content[first];
            return content > 0 ? content : first != file || Links.Others(first).Count > 0 ? ~first : 0;
        }

        /// <summary>The search did not look into it: too small, not on this PC, or its size is counted where was not searched.</summary>
        internal bool Unread(int file) => Links.Unknown(file) || NotRead(Links.First(file));
        bool NotRead(int file) => _content[file] > _compared || _content[file] == 0 && (Tree.Size[file] < _least || Tree.Has(file, NodeFlags.Offline) || _outside.Contains(file));

        /// <summary>All of a folder, the files too that are counted at another of their names.</summary>
        long SizeOf(int folder) => Tree.Size[folder] + (_linked.TryGetValue(folder, out long more) ? more : 0);

        // ------------------------------------------------------------------ what is equal

        /// <summary>Every file in the locations searched.</summary>
        void Each(int[] roots, CancellationToken stop, Action<int> file)
        {
            var folders = new Stack<int>(roots);
            while (folders.Count > 0)
            {
                stop.ThrowIfCancellationRequested();
                int folder = folders.Pop(), from = Tree.ChildStart[folder], count = Tree.ChildCount[folder];
                for (int i = from; i < from + count; i++)
                {
                    int node = Tree.ChildList[i];
                    if (!IsThere(Tree, node)) continue;
                    if (Tree.IsDir(node)) folders.Push(node);
                    else file(node);
                }
            }
        }

        // The further names of a file: with a copy in a set they are copies there too, else they are compared as what was not read.
        void AddNames(List<int> names, List<int> unread, int[] roots, CancellationToken stop)
        {
            var sizes = new HashSet<long>();
            foreach (int name in names)
            {
                int first = Links.First(name), at = Tree.Parent[name];
                long size = Links.SizeOf(name);
                if (size == 0) continue;
                for (; ; at = Tree.Parent[at])
                {
                    _linked[at] = size + (_linked.TryGetValue(at, out long before) ? before : 0);
                    if (at == Tree.Root || _roots.Contains(at)) break;
                }
                if (_content[first] > 0) continue;
                for (at = first; at != Tree.Root && !_roots.Contains(at);) at = Tree.Parent[at];
                if (!_roots.Contains(at) && _outside.Add(first)) sizes.Add(size);
                if (NotRead(first)) unread.Add(name);
            }
            // (its copies are like no other file for the search, which did not see it)
            if (sizes.Count > 0) Each(roots, stop, node => { if (_content[node] == 0 && sizes.Contains(Tree.Size[node]) && !NotRead(node)) unread.Add(node); });
        }

        void ShareUnread(Sums sums, List<int> files, CancellationToken stop)
        {
            var nodes = files.ToArray();
            var keys = new ulong[nodes.Length];
            Parallel.For(0, (nodes.Length + 4095) / 4096, part =>
            {
                for (int i = part * 4096, end = Math.Min(nodes.Length, i + 4096); i < end; i++) keys[i] = SameFile(Tree, nodes[i], Links.SizeOf(nodes[i]));
            });
            stop.ThrowIfCancellationRequested();
            ParallelSort.Sort(keys, nodes, Comparer<ulong>.Default);
            int content = _compared;
            for (int i = 0, end; i < nodes.Length; i = end)
            {
                for (end = i + 1; end < nodes.Length && keys[end] == keys[i];) end++;
                if (end == i + 1) continue;
                content++;
                int names = end;   // (what is counted here stands before further names)
                for (int k = i; k < names;)
                    if (Links.First(nodes[k]) == nodes[k]) k++;
                    else
                    {
                        names--;
                        (nodes[k], nodes[names]) = (nodes[names], nodes[k]);
                    }
                for (int k = i; k < end; k++)
                    if (Links.First(nodes[k]) is int first && (first == nodes[k] || _content[first] == 0)) _content[first] = content;
                Share(sums, nodes, i, end, names - i, Links.SizeOf(nodes[i]));
            }
        }

        /// <summary>A file or folder that is still there and lies there itself: no link to another place, nothing of the file system's own.</summary>
        internal static bool IsThere(FileTree tree, int node) => !tree.Has(node, NodeFlags.Deleted | NodeFlags.Junction | NodeFlags.Metadata | NodeFlags.Virtual);

        internal static ulong SameFile(FileTree tree, int file, long size) => Mix(Mix(NameKey(tree, file) ^ (ulong)size) ^ (ulong)Moment(tree.Modified[file]));

        // FAT and exFAT keep every second second, rounded up: the same file there and on NTFS counts as changed at the same time
        const long TwoSeconds = 2 * TimeSpan.TicksPerSecond;
        internal static long Moment(long changed) => (changed + TwoSeconds - 1) / TwoSeconds;

        internal static uint NameKey(FileTree tree, int node)
        {
            int from = tree.NameStart[node];
            return from >= 0 ? NameComparer.Hash(new ByteLetters(tree.Names), from, tree.NameLen[node]) : NameComparer.Hash(new CharLetters(tree.WideNames), ~from, tree.NameLen[node]);
        }

        internal static ulong Mix(ulong x)
        {
            unchecked
            {
                x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ x >> 27) * 0x94D049BB133111EBUL;
                return x ^ x >> 31;
            }
        }

        // ------------------------------------------------------------------ what folders share

        /// <summary>Bytes by pair of folders, summed after they are all noted.</summary>
        sealed class Sums
        {
            internal ulong[] Pairs = new ulong[1024];
            internal long[] Bytes = new long[1024];
            internal int Count;
            bool _full;

            /// <summary>Whether there is no room for more pairs.  Two folders are noted again for each file they share, so
            /// those from <paramref name="from"/> on are summed first.</summary>
            internal bool Full(int from = 0)
            {
                if (Count < MostPairs || _full) return _full;
                Merge(from);
                return _full = Count > MostPairs / 4 * 3;
            }

            internal void Add(int a, int b, long bytes)
            {
                if (Count == Pairs.Length)
                {
                    Array.Resize(ref Pairs, Count * 2);
                    Array.Resize(ref Bytes, Count * 2);
                }
                Pairs[Count] = Pair(a, b);
                Bytes[Count++] = bytes;
            }

            internal void Merge(int from = 0)
            {
                Array.Sort(Pairs, Bytes, from, Count - from);
                int kept = from;
                for (int i = from; i < Count; i++)
                    if (kept > from && Pairs[kept - 1] == Pairs[i]) Bytes[kept - 1] += Bytes[i];
                    else (Pairs[kept], Bytes[kept++]) = (Pairs[i], Bytes[i]);
                Count = kept;
                _full = false;
            }
        }

        static ulong Pair(int a, int b) => a < b ? (ulong)(uint)a << 32 | (uint)b : (ulong)(uint)b << 32 | (uint)a;
        static (int First, int Second) Split(ulong pair) => ((int)(pair >> 32), (int)(uint)pair);

        readonly int[] _in = new int[MostFolders], _times = new int[MostFolders], _one = new int[MostFolders];

        // The folders these equal files lie in, each two of them with what they share.  Two names of one file are no copies: folders
        // with nothing else in common share nothing.
        void Share(Sums sums, int[] files, int from, int to, int counted, long size)
        {
            if (sums.Full()) return;
            int folders = 0;
            for (int i = from; i < to; i++)
            {
                int folder = Tree.Parent[files[i]], first = Links.First(files[i]), at = Array.IndexOf(_in, folder, 0, folders);
                if (at >= 0)
                {
                    _times[at]++;
                    if (_one[at] != first) _one[at] = -1;
                    continue;
                }
                if (folders == MostFolders)
                {
                    if (i - from < counted) return;
                    break;
                }
                (_in[folders], _times[folders], _one[folders++]) = (folder, 1, first);
            }
            for (int a = 0; a < folders; a++)
                for (int b = a + 1; b < folders; b++)
                    if (_one[a] < 0 || _one[a] != _one[b]) sums.Add(_in[a], _in[b], Math.Min(_times[a], _times[b]) * size);
        }

        /// <summary>What "2024\Lisbon" in two places shares, the two "2024" around them share too, and so on up while the names agree.</summary>
        void Climb(Sums sums, CancellationToken stop)
        {
            for (int i = 0, direct = sums.Count; i < direct && !sums.Full(direct); i++)
            {
                if ((i & 1023) == 0) stop.ThrowIfCancellationRequested();
                var (a, b) = Split(sums.Pairs[i]);
                while (!_roots.Contains(a) && !_roots.Contains(b) && SameName(a, b))
                {
                    (a, b) = (Tree.Parent[a], Tree.Parent[b]);
                    if (Within(a, b)) break;
                    sums.Add(a, b, sums.Bytes[i]);
                }
            }
        }

        bool Within(int a, int b) => Tree.IsAncestorOrSelf(a, b) || Tree.IsAncestorOrSelf(b, a);

        void Rank(Sums sums)
        {
            var shared = new long[sums.Count];
            int n = 0;
            _pairs = new ulong[sums.Count];
            _alike = new double[sums.Count];
            var holders = Holders(sums);
            for (int i = 0; i < sums.Count; i++)
            {
                var (a, b) = Split(sums.Pairs[i]);
                long left = SizeOf(a), right = SizeOf(b), common = Math.Min(sums.Bytes[i], Math.Min(left, right));
                double alike = common / (double)Math.Max(1, left + right - common);
                if (common < LeastShared || alike * 100 < Lowest * Near || Within(a, b) || OnlyAround(sums, i, holders)) continue;
                (_pairs[n], _alike[n], shared[n++]) = (sums.Pairs[i], alike, common);
            }
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            ParallelSort.Sort(order, (a, b) => shared[b].CompareTo(shared[a]) is int c && c != 0 ? c : a.CompareTo(b));
            _pairs = Array.ConvertAll(order, i => _pairs[i]);
            _alike = Array.ConvertAll(order, i => _alike[i]);
            _shared = Array.ConvertAll(order, i => shared[i]);
        }

        /// <summary>For each pair around others: the most that one pair of folders in it shares.</summary>
        Dictionary<ulong, long> Holders(Sums sums)
        {
            var most = new Dictionary<ulong, long>();
            for (int i = 0; i < sums.Count; i++)
            {
                var (a, b) = Split(sums.Pairs[i]);
                if (_roots.Contains(a) || _roots.Contains(b) || !SameName(a, b)) continue;
                ulong pair = Pair(Tree.Parent[a], Tree.Parent[b]);
                most.TryGetValue(pair, out long bytes);
                most[pair] = Math.Max(bytes, sums.Bytes[i]);
            }
            return most;
        }

        bool SameName(int a, int b) => Tree.NameLen[a] == Tree.NameLen[b] && Tree.NameEquals(a, Tree.GetName(b));

        /// <summary>"Projects" and "Desktop" share nothing but the "Harbor" in both: those two are what is alike, and at least as much.</summary>
        static bool OnlyAround(Sums sums, int pair, Dictionary<ulong, long> holders) => holders.TryGetValue(sums.Pairs[pair], out long inside) && inside >= sums.Bytes[pair];

        // ------------------------------------------------------------------ the list

        /// <summary>The sets of folders at least this much alike.  A pair inside a pair that is listed is left out: the outer one says it.</summary>
        public List<Set> List(int percent, CancellationToken stop)
        {
            lock (_matches)   // (another share can be asked for while the last list is still being made)
            {
                var taken = new HashSet<ulong>();
                var setOf = new Dictionary<int, Set>();
                var sets = new List<Set>();
                for (int i = 0, linked = 0; i < _pairs.Length; i++)
                {
                    stop.ThrowIfCancellationRequested();
                    // what is inside a pair of the list belongs together already: known before others that share as much are looked at
                    for (; linked < _pairs.Length && _shared[linked] == _shared[i]; linked++)
                        if (Split(_pairs[linked]) is var (x, y) && InsideTaken(x, y, taken)) Link(x, y, setOf, sets);
                    if (_alike[i] * 100 < percent * Near) continue;
                    var (a, b) = Split(_pairs[i]);
                    if (InsideTaken(a, b, taken)) continue;
                    if (OnePlace(_pairs[i], a, b)) { taken.Add(_pairs[i]); continue; }
                    if (!_matches.TryGetValue(_pairs[i], out var match)) _matches[_pairs[i]] = match = FolderMatch.Of(this, a, b, files: false, stop);
                    if (match.Percent < percent) continue;
                    taken.Add(_pairs[i]);
                    Link(a, b, setOf, sets)?.Pairs.Add(match);   // (null: both are in one set already, by pairs with more in common)
                }
                sets.RemoveAll(set => set.Pairs.Count == 0);
                // (a folder reached by two of the locations is alike with its real copy under both names: it counts once)
                if (_roots.Count > 1)
                    foreach (var set in sets)
                        for (int i = set.Pairs.Count - 1; i > 0; i--)
                            if (set.Pairs.Take(i).Any(before => SaidAlready(before, set.Pairs[i]))) set.Pairs.RemoveAt(i);
                return sets;
            }
        }

        /// <summary>What was found out about two folders since the search counts for them.</summary>
        internal void Take(FolderMatch known)
        {
            lock (_matches) _matches[Pair(known.Left, known.Right)] = known;
        }

        // Two of the locations searched can lead to the same folder: that is no copy of it, nor are the folders inside.
        readonly Dictionary<ulong, bool> _onePlace = new Dictionary<ulong, bool>();
        bool OnePlace(ulong pair, int a, int b)
        {
            if (_roots.Count < 2) return false;
            if (!_onePlace.TryGetValue(pair, out bool one)) _onePlace[pair] = one = RawFiles.SameFolder(Tree.GetPath(a), Tree.GetPath(b));
            return one;
        }

        bool SaidAlready(FolderMatch before, FolderMatch pair)
        {
            foreach (var (stays, other) in new[] { (pair.Left, pair.Right), (pair.Right, pair.Left) })
            {
                int same = before.Left == stays ? before.Right : before.Right == stays ? before.Left : -1;
                if (same >= 0 && Tree.Size[same] == Tree.Size[other] && OnePlace(Pair(same, other), same, other)) return true;
            }
            return false;
        }

        bool InsideTaken(int a, int b, HashSet<ulong> taken)
        {
            if (taken.Count == 0) return false;
            for (int x = a; ; x = Tree.Parent[x])
            {
                for (int y = b; ; y = Tree.Parent[y])
                {
                    if ((x != a || y != b) && taken.Contains(Pair(x, y))) return true;
                    if (y == Tree.Root || _roots.Contains(y)) break;
                }
                if (x == Tree.Root || _roots.Contains(x)) return false;
            }
        }

        /// <summary>Puts two folders into one set; null when they are in one already.</summary>
        static Set Link(int a, int b, Dictionary<int, Set> setOf, List<Set> sets)
        {
            setOf.TryGetValue(a, out var first);
            setOf.TryGetValue(b, out var second);
            if (first != null && first == second) return null;
            var into = first ?? second;
            if (into == null) sets.Add(into = new Set());
            if (first != null && second != null)
            {
                into.Pairs.AddRange(second.Pairs);
                second.Pairs.Clear();
                into.Linked.AddRange(second.Linked);
                foreach (int folder in second.Linked) setOf[folder] = into;
            }
            foreach (int folder in new[] { a, b })
                if (!setOf.ContainsKey(folder))
                {
                    setOf[folder] = into;
                    into.Linked.Add(folder);
                }
            return into;
        }
    }
}
