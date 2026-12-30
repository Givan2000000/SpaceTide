using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Duplicates
{
    public enum SameOrNot : byte { Changed, OnlyLeft, OnlyRight, Same }

    /// <summary>
    /// Two folders file by file: what is the same in both, changed, or only in one of them.  A file with the same place in both is
    /// the same or changed; one that was moved or renamed is found by its contents.  The files are those of the search, or of a later
    /// reading of the two folders; the folders stay the search's.
    /// </summary>
    public sealed class FolderMatch
    {
        public int Left { get; private set; }
        public int Right { get; private set; }
        public int Same, Changed, OnlyLeft, OnlyRight;
        /// <summary>Same files taken for equal by name, size and last change alone.</summary>
        public int Unread;
        /// <summary>Same files that have other names (hard links) on one side at least.</summary>
        public int Linked;
        public long SameBytes, ChangedBytes, LeftBytes, RightBytes;
        /// <summary>What all files of a folder take on the disk.</summary>
        public long LeftOnDisk, RightOnDisk;
        /// <summary>What the same files of the right folder take on the disk.  A file with other names gives nothing back: with such
        /// ones it is what goes with the same files of the folder that has more of its own.</summary>
        public long SameOnDisk;
        /// <summary>The kind most of the same files are, by size.</summary>
        public FileCategory Kind;

        // one line for each file, or for the two that belong together; -1 where there is none
        int[] _left, _right;
        SameOrNot[] _state;
        bool[] _unread;
        LinkedNames _links;
        int _leftIn, _rightIn;   // the two folders in the scan of the files
        long _leftOwn, _rightOwn;   // what the same files of each folder have for themselves

        FolderMatch(FileTree tree, int left, int right) => (Tree, Left, Right, _leftIn, _rightIn) = (tree, left, right, left, right);

        /// <summary>The scan its files are of.</summary>
        internal FileTree Tree { get; private set; }
        /// <summary>Goes up when what is said about the files changes.</summary>
        internal int Version { get; private set; }

        public int Files => Same + Changed + OnlyLeft + OnlyRight;
        public int Lines => _left?.Length ?? 0;
        public int LeftFile(int line) => _left[line];
        public int RightFile(int line) => _right[line];
        public SameOrNot State(int line) => _state[line];
        public bool IsUnread(int line) => _unread[line];
        public long SizeOf(int line) => Math.Max(_left[line] < 0 ? 0 : FileSize(_left[line]), _right[line] < 0 ? 0 : FileSize(_right[line]));
        internal long FileSize(int file) => _links.SizeOf(file);
        internal long OnDisk(int file) => _links.OnDisk(file);
        internal bool IsLinked(int file) => Tree.Has(file, NodeFlags.HardLink | NodeFlags.LinkDuplicate);

        /// <summary>How much of the two folders is the same, by size: a file in both counts once, a changed one with its larger size.
        /// 100 only when nothing differs.</summary>
        public int Percent
        {
            get
            {
                if (Same == Files) return Files == 0 ? 0 : 100;
                long all = SameBytes + ChangedBytes + LeftBytes + RightBytes;
                double part = all > 0 ? SameBytes / (double)all : Same / (double)Files;
                return Math.Min(99, (int)Math.Round(100 * part));
            }
        }

        /// <param name="files">Keep the lines, to show them; else only the sums.</param>
        public static FolderMatch Of(SimilarFolders found, int left, int right, bool files, CancellationToken stop = default)
        {
            var match = new FolderMatch(found.Tree, left, right) { _links = found.Links };
            match.Compare(new Side(found.Tree, left, stop), new Side(found.Tree, right, stop), (a, b) => AreSame(found, a, b), a => found.ContentOf(a), stop);
            match.Count();
            if (!files) (match._left, match._right, match._state, match._unread) = (null, null, null, null);
            return match;
        }

        /// <summary>Any two folders of a scan, their files compared by name, size and last change.</summary>
        internal static FolderMatch Of(FileTree now, int left, int right, CancellationToken stop) => new FolderMatch(now, left, right).Again(now, left, right, stop);

        /// <summary>The lines of the same two folders, compared again to show them.</summary>
        internal void TakeLines(FolderMatch with) => (_left, _right, _state, _unread) = (with._left, with._right, with._state, with._unread);

        /// <summary>
        /// The same two folders in a later reading of them.  What was known of two files holds while both are as they were; what came
        /// or changed since is compared by name, size and last change.  Null when nothing changed.
        /// </summary>
        internal FolderMatch Again(FileTree now, int left, int right, CancellationToken stop)
        {
            Side one = null, two = null;
            Parallel.Invoke(new ParallelOptions { CancellationToken = stop }, () => one = new Side(now, left, stop), () => two = new Side(now, right, stop));
            var match = new FolderMatch(now, left, right) { _links = new LinkedNames(now, one.Files.Concat(two.Files).AsParallel().AsOrdered().Where(file => now.Has(file, NodeFlags.LinkDuplicate)).ToList()) };
            var links = match._links;
            var was = new Dictionary<int, int>();   // a file, and the one it was; not for one that came or changed since
            var stays = new HashSet<int>();
            void Find(Side side, int folder)
            {
                var before = new Side(Tree, folder, stop);
                var at = new Dictionary<ulong, int>(before.Files.Length);
                for (int i = 0; i < before.Files.Length; i++) at[before.Places[i]] = before.Files[i];
                for (int i = 0; i < side.Files.Length; i++)
                {
                    int file = side.Files[i];
                    if (!at.TryGetValue(side.Places[i], out int old) || SimilarFolders.Moment(Tree.Modified[old]) != SimilarFolders.Moment(now.Modified[file]) ||
                        !_links.Unknown(old) && FileSize(old) != links.SizeOf(file)) continue;
                    stays.Add(was[file] = old);
                    if (IsLinked(old)) now.Flags[file] |= NodeFlags.HardLink;   // (its other names can lie outside the two folders)
                }
            }
            if (_state != null)      // (else nothing is known of them)
            {
                Find(one, _leftIn);
                Find(two, _rightIn);
            }
            if (_state != null && was.Count == one.Files.Length + two.Files.Length && one.Files.Length == Files - OnlyRight && two.Files.Length == Files - OnlyLeft) return null;
            var line = new Dictionary<int, int>();   // for each file that is as it was, as the one beside it is
            for (int i = 0; i < Lines; i++)
                if (_left[i] >= 0 && _right[i] >= 0 && stays.Contains(_left[i]) && stays.Contains(_right[i])) line[_left[i]] = line[_right[i]] = i;
            int Known(int file) => was.TryGetValue(file, out int old) && line.TryGetValue(old, out int at) ? at : -1;
            match.Compare(one, two, (a, b) =>
            {
                if (Known(a) is int at && at >= 0 && at == Known(b)) return (_state[at] == SameOrNot.Same, _unread[at]);
                if (links.First(a) == links.First(b)) return (true, false);
                return ((links.Unknown(a) || links.Unknown(b) || links.SizeOf(a) == links.SizeOf(b)) && SimilarFolders.Moment(now.Modified[a]) == SimilarFolders.Moment(now.Modified[b]), true);
            }, file => Known(file) is int at && at >= 0 && _state[at] == SameOrNot.Same ? ~at : (long)(SimilarFolders.SameFile(now, file, links.SizeOf(file)) >> 2) + 1, stop);
            match.Count();
            return match;
        }

        /// <summary>Says from now on what a later reading of the same two folders found.</summary>
        internal void Take(FolderMatch now)
        {
            TakeLines(now);
            (Tree, _links, _leftIn, _rightIn) = (now.Tree, now._links, now._leftIn, now._rightIn);
            Count();
        }

        /// <summary>It as it is at this moment, for work on another thread: it can be read again or change sides meanwhile.</summary>
        internal FolderMatch AsNow()
        {
            var now = (FolderMatch)MemberwiseClone();
            now._state = (SameOrNot[])_state.Clone();
            return now;
        }

        /// <summary>The left folder becomes the right one.  The files are the same as before, so nothing of them is looked at again.</summary>
        internal void Swap()
        {
            Version++;
            (Left, Right, _leftIn, _rightIn, _left, _right) = (Right, Left, _rightIn, _leftIn, _right, _left);
            for (int i = 0; i < _state.Length; i++)
                if (_state[i] == SameOrNot.OnlyLeft) _state[i] = SameOrNot.OnlyRight;
                else if (_state[i] == SameOrNot.OnlyRight) _state[i] = SameOrNot.OnlyLeft;
            (OnlyLeft, OnlyRight, LeftBytes, RightBytes, LeftOnDisk, RightOnDisk, _leftOwn, _rightOwn) = (OnlyRight, OnlyLeft, RightBytes, LeftBytes, RightOnDisk, LeftOnDisk, _rightOwn, _leftOwn);
            SameOnDisk = Freed();
        }

        long Freed() => Linked > 0 ? Math.Max(_leftOwn, _rightOwn) : _rightOwn;

        /// <summary>The files of a folder, each with a key for its place in it.</summary>
        sealed class Side
        {
            const int Together = 20000;   // the folders inside with fewer files are gone through whole, on all cores where there are several

            internal readonly int[] Files;
            internal readonly ulong[] Places;

            internal Side(FileTree tree, int folder, CancellationToken stop)
            {
                // The parts follow one another as the files do.  One is the files of a folder that is opened here, or all below a smaller one.
                var parts = new List<(int Folder, ulong Place, bool Whole)>();
                var open = new Stack<(int Folder, ulong Place)>();
                open.Push((folder, 0));
                while (open.Count > 0)
                {
                    var (inside, place) = open.Pop();
                    bool whole = tree.Files[inside] <= Together;
                    parts.Add((inside, place, whole));
                    if (!whole) Below(tree, inside, place, null, null, open);
                }
                var files = new List<int>[parts.Count];
                var places = new List<ulong>[parts.Count];
                void Read(int part)
                {
                    var (inside, place, whole) = parts[part];
                    (files[part], places[part]) = (new List<int>(), new List<ulong>());
                    var rest = whole ? new Stack<(int Folder, ulong Place)>() : null;
                    Below(tree, inside, place, files[part], places[part], rest);
                    while (rest?.Count > 0)
                    {
                        stop.ThrowIfCancellationRequested();
                        var (next, at) = rest.Pop();
                        Below(tree, next, at, files[part], places[part], rest);
                    }
                }
                Each(parts.Count, stop, Read);
                var from = new int[parts.Count + 1];
                for (int i = 0; i < parts.Count; i++) from[i + 1] = from[i] + files[i].Count;
                (Files, Places) = (new int[from[parts.Count]], new ulong[from[parts.Count]]);
                Each(parts.Count, stop, part =>
                {
                    files[part].CopyTo(Files, from[part]);
                    places[part].CopyTo(Places, from[part]);
                    (files[part], places[part]) = (null, null);
                });
            }

            /// <summary>What lies directly in a folder: its files, and the folders to go into.  Either can be left out.</summary>
            static void Below(FileTree tree, int inside, ulong place, List<int> files, List<ulong> places, Stack<(int Folder, ulong Place)> folders)
            {
                int from = tree.ChildStart[inside], count = tree.ChildCount[inside];
                for (int i = from; i < from + count; i++)
                {
                    int node = tree.ChildList[i];
                    bool folder = tree.IsDir(node);
                    if (folder ? folders == null : files == null) continue;
                    if (!SimilarFolders.IsThere(tree, node)) continue;
                    ulong here = SimilarFolders.Mix(place + 1 ^ (ulong)SimilarFolders.NameKey(tree, node) << 20);
                    if (folder) folders.Push((node, here));
                    else
                    {
                        files.Add(node);
                        places.Add(here);
                    }
                }
            }
        }

        const int Block = 1 << 14;   // so many files at a time are handed to a core

        /// <summary>One piece of work after the other, on all cores where there are several.</summary>
        static void Each(int pieces, CancellationToken stop, Action<int> work)
        {
            if (pieces < 2) { for (int i = 0; i < pieces; i++) work(i); return; }
            Parallel.For(0, pieces, new ParallelOptions { CancellationToken = stop }, work);
        }

        static void EachBlock(int count, CancellationToken stop, Action<int, int> work) =>
            Each((count + Block - 1) / Block, stop, block => work(block * Block, Math.Min(count, (block + 1) * Block)));

        /// <param name="same">Whether two files at the same place are the same, and whether that is only by name, size and last change.</param>
        /// <param name="content">A number that equal files share, 0 for one that is like no other.</param>
        void Compare(Side left, Side right, Func<int, int, (bool Same, bool Unread)> same, Func<int, long> content, CancellationToken stop)
        {
            int n = left.Files.Length, m = right.Files.Length, lines = 0;
            // for each file at the left the one at its place at the right; the smaller side is the one looked up in
            var beside = new int[n];
            var paired = new bool[m];
            if (m <= n)
            {
                var place = new Dictionary<ulong, int>(m);
                for (int j = 0; j < m; j++) place[right.Places[j]] = j;
                EachBlock(n, stop, (from, to) =>
                {
                    for (int i = from; i < to; i++) beside[i] = place.TryGetValue(left.Places[i], out int j) ? j : -1;
                });
            }
            else
            {
                var place = new Dictionary<ulong, int>(n);
                var next = new int[n];   // (names that differ only in their capitals have one place)
                for (int i = 0; i < n; i++)
                {
                    beside[i] = -1;
                    next[i] = place.TryGetValue(left.Places[i], out int other) ? other : -1;
                    place[left.Places[i]] = i;
                }
                var at = new int[m];
                EachBlock(m, stop, (from, to) =>
                {
                    for (int j = from; j < to; j++) at[j] = place.TryGetValue(right.Places[j], out int i) ? i : -1;
                });
                for (int j = 0; j < m; j++)
                    for (int i = at[j]; i >= 0; i = next[i]) beside[i] = j;
            }
            var equal = new SameOrNot[n];
            var known = new bool[n];
            EachBlock(n, stop, (from, to) =>
            {
                for (int i = from; i < to; i++)
                {
                    if (beside[i] < 0) continue;
                    var (alike, unread) = same(left.Files[i], right.Files[beside[i]]);
                    (equal[i], known[i]) = (alike ? SameOrNot.Same : SameOrNot.Changed, alike && unread);
                }
            });
            int pairs = 0, single = 0;
            for (int i = 0; i < n; i++)
                if (beside[i] < 0) single++;
                else { paired[beside[i]] = true; pairs++; }
            for (int j = 0; j < m; j++) if (!paired[j]) single++;
            (_left, _right, _state, _unread) = (new int[pairs + single], new int[pairs + single], new SameOrNot[pairs + single], new bool[pairs + single]);
            void Line(int a, int b, SameOrNot state, bool unread = false) => (_left[lines], _right[lines], _state[lines], _unread[lines++]) = (a, b, state, unread);

            var alone = new int[n - pairs];
            for (int i = 0, k = 0; i < n; i++)
                if (beside[i] < 0) alone[k++] = left.Files[i];
                else Line(left.Files[i], right.Files[beside[i]], equal[i], known[i]);
            // what has no counterpart at its place can have been moved or renamed; again the smaller side says what is worth keeping
            long[] Contents(int count, Func<int, int> file)
            {
                var numbers = new long[count];
                EachBlock(count, stop, (from, to) => { for (int i = from; i < to; i++) numbers[i] = file(i) is int node && node >= 0 ? content(node) : 0; });
                return numbers;
            }
            var ours = Contents(alone.Length, i => alone[i]);
            var theirs = Contents(m, j => paired[j] ? -1 : right.Files[j]);
            var wanted = ours.Length < m ? new HashSet<long>(ours) : null;
            var last = new Dictionary<long, int>();   // the last file at the right with these contents, and the one before each
            var before = new int[m];
            for (int j = 0; j < m; j++)
                if (theirs[j] is long number && number != 0 && wanted?.Contains(number) != false)
                {
                    before[j] = last.TryGetValue(number, out int other) ? other : -1;
                    last[number] = j;
                }
            for (int k = 0; k < alone.Length; k++)
            {
                int a = alone[k];
                if (!last.TryGetValue(ours[k], out int j) || j < 0) { Line(a, -1, SameOrNot.OnlyLeft); continue; }
                last[ours[k]] = before[j];
                paired[j] = true;
                Line(a, right.Files[j], SameOrNot.Same, same(a, right.Files[j]).Unread);
            }
            for (int j = 0; j < m; j++)
                if (!paired[j]) Line(-1, right.Files[j], SameOrNot.OnlyRight);
            if (lines == _left.Length) return;
            Array.Resize(ref _left, lines);
            Array.Resize(ref _right, lines);
            Array.Resize(ref _state, lines);
            Array.Resize(ref _unread, lines);
        }

        // The search compared contents only from a size on, and saw a file at one of its names.
        static (bool Same, bool Unread) AreSame(SimilarFolders found, int a, int b)
        {
            if (found.Links.First(a) == found.Links.First(b)) return (true, false);
            int content = found.ContentOf(a);
            if (content > 0 && content == found.ContentOf(b)) return (true, !found.Compared(a));
            if (!found.Unread(a) && !found.Unread(b)) return (false, false);
            return ((found.Links.Unknown(a) || found.Links.Unknown(b) || found.Links.SizeOf(a) == found.Links.SizeOf(b)) &&
                SimilarFolders.Moment(found.Tree.Modified[a]) == SimilarFolders.Moment(found.Tree.Modified[b]), true);
        }

        void Count()
        {
            Version++;
            Same = Changed = OnlyLeft = OnlyRight = Unread = Linked = 0;
            SameBytes = ChangedBytes = LeftBytes = RightBytes = LeftOnDisk = RightOnDisk = _leftOwn = _rightOwn = 0;
            var kinds = new long[(int)FileCategory.Folder + 1];
            var one = new object();
            EachBlock(_state.Length, default, (from, to) =>
            {
                int same = 0, changed = 0, onlyLeft = 0, unread = 0, linked = 0;
                long sameBytes = 0, changedBytes = 0, leftBytes = 0, rightBytes = 0, leftOnDisk = 0, rightOnDisk = 0, leftOwn = 0, rightOwn = 0;
                var kind = new long[kinds.Length];
                for (int i = from; i < to; i++)
                {
                    long size = SizeOf(i);
                    if (_left[i] >= 0) leftOnDisk += OnDisk(_left[i]);
                    if (_right[i] >= 0) rightOnDisk += OnDisk(_right[i]);
                    switch (_state[i])
                    {
                        case SameOrNot.Same:
                            same++;
                            sameBytes += size;
                            if (!IsLinked(_left[i])) leftOwn += Tree.Alloc[_left[i]];
                            if (!IsLinked(_right[i])) rightOwn += Tree.Alloc[_right[i]];
                            if (IsLinked(_left[i]) || IsLinked(_right[i])) linked++;
                            kind[(int)FileTypes.Of(Tree, _right[i])] += size;
                            if (_unread[i]) unread++;
                            break;
                        case SameOrNot.Changed: changed++; changedBytes += size; break;
                        case SameOrNot.OnlyLeft: onlyLeft++; leftBytes += size; break;
                        default: rightBytes += size; break;
                    }
                }
                lock (one)
                {
                    Same += same; Changed += changed; OnlyLeft += onlyLeft; OnlyRight += to - from - same - changed - onlyLeft; Unread += unread; Linked += linked;
                    SameBytes += sameBytes; ChangedBytes += changedBytes; LeftBytes += leftBytes; RightBytes += rightBytes;
                    LeftOnDisk += leftOnDisk; RightOnDisk += rightOnDisk; _leftOwn += leftOwn; _rightOwn += rightOwn;
                    for (int k = 0; k < kind.Length; k++) kinds[k] += kind[k];
                }
            });
            SameOnDisk = Freed();
            Kind = (FileCategory)Array.IndexOf(kinds, kinds.Max());
        }

        /// <summary>Compares the contents of the same files byte for byte: of those that were not read yet, or of all of them again.
        /// Returns how many could not be read; they count as not read, and <see cref="Failed"/> says why.</summary>
        public int CheckContents(CancellationToken stop, Action<int> progress = null, bool all = false)
        {
            var open = new List<int>();
            for (int i = 0; i < _state.Length; i++) if (_unread[i] || all && _state[i] == SameOrNot.Same) open.Add(i);
            int done = 0;
            var failed = new ConcurrentBag<(int Line, string Path, string Reason)>();
            var places = new ConcurrentDictionary<(int, int), bool>();
            // (one file reached by two ways: without it there is none)
            bool OneFile(int a, int b) => string.Equals(Tree.GetName(a), Tree.GetName(b), StringComparison.OrdinalIgnoreCase) &&
                places.GetOrAdd((Tree.Parent[a], Tree.Parent[b]), folders => RawFiles.SameFolder(Tree.GetPath(folders.Item1), Tree.GetPath(folders.Item2)));
            try
            {
                Parallel.ForEach(open, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount), CancellationToken = stop }, line =>
                {
                    try
                    {
                        string left = Tree.GetPath(_left[line]), right = Tree.GetPath(_right[line]);
                        string cloud = InCloud(left) ? left : InCloud(right) ? right : null;
                        if (cloud != null || OneFile(_left[line], _right[line]))
                        {
                            _unread[line] = true;
                            failed.Add((line, cloud ?? left, cloud != null ? OnlyInCloud : OneFileTwice));
                        }
                        else
                        {
                            if (!(DuplicateFinder.GoogleDrive.Compare(left, right, stop) ?? DuplicateFinder.FilesEqual(left, right, stop))) _state[line] = SameOrNot.Changed;
                            _unread[line] = false;
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
                    {
                        _unread[line] = true;
                        failed.Add(WhichFailed(line, ex));
                    }
                    progress?.Invoke(Interlocked.Increment(ref done));
                });
            }
            finally
            {
                Count();
                Failed = failed.OrderBy(file => file.Line).Select(file => (file.Path, file.Reason)).ToArray();
            }
            return failed.Count;
        }

        /// <summary>The files the last <see cref="CheckContents"/> could not read, and why, in English or in Windows' own words.</summary>
        internal (string Path, string Reason)[] Failed { get; private set; } = Array.Empty<(string, string)>();

        internal const string OnlyInCloud = "Only in the cloud. Reading it would download it.", OneFileTwice = "Both paths lead to the same file.";

        /// <summary>Which of the two files it was: Windows does not always say.</summary>
        (int Line, string Path, string Reason) WhichFailed(int line, Exception ex)
        {
            string left = Tree.GetPath(_left[line]), right = Tree.GetPath(_right[line]);
            foreach (string path in new[] { left, right })
                try { using (new FileStream(RawFiles.LongPath(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1)) { } }
                catch (Exception cause) when (cause is IOException || cause is UnauthorizedAccessException) { return (line, path, Why(cause)); }
            return (line, left + "\n" + right, Why(ex));   // (both open: reading broke off in one of them)
        }

        // Windows' own words, without the path that .NET writes into them
        static string Why(Exception ex) => ((uint)ex.HResult & 0xFFFF0000) == 0x80070000 && (ex.HResult & 0xFFFF) != 0 ? new System.ComponentModel.Win32Exception(ex.HResult & 0xFFFF).Message : ex.Message;

        static bool InCloud(string path) =>
            ((uint)File.GetAttributes(RawFiles.LongPath(path)) & CloudFiles.OnlineOnly) != 0;
    }
}
