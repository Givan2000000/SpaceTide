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
            match.Compare(new Side(found.Tree, left, stop), new Side(found.Tree, right, stop), (a, b) => AreSame(found, a, b), a => found.ContentOf(a));
            match.Count();
            if (!files) (match._left, match._right, match._state, match._unread) = (null, null, null, null);
            return match;
        }

        /// <summary>The lines of the same two folders, compared again to show them.</summary>
        internal void TakeLines(FolderMatch with) => (_left, _right, _state, _unread) = (with._left, with._right, with._state, with._unread);

        /// <summary>
        /// The same two folders in a later reading of them.  What was known of two files holds while both are as they were; what came
        /// or changed since is compared by name, size and last change.  Null when nothing changed.
        /// </summary>
        internal FolderMatch Again(FileTree now, int left, int right, CancellationToken stop)
        {
            Side one = new Side(now, left, stop), two = new Side(now, right, stop);
            var match = new FolderMatch(now, left, right) { _links = new LinkedNames(now, one.Files.Concat(two.Files).Where(file => now.Has(file, NodeFlags.LinkDuplicate)).ToList()) };
            var links = match._links;
            var was = new Dictionary<int, int>();   // a file, and the one it was; not for one that came or changed since
            var stays = new HashSet<int>();
            void Find(Side side, int folder)
            {
                var before = new Side(Tree, folder, stop);
                var at = new Dictionary<ulong, int>(before.Files.Count);
                for (int i = 0; i < before.Files.Count; i++) at[before.Places[i]] = before.Files[i];
                for (int i = 0; i < side.Files.Count; i++)
                {
                    int file = side.Files[i];
                    if (!at.TryGetValue(side.Places[i], out int old) || SimilarFolders.Moment(Tree.Modified[old]) != SimilarFolders.Moment(now.Modified[file]) ||
                        !_links.Unknown(old) && FileSize(old) != links.SizeOf(file)) continue;
                    stays.Add(was[file] = old);
                    if (IsLinked(old)) now.Flags[file] |= NodeFlags.HardLink;   // (its other names can lie outside the two folders)
                }
            }
            Find(one, _leftIn);
            Find(two, _rightIn);
            if (was.Count == one.Files.Count + two.Files.Count && one.Files.Count == Files - OnlyRight && two.Files.Count == Files - OnlyLeft) return null;
            var line = new Dictionary<int, int>();   // for each file that is as it was, as the one beside it is
            for (int i = 0; i < Lines; i++)
                if (_left[i] >= 0 && _right[i] >= 0 && stays.Contains(_left[i]) && stays.Contains(_right[i])) line[_left[i]] = line[_right[i]] = i;
            int Known(int file) => was.TryGetValue(file, out int old) && line.TryGetValue(old, out int at) ? at : -1;
            match.Compare(one, two, (a, b) =>
            {
                if (Known(a) is int at && at >= 0 && at == Known(b)) return (_state[at] == SameOrNot.Same, _unread[at]);
                if (links.First(a) == links.First(b)) return (true, false);
                return (links.SizeOf(a) == links.SizeOf(b) && SimilarFolders.Moment(now.Modified[a]) == SimilarFolders.Moment(now.Modified[b]), true);
            }, file => Known(file) is int at && at >= 0 && _state[at] == SameOrNot.Same ? ~at : (long)(SimilarFolders.SameFile(now, file, links.SizeOf(file)) >> 2) + 1);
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

        /// <summary>The left folder becomes the right one.</summary>
        internal void Swap()
        {
            (Left, Right, _leftIn, _rightIn, _left, _right) = (Right, Left, _rightIn, _leftIn, _right, _left);
            for (int i = 0; i < _state.Length; i++)
                if (_state[i] == SameOrNot.OnlyLeft) _state[i] = SameOrNot.OnlyRight;
                else if (_state[i] == SameOrNot.OnlyRight) _state[i] = SameOrNot.OnlyLeft;
            Count();
        }

        /// <summary>The files of a folder, each with a key for its place in it.</summary>
        sealed class Side
        {
            internal readonly List<int> Files = new List<int>();
            internal readonly List<ulong> Places = new List<ulong>();

            internal Side(FileTree tree, int folder, CancellationToken stop)
            {
                var open = new Stack<(int Folder, ulong Place)>();
                open.Push((folder, 0));
                while (open.Count > 0)
                {
                    stop.ThrowIfCancellationRequested();
                    var (inside, place) = open.Pop();
                    int from = tree.ChildStart[inside], count = tree.ChildCount[inside];
                    for (int i = from; i < from + count; i++)
                    {
                        int node = tree.ChildList[i];
                        if (!SimilarFolders.IsThere(tree, node)) continue;
                        ulong here = SimilarFolders.Mix(place + 1 ^ (ulong)SimilarFolders.NameKey(tree, node) << 20);
                        if (!tree.IsDir(node))
                        {
                            Files.Add(node);
                            Places.Add(here);
                        }
                        else open.Push((node, here));
                    }
                }
            }
        }

        /// <param name="same">Whether two files at the same place are the same, and whether that is only by name, size and last change.</param>
        /// <param name="content">A number that equal files share, 0 for one that is like no other.</param>
        void Compare(Side left, Side right, Func<int, int, (bool Same, bool Unread)> same, Func<int, long> content)
        {
            int n = left.Files.Count, m = right.Files.Count, lines = 0;
            (_left, _right, _state, _unread) = (new int[n + m], new int[n + m], new SameOrNot[n + m], new bool[n + m]);
            void Line(int a, int b, SameOrNot state, bool unread = false) => (_left[lines], _right[lines], _state[lines], _unread[lines++]) = (a, b, state, unread);

            var place = new Dictionary<ulong, int>(m);
            for (int j = 0; j < m; j++) place[right.Places[j]] = j;
            var paired = new bool[m];
            var alone = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int a = left.Files[i];
                if (!place.TryGetValue(left.Places[i], out int j)) { alone.Add(a); continue; }
                paired[j] = true;
                var (equal, unread) = same(a, right.Files[j]);
                Line(a, right.Files[j], equal ? SameOrNot.Same : SameOrNot.Changed, equal && unread);
            }
            // what has no counterpart at its place can have been moved or renamed
            var moved = new Dictionary<long, Stack<int>>();
            for (int j = 0; j < m; j++)
                if (!paired[j] && content(right.Files[j]) is long number && number != 0)
                {
                    if (!moved.TryGetValue(number, out var there)) moved[number] = there = new Stack<int>();
                    there.Push(j);
                }
            foreach (int a in alone)
            {
                if (!moved.TryGetValue(content(a), out var there) || there.Count == 0) { Line(a, -1, SameOrNot.OnlyLeft); continue; }
                int j = there.Pop();
                paired[j] = true;
                Line(a, right.Files[j], SameOrNot.Same, same(a, right.Files[j]).Unread);
            }
            for (int j = 0; j < m; j++)
                if (!paired[j]) Line(-1, right.Files[j], SameOrNot.OnlyRight);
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
            SameBytes = ChangedBytes = LeftBytes = RightBytes = LeftOnDisk = RightOnDisk = 0;
            long left = 0, right = 0;   // what the same files of each folder have for themselves
            var kinds = new long[(int)FileCategory.Folder + 1];
            for (int i = 0; i < _state.Length; i++)
            {
                long size = SizeOf(i);
                if (_left[i] >= 0) LeftOnDisk += OnDisk(_left[i]);
                if (_right[i] >= 0) RightOnDisk += OnDisk(_right[i]);
                switch (_state[i])
                {
                    case SameOrNot.Same:
                        Same++;
                        SameBytes += size;
                        if (!IsLinked(_left[i])) left += Tree.Alloc[_left[i]];
                        if (!IsLinked(_right[i])) right += Tree.Alloc[_right[i]];
                        if (IsLinked(_left[i]) || IsLinked(_right[i])) Linked++;
                        kinds[(int)FileTypes.Of(Tree, _right[i])] += size;
                        if (_unread[i]) Unread++;
                        break;
                    case SameOrNot.Changed: Changed++; ChangedBytes += size; break;
                    case SameOrNot.OnlyLeft: OnlyLeft++; LeftBytes += size; break;
                    default: OnlyRight++; RightBytes += size; break;
                }
            }
            SameOnDisk = Linked > 0 ? Math.Max(left, right) : right;
            Kind = (FileCategory)Array.IndexOf(kinds, kinds.Max());
        }

        /// <summary>Compares the contents of the same files byte for byte: of those that were not read yet, or of all of them again.
        /// Returns how many could not be read; they count as not read.</summary>
        public int CheckContents(CancellationToken stop, Action<int> progress = null, bool all = false)
        {
            var open = new List<int>();
            for (int i = 0; i < _state.Length; i++) if (_unread[i] || all && _state[i] == SameOrNot.Same) open.Add(i);
            int done = 0, failed = 0;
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
                        if (InCloud(left) || InCloud(right) || OneFile(_left[line], _right[line])) throw new IOException();   // (reading it would download it)
                        if (!DuplicateFinder.FilesEqual(left, right, stop)) _state[line] = SameOrNot.Changed;
                        _unread[line] = false;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        _unread[line] = true;
                        Interlocked.Increment(ref failed);
                    }
                    progress?.Invoke(Interlocked.Increment(ref done));
                });
            }
            finally { Count(); }
            return failed;
        }

        static bool InCloud(string path) =>
            ((uint)File.GetAttributes(RawFiles.LongPath(path)) & (Native.FILE_ATTRIBUTE_OFFLINE | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN)) != 0;
    }
}
